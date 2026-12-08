using System.Xml.Linq;
using PzMapWizard.Core.Buildings;
using PzMapWizard.Core.Projects;

namespace PzMapWizard.Core.Tests;

public class StarterTownTests
{
    private static (int X, int Y, int W, int H) Box(StarterTown.Plot p) =>
        (p.X, p.Y, p.Building.Width + 1, p.Building.Height + 1);

    private static bool Overlap((int X, int Y, int W, int H) a, (int X, int Y, int W, int H) b) =>
        a.X < b.X + b.W && b.X < a.X + a.W && a.Y < b.Y + b.H && b.Y < a.Y + a.H;

    [Fact]
    public void BuildingsStandApartBesideTheRoadFacingIt()
    {
        var plots = StarterTown.Plots();
        Assert.Equal(6, plots.Count);
        Assert.Equal(plots.Count, plots.Select(p => p.FileName).Distinct().Count());

        var road = (X: 0, Y: StarterTown.NorthPavement, W: 256, H: StarterTown.RoadWidth + 2 * StarterTown.PavementWidth);
        for (var i = 0; i < plots.Count; i++)
        {
            var box = Box(plots[i]);
            Assert.False(Overlap(box, road), $"{plots[i].FileName} is on the road.");
            Assert.InRange(box.X + box.W, 1, 255);
            for (var j = i + 1; j < plots.Count; j++)
                Assert.False(Overlap(box, Box(plots[j])), $"{plots[i].FileName} overlaps {plots[j].FileName}.");

            // Every building has a way in from the road side.
            var north = plots[i].Y < StarterTown.RoadTop;
            Assert.NotEmpty(StarterTown.FrontOpenings(plots[i].Building, facingSouth: north));
            Assert.Equal(north ? StarterTown.NorthFront : StarterTown.SouthFront,
                north ? plots[i].Y + plots[i].Building.Height : plots[i].Y);
        }

        // A shop and a garage, and the rest houses.
        var rooms = plots.SelectMany(p => p.Building.Rooms).Select(r => r.InternalName).ToHashSet();
        Assert.Contains("cornerstore", rooms);
        Assert.Contains("garage", rooms);
        Assert.Contains("kitchen", rooms);
    }

    [Fact]
    public void PaintsARoadWithPavementsACentreLineAndPathsToTheDoors()
    {
        var plots = StarterTown.Plots();
        var cell = new CellPainter(1);
        StarterTown.PaintGround(cell, plots);

        foreach (var x in new[] { 0, 128, 255 })
        {
            Assert.StartsWith("blends_natural_01_", cell.FloorTileAt(x, StarterTown.NorthPavement - 5));
            Assert.StartsWith("floors_exterior_street_01_", cell.FloorTileAt(x, StarterTown.NorthPavement));
            Assert.StartsWith("blends_street_01_", cell.FloorTileAt(x, StarterTown.RoadTop));
            Assert.StartsWith("blends_street_01_", cell.FloorTileAt(x, StarterTown.SouthPavement - 1));
            Assert.StartsWith("floors_exterior_street_01_", cell.FloorTileAt(x, StarterTown.SouthPavement + 1));
            Assert.Equal("street_trafficlines_01_22", cell.OverlayTileAt(x, StarterTown.RoadTop + 3));
            Assert.Equal("street_trafficlines_01_18", cell.OverlayTileAt(x, StarterTown.RoadTop + 4));
        }
        Assert.Null(cell.OverlayTileAt(10, StarterTown.RoadTop));

        // The shop's front door (in its south wall) has a path down to the pavement.
        var shop = plots.Single(p => p.FileName == "corner-shop.tbx");
        var door = shop.Building.Floors[0].Objects.OfType<DoorObject>().Single(d => d.Y == shop.Building.Height);
        for (var y = StarterTown.NorthFront; y < StarterTown.NorthPavement; y++)
            Assert.StartsWith("floors_exterior_street_01_", cell.FloorTileAt(shop.X + door.X, y));

        // The garage, across the road, gets a driveway as wide as its door.
        var garage = plots.Single(p => p.FileName == "garage.tbx");
        var (gx, gw) = StarterTown.FrontOpenings(garage.Building, facingSouth: false).Single();
        Assert.Equal(3, gw);
        for (var x = garage.X + gx; x < garage.X + gx + gw; x++)
            Assert.StartsWith("floors_exterior_street_01_", cell.FloorTileAt(x, StarterTown.SouthFront - 1));

        var tmx = XDocument.Parse(cell.ToTmx()).Root!;
        Assert.Equal(new[] { "blends_natural_01", "blends_street_01", "floors_exterior_street_01", "street_trafficlines_01" },
            tmx.Elements("tileset").Select(t => t.Attribute("name")!.Value));
        Assert.Equal(new[] { "Floor", "FloorOverlay" }, tmx.Elements("layer").Select(l => l.Attribute("name")!.Value));
    }

    [Fact]
    public void NewMapWithAStarterTownPlacesTheBuildingsInTheFirstCell()
    {
        using var temp = new TempDir();
        var o = new NewMapOptions("Town", "Town", new CellPos(100, 100), 2, 1,
            temp.Combine("projects", "Town"), temp.Combine("Workshop"), StarterTown: true);
        var result = NewMapCreator.Create(o);

        var world = XDocument.Load(result.ProjectFile).Root!;
        var first = world.Elements("cell").Single(c => c.Attribute("x")!.Value == "0");
        var lots = first.Elements("lot").ToList();
        Assert.Equal(6, lots.Count);
        foreach (var lot in lots)
            Assert.True(File.Exists(Path.Combine(o.ProjectFolder, lot.Attribute("map")!.Value)));
        Assert.Equal("object", first.Elements().Last().Name.LocalName);
        Assert.Empty(world.Elements("cell").Single(c => c.Attribute("x")!.Value == "1").Elements("lot"));

        // The start point (the middle of the cell) is out on the road, not inside a building.
        Assert.InRange(NewMapCreator.CellSize / 2, StarterTown.RoadTop, StarterTown.RoadTop + StarterTown.RoadWidth - 1);

        var firstMap = File.ReadAllText(Path.Combine(o.ProjectFolder, NewMapCreator.CellMapRelativePath(0, 0)));
        var secondMap = File.ReadAllText(Path.Combine(o.ProjectFolder, NewMapCreator.CellMapRelativePath(1, 0)));
        Assert.Contains("FloorOverlay", firstMap);
        Assert.DoesNotContain("blends_street_01", secondMap);
        Assert.Contains("starter town", File.ReadAllText(Path.Combine(o.ProjectFolder, "NEXT-STEPS.txt")));
    }

    [Fact]
    public void NewMapWithoutATownHasNoBuildings()
    {
        using var temp = new TempDir();
        var o = new NewMapOptions("Plain", "Plain", new CellPos(100, 100), 1, 1,
            temp.Combine("projects", "Plain"), temp.Combine("Workshop"));
        var result = NewMapCreator.Create(o);
        Assert.Empty(XDocument.Load(result.ProjectFile).Root!.Descendants("lot"));
        Assert.False(Directory.Exists(Path.Combine(o.ProjectFolder, "buildings")));
    }
}
