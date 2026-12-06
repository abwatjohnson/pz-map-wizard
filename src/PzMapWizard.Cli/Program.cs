using PzMapWizard.Core.Game;
using PzMapWizard.Core.Packs;
using PzMapWizard.Core.Projects;
using PzMapWizard.Core.PzTools;
using PzMapWizard.Core.Steam;

namespace PzMapWizard.Cli;

public static class Program
{
    private const string Usage = """
        PZ Map Wizard

        Usage:
          pzmw detect
              Find Steam, its library folders and every Project Zomboid install.

          pzmw configure --tools <folder> --tiles <folder> [--game <folder>] [--config <folder>]
              Write the PZ Mapping Tools settings file so WorldEd, TileZed and
              BuildingEd start with the right Tiles, config and game folders.
              Without --game, the first install found through Steam is used.

          pzmw unpack-tiles --tiles <folder> [--game <folder>] [--force]
              Rebuild the tile sheets the mapping tools need from the game's own
              texture packs into <folder>/2x. Skipped when the folder was already
              built from the same game files, unless --force is given.

          pzmw new-map --id <MyTown> --title "<My Town>" --at <x,y> [--size <w,h>]
                       [--project <folder>] [--workshop <folder>] [--game <folder>]
                       [--description "<text>"] [--tools <folder>] [--allow-clash]
              Create a WorldEd project and a Build 42 mod folder for a new map,
              wired so Generate Lots writes straight into the mod. --at is the
              world cell of the top-left corner (256-square cells); --size
              defaults to 1,1. Stops if the cells are already used by the
              vanilla map or another installed map, unless --allow-clash.
              With --tools (the PZ Mapping Tools folder), cell previews are
              switched on in WorldEd for the new project.
          pzmw check <map folder> [--game <folder>]
              Checks a map before you publish it: mod and map files, Generate
              Lots output, zombie amounts, spawn points, cells shared with other
              maps, and the Workshop preview picture. Give the map's folder in
              Zomboid/Workshop or its mod folder.
          pzmw make-pictures <project.pzw> [--title "<text>"]
              Builds the Workshop preview, mod poster and in-game thumbnail
              from WorldEd's cell pictures (right-click a cell > Show Thumbnail
              in WorldEd first).
        """;

    public static int Main(string[] args)
    {
        try
        {
            return args.FirstOrDefault()?.ToLowerInvariant() switch
            {
                "detect" => Detect(),
                "configure" => Configure(ParseOptions(args.Skip(1))),
                "unpack-tiles" => UnpackTiles(ParseOptions(args.Skip(1))),
                "new-map" => NewMap(ParseOptions(args.Skip(1))),
                "check" => CheckMap(args.Skip(1).ToArray()),
                "make-pictures" => MakePictures(args.Skip(1).ToArray()),
                null or "help" or "--help" or "-h" => PrintUsage(0),
                _ => PrintUsage(1),
            };
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or InvalidDataException
                                       or UnauthorizedAccessException or System.Xml.XmlException)
        {
            Console.Error.WriteLine($"Error: {ex.Message}");
            return 1;
        }
    }

    private static int PrintUsage(int code)
    {
        (code == 0 ? Console.Out : Console.Error).WriteLine(Usage);
        return code;
    }

    private static int Detect()
    {
        var roots = SteamLibraries.FindSteamRoots();
        if (roots.Count == 0)
            Console.WriteLine("Steam: not found");

        var libraries = new List<SteamLibrary>();
        foreach (var root in roots)
        {
            Console.WriteLine($"Steam: {root}");
            foreach (var library in SteamLibraries.ReadLibraries(root))
            {
                var marker = library.ListsApp(GameInstall.SteamAppId) ? "  (lists Project Zomboid)" : "";
                Console.WriteLine($"  Library: {library.Path}{marker}");
                libraries.Add(library);
            }
        }

        var installs = GameLocator.FindInstalls(libraries);
        if (installs.Count == 0)
        {
            Console.WriteLine("Project Zomboid: not found");
            return 2;
        }

        foreach (var install in installs)
        {
            Console.WriteLine($"Project Zomboid: {install.RootPath}");
            Console.WriteLine($"  Build: {Describe(install.Build)}");
        }
        return 0;
    }

