using System.Globalization;
using System.Text.RegularExpressions;
using PzMapWizard.Core.Game;
using SkiaSharp;

namespace PzMapWizard.Core.Conversion;

/// <summary>
/// Which tile sets Build 42 knows, and which of them the mapping tools have a
/// picture for.
/// </summary>
/// <remarks>
/// A few tile sets the game still uses have no picture in its texture packs:
/// the old trees and ground cover (vegetation_trees_01, vegetation_groundcover_01)
/// and jumbo_tree_01, which the game swaps for its own trees when it loads the
/// map. The game's own Build 42 map uses them, but WorldEd refuses to export a
/// map whose tile sets have no picture. The fix is a blank picture of the right
/// size in the Tiles folder: WorldEd then exports the tiles and the game draws them.
/// </remarks>
public sealed partial class TileSetCatalog
{
    /// <summary>Subfolder of Tiles/2x for the blank pictures, so they're easy to spot and remove.</summary>
    public const string BlankFolderName = "pzmw-blank";

    /// <summary>WorldEd turns this one into the game's jumbo trees; the game's own map uses it.</summary>
    private static readonly string[] AlwaysKnown = { "jumbo_tree_01" };

    [GeneratedRegex(@"file\s*=\s*(\S+)\s*\r?\n\s*size\s*=\s*(\d+)\s*,\s*(\d+)")]
    private static partial Regex DefinitionEntry();

    private readonly HashSet<string> _known;
    private readonly HashSet<string> _pictures;
    private readonly Dictionary<string, (int Columns, int Rows)> _sizes;

    private TileSetCatalog(HashSet<string> known, HashSet<string> pictures, Dictionary<string, (int, int)> sizes)
    {
        _known = known;
        _pictures = pictures;
        _sizes = sizes;
    }

    /// <summary>True when the game's tile definitions were found, so unknown tile sets can be told apart.</summary>
    public bool HasDefinitions { get; private init; }

    public static TileSetCatalog Load(GameInstall game, string tilesDirectory)
    {
        var pictures = Directory.Exists(tilesDirectory)
            ? Directory.EnumerateFiles(tilesDirectory, "*.png", SearchOption.AllDirectories)
                .Select(Path.GetFileNameWithoutExtension).OfType<string>()
                .Where(n => n != Packs.TileUnpacker.MarkerFileName[..^4])
                .ToHashSet(StringComparer.Ordinal)
            : new HashSet<string>(StringComparer.Ordinal);

        var known = new HashSet<string>(AlwaysKnown, StringComparer.Ordinal);
        var sizes = new Dictionary<string, (int, int)>(StringComparer.Ordinal);
        var definitions = Path.Combine(game.MediaPath, "tile_definitions");
        var files = Directory.Exists(definitions)
            ? Directory.EnumerateFiles(definitions, "*.tiles.txt").ToList()
            : new List<string>();
        foreach (var file in files)
        {
            foreach (Match match in DefinitionEntry().Matches(File.ReadAllText(file)))
            {
                var name = match.Groups[1].Value;
                known.Add(name);
                sizes.TryAdd(name, (int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture),
                                    int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture)));
            }
        }

        return new TileSetCatalog(known, pictures, sizes) { HasDefinitions = files.Count > 0 };
    }

    /// <summary>True when Build 42 knows the tile set (or, without the game's definitions, the tools have its picture).</summary>
    public bool IsKnown(string name) => _pictures.Contains(name) || (HasDefinitions && _known.Contains(name));

    /// <summary>True when the mapping tools have a picture for the tile set.</summary>
    public bool HasPicture(string name) => _pictures.Contains(name);

    /// <summary>
    /// Writes a blank, see-through picture for a tile set the game knows but the
    /// tools have no picture for, sized like the game's own (128 x 256 per tile at 2x).
    /// Returns the file written.
    /// </summary>
    public string WriteBlankPicture(string tilesDirectory, string name)
    {
        var (columns, rows) = _sizes.TryGetValue(name, out var size) ? size : (8, 8);
        var folder = Path.Combine(tilesDirectory, "2x", BlankFolderName);
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, name + ".png");
        using var bitmap = new SKBitmap(columns * 128, rows * 256, SKColorType.Bgra8888, SKAlphaType.Premul);
        bitmap.Erase(SKColors.Transparent);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        using (var file = File.Create(path))
            data.SaveTo(file);
        _pictures.Add(name);
        return path;
    }
}
