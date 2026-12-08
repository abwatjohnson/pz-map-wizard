using PzMapWizard.Core.Wizard;

namespace PzMapWizard.Core.Tests;

public class UpdateCheckTests
{
    private static string Release(string tag, bool prerelease = false, bool draft = false, string? url = null) =>
        $$"""{ "tag_name": "{{tag}}", "prerelease": {{(prerelease ? "true" : "false")}}, "draft": {{(draft ? "true" : "false")}}, "html_url": "{{url ?? $"https://github.com/{UpdateCheck.Repository}/releases/tag/{tag}"}}" }""";

    [Fact]
    public void NewerReleaseIsOffered()
    {
        var update = UpdateCheck.Newer(new Version(1, 0, 0), Release("v1.1.0"));
        Assert.NotNull(update);
        Assert.Equal(new Version(1, 1, 0), update!.Latest);
        Assert.EndsWith("/releases/tag/v1.1.0", update.Url);
    }

    [Theory]
    [InlineData("v1.0.0")]
    [InlineData("v0.9.5")]
    [InlineData("1.0")]
    public void SameOrOlderReleaseIsNotOffered(string tag) =>
        Assert.Null(UpdateCheck.Newer(new Version(1, 0, 0), Release(tag)));

    [Fact]
    public void FourPartAssemblyVersionCountsAsThreeParts() =>
        Assert.Null(UpdateCheck.Newer(new Version(1, 0, 0, 0), Release("v1.0.0")));

    [Fact]
    public void PreReleasesDraftsAndOddTagsAreIgnored()
    {
        var current = new Version(1, 0, 0);
        Assert.Null(UpdateCheck.Newer(current, Release("v2.0.0", prerelease: true)));
        Assert.Null(UpdateCheck.Newer(current, Release("v2.0.0", draft: true)));
        Assert.Null(UpdateCheck.Newer(current, Release("latest")));
        Assert.Null(UpdateCheck.Newer(current, Release("v2.0.0-beta")));
        Assert.Null(UpdateCheck.Newer(current, "[]"));
        Assert.Null(UpdateCheck.Newer(current, "{}"));
    }

    [Fact]
    public void LinksOutsideTheRepositoryAreReplaced()
    {
        var update = UpdateCheck.Newer(new Version(1, 0, 0), Release("v1.2.0", url: "https://example.com/evil"));
        Assert.Equal(UpdateCheck.ReleasesPage, update!.Url);
    }

    [Theory]
    [InlineData("v1.2.3", "1.2.3")]
    [InlineData("V2.0", "2.0.0")]
    [InlineData(" 1.4.0 ", "1.4.0")]
    public void TagsParse(string tag, string expected) =>
        Assert.Equal(Version.Parse(expected), UpdateCheck.ParseTag(tag));

    [Fact]
    public void RunningVersionComesFromTheBuild() =>
        Assert.Equal(3, UpdateCheck.CurrentVersionText.Split('.').Length);

    [Fact]
    public void UpdateSettingsAreRemembered()
    {
        using var dir = new TempDir();
        var path = Path.Combine(dir.Path, "settings.json");
        Assert.True(WizardSettings.Load(path).CheckForUpdates);
        new WizardSettings { CheckForUpdates = false, SkippedVersion = "1.1.0" }.Save(path);
        var loaded = WizardSettings.Load(path);
        Assert.False(loaded.CheckForUpdates);
        Assert.Equal("1.1.0", loaded.SkippedVersion);
    }
}
