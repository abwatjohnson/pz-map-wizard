namespace PzMapWizard.Core.Buildings;

/// <summary>
/// A small furnished one-storey house: two bedrooms, a bathroom, a living
/// room and a kitchen, with a gabled roof. Every tile is a vanilla Build 42
/// tile from the game's own building sets (the "Default" BuildingEd template
/// and the BuildingEd furniture list), so it needs no extra tile packs.
/// </summary>
/// <remarks>
/// Room names are the game's own room types (bedroom, bathroom, livingroom,
/// kitchen): the game picks the loot for each container and the zombies
/// inside from them. Furniture orientations name the wall the piece stands
/// against, so a fridge "N" backs onto the north wall and faces south.
/// </remarks>
public static class StarterHouse
{
    public const int Width = 12;
    public const int Height = 9;

    // ---- Building-wide tiles (BuildingEd "Default" template) ----

    public static readonly TileEntry ExteriorWall = ExteriorWalls(WhiteSiding);

    // First tile of each outside wall finish in walls_exterior_house_01.
    public const int BlueSiding = 0;
    public const int RedBrick = 4;
    public const int OrangeBrick = 16;
    public const int WhiteSiding = 32;
    public const int BeigeSiding = 48;
    public const int DarkBrick = 52;

    /// <summary>
    /// One outside wall finish from walls_exterior_house_01. Each finish uses
    /// the same layout from its first tile: walls at +0 to +3, window walls at
    /// +8 and +9, door walls at +10 and +11.
    /// </summary>
    public static TileEntry ExteriorWalls(int first)
    {
        string T(int i) => $"walls_exterior_house_01_{first + i:000}";
        return new TileEntry("exterior_walls",
            ("West", T(0)), ("North", T(1)), ("NorthWest", T(2)), ("SouthEast", T(3)),
            ("WestWindow", T(8)), ("NorthWindow", T(9)), ("WestDoor", T(10)), ("NorthDoor", T(11)));
    }

    public static readonly TileEntry Door = new("doors",
        ("West", "fixtures_doors_01_000"), ("North", "fixtures_doors_01_001"),
        ("WestOpen", "fixtures_doors_01_002"), ("NorthOpen", "fixtures_doors_01_003"));

    public static readonly TileEntry DoorFrame = new("door_frames",
        ("West", "fixtures_doors_frames_01_000"), ("North", "fixtures_doors_frames_01_001"));

    public static readonly TileEntry Window = new("windows",
        ("West", "fixtures_windows_01_024"), ("North", "fixtures_windows_01_025"));

    public static readonly TileEntry Curtains = new("curtains",
        ("West", "fixtures_windows_curtains_01_032"), ("East", "fixtures_windows_curtains_01_033"),
        ("North", "fixtures_windows_curtains_01_034"), ("South", "fixtures_windows_curtains_01_035"));

    public static readonly TileEntry RoofCap = new("roof_caps",
        ("CapRiseE1", "walls_exterior_roofs_03_024"), ("CapRiseE2", "walls_exterior_roofs_03_025"),
        ("CapRiseE3", "walls_exterior_roofs_03_026"), ("CapFallE1", "walls_exterior_roofs_03_032"),
        ("CapFallE2", "walls_exterior_roofs_03_033"), ("CapFallE3", "walls_exterior_roofs_03_034"),
        ("CapRiseS1", "walls_exterior_roofs_03_037"), ("CapRiseS2", "walls_exterior_roofs_03_036"),
        ("CapRiseS3", "walls_exterior_roofs_03_035"), ("CapFallS1", "walls_exterior_roofs_03_029"),
        ("CapFallS2", "walls_exterior_roofs_03_028"), ("CapFallS3", "walls_exterior_roofs_03_027"),
        ("PeakPt5S", "walls_exterior_roofs_03_031"), ("PeakPt5E", "walls_exterior_roofs_03_039"),
        ("PeakOnePt5S", "walls_exterior_roofs_03_030"), ("PeakOnePt5E", "walls_exterior_roofs_03_038"),
        ("PeakTwoPt5S", "walls_exterior_roofs_03_041"), ("PeakTwoPt5E", "walls_exterior_roofs_03_040"),
        ("CapGapS3", "walls_exterior_house_01_033"), ("CapGapE3", "walls_exterior_house_01_032"));

