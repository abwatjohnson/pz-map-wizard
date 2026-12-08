using PzMapWizard.Core.Buildings;

namespace PzMapWizard.Core.Projects;

/// <summary>
/// A small starting town for a new map's first cell: a road running west to
/// east through the middle with pavements, three buildings on each side
/// (houses, a corner shop and a garage) and paths from their doors to the
/// pavement. The buildings are BuildingEd files placed as WorldEd lots, so
/// the mapper can open and change each one.
/// </summary>
public static class StarterTown
{
    public const int RoadTop = 124;
    public const int RoadWidth = 8;
    public const int PavementWidth = 2;

    /// <summary>Rows of grass between a building and the pavement, crossed by its path.</summary>
    public const int FrontYard = 2;

    /// <summary>Top row of the north pavement.</summary>
    public const int NorthPavement = RoadTop - PavementWidth;

    /// <summary>Top row of the south pavement.</summary>
    public const int SouthPavement = RoadTop + RoadWidth;

    /// <summary>Front wall row of the buildings north of the road.</summary>
    public const int NorthFront = NorthPavement - FrontYard;

    /// <summary>Front wall row of the buildings south of the road.</summary>
    public const int SouthFront = SouthPavement + PavementWidth + FrontYard;

    // Tiles: dark asphalt ("street2" in WorldEd's Rules.txt), plain concrete,
    // and the faded double yellow centre line from TileZed's Edges.txt.
    private static readonly int[] Asphalt = { 80, 85, 86, 87 };
    private static readonly int[] Concrete = Enumerable.Range(0, 15).ToArray();
    private const int YellowLineSouthEdge = 22;
    private const int YellowLineNorthEdge = 18;

    /// <summary>A building in the town: its file name, the building, and where its top-left corner goes in the cell.</summary>
    public sealed record Plot(string FileName, Building Building, int X, int Y);

    /// <summary>The buildings, north side first, each turned to face the road.</summary>
    public static IReadOnlyList<Plot> Plots()
    {
        Plot North(string file, Building b, int x) => new(file, b, x, NorthFront - b.Height);
        Plot South(string file, Building b, int x) => new(file, b.FlipNorthSouth(), x, SouthFront);
        return new[]
        {
            North("house-white.tbx", StarterHouse.Build(StarterHouse.WhiteSiding), 98),
            North("corner-shop.tbx", CornerStore.Build(), 114),
            North("house-beige.tbx", StarterHouse.Build(StarterHouse.BeigeSiding), 128),
            South("house-blue.tbx", StarterHouse.Build(StarterHouse.BlueSiding), 96),
            South("garage.tbx", Garage.Build(), 112),
            South("house-white-2.tbx", StarterHouse.Build(StarterHouse.WhiteSiding), 124),
        };
    }

    /// <summary>Paints the road, the pavements and the paths up to each building's front door.</summary>
    public static void PaintGround(CellPainter cell, IReadOnlyList<Plot> plots)
    {
        const int size = CellPainter.CellSize;
        cell.Floor(0, RoadTop, size, RoadWidth, "blends_street_01", Asphalt);
        cell.Floor(0, NorthPavement, size, PavementWidth, "floors_exterior_street_01", Concrete);
        cell.Floor(0, SouthPavement, size, PavementWidth, "floors_exterior_street_01", Concrete);

        var middle = RoadTop + RoadWidth / 2;
        cell.Overlay(0, middle - 1, size, 1, "street_trafficlines_01", YellowLineSouthEdge);
        cell.Overlay(0, middle, size, 1, "street_trafficlines_01", YellowLineNorthEdge);

        foreach (var plot in plots)
        {
            var northSide = plot.Y < RoadTop;
            var pathTop = northSide ? NorthFront : SouthPavement + PavementWidth;
            foreach (var (x, width) in FrontOpenings(plot.Building, facingSouth: northSide))
                cell.Floor(plot.X + x, pathTop, width, FrontYard, "floors_exterior_street_01", Concrete);
        }
    }

    /// <summary>
    /// The doors and garage doors in a building's front wall, as (first
    /// square, width) along that wall, for the paths and driveways.
    /// </summary>
    public static IEnumerable<(int X, int Width)> FrontOpenings(Building b, bool facingSouth)
    {
        var objects = b.Floors[0].Objects;
        var frontWall = facingSouth ? b.Height : 0;
        foreach (var d in objects.OfType<DoorObject>().Where(d => d.Dir == 'N' && d.Y == frontWall))
            yield return (d.X, 1);
        foreach (var f in objects.OfType<FurnitureObject>().Where(f => f.Furniture.IsWall))
        {
            var inFront = facingSouth
                ? f.Orient == Orient.S && f.Y == b.Height - 1
                : f.Orient == Orient.N && f.Y == 0;
            if (!inFront)
                continue;
            var squares = f.Furniture.Footprint(f.X, f.Y, f.Orient).ToList();
            yield return (squares.Min(s => s.X), squares.Count);
        }
    }

    /// <summary>Writes the buildings into &lt;project&gt;/buildings and places them in the project's first cell.</summary>
    public static void AddBuildings(string projectFile, IReadOnlyList<Plot> plots)
    {
        var folder = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(projectFile))!, "buildings");
        foreach (var plot in plots)
        {
            var tbx = Path.Combine(folder, plot.FileName);
            TbxWriter.Write(plot.Building, tbx);
            ProjectLots.Add(projectFile, 0, 0, plot.X, plot.Y, tbx, plot.Building.Width, plot.Building.Height);
        }
    }
}
