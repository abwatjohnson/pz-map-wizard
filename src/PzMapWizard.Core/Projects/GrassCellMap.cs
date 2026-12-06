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
    public static string Build(int seed)
    {
        var random = new Random(seed);
        var gids = new byte[CellSize * CellSize * 4];
        for (var i = 0; i < CellSize * CellSize; i++)
        {
            // firstgid is 1, so tile N of the sheet is gid N + 1.
            var gid = (uint)(MediumGrassTiles[random.Next(MediumGrassTiles.Length)] + 1);
            BitConverter.TryWriteBytes(gids.AsSpan(i * 4, 4), gid);
        }

        var sb = new StringBuilder();
        sb.Append("<?xml version='1.0' encoding='UTF-8'?>\n");
        sb.Append($"<map version=\"2.0\" orientation=\"levelisometric\" width=\"{CellSize}\" height=\"{CellSize}\" tilewidth=\"64\" tileheight=\"32\">\n");
        sb.Append(" <tileset firstgid=\"1\" name=\"blends_natural_01\" tilewidth=\"64\" tileheight=\"128\">\n");
        sb.Append("  <image source=\"blends_natural_01.png\" width=\"512\" height=\"2048\" />\n");
        sb.Append(" </tileset>\n");
        sb.Append($" <layer name=\"Floor\" level=\"0\" width=\"{CellSize}\" height=\"{CellSize}\">\n");
        sb.Append("  <data encoding=\"base64\" compression=\"zlib\">");
        sb.Append(Convert.ToBase64String(Zlib(gids)));
        sb.Append("</data>\n");
        sb.Append(" </layer>\n");
        sb.Append("</map>\n");
        return sb.ToString();
    }

    private static byte[] Zlib(byte[] data)
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
            zlib.Write(data);
        return output.ToArray();
    }
}
