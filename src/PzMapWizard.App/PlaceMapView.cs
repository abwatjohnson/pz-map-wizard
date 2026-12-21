using System.Globalization;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using PzMapWizard.Core.RealPlace;

namespace PzMapWizard.App;

/// <summary>
/// An OpenStreetMap map with the new map's cell grid drawn over the middle.
/// Drag to move the map under the grid, scroll to zoom. Whatever is inside
/// the grid is what the wizard imports.
/// </summary>
public sealed class PlaceMapView : Control
{
    // OpenStreetMap's tile servers ask apps to say who they are and to keep requests light:
    // a few at a time, and each tile kept once it has been fetched.
    private static readonly HttpClient Http = CreateHttp();
    private static readonly SemaphoreSlim Downloads = new(4);
    private const int MaxCachedTiles = 400;

    private readonly Dictionary<(int Z, int X, int Y), Bitmap?> _tiles = new();
    private readonly LinkedList<(int, int, int)> _tileOrder = new();
    private readonly HashSet<(int, int, int)> _loading = new();

    private LatLon _centre = new(37.9, -85.95);
    private int _zoom = 13;
    private int _widthCells = 1;
    private int _heightCells = 1;
    private Point? _dragFrom;
    private bool _offline;

    private static readonly IBrush Shade = new SolidColorBrush(Color.FromArgb(70, 20, 24, 18));
    private static readonly IPen GridPen = new Pen(new SolidColorBrush(Color.FromArgb(200, 255, 255, 255)), 1);
    private static readonly IPen GridShadow = new Pen(new SolidColorBrush(Color.FromArgb(120, 0, 0, 0)), 3);
    private static readonly IPen EdgePen = new Pen(new SolidColorBrush(Color.FromRgb(0xE0, 0x4A, 0x2E)), 2.5);
    private static readonly IBrush Water = new SolidColorBrush(Color.FromRgb(0xE4, 0xE2, 0xDA));
    private static readonly Typeface Font = new(FontFamily.Default);

    /// <summary>Raised when the map's middle moves, by dragging or from <see cref="Centre"/>.</summary>
    public event EventHandler? CentreChanged;

