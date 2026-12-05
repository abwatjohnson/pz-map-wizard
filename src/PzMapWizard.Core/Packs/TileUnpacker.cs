using System.Text.Json;
using PzMapWizard.Core.Game;

namespace PzMapWizard.Core.Packs;

/// <summary>
/// Builds the mapping Tiles folder from the game's own texture packs, so
/// mappers don't have to find or download tile sheets.
/// </summary>
public static class TileUnpacker
{
    /// <summary>
    /// The game packs that hold map tiles, and the Tiles/2x subfolder each one's
    /// sheets go into. PZ Mapping Tools' Tilesets.txt names sheets by the pack
    /// they come from, such as "Tiles2x.pack/advertising_01" or
    /// "Overlays2x.pack/appliances_01", and ".floor" packs share their main
    /// pack's folder. Listed in priority order: the first pack wins when two
    /// hold the same tile.
    /// </summary>
    public static readonly IReadOnlyList<(string FileName, string Subfolder)> MapTilePacks = new[]
    {
        ("Tiles2x.pack", "Tiles2x.pack"),
        ("Tiles2x.floor.pack", "Tiles2x.pack"),
        ("Overlays2x.pack", "Overlays2x.pack"),
        ("JumboTrees2x.pack", "JumboTrees2x.pack"),
        ("JumboTreesBigs2x.pack", "JumboTreesBigs2x.pack"),
        ("B42ChunkCaching2x.pack", "B42ChunkCaching2x.pack"),
        ("B42ChunkCaching2x.floor.pack", "B42ChunkCaching2x.pack"),
    };

    public const string ManifestFileName = "pzmw-unpack.json";

    /// <summary>
    /// PZ Mapping Tools only accept a Tiles folder on start-up if a PNG sits
    /// directly in Tiles, Tiles/1x, Tiles/2x or Tiles/custom (isTilesPath in
    /// portablesettings.h), even though they find sheets in nested pack folders.
    /// The sheets go into nested pack folders, so this tiny transparent marker
    /// keeps the start-up check happy. No map references it.
    /// </summary>
    public const string MarkerFileName = "pzmw_tiles_folder_marker.png";

    public sealed record PackStamp(string FileName, long Size, DateTime LastWriteUtc);

    public sealed record Manifest(int Format, string GameRoot, List<PackStamp> Packs, int Sheets);

    /// <summary>The packs found in this install, in priority order.</summary>
    public static IReadOnlyList<PackSource> FindPacks(GameInstall game) =>
        MapTilePacks
            .Select(p => new PackSource(Path.Combine(game.TexturePacksPath, p.FileName), p.Subfolder))
            .Where(p => File.Exists(p.PackPath))
            .ToList();

    /// <summary>
    /// True when <paramref name="tilesDirectory"/> was already built from these
    /// exact pack files, so a game update is the only reason to run again.
    /// </summary>
    public static bool IsUpToDate(GameInstall game, string tilesDirectory)
    {
        var manifest = ReadManifest(tilesDirectory);
        if (manifest is null)
            return false;
        var current = Stamp(FindPacks(game));
        return current.Count > 0 && current.SequenceEqual(manifest.Packs);
    }

    /// <summary>
    /// Writes tile sheets into tilesDirectory/2x and records which pack files
    /// they came from. Skips the work when nothing changed, unless forced.
    /// </summary>
    public static UnpackResult? Unpack(
        GameInstall game,
        string tilesDirectory,
        bool force = false,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var packs = FindPacks(game);
        if (packs.Count == 0)
            throw new FileNotFoundException($"No tile packs found in {game.TexturePacksPath}.");

        if (!force && IsUpToDate(game, tilesDirectory))
            return null;

        var output = Path.Combine(tilesDirectory, "2x");
        Directory.CreateDirectory(output);
        var result = TileSheetBuilder.Build(packs, output, progress, cancellationToken);
        WriteMarker(Path.Combine(output, MarkerFileName));

        var manifest = new Manifest(1, game.RootPath, Stamp(packs), result.SheetsWritten);
        File.WriteAllText(Path.Combine(tilesDirectory, ManifestFileName),
            JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }));
        return result;
    }

    private static void WriteMarker(string path)
    {
        if (File.Exists(path))
            return;
        using var bitmap = new SkiaSharp.SKBitmap(1, 1, SkiaSharp.SKColorType.Bgra8888, SkiaSharp.SKAlphaType.Premul);
        bitmap.Erase(SkiaSharp.SKColors.Transparent);
        using var image = SkiaSharp.SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        using var file = File.Create(path);
        data.SaveTo(file);
    }

    public static Manifest? ReadManifest(string tilesDirectory)
    {
        var path = Path.Combine(tilesDirectory, ManifestFileName);
        if (!File.Exists(path))
            return null;
        try
        {
            return JsonSerializer.Deserialize<Manifest>(File.ReadAllText(path));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static List<PackStamp> Stamp(IEnumerable<PackSource> packs) =>
        packs.Select(p =>
        {
            var info = new FileInfo(p.PackPath);
            return new PackStamp(info.Name, info.Length, info.LastWriteTimeUtc);
        }).ToList();
}