    public static readonly TileEntry RoofSlope = new("roof_slopes",
        ("SlopeS1", "roofs_01_000"), ("SlopeS2", "roofs_01_001"), ("SlopeS3", "roofs_01_002"),
        ("SlopeE1", "roofs_01_005"), ("SlopeE2", "roofs_01_004"), ("SlopeE3", "roofs_01_003"),
        ("SlopePt5S", "roofs_01_015"), ("SlopePt5E", "roofs_01_014"),
        ("SlopeOnePt5S", "roofs_01_015"), ("SlopeOnePt5E", "roofs_01_014"),
        ("SlopeTwoPt5S", "roofs_01_071"), ("SlopeTwoPt5E", "roofs_01_070"),
        ("Inner1", "roofs_01_011"), ("Inner2", "roofs_01_012"), ("Inner3", "roofs_01_013"),
        ("Outer1", "roofs_01_008"), ("Outer2", "roofs_01_009"), ("Outer3", "roofs_01_010"),
        ("InnerPt5", "roofs_01_067"), ("InnerOnePt5", "roofs_01_068"), ("InnerTwoPt5", "roofs_01_069"),
        ("OuterPt5", "roofs_01_064"), ("OuterOnePt5", "roofs_01_065"), ("OuterTwoPt5", "roofs_01_066"),
        ("CornerSW1", "roofs_01_024"), ("CornerSW2", "roofs_01_025"), ("CornerSW3", "roofs_01_026"),
        ("CornerNE1", "roofs_01_029"), ("CornerNE2", "roofs_01_028"), ("CornerNE3", "roofs_01_027"))
    {
        Offsets = new Dictionary<string, (int, int)> { ["SlopePt5S"] = (1, 1), ["SlopePt5E"] = (1, 1) },
    };

    public static readonly TileEntry RoofTop = new("roof_tops",
        ("West1", "roofs_01_022"), ("West2", "roofs_01_022"), ("West3", "roofs_01_022"),
        ("North1", "roofs_01_022"), ("North2", "roofs_01_022"), ("North3", "roofs_01_022"))
    {
        Offsets = new Dictionary<string, (int, int)>
        {
            ["West1"] = (-1, -1), ["West2"] = (-2, -2), ["North1"] = (-1, -1), ["North2"] = (-2, -2),
        },
    };

    // ---- Room tiles ----

    internal static readonly TileEntry HouseWall = new("interior_walls",
        ("West", "walls_interior_house_03_020"), ("North", "walls_interior_house_03_021"),
        ("NorthWest", "walls_interior_house_03_022"), ("SouthEast", "walls_interior_house_03_023"),
        ("WestWindow", "walls_interior_house_03_028"), ("NorthWindow", "walls_interior_house_03_029"),
        ("WestDoor", "walls_interior_house_03_030"), ("NorthDoor", "walls_interior_house_03_031"));

    internal static readonly TileEntry HouseWallTrim = new("interior_wall_trim",
        ("West", "walls_interior_detailing_01_004"), ("North", "walls_interior_detailing_01_005"),
        ("NorthWest", "walls_interior_detailing_01_006"), ("SouthEast", "walls_interior_detailing_01_007"),
        ("WestWindow", "walls_interior_detailing_01_012"), ("NorthWindow", "walls_interior_detailing_01_013"),
        ("WestDoor", "walls_interior_detailing_01_014"), ("NorthDoor", "walls_interior_detailing_01_015"));

    private static readonly TileEntry BathroomWall = new("interior_walls",
        ("West", "walls_interior_bathroom_01_000"), ("North", "walls_interior_bathroom_01_001"),
        ("NorthWest", "walls_interior_bathroom_01_002"), ("SouthEast", "walls_interior_bathroom_01_003"),
        ("WestWindow", "walls_interior_bathroom_01_008"), ("NorthWindow", "walls_interior_bathroom_01_009"),
        ("WestDoor", "walls_interior_bathroom_01_010"), ("NorthDoor", "walls_interior_bathroom_01_011"));

