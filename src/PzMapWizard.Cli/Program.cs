using PzMapWizard.Core.Buildings;
using PzMapWizard.Core.Conversion;
using PzMapWizard.Core.Game;
using PzMapWizard.Core.Packs;
using PzMapWizard.Core.Projects;
using PzMapWizard.Core.RealPlace;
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
                       [--starter-town] [--real-place "<lat, lon>"]
              Create a WorldEd project and a Build 42 mod folder for a new map,
              wired so Generate Lots writes straight into the mod. --at is the
              world cell of the top-left corner (256-square cells); --size
              defaults to 1,1. Stops if the cells are already used by the
              vanilla map or another installed map, unless --allow-clash.
              With --tools (the PZ Mapping Tools folder), cell previews are
              switched on in WorldEd for the new project. --starter-town adds a
              road with three houses, a corner shop and a garage to the first cell.
              --real-place starts the map from that spot (the middle of the map),
              downloading roads, water, woods, parks and buildings from
              OpenStreetMap into BMP pictures for WorldEd's BMP To TMX. Accepts
              "lat, lon" or a Google Maps / OpenStreetMap link; up to 8x8 cells.
              --osm-file <file.json> uses a saved Overpass answer ("out geom")
              instead of downloading.
          pzmw house --out <file.tbx> [--project <file.pzw> --cell <x,y> --at <x,y>]
              Write a small furnished house (two bedrooms, bathroom, living room,
              kitchen, roof) as a BuildingEd building. With --project, also place
              it in that WorldEd project: --cell is the cell inside the project
              (0,0 is the top-left cell) and --at the square inside that cell
              for the house's top-left corner.

          pzmw check <map folder> [--game <folder>]
              Checks a map before you publish it: mod and map files, Generate
              Lots output, zombie amounts, spawn points, cells shared with other
              maps, and the Workshop preview picture. Give the map's folder in
              Zomboid/Workshop or its mod folder.

          pzmw workshop <map folder> [--prepare] [--workshop <folder>]
              Checks a map against the game's Workshop upload rules (folder
              layout, preview.png, file types, workshop.txt). With --prepare,
              copies it into Zomboid/Workshop (leaving out editing files), makes
              a 256 x 256 preview.png from the map's poster when needed, and
              writes workshop.txt with the Build 42 and Map tags. Then upload it
              from the game: main menu > Workshop > Create and update items.

          pzmw old-maps [--game <folder>]
              List the Build 41 maps in your subscribed and installed mods.

          pzmw convert --map <old map folder> --project <folder> --tiles <folder>
                       [--id <MyMap>] [--title "<name>"] [--workshop <folder>]
                       [--game <folder>] [--reverse-mapper <folder>] [--tools <folder>]
              Turn a Build 41 map into a Build 42 WorldEd project and mod.
              --project is PZ Reverse Mapper's output folder: run Reverse Mapper
              on the old map folder first with the output grid set to
              "Native TMX 256 x 256", or give --reverse-mapper (a folder with
              PZReverseMapper.Cli.exe) to have it run for you. Keeps only the parts
              the old map changed, takes out tiles Build 42 doesn't have, rescales
              zombies and spawn points, and makes the mod in Zomboid/Workshop.
              With --tools, cell previews are switched on in WorldEd.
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
                "house" => House(ParseOptions(args.Skip(1))),
                "check" => CheckMap(args.Skip(1).ToArray()),
                "workshop" => Workshop(args.Skip(1).ToArray()),
                "old-maps" => ListOldMaps(ParseOptions(args.Skip(1))),
                "convert" => Convert(ParseOptions(args.Skip(1))),
                null or "help" or "--help" or "-h" => PrintUsage(0),
                _ => PrintUsage(1),
            };
        }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine($"Error: {ex.Message}");
            return 1;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException)
        {
            Console.Error.WriteLine($"Error: {ex.Message}");
            return 2;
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
            Path.GetFullPath(project), Path.GetFullPath(workshop), description ?? "",
            StarterTown: options.ContainsKey("starter-town"));
        PlaceArea? area = null;
        if (options.TryGetValue("real-place", out var placeText))
        {
            var centre = PlaceArea.ParsePosition(placeText)
                ?? throw new ArgumentException("--real-place needs a position such as \"38.2028, -85.7620\", or a map link.");
            area = new PlaceArea(centre, size.X, size.Y);
            var areaProblems = area.Validate();
            if (areaProblems.Count > 0)
                throw new ArgumentException(string.Join(" ", areaProblems));
        }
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

        if (area is not null)
        {
            IReadOnlyList<OsmFeature> features;
            if (options.TryGetValue("osm-file", out var osmFile))
            {
                features = OverpassJson.Parse(File.ReadAllText(osmFile));
            }
            else
            {
                Console.WriteLine("Downloading the place from OpenStreetMap...");
                features = new OverpassClient().FetchAsync(area).GetAwaiter().GetResult();
            }
            var terrain = TerrainBuilder.Build(area, features);
            Console.WriteLine($"  {features.Count} features: {terrain.RoadCount} roads and paths, {terrain.BuildingCount} buildings.");
            map = map with { RealPlace = terrain };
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

    private static int House(Dictionary<string, string> options)
    {
        var output = Path.GetFullPath(Require(options, "out"));
        if (!output.EndsWith(".tbx", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("--out must end in .tbx.");
        var house = StarterHouse.Build();
        TbxWriter.Write(house, output);
        Console.WriteLine($"Wrote {output}");

        if (options.TryGetValue("project", out var project))
        {
            var cell = ParsePair(Require(options, "cell"), "--cell");
            var at = ParsePair(Require(options, "at"), "--at");
            ProjectLots.Add(project, cell.X, cell.Y, at.X, at.Y, output, house.Width, house.Height);
            Console.WriteLine($"Placed it in {project}, cell {cell.X},{cell.Y} at {at.X},{at.Y}.");
        }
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

    private static int Workshop(string[] args)
    {
        if (args.Length == 0 || args[0].StartsWith("--", StringComparison.Ordinal))
            throw new ArgumentException("Give the map folder, like: pzmw workshop \"%USERPROFILE%\\Zomboid\\Workshop\\MyTown\" --prepare");
        var prepare = args.Contains("--prepare");
        var options = ParseOptions(args.Skip(1).Where(a => a != "--prepare"));
        var root = options.TryGetValue("workshop", out var w) ? Path.GetFullPath(w) : WorkshopPrep.DefaultWorkshopFolder();

        var plan = WorkshopPrep.Plan(Path.GetFullPath(args[0]), root);
        if (prepare && plan.Fixes.Count > 0 && !plan.HasBlockingProblems)
        {
            var item = WorkshopPrep.Apply(plan);
            Console.WriteLine($"Prepared {item}");
            plan = WorkshopPrep.Plan(item, root);
        }

        foreach (var finding in plan.Findings)
        {
            var mark = finding.Level switch
            {
                FindingLevel.Ok => "  OK     ",
                FindingLevel.Warning => "  CHECK  ",
                _ => "  FIX    ",
            };
            Console.WriteLine(mark + finding.Message);
        }
        foreach (var fix in plan.Fixes)
            Console.WriteLine($"  TODO   {fix} (run again with --prepare)");

        if (plan.HasBlockingProblems)
            return 4;
        if (plan.Fixes.Count == 0)
            Console.WriteLine($"Ready: in the game, click Workshop > Create and update items, and choose {Path.GetFileName(plan.ItemFolder)}.");
        return 0;
    }

    private static int ListOldMaps(Dictionary<string, string> options)
    {
        var game = ResolveGame(options);
        var maps = OldMaps.Find(CellClashCheck.DefaultModRoots(game));
        if (maps.Count == 0)
        {
            Console.WriteLine("No Build 41 maps found in your mods.");
            return 0;
        }
        foreach (var map in maps)
        {
            var notes = new List<string>();
            if (map.HasBuild42Version) notes.Add("already has a Build 42 version");
            if (map.HasOwnTiles) notes.Add("uses its own tiles, can't convert yet");
            Console.WriteLine($"{map.Describe()}{(notes.Count > 0 ? $"  [{string.Join("; ", notes)}]" : "")}");
            Console.WriteLine($"  {map.MapFolder}");
        }
        return 0;
    }

    private static int Convert(Dictionary<string, string> options)
    {
        var mapFolder = Require(options, "map");
        var map = OldMaps.FromFolder(mapFolder)
            ?? throw new ArgumentException($"'{mapFolder}' has no Build 41 map files (X_Y.lotheader).");
        var game = ResolveGame(options);
        var title = options.TryGetValue("title", out var t) ? t : $"{map.Title} (Build 42)";
        var id = options.TryGetValue("id", out var i) ? i : MapPlacement.IdFromTitle(title);
        var project = Path.GetFullPath(Require(options, "project"));
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var workshop = options.TryGetValue("workshop", out var w) ? w : Path.Combine(home, "Zomboid", "Workshop");

        PzToolsInstall? tools = null;
        if (options.TryGetValue("tools", out var toolsPath))
        {
            tools = PzToolsInstall.TryOpen(toolsPath)
                ?? throw new ArgumentException($"No PZWorldEd, TileZed or BuildingEd program found in '{toolsPath}'.");
        }
        var tiles = options.TryGetValue("tiles", out var tilesPath) ? tilesPath
            : tools is not null ? PzToolsSettings.Read(tools).TilesDirectory
            : null;
        if (string.IsNullOrWhiteSpace(tiles))
            throw new ArgumentException("Missing --tiles <folder> (the mapping tools' Tiles folder).");

        if (options.TryGetValue("reverse-mapper", out var rmFolder))
        {
            var cli = ReverseMapper.FindCli(rmFolder)
                ?? throw new ArgumentException($"No {ReverseMapper.CliExe} in '{rmFolder}'.");
            Console.WriteLine($"Running Reverse Mapper on {map.MapFolder}...");
            ReverseMapper.Run(cli, map, project, game, id);
        }

        var conversion = new ConversionOptions(map, id, title, project, Path.GetFullPath(workshop), game,
            TilesDirectory.Normalize(tiles));
        var problems = Build41Converter.Validate(conversion);
        if (problems.Count > 0)
        {
            foreach (var problem in problems)
                Console.Error.WriteLine($"Error: {problem}");
            return 1;
        }

        var result = Build41Converter.Convert(conversion, new Progress<string>(m => Console.WriteLine($"  {m}")));
        if (tools is not null)
        {
            var configDir = PzToolsSettings.ConfigDirectoryFor(tools);
            if (Directory.Exists(configDir))
                WorldEdThumbnails.Show(configDir, result.ProjectFile,
                    Build41Converter.ProjectCells(result.ProjectFile));
        }

        Console.WriteLine($"Converted {map.Title}");
        foreach (var cell in result.Cells)
        {
            Console.WriteLine(cell.Chunks.IsWholeCell
                ? $"  Cell {cell.X},{cell.Y}: whole cell kept."
                : $"  Cell {cell.X},{cell.Y}: kept {cell.Chunks.Selected.Count} of {cell.Chunks.WithContent} areas; the rest matches the game's own map.");
        }
        if (result.RemovedTileSets.Count > 0)
            Console.WriteLine($"  Took out tiles Build 42 doesn't have: {string.Join(", ", result.RemovedTileSets)}" +
                (result.TilesRemovedInKeptArea > 0 ? $" ({result.TilesRemovedInKeptArea} in the kept areas)." : " (none in the kept areas)."));
        if (result.BlankPictures.Count > 0)
            Console.WriteLine($"  Added blank pictures to the Tiles folder for tiles the game draws itself: {string.Join(", ", result.BlankPictures)}.");
        Console.WriteLine($"  Spawn points: {result.SpawnPoints}. Highest zombie amount: {result.MaxZombieIntensity}.");
        Console.WriteLine($"  WorldEd project: {result.ProjectFile}");
        Console.WriteLine($"  Mod folder:      {result.ModFolder}");
        Console.WriteLine("Next: open the project in WorldEd and run File > Generate Lots 8x8 > All Cells.");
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

    private static readonly HashSet<string> Flags = new(StringComparer.OrdinalIgnoreCase) { "force", "allow-clash", "starter-town" };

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
