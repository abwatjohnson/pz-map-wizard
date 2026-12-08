using System.Text;
using System.Text.Json;
using PzMapWizard.Core.Conversion;
using PzMapWizard.Core.Game;
using SkiaSharp;

namespace PzMapWizard.Core.Tests;

public class ConversionTests
{
    // ---- Helpers: tiny stand-ins for the game's map, Reverse Mapper's output and an old mod ----

    /// <summary>Writes a Build 42 cell in the layout PZWorldEd's Generate Lots uses, level 0 only.</summary>
    internal static void WriteLots(string folder, int cellX, int cellY, IReadOnlyDictionary<(int X, int Y), string[]> squares)
    {
        Directory.CreateDirectory(folder);
        var names = squares.Values.SelectMany(t => t).Distinct().OrderBy(n => n, StringComparer.Ordinal).ToList();
        using (var header = new BinaryWriter(File.Create(Path.Combine(folder, $"{cellX}_{cellY}.lotheader"))))
        {
            header.Write("LOTH"u8.ToArray());
            header.Write(1);
            header.Write(names.Count);
            foreach (var name in names)
            {
                header.Write(Encoding.Latin1.GetBytes(name));
                header.Write((byte)'\n');
            }
            header.Write(8); header.Write(8); header.Write(0); header.Write(0);
            header.Write(0); // rooms
            header.Write(0); // buildings
            header.Write(new byte[1024]);
        }

        using var pack = new BinaryWriter(File.Create(Path.Combine(folder, $"world_{cellX}_{cellY}.lotpack")));
        pack.Write("LOTP"u8.ToArray());
        pack.Write(1);
        pack.Write(1024);
        var table = pack.BaseStream.Position;
        pack.Write(new byte[1024 * 8]);
        var offsets = new long[1024];
        for (var cx = 0; cx < 32; cx++)
        {
            for (var cy = 0; cy < 32; cy++)
            {
                offsets[cx * 32 + cy] = pack.BaseStream.Position;
                var skip = 0;
                for (var x = 0; x < 8; x++)
                {
                    for (var y = 0; y < 8; y++)
                    {
                        if (!squares.TryGetValue((cx * 8 + x, cy * 8 + y), out var tiles) || tiles.Length == 0)
                        {
                            skip++;
                            continue;
                        }
                        if (skip > 0) { pack.Write(-1); pack.Write(skip); skip = 0; }
                        pack.Write(tiles.Length + 1);
                        pack.Write(-1);
                        foreach (var tile in tiles)
                            pack.Write(names.IndexOf(tile));
                    }
                }
                if (skip > 0) { pack.Write(-1); pack.Write(skip); }
            }
        }
        pack.BaseStream.Position = table;
        foreach (var offset in offsets)
            pack.Write(offset);
    }

    /// <summary>A 256x256 cell map with one CSV layer per entry of <paramref name="layers"/>.</summary>
    internal static string Tmx(IReadOnlyList<string> tileSets, params (string Name, Dictionary<(int X, int Y), int> Gids)[] layers)
    {
        var sb = new StringBuilder();
        sb.Append("﻿<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n");
        sb.Append("<map version=\"1.0\" orientation=\"levelisometric\" width=\"256\" height=\"256\" tilewidth=\"64\" tileheight=\"32\">\n");
        for (var i = 0; i < tileSets.Count; i++)
        {
            sb.Append($" <tileset firstgid=\"{1 + i * 64}\" name=\"{tileSets[i]}\" tilewidth=\"64\" tileheight=\"128\">\n");
            sb.Append($"  <image source=\"../../../Tiles/{tileSets[i]}.png\" width=\"512\" height=\"1024\"/>\n");
            sb.Append(" </tileset>\n");
        }
        foreach (var (name, gids) in layers)
        {
            sb.Append($"<layer name=\"{name}\" width=\"256\" height=\"256\">\n<data encoding=\"csv\">\n");
            for (var y = 0; y < 256; y++)
            {
                var row = Enumerable.Range(0, 256).Select(x => gids.TryGetValue((x, y), out var g) ? g : 0);
                sb.Append(string.Join(",", row));
                sb.Append(y < 255 ? ",\n" : "\n");
            }
            sb.Append("</data>\n</layer>\n");
        }
        sb.Append("</map>\n");
        return sb.ToString();
    }