    private static readonly TileEntry WoodFloor = new("floors", ("Floor", "floors_interior_tilesandwood_01_043"));
    private static readonly TileEntry Carpet = new("floors", ("Floor", "floors_interior_carpet_01_000"));
    private static readonly TileEntry TileFloor = new("floors", ("Floor", "floors_interior_tilesandwood_01_000"));
    internal static readonly TileEntry Ceiling = new("ceiling", ("Ceiling", "ceilings_01_000"));

    public static readonly RoomStyle LivingRoom = new("livingroom", "livingroom", (112, 68, 22), HouseWall, HouseWallTrim, WoodFloor, Ceiling);
    public static readonly RoomStyle Kitchen = new("kitchen", "kitchen", (205, 145, 160), HouseWall, HouseWallTrim, TileFloor, Ceiling);
    public static readonly RoomStyle Bedroom = new("bedroom", "bedroom", (26, 26, 52), HouseWall, HouseWallTrim, Carpet, Ceiling);
    public static readonly RoomStyle Bathroom = new("bathroom", "bathroom", (95, 191, 146), BathroomWall, null, TileFloor, Ceiling);

    // ---- Furniture (BuildingEd furniture list) ----

    internal static (Orient, (int, int, string)[]) One(Orient o, string tile) => (o, new[] { (0, 0, tile) });

    public static readonly Furniture DoubleBed = new("double bed",
        (Orient.W, new[] { (0, 0, "furniture_bedding_01_042"), (0, 1, "furniture_bedding_01_040"), (1, 0, "furniture_bedding_01_043"), (1, 1, "furniture_bedding_01_041") }),
        (Orient.N, new[] { (0, 0, "furniture_bedding_01_045"), (0, 1, "furniture_bedding_01_044"), (1, 0, "furniture_bedding_01_047"), (1, 1, "furniture_bedding_01_046") }),
        (Orient.E, new[] { (0, 0, "furniture_bedding_01_050"), (0, 1, "furniture_bedding_01_048"), (1, 0, "furniture_bedding_01_051"), (1, 1, "furniture_bedding_01_049") }),
        (Orient.S, new[] { (0, 0, "furniture_bedding_01_053"), (0, 1, "furniture_bedding_01_052"), (1, 0, "furniture_bedding_01_055"), (1, 1, "furniture_bedding_01_054") }));

    public static readonly Furniture SingleBed = new("single bed",
        (Orient.W, new[] { (0, 0, "furniture_bedding_01_002"), (1, 0, "furniture_bedding_01_003") }),
        (Orient.N, new[] { (0, 0, "furniture_bedding_01_001"), (0, 1, "furniture_bedding_01_000") }),
        (Orient.E, new[] { (0, 0, "furniture_bedding_01_070"), (1, 0, "furniture_bedding_01_071") }),
        (Orient.S, new[] { (0, 0, "furniture_bedding_01_069"), (0, 1, "furniture_bedding_01_068") }));

    public static readonly Furniture Wardrobe = new("wardrobe",
        (Orient.W, new[] { (0, 0, "furniture_storage_01_001"), (0, 1, "furniture_storage_01_000") }),
        (Orient.N, new[] { (0, 0, "furniture_storage_01_002"), (1, 0, "furniture_storage_01_003") }),
        (Orient.E, new[] { (0, 0, "furniture_storage_01_005"), (0, 1, "furniture_storage_01_004") }),
        (Orient.S, new[] { (0, 0, "furniture_storage_01_006"), (1, 0, "furniture_storage_01_007") }));

    public static readonly Furniture Drawers = new("drawers",
        One(Orient.W, "furniture_storage_01_008"), One(Orient.N, "furniture_storage_01_009"),
        One(Orient.E, "furniture_storage_01_010"), One(Orient.S, "furniture_storage_01_011"));

    public static readonly Furniture Toilet = new("toilet",
        One(Orient.W, "fixtures_bathroom_01_001"), One(Orient.N, "fixtures_bathroom_01_000"),
        One(Orient.E, "fixtures_bathroom_01_002"), One(Orient.S, "fixtures_bathroom_01_003"));

