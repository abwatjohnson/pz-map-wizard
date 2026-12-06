using PzMapWizard.Core.Game;
using PzMapWizard.Core.PzTools;

namespace PzMapWizard.Core.Tests;

public class PzToolsTests
{
    [Fact]
    public void IniSetKeepsOtherLinesAndUpdatesInPlace()
    {
        var ini = QtIniFile.Parse("""
            [General]
            SettingsSchema=1

            [Interface]
            Theme=Dark

            [Paths]
            TilesDirectory=C:/old
            """);

        ini.Set("General", "SettingsSchema", "2");
        ini.Set("Paths", "TilesDirectory", "D:/Tiles");
        ini.Set("Paths", "ProjectZomboidDirectory", "C:/Games/ProjectZomboid");

        Assert.Equal("""
            [General]
            SettingsSchema=2

            [Interface]
            Theme=Dark

            [Paths]
            TilesDirectory=D:/Tiles
            ProjectZomboidDirectory=C:/Games/ProjectZomboid

            """.ReplaceLineEndings("\n"), ini.ToText());
    }

    [Fact]
    public void IniAddsMissingSection()
    {
        var ini = QtIniFile.Parse("[Interface]\nTheme=Dark\n");
        ini.Set("Paths", "TilesDirectory", "D:/Tiles");

        Assert.Equal("[Interface]\nTheme=Dark\n\n[Paths]\nTilesDirectory=D:/Tiles\n", ini.ToText());
    }

    [Theory]
    [InlineData("C:/Program Files (x86)/Steam", "C:/Program Files (x86)/Steam")]
    [InlineData("D:/Maps, old", "\"D:/Maps, old\"")]
    [InlineData(@"C:\a", "\"C:\\\\a\"")]
    public void IniQuotesValuesQtWouldSplitOrUnescape(string value, string encoded)
    {
        Assert.Equal(encoded, QtIniFile.EncodeValue(value));
        Assert.Equal(value, QtIniFile.DecodeValue(encoded));
    }

    [Fact]
    public void FindsToolsFromRootOrBinFolder()
    {
        using var temp = new TempDir();
        temp.File("PZTools/bin/TileZed.exe");

        var fromRoot = PzToolsInstall.TryOpen(temp.Combine("PZTools"));
        var fromBin = PzToolsInstall.TryOpen(temp.Combine("PZTools", "bin"));

        Assert.Equal(temp.Combine("PZTools"), fromRoot!.RootPath);
        Assert.Equal(temp.Combine("PZTools"), fromBin!.RootPath);
        Assert.Equal(temp.Combine("PZTools", "settings", "PZTools.ini"), fromRoot.SettingsFilePath);
        Assert.Null(PzToolsInstall.TryOpen(temp.Combine("PZTools", "settings")));
    }

    [Fact]
    public void WritesSharedSettingsFile()
    {
        using var temp = new TempDir();
        temp.File("PZTools/bin/PZWorldEd.exe");
        temp.File("PZTools/settings/PZTools.ini", "[General]\nSettingsSchema=2\n\n[Interface]\nTheme=Dark\n");
        temp.File("Tiles/2x/floors_01.png");
        var gameRoot = GameTests.MakeGame(temp, "ProjectZomboid", GameTests.PzpkHeader(1));
        var tools = PzToolsInstall.TryOpen(temp.Combine("PZTools"))!;
        var game = GameInstall.TryOpen(gameRoot)!;

        PzToolsSettings.Write(tools, TilesDirectory.Normalize(temp.Combine("Tiles", "2x")), game);

        var paths = PzToolsSettings.Read(tools);
        Assert.Equal(PzToolsSettings.ToQtPath(temp.Combine("Tiles")), paths.TilesDirectory);
        Assert.Equal(PzToolsSettings.ToQtPath(temp.Combine("PZTools", "config")), paths.ConfigDirectory);
        Assert.Equal(PzToolsSettings.ToQtPath(gameRoot), paths.GameDirectory);
        var text = File.ReadAllText(tools.SettingsFilePath);
        Assert.Contains("Theme=Dark", text);
        Assert.Contains("[%General]\nSettingsSchema=2", text.ReplaceLineEndings("\n"));
        Assert.Null(QtIniFile.Load(tools.SettingsFilePath).Get("General", "SettingsSchema"));
        Assert.Equal(PzToolsSettings.ToQtPath(temp.Combine("PZTools", "config")), PzToolsSettings.ConfigDirectoryFor(tools));
    }

    [Fact]
    public void TilesDirectoryMatchesToolRules()
    {
        using var temp = new TempDir();
        temp.File("A/2x/sheet.png");
        temp.File("B/Tiles/1x/sheet.png");
        temp.File("C/readme.txt");

        Assert.True(TilesDirectory.IsValid(temp.Combine("A")));
        Assert.Equal(temp.Combine("A"), TilesDirectory.Normalize(temp.Combine("A", "2x")));
        Assert.Equal(temp.Combine("B", "Tiles"), TilesDirectory.Normalize(temp.Combine("B")));
        Assert.False(TilesDirectory.IsValid(temp.Combine("C")));
    }
}

public class ToolLauncherTests
{
    [Fact]
    public void BuildsStartInfoForInstalledProgramsOnly()
    {
        using var temp = new TempDir();
        temp.File("PZTools/bin/PZWorldEd.exe");
        var tools = PzToolsInstall.TryOpen(temp.Combine("PZTools"))!;
        var project = temp.File("maps/My Town/MyTown.pzw", "<world/>");

        var info = ToolLauncher.OpenInWorldEd(tools, project)!;
        Assert.Equal(temp.Combine("PZTools", "bin", "PZWorldEd.exe"), info.FileName);
        Assert.Equal(new[] { PzToolsSettings.ToQtPath(project) }, info.ArgumentList);
        Assert.DoesNotContain('\\', info.ArgumentList[0]);
        Assert.Equal(tools.BinPath, info.WorkingDirectory);

        Assert.Null(ToolLauncher.OpenInTileZed(tools, project));
    }
}