    private static Dictionary<(int, int), int> Fill(int x0, int y0, int x1, int y1, int gid)
    {
        var d = new Dictionary<(int, int), int>();
        for (var y = y0; y <= y1; y++)
            for (var x = x0; x <= x1; x++)
                d[(x, y)] = gid;
        return d;
    }

    // ---- Build 42 lots ----

    [Fact]
    public void ReadsBuild42LotSquares()
    {
        using var temp = new TempDir();
        WriteLots(temp.Path, 5, 6, new Dictionary<(int, int), string[]>
        {
            [(0, 0)] = new[] { "floors_a_01_1", "walls_b_01_2" },
            [(9, 3)] = new[] { "floors_a_01_1" },
        });
        var lots = Build42Lots.TryOpen(temp.Path, 5, 6)!;
        var first = lots.ReadChunk(0, 0);
        Assert.Equal(new[] { "floors_a_01_1", "walls_b_01_2" }, first[(0, 0, 0)]);
        Assert.Single(first);
        var second = lots.ReadChunk(1, 0);
        Assert.Equal(new[] { "floors_a_01_1" }, second[(1, 3, 0)]);
        Assert.Empty(lots.ReadChunk(31, 31));
        Assert.Null(Build42Lots.TryOpen(temp.Path, 1, 1));
    }

    // ---- Cell maps ----

    [Fact]
    public void ReadsTileNamesByLevelAndRemovesTileSets()
    {
        var map = CellMapFile.Parse(Tmx(new[] { "floors_01", "vegetation_trees_01" },
            ("0_Floor", new() { [(3, 4)] = 2 }),
            ("0_Vegetation", new() { [(3, 4)] = 65 + 8, [(5, 5)] = 65 }),
            ("1_Walls", new() { [(3, 4)] = 3 })));
        Assert.Equal(256, map.Width);
        var square = map.SquareTiles(3, 4);
        Assert.Equal(new[] { "floors_01_1", "vegetation_trees_01_8" }, square[0]);
        Assert.Equal(new[] { "floors_01_2" }, square[1]);

        var removed = map.RemoveTileSets(new[] { "vegetation_trees_01" });
        Assert.Equal(2, removed.Count);
        Assert.DoesNotContain("vegetation_trees_01", map.Text);
        Assert.Equal(new[] { "floors_01_1" }, map.SquareTiles(3, 4)[0]);
        Assert.False(map.HasTile(5, 5));
        Assert.Equal(256 * 256, map.Layers[0].Gids.Length);
    }

    // ---- Which chunks to keep ----

    [Fact]
    public void KeepsOnlyChunksThatDifferFromTheGame()
    {
        using var temp = new TempDir();
        // The game has a road everywhere in the first 4 x 4 chunks.
        var vanilla = new Dictionary<(int, int), string[]>();
        for (var y = 0; y < 32; y++)
            for (var x = 0; x < 32; x++)
                vanilla[(x, y)] = new[] { "street_01_1" };
        WriteLots(temp.Path, 0, 0, vanilla);

        // The old map has the same road, plus a building filling chunk (2,2), and one bin in chunk (0,3).
        var floor = Fill(0, 0, 31, 31, 2);
        var building = Fill(16, 16, 23, 23, 66);
        building[(1, 25)] = 67;
        var map = CellMapFile.Parse(Tmx(new[] { "street_01", "walls_01" }, ("0_Floor", floor), ("0_Walls", building)));

        var selection = ChangedChunks.Find(map, Build42Lots.TryOpen(temp.Path, 0, 0));
        Assert.Equal(new[] { 2 + 2 * 32 }, selection.Selected);
        Assert.Equal(16, selection.WithContent);
        Assert.Equal(1, selection.SmallChanges);
        Assert.True(selection.HasVanillaCell);
    }

