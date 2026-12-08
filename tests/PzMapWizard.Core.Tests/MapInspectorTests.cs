using System.Text;
using PzMapWizard.Core.Game;
using PzMapWizard.Core.Projects;

namespace PzMapWizard.Core.Tests;

public class MapInspectorTests
{
    // Tiles in the test tile set "t_01".
    private const string Floor = "t_01_0";
    private const string WallN = "t_01_1";
    private const string WallW = "t_01_2";
    private const string WallNW = "t_01_3";
    private const string DoorFrameN = "t_01_4";
    private const string Counter = "t_01_5";
    private const string WindowN = "t_01_6";
    private const string Stairs = "t_01_7";
    private const string Fridge = "t_01_8"; // floor-standing but not solid

    private static readonly CellPos Cell = new(100, 100);

    private static TileDefinitions Defs()
    {
        var defs = new TileDefinitions();
        defs.AddText("""
            version = 1
            tileset
            {
                file = t_01
                size = 8,2
                id = 900
                tile
                {
                    xy = 0,0
                    solidfloor =
                }
                tile
                {
                    xy = 1,0
                    WallN =
                }
                tile
                {
                    xy = 2,0
                    WallW =
                }
                tile
                {
                    xy = 3,0
                    WallNW =
                }
                tile
                {
                    xy = 4,0
                    DoorWallN =
                }
                tile
                {
                    xy = 5,0
                    solidtrans =
                }
                tile
                {
                    xy = 6,0
                    WindowN =
                    WallN =
                }
                tile
                {
                    xy = 7,0
                    stairsBN =
                    solid =
                }
                tile
                {
                    xy = 0,1
                    container = fridge
                }
            }
            """);
        return defs;
    }

    /// <summary>A small map being built square by square, written out like Generate Lots does.</summary>
    private sealed class TestMap
    {
        public readonly Dictionary<(int X, int Y, int Z), List<string>> Squares = new();
        public readonly List<(string Name, int Level, int X, int Y, int W, int H)> Rooms = new();

        public void Add(int x, int y, int z, string tile)
        {
            if (!Squares.TryGetValue((x, y, z), out var list))
                Squares[(x, y, z)] = list = new List<string>();
            list.Add(tile);
        }

        /// <summary>A walled room with floor, walls on all four sides.</summary>
        public void House(string name, int x0, int y0, int w, int h, int level = 0)
        {
            Rooms.Add((name, level, x0, y0, w, h));
            for (var y = y0; y < y0 + h; y++)
            for (var x = x0; x < x0 + w; x++)
                Add(x, y, level, Floor);
            for (var x = x0; x < x0 + w; x++)
            {
                Add(x, y0, level, x == x0 ? WallNW : WallN);
                Add(x, y0 + h, level, WallN); // south wall is the north edge of the square below
            }
            for (var y = y0 + 1; y < y0 + h; y++)
                Add(x0, y, level, WallW);
            for (var y = y0; y < y0 + h; y++)
                Add(x0 + w, y, level, WallW);
        }

        public void Replace(int x, int y, int z, string from, string to)
        {
            var list = Squares[(x, y, z)];
            list[list.IndexOf(from)] = to;
        }

