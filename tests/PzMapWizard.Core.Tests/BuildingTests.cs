using System.Xml.Linq;
using PzMapWizard.Core.Buildings;
using PzMapWizard.Core.Projects;

namespace PzMapWizard.Core.Tests;

public class BuildingTests
{
    private static readonly Building House = StarterHouse.Build();
    private static BuildingFloor Ground => House.Floors[0];

    /// <summary>Every building the starter town uses, by name, including the mirrored ones.</summary>
    public static readonly Dictionary<string, Func<Building>> Buildings = new()
    {
        ["house"] = () => StarterHouse.Build(),
        ["blue house"] = () => StarterHouse.Build(StarterHouse.BlueSiding),
        ["house facing north"] = () => StarterHouse.Build().FlipNorthSouth(),
        ["shop"] = () => CornerStore.Build(),
        ["shop facing north"] = () => CornerStore.Build().FlipNorthSouth(),
        ["garage"] = () => Garage.Build(),
        ["garage facing north"] = () => Garage.Build().FlipNorthSouth(),
    };

    public static TheoryData<string> BuildingNames
    {
        get
        {
            var data = new TheoryData<string>();
            foreach (var name in Buildings.Keys)
                data.Add(name);
            return data;
        }
    }

    private static int RoomAt(Building b, int x, int y) =>
        x < 0 || y < 0 || x >= b.Width || y >= b.Height ? 0 : b.Floors[0].Rooms[x, y];

    /// <summary>True when there's a wall (or doorway/window) on the given side of the square.</summary>
    private static bool WallOn(Building b, int x, int y, Orient side) => side switch
    {
        Orient.W => RoomAt(b, x - 1, y) != RoomAt(b, x, y),
        Orient.E => RoomAt(b, x + 1, y) != RoomAt(b, x, y),
        Orient.N => RoomAt(b, x, y - 1) != RoomAt(b, x, y),
        Orient.S => RoomAt(b, x, y + 1) != RoomAt(b, x, y),
        _ => throw new ArgumentOutOfRangeException(nameof(side)),
    };

    private static IEnumerable<FurnitureObject> FloorStanding(Building b) =>
        b.Floors[0].Objects.OfType<FurnitureObject>().Where(f => f.Furniture.TakesFloorSpace);

    /// <summary>Pieces that sit out in the room rather than against a wall.</summary>
    private static readonly Furniture[] FreeStanding =
    {
        StarterHouse.Table, StarterHouse.Chair, StarterHouse.CoffeeTable, StarterHouse.SideTable,
        StarterHouse.Sofa, StarterHouse.Armchair, StarterHouse.Rug, StarterHouse.Lamp,
        CornerStore.TallShelves, CornerStore.ShopCounter, CornerStore.Till,
    };

    [Fact]
    public void WritesABuildingEdFileItCanRead()
    {
        var xml = XDocument.Parse(TbxWriter.ToXml(House)).Root!;

        Assert.Equal("building", xml.Name.LocalName);
        Assert.Equal("4", xml.Attribute("version")!.Value);
        Assert.Equal("12", xml.Attribute("width")!.Value);
        Assert.Equal(3, xml.Elements("floor").Count());

        // Every tile-entry number points at an entry that exists.
        var entryCount = xml.Elements("tile_entry").Count();
        var furnitureCount = xml.Elements("furniture").Count();
        var references = xml.Attributes()
            .Concat(xml.Elements("room").Attributes())
            .Concat(xml.Descendants("object").Attributes())
            .Where(a => a.Name.LocalName is "ExteriorWall" or "Door" or "DoorFrame" or "Window" or "Curtains"
                or "RoofCap" or "RoofSlope" or "RoofTop" or "InteriorWall" or "InteriorWallTrim" or "Floor"
                or "Ceiling" or "Tile" or "FrameTile" or "CurtainsTile" or "CapTiles" or "SlopeTiles" or "TopTiles");
        Assert.All(references, a => Assert.InRange(int.Parse(a.Value), 0, entryCount));
        Assert.All(xml.Descendants("object").Where(o => (string?)o.Attribute("type") == "furniture"),
            o => Assert.InRange(int.Parse(o.Attribute("FurnitureTiles")!.Value), 0, furnitureCount - 1));

        // Room grid: one number per square, every room used.
        var cells = xml.Element("floor")!.Element("rooms")!.Value
            .Split(',', StringSplitOptions.TrimEntries).Select(int.Parse).ToList();
        Assert.Equal(12 * 9, cells.Count);
        Assert.Equal(Enumerable.Range(1, xml.Elements("room").Count()), cells.Distinct().Order());
    }

