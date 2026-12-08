using System.Text;

namespace PzMapWizard.Core.Game;

/// <summary>The tile properties the map checks care about.</summary>
[Flags]
public enum TileFlags
{
    None = 0,
    /// <summary>A floor you can stand on (solidfloor).</summary>
    Floor = 1 << 0,
    /// <summary>Fills its square so nobody can walk there (solid, solidtrans).</summary>
    Solid = 1 << 1,
    /// <summary>A wall, window or fence along the north edge.</summary>
    BlocksNorth = 1 << 2,
    /// <summary>A wall, window or fence along the west edge.</summary>
    BlocksWest = 1 << 3,
    /// <summary>A door or door frame on the north edge.</summary>
    DoorNorth = 1 << 4,
    /// <summary>A door or door frame on the west edge.</summary>
    DoorWest = 1 << 5,
    /// <summary>A window on the north edge: a way in, but not a proper one.</summary>
    WindowNorth = 1 << 6,
    /// <summary>A window on the west edge.</summary>
    WindowWest = 1 << 7,
    /// <summary>Low enough to climb over (HoppableN / HoppableW cancel the block).</summary>
    HoppableNorth = 1 << 8,
    HoppableWest = 1 << 9,
    Water = 1 << 10,
    Stairs = 1 << 11,
    Tree = 1 << 12,
    /// <summary>Part of a garage door; it sits on the wall edge like any other door.</summary>
    GarageDoor = 1 << 13,
}

/// <summary>
/// Tile properties from the game's tile definitions (and any mod tile packs):
/// enough to tell floors, walls, doors and furniture apart in a built map.
/// </summary>
/// <remarks>
/// Reads both forms the game uses: the text form in media/tile_definitions/*.tiles.txt
/// (tileset { file = name, size = cols,rows, tile { xy = x,y, key = value } }) and the
/// binary .tiles form mod tile packs ship ("tdef", version, tileset count, then per
/// tileset: name\n, image\n, columns, rows, [id], tile count, and per tile a property
/// count and name\n value\n pairs). Layouts from PZ Mapping Tools' TileZed (GPL).
/// </remarks>
public sealed class TileDefinitions
{
    private readonly Dictionary<string, TileFlags> _tiles = new(StringComparer.Ordinal);
    private readonly HashSet<string> _tilesets = new(StringComparer.Ordinal);

    /// <summary>Tile sets the game draws even though no definition lists them.</summary>
    private static readonly string[] AlwaysKnown = { "jumbo_tree_01" };

    public TileDefinitions()
    {
        foreach (var name in AlwaysKnown)
            _tilesets.Add(name);
    }

    public int TilesetCount => _tilesets.Count;

    public bool HasTileset(string tileset) => _tilesets.Contains(tileset);

    /// <summary>The flags of a tile such as "walls_exterior_house_01_3"; None for unknown tiles.</summary>
    public TileFlags this[string tileName] => _tiles.TryGetValue(tileName, out var f) ? f : TileFlags.None;

    /// <summary>Splits "fixtures_doors_01_12" into ("fixtures_doors_01", 12).</summary>
    public static (string Tileset, int Index) SplitName(string tileName)
    {
        var cut = tileName.LastIndexOf('_');
        if (cut <= 0 || !int.TryParse(tileName.AsSpan(cut + 1), out var index))
            return (tileName, -1);
        return (tileName[..cut], index);
    }

