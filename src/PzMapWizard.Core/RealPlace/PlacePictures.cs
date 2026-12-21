using SkiaSharp;

namespace PzMapWizard.Core.RealPlace;

/// <summary>
/// Writes a <see cref="PlaceTerrain"/> as the two pictures WorldEd's BMP To
/// TMX reads (&lt;name&gt;.bmp for the ground and &lt;name&gt;_veg.bmp for
/// trees and grass, one pixel per square, colours from Rules.txt), plus a
/// small preview picture for people.
/// </summary>
public static class PlacePictures
{
    public static void WriteGroundBmp(PlaceTerrain t, string path) =>
        WriteBmp(path, t.Width, t.Height, i => TerrainColours.Of(t.GroundMap[i]));

    public static void WriteVegetationBmp(PlaceTerrain t, string path) =>
        WriteBmp(path, t.Width, t.Height, i => TerrainColours.Of(t.VegetationMap[i]));

    /// <summary>A 24-bit Windows bitmap, the format WorldEd's own BMP images use.</summary>
    internal static void WriteBmp(string path, int width, int height, Func<int, (byte R, byte G, byte B)> pixel)
    {
        var stride = (width * 3 + 3) & ~3;
        var imageSize = stride * height;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var file = new BufferedStream(File.Create(path), 1 << 20);
        using var w = new BinaryWriter(file);
        w.Write((byte)'B');
        w.Write((byte)'M');
        w.Write(14 + 40 + imageSize);
        w.Write(0);
        w.Write(14 + 40);
        w.Write(40);
        w.Write(width);
        w.Write(height);
        w.Write((short)1);
        w.Write((short)24);
        w.Write(0);
        w.Write(imageSize);
        w.Write(2835);
        w.Write(2835);
        w.Write(0);
        w.Write(0);
        var row = new byte[stride];
        // Rows go bottom to top.
        for (var y = height - 1; y >= 0; y--)
        {
            for (var x = 0; x < width; x++)
            {
                var (r, g, b) = pixel(x + y * width);
                row[x * 3] = b;
                row[x * 3 + 1] = g;
                row[x * 3 + 2] = r;
            }
            w.Write(row);
        }
    }

    /// <summary>
    /// A top-down picture of the map at up to <paramref name="maxSide"/>
    /// pixels, in natural colours (trees darker, buildings grey), so the
    /// mapper can see what they got before opening WorldEd.
    /// </summary>
    public static void WritePreview(PlaceTerrain t, string path, int maxSide = 1024)
    {
        var scale = Math.Max(1, (int)Math.Ceiling(Math.Max(t.Width, t.Height) / (double)maxSide));
        var w = t.Width / scale;
        var h = t.Height / scale;
        using var bitmap = new SKBitmap(w, h, SKColorType.Rgba8888, SKAlphaType.Opaque);
        var pixels = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var sx = x * scale + scale / 2;
                var sy = y * scale + scale / 2;
                var (r, g, b) = PreviewColour(t, sx, sy);
                var o = (x + y * w) * 4;
                pixels[o] = r;
                pixels[o + 1] = g;
                pixels[o + 2] = b;
                pixels[o + 3] = 255;
            }
        }
        System.Runtime.InteropServices.Marshal.Copy(pixels, 0, bitmap.GetPixels(), pixels.Length);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        using var file = File.Create(path);
        data.SaveTo(file);
    }

    private static (byte, byte, byte) PreviewColour(PlaceTerrain t, int x, int y)
    {
        if (t.IsBuilding(x, y))
            return (150, 140, 135);
        var veg = t.VegetationAt(x, y);
        if (veg is Vegetation.DenseTrees)
            return (46, 74, 30);
        if (veg is Vegetation.Trees or Vegetation.FewTrees)
            return (66, 94, 40);
        if (veg is Vegetation.Bushes)
            return (80, 100, 45);
        return t.GroundAt(x, y) switch
        {
            Ground.MediumGrass => (112, 128, 62),
            Ground.LightGrass => (138, 150, 78),
            Ground.DarkGrass => (88, 108, 50),
            Ground.DirtGrass => (128, 108, 70),
            Ground.Dirt => (140, 104, 66),
            Ground.Sand => (214, 200, 160),
            Ground.Water => (62, 112, 160),
            Ground.DarkAsphalt => (70, 70, 72),
            Ground.MediumAsphalt => (96, 96, 98),
            Ground.LightAsphalt => (170, 166, 150),
            Ground.GravelDirt => (150, 120, 85),
            Ground.PavingStone => (180, 172, 165),
            _ => (255, 0, 255),
        };
    }
}

/// <summary>
/// Writes a real place's building outlines as &lt;id&gt;_footprints.json, in the
/// format pzagent's <c>pzworld.py populate</c> reads, so it can generate,
/// furnish and place a BuildingEd building on each one.
/// </summary>
public static class PlaceFootprints
{
    public static void Write(PlaceTerrain t, string path)
    {
        var doc = new Dictionary<string, object?>
        {
            ["source"] = "OpenStreetMap (map data (c) OpenStreetMap contributors)",
            ["tiles"] = new[] { t.Width, t.Height },
            ["cell_size"] = PlaceArea.CellSize,
            ["cells"] = new[] { t.Area.WidthCells, t.Area.HeightCells },
            ["note"] = "x/y/width/height are in tiles from the top-left of the world. kind and storeys come from " +
                       "OpenStreetMap tags when they are clear; pzworld picks them otherwise.",
            ["footprints"] = t.Buildings.Select(b =>
            {
                var fp = new Dictionary<string, object?>
                {
                    ["x"] = b.X, ["y"] = b.Y, ["width"] = b.Width, ["height"] = b.Height, ["fill"] = b.Fill,
                    ["osm_building"] = b.OsmBuilding,
                };
                if (b.Kind is not null) fp["kind"] = b.Kind;
                if (b.Storeys is not null) fp["storeys"] = b.Storeys;
                if (b.Name is not null) fp["name"] = b.Name;
                return fp;
            }).ToList(),
        };
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(doc,
            new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
    }
}