    private static int Configure(Dictionary<string, string> options)
    {
        var toolsPath = Require(options, "tools");
        var tools = PzToolsInstall.TryOpen(toolsPath)
            ?? throw new ArgumentException($"No PZWorldEd, TileZed or BuildingEd program found in '{toolsPath}'.");

        var tilesPath = Require(options, "tiles");
        if (!TilesDirectory.IsValid(tilesPath))
            throw new ArgumentException($"'{tilesPath}' has no tile sheet PNGs, directly or in 1x, 2x or custom folders.");
        var tiles = TilesDirectory.Normalize(tilesPath);

        var game = ResolveGame(options);
        if (game.Build != GameBuild.Build42)
            Console.Error.WriteLine($"Warning: the game at {game.RootPath} looks like {Describe(game.Build)}, not Build 42.");

        options.TryGetValue("config", out var config);
        PzToolsSettings.Write(tools, tiles, game, config);

        Console.WriteLine($"Wrote {tools.SettingsFilePath}");
        Console.WriteLine($"  Tiles:  {tiles}");
        Console.WriteLine($"  Config: {config ?? tools.ConfigPath}");
        Console.WriteLine($"  Game:   {game.RootPath}");
        return 0;
    }

    private static int UnpackTiles(Dictionary<string, string> options)
    {
        var tiles = Path.GetFullPath(Require(options, "tiles"));
        var game = ResolveGame(options);
        var force = options.Remove("force");

        Console.WriteLine($"Game:  {game.RootPath}");
        Console.WriteLine($"Tiles: {tiles}");
        var started = DateTime.UtcNow;
        var progress = new Progress<string>(message => Console.WriteLine($"  {message}"));
        var result = TileUnpacker.Unpack(game, tiles, force, progress);
        if (result is null)
        {
            Console.WriteLine("Tile sheets are already up to date with this game install. Use --force to rebuild.");
            return 0;
        }

        Console.WriteLine(
            $"Wrote {result.SheetsWritten} tile sheets ({result.TilesPlaced} tiles) " +
            $"in {(DateTime.UtcNow - started).TotalSeconds:0}s.");
        if (result.DuplicateTiles > 0)
            Console.WriteLine($"  {result.DuplicateTiles} tiles appeared in more than one pack; the first copy was used.");
        if (result.UnparseableTextures > 0)
            Console.WriteLine($"  {result.UnparseableTextures} images had no tile number and were skipped.");
        return 0;
    }

    private static int NewMap(Dictionary<string, string> options)
    {
        var id = Require(options, "id");
        var title = options.TryGetValue("title", out var t) ? t : id;
        var origin = ParsePair(Require(options, "at"), "--at");
        var size = options.TryGetValue("size", out var s) ? ParsePair(s, "--size") : new CellPos(1, 1);
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var project = options.TryGetValue("project", out var p) ? p
            : Path.Combine(string.IsNullOrEmpty(documents) ? home : documents, "PZ Map Projects", id);
        var workshop = options.TryGetValue("workshop", out var w) ? w : Path.Combine(home, "Zomboid", "Workshop");
        options.TryGetValue("description", out var description);

        var map = new NewMapOptions(id, title, origin, size.X, size.Y,
            Path.GetFullPath(project), Path.GetFullPath(workshop), description ?? "");
        var problems = NewMapCreator.Validate(map);
        if (problems.Count > 0)
        {
            foreach (var problem in problems)
                Console.Error.WriteLine($"Error: {problem}");
            return 1;
        }

        GameInstall? game = null;
        try { game = ResolveGame(options); }
        catch (ArgumentException ex) { Console.Error.WriteLine($"Warning: {ex.Message} Skipping the vanilla map check."); }

        var footprint = MapCells.Footprint(origin, size.X, size.Y).ToList();
        var clashes = CellClashCheck.Find(footprint, game, CellClashCheck.DefaultModRoots(game));
        foreach (var clash in clashes)
        {
            Console.Error.WriteLine(
                $"{(options.ContainsKey("allow-clash") ? "Warning" : "Error")}: cells " +
                $"{string.Join(" ", clash.Cells.Take(8))}{(clash.Cells.Count > 8 ? " ..." : "")} " +
                $"are already used by {clash.MapName} ({clash.Source}).");
        }
        if (clashes.Count > 0 && !options.ContainsKey("allow-clash"))
        {
            Console.Error.WriteLine("Pick another --at position, or add --allow-clash if you mean to replace those cells.");
            return 3;
        }

        PzToolsInstall? tools = null;
        if (options.TryGetValue("tools", out var toolsPath))
        {
            tools = PzToolsInstall.TryOpen(toolsPath)
                ?? throw new ArgumentException($"No PZWorldEd, TileZed or BuildingEd program found in '{toolsPath}'.");
        }

        var result = NewMapCreator.Create(map);
        if (tools is not null)
        {
            var configDir = PzToolsSettings.ConfigDirectoryFor(tools);
            if (Directory.Exists(configDir))
            {
                WorldEdThumbnails.Show(configDir, result.ProjectFile, footprint.Select(c => (c.X - origin.X, c.Y - origin.Y)));
                Console.WriteLine("  Cell previews switched on in WorldEd.");
            }
            else
            {
                Console.Error.WriteLine($"Warning: tools config folder '{configDir}' not found; cell previews not switched on.");
            }
        }
        Console.WriteLine($"Created {title}");
        Console.WriteLine($"  WorldEd project: {result.ProjectFile}");
        Console.WriteLine($"  Mod folder:      {result.ModFolder}");
        Console.WriteLine($"  Map files go to: {result.MapFolder}");
        Console.WriteLine($"  Players start at {result.FirstSpawn.X},{result.FirstSpawn.Y}.");
        Console.WriteLine($"Next steps are in {Path.Combine(map.ProjectFolder, "NEXT-STEPS.txt")}");
        return 0;
    }

