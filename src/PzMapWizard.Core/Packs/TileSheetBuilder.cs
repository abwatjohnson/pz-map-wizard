// Sheet layout follows PZ Mapping Tools' "One reconstructed sheet per tileset"
// extractor (TileZed/src/tiled/packextractdialog.cpp, GPL).
using SkiaSharp;

namespace PzMapWizard.Core.Packs;

/// <summary>A pack to unpack and the folder under Tiles/2x its sheets go into.</summary>
public sealed record PackSource(string PackPath, string Subfolder = "");

/// <summary>What an unpack run did.</summary>
public sealed record UnpackResult(int SheetsWritten, int TilesPlaced, int DuplicateTiles, int UnparseableTextures);

/// <summary>
/// Rebuilds TileZed tile sheets from game packs: every sprite named
/// tileset_N goes into cell N of tileset.png, eight cells per row, each cell
/// 128x256 (2x scale) or larger if a sprite needs it.
/// </summary>
public static class TileSheetBuilder
{
    public const int Columns = 8;
    public const int CellWidth = 128;
    public const int CellHeight = 256;
    private const int PageCacheSize = 48;

    private sealed record Placement(PackFile Pack, int PageIndex, PackTexture Texture, int Index);

    /// <summary>
    /// Writes one PNG per tileset into <paramref name="outputDirectory"/>
    /// (normally Tiles/2x). When the same tile appears in more than one pack,
    /// the first pack listed wins.
    /// </summary>
    public static UnpackResult Build(
        IEnumerable<PackSource> sources,
        string outputDirectory,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var sheets = new Dictionary<string, Dictionary<int, Placement>>(StringComparer.OrdinalIgnoreCase);
        var duplicates = 0;
        var unparseable = 0;

        foreach (var source in sources)
        {
            progress?.Report($"Reading {Path.GetFileName(source.PackPath)}");
            var pack = PackFile.Open(source.PackPath);
            for (var pageIndex = 0; pageIndex < pack.Pages.Count; pageIndex++)
            {
                foreach (var texture in pack.Pages[pageIndex].Textures)
                {
                    if (!TileName.TryParse(texture.Name, out var tileset, out var index))
                    {
                        unparseable++;
                        continue;
                    }
                    var key = SafeRelativePath(source.Subfolder, tileset);
                    if (key is null)
                    {
                        unparseable++;
                        continue;
                    }
                    if (!sheets.TryGetValue(key, out var cells))
                        sheets[key] = cells = new Dictionary<int, Placement>();
                    if (!cells.TryAdd(index, new Placement(pack, pageIndex, texture, index)))
                        duplicates++;
                }
            }
        }

        // Work through sheets in atlas order so pages stay in the cache.
        var ordered = sheets
            .OrderBy(s => s.Value.Values.Min(p => p.Pack.FilePath), StringComparer.Ordinal)
            .ThenBy(s => s.Value.Values.Min(p => p.PageIndex))
            .ToList();

        using var cache = new PageCache(PageCacheSize);
        var written = 0;
        var placed = 0;
        var options = new ParallelOptions
        {
            CancellationToken = cancellationToken,
            MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1),
        };
        Parallel.ForEach(ordered, options, sheet =>
        {
            var cells = sheet.Value.Values.ToList();
            WriteSheet(sheet.Key, cells, outputDirectory, cache);
            Interlocked.Add(ref placed, cells.Count);
            var done = Interlocked.Increment(ref written);
            if (done % 25 == 0 || done == ordered.Count)
                progress?.Report($"Wrote {done} of {ordered.Count} tile sheets");
        });