    [Fact]
    public void KeepsSmallChangesNextToBigOnesEvenAcrossCells()
    {
        var left = new int[1024];
        var right = new int[1024];
        left[31 + 5 * 32] = 64;   // a building at the right edge of the left cell
        right[0 + 6 * 32] = 3;    // its corner pokes into the next cell
        right[10 + 10 * 32] = 3;  // an unrelated bin
        var result = ChangedChunks.Select(new Dictionary<(int, int), ChunkChanges>
        {
            [(0, 0)] = new(left, 10, true),
            [(1, 0)] = new(right, 10, true),
        });
        Assert.Equal(new[] { 31 + 5 * 32 }, result[(0, 0)].Selected);
        Assert.Equal(new[] { 0 + 6 * 32 }, result[(1, 0)].Selected);
        Assert.Equal(1, result[(1, 0)].SmallChanges);
    }

    [Fact]
    public void WithoutTheGamesMapEverythingWithTilesIsKept()
    {
        var map = CellMapFile.Parse(Tmx(new[] { "floors_01" }, ("0_Floor", Fill(0, 0, 15, 7, 1))));
        var selection = ChangedChunks.Find(map, null);
        Assert.Equal(new[] { 0, 1 }, selection.Selected);
        Assert.False(selection.HasVanillaCell);
    }

    [Theory]
    [InlineData("blends_natural_01_37", null)]           // grass, any shade
    [InlineData("blends_natural_01_16", null)]
    [InlineData("blends_natural_01_70", "blends_natural_01_kind4")] // dirt counts
    [InlineData("blends_natural_01_3", "blends_natural_01_kind0")]  // sand counts
    [InlineData("blends_natural_02_0", "blends_natural_02_0")]      // water counts
    [InlineData("vegetation_trees_01_8", null)]
    [InlineData("jumbo_tree_01_0", null)]
    [InlineData("vegetation_farming_01_3", "vegetation_farming_01_3")] // crops count
    [InlineData("walls_exterior_house_01_4", "walls_exterior_house_01_4")]
    public void GrassAndWildPlantsDoNotCountAsChanges(string tile, string? expected) =>
        Assert.Equal(expected, ChangedChunks.ComparableTile(tile));

    // ---- Spawn points ----

    [Fact]
    public void TurnsOldSpawnPointsIntoAbsolutePositions()
    {
        const string lua = """
            function SpawnPoints()
            return {
              unemployed = {
                { worldX = 43, worldY = 3, posX = 145, posY = 278, posZ = 0 },
                { worldX = 43, worldY = 3, posX = 10, posY = 20, posZ = 1 }
              },
              policeofficer = {
                { posX = 13045, posY = 1178, posZ = 0 }
              }
            }
            end
            """;
        var points = OldSpawnPoints.Parse(lua);
        Assert.Equal(new SpawnPoint("unemployed", 13045, 1178, 0), points[0]);
        Assert.Equal(new SpawnPoint("unemployed", 12910, 920, 1), points[1]);
        Assert.Equal(new SpawnPoint("policeofficer", 13045, 1178, 0), points[2]);

        var written = OldSpawnPoints.ToLua(points);
        Assert.DoesNotContain("worldX", written);
        Assert.Equal(points, OldSpawnPoints.Parse(written));
    }

    // ---- Finding old maps ----

    private static string MakeOldMod(TempDir temp, string root, string name, bool ownTiles = false, bool build42 = false)
    {
        var mod = temp.Combine(root, "12345", "mods", name);
        temp.File($"{root}/12345/mods/{name}/mod.info", $"name={name} Town\nid={name}\nauthor=Someone\n");
        var map = Path.Combine(mod, "media", "maps", name);
        temp.Bytes($"{root}/12345/mods/{name}/media/maps/{name}/43_3.lotheader", new byte[] { 0, 0, 0, 0, 1, 0, 0, 0 });
        temp.File($"{root}/12345/mods/{name}/media/maps/{name}/spawnpoints.lua",
            "function SpawnPoints()\nreturn {\n unemployed = {\n { worldX = 43, worldY = 3, posX = 150, posY = 150, posZ = 0 }\n }\n}\nend\n");
        temp.File($"{root}/12345/mods/{name}/media/maps/{name}/objects.lua", "objects = {\n}\n");
        temp.File($"{root}/12345/mods/{name}/media/maps/{name}/worldmap.xml", "<world version=\"1.0\">\n <cell x=\"43\" y=\"3\"><feature><geometry type=\"Point\"><coordinates><point x=\"150\" y=\"150\"/></coordinates></geometry></feature></cell>\n</world>\n");
        if (ownTiles)
            temp.Bytes($"{root}/12345/mods/{name}/media/texturepacks/{name}.pack", new byte[4]);
        if (build42)
            temp.Bytes($"{root}/12345/mods/{name}/common/media/maps/{name}/51_4.lotheader", "LOTH"u8.ToArray());
        return map;
    }

