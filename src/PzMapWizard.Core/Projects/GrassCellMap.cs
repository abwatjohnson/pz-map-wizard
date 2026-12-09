using System.IO.Compression;
using System.Text;

namespace PzMapWizard.Core.Projects;

/// <summary>
/// Writes a blank 256x256 cell map (TMX) covered in medium grass, so a new
/// map has ground to paint on instead of an empty grey cell. The layout
/// matches the cell TMX in PZ Mapping Tools' DirectMapPreview example.
/// </summary>
public static class GrassCellMap
{
    public const int CellSize = 256;

    /// <summary>The "medgrass" tiles from WorldEd's Rules.txt: blends_natural_01 32, 37, 38 and 39.</summary>
    internal static readonly int[] MediumGrassTiles = { 32, 37, 38, 39 };

    /// <summary>Builds the TMX text. The seed keeps the grass pattern the same for the same cell.</summary>
    public static string Build(int seed) => new CellPainter(seed).ToTmx();
}

/// <summary>
/// Paints the ground of one 256x256 cell, starting from medium grass, and
/// writes it as a TileZed map: a Floor layer and, when anything is painted
/// on it, a FloorOverlay layer (road lines and the like).
/// </summary>
public sealed class CellPainter
{
    public const int CellSize = GrassCellMap.CellSize;

    /// <summary>A tile sheet the map uses, with the picture size TileZed expects (64 x 128 tiles).</summary>
    private sealed record Sheet(string Name, int Rows)
    {
        public int TileCount => Rows * 8;
    }

    // blends_natural_01 is declared 16 rows, as in PZ Mapping Tools' own example map.
    private static readonly Sheet[] Sheets =
    {
        new("blends_natural_01", 16),
        new("blends_street_01", 20),
        new("floors_exterior_street_01", 8),
        new("street_trafficlines_01", 8),
    };

    private readonly Random _random;
    private readonly uint[] _floor = new uint[CellSize * CellSize];
    private readonly uint[] _overlay = new uint[CellSize * CellSize];

    public CellPainter(int seed)
    {
        _random = new Random(seed);
        for (var i = 0; i < _floor.Length; i++)
            _floor[i] = Gid("blends_natural_01", GrassCellMap.MediumGrassTiles[_random.Next(GrassCellMap.MediumGrassTiles.Length)]);
    }

    /// <summary>Fills a rectangle of the Floor layer, picking at random from the given tiles of one sheet.</summary>
    public void Floor(int x, int y, int width, int height, string sheet, params int[] tiles) =>
        Paint(_floor, x, y, width, height, sheet, tiles);

    /// <summary>Fills a rectangle of the FloorOverlay layer.</summary>
    public void Overlay(int x, int y, int width, int height, string sheet, params int[] tiles) =>
        Paint(_overlay, x, y, width, height, sheet, tiles);

    /// <summary>The tile on the Floor layer at a square, as "sheet_index", for tests and checks.</summary>
    public string FloorTileAt(int x, int y) => TileName(_floor[x + y * CellSize]);

    public string? OverlayTileAt(int x, int y) => _overlay[x + y * CellSize] == 0 ? null : TileName(_overlay[x + y * CellSize]);

    private void Paint(uint[] layer, int x, int y, int width, int height, string sheet, int[] tiles)
    {
        for (var j = Math.Max(0, y); j < Math.Min(CellSize, y + height); j++)
            for (var i = Math.Max(0, x); i < Math.Min(CellSize, x + width); i++)
                layer[i + j * CellSize] = Gid(sheet, tiles[_random.Next(tiles.Length)]);
    }

    private static uint Gid(string sheet, int tile)
    {
        uint first = 1;
        foreach (var s in Sheets)
        {
            if (s.Name == sheet)
            {
                if (tile < 0 || tile >= s.TileCount)
                    throw new ArgumentOutOfRangeException(nameof(tile), $"{sheet} has no tile {tile}.");
                return first + (uint)tile;
            }
            first += (uint)s.TileCount;
        }
        throw new ArgumentException($"The cell map doesn't use the tile sheet {sheet}.", nameof(sheet));
    }

    private static string TileName(uint gid)
    {
        uint first = 1;
        foreach (var s in Sheets)
        {
            if (gid < first + s.TileCount)
                return $"{s.Name}_{gid - first}";
            first += (uint)s.TileCount;
        }
        throw new ArgumentOutOfRangeException(nameof(gid));
    }

    public string ToTmx()
    {
        var used = _floor.Concat(_overlay).Where(g => g != 0).Select(TileName)
            .Select(n => n[..n.LastIndexOf('_')]).ToHashSet();
        var sb = new StringBuilder();
        sb.Append("<?xml version='1.0' encoding='UTF-8'?>\n");
        sb.Append($"<map version=\"2.0\" orientation=\"levelisometric\" width=\"{CellSize}\" height=\"{CellSize}\" tilewidth=\"64\" tileheight=\"32\">\n");
        uint first = 1;
        foreach (var s in Sheets)
        {
            // Only list the sheets the map uses; the others keep their gid range unused.
            if (used.Contains(s.Name))
            {
                sb.Append($" <tileset firstgid=\"{first}\" name=\"{s.Name}\" tilewidth=\"64\" tileheight=\"128\">\n");
                sb.Append($"  <image source=\"{s.Name}.png\" width=\"512\" height=\"{s.Rows * 128}\" />\n");
                sb.Append(" </tileset>\n");
            }
            first += (uint)s.TileCount;
        }
        AppendLayer(sb, "Floor", _floor);
        if (_overlay.Any(g => g != 0))
            AppendLayer(sb, "FloorOverlay", _overlay);
        sb.Append("</map>\n");
        return sb.ToString();
    }

    private static void AppendLayer(StringBuilder sb, string name, uint[] gids)
    {
        var bytes = new byte[gids.Length * 4];
        for (var i = 0; i < gids.Length; i++)
            BitConverter.TryWriteBytes(bytes.AsSpan(i * 4, 4), gids[i]);
        sb.Append($" <layer name=\"{name}\" level=\"0\" width=\"{CellSize}\" height=\"{CellSize}\">\n");
        sb.Append("  <data encoding=\"base64\" compression=\"zlib\">");
        sb.Append(Convert.ToBase64String(Zlib(bytes)));
        sb.Append("</data>\n");
        sb.Append(" </layer>\n");
    }

    private static byte[] Zlib(byte[] data)
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
            zlib.Write(data);
        return output.ToArray();
    }
}