    [Fact]
    public void RoomsUseTheGamesRoomTypesSoLootAndZombiesWork()
    {
        Assert.Equal(new[] { "bathroom", "bedroom", "kitchen", "livingroom" },
            House.Rooms.Select(r => r.InternalName).Distinct().Order());
    }

    [Theory]
    [MemberData(nameof(BuildingNames))]
    public void FurnitureStaysInsideOneRoomAndNothingOverlaps(string name)
    {
        var b = Buildings[name]();
        var taken = new Dictionary<(int, int), string>();
        foreach (var f in FloorStanding(b))
        {
            var squares = f.Furniture.Footprint(f.X, f.Y, f.Orient).ToList();
            var room = RoomAt(b, squares[0].X, squares[0].Y);
            Assert.True(room != 0, $"{f.Furniture.Name} at {f.X},{f.Y} is outside the building.");
            foreach (var sq in squares)
            {
                Assert.True(RoomAt(b, sq.X, sq.Y) == room, $"{f.Furniture.Name} at {f.X},{f.Y} crosses into another room.");
                Assert.True(taken.TryAdd(sq, f.Furniture.Name), $"{f.Furniture.Name} overlaps {taken.GetValueOrDefault(sq)} at {sq}.");
            }
        }
    }

    [Theory]
    [MemberData(nameof(BuildingNames))]
    public void PiecesThatSitOnTopHaveSomethingUnderThem(string name)
    {
        var all = Buildings[name]().Floors[0].Objects.OfType<FurnitureObject>().ToList();
        foreach (var top in all.Where(f => f.Furniture.OnTop))
            Assert.Contains(all, f => f.Furniture.TakesFloorSpace && f.X == top.X && f.Y == top.Y);
    }

    [Fact]
    public void LivingRoomIsFurnishedAroundTheTv()
    {
        var all = Ground.Objects.OfType<FurnitureObject>().ToList();
        var tv = all.Single(f => f.Furniture == StarterHouse.Television);
        Assert.Contains(all, f => f.Furniture == StarterHouse.TvStand && f.X == tv.X && f.Y == tv.Y);
        // The sofa faces the TV: TV on the west wall, sofa backing east, at the same height.
        var sofa = all.Single(f => f.Furniture == StarterHouse.Sofa);
        Assert.Equal(Orient.E, sofa.Orient);
        Assert.Contains(tv.Y, sofa.Furniture.Footprint(sofa.X, sofa.Y, sofa.Orient).Select(p => p.Y));
        Assert.Contains(all, f => f.Furniture == StarterHouse.CoffeeTable && f.X > tv.X && f.X < sofa.X);
        Assert.Equal(2, all.Count(f => f.Furniture == StarterHouse.Bookcase));
    }

    [Theory]
    [MemberData(nameof(BuildingNames))]
    public void FurnitureBacksOntoTheWallItIsMadeFor(string name)
    {
        var b = Buildings[name]();
        foreach (var f in b.Floors[0].Objects.OfType<FurnitureObject>().Where(f => !FreeStanding.Contains(f.Furniture)))
        {
            Assert.True(f.Furniture.Entries.ContainsKey(f.Orient) || f.Orient is Orient.S && f.Furniture.Entries.ContainsKey(Orient.N),
                $"{f.Furniture.Name} at {f.X},{f.Y} isn't made facing {f.Orient}.");
            var squares = f.Furniture.Footprint(f.X, f.Y, f.Orient).ToList();
            var sides = f.Orient switch
            {
                Orient.SW => new[] { Orient.S, Orient.W },
                Orient.NW => new[] { Orient.N, Orient.W },
                Orient.NE => new[] { Orient.N, Orient.E },
                Orient.SE => new[] { Orient.S, Orient.E },
                var o => new[] { o },
            };
            foreach (var side in sides)
                Assert.True(squares.Any(sq => WallOn(b, sq.X, sq.Y, side)),
                    $"{f.Furniture.Name} at {f.X},{f.Y} faces away from a wall on its {side} side.");
        }
    }

