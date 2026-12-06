using System.Xml.Linq;
using PzMapWizard.Core.Projects;

namespace PzMapWizard.Core.Tests;

public class NewMapTests
{
    private static NewMapOptions Options(TempDir temp, string id = "MyTown", int x = 100, int y = 100, int w = 2, int h = 1) =>
        new(id, "My Town", new CellPos(x, y), w, h, temp.Combine("projects", id), temp.Combine("Zomboid", "Workshop"));

    [Fact]
    public void CreatesWiredProjectAndBuild42ModFolder()
    {
        using var temp = new TempDir();
        var o = Options(temp);

        var result = NewMapCreator.Create(o);

        var mod = temp.Combine("Zomboid", "Workshop", "MyTown", "Contents", "mods", "MyTown");
        var map = Path.Combine(mod, "common", "media", "maps", "MyTown");
        Assert.Equal(mod, result.ModFolder);
        Assert.Equal(map, result.MapFolder);
        Assert.True(File.Exists(Path.Combine(mod, "42", "mod.info")));
        Assert.True(File.Exists(Path.Combine(mod, "42", "poster.png")));
        Assert.True(File.Exists(Path.Combine(map, "thumb.png")));
        Assert.True(File.Exists(temp.Combine("Zomboid", "Workshop", "MyTown", "preview.png")));
        Assert.Contains("lots=Muldraugh, KY", File.ReadAllText(Path.Combine(map, "map.info")));
        Assert.Contains("id=MyTown", File.ReadAllText(Path.Combine(mod, "42", "mod.info")));

        // Generate Lots writes into the mod's map folder at the chosen origin.
        var world = XDocument.Load(result.ProjectFile).Root!;
        Assert.Equal("native-256", world.Attribute("cellFormat")!.Value);
        Assert.Equal("2", world.Attribute("width")!.Value);
        var lots = world.Element("GenerateLots")!;
        var exportDir = Path.GetFullPath(Path.Combine(o.ProjectFolder, lots.Element("exportdir")!.Attribute("path")!.Value));
        Assert.Equal(map, exportDir);
        Assert.Equal("100,100", lots.Element("worldOrigin")!.Attribute("origin")!.Value);
    }

    [Fact]
    public void SpawnPointUsesAbsolutePositionInTheFirstCell()
    {
        using var temp = new TempDir();
        var result = NewMapCreator.Create(Options(temp, x: 17, y: 54));

        Assert.Equal(new CellPos(17 * 256 + 128, 54 * 256 + 128), result.FirstSpawn);
        var lua = File.ReadAllText(Path.Combine(result.MapFolder, "spawnpoints.lua"));
        Assert.Contains("posX = 4480, posY = 13952, posZ = 0", lua);
        Assert.DoesNotContain("worldX", lua);
    }

    [Theory]
    [InlineData("1bad")]
    [InlineData("has space")]
    [InlineData("x")]
    [InlineData("../escape")]
    public void RejectsUnsafeIds(string id)
    {
        using var temp = new TempDir();
        Assert.NotEmpty(NewMapCreator.Validate(Options(temp, id: id)));
    }

    [Fact]
    public void RefusesToOverwriteAnExistingMap()
    {
        using var temp = new TempDir();
        NewMapCreator.Create(Options(temp));

        Assert.Equal(2, NewMapCreator.Validate(Options(temp)).Count);
        Assert.Throws<ArgumentException>(() => NewMapCreator.Create(Options(temp)));
    }