    public static readonly Furniture Bath = new("bath",
        (Orient.W, new[] { (0, 0, "fixtures_bathroom_01_026"), (1, 0, "fixtures_bathroom_01_027") }),
        (Orient.N, new[] { (0, 0, "fixtures_bathroom_01_025"), (0, 1, "fixtures_bathroom_01_024") }),
        (Orient.E, new[] { (0, 0, "fixtures_bathroom_01_054"), (1, 0, "fixtures_bathroom_01_055") }),
        (Orient.S, new[] { (0, 0, "fixtures_bathroom_01_053"), (0, 1, "fixtures_bathroom_01_052") }));

    public static readonly Furniture PedestalSink = new("bathroom sink",
        One(Orient.W, "fixtures_sinks_01_013"), One(Orient.N, "fixtures_sinks_01_012"),
        One(Orient.E, "fixtures_sinks_01_029"), One(Orient.S, "fixtures_sinks_01_028"));

    public static readonly Furniture KitchenSink = new("kitchen sink",
        One(Orient.W, "fixtures_sinks_01_001"), One(Orient.N, "fixtures_sinks_01_002"),
        One(Orient.E, "fixtures_sinks_01_003"), One(Orient.S, "fixtures_sinks_01_000"))
    { OnTop = true };

    public static readonly Furniture MedicineCabinet = new("medicine cabinet",
        One(Orient.W, "fixtures_bathroom_01_029"), One(Orient.N, "fixtures_bathroom_01_028"),
        One(Orient.E, "fixtures_bathroom_01_038"), One(Orient.S, "fixtures_bathroom_01_037"))
    { Layer = "WallFurniture" };

    public static readonly Furniture Counter = new("counter",
        One(Orient.W, "fixtures_counters_01_003"), One(Orient.N, "fixtures_counters_01_005"),
        One(Orient.E, "fixtures_counters_01_007"), One(Orient.S, "fixtures_counters_01_001"),
        One(Orient.SW, "fixtures_counters_01_002"), One(Orient.NW, "fixtures_counters_01_004"),
        One(Orient.NE, "fixtures_counters_01_006"), One(Orient.SE, "fixtures_counters_01_000"))
    { Corners = true };

    public static readonly Furniture Oven = new("oven",
        One(Orient.W, "appliances_cooking_01_012"), One(Orient.N, "appliances_cooking_01_013"),
        One(Orient.E, "appliances_cooking_01_014"), One(Orient.S, "appliances_cooking_01_015"));

    public static readonly Furniture Fridge = new("fridge",
        One(Orient.W, "appliances_refrigeration_01_001"), One(Orient.N, "appliances_refrigeration_01_000"),
        One(Orient.E, "appliances_refrigeration_01_003"), One(Orient.S, "appliances_refrigeration_01_002"));

    public static readonly Furniture Sofa = new("sofa",
        (Orient.W, new[] { (0, 0, "furniture_seating_indoor_01_003"), (0, 1, "furniture_seating_indoor_01_002") }),
        (Orient.N, new[] { (0, 0, "furniture_seating_indoor_01_000"), (1, 0, "furniture_seating_indoor_01_001") }),
        (Orient.E, new[] { (0, 0, "furniture_seating_indoor_01_005"), (0, 1, "furniture_seating_indoor_01_004") }),
        (Orient.S, new[] { (0, 0, "furniture_seating_indoor_01_006"), (1, 0, "furniture_seating_indoor_01_007") }));

    public static readonly Furniture Armchair = new("armchair",
        One(Orient.W, "furniture_seating_indoor_01_013"), One(Orient.N, "furniture_seating_indoor_01_012"),
        One(Orient.E, "furniture_seating_indoor_01_014"), One(Orient.S, "furniture_seating_indoor_01_015"));

    public static readonly Furniture Television = new("television",
        One(Orient.W, "appliances_television_01_000"), One(Orient.N, "appliances_television_01_001"),
        One(Orient.E, "appliances_television_01_002"), One(Orient.S, "appliances_television_01_003"))
    { OnTop = true };

    public static readonly Furniture TvStand = new("TV stand",
        One(Orient.W, "furniture_tables_low_01_021"), One(Orient.N, "furniture_tables_low_01_020"));