    /// <summary>The game's own definitions, from media/tile_definitions, or null when there are none.</summary>
    public static TileDefinitions? LoadGame(GameInstall game)
    {
        var folder = Path.Combine(game.MediaPath, "tile_definitions");
        var files = Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder, "*.tiles.txt").OrderBy(f => f, StringComparer.Ordinal).ToList()
            : new List<string>();
        if (files.Count == 0)
            return null;
        var defs = new TileDefinitions();
        foreach (var file in files)
            defs.AddFile(file);
        return defs;
    }

    /// <summary>Adds a .tiles.txt or binary .tiles file. Returns false when it can't be read.</summary>
    public bool AddFile(string path)
    {
        try
        {
            if (path.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
                AddText(File.ReadAllText(path));
            else
                AddBinary(File.ReadAllBytes(path));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException
                                       or ArgumentOutOfRangeException or FormatException)
        {
            return false;
        }
    }

    /// <summary>Tile definition files inside a mod folder (any version folder, any depth up to media).</summary>
    public static IEnumerable<string> FindInMod(string modFolder)
    {
        if (!Directory.Exists(modFolder))
            return Array.Empty<string>();
        var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 4, IgnoreInaccessible = true };
        return Directory.EnumerateFiles(modFolder, "*.tiles", options)
            .Concat(Directory.EnumerateFiles(modFolder, "*.tiles.txt", options))
            .Where(f => f.Replace('\\', '/').Contains("/media/", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Tile definition files in the installed mods, for the tile sets a map uses
    /// that the game doesn't have. Searches each mod root a few folders deep.
    /// </summary>
    public static IEnumerable<string> FindInModRoots(IEnumerable<string> modRoots)
    {
        var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 7, IgnoreInaccessible = true };
        foreach (var root in modRoots.Where(Directory.Exists))
        {
            foreach (var file in Directory.EnumerateFiles(root, "*.tiles", options)
                         .Concat(Directory.EnumerateFiles(root, "*.tiles.txt", options)))
            {
                if (file.Replace('\\', '/').Contains("/media/", StringComparison.OrdinalIgnoreCase))
                    yield return file;
            }
        }
    }

    internal void AddText(string text)
    {
        // A tiny reader for the block format: name { key = value ... child { ... } }.
        var lines = text.Split('\n');
        string? tileset = null;
        var columns = 0;
        var depth = 0;
        int tileIndex = -1;
        TileFlags tileFlags = TileFlags.None;
        string? pendingBlock = null;

        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("/*") || line.StartsWith("//"))
                continue;
            if (line.EndsWith('{') && line != "{")
            {
                // "tileset {" on one line.
                pendingBlock = line[..^1].Trim();
                line = "{";
            }
            if (line == "{")
            {
                depth++;
                if (depth == 1 && pendingBlock != "tileset")
                    tileset = null;
                if (depth == 2 && pendingBlock == "tile")
                {
                    tileIndex = -1;
                    tileFlags = TileFlags.None;
                }
                continue;
            }
            if (line == "}")
            {
                if (depth == 2 && tileset is not null && tileIndex >= 0)
                    _tiles[$"{tileset}_{tileIndex}"] = tileFlags;
                if (depth == 1)
                    tileset = null;
                depth = Math.Max(0, depth - 1);
                continue;
            }

            var eq = line.IndexOf('=');
            if (eq < 0)
            {
                pendingBlock = line;
                continue;
            }
            var key = line[..eq].Trim();
            var value = line[(eq + 1)..].Trim();
            if (depth == 1)
            {
                if (key == "file")
                {
                    tileset = value;
                    _tilesets.Add(value);
                }
                else if (key == "size")
                {
                    var parts = value.Split(',');
                    columns = parts.Length == 2 && int.TryParse(parts[0], out var c) ? c : 0;
                }
            }
            else if (depth == 2)
            {
                if (key == "xy")
                {
                    var parts = value.Split(',');
                    if (parts.Length == 2 && int.TryParse(parts[0], out var x) && int.TryParse(parts[1], out var y) && columns > 0)
                        tileIndex = x + y * columns;
                }
                else
                {
                    tileFlags |= FlagFor(key);
                }
            }
        }
    }

    internal void AddBinary(byte[] data)
    {
        var at = 0;
        int ReadInt()
        {
            if (at + 4 > data.Length)
                throw new InvalidDataException("Tile definitions cut short.");
            var v = BitConverter.ToInt32(data, at);
            at += 4;
            return v;
        }
        string ReadString()
        {
            var end = Array.IndexOf(data, (byte)'\n', at);
            if (end < 0)
                throw new InvalidDataException("Tile definitions cut short.");
            var s = Encoding.Latin1.GetString(data, at, end - at);
            at = end + 1;
            return s;
        }

        var version = 0;
        if (data.Length >= 4 && Encoding.ASCII.GetString(data, 0, 4) == "tdef")
        {
            at = 4;
            version = ReadInt();
        }
        var tilesets = ReadInt();
        if (tilesets < 0 || tilesets > 8192)
            throw new InvalidDataException("Unexpected tile set count.");
        for (var i = 0; i < tilesets; i++)
        {
            var name = ReadString();
            ReadString(); // image file
            var columns = ReadInt();
            var rows = ReadInt();
            if (version > 0)
                ReadInt(); // id
            var count = ReadInt();
            if (columns < 0 || rows < 0 || count < 0 || count > columns * rows)
                throw new InvalidDataException("Unexpected tile count.");
            _tilesets.Add(name);
            for (var t = 0; t < count; t++)
            {
                var props = ReadInt();
                if (props < 0 || props > 4096)
                    throw new InvalidDataException("Unexpected property count.");
                var flags = TileFlags.None;
                for (var p = 0; p < props; p++)
                {
                    flags |= FlagFor(ReadString());
                    ReadString();
                }
                if (flags != TileFlags.None)
                    _tiles[$"{name}_{t}"] = flags;
            }
        }
    }

    private static TileFlags FlagFor(string key) => key switch
    {
        "solidfloor" => TileFlags.Floor,
        "solid" or "solidtrans" => TileFlags.Solid,
        "WallN" or "WallNTrans" or "collideN" => TileFlags.BlocksNorth,
        "WallW" or "WallWTrans" or "collideW" => TileFlags.BlocksWest,
        "WallNW" or "WallNWTrans" => TileFlags.BlocksNorth | TileFlags.BlocksWest,
        "doorN" or "doorFrN" or "DoorWallN" => TileFlags.DoorNorth,
        "doorW" or "doorFrW" or "DoorWallW" => TileFlags.DoorWest,
        "windowN" or "WindowN" => TileFlags.WindowNorth,
        "windowW" or "WindowW" => TileFlags.WindowWest,
        "HoppableN" => TileFlags.HoppableNorth,
        "HoppableW" => TileFlags.HoppableWest,
        "water" => TileFlags.Water,
        "stairsBN" or "stairsMN" or "stairsTN" or "stairsBW" or "stairsMW" or "stairsTW" => TileFlags.Stairs,
        "tree" => TileFlags.Tree,
        "GarageDoor" => TileFlags.GarageDoor,
        _ => TileFlags.None,
    };
}
