using System.Text;
using PzMapWizard.Core.Game;
using PzMapWizard.Core.Steam;

namespace PzMapWizard.Core.Tests;

public class GameTests
{
    internal static byte[] PzpkHeader(int version) =>
        Encoding.ASCII.GetBytes("PZPK").Concat(BitConverter.GetBytes(version)).Concat(new byte[8]).ToArray();

    internal static string MakeGame(TempDir temp, string relative, byte[]? tilesPack)
    {
        temp.File($"{relative}/media/newtiledefinitions.tiles", "x");
        Directory.CreateDirectory(temp.Combine(relative.Split('/').Append("media").Append("texturepacks").ToArray()));
        if (tilesPack is not null)
            temp.Bytes($"{relative}/media/texturepacks/Tiles2x.pack", tilesPack);
        return temp.Combine(relative.Split('/'));
    }

    [Fact]
    public void DetectsBuild42FromPzpkPack()
    {
        using var temp = new TempDir();
        var root = MakeGame(temp, "ProjectZomboid", PzpkHeader(1));

        var install = GameInstall.TryOpen(root);

        Assert.NotNull(install);
        Assert.Equal(GameBuild.Build42, install!.Build);
    }

    [Fact]
    public void DetectsLegacyPackAsBuild41()
    {
        using var temp = new TempDir();
        var root = MakeGame(temp, "ProjectZomboid", new byte[] { 0x05, 0, 0, 0, 0x0A, 0, 0, 0, 0 });

        Assert.Equal(GameBuild.Build41, GameInstall.TryOpen(root)!.Build);
    }

    [Fact]
    public void AcceptsMediaFolderAndReportsMissingPack()
    {
        using var temp = new TempDir();
        var root = MakeGame(temp, "ProjectZomboid", tilesPack: null);

        var install = GameInstall.TryOpen(Path.Combine(root, "media"));

        Assert.Equal(root, install!.RootPath);
        Assert.Equal(GameBuild.Unknown, install.Build);
    }

    [Fact]
    public void RejectsFolderThatIsNotTheGame()
    {
        using var temp = new TempDir();
        temp.File("Other/readme.txt");

        Assert.Null(GameInstall.TryOpen(temp.Combine("Other")));
    }

    [Fact]
    public void FindsGameInLibraryThatListsItFirst()
    {
        using var temp = new TempDir();
        MakeGame(temp, "libA/steamapps/common/ProjectZomboid", PzpkHeader(1));
        MakeGame(temp, "libB/steamapps/common/ProjectZomboid", PzpkHeader(1));
        var libraries = new[]
        {
            new SteamLibrary(temp.Combine("libA"), Array.Empty<string>()),
            new SteamLibrary(temp.Combine("libB"), new[] { GameInstall.SteamAppId }),
            new SteamLibrary(temp.Combine("missing"), new[] { GameInstall.SteamAppId }),
        };

        var installs = GameLocator.FindInstalls(libraries);

        Assert.Equal(2, installs.Count);
        Assert.StartsWith(temp.Combine("libB"), installs[0].RootPath);
    }
}
