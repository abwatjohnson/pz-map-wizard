using System.Globalization;
using System.Text;
using System.Xml.Linq;
using PzMapWizard.Core.Projects;
using PzMapWizard.Core.RealPlace;

namespace PzMapWizard.Core.Tests;

public class RealPlaceTests
{
    private static readonly LatLon Centre = new(38.2028, -85.7620);
    private static readonly PlaceArea Area = new(Centre, 1, 1);

    /// <summary>Builds Overpass-style JSON with shapes given in map squares, so tests can say where things land.</summary>
    private sealed class OsmJson
    {
        private readonly List<string> _elements = new();
        private long _id = 1;

        private static string Point(double x, double y)
        {
            var mPerLon = 111_320.0 * Math.Cos(Centre.Lat * Math.PI / 180);
            var lat = Centre.Lat - (y - 128) / 111_320.0;
            var lon = Centre.Lon + (x - 128) / mPerLon;
            return string.Create(CultureInfo.InvariantCulture, $"{{\"lat\":{lat:0.0000000},\"lon\":{lon:0.0000000}}}");
        }

        private static string Tags(params string[] kv)
        {
            var parts = new List<string>();
            for (var i = 0; i < kv.Length; i += 2)
                parts.Add($"\"{kv[i]}\":\"{kv[i + 1]}\"");
            return "{" + string.Join(",", parts) + "}";
        }

        private static string Geometry((double X, double Y)[] pts) => "[" + string.Join(",", pts.Select(p => Point(p.X, p.Y))) + "]";

        public static (double, double)[] Box(double x1, double y1, double x2, double y2) =>
            new[] { (x1, y1), (x2, y1), (x2, y2), (x1, y2), (x1, y1) };

        public OsmJson Way((double, double)[] pts, params string[] tags)
        {
            _elements.Add($"{{\"type\":\"way\",\"id\":{_id++},\"tags\":{Tags(tags)},\"geometry\":{Geometry(pts)}}}");
            return this;
        }

        public OsmJson Node(double x, double y, params string[] tags)
        {
            var p = Point(x, y)[1..^1];
            _elements.Add($"{{\"type\":\"node\",\"id\":{_id++},{p},\"tags\":{Tags(tags)}}}");
            return this;
        }

        public OsmJson Multipolygon(string[] tags, params (string Role, (double, double)[] Pts)[] members)
        {
            var m = string.Join(",", members.Select(x =>
                $"{{\"type\":\"way\",\"ref\":{_id++},\"role\":\"{x.Role}\",\"geometry\":{Geometry(x.Pts)}}}"));
            _elements.Add($"{{\"type\":\"relation\",\"id\":{_id++},\"tags\":{Tags(new[] { "type", "multipolygon" }.Concat(tags).ToArray())},\"members\":[{m}]}}");
            return this;
        }

        public override string ToString() => "{\"version\":0.6,\"elements\":[" + string.Join(",", _elements) + "]}";
    }

    /// <summary>A small made-up town: a main road and a side street, a lake, a wood with a clearing, two houses and a tree.</summary>
    private static string SampleTown() => new OsmJson()
        .Way(new[] { (0.0, 128.0), (256.0, 128.0) }, "highway", "primary", "name", "Main Street")
        .Way(new[] { (100.0, 128.0), (100.0, 250.0) }, "highway", "residential")
        .Way(new[] { (180.0, 0.0), (180.0, 60.0) }, "highway", "track")
        .Way(OsmJson.Box(20, 20, 60, 60), "natural", "water")
        // A wood in two pieces, with a clearing inside.
        .Multipolygon(new[] { "landuse", "forest" },
            ("outer", new[] { (150.0, 160.0), (250.0, 160.0), (250.0, 250.0) }),
            ("outer", new[] { (250.0, 250.0), (150.0, 250.0), (150.0, 160.0) }),
            ("inner", OsmJson.Box(190, 195, 210, 215)))
        .Way(OsmJson.Box(110, 140, 120, 150), "building", "house")
        .Way(OsmJson.Box(110, 100, 122, 112), "building", "yes")
        .Node(70, 200, "natural", "tree")
        .Way(OsmJson.Box(140, 100, 160, 112), "building", "retail", "building:levels", "2")
        .Node(150, 105, "shop", "supermarket", "name", "Kroger")
        // A roundabout is a closed way but still a road, not an area.
        .Way(OsmJson.Box(30, 200, 40, 210), "highway", "residential", "junction", "roundabout")
        .ToString();