    public static readonly Furniture CoffeeTable = new("coffee table",
        (Orient.W, new[] { (0, 0, "furniture_tables_low_01_001"), (0, 1, "furniture_tables_low_01_000") }),
        (Orient.N, new[] { (0, 0, "furniture_tables_low_01_014"), (1, 0, "furniture_tables_low_01_015") }));

    public static readonly Furniture SideTable = new("side table",
        One(Orient.W, "furniture_tables_low_01_016"), One(Orient.N, "furniture_tables_low_01_017"));

    public static readonly Furniture Lamp = new("lamp",
        One(Orient.W, "lighting_indoor_01_013"), One(Orient.N, "lighting_indoor_01_037"),
        One(Orient.E, "lighting_indoor_01_045"), One(Orient.S, "lighting_indoor_01_053"))
    { OnTop = true };

    public static readonly Furniture Bookcase = new("bookcase",
        One(Orient.W, "furniture_shelving_01_041"), One(Orient.N, "furniture_shelving_01_040"),
        One(Orient.E, "furniture_shelving_01_042"), One(Orient.S, "furniture_shelving_01_043"));

    public static readonly Furniture Rug = new("rug",
        (Orient.W, new[]
        {
            (0, 0, "floors_rugs_01_022"), (0, 1, "floors_rugs_01_018"), (0, 2, "floors_rugs_01_016"),
            (1, 0, "floors_rugs_01_021"), (1, 1, "floors_rugs_01_100"), (1, 2, "floors_rugs_01_020"),
            (2, 0, "floors_rugs_01_023"), (2, 1, "floors_rugs_01_019"), (2, 2, "floors_rugs_01_017"),
        }),
        (Orient.N, new[]
        {
            (0, 0, "floors_rugs_01_014"), (0, 1, "floors_rugs_01_010"), (0, 2, "floors_rugs_01_008"),
            (1, 0, "floors_rugs_01_013"), (1, 1, "floors_rugs_01_084"), (1, 2, "floors_rugs_01_012"),
            (2, 0, "floors_rugs_01_015"), (2, 1, "floors_rugs_01_011"), (2, 2, "floors_rugs_01_009"),
        }))
    { Layer = "FloorFurniture" };

    public static readonly Furniture Table = new("table", One(Orient.W, "furniture_tables_high_01_015"));

    public static readonly Furniture Chair = new("chair",
        One(Orient.W, "furniture_seating_indoor_02_004"), One(Orient.N, "furniture_seating_indoor_02_005"),
        One(Orient.E, "furniture_seating_indoor_02_006"), One(Orient.S, "furniture_seating_indoor_02_007"));