    [Fact]
    public void FindsBuild41MapsAndNotesOwnTilesAndBuild42Versions()
    {
        using var temp = new TempDir();
        MakeOldMod(temp, "content", "Plain");
        MakeOldMod(temp, "content", "Fancy", ownTiles: true);
        MakeOldMod(temp, "content", "Ported", build42: true);

        var maps = OldMaps.Find(new[] { temp.Combine("content"), temp.Combine("missing") });
        Assert.Equal(new[] { "Fancy Town", "Plain Town", "Ported Town" }, maps.Select(m => m.Title));
        Assert.True(maps[0].HasOwnTiles);
        Assert.False(maps[1].HasOwnTiles);
        Assert.False(maps[1].HasBuild42Version);
        Assert.True(maps[2].HasBuild42Version);
        Assert.Equal(new[] { (43, 3) }, maps[1].Cells);
        Assert.Equal("Someone", maps[1].Author);
    }

    // ---- The whole conversion ----

    private static GameInstall FakeGame(TempDir temp)
    {
        temp.Bytes("game/media/texturepacks/Tiles2x.pack",
            "PZPK"u8.ToArray().Concat(BitConverter.GetBytes(1)).Concat(new byte[8]).ToArray());
        temp.File("game/media/tile_definitions/newtiledefinitions.tiles.txt",
            "tileset\n{\n    file = street_01\n    size = 8,8\n}\ntileset\n{\n    file = vegetation_trees_01\n    size = 8,8\n}\n");
        Directory.CreateDirectory(temp.Combine("game", "media", "maps", "Muldraugh, KY"));
        return GameInstall.TryOpen(temp.Combine("game"))!;
    }

