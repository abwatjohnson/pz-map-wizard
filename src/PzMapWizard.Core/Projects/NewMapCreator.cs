using System.Globalization;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using SkiaSharp;

namespace PzMapWizard.Core.Projects;

/// <summary>What the mapper chose for a new map.</summary>
/// <param name="Id">Folder-safe id used for the mod id and the map folder, such as "MyTown".</param>
/// <param name="Title">Name shown in the game's map list and mod list.</param>
/// <param name="Origin">World cell (256x256 grid) of the map's top-left cell.</param>
/// <param name="Width">Width in cells.</param>
/// <param name="Height">Height in cells.</param>
/// <param name="ProjectFolder">Where the WorldEd project and its source files go.</param>
/// <param name="WorkshopFolder">The game's Workshop folder, normally Zomboid/Workshop in the user's home.</param>
/// <param name="StarterTown">Adds a road with houses, a shop and a garage to the first cell.</param>
public sealed record NewMapOptions(
    string Id,
    string Title,
    CellPos Origin,
    int Width,
    int Height,
    string ProjectFolder,
    string WorkshopFolder,
    string Description = "",
    bool StarterTown = false);

/// <summary>The files a new map setup created.</summary>
public sealed record NewMapResult(string ProjectFile, string ModFolder, string MapFolder, CellPos FirstSpawn);

