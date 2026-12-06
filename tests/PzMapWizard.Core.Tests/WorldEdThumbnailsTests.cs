using PzMapWizard.Core.PzTools;

namespace PzMapWizard.Core.Tests;

public class WorldEdThumbnailsTests
{
    [Fact]
    public void CreatesFileWithVersionAndBlock()
    {
        var text = WorldEdThumbnails.Update("", "C:/Maps/Town/Town.pzw", new[] { (0, 0), (1, 0) });
        Assert.Equal("""
            version = 1
            world
            {
                file = C:/Maps/Town/Town.pzw
                visibleCells = 0,0 1,0
            }

            """.ReplaceLineEndings("\n"), text);
    }

    [Fact]
    public void KeepsOtherWorldsAndMergesCells()
    {
        var input = """
            version = 1
            world
            {
                file = C:/pz/Other.pzw
                visibleCells = 5,5
            }
            world
            {
                file = c:/maps/town/Town.pzw
                visibleCells = 2,2
            }

            """.ReplaceLineEndings("\n");
        var text = WorldEdThumbnails.Update(input, "C:/Maps/Town/Town.pzw", new[] { (0, 0), (2, 2) });
        Assert.Equal("""
            version = 1
            world
            {
                file = C:/pz/Other.pzw
                visibleCells = 5,5
            }
            world
            {
                file = c:/maps/town/Town.pzw
                visibleCells = 2,2 0,0
            }

            """.ReplaceLineEndings("\n"), text);
    }

    [Fact]
    public void ShowWritesIntoConfigFolder()
    {
        using var dir = new TempDir();
        var project = Path.Combine(dir.Path, "Town", "Town.pzw");
        WorldEdThumbnails.Show(dir.Path, project, new[] { (0, 0) });
        var text = File.ReadAllText(Path.Combine(dir.Path, "thumbnails.txt"));
        Assert.Contains($"file = {PzToolsSettings.ToQtPath(project)}", text);
        Assert.Contains("visibleCells = 0,0", text);
    }
}