    [Fact]
    public void ConvertsReverseMapperOutputIntoABuild42ProjectAndMod()
    {
        using var temp = new TempDir();
        var game = FakeGame(temp);
        var oldMap = OldMaps.FromFolder(MakeOldMod(temp, "content", "Riverboat"))!;

        // The game's own map: a road in cell 50,4; nothing at all in 51,4.
        var road = new Dictionary<(int, int), string[]>();
        for (var y = 0; y < 64; y++)
            for (var x = 0; x < 256; x++)
                road[(x, y)] = new[] { "street_01_1" };
        WriteLots(Path.Combine(game.MapsPath, "Muldraugh, KY"), 50, 4, road);

        // Tiles folder: the tools have street_01 and walls_01 pictures.
        using (var png = SKImage.FromBitmap(new SKBitmap(1, 1)).Encode())
        {
            temp.Bytes("tiles/2x/Tiles2x.pack/street_01.png", png.ToArray());
            temp.Bytes("tiles/2x/Tiles2x.pack/walls_01.png", png.ToArray());
        }

        // Reverse Mapper's output: 2 x 2 cells at 50,3. Cell 50,4 has the game's road, a
        // building, a tree and an old tile set Build 42 dropped; 50,3 and 51,3 are
        // empty; 51,4 has a shed where the game has nothing.
        var project = temp.Combine("project");
        var floor = Fill(0, 0, 255, 63, 2);
        var walls = Fill(16, 16, 23, 23, 66);
        var extras = new Dictionary<(int, int), int> { [(40, 40)] = 129 + 8, [(17, 17)] = 193 };
        temp.File("project/tmx/50_4.tmx", Tmx(new[] { "street_01", "walls_01", "vegetation_trees_01", "old_stuff_01" },
            ("0_Floor", floor), ("0_Walls", walls), ("0_Furniture", extras)));
        temp.File("project/tmx/51_4.tmx", Tmx(new[] { "walls_01" }, ("0_Walls", Fill(0, 0, 3, 3, 1))));
        temp.File("project/tmx/50_3.tmx", Tmx(new[] { "walls_01" }));
        temp.File("project/Riverboat.pzw", """
            <?xml version="1.0" encoding="UTF-8"?>
            <world version="1.0" width="2" height="2">
            <GenerateLots>
            <exportdir path="lots"/>
            <ZombieSpawnMap path="Map_ZombieSpawnMap.png"/>
            <TileDefFolder path=""/>
            <worldOrigin origin="50,3"/>
            </GenerateLots>
            <cell x="0" y="0" map="tmx/50_3.tmx">
            </cell>
            <cell x="0" y="1" map="tmx/50_4.tmx">
              <object name="" group="SpawnPoint" type="SpawnPoint" x="245" y="154" level="0" width="1" height="1"/>
            </cell>
            <cell x="1" y="0" map="tmx/51_3.tmx">
            </cell>
            <cell x="1" y="1" map="tmx/51_4.tmx">
            </cell>
            </world>
            """);
        using (var zombies = new SKBitmap(30, 30))
        {
            zombies.Erase(new SKColor(200, 0, 0));
            using var data = SKImage.FromBitmap(zombies).Encode();
            temp.Bytes("project/Map_ZombieSpawnMap.png", data.ToArray());
        }

        var options = new ConversionOptions(oldMap, "Riverboat_B42", "Riverboat (Build 42)", project,
            temp.Combine("Workshop"), game, temp.Combine("tiles"));
        Assert.Empty(Build41Converter.Validate(options));
        var result = Build41Converter.Convert(options);

        // Only the building's chunk in 50,4 and the shed in 51,4 are kept.
        Assert.Equal(new[] { (50, 4), (51, 4) }, result.Cells.Select(c => (c.X, c.Y)));
        Assert.Equal(new[] { 2 + 2 * 32 }, result.Cells[0].Chunks.Selected);
        Assert.Equal(new[] { 0 }, result.Cells[1].Chunks.Selected);
        var sidecar = JsonDocument.Parse(File.ReadAllText(temp.Combine("project", "tmx", "50_4.tmx.pzchunks"))).RootElement;
        Assert.True(sidecar.GetProperty("enabled").GetBoolean());
        Assert.Equal(66, sidecar.GetProperty("selected")[0].GetInt32());

        // The dropped tile set is gone; the tree stays, with a blank picture for WorldEd.
        Assert.Equal(new[] { "old_stuff_01" }, result.RemovedTileSets);
        Assert.Equal(1, result.TilesRemovedInKeptArea);
        Assert.DoesNotContain("old_stuff_01", File.ReadAllText(temp.Combine("project", "tmx", "50_4.tmx")));
        Assert.Equal(new[] { "vegetation_trees_01" }, result.BlankPictures);
        Assert.True(File.Exists(temp.Combine("tiles", "2x", TileSetCatalog.BlankFolderName, "vegetation_trees_01.png")));

        // The project is now Build 42 and exports into the mod.
        var pzw = File.ReadAllText(result.ProjectFile);
        Assert.Contains("cellFormat=\"native-256\"", pzw);
        Assert.Contains("<exportdir path=\"../Workshop/Riverboat_B42/Contents/mods/Riverboat_B42/common/media/maps/Riverboat_B42\"/>", pzw);
        Assert.Contains("<ZombieSpawnMap path=\"zombie_spawn_map.png\"/>", pzw);
        Assert.Contains("<TileDefFolder path=\"../game/media/tile_definitions\"/>", pzw);
        Assert.DoesNotContain("tmx/50_3.tmx", pzw);
        Assert.DoesNotContain("tmx/51_3.tmx", pzw);
        Assert.Contains("SpawnPoint", pzw);
        Assert.Equal(new[] { (0, 1), (1, 1) }, Build41Converter.ProjectCells(result.ProjectFile));

        // Zombies: 200 in Build 41 becomes 20, inside the old map's area only.
        using (var zombies = SKBitmap.Decode(temp.Combine("project", "zombie_spawn_map.png")))
        {
            Assert.Equal(64, zombies.Width);
            Assert.Equal(64, zombies.Height);
            Assert.Equal(20, zombies.GetPixel(20, 40).Red); // world 12964,1092: inside the old cell 43,3
            Assert.Equal(0, zombies.GetPixel(5, 40).Red);   // world 12844: west of it
        }
        Assert.Equal(20, result.MaxZombieIntensity);

        // The mod.
        var mapFolder = temp.Combine("Workshop", "Riverboat_B42", "Contents", "mods", "Riverboat_B42", "common", "media", "maps", "Riverboat_B42");
        Assert.Equal(mapFolder, result.MapFolder);
        Assert.Contains("lots=Muldraugh, KY", File.ReadAllText(Path.Combine(mapFolder, "map.info")));
        Assert.Contains("posX = 13050, posY = 1050", File.ReadAllText(Path.Combine(mapFolder, "spawnpoints.lua")));
        Assert.Contains("by Someone", File.ReadAllText(Path.Combine(result.ModFolder, "42", "mod.info")));
        Assert.True(File.Exists(Path.Combine(result.ModFolder, "42", "poster.png")));
        var worldMap = File.ReadAllText(Path.Combine(mapFolder, "worldmap.xml"));
        Assert.Contains("<cell x=\"50\" y=\"4\">", worldMap); // 43*300+150 = 13050 = 50*256+250
        Assert.Contains("<point x=\"250\" y=\"26\" />", worldMap);
        Assert.True(File.Exists(Path.Combine(mapFolder, "worldmap.xml.bin")));
        Assert.False(File.Exists(Path.Combine(mapFolder, "worldmap-forest.xml")));
        Assert.True(File.Exists(temp.Combine("Workshop", "Riverboat_B42", "preview.png")));

        // Converting again replaces the wizard's own mod without complaint.
        Assert.Empty(Build41Converter.Validate(options));
        Build41Converter.Convert(options);
    }

