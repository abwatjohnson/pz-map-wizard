using System.Globalization;
using System.Text.RegularExpressions;

namespace PzMapWizard.Core.Conversion;

/// <summary>A Build 41 map found in a mod.</summary>
/// <param name="Title">The mod's name, such as "Louisville Riverboat".</param>
/// <param name="ModId">The mod's id from mod.info.</param>
/// <param name="Author">The author named in mod.info, or empty.</param>
/// <param name="MapFolder">The folder with X_Y.lotheader, world_X_Y.lotpack and spawnpoints.lua.</param>
/// <param name="Cells">Build 41 (300x300) cells the map covers.</param>
/// <param name="HasBuild42Version">True when the same mod already ships a Build 42 map.</param>
/// <param name="OwnTilePacks">Tile picture packs the mod brings with it (media/texturepacks/*.pack).</param>
public sealed record OldMap(
    string Title,
    string ModId,
    string Author,
    string MapFolder,
    IReadOnlyList<(int X, int Y)> Cells,
    bool HasBuild42Version,
    IReadOnlyList<string> OwnTilePacks)
{
    /// <summary>Maps with their own tile pictures can't be converted yet: their tiles would need moving to Build 42 too.</summary>
    public bool HasOwnTiles => OwnTilePacks.Count > 0;

    public string Describe() =>
        Cells.Count == 1 ? $"{Title} (1 cell)" : $"{Title} ({Cells.Count} cells)";
}

/// <summary>Finds Build 41 maps in installed and subscribed mods.</summary>
public static partial class OldMaps
{
    public const int Build41CellSize = 300;

    [GeneratedRegex(@"^(-?\d+)_(-?\d+)\.lotheader$", RegexOptions.IgnoreCase)]
    private static partial Regex LotHeaderName();

    /// <summary>
    /// Every Build 41 map under the given mod roots (Workshop content folders,
    /// Zomboid/mods and so on). Build 41 maps live in mods/&lt;mod&gt;/media/maps;
    /// Build 42 ones in common/ or 42/ beside it.
    /// </summary>
    public static IReadOnlyList<OldMap> Find(IEnumerable<string> modRoots)
    {
        var found = new List<OldMap>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in modRoots.Where(Directory.Exists))
        {
            IEnumerable<string> infos;
            try
            {
                infos = Directory.EnumerateFiles(root, "mod.info", new EnumerationOptions
                {
                    RecurseSubdirectories = true,
                    MaxRecursionDepth = 4,
                    IgnoreInaccessible = true,
                }).ToList();
            }
            catch (IOException)
            {
                continue;
            }

            foreach (var info in infos)
            {
                var mod = Path.GetDirectoryName(info)!;
                // Skip Build 42 mod.info copies in common/ and 42/: the mod folder is their parent.
                var leaf = Path.GetFileName(mod);
                if (leaf.Equals("common", StringComparison.OrdinalIgnoreCase) || leaf.StartsWith("42", StringComparison.Ordinal))
                    continue;
                var maps = Path.Combine(mod, "media", "maps");
                if (!Directory.Exists(maps))
                    continue;
                foreach (var map in Directory.EnumerateDirectories(maps))
                {
                    if (!seen.Add(Path.GetFullPath(map)))
                        continue;
                    var old = FromFolder(map);
                    if (old is not null)
                        found.Add(old);
                }
            }
        }
        return found.OrderBy(m => m.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>
    /// Reads one Build 41 map folder. Returns null when the folder has no
    /// Build 41 lot files.
    /// </summary>
    public static OldMap? FromFolder(string mapFolder)
    {
        if (!Directory.Exists(mapFolder))
            return null;
        var cells = new List<(int, int)>();
        foreach (var file in Directory.EnumerateFiles(mapFolder, "*.lotheader"))
        {
            var match = LotHeaderName().Match(Path.GetFileName(file));
            if (match.Success && IsBuild41Header(file))
                cells.Add((int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture),
                           int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture)));
        }
        if (cells.Count == 0)
            return null;

        // mods/<mod>/media/maps/<map> -> mods/<mod>
        var mod = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(mapFolder))!)!)!;
        var info = ReadInfo(Path.Combine(mod, "mod.info"));
        var mapInfo = ReadInfo(Path.Combine(mapFolder, "map.info"));
        var title = info.GetValueOrDefault("name") ?? mapInfo.GetValueOrDefault("title") ?? Path.GetFileName(mapFolder);
        var hasB42 = new[] { "common", "42" }
            .Select(v => Path.Combine(mod, v, "media", "maps"))
            .Any(d => Directory.Exists(d) &&
                      Directory.EnumerateFiles(d, "*.lotheader", SearchOption.AllDirectories).Any());

        var packsFolder = Path.Combine(mod, "media", "texturepacks");
        var packs = Directory.Exists(packsFolder)
            ? Directory.EnumerateFiles(packsFolder, "*.pack").Select(Path.GetFileName).OfType<string>().OrderBy(n => n).ToList()
            : new List<string>();

        return new OldMap(title, info.GetValueOrDefault("id") ?? Path.GetFileName(mod),
            info.GetValueOrDefault("author") ?? "", Path.GetFullPath(mapFolder),
            cells.OrderBy(c => c.Item2).ThenBy(c => c.Item1).ToList(), hasB42, packs);
    }

    /// <summary>Build 41 lot headers have no "LOTH" signature; Build 42 ones start with it.</summary>
    private static bool IsBuild41Header(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            Span<byte> magic = stackalloc byte[4];
            return stream.Read(magic) == 4 && !(magic[0] == 'L' && magic[1] == 'O' && magic[2] == 'T' && magic[3] == 'H');
        }
        catch (IOException)
        {
            return false;
        }
    }

    internal static Dictionary<string, string> ReadInfo(string path)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(path))
            return values;
        foreach (var line in File.ReadLines(path))
        {
            var eq = line.IndexOf('=');
            if (eq <= 0)
                continue;
            var key = line[..eq].Trim();
            if (!values.ContainsKey(key))
                values[key] = line[(eq + 1)..].Trim();
        }
        return values;
    }
}