        return new UnpackResult(written, placed, duplicates, unparseable);
    }

    private static void WriteSheet(string relativePath, List<Placement> cells, string outputDirectory, PageCache cache)
    {
        var cellWidth = Math.Max(CellWidth, cells.Max(c => c.Texture.CanvasWidth));
        var cellHeight = Math.Max(CellHeight, cells.Max(c => c.Texture.CanvasHeight));
        var rows = cells.Max(c => c.Index) / Columns + 1;

        var info = new SKImageInfo(Columns * cellWidth, rows * cellHeight, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var sheet = new SKBitmap(info);
        sheet.Erase(SKColors.Transparent);
        using (var canvas = new SKCanvas(sheet))
        using (var paint = new SKPaint { BlendMode = SKBlendMode.Src })
        {
            foreach (var group in cells.GroupBy(c => (c.Pack, c.PageIndex)))
            {
                var page = cache.Lease(group.Key.Pack, group.Key.PageIndex);
                try
                {
                    foreach (var cell in group)
                    {
                        var t = cell.Texture;
                        var left = cell.Index % Columns * cellWidth + t.OffsetX;
                        var top = cell.Index / Columns * cellHeight + t.OffsetY;
                        canvas.DrawBitmap(page,
                            SKRect.Create(t.X, t.Y, t.Width, t.Height),
                            SKRect.Create(left, top, t.Width, t.Height),
                            paint);
                    }
                }
                finally
                {
                    cache.Release(page);
                }
            }
        }

        var path = Path.Combine(outputDirectory, relativePath + ".png");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        using (var image = SKImage.FromBitmap(sheet))
        using (var data = image.Encode(SKEncodedImageFormat.Png, 100))
        using (var file = File.Create(temp))
        {
            data.SaveTo(file);
        }
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>
    /// Builds subfolder/tileset as a relative path, refusing names that could
    /// escape the output folder or aren't valid file names.
    /// </summary>
    internal static string? SafeRelativePath(string subfolder, string tileset)
    {
        var parts = new List<string>();
        foreach (var part in (subfolder + "/" + tileset).Split('/', '\\'))
        {
            if (part.Length == 0)
                continue;
            if (part is "." or ".." || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                part.IndexOfAny(new[] { ':', '*', '?', '"', '<', '>', '|' }) >= 0)
            {
                return null;
            }
            parts.Add(part);
        }
        return parts.Count == 0 ? null : Path.Combine(parts.ToArray());
    }

    /// <summary>
    /// Keeps recently decoded atlas pages so each page is decoded about once.
    /// Pages are leased while a sheet draws from them, and an evicted page is
    /// freed once no sheet is using it.
    /// </summary>
    private sealed class PageCache : IDisposable
    {
        private sealed class Entry
        {
            public required PackFile Pack;
            public required int Page;
            public required SKBitmap Bitmap;
            public int Leases;
            public bool Evicted;
        }

        private readonly int _capacity;
        private readonly object _lock = new();
        private readonly LinkedList<Entry> _entries = new();

        public PageCache(int capacity) => _capacity = capacity;

        public SKBitmap Lease(PackFile pack, int pageIndex)
        {
            lock (_lock)
            {
                for (var node = _entries.First; node is not null; node = node.Next)
                {
                    if (ReferenceEquals(node.Value.Pack, pack) && node.Value.Page == pageIndex)
                    {
                        _entries.Remove(node);
                        _entries.AddFirst(node);
                        node.Value.Leases++;
                        return node.Value.Bitmap;
                    }
                }
            }

            var bitmap = SKBitmap.Decode(pack.ReadPagePng(pack.Pages[pageIndex]))
                ?? throw new InvalidDataException(
                    $"Page {pack.Pages[pageIndex].Name} in {pack.FilePath} is not a valid PNG.");

            lock (_lock)
            {
                _entries.AddFirst(new Entry { Pack = pack, Page = pageIndex, Bitmap = bitmap, Leases = 1 });
                while (_entries.Count > _capacity)
                {
                    var last = _entries.Last!.Value;
                    _entries.RemoveLast();
                    last.Evicted = true;
                    if (last.Leases == 0)
                        last.Bitmap.Dispose();
                    else
                        _leasedEvicted.Add(last);
                }
            }
            return bitmap;
        }

        public void Release(SKBitmap bitmap)
        {
            lock (_lock)
            {
                var entry = _entries.FirstOrDefault(e => ReferenceEquals(e.Bitmap, bitmap))
                    ?? _leasedEvicted.FirstOrDefault(e => ReferenceEquals(e.Bitmap, bitmap));
                if (entry is null)
                    return;
                entry.Leases--;
                if (entry.Evicted && entry.Leases == 0)
                {
                    _leasedEvicted.Remove(entry);
                    entry.Bitmap.Dispose();
                }
            }
        }

        private readonly List<Entry> _leasedEvicted = new();

        public void Dispose()
        {
            foreach (var entry in _entries.Concat(_leasedEvicted))
                entry.Bitmap.Dispose();
        }
    }
}
