using System.Globalization;
using System.Text.RegularExpressions;
using PzMapWizard.Core.Game;

namespace PzMapWizard.Core.Projects;

public enum FindingLevel
{
    Ok,
    Warning,
    Problem,
}

/// <summary>
/// One result of checking a map mod, in plain language. <paramref name="InsideMap"/>
/// marks findings about what's built in the map (doors, rooms, floors), which are worth
/// fixing but don't stop the map from loading or uploading.
/// </summary>
public sealed record MapFinding(FindingLevel Level, string Message, bool InsideMap = false);

/// <summary>
/// Checks a Build 42 map mod before it is published: the files the game needs,
/// that Generate Lots has run, zombie amounts, spawn points, overlapping cells
/// and Workshop pictures.
/// </summary>
public static partial class MapChecker
{
    /// <summary>The zombie amount bytes at the end of a Build 42 .lotheader: one per 8x8 chunk.</summary>
    public const int ZombieBytesPerCell = 32 * 32;

    [GeneratedRegex(@"posX\s*=\s*(-?\d+)\s*,\s*posY\s*=\s*(-?\d+)")]
    private static partial Regex AbsoluteSpawn();

    [GeneratedRegex(@"worldX\s*=")]
    private static partial Regex CellRelativeSpawn();

    /// <summary>
    /// With <paramref name="checkPreview"/> false the Workshop picture is left
    /// to <see cref="WorkshopPrep"/>, which can also fix it.
    /// Accepts a Workshop item folder (Workshop/&lt;id&gt;), its Contents/mods/&lt;id&gt; folder,
    /// or a plain mods/&lt;id&gt; folder.
    /// </summary>
    public static IReadOnlyList<MapFinding> Check(string folder, GameInstall? game, IEnumerable<string> modRoots, bool checkPreview = true)
    {
        var findings = new List<MapFinding>();
        void Ok(string m) => findings.Add(new MapFinding(FindingLevel.Ok, m));
        void Warn(string m) => findings.Add(new MapFinding(FindingLevel.Warning, m));
        void Problem(string m) => findings.Add(new MapFinding(FindingLevel.Problem, m));
        void Add(MapFinding f) => findings.Add(f);

        if (!Directory.Exists(folder))
        {
            Problem($"The folder {folder} doesn't exist.");
            return findings;
        }

        string? workshopItem = null;
        var mods = new List<string>();
        var contentsMods = Path.Combine(folder, "Contents", "mods");
        if (Directory.Exists(contentsMods))
        {
            workshopItem = folder;
            mods.AddRange(Directory.GetDirectories(contentsMods));
        }
        else if (File.Exists(Path.Combine(folder, "42", "mod.info")) || File.Exists(Path.Combine(folder, "mod.info"))
                 || Directory.Exists(Path.Combine(folder, "common")))
        {
            mods.Add(folder);
            var parent = Path.GetDirectoryName(folder);
            if (parent is not null && string.Equals(Path.GetFileName(parent), "mods", StringComparison.OrdinalIgnoreCase)
                && string.Equals(Path.GetFileName(Path.GetDirectoryName(parent)), "Contents", StringComparison.OrdinalIgnoreCase))
                workshopItem = Path.GetDirectoryName(Path.GetDirectoryName(parent));
        }

        if (mods.Count == 0)
        {
            Problem("This doesn't look like a mod folder. Choose the map's folder inside Zomboid\\Workshop.");
            return findings;
        }

        var roots = modRoots.ToList();
        var defs = new Lazy<TileDefinitions?>(() => game is null ? null : TileDefinitions.LoadGame(game));
        var convertedFrom = workshopItem is null ? null : ConvertedFrom(workshopItem);
        foreach (var mod in mods)
            CheckMod(mod, game, roots, defs, convertedFrom, Ok, Warn, Problem, Add);

        if (workshopItem is not null && checkPreview)
        {
            var preview = Path.Combine(workshopItem, "preview.png");
            switch (WorkshopPrep.CheckPreview(preview))
            {
                case WorkshopPrep.PreviewState.Missing:
                    Problem("preview.png is missing next to the Contents folder. The game needs it to publish.");
                    break;
                case WorkshopPrep.PreviewState.TooBig:
                    Problem("preview.png is over 1000 KB. The game won't upload it; save a smaller picture.");
                    break;
                case WorkshopPrep.PreviewState.WrongSize:
                    Problem("preview.png must be exactly 256 x 256 pixels, or the game won't upload it.");
                    break;
                case WorkshopPrep.PreviewState.Unreadable:
                    Problem("preview.png isn't a PNG picture the game can read.");
                    break;
                default:
                    Ok("The Workshop preview picture is fine.");
                    break;
            }
        }

        return findings;
    }