/// <summary>
/// Creates a WorldEd project for a new Build 42 map and the mod folder the
/// game loads it from, already wired together: WorldEd's Generate Lots writes
/// straight into the mod's map folder.
/// </summary>
public static partial class NewMapCreator
{
    public const int CellSize = 256;
    public const int MaxCellsPerSide = 32;

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_-]{1,63}$")]
    private static partial Regex IdPattern();

    /// <summary>Problems with the options, in plain language. Empty when they are fine.</summary>
    public static IReadOnlyList<string> Validate(NewMapOptions o)
    {
        var problems = new List<string>();
        if (!IdPattern().IsMatch(o.Id))
            problems.Add("The folder name (map id) must start with a letter and use only letters, numbers, '-' or '_' (2 to 64 characters).");
        if (string.IsNullOrWhiteSpace(o.Title) || o.Title.Contains('\n') || o.Title.Contains('\r'))
            problems.Add("The map needs a one-line title.");
        if (o.Width < 1 || o.Height < 1 || o.Width > MaxCellsPerSide || o.Height > MaxCellsPerSide)
            problems.Add($"The map size must be between 1 and {MaxCellsPerSide} cells on each side.");
        if (o.Origin.X < 0 || o.Origin.Y < 0)
            problems.Add("The map's position must use zero or positive cell numbers.");
        if (File.Exists(ProjectFilePath(o)))
            problems.Add($"A project already exists at {ProjectFilePath(o)}.");
        if (Directory.Exists(ModFolderPath(o)))
            problems.Add($"A mod folder already exists at {ModFolderPath(o)}.");
        return problems;
    }

    public static string ProjectFilePath(NewMapOptions o) => Path.Combine(o.ProjectFolder, o.Id + ".pzw");

    /// <summary>Workshop/&lt;Id&gt;: the folder the game's Workshop menu uploads.</summary>
    public static string WorkshopItemPath(NewMapOptions o) => Path.Combine(o.WorkshopFolder, o.Id);

    /// <summary>Workshop/&lt;Id&gt;/Contents/mods/&lt;Id&gt;: the mod itself.</summary>
    public static string ModFolderPath(NewMapOptions o) =>
        Path.Combine(WorkshopItemPath(o), "Contents", "mods", o.Id);

    /// <summary>The map folder that Generate Lots writes into.</summary>
    public static string MapFolderPath(NewMapOptions o) =>
        Path.Combine(ModFolderPath(o), "common", "media", "maps", o.Id);

    /// <summary>Creates everything. Throws if <see cref="Validate"/> reports problems.</summary>
    public static NewMapResult Create(NewMapOptions o)
    {
        var problems = Validate(o);
        if (problems.Count > 0)
            throw new ArgumentException(string.Join(" ", problems));

        var mod = ModFolderPath(o);
        var versionFolder = Path.Combine(mod, "42");
        var map = MapFolderPath(o);
        Directory.CreateDirectory(versionFolder);
        Directory.CreateDirectory(map);
        Directory.CreateDirectory(o.ProjectFolder);
        Directory.CreateDirectory(Path.Combine(o.ProjectFolder, "tmx"));

        // First spawn point: the middle of the top-left cell.
        var spawn = new CellPos(o.Origin.X * CellSize + CellSize / 2, o.Origin.Y * CellSize + CellSize / 2);

        Write(Path.Combine(versionFolder, "mod.info"), ModInfo(o));
        Write(Path.Combine(map, "map.info"), MapInfo(o));
        Write(Path.Combine(map, "spawnpoints.lua"), SpawnPointsLua(spawn));
        Write(Path.Combine(map, "objects.lua"), "objects = {\n}\n");
        WritePlaceholder(Path.Combine(versionFolder, "poster.png"), 512, 512, o.Title);
        WritePlaceholder(Path.Combine(map, "thumb.png"), 256, 256, o.Title);
        WritePlaceholder(Path.Combine(WorkshopItemPath(o), "preview.png"), 256, 256, o.Title);

        var town = o.StarterTown ? Projects.StarterTown.Plots() : null;
        for (var y = 0; y < o.Height; y++)
        {
            for (var x = 0; x < o.Width; x++)
            {
                var cell = new CellPainter(HashCode.Combine(o.Origin.X + x, o.Origin.Y + y));
                if (town is not null && x == 0 && y == 0)
                    Projects.StarterTown.PaintGround(cell, town);
                Write(Path.Combine(o.ProjectFolder, CellMapRelativePath(x, y)), cell.ToTmx());
            }
        }

        WriteZombieSpawnMap(Path.Combine(o.ProjectFolder, ZombieSpawnMapFileName), o.Width, o.Height);

        var project = ProjectFilePath(o);
        Write(project, ProjectXml(o, Path.GetRelativePath(o.ProjectFolder, map)));
        if (town is not null)
            Projects.StarterTown.AddBuildings(project, town);
        Write(Path.Combine(o.ProjectFolder, "NEXT-STEPS.txt"), NextSteps(o, project, map));

        return new NewMapResult(project, mod, map, spawn);
    }

    public const string ZombieSpawnMapFileName = "zombie_spawn_map.png";

    /// <summary>One pixel per 8x8 chunk: 32 pixels per 256-square cell.</summary>
    public const int ZombieSpawnPixelsPerCell = CellSize / 8;

    /// <summary>
    /// Zombie amount for every chunk, read from the red channel. For Build 42
    /// (native-256) WorldEd copies the value straight into the lot header, and
    /// the game's own maps use 0-10 (most chunks 0-3; towns up to 10). Values of
    /// 128 or more read as negative in the game and give no zombies at all.
    /// WorldEd's heat-map preview shows the value x40. PZWorldEd won't generate
    /// lots without this picture.
    /// </summary>
    public const byte DefaultZombieIntensity = 3;

    /// <summary>
    /// Writes the zombie spawn picture Generate Lots requires: one pixel per
    /// chunk, so 32x32 pixels per cell, all at a medium zombie amount. Paint
    /// it darker or brighter red later to change where zombies gather.
    /// </summary>
    internal static void WriteZombieSpawnMap(string path, int widthCells, int heightCells)
    {
        using var bitmap = new SKBitmap(widthCells * ZombieSpawnPixelsPerCell, heightCells * ZombieSpawnPixelsPerCell,
            SKColorType.Bgra8888, SKAlphaType.Opaque);
        bitmap.Erase(new SKColor(DefaultZombieIntensity, 0, 0));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        using var file = File.Create(path);
        data.SaveTo(file);
    }

    /// <summary>Where each cell's grass map goes, relative to the project folder.</summary>
    public static string CellMapRelativePath(int x, int y) => $"tmx/{x}_{y}.tmx";

    internal static string ModInfo(NewMapOptions o)
    {
        var sb = new StringBuilder();
        sb.Append("name=").Append(o.Title).Append('\n');
        sb.Append("id=").Append(o.Id).Append('\n');
        sb.Append("poster=poster.png\n");
        sb.Append("versionMin=42.0.0\n");
        sb.Append("description=").Append(OneLine(o.Description, $"{o.Title}, a Project Zomboid map.")).Append('\n');
        return sb.ToString();
    }

    internal static string MapInfo(NewMapOptions o) =>
        $"title={o.Title}\n" +
        "lots=Muldraugh, KY\n" +
        $"description={OneLine(o.Description, o.Title)}\n" +
        "fixed2x=true\n";

    /// <summary>
    /// Absolute world positions only: the game multiplies worldX/worldY by the
    /// old 300-square cell size even in Build 42, so cell-relative spawn points
    /// land in the wrong place on a 256-square map.
    /// </summary>
    internal static string SpawnPointsLua(CellPos spawn) =>
        "function SpawnPoints()\n" +
        "    return {\n" +
        "        unemployed = {\n" +
        string.Create(CultureInfo.InvariantCulture,
            $"            {{ posX = {spawn.X}, posY = {spawn.Y}, posZ = 0 }},\n") +
        "        },\n" +
        "    }\n" +
        "end\n";

    /// <summary>
    /// A Native256 WorldEd project, in the shape PZWorldEd itself saves:
    /// Generate Lots writes into the mod's map folder at the chosen world
    /// origin, and the first cell holds the starting SpawnPoint.
    /// </summary>
    internal static string ProjectXml(NewMapOptions o, string relativeExportDir)
    {
        static string A(string s) => SecurityElement.Escape(s);
        var exportDir = relativeExportDir.Replace('\\', '/');
        var sb = new StringBuilder();
        sb.Append("<?xml version='1.0' encoding='UTF-8'?>\n");
        sb.Append(CultureInfo.InvariantCulture,
            $"<world version=\"1.0\" width=\"{o.Width}\" height=\"{o.Height}\" cellFormat=\"native-256\">\n");
        sb.Append(" <GenerateLots>\n");
        sb.Append($"  <exportdir path=\"{A(exportDir)}\" />\n");
        sb.Append($"  <ZombieSpawnMap path=\"{ZombieSpawnMapFileName}\" />\n");
        sb.Append(CultureInfo.InvariantCulture, $"  <worldOrigin origin=\"{o.Origin.X},{o.Origin.Y}\" />\n");
        sb.Append(" </GenerateLots>\n");
        sb.Append(" <propertyenum name=\"Professions\" choices=\"unemployed\" multi=\"true\" />\n");
        sb.Append(" <propertydef name=\"Professions\" default=\"unemployed\" enum=\"Professions\" />\n");
        sb.Append(" <objecttype name=\"SpawnPoint\" />\n");
        sb.Append(" <objectgroup name=\"SpawnPoint\" color=\"#00b7ff\" defaulttype=\"SpawnPoint\" />\n");
        for (var y = 0; y < o.Height; y++)
        {
            for (var x = 0; x < o.Width; x++)
            {
                sb.Append(CultureInfo.InvariantCulture,
                    $" <cell x=\"{x}\" y=\"{y}\" map=\"{CellMapRelativePath(x, y)}\"");
                if (x != 0 || y != 0)
                {
                    sb.Append(" />\n");
                    continue;
                }
                sb.Append(">\n");
                sb.Append(CultureInfo.InvariantCulture,
                    $"  <object type=\"SpawnPoint\" group=\"SpawnPoint\" name=\"Start\" x=\"{CellSize / 2}\" y=\"{CellSize / 2}\" level=\"0\" width=\"1\" height=\"1\">\n");
                sb.Append("   <property name=\"Professions\" value=\"unemployed\" />\n");
                sb.Append("  </object>\n");
                sb.Append(" </cell>\n");
            }
        }
        sb.Append("</world>\n");
        return sb.ToString();
    }

    private static string NextSteps(NewMapOptions o, string project, string map) => $"""
        Your new map: {o.Title}

        1. Open PZWorldEd and choose File > Open, then pick:
           {project}
        2. Every cell starts covered in grass. If a cell looks grey,
           right-click it and tick Show Thumbnail. Right-click a cell and
           choose Open in TileZed to start painting your map. Each cell is
           256 x 256 squares.{TownNote(o)}
        3. Choose File > Generate Lots 8x8 > All Cells... The files go straight
           into the mod:
           {map}
        4. Start Project Zomboid and start a new game. In the new game's own
           mod list, tick the "{o.Title}" mod, then pick the map. You start in
           the middle of the first cell.
        5. To share it, use the game's Workshop menu. The mod is already in
           {WorkshopItemPath(o)}

        zombie_spawn_map.png sets how many zombies appear: one pixel for each
        8 x 8 area. Its red value is the zombie amount: 0 is none, 3 is the
        starting amount, and the game's busiest towns use about 10. Keep it
        below 128, because higher values give no zombies at all.

        Replace poster.png, thumb.png and preview.png with your own pictures
        before you publish.

        """.Replace("\r\n", "\n");

    private static string TownNote(NewMapOptions o) => !o.StarterTown ? "" : """

           The first cell has a starter town: a road with three houses, a
           corner shop and a garage. Each building is a BuildingEd file in
           the "buildings" folder, so you can open one in BuildingEd to
           change it.
        """.Replace("\r\n", "\n").TrimEnd();

    private static string OneLine(string text, string fallback)
    {
        var line = (text ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
        return line.Length == 0 ? fallback : line;
    }

    private static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    /// <summary>A plain dark picture with the map title, to replace before publishing.</summary>
    internal static void WritePlaceholder(string path, int width, int height, string title)
    {
        using var bitmap = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(new SKColor(0x2B, 0x2F, 0x2A));
            using var font = new SKFont(SKTypeface.Default, width / 12f);
            using var paint = new SKPaint { Color = new SKColor(0xD8, 0xD3, 0xC4), IsAntialias = true };
            canvas.DrawText(title, width / 2f, height / 2f, SKTextAlign.Center, font, paint);
        }
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        using var file = File.Create(path);
        data.SaveTo(file);
    }
}
