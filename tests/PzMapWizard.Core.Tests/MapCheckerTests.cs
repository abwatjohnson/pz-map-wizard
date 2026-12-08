using PzMapWizard.Core.Game;
using PzMapWizard.Core.Projects;

namespace PzMapWizard.Core.Tests;

public class MapCheckerTests
{
    private static NewMapResult MakeMap(TempDir temp, byte zombies)
    {
        var o = new NewMapOptions("MyTown", "My Town", new CellPos(100, 100), 1, 1,
            temp.Combine("projects", "MyTown"), temp.Combine("Workshop"));
        var result = NewMapCreator.Create(o);
        // Stand in for WorldEd's Generate Lots output.
        var header = new byte[100 + MapChecker.ZombieBytesPerCell];
        Array.Fill(header, zombies, 100, MapChecker.ZombieBytesPerCell);
        File.WriteAllBytes(Path.Combine(result.MapFolder, "100_100.lotheader"), header);
        File.WriteAllBytes(Path.Combine(result.MapFolder, "world_100_100.lotpack"), new byte[8]);
        File.WriteAllBytes(Path.Combine(result.MapFolder, "chunkdata_100_100.bin"), new byte[8]);
        return result;
    }

    private static IReadOnlyList<MapFinding> Check(TempDir temp, string? folder = null, params string[] modRoots) =>
        MapChecker.Check(folder ?? temp.Combine("Workshop", "MyTown"), null, modRoots);

    [Fact]
    public void FreshMapAfterGenerateLotsHasNoProblems()
    {
        using var temp = new TempDir();
        MakeMap(temp, 3);
        var findings = Check(temp);
        Assert.DoesNotContain(findings, f => f.Level != FindingLevel.Ok);
        Assert.Contains(findings, f => f.Message.Contains("spawn point is inside"));
    }

    [Fact]
    public void AcceptsTheModFolderToo()
    {
        using var temp = new TempDir();
        var result = MakeMap(temp, 3);
        var findings = Check(temp, result.ModFolder);
        Assert.DoesNotContain(findings, f => f.Level != FindingLevel.Ok);
        Assert.Contains(findings, f => f.Message.Contains("preview picture"));
    }

    [Fact]
    public void FlagsZombieAmountThatReadsAsNone()
    {
        using var temp = new TempDir();
        MakeMap(temp, 128);
        Assert.Contains(Check(temp), f => f.Level == FindingLevel.Problem && f.Message.Contains("128 or more"));
    }

    [Fact]
    public void FlagsMissingGenerateLots()
    {
        using var temp = new TempDir();
        var o = new NewMapOptions("MyTown", "My Town", new CellPos(100, 100), 1, 1,
            temp.Combine("projects", "MyTown"), temp.Combine("Workshop"));
        NewMapCreator.Create(o);
        Assert.Contains(Check(temp), f => f.Level == FindingLevel.Problem && f.Message.Contains("Generate Lots"));
    }

    [Fact]
    public void FlagsSpawnOutsideAndCellClashes()
    {
        using var temp = new TempDir();
        var result = MakeMap(temp, 3);
        File.WriteAllText(Path.Combine(result.MapFolder, "spawnpoints.lua"),
            "function SpawnPoints() return { unemployed = { { worldX = 1, worldY = 1, posX = 10, posY = 10 } } } end");
        temp.File("mods/Other/common/media/maps/Other/100_100.lotheader");

        var findings = Check(temp, null, temp.Combine("mods"));
        Assert.Contains(findings, f => f.Level == FindingLevel.Problem && f.Message.Contains("outside this map"));
        Assert.Contains(findings, f => f.Level == FindingLevel.Warning && f.Message.Contains("worldX"));
        Assert.Contains(findings, f => f.Level == FindingLevel.Problem && f.Message.Contains("also used by Other"));
    }

    [Fact]
    public void IgnoresOtherCopiesOfTheSameMap()
    {
        using var temp = new TempDir();
        MakeMap(temp, 3);
        temp.File("mods/MyTown/common/media/maps/MyTown/100_100.lotheader");
        Assert.DoesNotContain(Check(temp, null, temp.Combine("mods")), f => f.Message.Contains("also used by"));
    }

    [Fact]
    public void FlagsOversizedPreview()
    {
        using var temp = new TempDir();
        MakeMap(temp, 3);
        File.WriteAllBytes(temp.Combine("Workshop", "MyTown", "preview.png"), new byte[WorkshopPrep.MaxPreviewBytes + 1]);
        Assert.Contains(Check(temp), f => f.Level == FindingLevel.Problem && f.Message.Contains("1000 KB"));
    }

    [Fact]
    public void RejectsFoldersThatAreNotMods()
    {
        using var temp = new TempDir();
        temp.File("random/readme.txt");
        Assert.Contains(Check(temp, temp.Combine("random")), f => f.Level == FindingLevel.Problem);
    }

    [Fact]
    public void ConvertedMapMayShareCellsWithTheGameAndItsOriginal()
    {
        using var temp = new TempDir();
        var game = GameInstall.TryOpen(GameTests.MakeGame(temp, "ProjectZomboid", GameTests.PzpkHeader(1)))!;
        temp.File("ProjectZomboid/media/maps/Muldraugh, KY/100_100.lotheader");
        var original = temp.Combine("subscribed", "123", "mods", "LT", "media", "maps", "li_township");
        temp.File("subscribed/123/mods/LT/mod.info", "name=LT\nid=LT\n");
        temp.File("subscribed/123/mods/LT/media/maps/li_township/100_100.lotheader");
        var result = MakeMap(temp, 3);
        File.WriteAllText(temp.Combine("Workshop", "MyTown", "pzmw-converted.txt"),
            $"Converted from the Build 41 map in {original} by PZ Map Wizard.\n");

        var findings = MapChecker.Check(temp.Combine("Workshop", "MyTown"), game, new[] { temp.Combine("subscribed") });

        Assert.DoesNotContain(findings, f => f.Level == FindingLevel.Problem);
        Assert.Contains(findings, f => f.Level == FindingLevel.Ok && f.Message.Contains("game's own map"));
        Assert.Contains(findings, f => f.Level == FindingLevel.Warning && f.Message.Contains("original Build 41 map, li_township"));
    }

    [Fact]
    public void NewMapOnTheGamesCellsIsStillAProblem()
    {
        using var temp = new TempDir();
        var game = GameInstall.TryOpen(GameTests.MakeGame(temp, "ProjectZomboid", GameTests.PzpkHeader(1)))!;
        temp.File("ProjectZomboid/media/maps/Muldraugh, KY/100_100.lotheader");
        MakeMap(temp, 3);
        var findings = MapChecker.Check(temp.Combine("Workshop", "MyTown"), game, Array.Empty<string>());
        Assert.Contains(findings, f => f.Level == FindingLevel.Problem && f.Message.Contains("Muldraugh"));
    }
}
