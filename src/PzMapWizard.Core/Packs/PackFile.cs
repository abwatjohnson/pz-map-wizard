// Pack format handling ported from PZ Mapping Tools' TileZed/src/tiled/texturepackfile.cpp
// (Copyright 2014 Tim Baker and contributors, GPL).
using System.Text;

namespace PzMapWizard.Core.Packs;

/// <summary>One sprite inside a pack page: where it sits in the atlas and where it goes on its full canvas.</summary>
/// <param name="Name">Sprite name, such as floors_exterior_natural_01_42.</param>
/// <param name="X">Left of the packed (trimmed) rectangle in the page atlas.</param>
/// <param name="Y">Top of the packed rectangle in the page atlas.</param>
/// <param name="Width">Width of the packed rectangle.</param>
/// <param name="Height">Height of the packed rectangle.</param>
/// <param name="OffsetX">Where the trimmed image starts on the full canvas.</param>
/// <param name="OffsetY">Where the trimmed image starts on the full canvas.</param>
/// <param name="CanvasWidth">Full untrimmed sprite width.</param>
/// <param name="CanvasHeight">Full untrimmed sprite height.</param>
public sealed record PackTexture(
    string Name, int X, int Y, int Width, int Height,
    int OffsetX, int OffsetY, int CanvasWidth, int CanvasHeight);

/// <summary>One atlas page in a pack: its sprites and where its PNG bytes are.</summary>
public sealed class PackPage
{
    public required string Name { get; init; }
    public required bool Mask { get; init; }
    public required IReadOnlyList<PackTexture> Textures { get; init; }

    /// <summary>Offset of the page PNG in the pack file (format version 1).</summary>
    internal long PngOffset { get; init; }
    internal int PngLength { get; init; }
    /// <summary>PNG bytes kept in memory for legacy (version 0) packs, which have no lengths.</summary>
    internal byte[]? PngBytes { get; init; }
}

/// <summary>
/// Reads Project Zomboid .pack texture packs: the legacy version-0 format and
/// the Build 42 "PZPK" version-1 format. Only metadata is read up front; page
/// PNGs are read on demand with <see cref="ReadPagePng"/>.
/// </summary>
public sealed class PackFile
{
    private const int MaxStringLength = 4096;
    private const int MaxPageCount = 100_000;
    private const int MaxEntryCount = 1_000_000;
    private static readonly byte[] LegacyPageTerminator = { 0xEF, 0xBE, 0xAD, 0xDE };

    public string FilePath { get; }
    public int Version { get; }
    public IReadOnlyList<PackPage> Pages { get; }

    private PackFile(string filePath, int version, IReadOnlyList<PackPage> pages)
    {
        FilePath = filePath;
        Version = version;
        Pages = pages;
    }

    public static PackFile Open(string path)
    {
        using var stream = File.OpenRead(path);
        using var reader = new BinaryReader(stream, Encoding.Latin1, leaveOpen: true);

        var version = 0;
        if (stream.Length >= 4)
        {
            var magic = reader.ReadBytes(4);
            if (magic.AsSpan().SequenceEqual("PZPK"u8))
            {
                version = ReadInt(reader, path, "header");
                if (version != 1)
                    throw new InvalidDataException($"Unsupported pack version {version} in {path}.");
            }
            else
            {
                stream.Position = 0;
            }
        }

        var pageCount = ReadInt(reader, path, "header");
        if (pageCount < 0 || pageCount > MaxPageCount)
            throw new InvalidDataException($"Invalid page count {pageCount} in {path}.");

        var pages = new List<PackPage>(pageCount);
        for (var pageIndex = 0; pageIndex < pageCount; pageIndex++)
        {
            var name = ReadString(reader, path);
            var entryCount = ReadInt(reader, path, $"page {pageIndex}");
            var mask = ReadInt(reader, path, $"page {pageIndex}") != 0;
            if (entryCount < 0 || entryCount > MaxEntryCount)
                throw new InvalidDataException($"Invalid texture count {entryCount} on page {name} in {path}.");

            var textures = new List<PackTexture>(entryCount);
            for (var i = 0; i < entryCount; i++)
            {
                var entryName = ReadString(reader, path);
                var values = new int[8];
                for (var v = 0; v < values.Length; v++)
                    values[v] = ReadInt(reader, path, $"texture {entryName}");
                textures.Add(new PackTexture(entryName,
                    values[0], values[1], values[2], values[3],
                    values[4], values[5], values[6], values[7]));
            }

            if (version == 0)
            {
                pages.Add(new PackPage
                {
                    Name = name, Mask = mask, Textures = textures,
                    PngBytes = ReadUntilTerminator(stream, path, name),
                });
            }
            else
            {
                var length = ReadInt(reader, path, $"page {name}");
                if (length <= 0 || length > stream.Length - stream.Position)
                    throw new InvalidDataException($"Invalid PNG length on page {name} in {path}.");
                pages.Add(new PackPage
                {
                    Name = name, Mask = mask, Textures = textures,
                    PngOffset = stream.Position, PngLength = length,
                });
                stream.Position += length;
            }
        }

        return new PackFile(Path.GetFullPath(path), version, pages);
    }

    /// <summary>Reads the encoded PNG of one page.</summary>
    public byte[] ReadPagePng(PackPage page)
    {
        if (page.PngBytes is not null)
            return page.PngBytes;

        var buffer = new byte[page.PngLength];
        using var stream = File.OpenRead(FilePath);
        stream.Position = page.PngOffset;
        stream.ReadExactly(buffer);
        return buffer;
    }

    private static int ReadInt(BinaryReader reader, string path, string where)
    {
        try
        {
            return reader.ReadInt32();
        }
        catch (EndOfStreamException)
        {
            throw new InvalidDataException($"Pack {path} ends early ({where}).");
        }
    }

    private static string ReadString(BinaryReader reader, string path)
    {
        var length = ReadInt(reader, path, "string length");
        if (length < 0 || length > MaxStringLength)
            throw new InvalidDataException($"Invalid string length {length} in {path}.");
        var bytes = reader.ReadBytes(length);
        if (bytes.Length != length)
            throw new InvalidDataException($"Pack {path} ends early (string).");
        return Encoding.Latin1.GetString(bytes);
    }

    private static byte[] ReadUntilTerminator(Stream stream, string path, string pageName)
    {
        var data = new MemoryStream(256 * 1024);
        var matched = 0;
        int b;
        while ((b = stream.ReadByte()) != -1)
        {
            data.WriteByte((byte)b);
            matched = b == LegacyPageTerminator[matched] ? matched + 1
                : b == LegacyPageTerminator[0] ? 1 : 0;
            if (matched == LegacyPageTerminator.Length)
            {
                data.SetLength(data.Length - LegacyPageTerminator.Length);
                return data.ToArray();
            }
        }
        throw new InvalidDataException($"Missing page terminator for {pageName} in {path}.");
    }
}
