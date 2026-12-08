namespace PzMapWizard.Core.Buildings;

/// <summary>
/// A set of tiles BuildingEd treats as one choice, such as "this wall style"
/// or "this door": a category (exterior_walls, doors, floors, ...) and the
/// tile for each of the category's slots (West, North, WestDoor, ...).
/// </summary>
public sealed class TileEntry
{
    public TileEntry(string category, params (string Slot, string Tile)[] tiles)
    {
        Category = category;
        Tiles = tiles;
    }

    public string Category { get; }
    public IReadOnlyList<(string Slot, string Tile)> Tiles { get; }

    /// <summary>Optional pixel offsets some roof slots need, as BuildingEd stores them.</summary>
    public IReadOnlyDictionary<string, (int X, int Y)> Offsets { get; init; } =
        new Dictionary<string, (int, int)>();
}

/// <summary>Which wall a piece of furniture stands against (or which corner, for counters).</summary>
public enum Orient { W, N, E, S, SW, NW, NE, SE }

/// <summary>
/// One piece of furniture in all the directions it comes in, in BuildingEd's
/// own terms: for each orientation, the tile at each square it covers.
/// </summary>
public sealed class Furniture
{
    public Furniture(string name, params (Orient Orient, (int X, int Y, string Tile)[] Tiles)[] entries)
    {
        Name = name;
        Entries = entries.ToDictionary(e => e.Orient, e => e.Tiles);
    }

    /// <summary>Plain name, for messages and tests only.</summary>
    public string Name { get; }
    public IReadOnlyDictionary<Orient, (int X, int Y, string Tile)[]> Entries { get; }

    /// <summary>Counters come with corner pieces.</summary>
    public bool Corners { get; init; }

    /// <summary>BuildingEd layer when it isn't the normal furniture layer, such as "WallFurniture" or "FloorFurniture" (rugs).</summary>
    public string? Layer { get; init; }

    /// <summary>Stands on top of another piece (a TV on its stand, a sink in a counter), not on the floor.</summary>
    public bool OnTop { get; init; }

    /// <summary>Takes floor space: not a rug, not hung on a wall and not standing on another piece.</summary>
    public bool TakesFloorSpace => Layer is null && !OnTop;

    /// <summary>The squares the piece covers when placed at (x, y), as BuildingEd lays it out.</summary>
    public IEnumerable<(int X, int Y)> Footprint(int x, int y, Orient orient) =>
        Resolve(orient).Select(t => (x + t.X, y + t.Y));

    /// <summary>The tiles BuildingEd uses for an orientation, falling back the way it does when one is missing.</summary>
    public (int X, int Y, string Tile)[] Resolve(Orient orient)
    {
        if (Entries.TryGetValue(orient, out var tiles))
            return tiles;
        if (orient == Orient.S && Entries.TryGetValue(Orient.N, out var north))
            return north;
        return Entries[Orient.W];
    }
}

/// <summary>A kind of room: its name (which sets the loot and zombies the game gives it) and its tiles.</summary>
public sealed record RoomStyle(
    string Name,
    string InternalName,
    (byte R, byte G, byte B) Color,
    TileEntry? InteriorWall,
    TileEntry? InteriorWallTrim,
    TileEntry? Floor,
    TileEntry? Ceiling);

/// <summary>Something placed on one floor of a building.</summary>
public abstract record BuildingObject(int X, int Y);

/// <summary>A door in the wall on the west (W) or north (N) edge of square (X, Y).</summary>
public sealed record DoorObject(int X, int Y, char Dir, TileEntry Door, TileEntry Frame) : BuildingObject(X, Y);

/// <summary>A window in the wall on the west (W) or north (N) edge of square (X, Y).</summary>
public sealed record WindowObject(int X, int Y, char Dir, TileEntry Window, TileEntry? Curtains) : BuildingObject(X, Y);

public sealed record FurnitureObject(int X, int Y, Furniture Furniture, Orient Orient) : BuildingObject(X, Y);

/// <summary>A roof shape BuildingEd draws itself from slope, cap and top tiles.</summary>
public sealed record RoofObject(
    int X, int Y, int Width, int Height,
    string RoofType, string Depth,
    bool CappedW, bool CappedN, bool CappedE, bool CappedS,
    TileEntry Cap, TileEntry Slope, TileEntry Top) : BuildingObject(X, Y);

/// <summary>One storey: which room each square belongs to (0 = outside) and what stands on it.</summary>
public sealed class BuildingFloor
{
    public BuildingFloor(int width, int height)
    {
        Rooms = new int[width, height];
    }

    /// <summary>Room number for each square, counting from 1 into <see cref="Building.Rooms"/>; 0 is outside.</summary>
    public int[,] Rooms { get; }
    public List<BuildingObject> Objects { get; } = new();

    /// <summary>Marks a rectangle of squares as one room.</summary>
    public void Fill(int x, int y, int width, int height, int room)
    {
        for (var j = y; j < y + height; j++)
            for (var i = x; i < x + width; i++)
                Rooms[i, j] = room;
    }
}

/// <summary>A BuildingEd building (.tbx): walls come from the rooms, so only rooms and objects are stored.</summary>
public sealed class Building
{
    public Building(int width, int height)
    {
        Width = width;
        Height = height;
    }

    public int Width { get; }
    public int Height { get; }

    public required TileEntry ExteriorWall { get; init; }
    public required TileEntry Door { get; init; }
    public required TileEntry DoorFrame { get; init; }
    public required TileEntry Window { get; init; }
    public TileEntry? Curtains { get; init; }
    public TileEntry? RoofCap { get; init; }
    public TileEntry? RoofSlope { get; init; }
    public TileEntry? RoofTop { get; init; }

    public List<RoomStyle> Rooms { get; } = new();
    public List<BuildingFloor> Floors { get; } = new();

    /// <summary>Adds a room style and returns its number for <see cref="BuildingFloor.Fill"/>.</summary>
    public int AddRoom(RoomStyle room)
    {
        Rooms.Add(room);
        return Rooms.Count;
    }

    public BuildingFloor AddFloor()
    {
        var floor = new BuildingFloor(Width, Height);
        Floors.Add(floor);
        return floor;
    }
}
