namespace PzMapWizard.Core.RealPlace;

/// <summary>
/// Ground types, each one a colour from WorldEd's Rules.txt (bitmap 0), so
/// WorldEd's BMP To TMX turns them into the right tiles and blends the edges.
/// </summary>
public enum Ground : byte
{
    MediumGrass,
    LightGrass,
    DarkGrass,
    DirtGrass,
    Dirt,
    Sand,
    Water,
    DarkAsphalt,
    MediumAsphalt,
    LightAsphalt,
    GravelDirt,
    PavingStone,
}

/// <summary>Vegetation types from Rules.txt (bitmap 1, the _veg picture). They only grow on the three grasses.</summary>
public enum Vegetation : byte
{
    None,
    DenseTrees,
    Trees,
    FewTrees,
    Bushes,
    ShortGrass,
    LongGrass,
    Shoreline,
}

public static class TerrainColours
{
    /// <summary>RGB of each ground type, exactly as in WorldEd's Rules.txt.</summary>
    public static (byte R, byte G, byte B) Of(Ground g) => g switch
    {
        Ground.MediumGrass => (117, 117, 47),
        Ground.LightGrass => (145, 135, 60),
        Ground.DarkGrass => (90, 100, 35),
        Ground.DirtGrass => (80, 55, 20),
        Ground.Dirt => (120, 70, 20),
        Ground.Sand => (210, 200, 160),
        Ground.Water => (0, 138, 255),
        Ground.DarkAsphalt => (100, 100, 100),
        Ground.MediumAsphalt => (120, 120, 120),
        Ground.LightAsphalt => (165, 160, 140),
        Ground.GravelDirt => (140, 70, 15),
        Ground.PavingStone => (190, 180, 180),
        _ => throw new ArgumentOutOfRangeException(nameof(g)),
    };

    /// <summary>RGB of each vegetation type in Rules.txt. Black is "nothing".</summary>
    public static (byte R, byte G, byte B) Of(Vegetation v) => v switch
    {
        Vegetation.None => (0, 0, 0),
        Vegetation.DenseTrees => (200, 0, 0),
        Vegetation.Trees => (127, 0, 0),
        Vegetation.FewTrees => (0, 128, 0),
        Vegetation.Bushes => (150, 0, 200),
        Vegetation.ShortGrass => (0, 250, 0),
        Vegetation.LongGrass => (0, 255, 0),
        Vegetation.Shoreline => (0, 250, 230),
        _ => throw new ArgumentOutOfRangeException(nameof(v)),
    };

    public static bool IsGrass(Ground g) => g is Ground.MediumGrass or Ground.LightGrass or Ground.DarkGrass;
}

/// <summary>
/// A real building's outline as a rectangle of map squares (its bounding box),
/// with what OpenStreetMap says about it. <see cref="Fill"/> is the share of the
/// box the outline covers (1 for a plain rectangle). <see cref="Kind"/> is a
/// pzagent building kind (house, store, grocery, diner, gasstation, mechanic,
/// bank, police, barn, cabin, trailer) when OpenStreetMap makes it clear, and
/// <see cref="Storeys"/> comes from building:levels.
/// </summary>
public sealed record BuildingFootprint(int X, int Y, int Width, int Height, double Fill,
    string? Kind, int? Storeys, string? Name, string OsmBuilding);

/// <summary>
/// A real place turned into map squares: a ground type and a vegetation type
/// for every square, the squares that sit under real buildings, a zombie
/// amount for every 8x8 chunk, and a good place to start.
/// </summary>
public sealed class PlaceTerrain
{
    public PlaceArea Area { get; }
    public int Width => Area.WidthSquares;
    public int Height => Area.HeightSquares;

    public Ground[] GroundMap { get; }
    public Vegetation[] VegetationMap { get; }
    public bool[] BuildingMap { get; }

    public List<BuildingFootprint> Buildings { get; } = new();

    public int BuildingCount => Buildings.Count;
    public int RoadCount { get; internal set; }

    internal PlaceTerrain(PlaceArea area)
    {
        Area = area;
        GroundMap = new Ground[Width * Height];
        VegetationMap = new Vegetation[Width * Height];
        BuildingMap = new bool[Width * Height];
    }

    public Ground GroundAt(int x, int y) => GroundMap[x + y * Width];
    public Vegetation VegetationAt(int x, int y) => VegetationMap[x + y * Width];
    public bool IsBuilding(int x, int y) => BuildingMap[x + y * Width];

    /// <summary>
    /// Zombie amount per 8x8 chunk, row by row (32 per cell side), in the 0-10
    /// range the game's own maps use: more where there are more buildings,
    /// a few in the countryside, none on open water.
    /// </summary>
    public byte[] ZombieMap()
    {
        const int chunk = 8;
        var cw = Width / chunk;
        var ch = Height / chunk;

        // Building squares and water squares per chunk.
        var built = new int[cw * ch];
        var water = new int[cw * ch];
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                var i = x / chunk + y / chunk * cw;
                if (BuildingMap[x + y * Width]) built[i]++;
                if (GroundMap[x + y * Width] == Ground.Water) water[i]++;
            }
        }

        var zombies = new byte[cw * ch];
        for (var cy = 0; cy < ch; cy++)
        {
            for (var cx = 0; cx < cw; cx++)
            {
                if (water[cx + cy * cw] == chunk * chunk)
                    continue;
                // Share of built-up squares in this chunk and the ones around it.
                var sum = 0;
                var count = 0;
                for (var dy = -2; dy <= 2; dy++)
                {
                    for (var dx = -2; dx <= 2; dx++)
                    {
                        var nx = cx + dx;
                        var ny = cy + dy;
                        if (nx < 0 || ny < 0 || nx >= cw || ny >= ch)
                            continue;
                        sum += built[nx + ny * cw];
                        count++;
                    }
                }
                var share = sum / (double)(count * chunk * chunk);
                zombies[cx + cy * cw] = (byte)Math.Clamp(1 + (int)Math.Round(share * 30), 1, 10);
            }
        }
        return zombies;
    }

    /// <summary>
    /// The starting square: the road or pavement square nearest the middle of
    /// the map, or failing that the nearest open grass. Never water or a building.
    /// </summary>
    public (int X, int Y) FindStart()
    {
        var cx = Width / 2;
        var cy = Height / 2;
        (int, int)? bestGrass = null;
        var maxRadius = Math.Max(Width, Height);
        for (var r = 0; r < maxRadius; r++)
        {
            for (var y = cy - r; y <= cy + r; y++)
            {
                for (var x = cx - r; x <= cx + r; x++)
                {
                    if (Math.Max(Math.Abs(x - cx), Math.Abs(y - cy)) != r)
                        continue;
                    if (x < 0 || y < 0 || x >= Width || y >= Height || IsBuilding(x, y))
                        continue;
                    var g = GroundAt(x, y);
                    if (g is Ground.DarkAsphalt or Ground.MediumAsphalt or Ground.LightAsphalt)
                        return (x, y);
                    if (bestGrass is null && TerrainColours.IsGrass(g) && VegetationAt(x, y) == Vegetation.None)
                        bestGrass = (x, y);
                }
            }
            if (bestGrass is not null && r > 64)
                return bestGrass.Value;
        }
        return bestGrass ?? (cx, cy);
    }
}
