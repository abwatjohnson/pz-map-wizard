using System.Globalization;
using System.Text.RegularExpressions;
using PzMapWizard.Core.Conversion;
using PzMapWizard.Core.Game;

namespace PzMapWizard.Core.Projects;

/// <summary>
/// Looks inside a map's built files (the .lotheader and .lotpack files Generate
/// Lots writes) for the mistakes players run into: doors blocked by furniture,
/// rooms with no way in, holes in upper floors, spawn points inside walls, and
/// tiles the game doesn't have. Works on any Build 42 map, whatever made it.
/// </summary>
public static partial class MapInspector
{
    /// <summary>How many places to name before saying "and N more".</summary>
    public const int ExamplesShown = 4;

    private const int Size = Build42Lots.CellSize;

    [GeneratedRegex(@"posX\s*=\s*(-?\d+)\s*,\s*posY\s*=\s*(-?\d+)(?:\s*,\s*posZ\s*=\s*(-?\d+))?")]
    private static partial Regex Spawn();

    /// <summary>
    /// Checks one map folder. <paramref name="defs"/> are the game's tile definitions
    /// (null when the game wasn't found: then only the checks that don't need them run).
    /// <paramref name="extraDefinitions"/> are tile definition files from mods, searched
    /// only when the map uses tile sets the game doesn't have.
    /// </summary>
    public static void Inspect(string mapFolder, string name, IReadOnlyCollection<CellPos> cells,
        TileDefinitions? defs, Func<IEnumerable<string>> extraDefinitions,
        Action<string> ok, Action<string> warn, Action<string> problem)
    {
        var world = World.Load(mapFolder, cells);
        if (world.Cells.Count == 0)
            return;

        if (defs is null)
        {
            warn($"Map {name}: couldn't read the game's tile definitions, so doors, rooms, floors and spawn points weren't checked. Set the game folder in step 1.");
            return;
        }

        CheckTiles(world, name, defs, extraDefinitions, ok, warn, problem);
        world.ApplyFlags(defs);
        CheckDoors(world, name, ok, problem);
        CheckRooms(world, name, ok, warn, problem);
        CheckFloors(world, name, ok, problem);
        CheckSpawnSquares(world, mapFolder, name, ok, problem);
    }

    private static void CheckTiles(World world, string name, TileDefinitions defs, Func<IEnumerable<string>> extraDefinitions,
        Action<string> ok, Action<string> warn, Action<string> problem)
    {
        var used = world.Cells.Values.SelectMany(c => c.Lots.TileNames)
            .Select(t => TileDefinitions.SplitName(t).Tileset)
            .ToHashSet(StringComparer.Ordinal);
        var missing = used.Where(t => !defs.HasTileset(t)).OrderBy(t => t, StringComparer.Ordinal).ToList();
        if (missing.Count == 0)
        {
            ok($"Map {name}: every tile it uses is one the game has.");
            return;
        }

        // Look for them in installed tile packs.
        var fromMods = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in extraDefinitions())
        {
            var before = missing.Where(t => !fromMods.ContainsKey(t)).ToList();
            if (before.Count == 0)
                break;
            var one = new TileDefinitions();
            if (!one.AddFile(file))
                continue;
            defs.AddFile(file); // so their walls and doors count in the other checks
            foreach (var t in before.Where(one.HasTileset))
                fromMods[t] = ModNameOf(file);
        }

