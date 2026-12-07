using System.Globalization;
using System.Security;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PzMapWizard.Core.Game;
using PzMapWizard.Core.Projects;
using SkiaSharp;

namespace PzMapWizard.Core.Conversion;

/// <summary>What to convert and where the results go.</summary>
/// <param name="Map">The Build 41 map.</param>
/// <param name="Id">Folder-safe id for the new mod and its map folder.</param>
/// <param name="Title">Name for the new mod.</param>
/// <param name="ProjectFolder">PZ Reverse Mapper's output folder, holding the .pzw it wrote.</param>
/// <param name="WorkshopFolder">The game's Workshop folder, normally Zomboid/Workshop in the user's home.</param>
/// <param name="Game">The Build 42 game install, for its own map and tile definitions.</param>
/// <param name="TilesDirectory">The mapping tools' Tiles folder, for which tile sets Build 42 has.</param>
public sealed record ConversionOptions(
    OldMap Map,
    string Id,
    string Title,
    string ProjectFolder,
    string WorkshopFolder,
    GameInstall Game,
    string TilesDirectory);

/// <summary>A cell of the converted map and what was kept in it.</summary>
public sealed record ConvertedCell(int X, int Y, string CellMap, ChunkSelection Chunks, int TilesRemovedInKeptArea);

/// <summary>The outcome of a conversion, for the summary the wizard shows.</summary>
public sealed record ConversionResult(
    string ProjectFile,
    string ModFolder,
    string MapFolder,
    IReadOnlyList<ConvertedCell> Cells,
    IReadOnlyList<string> RemovedTileSets,
    IReadOnlyList<string> BlankPictures,
    int SpawnPoints,
    int MaxZombieIntensity)
{
    public int ChunksKept => Cells.Sum(c => c.Chunks.Selected.Count);
    public int ChunksLeftToGame => Cells.Sum(c => c.Chunks.WithContent - c.Chunks.Selected.Count);
    public int TilesRemovedInKeptArea => Cells.Sum(c => c.TilesRemovedInKeptArea);
}

/// <summary>
/// Turns PZ Reverse Mapper's rebuild of a Build 41 map into a Build 42 WorldEd
/// project and mod, ready for Generate Lots.
/// </summary>
/// <remarks>
/// Reverse Mapper (run by the user, at the 256 grid) rebuilds the old map's cells
/// as editable TileZed maps. This then:
/// marks the project as a Build 42 (native-256) one;
/// takes out tile sets Build 42 no longer has (WorldEd refuses to export them);
/// keeps only the chunks the mod changed, so the game's own Build 42 map shows
/// around it (see <see cref="ChangedChunks"/>);
/// rescales zombie amounts from Build 41's 0-255 to Build 42's 0-25;
/// turns spawn points into absolute positions;
/// and builds a mod in the Workshop folder that Generate Lots writes into.
/// </remarks>
public static partial class Build41Converter
{
    /// <summary>Marks a mod folder as made by the converter, so converting again may replace it.</summary>
    public const string MarkerFileName = "pzmw-converted.txt";

    public const string ZombieSpawnMapFileName = "zombie_spawn_map.png";

    /// <summary>Build 41 zombie amounts run 0-255; Build 42's own map uses 0-10 and breaks at 128.</summary>
    public const int ZombieDivisor = 10;

    [GeneratedRegex("<cell x=\"(\\d+)\" y=\"(\\d+)\" map=\"([^\"]*)\"")]
    private static partial Regex CellTag();

    [GeneratedRegex("<world [^>]*\\swidth=\"(\\d+)\"[^>]*\\sheight=\"(\\d+)\"")]
    private static partial Regex WorldSize();