        public string Write(TempDir temp, string spawns = "")
        {
            var folder = temp.Combine("maps", "Test");
            Directory.CreateDirectory(folder);
            var names = Squares.Values.SelectMany(t => t).Distinct().OrderBy(n => n, StringComparer.Ordinal).ToList();
            var index = names.Select((n, i) => (n, i)).ToDictionary(p => p.n, p => p.i);
            var minLevel = Math.Min(0, Squares.Keys.Min(k => k.Z));
            var maxLevel = Math.Max(0, Squares.Keys.Max(k => k.Z));

            using (var h = new BinaryWriter(File.Create(Path.Combine(folder, $"{Cell.X}_{Cell.Y}.lotheader"))))
            {
                h.Write(Encoding.ASCII.GetBytes("LOTH"));
                h.Write(1);
                h.Write(names.Count);
                foreach (var n in names)
                    h.Write(Encoding.Latin1.GetBytes(n + "\n"));
                h.Write(8); h.Write(8); h.Write(minLevel); h.Write(maxLevel);
                h.Write(Rooms.Count);
                foreach (var r in Rooms)
                {
                    h.Write(Encoding.Latin1.GetBytes(r.Name + "\n"));
                    h.Write(r.Level);
                    h.Write(1);
                    h.Write(r.X); h.Write(r.Y); h.Write(r.W); h.Write(r.H);
                    h.Write(0);
                }
                h.Write(0); // buildings
                h.Write(new byte[1024]);
            }

            int RoomAt(int x, int y, int z) => Rooms.FindIndex(r => r.Level == z && x >= r.X && y >= r.Y && x < r.X + r.W && y < r.Y + r.H);

            using var body = new MemoryStream();
            var offsets = new long[1024];
            using (var p = new BinaryWriter(body, Encoding.ASCII, leaveOpen: true))
            {
                for (var cx = 0; cx < 32; cx++)
                for (var cy = 0; cy < 32; cy++)
                {
                    offsets[cx * 32 + cy] = 12 + 1024 * 8 + body.Position;
                    for (var z = minLevel; z <= maxLevel; z++)
                    for (var x = 0; x < 8; x++)
                    for (var y = 0; y < 8; y++)
                    {
                        var key = (cx * 8 + x, cy * 8 + y, z);
                        if (!Squares.TryGetValue(key, out var tiles))
                        {
                            p.Write(-1); p.Write(1);
                            continue;
                        }
                        p.Write(tiles.Count + 1);
                        p.Write(RoomAt(key.Item1, key.Item2, z));
                        foreach (var t in tiles)
                            p.Write(index[t]);
                    }
                }
            }
            using (var pack = new BinaryWriter(File.Create(Path.Combine(folder, $"world_{Cell.X}_{Cell.Y}.lotpack"))))
            {
                pack.Write(Encoding.ASCII.GetBytes("LOTP"));
                pack.Write(1);
                pack.Write(1024);
                foreach (var o in offsets)
                    pack.Write(o);
                pack.Write(body.ToArray());
            }
            if (spawns.Length > 0)
                File.WriteAllText(Path.Combine(folder, "spawnpoints.lua"), spawns);
            return folder;
        }
    }

    private static List<MapFinding> Inspect(string folder, TileDefinitions? defs, params string[] modDefinitionFiles)
    {
        var findings = new List<MapFinding>();
        MapInspector.Inspect(folder, "Test", new[] { Cell }, defs, () => modDefinitionFiles,
            m => findings.Add(new MapFinding(FindingLevel.Ok, m)),
            m => findings.Add(new MapFinding(FindingLevel.Warning, m)),
            m => findings.Add(new MapFinding(FindingLevel.Problem, m)));
        return findings;
    }

    private static TestMap HouseWithDoor()
    {
        var map = new TestMap();
        map.House("kitchen", 10, 10, 5, 4);
        map.Replace(12, 10, 0, WallN, DoorFrameN);
        return map;
    }

    [Fact]
    public void AGoodHouseHasNoProblems()
    {
        using var temp = new TempDir();
        var map = HouseWithDoor();
        map.Add(11, 11, 0, Fridge);
        var findings = Inspect(map.Write(temp), Defs());
        Assert.DoesNotContain(findings, f => f.Level != FindingLevel.Ok);
        Assert.Contains(findings, f => f.Message.Contains("walked into through a door"));
        Assert.Contains(findings, f => f.Message.Contains("no doors are blocked"));
    }

    [Fact]
    public void FindsADoorBlockedByACounter()
    {
        using var temp = new TempDir();
        var map = HouseWithDoor();
        map.Add(12, 10, 0, Counter); // right inside the door
        var findings = Inspect(map.Write(temp), Defs());
        Assert.Contains(findings, f => f.Level == FindingLevel.Problem && f.Message.Contains("1 door is blocked") && f.Message.Contains("at 12,10"));
        Assert.Contains(findings, f => f.Level == FindingLevel.Problem && f.Message.Contains("no way in") && f.Message.Contains("the kitchen"));
    }

    [Fact]
    public void FindsARoomWithNoDoor()
    {
        using var temp = new TempDir();
        var map = new TestMap();
        map.House("bedroom", 10, 10, 4, 4);
        var findings = Inspect(map.Write(temp), Defs());
        Assert.Contains(findings, f => f.Level == FindingLevel.Problem && f.Message.Contains("1 room has no way in") && f.Message.Contains("the bedroom in cell 100,100 at 10,10"));
    }

    [Fact]
    public void ARoomOnlyReachedByWindowIsAWarning()
    {
        using var temp = new TempDir();
        var map = new TestMap();
        map.House("bedroom", 10, 10, 4, 4);
        map.Replace(11, 10, 0, WallN, WindowN);
        var findings = Inspect(map.Write(temp), Defs());
        Assert.Contains(findings, f => f.Level == FindingLevel.Warning && f.Message.Contains("through a window"));
        Assert.DoesNotContain(findings, f => f.Level == FindingLevel.Problem);
    }