    private static PlaceTerrain SampleTerrain() => TerrainBuilder.Build(Area, OverpassJson.Parse(SampleTown()));

    [Theory]
    [InlineData("38.2028, -85.7620", 38.2028, -85.7620)]
    [InlineData("38.2028 -85.7620", 38.2028, -85.7620)]
    [InlineData("https://www.google.com/maps/@38.2028,-85.762,17z", 38.2028, -85.762)]
    [InlineData("https://www.openstreetmap.org/#map=17/38.20280/-85.76200", 38.2028, -85.762)]
    public void ReadsPositionsTheWayPeopleCopyThem(string text, double lat, double lon)
    {
        var p = PlaceArea.ParsePosition(text);
        Assert.NotNull(p);
        Assert.Equal(lat, p!.Value.Lat, 6);
        Assert.Equal(lon, p.Value.Lon, 6);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Louisville")]
    [InlineData("200, 300")]
    public void RejectsTextWithoutAPosition(string text) => Assert.Null(PlaceArea.ParsePosition(text));

    [Fact]
    public void AreaIsCentredAndOneMetrePerSquare()
    {
        var (x, y) = Area.ToSquares(Centre);
        Assert.Equal(128, x, 6);
        Assert.Equal(128, y, 6);

        var (s, w, n, e) = Area.Bounds();
        Assert.Equal(256, (n - s) * 111_320, 1);
        var (west, _) = Area.ToSquares(new LatLon(Centre.Lat, w));
        var (east, _) = Area.ToSquares(new LatLon(Centre.Lat, e));
        Assert.Equal(0, west, 6);
        Assert.Equal(256, east, 6);
    }

    [Fact]
    public void MapPicturesUseTheStandardTileMaths()
    {
        // Zoom 0 is one 256-pixel tile; (0, 0) sits in its middle.
        var (x, y) = WebMercator.ToPixels(new LatLon(0, 0), 0);
        Assert.Equal(128, x, 6);
        Assert.Equal(128, y, 6);

        var back = WebMercator.FromPixels(WebMercator.ToPixels(Centre, 15).X, WebMercator.ToPixels(Centre, 15).Y, 15);
        Assert.Equal(Centre.Lat, back.Lat, 6);
        Assert.Equal(Centre.Lon, back.Lon, 6);

        // A tile at zoom 17 near Louisville is about 0.9 m per pixel.
        Assert.Equal(1 / 0.94, WebMercator.PixelsPerMetre(38.2, 17), 1);
        Assert.Equal("https://tile.openstreetmap.org/14/4285/6301.png", WebMercator.TileUrl(14, 4285, 6301));
    }

    [Fact]
    public void ZoomsSoTheGridFits()
    {
        var z = WebMercator.ZoomToFit(256, 256, 38.2, 700, 400);
        var size = 256 * WebMercator.PixelsPerMetre(38.2, z);
        Assert.InRange(size, 0.3 * 400, 0.6 * 400);
        Assert.True(WebMercator.ZoomToFit(2048, 2048, 38.2, 700, 400) < z);
    }

    [Fact]
    public void ReadsThePlaceSearchAnswer()
    {
        var json = """[{"lat":"38.2542376","lon":"-85.7594070","display_name":"Louisville, Jefferson County, Kentucky, United States"}]""";
        var found = PlaceSearch.ParseResult(json);
        Assert.NotNull(found);
        Assert.Equal(38.2542376, found!.Value.Item1.Lat, 6);
        Assert.StartsWith("Louisville", found.Value.Item2);
        Assert.Null(PlaceSearch.ParseResult("[]"));
    }

    [Fact]
    public async Task TypedPositionsNeedNoSearch()
    {
        var handler = new FakeServers();
        var found = await new PlaceSearch(new HttpClient(handler)).FindAsync("38.2028, -85.7620");
        Assert.Equal(38.2028, found!.Value.Place.Lat, 6);
        Assert.Empty(handler.Asked);
    }

    [Fact]
    public void LimitsTheSize()
    {
        Assert.Empty(new PlaceArea(Centre, 8, 8).Validate());
        Assert.NotEmpty(new PlaceArea(Centre, 9, 1).Validate());
        Assert.NotEmpty(new PlaceArea(new LatLon(89, 0), 1, 1).Validate());
    }

    [Fact]
    public void QueryAsksForTheAreaAndItsGeometry()
    {
        var q = OverpassClient.BuildQuery(Area);
        Assert.Contains("[out:json]", q);
        Assert.Contains("way[\"highway\"](38.20", q);
        Assert.Contains("out geom;", q);
    }

    private sealed class FakeServers : HttpMessageHandler
    {
        public List<string> Asked { get; } = new();
        public Func<string, HttpResponseMessage> Answer { get; init; } = _ => new HttpResponseMessage(System.Net.HttpStatusCode.OK);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked.Add(request.RequestUri!.Host);
            return Task.FromResult(Answer(request.RequestUri.Host));
        }
    }

