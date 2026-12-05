using PzMapWizard.Core.Game;
using PzMapWizard.Core.Steam;

namespace PzMapWizard.Core.Tests;

public class SteamLibrariesTests
{
    private const string CurrentFormat = """
        "libraryfolders"
        {
            "0"
            {
                "path"      "C:\\Program Files (x86)\\Steam"
                "label"     ""
                "apps"
                {
                    "228980"    "123"
                }
            }
            "1"
            {
                "path"      "D:\\SteamLibrary"
                "apps"
                {
                    "108600"    "5000000000"
                }
            }
        }
        """;

    [Fact]
    public void ReadsCurrentLibraryFoldersFormat()
    {
        var libraries = SteamLibraries.ParseLibraryFolders(CurrentFormat);

        Assert.Equal(2, libraries.Count);
        Assert.Equal(@"D:\SteamLibrary", libraries[1].Path);
        Assert.True(libraries[1].ListsApp(GameInstall.SteamAppId));
        Assert.False(libraries[0].ListsApp(GameInstall.SteamAppId));
    }

    [Fact]
    public void ReadsOldLibraryFoldersFormat()
    {
        var libraries = SteamLibraries.ParseLibraryFolders("""
            "LibraryFolders"
            {
                "TimeNextStatsReport"   "1234"
                "ContentStatsID"        "-1"
                "1"     "E:\\Games\\Steam"
            }
            """);

        var library = Assert.Single(libraries);
        Assert.Equal(@"E:\Games\Steam", library.Path);
    }

    [Fact]
    public void AddsSteamRootWhenNotListed()
    {
        var libraries = SteamLibraries.ParseLibraryFolders(
            "\"libraryfolders\" { \"1\" { \"path\" \"D:\\\\Lib\" } }", steamRoot: @"C:\Steam");

        Assert.Equal(@"C:\Steam", libraries[0].Path);
        Assert.Equal(@"D:\Lib", libraries[1].Path);
    }

    [Fact]
    public void ReadsLibrariesFromDisk()
    {
        using var temp = new TempDir();
        var lib = temp.Combine("lib2").Replace(@"\", @"\\");
        temp.File("steam/steamapps/libraryfolders.vdf",
            $"\"libraryfolders\" {{ \"0\" {{ \"path\" \"{lib}\" \"apps\" {{ \"108600\" \"1\" }} }} }}");

        var libraries = SteamLibraries.ReadLibraries(temp.Combine("steam"));

        Assert.Contains(libraries, l => l.ListsApp("108600") && l.Path == temp.Combine("lib2"));
    }
}