    [Fact]
    public void RoomsReachedThroughAnotherRoomAreFine()
    {
        using var temp = new TempDir();
        var map = HouseWithDoor(); // kitchen 10..14, door on its north wall
        map.House("pantry", 15, 10, 3, 4); // shares the kitchen's east wall
        map.Squares[(15, 12, 0)].RemoveAll(t => t == WallW);
        map.Add(15, 12, 0, "t_01_9"); // a west door frame, defined below
        var defs = Defs();
        defs.AddText("tileset\n{\n file = t_01\n size = 8,2\n tile\n {\n xy = 1,1\n DoorWallW =\n }\n}\n");
        var findings = Inspect(map.Write(temp), defs);
        Assert.DoesNotContain(findings, f => f.Level != FindingLevel.Ok);
    }

    [Fact]
    public void FindsAHoleInAnUpstairsFloor()
    {
        using var temp = new TempDir();
        var map = HouseWithDoor();
        map.House("bedroom", 10, 10, 5, 4, level: 1);
        map.Squares[(13, 12, 1)].Remove(Floor);
        var findings = Inspect(map.Write(temp), Defs());
        Assert.Contains(findings, f => f.Level == FindingLevel.Problem && f.Message.Contains("fall through") && f.Message.Contains("at 13,12 on floor 1"));
    }

    [Fact]
    public void TheOpeningAboveStairsIsNotAHole()
    {
        using var temp = new TempDir();
        var map = HouseWithDoor();
        map.Add(11, 12, 0, Stairs);
        map.House("bedroom", 10, 10, 5, 4, level: 1);
        map.Squares[(11, 12, 1)].Remove(Floor);
        var findings = Inspect(map.Write(temp), Defs());
        Assert.Contains(findings, f => f.Message.Contains("upstairs rooms have floors everywhere"));
    }

    [Fact]
    public void FindsASpawnPointInsideFurniture()
    {
        using var temp = new TempDir();
        var map = HouseWithDoor();
        map.Add(11, 11, 0, Counter);
        var spawns = "{ posX = 25611, posY = 25611, posZ = 0 }, { posX = 25612, posY = 25612, posZ = 0 }";
        var findings = Inspect(map.Write(temp, spawns), Defs());
        Assert.Contains(findings, f => f.Level == FindingLevel.Problem && f.Message.Contains("1 spawn point would trap") && f.Message.Contains("25611,25611 is inside"));
    }

    [Fact]
    public void FindsTilesTheGameDoesNotHave()
    {
        using var temp = new TempDir();
        var map = HouseWithDoor();
        map.Add(11, 11, 0, "custom_furniture_01_3");
        var findings = Inspect(map.Write(temp), Defs());
        Assert.Contains(findings, f => f.Level == FindingLevel.Problem && f.Message.Contains("custom_furniture_01") && f.Message.Contains("black or invisible"));
    }

    [Fact]
    public void NamesTheModThatProvidesCustomTiles()
    {
        using var temp = new TempDir();
        var map = HouseWithDoor();
        map.Add(11, 11, 0, "custom_furniture_01_3");
        var folder = map.Write(temp);

        // A binary tile pack definition, as tile pack mods ship them.
        var pack = temp.Combine("Workshop", "123", "mods", "CoolTiles", "42", "media", "cooltiles.tiles");
        Directory.CreateDirectory(Path.GetDirectoryName(pack)!);
        using (var w = new BinaryWriter(File.Create(pack)))
        {
            w.Write(Encoding.ASCII.GetBytes("tdef"));
            w.Write(1);  // version
            w.Write(1);  // tile sets
            w.Write(Encoding.Latin1.GetBytes("custom_furniture_01\ncustom_furniture_01.png\n"));
            w.Write(8); w.Write(1); w.Write(200); // columns, rows, id
            w.Write(4); // tiles
            for (var t = 0; t < 4; t++)
            {
                w.Write(t == 3 ? 1 : 0);
                if (t == 3)
                    w.Write(Encoding.Latin1.GetBytes("solid\n\n"));
            }
        }

        var findings = Inspect(folder, Defs(), pack);
        Assert.Contains(findings, f => f.Level == FindingLevel.Warning && f.Message.Contains("tiles from CoolTiles"));
        Assert.DoesNotContain(findings, f => f.Message.Contains("black or invisible"));
    }

    [Fact]
    public void WithoutTheGameItSaysWhatWasSkipped()
    {
        using var temp = new TempDir();
        var findings = Inspect(HouseWithDoor().Write(temp), null);
        Assert.Single(findings);
        Assert.Equal(FindingLevel.Warning, findings[0].Level);
    }
}
