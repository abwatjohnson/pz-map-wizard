using static PzMapWizard.Core.Buildings.StarterHouse;

namespace PzMapWizard.Core.Buildings;

/// <summary>
/// A small brick corner shop: a shop floor with wall shelves, a middle
/// shelving island, a drinks fridge and a till counter, plus a stock room at
/// the back. The room types are the game's cornerstore and cornerstorestorage,
/// so the shelves fill with shop loot.
/// </summary>
public static class CornerStore
{
    public const int Width = 10;
    public const int Height = 8;

    // Shop fittings from the BuildingEd template "Zippee" and the furniture list.
    public static readonly TileEntry ShopDoor = new("doors",
        ("West", "fixtures_doors_01_048"), ("North", "fixtures_doors_01_049"),
        ("WestOpen", "fixtures_doors_01_050"), ("NorthOpen", "fixtures_doors_01_051"));

    public static readonly TileEntry ShopDoorFrame = new("door_frames",
        ("West", "fixtures_doors_frames_01_004"), ("North", "fixtures_doors_frames_01_005"));

    public static readonly TileEntry ShopWindow = new("windows",
        ("West", "fixtures_windows_01_056"), ("North", "fixtures_windows_01_057"));

    private static readonly TileEntry BlockWall = new("interior_walls",
        ("West", "walls_garage_01_036"), ("North", "walls_garage_01_037"),
        ("NorthWest", "walls_garage_01_038"), ("SouthEast", "walls_garage_01_039"),
        ("WestWindow", "walls_garage_01_044"), ("NorthWindow", "walls_garage_01_045"),
        ("WestDoor", "walls_garage_01_046"), ("NorthDoor", "walls_garage_01_047"));

    internal static readonly TileEntry ConcreteFloor = new("floors", ("Floor", "floors_exterior_street_01_017"));
    private static readonly TileEntry ShopFloor = new("floors", ("Floor", "floors_interior_tilesandwood_01_016"));

    public static readonly RoomStyle Shop = new("cornerstore", "cornerstore", (90, 140, 200), HouseWall, HouseWallTrim, ShopFloor, Ceiling);
    public static readonly RoomStyle StockRoom = new("cornerstorestorage", "cornerstorestorage", (120, 120, 120), BlockWall, null, ConcreteFloor, Ceiling);

    /// <summary>Beige shop shelving, four squares long (Location - Shop - Generic).</summary>
    public static readonly Furniture WallShelves = new("wall shelves",
        (Orient.W, new[] { (0, 0, "location_shop_generic_01_015"), (0, 1, "location_shop_generic_01_014"), (0, 2, "location_shop_generic_01_013"), (0, 3, "location_shop_generic_01_012") }),
        (Orient.N, new[] { (0, 0, "location_shop_generic_01_008"), (1, 0, "location_shop_generic_01_009"), (2, 0, "location_shop_generic_01_010"), (3, 0, "location_shop_generic_01_011") }));

    /// <summary>Tall white shop shelves, two squares long, made in all four directions so two can stand back to back.</summary>
    public static readonly Furniture TallShelves = new("tall shelves",
        (Orient.W, new[] { (0, 0, "location_shop_generic_01_075"), (0, 1, "location_shop_generic_01_074") }),
        (Orient.N, new[] { (0, 0, "location_shop_generic_01_072"), (1, 0, "location_shop_generic_01_073") }),
        (Orient.E, new[] { (0, 0, "location_shop_generic_01_079"), (0, 1, "location_shop_generic_01_078") }),
        (Orient.S, new[] { (0, 0, "location_shop_generic_01_076"), (1, 0, "location_shop_generic_01_077") }));

    public static readonly Furniture ShopCounter = new("shop counter",
        One(Orient.W, "location_shop_generic_01_019"), One(Orient.N, "location_shop_generic_01_021"),
        One(Orient.E, "location_shop_generic_01_023"), One(Orient.S, "location_shop_generic_01_017"),
        One(Orient.SW, "location_shop_generic_01_018"), One(Orient.NW, "location_shop_generic_01_020"),
        One(Orient.NE, "location_shop_generic_01_022"), One(Orient.SE, "location_shop_generic_01_016"))
    { Corners = true };

    public static readonly Furniture Till = new("till",
        One(Orient.W, "location_shop_accessories_01_000"), One(Orient.N, "location_shop_accessories_01_001"),
        One(Orient.E, "location_shop_accessories_01_003"), One(Orient.S, "location_shop_accessories_01_002"))
    { OnTop = true };