    [Theory]
    [MemberData(nameof(BuildingNames))]
    public void DoorwaysAreClearAndEveryRoomCanBeReachedFromOutside(string name)
    {
        var b = Buildings[name]();
        var objects = b.Floors[0].Objects;
        var blocked = FloorStanding(b).SelectMany(f => f.Furniture.Footprint(f.X, f.Y, f.Orient)).ToHashSet();
        var doors = objects.OfType<DoorObject>().ToList();
        foreach (var d in doors)
        {
            var inside = (d.X, d.Y);
            var outside = d.Dir == 'N' ? (d.X, d.Y - 1) : (d.X - 1, d.Y);
            Assert.DoesNotContain(inside, blocked);
            Assert.DoesNotContain(outside, blocked);
        }

        // Nothing stands in front of a garage door.
        foreach (var g in objects.OfType<FurnitureObject>().Where(f => f.Furniture.IsWall))
            foreach (var sq in g.Furniture.Footprint(g.X, g.Y, g.Orient))
                Assert.DoesNotContain(sq, blocked);

        // Walk in from every outside door through open squares and doorways.
        var entrances = doors
            .Where(d => d.Dir == 'N' ? d.Y == 0 || d.Y == b.Height : d.X == 0 || d.X == b.Width)
            .Select(d => d.Dir == 'N' ? (d.X, Math.Min(d.Y, b.Height - 1)) : (Math.Min(d.X, b.Width - 1), d.Y))
            .ToList();
        Assert.NotEmpty(entrances);
        var seen = new HashSet<(int X, int Y)>(entrances);
        var queue = new Queue<(int X, int Y)>(seen);
        bool DoorBetween((int X, int Y) p, (int X, int Y) q) => doors.Any(d =>
            (d.Dir == 'N' && d.X == p.X && p.X == q.X && d.Y == Math.Max(p.Y, q.Y)) ||
            (d.Dir == 'W' && d.Y == p.Y && p.Y == q.Y && d.X == Math.Max(p.X, q.X)));
        while (queue.Count > 0)
        {
            var p = queue.Dequeue();
            foreach (var n in new[] { (p.X + 1, p.Y), (p.X - 1, p.Y), (p.X, p.Y + 1), (p.X, p.Y - 1) })
            {
                if (RoomAt(b, n.Item1, n.Item2) == 0 || blocked.Contains(n) || seen.Contains(n))
                    continue;
                if (RoomAt(b, n.Item1, n.Item2) != RoomAt(b, p.X, p.Y) && !DoorBetween(p, n))
                    continue;
                seen.Add(n);
                queue.Enqueue(n);
            }
        }
        var reached = seen.Select(s => RoomAt(b, s.X, s.Y)).ToHashSet();
        Assert.Equal(Enumerable.Range(1, b.Rooms.Count), reached.Order());
    }

    [Theory]
    [MemberData(nameof(BuildingNames))]
    public void WindowsAndDoorsSitOnWalls(string name)
    {
        var b = Buildings[name]();
        foreach (var o in b.Floors[0].Objects.Where(o => o is DoorObject or WindowObject))
        {
            var dir = o is DoorObject d ? d.Dir : ((WindowObject)o).Dir;
            var here = RoomAt(b, o.X, o.Y);
            var there = dir == 'N' ? RoomAt(b, o.X, o.Y - 1) : RoomAt(b, o.X - 1, o.Y);
            Assert.True(here != there, $"{o.GetType().Name} at {o.X},{o.Y} isn't on a wall.");
        }
    }

    [Theory]
    [MemberData(nameof(BuildingNames))]
    public void FrontFacesTheRoad(string name)
    {
        // Buildings face south (the road below them) unless mirrored to face north.
        var b = Buildings[name]();
        var facingNorth = name.EndsWith("facing north");
        var frontWall = facingNorth ? 0 : b.Height;
        var objects = b.Floors[0].Objects;
        var frontDoors = objects.OfType<DoorObject>().Count(d => d.Dir == 'N' && d.Y == frontWall);
        var garageDoors = objects.OfType<FurnitureObject>().Count(f => f.Furniture.IsWall &&
            f.Orient == (facingNorth ? Orient.N : Orient.S) && f.Y == (facingNorth ? 0 : b.Height - 1));
        Assert.Equal(1, frontDoors + garageDoors);
    }

