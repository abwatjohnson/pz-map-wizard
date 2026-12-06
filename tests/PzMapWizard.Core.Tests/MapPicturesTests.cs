using PzMapWizard.Core.Projects;
using SkiaSharp;

namespace PzMapWizard.Core.Tests;

public class MapPicturesTests
{
    internal static void FakeThumbnail(string mapFile, int width, int height, SKColor color)
    {
        using var bitmap = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Transparent);
            using var path = new SKPath();
            var top = height - width / 2f;
            path.MoveTo(width / 2f, top);
            path.LineTo(width, top + width / 4f);
            path.LineTo(width / 2f, height);
            path.LineTo(0, top + width / 4f);
            path.Close();
            using var paint = new SKPaint { Color = color };
            canvas.DrawPath(path, paint);
            if (height > width / 2) // a "building" sticking up
                canvas.DrawRect(width * 0.45f, 0, width * 0.1f, top + width / 4f, paint);
        }
        var thumb = MapPictures.ThumbnailPath(mapFile);
        Directory.CreateDirectory(Path.GetDirectoryName(thumb)!);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        using var file = File.Create(thumb);
        data.SaveTo(file);
    }

    [Fact]
    public void WritesPreviewPosterAndThumbFromWorldEdPictures()
    {
        using var temp = new TempDir();
        var o = new NewMapOptions("MyTown", "My Town", new CellPos(100, 100), 2, 2,
            temp.Combine("projects", "MyTown"), temp.Combine("Workshop"));
        var created = NewMapCreator.Create(o);
        var project = MapPictures.ReadProject(created.ProjectFile);
        Assert.Equal(4, project.Cells.Count);
        Assert.Equal(created.MapFolder, project.MapFolder);

        // Three cells have WorldEd pictures (one with tall content), one doesn't.
        FakeThumbnail(project.Cells[0].MapFile, 512, 256, SKColors.ForestGreen);
        FakeThumbnail(project.Cells[1].MapFile, 1024, 900, SKColors.SteelBlue);
        FakeThumbnail(project.Cells[2].MapFile, 512, 256, SKColors.Olive);

        var result = MapPictures.Make(created.ProjectFile, "My Town");

        Assert.Equal(new[] { project.Cells[3].Cell }, result.MissingCells);
        var preview = temp.Combine("Workshop", "MyTown", "preview.png");
        var poster = Path.Combine(created.ModFolder, "42", "poster.png");
        var thumb = Path.Combine(created.MapFolder, "thumb.png");
        Assert.Equal(new[] { thumb, poster, preview }, result.Written);
        Assert.True(new FileInfo(preview).Length < MapChecker.MaxPreviewBytes);
        using (var p = SKBitmap.Decode(preview)) Assert.Equal(512, p.Width);
        using (var t = SKBitmap.Decode(thumb)) Assert.Equal(256, t.Width);
    }

    [Fact]
    public void ComposedPictureLaysCellsOutIsometrically()
    {
        using var temp = new TempDir();
        var o = new NewMapOptions("Wide", "Wide", new CellPos(100, 100), 2, 1,
            temp.Combine("projects", "Wide"), temp.Combine("Workshop"));
        var created = NewMapCreator.Create(o);
        var project = MapPictures.ReadProject(created.ProjectFile);
        foreach (var (_, map) in project.Cells)
            FakeThumbnail(map, 512, 256, SKColors.ForestGreen);

        using var composed = MapPictures.Compose(project, new List<CellPos>());
        // Two cells side by side along x: 768 wide, 384 tall.
        Assert.Equal(768, composed.Width);
        Assert.Equal(384, composed.Height);
        Assert.Equal(SKColors.ForestGreen, composed.GetPixel(256, 128)); // centre of cell 0,0
        Assert.Equal(SKColors.ForestGreen, composed.GetPixel(512, 256)); // centre of cell 1,0
        Assert.Equal(0, composed.GetPixel(10, 370).Alpha);                // outside both diamonds
    }
}