    [Fact]
    public async Task TriesTheNextServerWhenOneIsBusy()
    {
        var handler = new FakeServers
        {
            Answer = host => host == "busy.example"
                ? new HttpResponseMessage(System.Net.HttpStatusCode.TooManyRequests)
                : new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(SampleTown()) },
        };
        var client = new OverpassClient(new HttpClient(handler), new[] { "https://busy.example/api", "https://ok.example/api" });

        var features = await client.FetchAsync(Area);

        Assert.Equal(new[] { "busy.example", "ok.example" }, handler.Asked);
        Assert.Contains(features, f => f.Has("natural", "water"));
    }

    [Fact]
    public async Task ExplainsWhenNoServerAnswers()
    {
        var handler = new FakeServers { Answer = _ => new HttpResponseMessage(System.Net.HttpStatusCode.GatewayTimeout) };
        var client = new OverpassClient(new HttpClient(handler), new[] { "https://a.example/api" });

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => client.FetchAsync(Area));
        Assert.Contains("Couldn't download the map data from OpenStreetMap", ex.Message);
    }

    [Fact]
    public void JoinsMultipolygonPiecesAndKeepsClosedRoadsAsLines()
    {
        var features = OverpassJson.Parse(SampleTown());

        var wood = Assert.Single(features, f => f.Has("landuse", "forest"));
        Assert.True(wood.IsArea);
        var ring = Assert.Single(wood.Outer);
        Assert.Equal(ring[0], ring[^1]);
        Assert.Single(wood.Inner);

        Assert.False(Assert.Single(features, f => f.Has("junction", "roundabout")).IsArea);
        Assert.True(Assert.Single(features, f => f.Has("natural", "water")).IsArea);
        Assert.Single(features, f => f.Has("natural", "tree"));
    }

    [Fact]
    public void PaintsRoadsWaterWoodsAndBuildings()
    {
        var t = SampleTerrain();

        Assert.Equal(Ground.DarkAsphalt, t.GroundAt(200, 128));   // main road
        Assert.Equal(Ground.DarkAsphalt, t.GroundAt(200, 123));   // 12 m wide
        Assert.Equal(Ground.MediumGrass, t.GroundAt(200, 115));   // beside it
        Assert.Equal(Ground.DarkAsphalt, t.GroundAt(100, 200));   // side street
        Assert.Equal(Ground.GravelDirt, t.GroundAt(180, 30));     // track
        Assert.Equal(Ground.DarkAsphalt, t.GroundAt(30, 205));    // roundabout edge
        Assert.Equal(Ground.MediumGrass, t.GroundAt(35, 205));    // its middle stays grass

        Assert.Equal(Ground.Water, t.GroundAt(40, 40));
        Assert.Equal(Vegetation.None, t.VegetationAt(40, 40));

        Assert.Equal(Ground.DarkGrass, t.GroundAt(160, 240));
        Assert.Equal(Vegetation.DenseTrees, t.VegetationAt(160, 240));
        Assert.Equal(Vegetation.None, t.VegetationAt(200, 205));  // the clearing

        Assert.True(t.IsBuilding(115, 145));
        Assert.Equal(Ground.PavingStone, t.GroundAt(115, 145));
        Assert.False(t.IsBuilding(105, 145));
        Assert.Equal(3, t.BuildingCount);

        Assert.Equal(Vegetation.Trees, t.VegetationAt(70, 200));
    }

    [Fact]
    public void KeepsBuildingOutlinesForPzagent()
    {
        var t = SampleTerrain();

        var house = Assert.Single(t.Buildings, b => b.OsmBuilding == "house");
        Assert.Equal((110, 140, 10, 10), (house.X, house.Y, house.Width, house.Height));
        Assert.Equal("house", house.Kind);
        Assert.Equal(1.0, house.Fill);

        // The shop point inside the outline says it's a supermarket; its levels give storeys.
        var shop = Assert.Single(t.Buildings, b => b.OsmBuilding == "retail");
        Assert.Equal("grocery", shop.Kind);
        Assert.Equal(2, shop.Storeys);
        Assert.Equal("Kroger", shop.Name);

        Assert.Null(Assert.Single(t.Buildings, b => b.OsmBuilding == "yes").Kind);

        using var temp = new TempDir();
        var path = temp.Combine("Town_footprints.json");
        PlaceFootprints.Write(t, path);
        using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
        Assert.Equal(256, doc.RootElement.GetProperty("cell_size").GetInt32());
        var fps = doc.RootElement.GetProperty("footprints").EnumerateArray().ToList();
        Assert.Equal(3, fps.Count);
        Assert.Contains(fps, f => f.GetProperty("x").GetInt32() == 110 && f.GetProperty("kind").GetString() == "house");
    }

    [Fact]
    public void StartsOnTheRoadNearestTheMiddle()
    {
        var t = SampleTerrain();
        var (x, y) = t.FindStart();
        Assert.Equal(Ground.DarkAsphalt, t.GroundAt(x, y));
        Assert.InRange(Math.Abs(x - 128) + Math.Abs(y - 128), 0, 8);
    }

    [Fact]
    public void MoreZombiesAmongBuildingsAndNoneOnWater()
    {
        var t = SampleTerrain();
        var z = t.ZombieMap();
        Assert.Equal(32 * 32, z.Length);
        Assert.All(z, v => Assert.InRange(v, (byte)0, (byte)10));

        byte At(int x, int y) => z[x / 8 + y / 8 * 32];
        Assert.Equal(0, At(36, 36));                  // middle of the lake
        Assert.True(At(115, 145) > At(230, 30));      // houses vs. empty field
        Assert.True(At(230, 30) >= 1);
    }

    [Fact]
    public void CreatesAProjectReadyForBmpToTmx()
    {
        using var temp = new TempDir();
        var terrain = SampleTerrain();
        var o = new NewMapOptions("RealTown", "Real Town", new CellPos(100, 100), 1, 1,
            temp.Combine("projects", "RealTown"), temp.Combine("Zomboid", "Workshop"), RealPlace: terrain);
        Assert.Empty(NewMapCreator.Validate(o));

        var result = NewMapCreator.Create(o);

        // The two pictures BMP To TMX reads, one pixel per square, and a preview.
        var bmp = Path.Combine(o.ProjectFolder, "RealTown.bmp");
        var veg = Path.Combine(o.ProjectFolder, "RealTown_veg.bmp");
        Assert.True(File.Exists(veg));
        Assert.True(File.Exists(Path.Combine(o.ProjectFolder, "RealTown_footprints.json")));
        Assert.True(File.Exists(Path.Combine(o.ProjectFolder, NewMapCreator.RealPlacePreviewFileName)));
        var bytes = File.ReadAllBytes(bmp);
        Assert.Equal((byte)'B', bytes[0]);
        Assert.Equal(256, BitConverter.ToInt32(bytes, 18));
        Assert.Equal(256, BitConverter.ToInt32(bytes, 22));
        Assert.Equal(24, BitConverter.ToInt16(bytes, 28));
        Assert.Equal(TerrainColours.Of(Ground.Water), BmpPixel(bytes, 40, 40));
        Assert.Equal(TerrainColours.Of(Ground.DarkAsphalt), BmpPixel(bytes, 200, 128));
        Assert.Equal(TerrainColours.Of(Vegetation.DenseTrees), BmpPixel(File.ReadAllBytes(veg), 160, 240));

        // No grass cell maps: BMP To TMX makes them and assigns them to the cells.
        Assert.False(Directory.EnumerateFiles(o.ProjectFolder, "*.tmx", SearchOption.AllDirectories).Any());
        var world = XDocument.Load(result.ProjectFile).Root!;
        var b = Assert.Single(world.Elements("bmp"));
        Assert.Equal("RealTown.bmp", b.Attribute("path")!.Value);
        Assert.Equal("1", b.Attribute("width")!.Value);
        var settings = world.Element("BMPToTMX")!;
        Assert.Equal("tmx", settings.Element("tmxexportdir")!.Attribute("path")!.Value);
        Assert.Equal("true", settings.Element("assign-maps-to-world")!.Attribute("checked")!.Value);
        Assert.Equal("tmx/RealTown_100_100.tmx", NewMapCreator.CellMapRelativePath(o, 0, 0));

        // The spawn point is on the road, in both the game's file and WorldEd's.
        var (sx, sy) = terrain.FindStart();
        Assert.Equal(new CellPos(100 * 256 + sx, 100 * 256 + sy), result.FirstSpawn);
        var spawn = world.Descendants("object").Single();
        Assert.Equal(sx.ToString(CultureInfo.InvariantCulture), spawn.Attribute("x")!.Value);

        // OpenStreetMap's licence asks for credit.
        var modInfo = File.ReadAllText(Path.Combine(result.ModFolder, "42", "mod.info"));
        Assert.Contains("(c) OpenStreetMap contributors", modInfo);
        Assert.True(modInfo.All(c => c < 128), "mod.info stays plain ASCII");
        var steps = File.ReadAllText(Path.Combine(o.ProjectFolder, "NEXT-STEPS.txt"));
        Assert.Contains("BMP To TMX", steps);
        Assert.Contains("OpenStreetMap", steps);
    }

    [Fact]
    public void RealPlaceSizeMustMatchTheMap()
    {
        using var temp = new TempDir();
        var o = new NewMapOptions("RealTown", "Real Town", new CellPos(100, 100), 2, 1,
            temp.Combine("p"), temp.Combine("w"), RealPlace: SampleTerrain());
        Assert.NotEmpty(NewMapCreator.Validate(o));
    }

    private static (byte, byte, byte) BmpPixel(byte[] bmp, int x, int y)
    {
        var width = BitConverter.ToInt32(bmp, 18);
        var height = BitConverter.ToInt32(bmp, 22);
        var stride = (width * 3 + 3) & ~3;
        var o = BitConverter.ToInt32(bmp, 10) + (height - 1 - y) * stride + x * 3;
        return (bmp[o + 2], bmp[o + 1], bmp[o]);
    }
}