    [Theory]
    [MemberData(nameof(BuildingNames))]
    public void EveryBuildingWritesAValidFileWithARoof(string name)
    {
        var b = Buildings[name]();
        var xml = XDocument.Parse(TbxWriter.ToXml(b)).Root!;
        Assert.Equal(3, xml.Elements("floor").Count());
        Assert.Single(xml.Elements("floor").ElementAt(1).Elements("object"), o => (string?)o.Attribute("type") == "roof");
        var cells = xml.Element("floor")!.Element("rooms")!.Value.Split(',', StringSplitOptions.TrimEntries);
        Assert.Equal(b.Width * b.Height, cells.Length);
    }

    [Theory]
    [InlineData("shop")]
    [InlineData("shop facing north")]
    public void ShopAislesAreWideEnoughToWalkThrough(string name)
    {
        // Group pieces that touch (a counter run, shelves back to back), then
        // every group must be at least two squares from every other.
        var groups = FloorStanding(Buildings[name]())
            .Select(f => (Name: f.Furniture.Name, Squares: f.Furniture.Footprint(f.X, f.Y, f.Orient).ToList()))
            .ToList();
        static int Gap(List<(int X, int Y)> a, List<(int X, int Y)> b) =>
            a.SelectMany(p => b, (p, q) => Math.Max(Math.Abs(p.X - q.X), Math.Abs(p.Y - q.Y))).Min();
        for (var merged = true; merged;)
        {
            merged = false;
            for (var i = 0; i < groups.Count && !merged; i++)
                for (var j = i + 1; j < groups.Count && !merged; j++)
                    if (Gap(groups[i].Squares, groups[j].Squares) <= 1)
                    {
                        groups[i] = (groups[i].Name, groups[i].Squares.Concat(groups[j].Squares).ToList());
                        groups.RemoveAt(j);
                        merged = true;
                    }
        }
        for (var i = 0; i < groups.Count; i++)
            for (var j = i + 1; j < groups.Count; j++)
                Assert.True(Gap(groups[i].Squares, groups[j].Squares) >= 3,
                    $"Only a one-square gap between the {groups[i].Name} and the {groups[j].Name}.");
    }

    [Fact]
    public void MirroringTwiceGivesTheSameBuilding()
    {
        foreach (var make in new Func<Building>[] { () => StarterHouse.Build(), () => CornerStore.Build(), () => Garage.Build() })
            Assert.Equal(TbxWriter.ToXml(make()), TbxWriter.ToXml(make().FlipNorthSouth().FlipNorthSouth()));
    }

    [Fact]
    public void PlacesTheHouseInAWorldEdProject()
    {
        using var temp = new TempDir();
        var o = new NewMapOptions("HouseTest", "House Test", new CellPos(100, 100), 1, 1,
            temp.Combine("projects", "HouseTest"), temp.Combine("Workshop"));
        var map = NewMapCreator.Create(o);
        var tbx = Path.Combine(o.ProjectFolder, "buildings", "StarterHouse.tbx");
        TbxWriter.Write(House, tbx);

        ProjectLots.Add(map.ProjectFile, 0, 0, 120, 110, tbx, House.Width, House.Height);

        var cell = XDocument.Load(map.ProjectFile).Root!.Element("cell")!;
        var lot = cell.Element("lot")!;
        Assert.Equal("buildings/StarterHouse.tbx", lot.Attribute("map")!.Value);
        Assert.Equal("13", lot.Attribute("width")!.Value);
        Assert.Equal("10", lot.Attribute("height")!.Value);
        Assert.Equal("120", lot.Attribute("x")!.Value);
        // The spawn point is still there, after the lot.
        Assert.Equal(new[] { "lot", "object" }, cell.Elements().Select(e => e.Name.LocalName));
        Assert.Throws<ArgumentException>(() => ProjectLots.Add(map.ProjectFile, 0, 0, 250, 10, tbx, 12, 9));
        Assert.Throws<ArgumentException>(() => ProjectLots.Add(map.ProjectFile, 1, 0, 10, 10, tbx, 12, 9));
    }
}