    /// <summary>
    /// Builds the house. Layout (12 x 9 squares, north at the top):
    /// <code>
    ///  bedroom (5x4) | bath (3x4) | bedroom (4x4)
    ///  living room (7x5)          | kitchen (5x5)
    /// </code>
    /// The front door is in the south wall of the living room, the back door
    /// in the east wall of the kitchen.
    /// </summary>
    public static Building Build(int wallFinish = WhiteSiding)
    {
        var b = new Building(Width, Height)
        {
            ExteriorWall = ExteriorWalls(wallFinish),
            Door = Door,
            DoorFrame = DoorFrame,
            Window = Window,
            Curtains = Curtains,
            RoofCap = RoofCap,
            RoofSlope = RoofSlope,
            RoofTop = RoofTop,
        };
        var living = b.AddRoom(LivingRoom);
        var kitchen = b.AddRoom(Kitchen);
        var bedroom = b.AddRoom(Bedroom);
        var bathroom = b.AddRoom(Bathroom);
        var spareBedroom = b.AddRoom(Bedroom);

        var ground = b.AddFloor();
        ground.Fill(0, 0, 5, 4, bedroom);
        ground.Fill(5, 0, 3, 4, bathroom);
        ground.Fill(8, 0, 4, 4, spareBedroom);
        ground.Fill(0, 4, 7, 5, living);
        ground.Fill(7, 4, 5, 5, kitchen);

        var o = ground.Objects;
        void AddDoor(int x, int y, char dir) => o.Add(new DoorObject(x, y, dir, Door, DoorFrame));
        void AddWindow(int x, int y, char dir) => o.Add(new WindowObject(x, y, dir, Window, Curtains));
        void Put(Furniture f, int x, int y, Orient orient) => o.Add(new FurnitureObject(x, y, f, orient));

        // Doors: front, back, then the rooms off the living room and kitchen.
        AddDoor(3, 9, 'N');
        AddDoor(12, 5, 'W');
        AddDoor(2, 4, 'N');
        AddDoor(6, 4, 'N');
        AddDoor(9, 4, 'N');
        AddDoor(7, 6, 'W');

        // Windows.
        AddWindow(3, 0, 'N');   // bedroom
        AddWindow(0, 1, 'W');   // bedroom
        AddWindow(6, 0, 'N');   // bathroom
        AddWindow(10, 0, 'N');  // spare bedroom
        AddWindow(12, 2, 'W');  // spare bedroom
        AddWindow(1, 9, 'N');   // living room
        AddWindow(5, 9, 'N');   // living room
        AddWindow(0, 8, 'W');   // living room
        AddWindow(12, 7, 'W');  // kitchen, over the sink
        AddWindow(9, 9, 'N');   // kitchen

        // Bedroom: double bed against the north wall, wardrobe on the west wall, drawers in the corner.
        Put(DoubleBed, 1, 0, Orient.N);
        Put(Wardrobe, 0, 2, Orient.W);
        Put(Drawers, 4, 0, Orient.E);

        // Bathroom: bath tucked into the north-west corner, then toilet and
        // sink along the north wall with a medicine cabinet above the sink.
        Put(Bath, 5, 0, Orient.N);
        Put(Toilet, 6, 0, Orient.N);
        Put(PedestalSink, 7, 0, Orient.N);
        Put(MedicineCabinet, 7, 0, Orient.N);

        // Spare bedroom.
        Put(SingleBed, 11, 0, Orient.N);
        Put(Drawers, 8, 0, Orient.W);

        // Living room: TV on a stand against the west wall; sofa, armchair and
        // coffee table grouped round it on a rug; side table with a lamp;
        // bookcases on the north wall.
        Put(TvStand, 0, 6, Orient.W);
        Put(Television, 0, 6, Orient.W);
        Put(Rug, 1, 5, Orient.W);
        Put(CoffeeTable, 2, 6, Orient.W);
        Put(Sofa, 3, 6, Orient.E);
        Put(Armchair, 2, 5, Orient.N);
        Put(SideTable, 3, 5, Orient.W);
        Put(Lamp, 3, 5, Orient.W);
        Put(Bookcase, 4, 4, Orient.N);
        Put(Bookcase, 5, 4, Orient.N);

        // Kitchen: fridge, counters and oven along the south wall, sink under the east window.
        Put(Fridge, 7, 8, Orient.S);
        Put(Counter, 8, 8, Orient.S);
        Put(Oven, 9, 8, Orient.S);
        Put(Counter, 10, 8, Orient.S);
        Put(Counter, 11, 8, Orient.SE);
        Put(Counter, 11, 7, Orient.E);
        Put(KitchenSink, 11, 7, Orient.E);
        Put(Counter, 11, 6, Orient.E);
        Put(Table, 9, 6, Orient.W);
        Put(Chair, 8, 6, Orient.W);
        Put(Chair, 10, 6, Orient.E);

        AddGableRoof(b);
        return b;
    }

    /// <summary>
    /// A full-height gable roof running west to east over the whole building,
    /// on the floor above, with its gable ends capped. Its flat middle sits on
    /// a further empty floor, as BuildingEd places the flat part of a
    /// full-height roof one floor up.
    /// </summary>
    internal static void AddGableRoof(Building b)
    {
        var attic = b.AddFloor();
        attic.Objects.Add(new RoofObject(0, 0, b.Width, b.Height, "PeakWE", "Three",
            CappedW: true, CappedN: false, CappedE: true, CappedS: false,
            b.RoofCap!, b.RoofSlope!, b.RoofTop!));
        b.AddFloor();
    }
}