        var nowhere = missing.Where(t => !fromMods.ContainsKey(t)).ToList();
        if (fromMods.Count > 0)
        {
            var packs = fromMods.Values.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(p => p).ToList();
            warn($"Map {name}: uses tiles from {Join(packs)}. Players need {(packs.Count == 1 ? "that mod" : "those mods")} too, so list {(packs.Count == 1 ? "it" : "them")} as required on the Workshop page and in mod.info (require=).");
        }
        if (nowhere.Count > 0)
            problem($"Map {name}: uses {nowhere.Count} tile set{(nowhere.Count == 1 ? "" : "s")} the game doesn't have and no installed mod provides ({Join(nowhere.Take(ExamplesShown))}{More(nowhere.Count)}). They'll show as black or invisible squares.");
    }

    private static string ModNameOf(string definitionFile)
    {
        // .../mods/<ModName>/42/media/x.tiles or .../<workshop id>/mods/<ModName>/media/x.tiles
        var parts = definitionFile.Replace('\\', '/').Split('/');
        var mods = Array.FindLastIndex(parts, p => p.Equals("mods", StringComparison.OrdinalIgnoreCase));
        if (mods >= 0 && mods + 1 < parts.Length - 1)
            return parts[mods + 1];
        var media = Array.FindLastIndex(parts, p => p.Equals("media", StringComparison.OrdinalIgnoreCase));
        return media > 0 ? parts[media - 1] : Path.GetFileName(definitionFile);
    }

    private static void CheckDoors(World world, string name, Action<string> ok, Action<string> problem)
    {
        var blocked = new List<string>();
        foreach (var (cell, data) in world.Cells)
        {
            foreach (var (level, layer) in data.Levels)
            {
                for (var y = 0; y < Size; y++)
                for (var x = 0; x < Size; x++)
                {
                    var f = layer.Flags[x + y * Size];
                    if ((f & TileFlags.DoorNorth) != 0 && (IsBlocking(f) || IsBlocking(world.FlagsAt(cell, x, y - 1, level))))
                        blocked.Add(Where(cell, x, y, level));
                    if ((f & TileFlags.DoorWest) != 0 && (IsBlocking(f) || IsBlocking(world.FlagsAt(cell, x - 1, y, level))))
                        blocked.Add(Where(cell, x, y, level));
                }
            }
        }
        if (blocked.Count == 0)
            ok($"Map {name}: no doors are blocked by furniture.");
        else
            problem($"Map {name}: {Count(blocked.Count, "door is", "doors are")} blocked by furniture or another solid object right in front of {(blocked.Count == 1 ? "it" : "them")}: {Join(blocked.Take(ExamplesShown))}{More(blocked.Count)}.");
    }

    private static void CheckRooms(World world, string name, Action<string> ok, Action<string> warn, Action<string> problem)
    {
        // Walk outwards from everywhere outdoors on the ground floor, through doors only,
        // then again through windows too, and see which rooms were never reached.
        var byDoor = world.Reach(throughWindows: false);
        var byWindow = world.Reach(throughWindows: true);

        var noWay = new List<string>();
        var windowOnly = new List<string>();
        var groundRooms = 0;
        foreach (var (cell, data) in world.Cells)
        {
            if (!data.Levels.ContainsKey(0))
                continue;
            for (var r = 0; r < data.Lots.Rooms.Count; r++)
            {
                var room = data.Lots.Rooms[r];
                if (room.Level != 0 || room.Rects.Count == 0)
                    continue;
                groundRooms++;
                var squares = data.RoomSquares(r).ToList();
                if (squares.Count == 0 || squares.Any(s => byDoor.Contains(Key(cell, s.X, s.Y))))
                    continue;
                var label = $"{Pretty(room.Name)} {Where(cell, room.Rects[0].X, room.Rects[0].Y, 0)}";
                if (squares.Any(s => byWindow.Contains(Key(cell, s.X, s.Y))))
                    windowOnly.Add(label);
                else
                    noWay.Add(label);
            }
        }

        if (groundRooms == 0)
            return;
        if (noWay.Count == 0 && windowOnly.Count == 0)
            ok($"Map {name}: every ground floor room can be walked into through a door.");
        if (noWay.Count > 0)
            problem($"Map {name}: {Count(noWay.Count, "room has", "rooms have")} no way in from outside: {Join(noWay.Take(ExamplesShown))}{More(noWay.Count)}. Check for a missing door, or a door with a wall or furniture behind it.");
        if (windowOnly.Count > 0)
            warn($"Map {name}: {Count(windowOnly.Count, "room", "rooms")} can only be reached by climbing through a window: {Join(windowOnly.Take(ExamplesShown))}{More(windowOnly.Count)}. That's fine if you meant it.");
    }

    private static void CheckFloors(World world, string name, Action<string> ok, Action<string> problem)
    {
        var holes = new List<string>();
        var upperRooms = 0;
        foreach (var (cell, data) in world.Cells)
        {
            for (var r = 0; r < data.Lots.Rooms.Count; r++)
            {
                var room = data.Lots.Rooms[r];
                if (room.Level < 1)
                    continue;
                upperRooms++;
                var missing = data.RoomSquares(r)
                    .Where(s => (world.FlagsAt(cell, s.X, s.Y, room.Level) & TileFlags.Floor) == 0
                                // The opening at the top of a staircase has no floor on purpose.
                                && !NearStairs(world, cell, s.X, s.Y, room.Level - 1))
                    .ToList();
                if (missing.Count > 0)
                    holes.Add($"{Pretty(room.Name)} {Where(cell, missing[0].X, missing[0].Y, room.Level)}" +
                              (missing.Count > 1 ? $" ({missing.Count} squares)" : ""));
            }
        }
        if (upperRooms == 0)
            return;
        if (holes.Count == 0)
            ok($"Map {name}: upstairs rooms have floors everywhere.");
        else
            problem($"Map {name}: {Count(holes.Count, "upstairs room has", "upstairs rooms have")} squares with no floor, so players would fall through: {Join(holes.Take(ExamplesShown))}{More(holes.Count)}.");
    }

    private static bool NearStairs(World world, CellPos cell, int x, int y, int level)
    {
        // Stairs run three squares; the hole above them can sit beside the stair tiles.
        for (var dy = -1; dy <= 1; dy++)
        for (var dx = -1; dx <= 1; dx++)
            if ((world.FlagsAt(cell, x + dx, y + dy, level) & TileFlags.Stairs) != 0)
                return true;
        return false;
    }

    private static void CheckSpawnSquares(World world, string mapFolder, string name, Action<string> ok, Action<string> problem)
    {
        var file = Path.Combine(mapFolder, "spawnpoints.lua");
        if (!File.Exists(file))
            return;
        var bad = new List<string>();
        var count = 0;
        foreach (Match m in Spawn().Matches(File.ReadAllText(file)))
        {
            var wx = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            var wy = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            var z = m.Groups[3].Success ? int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture) : 0;
            var cell = new CellPos(FloorDiv(wx, Size), FloorDiv(wy, Size));
            if (!world.Cells.TryGetValue(cell, out var data) || !data.HasChunk(wx - cell.X * Size, wy - cell.Y * Size))
                continue; // outside the map is reported elsewhere; missing chunks are the game's own map
            count++;
            int x = wx - cell.X * Size, y = wy - cell.Y * Size;
            var f = world.FlagsAt(cell, x, y, z);
            var at = $"{wx},{wy}" + (z == 0 ? "" : $" on {LevelName(z)}");
            if (IsBlocking(f))
                bad.Add($"{at} is inside a wall or furniture");
            else if ((f & TileFlags.Water) != 0)
                bad.Add($"{at} is in water");
            else if (z != 0 && (f & TileFlags.Floor) == 0)
                bad.Add($"{at} has no floor");
        }
        if (count == 0)
            return;
        if (bad.Count == 0)
            ok($"Map {name}: spawn points are on clear floor.");
        else
            problem($"Map {name}: {Count(bad.Count, "spawn point", "spawn points")} would trap or drop the player: {Join(bad.Take(ExamplesShown))}{More(bad.Count)}.");
    }

    private static bool IsBlocking(TileFlags f) => (f & (TileFlags.Solid | TileFlags.Water)) != 0
                                                   && (f & (TileFlags.Tree | TileFlags.Stairs)) == 0;

    private static string Where(CellPos cell, int x, int y, int level) =>
        $"in cell {cell.X},{cell.Y} at {x},{y}" + (level == 0 ? "" : $" on {LevelName(level)}");

    private static string LevelName(int level) => level switch
    {
        > 0 => $"floor {level}",
        < 0 => $"basement level {-level}",
        _ => "the ground floor",
    };

    private static string Pretty(string roomName)
    {
        var hash = roomName.IndexOf('#'); // converted maps mark split rooms "kitchen#partial"
        var n = hash > 0 ? roomName[..hash] : roomName;
        return n.Length == 0 ? "an unnamed room" : $"the {n}";
    }

    private static string Count(int n, string one, string many) => n == 1 ? $"1 {one}" : $"{n} {many}";

    private static string Join(IEnumerable<string> items) => string.Join("; ", items);

    private static string More(int total) => total > ExamplesShown ? $"; and {total - ExamplesShown} more" : "";

    private static int FloorDiv(int a, int b) => (int)Math.Floor(a / (double)b);

    private static long Key(CellPos cell, int x, int y) => ((long)(cell.X * Size + x) << 32) | (uint)(cell.Y * Size + y);

    /// <summary>One cell's built files, with the tile flags of every square once known.</summary>
    private sealed class CellData
    {
        public required Build42Lots Lots { get; init; }
        public Dictionary<int, Layer> Levels { get; } = new();
        public bool[] Chunks { get; } = new bool[Build42Lots.ChunksPerSide * Build42Lots.ChunksPerSide];

        public bool HasChunk(int x, int y) =>
            x >= 0 && y >= 0 && x < Size && y < Size
            && Chunks[(x / Build42Lots.ChunkSize) * Build42Lots.ChunksPerSide + y / Build42Lots.ChunkSize];

        public IEnumerable<(int X, int Y)> RoomSquares(int room)
        {
            foreach (var (rx, ry, w, h) in Lots.Rooms[room].Rects)
                for (var y = Math.Max(0, ry); y < Math.Min(Size, ry + h); y++)
                for (var x = Math.Max(0, rx); x < Math.Min(Size, rx + w); x++)
                    if (HasChunk(x, y))
                        yield return (x, y);
        }
    }

    private sealed class Layer
    {
        public string[]?[] Tiles { get; } = new string[]?[Size * Size];
        public int[] Rooms { get; } = Enumerable.Repeat(-1, Size * Size).ToArray();
        public TileFlags[] Flags { get; } = new TileFlags[Size * Size];
    }

    private sealed class World
    {
        public Dictionary<CellPos, CellData> Cells { get; } = new();

        public static World Load(string mapFolder, IEnumerable<CellPos> cells)
        {
            var world = new World();
            foreach (var cell in cells)
            {
                Build42Lots? lots;
                try { lots = Build42Lots.TryOpen(mapFolder, cell.X, cell.Y); }
                catch (InvalidDataException) { continue; } // other checks report broken files
                if (lots is null)
                    continue;
                var data = new CellData { Lots = lots };
                for (var cx = 0; cx < Build42Lots.ChunksPerSide; cx++)
                for (var cy = 0; cy < Build42Lots.ChunksPerSide; cy++)
                {
                    if (!lots.HasChunk(cx, cy))
                        continue;
                    data.Chunks[cx * Build42Lots.ChunksPerSide + cy] = true;
                    foreach (var ((x, y, level), (room, tiles)) in lots.ReadSquares(cx, cy))
                    {
                        if (!data.Levels.TryGetValue(level, out var layer))
                            data.Levels[level] = layer = new Layer();
                        var i = cx * Build42Lots.ChunkSize + x + (cy * Build42Lots.ChunkSize + y) * Size;
                        layer.Tiles[i] = tiles;
                        layer.Rooms[i] = room;
                    }
                }
                world.Cells[cell] = data;
            }
            return world;
        }

        public void ApplyFlags(TileDefinitions defs)
        {
            foreach (var data in Cells.Values)
            foreach (var layer in data.Levels.Values)
            {
                for (var i = 0; i < layer.Tiles.Length; i++)
                {
                    var tiles = layer.Tiles[i];
                    if (tiles is null)
                        continue;
                    var f = TileFlags.None;
                    foreach (var t in tiles)
                    {
                        var tf = defs[t];
                        // A garage door sits in the wall line: that edge is a door, not a wall.
                        if ((tf & TileFlags.GarageDoor) != 0)
                        {
                            if ((tf & TileFlags.BlocksNorth) != 0) tf |= TileFlags.DoorNorth;
                            if ((tf & TileFlags.BlocksWest) != 0) tf |= TileFlags.DoorWest;
                        }
                        f |= tf;
                    }
                    layer.Flags[i] = f;
                }
            }
        }

        /// <summary>Flags at a square, following into the next cell; None off the map.</summary>
        public TileFlags FlagsAt(CellPos cell, int x, int y, int level)
        {
            if (x < 0 || y < 0 || x >= Size || y >= Size)
            {
                var wx = cell.X * Size + x;
                var wy = cell.Y * Size + y;
                cell = new CellPos(FloorDiv(wx, Size), FloorDiv(wy, Size));
                x = wx - cell.X * Size;
                y = wy - cell.Y * Size;
            }
            return Cells.TryGetValue(cell, out var data) && data.Levels.TryGetValue(level, out var layer)
                ? layer.Flags[x + y * Size]
                : TileFlags.None;
        }

        /// <summary>Whether the map covers a world square, and its ground floor flags.</summary>
        private bool Square(long key, out TileFlags flags)
        {
            int wx = (int)(key >> 32), wy = (int)(uint)key;
            var cell = new CellPos(FloorDiv(wx, Size), FloorDiv(wy, Size));
            int x = wx - cell.X * Size, y = wy - cell.Y * Size;
            flags = TileFlags.None;
            if (!Cells.TryGetValue(cell, out var data) || !data.HasChunk(x, y))
                return false;
            if (data.Levels.TryGetValue(0, out var layer))
                flags = layer.Flags[x + y * Size];
            return true;
        }

        /// <summary>
        /// Every ground floor square someone can walk to from outdoors, as world
        /// square keys. Squares the map doesn't cover count as open ground.
        /// </summary>
        public HashSet<long> Reach(bool throughWindows)
        {
            var reached = new HashSet<long>();
            var queue = new Queue<long>();
            var roomSquares = new HashSet<long>();
            foreach (var (cell, data) in Cells)
                for (var r = 0; r < data.Lots.Rooms.Count; r++)
                    if (data.Lots.Rooms[r].Level == 0)
                        foreach (var (x, y) in data.RoomSquares(r))
                            roomSquares.Add(Key(cell, x, y));

            // Start from every walkable outdoor square, plus the ring just outside the map.
            foreach (var (cell, data) in Cells)
            {
                for (var y = -1; y <= Size; y++)
                for (var x = -1; x <= Size; x++)
                {
                    var k = Key(cell, x, y);
                    if (roomSquares.Contains(k))
                        continue;
                    var known = Square(k, out var f);
                    if (!known || !IsBlocking(f))
                        if (reached.Add(k))
                            queue.Enqueue(k);
                }
            }

            while (queue.Count > 0)
            {
                var k = queue.Dequeue();
                int wx = (int)(k >> 32), wy = (int)(uint)k;
                var known = Square(k, out var here);
                if (!known)
                    continue; // open ground beyond the map: it only feeds its neighbours below
                Try(wx, wy - 1, EdgeOpen(here, north: true));
                Try(wx - 1, wy, EdgeOpen(here, north: false));
                Square(WorldKey(wx, wy + 1), out var south);
                Try(wx, wy + 1, EdgeOpen(south, north: true));
                Square(WorldKey(wx + 1, wy), out var east);
                Try(wx + 1, wy, EdgeOpen(east, north: false));
            }
            return reached;

            void Try(int wx, int wy, bool open)
            {
                if (!open)
                    return;
                var k = WorldKey(wx, wy);
                if (reached.Contains(k))
                    return;
                var known = Square(k, out var f);
                if (known && IsBlocking(f))
                    return;
                reached.Add(k);
                queue.Enqueue(k);
            }

            bool EdgeOpen(TileFlags square, bool north)
            {
                var door = north ? TileFlags.DoorNorth : TileFlags.DoorWest;
                var wall = north ? TileFlags.BlocksNorth : TileFlags.BlocksWest;
                var window = north ? TileFlags.WindowNorth : TileFlags.WindowWest;
                var hop = north ? TileFlags.HoppableNorth : TileFlags.HoppableWest;
                if ((square & door) != 0)
                    return true;
                if ((square & window) != 0)
                    return throughWindows;
                if ((square & wall) != 0)
                    return (square & hop) != 0;
                return true;
            }
        }

        private static long WorldKey(int wx, int wy) => ((long)wx << 32) | (uint)wy;
    }
}