    public PlaceMapView()
    {
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.SizeAll);
        Focusable = true;
    }

    /// <summary>The middle of the grid, which becomes the middle of the map.</summary>
    public LatLon Centre
    {
        get => _centre;
        set
        {
            _centre = value;
            InvalidateVisual();
            CentreChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public int Zoom
    {
        get => _zoom;
        set
        {
            _zoom = Math.Clamp(value, WebMercator.MinZoom, WebMercator.MaxZoom);
            InvalidateVisual();
        }
    }

    /// <summary>Sets the grid's size in cells and zooms so it fits comfortably.</summary>
    public void SetCells(int widthCells, int heightCells)
    {
        _widthCells = Math.Max(1, widthCells);
        _heightCells = Math.Max(1, heightCells);
        FitGrid();
    }

    /// <summary>Moves the map to a place and zooms to show the grid around it.</summary>
    public void GoTo(LatLon place)
    {
        FitGrid();
        Centre = place;
    }

    private void FitGrid()
    {
        var w = Bounds.Width > 0 ? Bounds.Width : 700;
        var h = Bounds.Height > 0 ? Bounds.Height : 380;
        Zoom = WebMercator.ZoomToFit(_widthCells * PlaceArea.CellSize, _heightCells * PlaceArea.CellSize, _centre.Lat, w, h);
    }

    // ---- Drawing ----

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        context.FillRectangle(Water, bounds);

        var (cx, cy) = WebMercator.ToPixels(_centre, _zoom);
        var left = cx - bounds.Width / 2;
        var top = cy - bounds.Height / 2;
        var tiles = 1 << _zoom;
        var size = WebMercator.TileSize;

        for (var ty = (int)Math.Floor(top / size); ty <= (int)Math.Floor((top + bounds.Height) / size); ty++)
        {
            if (ty < 0 || ty >= tiles)
                continue;
            for (var tx = (int)Math.Floor(left / size); tx <= (int)Math.Floor((left + bounds.Width) / size); tx++)
            {
                var wrapped = ((tx % tiles) + tiles) % tiles;
                var dest = new Rect(tx * size - left, ty * size - top, size, size);
                var tile = Tile(_zoom, wrapped, ty);
                if (tile is not null)
                    context.DrawImage(tile, new Rect(tile.Size), dest);
                else
                    DrawParentTile(context, wrapped, ty, dest);
            }
        }

        DrawGrid(context, bounds);
        DrawCredit(context, bounds);
    }

    /// <summary>While a tile loads, stretch a part of an already loaded, less detailed one.</summary>
    private void DrawParentTile(DrawingContext context, int tx, int ty, Rect dest)
    {
        for (var up = 1; up <= 4 && _zoom - up >= 0; up++)
        {
            if (!_tiles.TryGetValue((_zoom - up, tx >> up, ty >> up), out var parent) || parent is null)
                continue;
            var part = WebMercator.TileSize / (double)(1 << up);
            var src = new Rect((tx % (1 << up)) * part, (ty % (1 << up)) * part, part, part);
            var scale = parent.Size.Width / WebMercator.TileSize;
            context.DrawImage(parent, new Rect(src.X * scale, src.Y * scale, src.Width * scale, src.Height * scale), dest);
            return;
        }
    }

    private void DrawGrid(DrawingContext context, Rect bounds)
    {
        var ppm = WebMercator.PixelsPerMetre(_centre.Lat, _zoom);
        var cell = PlaceArea.CellSize * ppm;
        var w = _widthCells * cell;
        var h = _heightCells * cell;
        var grid = new Rect(bounds.Width / 2 - w / 2, bounds.Height / 2 - h / 2, w, h);

        // Dim everything outside the grid.
        context.FillRectangle(Shade, new Rect(0, 0, bounds.Width, Math.Max(0, grid.Top)));
        context.FillRectangle(Shade, new Rect(0, grid.Bottom, bounds.Width, Math.Max(0, bounds.Height - grid.Bottom)));
        context.FillRectangle(Shade, new Rect(0, grid.Top, Math.Max(0, grid.Left), grid.Height));
        context.FillRectangle(Shade, new Rect(grid.Right, grid.Top, Math.Max(0, bounds.Width - grid.Right), grid.Height));

        for (var i = 1; i < _widthCells; i++)
        {
            var x = grid.Left + i * cell;
            context.DrawLine(GridShadow, new Point(x, grid.Top), new Point(x, grid.Bottom));
            context.DrawLine(GridPen, new Point(x, grid.Top), new Point(x, grid.Bottom));
        }
        for (var j = 1; j < _heightCells; j++)
        {
            var y = grid.Top + j * cell;
            context.DrawLine(GridShadow, new Point(grid.Left, y), new Point(grid.Right, y));
            context.DrawLine(GridPen, new Point(grid.Left, y), new Point(grid.Right, y));
        }
        context.DrawRectangle(null, EdgePen, grid);

        var label = $"{_widthCells} x {_heightCells} cells  ·  {_widthCells * PlaceArea.CellSize} x {_heightCells * PlaceArea.CellSize} m";
        var text = new FormattedText(label, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Font, 12, Brushes.White);
        var box = new Rect(grid.Left, Math.Max(0, grid.Top - text.Height - 8), text.Width + 12, text.Height + 6);
        context.FillRectangle(new SolidColorBrush(Color.FromArgb(200, 0xE0, 0x4A, 0x2E)), box);
        context.DrawText(text, new Point(box.X + 6, box.Y + 3));

        if (_offline)
        {
            var warning = new FormattedText("Couldn't load the map. Check your internet connection.",
                CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Font, 13, Brushes.Black);
            context.DrawText(warning, new Point(12, 10));
        }
    }

    private static void DrawCredit(DrawingContext context, Rect bounds)
    {
        var text = new FormattedText("© OpenStreetMap contributors", CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight, Font, 11, Brushes.Black);
        var box = new Rect(bounds.Width - text.Width - 10, bounds.Height - text.Height - 4, text.Width + 10, text.Height + 4);
        context.FillRectangle(new SolidColorBrush(Color.FromArgb(200, 255, 255, 255)), box);
        context.DrawText(text, new Point(box.X + 5, box.Y + 2));
    }

    // ---- Tiles ----

    private static HttpClient CreateHttp()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0";
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"PzMapWizard/{version} (+https://github.com/abwatjohnson/pz-map-wizard)");
        return http;
    }

    private Bitmap? Tile(int z, int x, int y)
    {
        var key = (z, x, y);
        if (_tiles.TryGetValue(key, out var bitmap))
            return bitmap;
        if (_loading.Add(key))
            _ = LoadAsync(key);
        return null;
    }

    private async Task LoadAsync((int Z, int X, int Y) key)
    {
        Bitmap? bitmap = null;
        await Downloads.WaitAsync().ConfigureAwait(false);
        try
        {
            // Skip tiles the view has moved away from while this one waited its turn.
            if (key.Z != _zoom)
                return;
            var bytes = await Http.GetByteArrayAsync(WebMercator.TileUrl(key.Z, key.X, key.Y)).ConfigureAwait(false);
            bitmap = new Bitmap(new MemoryStream(bytes));
            _offline = false;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or ArgumentException or InvalidOperationException)
        {
            _offline = true;
        }
        finally
        {
            Downloads.Release();
            Dispatcher.UIThread.Post(() =>
            {
                _loading.Remove(key);
                if (bitmap is not null)
                    Remember(key, bitmap);
                InvalidateVisual();
            });
        }
    }

    private void Remember((int, int, int) key, Bitmap bitmap)
    {
        _tiles[key] = bitmap;
        _tileOrder.AddLast(key);
        while (_tileOrder.Count > MaxCachedTiles)
        {
            var old = _tileOrder.First!.Value;
            _tileOrder.RemoveFirst();
            if (_tiles.Remove(old, out var gone))
                gone?.Dispose();
        }
    }

    // ---- Dragging and zooming ----

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        _dragFrom = e.GetPosition(this);
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragFrom is not { } from)
            return;
        var at = e.GetPosition(this);
        var (cx, cy) = WebMercator.ToPixels(_centre, _zoom);
        _centre = WebMercator.FromPixels(cx - (at.X - from.X), cy - (at.Y - from.Y), _zoom);
        _dragFrom = at;
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_dragFrom is null)
            return;
        _dragFrom = null;
        e.Pointer.Capture(null);
        CentreChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        Zoom = _zoom + (e.Delta.Y > 0 ? 1 : -1);
        e.Handled = true;
    }
}
