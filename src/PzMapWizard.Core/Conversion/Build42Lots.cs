using System.Text;

namespace PzMapWizard.Core.Conversion;

/// <summary>
/// Reads Build 42 compiled map cells (X_Y.lotheader + world_X_Y.lotpack), the
/// format PZWorldEd's Generate Lots writes for 256x256 cells. Used to compare a
/// converted old map with the game's own map, square by square.
/// </summary>
/// <remarks>
/// Layout, from PZ Mapping Tools' lotfilesmanager256.cpp (GPL):
/// lotheader: "LOTH", int32 version, int32 tile count, tile names (bytes ending
/// in '\n'), int32 chunk width, int32 chunk height, int32 min level, int32 max level, ...
/// lotpack: "LOTP", int32 version, int32 chunk count (1024), int64 offset per
/// chunk (x-major: index = chunkX * 32 + chunkY), then for each chunk, for each
/// level, x, y: either (-1, skip count) for empty squares, or (count + 1, room id,
/// count tile indexes).
/// </remarks>
public sealed class Build42Lots
{
    public const int CellSize = 256;
    public const int ChunkSize = 8;
    public const int ChunksPerSide = CellSize / ChunkSize;

    private readonly byte[] _pack;
    private readonly long[] _offsets;

    public IReadOnlyList<string> TileNames { get; }
    public int MinLevel { get; }
    public int MaxLevel { get; }

    private Build42Lots(IReadOnlyList<string> tileNames, int minLevel, int maxLevel, byte[] pack, long[] offsets)
    {
        TileNames = tileNames;
        MinLevel = minLevel;
        MaxLevel = maxLevel;
        _pack = pack;
        _offsets = offsets;
    }

    /// <summary>Opens cell X_Y from a map folder, or returns null when the folder has no such cell.</summary>
    public static Build42Lots? TryOpen(string mapFolder, int cellX, int cellY)
    {
        var header = Path.Combine(mapFolder, $"{cellX}_{cellY}.lotheader");
        var pack = Path.Combine(mapFolder, $"world_{cellX}_{cellY}.lotpack");
        if (!File.Exists(header) || !File.Exists(pack))
            return null;
        return Open(File.ReadAllBytes(header), File.ReadAllBytes(pack));
    }

    public static Build42Lots Open(byte[] header, byte[] pack)
    {
        if (header.Length < 12 || Encoding.ASCII.GetString(header, 0, 4) != "LOTH")
            throw new InvalidDataException("This isn't a Build 42 lot header.");
        var count = BitConverter.ToInt32(header, 8);
        var names = new List<string>(count);
        var at = 12;
        for (var i = 0; i < count; i++)
        {
            var end = Array.IndexOf(header, (byte)'\n', at);
            if (end < 0)
                throw new InvalidDataException("The lot header's tile list is cut short.");
            names.Add(Encoding.Latin1.GetString(header, at, end - at));
            at = end + 1;
        }
        if (at + 16 > header.Length)
            throw new InvalidDataException("The lot header is cut short.");
        var chunkWidth = BitConverter.ToInt32(header, at);
        if (chunkWidth != ChunkSize)
            throw new InvalidDataException($"Expected {ChunkSize}-square chunks, found {chunkWidth}. This looks like a Build 41 map.");
        var minLevel = BitConverter.ToInt32(header, at + 8);
        var maxLevel = BitConverter.ToInt32(header, at + 12);

        if (pack.Length < 12 || Encoding.ASCII.GetString(pack, 0, 4) != "LOTP")
            throw new InvalidDataException("This isn't a Build 42 lot pack.");
        var chunks = BitConverter.ToInt32(pack, 8);
        if (chunks != ChunksPerSide * ChunksPerSide || pack.Length < 12 + chunks * 8)
            throw new InvalidDataException("The lot pack's chunk table is the wrong size.");
        var offsets = new long[chunks];
        for (var i = 0; i < chunks; i++)
            offsets[i] = BitConverter.ToInt64(pack, 12 + i * 8);
        return new Build42Lots(names, minLevel, maxLevel, pack, offsets);
    }

    /// <summary>
    /// The tile names on every non-empty square of one chunk, keyed by
    /// (x, y, level) with x and y from 0 to 7 inside the chunk.
    /// </summary>
    public Dictionary<(int X, int Y, int Level), string[]> ReadChunk(int chunkX, int chunkY)
    {
        var result = new Dictionary<(int, int, int), string[]>();
        var at = _offsets[chunkX * ChunksPerSide + chunkY];
        if (at < 0 || at >= _pack.Length)
            return result;

        var squares = ChunkSize * ChunkSize * (MaxLevel - MinLevel + 1);
        var i = 0;
        var pos = (int)at;
        while (i < squares)
        {
            var count = BitConverter.ToInt32(_pack, pos);
            pos += 4;
            if (count == -1)
            {
                i += BitConverter.ToInt32(_pack, pos);
                pos += 4;
                continue;
            }
            pos += 4; // room id
            var tiles = new string[Math.Max(0, count - 1)];
            for (var t = 0; t < tiles.Length; t++)
            {
                var index = BitConverter.ToInt32(_pack, pos);
                pos += 4;
                tiles[t] = index >= 0 && index < TileNames.Count ? TileNames[index] : "";
            }
            var level = i / (ChunkSize * ChunkSize) + MinLevel;
            var inLevel = i % (ChunkSize * ChunkSize);
            result[(inLevel / ChunkSize, inLevel % ChunkSize, level)] = tiles;
            i++;
        }
        return result;
    }
}
