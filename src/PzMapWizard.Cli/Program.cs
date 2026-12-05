using PzMapWizard.Core.Game;
using PzMapWizard.Core.Packs;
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
                null or "help" or "--help" or "-h" => PrintUsage(0),
                _ => PrintUsage(1),
            };
        }
        catch (ArgumentException ex)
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

    private static readonly HashSet<string> Flags = new(StringComparer.OrdinalIgnoreCase) { "force" };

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