    [GeneratedRegex("<worldOrigin origin=\"(-?\\d+),(-?\\d+)\"")]
    private static partial Regex WorldOrigin();

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_-]{1,63}$")]
    private static partial Regex IdPattern();

    public static string WorkshopItemPath(ConversionOptions o) => Path.Combine(o.WorkshopFolder, o.Id);
    public static string ModFolderPath(ConversionOptions o) => Path.Combine(WorkshopItemPath(o), "Contents", "mods", o.Id);
    public static string MapFolderPath(ConversionOptions o) => Path.Combine(ModFolderPath(o), "common", "media", "maps", o.Id);

    /// <summary>The .pzw Reverse Mapper wrote into a folder, or null.</summary>
    public static string? FindProject(string folder) =>
        Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder, "*.pzw").OrderBy(f => f, StringComparer.OrdinalIgnoreCase).FirstOrDefault()
            : null;

    /// <summary>Problems with the options, in plain language. Empty when they are fine.</summary>
    public static IReadOnlyList<string> Validate(ConversionOptions o)
    {
        var problems = new List<string>();
        if (!IdPattern().IsMatch(o.Id))
            problems.Add("The folder name (map id) must start with a letter and use only letters, numbers, '-' or '_' (2 to 64 characters).");
        if (string.IsNullOrWhiteSpace(o.Title) || o.Title.Contains('\n') || o.Title.Contains('\r'))
            problems.Add("The converted map needs a one-line name.");
        if (o.Game.Build != GameBuild.Build42)
            problems.Add("The game folder needs to be Project Zomboid Build 42.");
        if (!Directory.Exists(o.TilesDirectory))
            problems.Add("Set up the mapping tools first (step 2): the wizard needs the tile pictures to know which tiles Build 42 has.");
        if (o.Map.HasOwnTiles)
            problems.Add($"{o.Map.Title} brings its own tile pictures ({string.Join(", ", o.Map.OwnTilePacks)}). The wizard can't convert maps with their own tiles yet.");
        var project = FindProject(o.ProjectFolder);
        if (project is null)
            problems.Add($"There's no Reverse Mapper project in {o.ProjectFolder} yet. Run Reverse Mapper first.");
        else if (ReadCells(File.ReadAllText(project)).Count == 0)
            problems.Add("The Reverse Mapper project has no cells in it.");
        var mod = ModFolderPath(o);
        if (Directory.Exists(mod) && !File.Exists(Path.Combine(WorkshopItemPath(o), MarkerFileName)))
            problems.Add($"A different mod already uses the folder {WorkshopItemPath(o)}. Choose another folder name.");
        return problems;
    }

    /// <summary>Does the whole conversion. Throws if <see cref="Validate"/> reports problems.</summary>
    public static ConversionResult Convert(ConversionOptions o, IProgress<string>? progress = null)
    {
        var problems = Validate(o);
        if (problems.Count > 0)
            throw new ArgumentException(string.Join(" ", problems));

        var projectFile = FindProject(o.ProjectFolder)!;
        var projectText = File.ReadAllText(projectFile).TrimStart('\uFEFF');
        var origin = WorldOrigin().Match(projectText);
        if (!origin.Success)
            throw new InvalidDataException("The Reverse Mapper project has no world origin.");
        var originX = int.Parse(origin.Groups[1].Value, CultureInfo.InvariantCulture);
        var originY = int.Parse(origin.Groups[2].Value, CultureInfo.InvariantCulture);
        var size = WorldSize().Match(projectText);
        var worldWidth = int.Parse(size.Groups[1].Value, CultureInfo.InvariantCulture);
        var worldHeight = int.Parse(size.Groups[2].Value, CultureInfo.InvariantCulture);

        var catalog = TileSetCatalog.Load(o.Game, o.TilesDirectory);
        var blankPictures = new SortedSet<string>(StringComparer.Ordinal);
        var vanillaFolder = Path.Combine(o.Game.MapsPath, "Muldraugh, KY");
        var removedSets = new SortedSet<string>(StringComparer.Ordinal);
        var cells = new List<ConvertedCell>();
        var dropped = new List<(int X, int Y)>();

        var measured = new List<(int X, int Y, string Path, CellMapFile Map, IReadOnlyList<(int X, int Y)> Removed)>();
        var changes = new Dictionary<(int X, int Y), ChunkChanges>();
        foreach (var (x, y, relative) in ReadCells(projectText))
        {
            var path = Path.Combine(o.ProjectFolder, relative.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(path))
            {
                dropped.Add((x, y));
                continue;
            }
            progress?.Report($"Comparing cell {originX + x},{originY + y} with the game's own map...");
            var map = CellMapFile.Load(path);
            if (map.Width != Build42Lots.CellSize || map.Height != Build42Lots.CellSize)
                throw new InvalidDataException(
                    $"Reverse Mapper wrote {map.Width} x {map.Height} cells. Run it again with the output grid set to \"{ReverseMapper.StudioOutputGrid}\".");

            var missing = map.TileSets.Select(s => s.Name).Where(n => !catalog.IsKnown(n)).ToHashSet(StringComparer.Ordinal);
            foreach (var set in map.TileSets.Where(s => !missing.Contains(s.Name) && !catalog.HasPicture(s.Name)))
            {
                catalog.WriteBlankPicture(o.TilesDirectory, set.Name);
                blankPictures.Add(set.Name);
            }
            var removed = map.RemoveTileSets(missing);
            if (removed.Count > 0)
            {
                foreach (var name in missing)
                    removedSets.Add(name);
                map.Save(path);
            }

            var vanilla = Build42Lots.TryOpen(vanillaFolder, originX + x, originY + y);
            changes[(x, y)] = ChangedChunks.Measure(map, vanilla);
            measured.Add((x, y, path, map, removed));
        }

        var selections = ChangedChunks.Select(changes);
        foreach (var (x, y, path, _, removed) in measured)
        {
            var chunks = selections[(x, y)];
            var sidecar = path + ".pzchunks";
            if (File.Exists(sidecar))
                File.Delete(sidecar);
            if (chunks.IsEmpty)
            {
                dropped.Add((x, y));
                continue;
            }
            if (!chunks.IsWholeCell)
                File.WriteAllText(sidecar, JsonSerializer.Serialize(new { version = 1, enabled = true, selected = chunks.Selected }));

            var kept = chunks.Selected.ToHashSet();
            var removedInKept = removed.Count(p =>
                kept.Contains(p.X / Build42Lots.ChunkSize + p.Y / Build42Lots.ChunkSize * Build42Lots.ChunksPerSide));
            cells.Add(new ConvertedCell(originX + x, originY + y, path, chunks, removedInKept));
        }

        if (cells.Count == 0)
            throw new InvalidDataException(
                "Nothing in the old map differs from the game's current map, so there's nothing to convert.");

        progress?.Report("Setting zombie amounts...");
        var maxZombies = WriteZombieMap(o, Path.Combine(o.ProjectFolder, ZombieSpawnMapFileName),
            originX, originY, worldWidth, worldHeight);

        progress?.Report("Building the mod...");
        var mod = ModFolderPath(o);
        var mapFolder = MapFolderPath(o);
        var version = Path.Combine(mod, "42");
        Directory.CreateDirectory(version);
        Directory.CreateDirectory(mapFolder);
        File.WriteAllText(Path.Combine(WorkshopItemPath(o), MarkerFileName),
            $"Converted from the Build 41 map in {o.Map.MapFolder} by PZ Map Wizard.\n");

        var spawns = ReadSpawnPoints(o.Map);
        Write(Path.Combine(version, "mod.info"), ModInfo(o));
        Write(Path.Combine(mapFolder, "map.info"), MapInfo(o));
        Write(Path.Combine(mapFolder, "spawnpoints.lua"), OldSpawnPoints.ToLua(spawns));
        var oldObjects = Path.Combine(o.Map.MapFolder, "objects.lua");
        Write(Path.Combine(mapFolder, "objects.lua"), File.Exists(oldObjects) ? File.ReadAllText(oldObjects) : "objects = {\n}\n");
        CopyWorldMap(o.Map, mapFolder);
        CopyPicture(o.Map, "poster.png", Path.Combine(version, "poster.png"), 512, o.Title);
        CopyPicture(o.Map, "thumb.png", Path.Combine(mapFolder, "thumb.png"), 256, o.Title);
        CopyPicture(o.Map, "preview.png", Path.Combine(WorkshopItemPath(o), "preview.png"), 256, o.Title);

        progress?.Report("Updating the WorldEd project...");
        Write(projectFile, UpdateProject(projectText, o, projectFile, mapFolder, dropped));

        return new ConversionResult(projectFile, mod, mapFolder, cells, removedSets.ToList(), blankPictures.ToList(), spawns.Count, maxZombies);
    }

    /// <summary>
    /// Files the game draws the mini map and world map from. Build 42 still describes the map in
    /// 300-square cells, so the old map's files are already in the right place and copy as they are.
    /// </summary>
    internal static readonly string[] WorldMapFiles =
        ["worldmap.xml", "worldmap.xml.bin", "worldmap-forest.xml", "worldmap-forest.xml.bin"];

    static void CopyWorldMap(OldMap map, string mapFolder)
    {
        foreach (var name in WorldMapFiles)
        {
            var source = Path.Combine(map.MapFolder, name);
            var target = Path.Combine(mapFolder, name);
            if (File.Exists(source))
                File.Copy(source, target, overwrite: true);
            else if (File.Exists(target))
                File.Delete(target);
        }
    }

    /// <summary>The cells (relative to the world origin) a project still has, for WorldEd's previews.</summary>
    public static IReadOnlyList<(int X, int Y)> ProjectCells(string projectFile) =>
        ReadCells(File.ReadAllText(projectFile)).Select(c => (c.X, c.Y)).ToList();

    internal static List<(int X, int Y, string Map)> ReadCells(string projectText) =>
        CellTag().Matches(projectText)
            .Where(m => m.Groups[3].Value.Length > 0)
            .Select(m => (int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture),
                          int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture),
                          m.Groups[3].Value))
            .ToList();

    /// <summary>
    /// Rebuilds the zombie picture on the Build 42 grid (one pixel per 8x8 chunk)
    /// from Reverse Mapper's Build 41 one (one pixel per 10x10 chunk), scaled to
    /// Build 42 amounts. Returns the highest amount written.
    /// </summary>
    private static int WriteZombieMap(ConversionOptions o, string path, int originX, int originY, int widthCells, int heightCells)
    {
        const int pixelsPerCell = Build42Lots.ChunksPerSide;
        using var target = new SKBitmap(widthCells * pixelsPerCell, heightCells * pixelsPerCell, SKColorType.Bgra8888, SKAlphaType.Opaque);
        target.Erase(SKColors.Black);

        var oldMinX = o.Map.Cells.Min(c => c.X);
        var oldMinY = o.Map.Cells.Min(c => c.Y);
        var source = Path.Combine(o.ProjectFolder, "Map_ZombieSpawnMap.png");
        var max = 0;
        using var old = File.Exists(source) ? SKBitmap.Decode(source) : null;
        for (var py = 0; py < target.Height; py++)
        {
            for (var px = 0; px < target.Width; px++)
            {
                var value = 0;
                if (old is not null)
                {
                    // Centre of this Build 42 chunk, in Build 41 chunks from the old map's corner.
                    var worldX = originX * Build42Lots.CellSize + px * Build42Lots.ChunkSize + Build42Lots.ChunkSize / 2;
                    var worldY = originY * Build42Lots.CellSize + py * Build42Lots.ChunkSize + Build42Lots.ChunkSize / 2;
                    var ox = (worldX - oldMinX * OldMaps.Build41CellSize) / 10;
                    var oy = (worldY - oldMinY * OldMaps.Build41CellSize) / 10;
                    if (worldX >= oldMinX * OldMaps.Build41CellSize && worldY >= oldMinY * OldMaps.Build41CellSize &&
                        ox < old.Width && oy < old.Height)
                    {
                        value = (int)Math.Round(old.GetPixel(ox, oy).Red / (double)ZombieDivisor, MidpointRounding.AwayFromZero);
                    }
                }
                value = Math.Clamp(value, 0, 127);
                max = Math.Max(max, value);
                target.SetPixel(px, py, new SKColor((byte)value, 0, 0));
            }
        }

        using var image = SKImage.FromBitmap(target);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        using var file = File.Create(path);
        data.SaveTo(file);
        return max;
    }

    private static IReadOnlyList<SpawnPoint> ReadSpawnPoints(OldMap map)
    {
        var path = Path.Combine(map.MapFolder, "spawnpoints.lua");
        return File.Exists(path) ? OldSpawnPoints.Parse(File.ReadAllText(path)) : Array.Empty<SpawnPoint>();
    }

    /// <summary>
    /// Marks the project as Build 42, points Generate Lots at the new mod and the
    /// game's tile definitions, uses the rescaled zombie picture, and drops cells
    /// that have nothing left to export.
    /// </summary>
    internal static string UpdateProject(string text, ConversionOptions o, string projectFile, string mapFolder, IEnumerable<(int X, int Y)> dropped)
    {
        static string A(string s) => SecurityElement.Escape(s);

        if (!text.Contains("cellFormat=", StringComparison.Ordinal))
            text = Regex.Replace(text, "<world ([^>]*?)>", m => $"<world {m.Groups[1].Value} cellFormat=\"native-256\">", RegexOptions.None, TimeSpan.FromSeconds(1));
        else
            text = Regex.Replace(text, "cellFormat=\"[^\"]*\"", "cellFormat=\"native-256\"");

        var projectDir = Path.GetDirectoryName(projectFile)!;
        text = SetPath(text, "exportdir", A(PathFrom(projectDir, mapFolder)));
        text = SetPath(text, "ZombieSpawnMap", ZombieSpawnMapFileName);
        var tileDefs = Path.Combine(o.Game.MediaPath, "tile_definitions");
        if (Directory.Exists(tileDefs))
            text = SetPath(text, "TileDefFolder", A(PathFrom(projectDir, tileDefs)));

        foreach (var (x, y) in dropped)
        {
            text = Regex.Replace(text,
                $"[ \\t]*<cell x=\"{x}\" y=\"{y}\" map=\"[^\"]*\"\\s*(?:/>|>.*?</cell>)\\r?\\n?", "",
                RegexOptions.Singleline);
        }
        return text;
    }

    private static string SetPath(string text, string element, string value)
    {
        var pattern = new Regex($"<{element} path=\"[^\"]*\"\\s*/>");
        return pattern.IsMatch(text)
            ? pattern.Replace(text, $"<{element} path=\"{value.Replace("$", "$$", StringComparison.Ordinal)}\"/>", 1)
            : text.Replace("</GenerateLots>", $"<{element} path=\"{value}\"/>\n</GenerateLots>", StringComparison.Ordinal);
    }

    /// <summary>A relative path when both are on the same drive, else the full path; forward slashes either way.</summary>
    private static string PathFrom(string from, string to)
    {
        var relative = Path.GetRelativePath(from, to);
        return (Path.IsPathRooted(relative) ? Path.GetFullPath(to) : relative).Replace('\\', '/');
    }

    private static string ModInfo(ConversionOptions o)
    {
        var by = o.Map.Author.Length > 0 ? $" by {o.Map.Author}" : "";
        return $"name={o.Title}\n" +
               $"id={o.Id}\n" +
               "poster=poster.png\n" +
               "versionMin=42.0.0\n" +
               $"description=Build 42 conversion of {o.Map.Title}{by}, made with PZ Map Wizard.\n";
    }

    private static string MapInfo(ConversionOptions o) =>
        $"title={o.Title}\n" +
        "lots=Muldraugh, KY\n" +
        $"description=Build 42 conversion of {o.Map.Title}.\n" +
        "fixed2x=true\n";

    /// <summary>Reuses the old mod's picture when it has one, else writes a plain titled one.</summary>
    private static void CopyPicture(OldMap map, string name, string target, int size, string title)
    {
        var mod = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(map.MapFolder)!)!)!;
        var candidates = new[]
        {
            Path.Combine(map.MapFolder, name),
            Path.Combine(mod, name),
            Path.Combine(mod, "poster.png"),
            // The Workshop item folder, two up from mods/<mod>, holds the store picture.
            Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(mod)!)!, name),
        };
        var found = candidates.FirstOrDefault(File.Exists);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        if (found is not null)
        {
            File.Copy(found, target, overwrite: true);
            return;
        }
        NewMapCreator.WritePlaceholder(target, size, size, title);
    }

    private static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }
}
