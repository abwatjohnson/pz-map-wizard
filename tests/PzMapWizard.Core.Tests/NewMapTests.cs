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
