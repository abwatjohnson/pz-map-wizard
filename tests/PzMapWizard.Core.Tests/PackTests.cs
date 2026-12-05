using System.Text;
using PzMapWizard.Core.Game;
using PzMapWizard.Core.Packs;
using SkiaSharp;

namespace PzMapWizard.Core.Tests;

public class PackTests
{
    /// <summary>A sprite to put on a test atlas page: a solid colour rectangle.</summary>
    internal sealed record Sprite(string Name, int X, int Y, int W, int H, int Ox, int Oy, int Fx, int Fy, SKColor Color);

    internal static byte[] PagePng(int width, int height, IEnumerable<Sprite> sprites)
    {
        using var bitmap = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        bitmap.Erase(SKColors.Transparent);
        using (var canvas = new SKCanvas(bitmap))
        {
            foreach (var s in sprites)
                canvas.DrawRect(SKRect.Create(s.X, s.Y, s.W, s.H), new SKPaint { Color = s.Color, BlendMode = SKBlendMode.Src });
        }
        using var image = SKImage.FromBitmap(bitmap);
        return image.Encode(SKEncodedImageFormat.Png, 100).ToArray();
    }

    /// <summary>Writes a pack in the given format with one page per sprite list.</summary>
    internal static byte[] BuildPack(int version, params (string PageName, Sprite[] Sprites)[] pages)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms, Encoding.Latin1);
        void Str(string s) { w.Write(s.Length); w.Write(Encoding.Latin1.GetBytes(s)); }

        if (version == 1)
        {
            w.Write("PZPK"u8.ToArray());
            w.Write(1);
        }
        w.Write(pages.Length);
        foreach (var (name, sprites) in pages)
        {
            Str(name);
            w.Write(sprites.Length);
            w.Write(1);
            foreach (var s in sprites)
            {
                Str(s.Name);
                foreach (var v in new[] { s.X, s.Y, s.W, s.H, s.Ox, s.Oy, s.Fx, s.Fy })
                    w.Write(v);
            }
            var png = PagePng(64, 64, sprites);
            if (version == 1)
            {
                w.Write(png.Length);
                w.Write(png);
            }
            else
            {
                w.Write(png);
                w.Write(new byte[] { 0xEF, 0xBE, 0xAD, 0xDE });
            }
        }
        w.Flush();
        return ms.ToArray();
    }

    private static readonly Sprite Red = new("floors_01_0", 0, 0, 10, 20, 5, 200, 128, 256, SKColors.Red);
    private static readonly Sprite Blue = new("floors_01_9", 20, 0, 8, 8, 0, 0, 128, 256, SKColors.Blue);
    private static readonly Sprite Green = new("walls_01_03", 40, 0, 4, 4, 1, 1, 128, 256, SKColors.Lime);

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void ReadsBothPackFormats(int version)
    {
        using var temp = new TempDir();
        var path = temp.Bytes("Tiles2x.pack", BuildPack(version, ("Tiles2x0", new[] { Red, Blue }), ("Tiles2x1", new[] { Green })));

        var pack = PackFile.Open(path);

        Assert.Equal(version, pack.Version);
        Assert.Equal(2, pack.Pages.Count);
        Assert.Equal("Tiles2x1", pack.Pages[1].Name);
        Assert.Equal(new PackTexture("floors_01_0", 0, 0, 10, 20, 5, 200, 128, 256), pack.Pages[0].Textures[0]);
        using var page = SKBitmap.Decode(pack.ReadPagePng(pack.Pages[1]));
        Assert.Equal(SKColors.Lime, page.GetPixel(41, 1));
    }

    [Fact]
    public void RejectsTruncatedPack()
    {
        using var temp = new TempDir();
        var bytes = BuildPack(1, ("p", new[] { Red }));
        var path = temp.Bytes("bad.pack", bytes[..(bytes.Length / 2)]);

        Assert.Throws<InvalidDataException>(() => PackFile.Open(path));
    }

    [Theory]
    [InlineData("floors_exterior_natural_01_42", "floors_exterior_natural_01", 42)]
    [InlineData("walls_01_007", "walls_01", 7)]
    [InlineData("e_americanhollyJUMBO_1_0", "e_americanhollyJUMBO_1", 0)]
    public void ParsesTileNames(string name, string tileset, int index)
    {
        Assert.True(TileName.TryParse(name, out var s, out var i));
        Assert.Equal(tileset, s);
        Assert.Equal(index, i);
    }

    [Theory]
    [InlineData("nounderscore")]
    [InlineData("trailing_")]
    [InlineData("_5")]
    [InlineData("name_x1")]
    [InlineData("name_-1")]
    public void RejectsNonTileNames(string name)
    {
        Assert.False(TileName.TryParse(name, out _, out _));
    }

    [Fact]
    public void RefusesPathsThatEscapeTheOutputFolder()
    {
        Assert.Equal(Path.Combine("Tiles2x.pack", "walls_01"), TileSheetBuilder.SafeRelativePath("Tiles2x.pack", "walls_01"));
        Assert.Null(TileSheetBuilder.SafeRelativePath("Tiles2x.pack", "../evil"));
        Assert.Null(TileSheetBuilder.SafeRelativePath("", "a:b"));
    }

    [Fact]
    public void PlacesTilesInEightColumnSheets()
    {
        using var temp = new TempDir();
        var main = temp.Bytes("a/Tiles2x.pack", BuildPack(1, ("p0", new[] { Red, Blue })));
        // A second pack with a different copy of tile 0 and a new tileset.
        var redAgain = Red with { Color = SKColors.Yellow };
        var floor = temp.Bytes("a/Tiles2x.floor.pack", BuildPack(1, ("p0", new[] { redAgain, Green })));
        var output = temp.Combine("out");

        var result = TileSheetBuilder.Build(
            new[] { new PackSource(main, "Tiles2x.pack"), new PackSource(floor, "Tiles2x.pack") }, output);

        Assert.Equal(2, result.SheetsWritten);
        Assert.Equal(3, result.TilesPlaced);
        Assert.Equal(1, result.DuplicateTiles);

        using var floors = SKBitmap.Decode(Path.Combine(output, "Tiles2x.pack", "floors_01.png"));
        // Index 9 is on the second row, so the sheet is 8 x 128 wide and 2 x 256 tall.
        Assert.Equal(1024, floors.Width);
        Assert.Equal(512, floors.Height);
        // Tile 0 from the first pack wins: red, drawn at its trim offset (5, 200).
        Assert.Equal(SKColors.Red, floors.GetPixel(5, 200));
        Assert.Equal(SKColors.Red, floors.GetPixel(14, 219));
        Assert.Equal(0, floors.GetPixel(4, 200).Alpha);
        // Tile 9: column 1, row 1.
        Assert.Equal(SKColors.Blue, floors.GetPixel(128, 256));

        using var walls = SKBitmap.Decode(Path.Combine(output, "Tiles2x.pack", "walls_01.png"));
        Assert.Equal(SKColors.Lime, walls.GetPixel(3 * 128 + 1, 1));
    }

    [Fact]
    public void UnpacksGameOnceUntilPacksChange()
    {
        using var temp = new TempDir();
        var root = GameTests.MakeGame(temp, "ProjectZomboid", BuildPack(1, ("p0", new[] { Red })));
        temp.Bytes("ProjectZomboid/media/texturepacks/Overlays2x.pack", BuildPack(1, ("p0", new[] { Green })));
        var game = GameInstall.TryOpen(root)!;
        var tiles = temp.Combine("Tiles");

        var first = TileUnpacker.Unpack(game, tiles);
        var second = TileUnpacker.Unpack(game, tiles);

        Assert.NotNull(first);
        Assert.Equal(2, first!.SheetsWritten);
        Assert.Null(second);
        Assert.True(File.Exists(Path.Combine(tiles, "2x", "Tiles2x.pack", "floors_01.png")));
        Assert.True(File.Exists(Path.Combine(tiles, "2x", "Overlays2x.pack", "walls_01.png")));
        Assert.True(PzMapWizard.Core.PzTools.TilesDirectory.IsValid(tiles));

        // A game update changes the pack, so the next run rebuilds.
        File.SetLastWriteTimeUtc(game.TilesPackPath, DateTime.UtcNow.AddMinutes(5));
        Assert.False(TileUnpacker.IsUpToDate(game, tiles));
        Assert.NotNull(TileUnpacker.Unpack(game, tiles, force: false));
    }
}