    private static void CheckMod(string mod, GameInstall? game, List<string> modRoots, Lazy<TileDefinitions?> defs, string? convertedFrom,
        Action<string> ok, Action<string> warn, Action<string> problem, Action<MapFinding> add)
    {
        var name = Path.GetFileName(mod);
        var modInfo = Path.Combine(mod, "42", "mod.info");
        if (File.Exists(modInfo))
        {
            var info = ReadKeyValues(modInfo);
            if (!info.ContainsKey("id") || !info.ContainsKey("name"))
                problem($"{name}: 42/mod.info needs both an id= and a name= line.");
            else
                ok($"{name}: mod.info is fine.");
            if (info.TryGetValue("poster", out var poster) && !File.Exists(Path.Combine(mod, "42", poster)))
                warn($"{name}: mod.info points to a poster picture, {poster}, that isn't there.");
        }
        else if (File.Exists(Path.Combine(mod, "mod.info")))
        {
            warn($"{name}: this is laid out as a Build 41 mod. Build 42 looks for 42/mod.info.");
        }
        else
        {
            problem($"{name}: 42/mod.info is missing, so the game won't list the mod.");
        }

        var mapRoots = new[] { Path.Combine(mod, "common", "media", "maps"), Path.Combine(mod, "42", "media", "maps") }
            .Where(Directory.Exists).ToList();
        var maps = mapRoots.SelectMany(Directory.GetDirectories).ToList();
        if (maps.Count == 0)
        {
            problem($"{name}: no map folder found in common/media/maps.");
            return;
        }

        foreach (var map in maps)
            CheckMap(map, mod, game, modRoots, defs, convertedFrom, ok, warn, problem, add);
    }

    private static void CheckMap(string map, string mod, GameInstall? game, List<string> modRoots, Lazy<TileDefinitions?> defs, string? convertedFrom,
        Action<string> ok, Action<string> warn, Action<string> problem, Action<MapFinding> add)
    {
        var name = Path.GetFileName(map);

        var mapInfo = Path.Combine(map, "map.info");
        if (!File.Exists(mapInfo))
            problem($"Map {name}: map.info is missing, so the game won't offer the map.");
        else if (!ReadKeyValues(mapInfo).ContainsKey("title"))
            problem($"Map {name}: map.info needs a title= line.");
        else
            ok($"Map {name}: map.info is fine.");

        var cells = MapCells.ReadCells(map);
        if (cells.Count == 0)
        {
            problem($"Map {name}: there are no map files yet. In WorldEd, choose File > Generate Lots 8x8 > All Cells...");
            return;
        }

        // Each cell needs all three generated files.
        var missing = new List<string>();
        foreach (var cell in cells)
        {
            if (!File.Exists(Path.Combine(map, $"world_{cell.X}_{cell.Y}.lotpack")))
                missing.Add($"world_{cell.X}_{cell.Y}.lotpack");
            if (!File.Exists(Path.Combine(map, $"chunkdata_{cell.X}_{cell.Y}.bin")))
                missing.Add($"chunkdata_{cell.X}_{cell.Y}.bin");
        }
        if (missing.Count > 0)
            problem($"Map {name}: some map files are missing ({string.Join(", ", missing.Take(4))}{(missing.Count > 4 ? ", ..." : "")}). Run Generate Lots again.");
        else
            ok($"Map {name}: map files found for {cells.Count} cell{(cells.Count == 1 ? "" : "s")}.");

        CheckZombies(map, name, cells, ok, warn, problem);
        CheckSpawns(map, name, cells, ok, warn, problem);
        // The mod's own tile packs first, then everything installed.
        MapInspector.Inspect(map, name, cells, defs.Value,
            () => TileDefinitions.FindInMod(mod).Concat(TileDefinitions.FindInModRoots(modRoots)),
            m => add(new MapFinding(FindingLevel.Ok, m, true)),
            m => add(new MapFinding(FindingLevel.Warning, m, true)),
            m => add(new MapFinding(FindingLevel.Problem, m, true)));

        var clashes = CellClashCheck.Find(cells, game, modRoots, ignoreMapFolder: map)
            .Where(c => !string.Equals(c.MapName, name, StringComparison.OrdinalIgnoreCase)) // other copies of this same map
            .ToList();
        if (clashes.Count == 0)
            ok($"Map {name}: no other installed map uses the same cells.");
        foreach (var clash in clashes)
        {
            if (convertedFrom is not null && clash.Source == "the vanilla map")
            {
                // A converted map keeps only the parts that differ from the
                // game's map and lets the game fill in the rest of those cells.
                ok($"Map {name}: changes parts of the game's own map in {clash.Cells.Count} cell{(clash.Cells.Count == 1 ? "" : "s")}, as converted maps do. The rest stays the game's own.");
                continue;
            }
            if (convertedFrom is not null && IsOriginal(clash.Source, convertedFrom))
            {
                warn($"Map {name}: the original Build 41 map, {clash.MapName}, sits in the same place. Players should turn the original off when they use this version; say so in the description.");
                continue;
            }
            problem($"Map {name}: cells {string.Join(" ", clash.Cells.Take(6))}{(clash.Cells.Count > 6 ? " ..." : "")} are also used by {clash.MapName}. The two maps would overwrite each other.");
        }
    }

