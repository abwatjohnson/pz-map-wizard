using static PzMapWizard.Core.Buildings.StarterHouse;

namespace PzMapWizard.Core.Buildings;

/// <summary>
/// A one-car garage with a roller door, a workbench, a tool cabinet and
/// metal shelves. The room type is the game's "garage", so the shelves and
/// cabinet fill with tools and car parts.
/// </summary>
public static class Garage
{
    public const int Width = 7;
    public const int Height = 8;

    private static readonly TileEntry BlockWall = new("interior_walls",
        ("West", "walls_garage_01_036"), ("North", "walls_garage_01_037"),
        ("NorthWest", "walls_garage_01_038"), ("SouthEast", "walls_garage_01_039"),
        ("WestWindow", "walls_garage_01_044"), ("NorthWindow", "walls_garage_01_045"),
        ("WestDoor", "walls_garage_01_046"), ("NorthDoor", "walls_garage_01_047"));

    public static readonly RoomStyle GarageRoom = new("garage", "garage", (150, 150, 150), BlockWall, null, CornerStore.ConcreteFloor, Ceiling);

    /// <summary>
    /// The three-square roller door from BuildingEd's "Walls - Garage"
    /// furniture. It replaces the wall it stands in; the game opens it as one door.
    /// </summary>
    public static readonly Furniture GarageDoor = new("garage door",
        (Orient.W, new[] { (0, 0, "walls_garage_01_002"), (0, 1, "walls_garage_01_001"), (0, 2, "walls_garage_01_000") }),
        (Orient.N, new[] { (0, 0, "walls_garage_01_003"), (1, 0, "walls_garage_01_004"), (2, 0, "walls_garage_01_005") }))
    { Layer = "Walls", Grime = false };

    public static readonly Furniture Workbench = new("workbench",
        (Orient.W, new[] { (0, 0, "crafted_02_003"), (0, 1, "crafted_02_002") }),
        (Orient.N, new[] { (0, 0, "crafted_02_000"), (1, 0, "crafted_02_001") }));

    public static readonly Furniture ToolCabinet = new("tool cabinet",
        One(Orient.W, "location_business_machinery_01_033"), One(Orient.N, "location_business_machinery_01_032"),
        One(Orient.E, "location_business_machinery_01_035"), One(Orient.S, "location_business_machinery_01_034"));

    /// <summary>Builds the garage, roller door in the south wall.</summary>
    public static Building Build(int wallFinish = BeigeSiding)
    {
        var b = new Building(Width, Height)
        {
            ExteriorWall = ExteriorWalls(wallFinish),
            Door = Door,
            DoorFrame = DoorFrame,
            Window = Window,
            RoofCap = RoofCap,
            RoofSlope = RoofSlope,
            RoofTop = RoofTop,
        };
        var garage = b.AddRoom(GarageRoom);
        var ground = b.AddFloor();
        ground.Fill(0, 0, Width, Height, garage);

        var o = ground.Objects;
        void Put(Furniture f, int x, int y, Orient orient) => o.Add(new FurnitureObject(x, y, f, orient));

        // Roller door in the middle of the south wall ("S" puts it in the wall
        // below its squares), a side door and two windows.
        Put(GarageDoor, 2, Height - 1, Orient.S);
        o.Add(new DoorObject(0, 5, 'W', Door, DoorFrame));
        o.Add(new WindowObject(0, 2, 'W', Window, null));
        o.Add(new WindowObject(Width, 4, 'W', Window, null));

        // Workbench, shelves and tool cabinet along the back wall, more shelves on the east wall.
        Put(Workbench, 0, 0, Orient.N);
        Put(CornerStore.MetalShelves, 2, 0, Orient.N);
        Put(ToolCabinet, 4, 0, Orient.N);
        Put(CornerStore.MetalShelf, 5, 0, Orient.N);
        Put(CornerStore.MetalShelf, 6, 0, Orient.N);
        Put(CornerStore.MetalShelf, 6, 1, Orient.E);
        Put(CornerStore.MetalShelf, 6, 2, Orient.E);

        AddGableRoof(b);
        return b;
    }
}