    [Fact]
    public void RefusesMapsWithTheirOwnTilesAndOldGridOutput()
    {
        using var temp = new TempDir();
        var game = FakeGame(temp);
        temp.Bytes("tiles/2x/a.png", new byte[1]);

        var fancy = OldMaps.FromFolder(MakeOldMod(temp, "content", "Fancy", ownTiles: true))!;
        var problems = Build41Converter.Validate(new ConversionOptions(fancy, "Fancy_B42", "Fancy", temp.Combine("none"),
            temp.Combine("Workshop"), game, temp.Combine("tiles")));
        Assert.Contains(problems, p => p.Contains("its own tile pictures"));
        Assert.Contains(problems, p => p.Contains("Run Reverse Mapper first"));

        var plain = OldMaps.FromFolder(MakeOldMod(temp, "content", "Plain"))!;
        temp.File("old300/x.pzw", "<world version=\"1.0\" width=\"1\" height=\"1\">\n<GenerateLots>\n<worldOrigin origin=\"43,3\"/>\n</GenerateLots>\n<cell x=\"0\" y=\"0\" map=\"tmx/43_3.tmx\">\n</cell>\n</world>\n");
        temp.File("old300/tmx/43_3.tmx", "<map version=\"1.0\" orientation=\"levelisometric\" width=\"300\" height=\"300\" tilewidth=\"64\" tileheight=\"32\">\n</map>\n");
        var options = new ConversionOptions(plain, "Plain_B42", "Plain", temp.Combine("old300"), temp.Combine("Workshop"), game, temp.Combine("tiles"));
        Assert.Empty(Build41Converter.Validate(options));
        var error = Assert.Throws<InvalidDataException>(() => Build41Converter.Convert(options));
        Assert.Contains(ReverseMapper.StudioOutputGrid, error.Message);

        // Someone else's mod folder is never replaced.
        Directory.CreateDirectory(temp.Combine("Workshop", "Taken", "Contents", "mods", "Taken"));
        Assert.Contains(Build41Converter.Validate(options with { Id = "Taken" }), p => p.Contains("Choose another folder name"));
    }

    // ---- Mini map ----