    [Fact]
    public void FindsClashesWithVanillaAndModMaps()
    {
        using var temp = new TempDir();
        var root = GameTests.MakeGame(temp, "ProjectZomboid", GameTests.PzpkHeader(1));
        temp.File("ProjectZomboid/media/maps/Muldraugh, KY/70_40.lotheader");
        temp.File("ProjectZomboid/media/maps/Muldraugh, KY/71_40.lotheader");
        temp.File("Workshop/Other/Contents/mods/Other/common/media/maps/OtherMap/72_40.lotheader");
        temp.File("Workshop/Other/Contents/mods/Other/common/media/maps/OtherMap/notalot.txt");
        var game = PzMapWizard.Core.Game.GameInstall.TryOpen(root);

        var clashes = CellClashCheck.Find(
            MapCells.Footprint(new CellPos(70, 39), 3, 2), game, new[] { temp.Combine("Workshop") });

        Assert.Equal(2, clashes.Count);
        Assert.Equal(new[] { new CellPos(70, 40), new CellPos(71, 40) }, clashes[0].Cells);
        Assert.Equal("OtherMap", clashes[1].MapName);
        Assert.Empty(CellClashCheck.Find(MapCells.Footprint(new CellPos(0, 0), 1, 1), game, new[] { temp.Combine("Workshop") }));
    }
}

public class GrassCellMapTests
{
    [Fact]
    public void EveryCellGetsAGrassMapThatTheProjectPointsTo()
    {
        using var temp = new TempDir();
        var o = new NewMapOptions("MyTown", "My Town", new CellPos(100, 100), 2, 2,
            temp.Combine("projects", "MyTown"), temp.Combine("Workshop"));

        var result = NewMapCreator.Create(o);

        var world = System.Xml.Linq.XDocument.Load(result.ProjectFile).Root!;
        var cells = world.Elements("cell").ToList();
        Assert.Equal(4, cells.Count);
        foreach (var cell in cells)
        {
            var mapPath = Path.Combine(o.ProjectFolder, cell.Attribute("map")!.Value);
            Assert.True(File.Exists(mapPath), mapPath);
        }
        Assert.Single(world.Descendants("object"));
    }

    [Fact]
    public void GrassMapIsAFullCellOfMediumGrass()
    {
        var tmx = System.Xml.Linq.XDocument.Parse(GrassCellMap.Build(seed: 7)).Root!;
        Assert.Equal("levelisometric", tmx.Attribute("orientation")!.Value);
        Assert.Equal("256", tmx.Attribute("width")!.Value);
        Assert.Equal("blends_natural_01", tmx.Element("tileset")!.Attribute("name")!.Value);

        var data = tmx.Element("layer")!.Element("data")!;
        Assert.Equal("zlib", data.Attribute("compression")!.Value);
        using var input = new MemoryStream(Convert.FromBase64String(data.Value));
        using var zlib = new System.IO.Compression.ZLibStream(input, System.IO.Compression.CompressionMode.Decompress);
        using var raw = new MemoryStream();
        zlib.CopyTo(raw);
        var bytes = raw.ToArray();

        Assert.Equal(256 * 256 * 4, bytes.Length);
        var gids = Enumerable.Range(0, 256 * 256).Select(i => BitConverter.ToUInt32(bytes, i * 4)).ToHashSet();
        Assert.Subset(new HashSet<uint> { 33, 38, 39, 40 }, gids);
        Assert.Equal(GrassCellMap.Build(7), GrassCellMap.Build(7));
    }
}

public class ZombieSpawnMapTests
{
    [Fact]
    public void ProjectGetsAZombieSpawnPictureCoveringEveryCell()
    {
        using var temp = new TempDir();
        var o = new NewMapOptions("MyTown", "My Town", new CellPos(100, 100), 3, 2,
            temp.Combine("projects", "MyTown"), temp.Combine("Workshop"));

        var result = NewMapCreator.Create(o);

        var world = System.Xml.Linq.XDocument.Load(result.ProjectFile).Root!;
        var path = world.Element("GenerateLots")!.Element("ZombieSpawnMap")!.Attribute("path")!.Value;
        using var picture = SkiaSharp.SKBitmap.Decode(Path.Combine(o.ProjectFolder, path));
        Assert.Equal(3 * 32, picture.Width);
        Assert.Equal(2 * 32, picture.Height);
        Assert.Equal(NewMapCreator.DefaultZombieIntensity, picture.GetPixel(95, 63).Red);
    }
}