    public static readonly Furniture DrinksFridge = new("drinks fridge",
        (Orient.W, new[] { (0, 0, "appliances_refrigeration_01_017"), (0, 1, "appliances_refrigeration_01_016") }),
        (Orient.N, new[] { (0, 0, "appliances_refrigeration_01_018"), (1, 0, "appliances_refrigeration_01_019") }),
        (Orient.E, new[] { (0, 0, "appliances_refrigeration_01_045"), (0, 1, "appliances_refrigeration_01_044") }),
        (Orient.S, new[] { (0, 0, "appliances_refrigeration_01_046"), (1, 0, "appliances_refrigeration_01_047") }));

    /// <summary>Large metal storage shelves, two squares long (Furniture - Shelving).</summary>
    public static readonly Furniture MetalShelves = new("metal shelves",
        (Orient.W, new[] { (0, 0, "furniture_shelving_01_025"), (0, 1, "furniture_shelving_01_024") }),
        (Orient.N, new[] { (0, 0, "furniture_shelving_01_026"), (1, 0, "furniture_shelving_01_027") }));

    /// <summary>A single metal wall shelf.</summary>
    public static readonly Furniture MetalShelf = new("metal shelf",
        One(Orient.W, "furniture_shelving_01_029"), One(Orient.N, "furniture_shelving_01_028"),
        One(Orient.E, "furniture_shelving_01_030"), One(Orient.S, "furniture_shelving_01_031"));

    /// <summary>
    /// Builds the shop, front door on the south wall. Layout (10 x 8, north at the top):
    /// <code>
    ///  shop floor (7 wide)   | stock room (3x3)
    ///  shop floor (all 10 wide below the stock room)
    /// </code>
    /// </summary>
    public static Building Build(int wallFinish = DarkBrick)
    {
        var b = new Building(Width, Height)
        {
            ExteriorWall = ExteriorWalls(wallFinish),
            Door = ShopDoor,
            DoorFrame = ShopDoorFrame,
            Window = ShopWindow,
            RoofCap = RoofCap,
            RoofSlope = RoofSlope,
            RoofTop = RoofTop,
        };
        var shop = b.AddRoom(Shop);
        var stock = b.AddRoom(StockRoom);

        var ground = b.AddFloor();
        ground.Fill(0, 0, Width, Height, shop);
        ground.Fill(7, 0, 3, 3, stock);

        var o = ground.Objects;
        void Put(Furniture f, int x, int y, Orient orient) => o.Add(new FurnitureObject(x, y, f, orient));

        // Doors: the shop's front door, the stock room off the till area, and a back door.
        o.Add(new DoorObject(4, Height, 'N', ShopDoor, ShopDoorFrame));
        o.Add(new DoorObject(8, 3, 'N', Door, DoorFrame));
        o.Add(new DoorObject(Width, 2, 'W', Door, DoorFrame));

        // Shop windows either side of the door.
        foreach (var x in new[] { 1, 2, 6, 7 })
            o.Add(new WindowObject(x, Height, 'N', ShopWindow, null));

        // Shelves along the back and the west wall.
        Put(TallShelves, 0, 0, Orient.W);
        Put(WallShelves, 0, 2, Orient.W);
        Put(WallShelves, 1, 0, Orient.N);
        Put(TallShelves, 5, 0, Orient.N);

        // A shelving island in the middle: two sets of tall shelves back to back.
        Put(TallShelves, 2, 3, Orient.N);
        Put(TallShelves, 2, 4, Orient.S);
        Put(TallShelves, 4, 3, Orient.N);
        Put(TallShelves, 4, 4, Orient.S);

        // Till counter in front of the stock room door, reaching the east wall.
        Put(ShopCounter, 7, 5, Orient.N);
        Put(ShopCounter, 8, 5, Orient.N);
        Put(ShopCounter, 9, 5, Orient.N);
        Put(Till, 8, 5, Orient.N);

        // Drinks fridge on the east wall by the door.
        Put(DrinksFridge, 9, 6, Orient.E);

        // Stock room.
        Put(MetalShelves, 7, 0, Orient.N);
        Put(MetalShelf, 9, 0, Orient.N);
        Put(MetalShelves, 7, 1, Orient.W);

        AddGableRoof(b);
        return b;
    }
}