    private static void CheckZombies(string map, string name, HashSet<CellPos> cells,
        Action<string> ok, Action<string> warn, Action<string> problem)
    {
        var tooHigh = new List<CellPos>();
        var allZero = true;
        foreach (var cell in cells)
        {
            var bytes = File.ReadAllBytes(Path.Combine(map, $"{cell.X}_{cell.Y}.lotheader"));
            if (bytes.Length < ZombieBytesPerCell)
                continue;
            var zombies = bytes.AsSpan(bytes.Length - ZombieBytesPerCell);
            if (zombies.IndexOfAnyInRange((byte)128, (byte)255) >= 0)
                tooHigh.Add(cell);
            if (zombies.IndexOfAnyExcept((byte)0) >= 0)
                allZero = false;
        }

        if (tooHigh.Count > 0)
            problem($"Map {name}: the zombie amount is 128 or more in cells {string.Join(" ", tooHigh.Take(6))}. The game reads that as no zombies. Use 0-10 in the red channel of the zombie spawn map, then Generate Lots again.");
        else if (allZero)
            warn($"Map {name}: the zombie amount is 0 everywhere, so no zombies will appear. That's fine if you meant it.");
        else
            ok($"Map {name}: zombie amounts look right.");
    }

    private static void CheckSpawns(string map, string name, HashSet<CellPos> cells,
        Action<string> ok, Action<string> warn, Action<string> problem)
    {
        var file = Path.Combine(map, "spawnpoints.lua");
        if (!File.Exists(file))
        {
            warn($"Map {name}: no spawnpoints.lua, so players can't start on this map.");
            return;
        }

        var text = File.ReadAllText(file);
        if (CellRelativeSpawn().IsMatch(text))
            warn($"Map {name}: spawnpoints.lua uses worldX/worldY. Build 42 still multiplies those by 300, which puts players in the wrong place on 256-square cells. Use posX/posY with full world positions instead.");

        var spawns = AbsoluteSpawn().Matches(text)
            .Select(m => (X: int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture),
                          Y: int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture)))
            .ToList();
        if (spawns.Count == 0)
        {
            if (!CellRelativeSpawn().IsMatch(text))
                warn($"Map {name}: spawnpoints.lua has no spawn points.");
            return;
        }

        var outside = spawns.Where(s => !cells.Contains(new CellPos(FloorDiv(s.X, NewMapCreator.CellSize), FloorDiv(s.Y, NewMapCreator.CellSize))))
            .ToList();
        if (outside.Count > 0)
            problem($"Map {name}: spawn point {outside[0].X},{outside[0].Y} is outside this map's cells, so players would start somewhere else.");
        else
            ok($"Map {name}: {spawns.Count} spawn point{(spawns.Count == 1 ? " is" : "s are")} inside the map.");
    }

    /// <summary>The old map folder a converted mod came from, read from the converter's note.</summary>
    private static string? ConvertedFrom(string workshopItem)
    {
        var marker = Path.Combine(workshopItem, Conversion.Build41Converter.MarkerFileName);
        if (!File.Exists(marker))
            return null;
        var match = ConvertedNote().Match(File.ReadAllText(marker));
        // Older notes or edited ones still mark the map as a conversion.
        return match.Success ? match.Groups[1].Value.Trim() : "";
    }

    [GeneratedRegex(@"map in (.+?) by PZ Map Wizard")]
    private static partial Regex ConvertedNote();

    private static bool IsOriginal(string clashFolder, string convertedFrom)
    {
        if (convertedFrom.Length == 0)
            return false;
        static string Norm(string p) => Path.TrimEndingDirectorySeparator(p.Replace('\\', '/')).ToLowerInvariant();
        // The same folder, or another copy of the same old map (say, subscribed and in mods).
        return Norm(clashFolder) == Norm(convertedFrom)
               || string.Equals(Path.GetFileName(Norm(clashFolder)), Path.GetFileName(Norm(convertedFrom)), StringComparison.Ordinal);
    }

    private static int FloorDiv(int a, int b) => (int)Math.Floor(a / (double)b);

    private static Dictionary<string, string> ReadKeyValues(string path)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in File.ReadLines(path))
        {
            var eq = line.IndexOf('=');
            if (eq > 0)
                values[line[..eq].Trim()] = line[(eq + 1)..].Trim();
        }
        return values;
    }
}
