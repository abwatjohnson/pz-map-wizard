using System.Text.RegularExpressions;
using PzMapWizard.Core.Game;

namespace PzMapWizard.Core.Projects;

/// <summary>A world cell position on the Build 42 256x256 grid.</summary>
public readonly record struct CellPos(int X, int Y)
{
    public override string ToString() => $"{X},{Y}";
}

/// <summary>Which world cells a map already uses, read from its compiled lot files.</summary>
public static partial class MapCells
{
    [GeneratedRegex(@"^(-?\d+)_(-?\d+)\.lotheader$", RegexOptions.IgnoreCase)]
    private static partial Regex LotHeaderName();

    /// <summary>The cells covered by X_Y.lotheader files in one map folder.</summary>
    public static HashSet<CellPos> ReadCells(string mapFolder)
    {
        var cells = new HashSet<CellPos>();
        if (!Directory.Exists(mapFolder))
            return cells;
        foreach (var file in Directory.EnumerateFiles(mapFolder, "*.lotheader"))
        {
            var match = LotHeaderName().Match(Path.GetFileName(file));
            if (match.Success)
                cells.Add(new CellPos(int.Parse(match.Groups[1].Value), int.Parse(match.Groups[2].Value)));
        }
        return cells;
    }

    /// <summary>The cells used by the vanilla Build 42 world map.</summary>
    public static HashSet<CellPos> VanillaCells(GameInstall game) =>
        ReadCells(Path.Combine(game.MapsPath, "Muldraugh, KY"));

    /// <summary>
    /// Map folders of installed mods: media/maps/* under any mods folder given,
    /// including Build 42's common/ and 42/ subfolders.
    /// </summary>
    public static IEnumerable<(string MapName, string Folder)> FindModMaps(IEnumerable<string> modRoots)
    {
        foreach (var root in modRoots.Where(Directory.Exists))
        {
            IEnumerable<string> mapsFolders;
            try
            {
                mapsFolders = Directory.EnumerateDirectories(root, "maps", new EnumerationOptions
                {
                    RecurseSubdirectories = true,
                    MaxRecursionDepth = 6,
                    IgnoreInaccessible = true,
                }).Where(d => string.Equals(Path.GetFileName(Path.GetDirectoryName(d)), "media",
                    StringComparison.OrdinalIgnoreCase)).ToList();
            }
            catch (IOException)
            {
                continue;
            }

            foreach (var maps in mapsFolders)
            foreach (var map in Directory.EnumerateDirectories(maps))
                yield return (Path.GetFileName(map), map);
        }
    }

    /// <summary>The cells a new map at <paramref name="origin"/> of the given size would use.</summary>
    public static IEnumerable<CellPos> Footprint(CellPos origin, int width, int height)
    {
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
                yield return new CellPos(origin.X + x, origin.Y + y);
    }
}
