using System.Globalization;
using System.Xml.Linq;
using SkiaSharp;

namespace PzMapWizard.Core.Projects;

/// <summary>What <see cref="MapPictures.Make"/> wrote, and which cells had no WorldEd picture.</summary>
public sealed record MapPicturesResult(IReadOnlyList<string> Written, IReadOnlyList<CellPos> MissingCells);

/// <summary>
/// Builds a map's Workshop preview, mod poster and in-game thumbnail from the
/// cell pictures WorldEd already draws (its "Show Thumbnail" images in each
/// cell's .pzeditor folder), laid out as the map looks in WorldEd's world view.
/// </summary>
public static class MapPictures
{
    /// <summary>A WorldEd project, read just far enough to find its cells and output folder.</summary>
    public sealed record Project(string ProjectFile, int Width, int Height,
        IReadOnlyList<(CellPos Cell, string MapFile)> Cells, string? MapFolder);

    public static Project ReadProject(string projectFile)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(projectFile))!;
        var world = XDocument.Load(projectFile).Root ?? throw new InvalidDataException("The project file is empty.");
        static int Int(XElement e, string name) =>
            int.Parse((string?)e.Attribute(name) ?? "0", CultureInfo.InvariantCulture);

        var cells = world.Elements("cell")
            .Where(c => !string.IsNullOrWhiteSpace((string?)c.Attribute("map")))
            .Select(c => (new CellPos(Int(c, "x"), Int(c, "y")),
                Path.GetFullPath(Path.Combine(dir, ((string)c.Attribute("map")!).Replace('\\', '/')))))
            .ToList();

        var export = (string?)world.Element("GenerateLots")?.Element("exportdir")?.Attribute("path");
        var mapFolder = string.IsNullOrWhiteSpace(export) ? null : Path.GetFullPath(Path.Combine(dir, export));
        return new Project(projectFile, Int(world, "width"), Int(world, "height"), cells, mapFolder);
    }

    /// <summary>Where WorldEd keeps a cell's picture when no shared thumbnails folder is set.</summary>
    public static string ThumbnailPath(string mapFile) =>
        Path.Combine(Path.GetDirectoryName(mapFile)!, ".pzeditor", Path.GetFileNameWithoutExtension(mapFile) + ".png");

    /// <summary>
    /// Writes preview.png (Workshop), the mod poster and the map's thumb.png.
    /// Cells without a WorldEd picture are drawn as plain ground and reported.
    /// </summary>
    public static MapPicturesResult Make(string projectFile, string? title = null)
    {
        var project = ReadProject(projectFile);
        if (project.MapFolder is null)
            throw new InvalidDataException("The project has no Generate Lots output folder set.");
        title ??= MapTitle(Path.Combine(project.MapFolder, "map.info")) ?? Path.GetFileName(project.MapFolder);

        var missing = new List<CellPos>();
        using var composed = Compose(project, missing);

        var written = new List<string>();
        var map = project.MapFolder;
        Save(Framed(composed, 256, null), Path.Combine(map, "thumb.png"), written);

        // map folder = <mod>/common/media/maps/<id>
        var mod = Ancestor(map, 4);
        if (mod is not null && Directory.Exists(Path.Combine(mod, "42")))
        {
            var poster = PosterName(Path.Combine(mod, "42", "mod.info")) ?? "poster.png";
            Save(Framed(composed, 512, title), Path.Combine(mod, "42", poster), written);

            // mod = <item>/Contents/mods/<id>
            var item = Ancestor(mod, 3);
            if (item is not null && string.Equals(Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(mod))), "Contents",
                    StringComparison.OrdinalIgnoreCase))
                Save(Framed(composed, 512, title), Path.Combine(item, "preview.png"), written);
        }

        return new MapPicturesResult(written, missing);
    }

    /// <summary>Base size of one cell's ground diamond in the composed picture.</summary>
    internal const int CellPictureWidth = 512;

    internal static SKBitmap Compose(Project project, List<CellPos> missing)
    {
        const int w = CellPictureWidth, h = CellPictureWidth / 2;
        var cells = project.Cells.OrderBy(c => c.Cell.X + c.Cell.Y).ThenBy(c => c.Cell.X).ToList();
        if (cells.Count == 0)
            throw new InvalidDataException("The project has no cells.");

        // Load and scale every cell picture to a 512-wide diamond first, so the canvas can be sized.
        var pictures = new List<(CellPos Cell, SKBitmap Bitmap)>();
        try
        {
            foreach (var (cell, mapFile) in cells)
            {
                SKBitmap? bitmap = null;
                var thumb = ThumbnailPath(mapFile);
                if (File.Exists(thumb))
                {
                    using var original = SKBitmap.Decode(thumb);
                    if (original is not null && original.Width > 0)
                    {
                        var height = (int)Math.Round(original.Height * (double)w / original.Width);
                        bitmap = original.Resize(new SKImageInfo(w, Math.Max(height, h)), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
                    }
                }
                if (bitmap is null)
                {
                    missing.Add(cell);
                    bitmap = PlainDiamond(w, h);
                }
                pictures.Add((cell, bitmap));
            }

            // Bottom tip of a cell's ground diamond, relative to cell 0,0's top tip.
            static (float X, float Y) Bottom(CellPos c) => ((c.X - c.Y) * w / 2f, (c.X + c.Y + 2) * h / 2f);
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            foreach (var (cell, bitmap) in pictures)
            {
                var (bx, by) = Bottom(cell);
                minX = Math.Min(minX, bx - w / 2f);
                maxX = Math.Max(maxX, bx + w / 2f);
                minY = Math.Min(minY, by - bitmap.Height);
                maxY = Math.Max(maxY, by);
            }

            var result = new SKBitmap((int)Math.Ceiling(maxX - minX), (int)Math.Ceiling(maxY - minY), SKColorType.Bgra8888, SKAlphaType.Premul);
            using var canvas = new SKCanvas(result);
            canvas.Clear(SKColors.Transparent);
            foreach (var (cell, bitmap) in pictures)
            {
                var (bx, by) = Bottom(cell);
                canvas.DrawBitmap(bitmap, bx - w / 2f - minX, by - bitmap.Height - minY);
            }
            return result;
        }
        finally
        {
            foreach (var (_, bitmap) in pictures)
                bitmap.Dispose();
        }
    }

    private static SKBitmap PlainDiamond(int w, int h)
    {
        var bitmap = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);
        using var path = new SKPath();
        path.MoveTo(w / 2f, 0);
        path.LineTo(w, h / 2f);
        path.LineTo(w / 2f, h);
        path.LineTo(0, h / 2f);
        path.Close();
        using var paint = new SKPaint { Color = new SKColor(0x5A, 0x6B, 0x3C), IsAntialias = true };
        canvas.DrawPath(path, paint);
        return bitmap;
    }

    /// <summary>The map centred on a dark square, with an optional title strip along the bottom.</summary>
    internal static SKBitmap Framed(SKBitmap map, int size, string? title)
    {
        var bitmap = new SKBitmap(size, size, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(new SKColor(0x1F, 0x23, 0x1E));

        var banner = title is null ? 0 : size / 7f;
        var margin = size / 24f;
        var room = new SKRect(margin, margin, size - margin, size - margin - banner);
        var scale = Math.Min(room.Width / map.Width, room.Height / map.Height);
        var dw = map.Width * scale;
        var dh = map.Height * scale;
        var dest = SKRect.Create(room.MidX - dw / 2, room.MidY - dh / 2, dw, dh);
        using (var image = SKImage.FromBitmap(map))
            canvas.DrawImage(image, dest, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));

        if (title is not null)
        {
            using var strip = new SKPaint { Color = new SKColor(0, 0, 0, 170) };
            canvas.DrawRect(0, size - banner, size, banner, strip);
            using var font = new SKFont(SKTypeface.Default, banner * 0.5f);
            using var text = new SKPaint { Color = new SKColor(0xEE, 0xE8, 0xD8), IsAntialias = true };
            var width = font.MeasureText(title);
            if (width > size - 2 * margin)
                font.Size *= (size - 2 * margin) / width;
            canvas.DrawText(title, size / 2f, size - banner / 2f + font.Size / 3f, SKTextAlign.Center, font, text);
        }
        return bitmap;
    }

    private static void Save(SKBitmap bitmap, string path, List<string> written)
    {
        using (bitmap)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            using var file = File.Create(path);
            data.SaveTo(file);
        }
        written.Add(path);
    }

    private static string? Ancestor(string path, int levels)
    {
        string? current = path;
        for (var i = 0; i < levels && current is not null; i++)
            current = Path.GetDirectoryName(current);
        return current;
    }

    private static string? MapTitle(string mapInfo)
    {
        if (!File.Exists(mapInfo))
            return null;
        var line = File.ReadLines(mapInfo).FirstOrDefault(l => l.TrimStart().StartsWith("title=", StringComparison.OrdinalIgnoreCase));
        var title = line?[(line.IndexOf('=') + 1)..].Trim();
        return string.IsNullOrEmpty(title) ? null : title;
    }

    private static string? PosterName(string modInfo)
    {
        if (!File.Exists(modInfo))
            return null;
        foreach (var line in File.ReadLines(modInfo))
        {
            var eq = line.IndexOf('=');
            if (eq > 0 && line[..eq].Trim().Equals("poster", StringComparison.OrdinalIgnoreCase))
            {
                var name = line[(eq + 1)..].Trim();
                // Only a plain file name next to mod.info; never write outside the mod.
                return name.Length > 0 && Path.GetFileName(name) == name ? name : null;
            }
        }
        return null;
    }
}
