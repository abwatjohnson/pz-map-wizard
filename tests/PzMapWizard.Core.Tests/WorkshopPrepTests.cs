using PzMapWizard.Core.Projects;
using SkiaSharp;

namespace PzMapWizard.Core.Tests;

public class WorkshopPrepTests
{
    private static NewMapResult MakeMap(TempDir temp, string workshop)
    {
        var o = new NewMapOptions("MyTown", "My Town", new CellPos(100, 100), 1, 1,
            temp.Combine("projects", "MyTown"), workshop, "A small town.");
        return NewMapCreator.Create(o);
    }

    private static void Png(string path, int width, int height, SKColor colour)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(colour);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var data = SKImage.FromBitmap(bitmap).Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(path, data.ToArray());
    }

    private static (int W, int H) Size(string path)
    {
        using var codec = SKCodec.Create(path);
        return (codec.Info.Width, codec.Info.Height);
    }

    [Fact]
    public void NewMapInWorkshopFolderOnlyNeedsWorkshopTxt()
    {
        using var temp = new TempDir();
        var workshop = temp.Combine("Workshop");
        MakeMap(temp, workshop);

        var plan = WorkshopPrep.Plan(Path.Combine(workshop, "MyTown"), workshop);

        Assert.True(plan.InWorkshopFolder);
        Assert.False(plan.HasBlockingProblems);
        Assert.Equal(new[] { WorkshopFix.WriteWorkshopTxt }, plan.Fixes);
        Assert.Contains(plan.Findings, f => f.Level == FindingLevel.Warning && f.Message.Contains("placeholder"));

        WorkshopPrep.Apply(plan);
        var txt = WorkshopPrep.ReadWorkshopTxt(Path.Combine(workshop, "MyTown", "workshop.txt"))!;
        Assert.Equal("My Town", txt.Title);
        Assert.Equal(new[] { "Build 42", "Map" }, txt.Tags);
        Assert.Null(txt.Id);
        Assert.Contains("description=A small town.", File.ReadAllText(Path.Combine(workshop, "MyTown", "workshop.txt")));
    }

    [Fact]
    public void ModOutsideWorkshopIsCopiedInTheGamesLayout()
    {
        using var temp = new TempDir();
        var mod = temp.Combine("elsewhere", "Riverboat");
        temp.File("elsewhere/Riverboat/42/mod.info", "name=Riverboat\nid=Riverboat\nposter=poster.png\n");
        Png(temp.Combine("elsewhere", "Riverboat", "42", "poster.png"), 512, 400, SKColors.SteelBlue);
        temp.File("elsewhere/Riverboat/common/media/maps/Riverboat/map.info", "title=Riverboat\n");
        temp.File("elsewhere/Riverboat/common/media/maps/Riverboat/50_4.lotheader", "x");
        temp.File("elsewhere/Riverboat/common/media/maps/Riverboat/50_4.tmx", "source");
        temp.File("elsewhere/Riverboat/common/media/maps/Riverboat/.pzeditor/50_4.png", "thumb");
        temp.File("elsewhere/Riverboat/common/tools/helper.exe", "MZ");
        var workshop = temp.Combine("Workshop");

        var plan = WorkshopPrep.Plan(mod, workshop);
        Assert.False(plan.HasBlockingProblems);
        Assert.Equal(new[] { WorkshopFix.CopyToWorkshop, WorkshopFix.MakePreview, WorkshopFix.WriteWorkshopTxt }, plan.Fixes);
        Assert.Equal(3, plan.SkippedFiles.Count);

        var item = WorkshopPrep.Apply(plan);
        Assert.Equal(Path.Combine(workshop, "Riverboat"), item);
        var copied = Path.Combine(item, "Contents", "mods", "Riverboat");
        Assert.True(File.Exists(Path.Combine(copied, "42", "mod.info")));
        Assert.True(File.Exists(Path.Combine(copied, "common", "media", "maps", "Riverboat", "50_4.lotheader")));
        Assert.False(File.Exists(Path.Combine(copied, "common", "media", "maps", "Riverboat", "50_4.tmx")));
        Assert.False(Directory.Exists(Path.Combine(copied, "common", "media", "maps", "Riverboat", ".pzeditor")));
        Assert.False(File.Exists(Path.Combine(copied, "common", "tools", "helper.exe")));
        Assert.Equal((256, 256), Size(Path.Combine(item, "preview.png")));
        Assert.Equal(WorkshopPrep.PreviewState.Fine, WorkshopPrep.CheckPreview(Path.Combine(item, "preview.png")));

        // Checking the copy finds nothing left to do, and the original is untouched.
        var again = WorkshopPrep.Plan(item, workshop);
        Assert.Empty(again.Fixes);
        Assert.False(again.HasBlockingProblems);
        Assert.True(File.Exists(Path.Combine(mod, "common", "media", "maps", "Riverboat", "50_4.tmx")));
    }

    [Fact]
    public void PreparingAgainReplacesTheCopyButKeepsThePublishedId()
    {
        using var temp = new TempDir();
        var mod = temp.Combine("elsewhere", "Riverboat");
        temp.File("elsewhere/Riverboat/42/mod.info", "name=Riverboat\nid=Riverboat\n");
        temp.File("elsewhere/Riverboat/common/media/maps/Riverboat/map.info", "title=Riverboat\n");
        temp.File("elsewhere/Riverboat/common/media/maps/Riverboat/old.txt", "old");
        Png(temp.Combine("elsewhere", "Riverboat", "42", "poster.png"), 300, 300, SKColors.Olive);
        var workshop = temp.Combine("Workshop");
        var item = WorkshopPrep.Apply(WorkshopPrep.Plan(mod, workshop));
        File.AppendAllText(Path.Combine(item, "workshop.txt"), "id=123456\n");

        File.Delete(Path.Combine(mod, "common", "media", "maps", "Riverboat", "old.txt"));
        var plan = WorkshopPrep.Plan(mod, workshop);
        Assert.Contains(WorkshopFix.CopyToWorkshop, plan.Fixes);
        Assert.Contains(plan.Findings, f => f.Message.Contains("item 123456"));
        WorkshopPrep.Apply(plan);

        Assert.False(File.Exists(Path.Combine(item, "Contents", "mods", "Riverboat", "common", "media", "maps", "Riverboat", "old.txt")));
        Assert.Equal("123456", WorkshopPrep.ReadWorkshopTxt(Path.Combine(item, "workshop.txt"))!.Id);
    }

    [Fact]
    public void NeverOverwritesAWorkshopFolderItDidNotMake()
    {
        using var temp = new TempDir();
        temp.File("elsewhere/Riverboat/42/mod.info", "name=Riverboat\nid=Riverboat\n");
        temp.File("Workshop/Riverboat/Contents/mods/Something/42/mod.info", "name=Other\nid=Other\n");

        var plan = WorkshopPrep.Plan(temp.Combine("elsewhere", "Riverboat"), temp.Combine("Workshop"));

        Assert.True(plan.HasBlockingProblems);
        Assert.DoesNotContain(WorkshopFix.CopyToWorkshop, plan.Fixes);
        Assert.Contains(plan.Findings, f => f.Message.Contains("already has a different folder"));
    }

    [Fact]
    public void WrongSizePreviewIsRemadeFromItself()
    {
        using var temp = new TempDir();
        var workshop = temp.Combine("Workshop");
        MakeMap(temp, workshop);
        var preview = Path.Combine(workshop, "MyTown", "preview.png");
        Png(preview, 640, 360, SKColors.DarkRed);
        Assert.Equal(WorkshopPrep.PreviewState.WrongSize, WorkshopPrep.CheckPreview(preview));

        var plan = WorkshopPrep.Plan(Path.Combine(workshop, "MyTown"), workshop);
        Assert.Contains(WorkshopFix.MakePreview, plan.Fixes);
        Assert.Equal(preview, plan.PreviewSource);
        WorkshopPrep.Apply(plan);
        Assert.Equal((256, 256), Size(preview));
    }

    [Fact]
    public void FlagsWhatTheGameRefusesInsideTheWorkshopFolder()
    {
        using var temp = new TempDir();
        var workshop = temp.Combine("Workshop");
        MakeMap(temp, workshop);
        temp.File("Workshop/MyTown/Contents/readme.txt", "hi");
        temp.File("Workshop/MyTown/Contents/extras/a.txt", "hi");
        temp.File("Workshop/MyTown/Contents/mods/MyTown/common/media/maps/MyTown/backup.zip", "PK");
        File.Delete(Path.Combine(workshop, "MyTown", "preview.png"));
        File.Delete(Path.Combine(workshop, "MyTown", "Contents", "mods", "MyTown", "42", "poster.png"));
        File.Delete(Path.Combine(workshop, "MyTown", "Contents", "mods", "MyTown", "common", "media", "maps", "MyTown", "thumb.png"));

        var plan = WorkshopPrep.Plan(Path.Combine(workshop, "MyTown"), workshop);

        var problems = plan.Findings.Where(f => f.Level == FindingLevel.Problem).Select(f => f.Message).ToList();
        Assert.Contains(problems, m => m.Contains("extras"));
        Assert.Contains(problems, m => m.Contains("readme.txt"));
        Assert.Contains(problems, m => m.Contains("backup.zip"));
        Assert.Contains(problems, m => m.Contains("preview.png"));
    }

    [Fact]
    public void ReadsWorkshopTxtLikeTheGame()
    {
        using var temp = new TempDir();
        var path = temp.File("workshop.txt",
            "version=1\n# comment\nid=987\ntitle=My Town\ndescription=one\ndescription=two\ntags=Build 42;Map;Made Up\nvisibility=unlisted\n");
        var txt = WorkshopPrep.ReadWorkshopTxt(path)!;
        Assert.Equal("987", txt.Id);
        Assert.Equal("My Town", txt.Title);
        Assert.Equal(new[] { "Build 42", "Map", "Made Up" }, txt.Tags);
        Assert.Equal("unlisted", txt.Visibility);
    }

    [Fact]
    public void ModWithNoPicturesIsStillCopiedThenAsksForAPreview()
    {
        using var temp = new TempDir();
        temp.File("elsewhere/Bare/42/mod.info", "name=Bare\nid=Bare\n");
        temp.File("elsewhere/Bare/common/media/maps/Bare/map.info", "title=Bare\n");
        var workshop = temp.Combine("Workshop");

        var plan = WorkshopPrep.Plan(temp.Combine("elsewhere", "Bare"), workshop);
        Assert.False(plan.HasBlockingProblems);
        Assert.DoesNotContain(WorkshopFix.MakePreview, plan.Fixes);
        var item = WorkshopPrep.Apply(plan);

        var after = WorkshopPrep.Plan(item, workshop);
        Assert.Contains(after.Findings, f => f.Level == FindingLevel.Problem && f.Message.Contains("preview.png"));
    }
}
