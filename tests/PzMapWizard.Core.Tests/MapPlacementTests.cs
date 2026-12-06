using PzMapWizard.Core.Projects;
using PzMapWizard.Core.Wizard;

namespace PzMapWizard.Core.Tests;

public class MapPlacementTests
{
    [Theory]
    [InlineData("My Town", "MyTown")]
    [InlineData("test town 2", "TestTown2")]
    [InlineData("2 Fort", "Fort")]
    [InlineData("Café-Ville", "CafeVille")]
    [InlineData("!", "")]
    public void IdFromTitleMakesFolderSafeIds(string title, string expected)
    {
        Assert.Equal(expected, MapPlacement.IdFromTitle(title));
    }

    [Fact]
    public void SuggestOriginSkipsCellsUsedByModMaps()
    {
        using var temp = new TempDir();
        // A mod map that already uses cells 100,0 and 101,0.
        temp.File("mods/Other/media/maps/Other/100_0.lotheader");
        temp.File("mods/Other/media/maps/Other/101_0.lotheader");
        temp.File("mods/Other/media/maps/Other/map.info", "title=Other\nlots=Muldraugh, KY\n");

        var spot = MapPlacement.SuggestOrigin(1, 1, null, new[] { temp.Combine("mods") });
        Assert.Equal(new CellPos(102, 0), spot);
    }

    [Fact]
    public void WizardSettingsRoundTrip()
    {
        using var temp = new TempDir();
        var path = temp.Combine("settings.json");
        Assert.Null(WizardSettings.Load(path).ToolsFolder);
        new WizardSettings { ToolsFolder = "D:/PZ Mapping/PZTools" }.Save(path);
        Assert.Equal("D:/PZ Mapping/PZTools", WizardSettings.Load(path).ToolsFolder);
        File.WriteAllText(path, "{ not json");
        Assert.Null(WizardSettings.Load(path).ToolsFolder);
    }
}