    private static int CheckMap(string[] args)
    {
        if (args.Length == 0 || args[0].StartsWith("--", StringComparison.Ordinal))
            throw new ArgumentException("Give the map folder to check, like: pzmw check \"%USERPROFILE%\\Zomboid\\Workshop\\MyTown\"");
        var folder = Path.GetFullPath(args[0]);
        var options = ParseOptions(args.Skip(1));

        GameInstall? game = null;
        try { game = ResolveGame(options); }
        catch (ArgumentException ex) { Console.Error.WriteLine($"Warning: {ex.Message} Skipping the vanilla map check."); }

        var findings = MapChecker.Check(folder, game, CellClashCheck.DefaultModRoots(game));
        foreach (var finding in findings)
        {
            var mark = finding.Level switch
            {
                FindingLevel.Ok => "  OK     ",
                FindingLevel.Warning => "  CHECK  ",
                _ => "  FIX    ",
            };
            Console.WriteLine(mark + finding.Message);
        }

        var problems = findings.Count(f => f.Level == FindingLevel.Problem);
        var warnings = findings.Count(f => f.Level == FindingLevel.Warning);
        Console.WriteLine(problems == 0
            ? $"Ready to publish{(warnings > 0 ? $", but look at the {warnings} item(s) marked CHECK" : "")}."
            : $"{problems} problem(s) to fix before publishing.");
        return problems == 0 ? 0 : 4;
    }

    private static int MakePictures(string[] args)
    {
        if (args.Length == 0 || args[0].StartsWith("--", StringComparison.Ordinal))
            throw new ArgumentException("Give the WorldEd project file, like: pzmw make-pictures \"Documents\\PZ Map Projects\\MyTown\\MyTown.pzw\"");
        var options = ParseOptions(args.Skip(1));
        options.TryGetValue("title", out var title);
        var result = MapPictures.Make(Path.GetFullPath(args[0]), title);
        foreach (var path in result.Written)
            Console.WriteLine($"Wrote {path}");
        if (result.MissingCells.Count > 0)
            Console.WriteLine($"No WorldEd picture yet for cell(s) {string.Join(" ", result.MissingCells)}; drawn as plain ground. " +
                "In WorldEd, right-click those cells and tick Show Thumbnail, then run this again.");
        return 0;
    }

    private static CellPos ParsePair(string text, string name)
    {
        var parts = text.Split(',', 'x', 'X');
        if (parts.Length == 2 && int.TryParse(parts[0].Trim(), out var a) && int.TryParse(parts[1].Trim(), out var b))
            return new CellPos(a, b);
        throw new ArgumentException($"{name} needs two numbers, like 60,40.");
    }

    private static GameInstall ResolveGame(Dictionary<string, string> options)
    {
        if (options.TryGetValue("game", out var gamePath))
        {
            return GameInstall.TryOpen(gamePath)
                ?? throw new ArgumentException($"'{gamePath}' is not a Project Zomboid install folder.");
        }
        return GameLocator.FindInstalls().FirstOrDefault()
            ?? throw new ArgumentException("Project Zomboid was not found through Steam. Pass --game <folder>.");
    }

    private static string Describe(GameBuild build) => build switch
    {
        GameBuild.Build42 => "Build 42",
        GameBuild.Build41 => "Build 41 or older",
        _ => "unknown (Tiles2x.pack missing)",
    };

    private static string Require(Dictionary<string, string> options, string name) =>
        options.TryGetValue(name, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value
            : throw new ArgumentException($"Missing --{name} <folder>.");

    private static readonly HashSet<string> Flags = new(StringComparer.OrdinalIgnoreCase) { "force", "allow-clash" };

    internal static Dictionary<string, string> ParseOptions(IEnumerable<string> args)
    {
        var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        using var e = args.GetEnumerator();
        while (e.MoveNext())
        {
            var name = e.Current;
            if (!name.StartsWith("--"))
                throw new ArgumentException($"Unexpected argument '{name}'.");
            if (Flags.Contains(name[2..]))
            {
                options[name[2..]] = "true";
                continue;
            }
            if (!e.MoveNext())
                throw new ArgumentException($"Missing value for {name}.");
            options[name[2..]] = e.Current;
        }
        return options;
    }
}
