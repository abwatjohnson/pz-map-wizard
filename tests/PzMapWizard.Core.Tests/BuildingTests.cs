using System.Xml.Linq;
using PzMapWizard.Core.Buildings;
using PzMapWizard.Core.Projects;

namespace PzMapWizard.Core.Tests;

public class BuildingTests
{
    private static readonly Building House = StarterHouse.Build();
    private static BuildingFloor Ground => House.Floors[0];

    private static int RoomAt(int x, int y) =>
        x < 0 || y < 0 || x >= House.Width || y >= House.Height ? 0 : Ground.Rooms[x, y];

    /// <summary>True when there's a wall (or doorway/window) on the given side of the square.</summary>
    private static bool WallOn(int x, int y, Orient side) => side switch
    {
        Orient.W => RoomAt(x - 1, y) != RoomAt(x, y),
        Orient.E => RoomAt(x + 1, y) != RoomAt(x, y),
        Orient.N => RoomAt(x, y - 1) != RoomAt(x, y),
        Orient.S => RoomAt(x, y + 1) != RoomAt(x, y),
        _ => throw new ArgumentOutOfRangeException(nameof(side)),
    };

    private static IEnumerable<FurnitureObject> FloorStanding =>
        Ground.Objects.OfType<FurnitureObject>().Where(f => f.Furniture.TakesFloorSpace);

    /// <summary>Pieces that sit out in the room rather than against a wall.</summary>
    private static readonly Furniture[] FreeStanding =
    {
        StarterHouse.Table, StarterHouse.Chair, StarterHouse.CoffeeTable, StarterHouse.SideTable,
        StarterHouse.Sofa, StarterHouse.Armchair, StarterHouse.Rug, StarterHouse.Lamp,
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

    [Fact]
    public void FurnitureStaysInsideOneRoomAndNothingOverlaps()
    {
        var taken = new Dictionary<(int, int), string>();
        foreach (var f in FloorStanding)
        {
            var squares = f.Furniture.Footprint(f.X, f.Y, f.Orient).ToList();
            var room = RoomAt(squares[0].X, squares[0].Y);
            Assert.True(room != 0, $"{f.Furniture.Name} at {f.X},{f.Y} is outside the house.");
            foreach (var sq in squares)
            {
                Assert.True(RoomAt(sq.X, sq.Y) == room, $"{f.Furniture.Name} at {f.X},{f.Y} crosses into another room.");
                Assert.True(taken.TryAdd(sq, f.Furniture.Name), $"{f.Furniture.Name} overlaps {taken.GetValueOrDefault(sq)} at {sq}.");
            }
        }
    }

    [Fact]
    public void PiecesThatSitOnTopHaveSomethingUnderThem()
    {
        var all = Ground.Objects.OfType<FurnitureObject>().ToList();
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

    [Fact]
    public void FurnitureBacksOntoTheWallItIsMadeFor()
    {
        foreach (var f in Ground.Objects.OfType<FurnitureObject>().Where(f => !FreeStanding.Contains(f.Furniture)))
        {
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
                Assert.True(squares.Any(sq => WallOn(sq.X, sq.Y, side)),
                    $"{f.Furniture.Name} at {f.X},{f.Y} faces away from a wall on its {side} side.");
        }
    }

    [Fact]
    public void DoorwaysAreClearAndEveryRoomCanBeReachedFromTheFrontDoor()
    {
        var blocked = FloorStanding.SelectMany(f => f.Furniture.Footprint(f.X, f.Y, f.Orient)).ToHashSet();
        var doors = Ground.Objects.OfType<DoorObject>().ToList();
        foreach (var d in doors)
        {
            var inside = (d.X, d.Y);
            var outside = d.Dir == 'N' ? (d.X, d.Y - 1) : (d.X - 1, d.Y);
            Assert.DoesNotContain(inside, blocked);
            Assert.DoesNotContain(outside, blocked);
        }

        // Walk from the front door through open squares and doorways.
        var front = doors[0];
        Assert.Equal(House.Height, front.Y);
        var start = (front.X, front.Y - 1);
        var seen = new HashSet<(int X, int Y)> { start };
        var queue = new Queue<(int X, int Y)>(seen);
        bool DoorBetween((int X, int Y) a, (int X, int Y) b) => doors.Any(d =>
            (d.Dir == 'N' && d.X == a.X && a.X == b.X && d.Y == Math.Max(a.Y, b.Y)) ||
            (d.Dir == 'W' && d.Y == a.Y && a.Y == b.Y && d.X == Math.Max(a.X, b.X)));
        while (queue.Count > 0)
        {
            var p = queue.Dequeue();
            foreach (var n in new[] { (p.X + 1, p.Y), (p.X - 1, p.Y), (p.X, p.Y + 1), (p.X, p.Y - 1) })
            {
                if (RoomAt(n.Item1, n.Item2) == 0 || blocked.Contains(n) || seen.Contains(n))
                    continue;
                if (RoomAt(n.Item1, n.Item2) != RoomAt(p.X, p.Y) && !DoorBetween(p, n))
                    continue;
                seen.Add(n);
                queue.Enqueue(n);
            }
        }
        var reached = seen.Select(s => RoomAt(s.X, s.Y)).ToHashSet();
        Assert.Equal(Enumerable.Range(1, House.Rooms.Count), reached.Order());
    }

    [Fact]
    public void WindowsAndDoorsSitOnWalls()
    {
        foreach (var o in Ground.Objects.Where(o => o is DoorObject or WindowObject))
        {
            var dir = o is DoorObject d ? d.Dir : ((WindowObject)o).Dir;
            var a = RoomAt(o.X, o.Y);
            var b = dir == 'N' ? RoomAt(o.X, o.Y - 1) : RoomAt(o.X - 1, o.Y);
            Assert.True(a != b, $"{o.GetType().Name} at {o.X},{o.Y} isn't on a wall.");
        }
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