    [Fact]
    public void RedrawsTheMiniMapInBuild42Cells()
    {
        using var temp = new TempDir();
        // A square from 250,250 to 350,350 in cell 0,0 crosses the 256 line both ways,
        // with a hole, plus a road across the same line.
        var old = temp.File("old.xml", """
            <world version="1.0">
             <cell x="0" y="0">
              <feature>
               <geometry type="Polygon">
                <coordinates><point x="200" y="200"/><point x="300" y="200"/><point x="300" y="300"/><point x="200" y="300"/></coordinates>
                <coordinates><point x="210" y="210"/><point x="220" y="210"/><point x="220" y="220"/><point x="210" y="220"/></coordinates>
               </geometry>
               <properties><property name="natural" value="forest"/></properties>
              </feature>
              <feature>
               <geometry type="LineString"><coordinates><point x="100" y="10"/><point x="290" y="10"/></coordinates></geometry>
               <properties><property name="highway" value="primary"/></properties>
              </feature>
             </cell>
            </world>
            """);
        var target = temp.Combine("new", "worldmap.xml");

        Assert.Equal(6, OldWorldMap.Convert(old, target));

        var doc = System.Xml.Linq.XDocument.Load(target);
        var cells = doc.Root!.Elements("cell").ToDictionary(
            c => ((int)c.Attribute("x")!, (int)c.Attribute("y")!), c => c.Elements("feature").ToList());
        Assert.Equal(new[] { (0, 0), (1, 0), (0, 1), (1, 1) }, cells.Keys.OrderBy(k => k.Item2).ThenBy(k => k.Item1));

        var first = cells[(0, 0)].Single(f => (string)f.Element("geometry")!.Attribute("type")! == "Polygon");
        Assert.Equal(2, first.Element("geometry")!.Elements("coordinates").Count()); // hole kept
        Assert.Equal("forest", (string)first.Descendants("property").Single().Attribute("value")!);
        var corner = cells[(1, 1)].Single().Descendants("point")
            .Select(p => ((int)p.Attribute("x")!, (int)p.Attribute("y")!)).ToHashSet();
        Assert.Equal(new HashSet<(int, int)> { (0, 0), (44, 0), (44, 44), (0, 44) }, corner);

        // The .bin copy, read the way the game reads it (WorldMapBinary, version 2).
        using (var r = new BinaryReader(File.OpenRead(target + ".bin")))
        {
            Assert.Equal("IGMB"u8.ToArray(), r.ReadBytes(4));
            Assert.Equal(2, r.ReadInt32());
            Assert.Equal(256, r.ReadInt32());
            var (width, height) = (r.ReadInt32(), r.ReadInt32());
            Assert.Equal((2, 2), (width, height));
            var strings = Enumerable.Range(0, r.ReadInt32())
                .Select(_ => System.Text.Encoding.UTF8.GetString(r.ReadBytes(r.ReadInt16()))).ToList();
            var shapes = new List<(int X, int Y, string Type, int Points, string Props)>();
            for (var i = 0; i < width * height; i++)
            {
                var x = r.ReadInt32();
                if (x == -1) continue;
                var y = r.ReadInt32();
                var count = r.ReadInt32();
                for (var f = 0; f < count; f++)
                {
                    var type = strings[r.ReadInt16()];
                    var points = 0;
                    for (int ring = 0, rings = r.ReadByte(); ring < rings; ring++)
                    {
                        int n = r.ReadInt16();
                        points += n;
                        r.ReadBytes(n * 4);
                    }
                    var props = string.Join(",", Enumerable.Range(0, r.ReadByte())
                        .Select(_ => strings[r.ReadInt16()] + "=" + strings[r.ReadInt16()]));
                    shapes.Add((x, y, type, points, props));
                }
            }
            Assert.Equal(r.BaseStream.Length, r.BaseStream.Position);
            Assert.Equal(6, shapes.Count);
            Assert.Contains((1, 1, "Polygon", 4, "natural=forest"), shapes);
            Assert.Contains((1, 0, "LineString", 2, "highway=primary"), shapes);
        }

        var road = cells[(1, 0)].Single(f => (string)f.Element("geometry")!.Attribute("type")! == "LineString");
        Assert.Equal(new[] { 0, 34 }, road.Descendants("point").Select(p => (int)p.Attribute("x")!).OrderBy(x => x));
    }
}
