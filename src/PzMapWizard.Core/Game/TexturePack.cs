namespace PzMapWizard.Core.Game;

/// <summary>Reads just enough of a Project Zomboid .pack file to tell its format apart.</summary>
public static class TexturePack
{
    /// <summary>Magic bytes at the start of a Build 42 pack: "PZPK".</summary>
    public static ReadOnlySpan<byte> PzpkMagic => "PZPK"u8;

    /// <summary>
    /// Returns the pack format version: 1 for Build 42 "PZPK" packs, 0 for the
    /// legacy format (no magic), or null if the file is missing or too short.
    /// </summary>
    public static int? ReadFormatVersion(string packPath)
    {
        if (!File.Exists(packPath))
            return null;

        Span<byte> header = stackalloc byte[8];
        using var stream = File.OpenRead(packPath);
        var read = stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);
        if (read < header.Length)
            return null;

        if (header[..4].SequenceEqual(PzpkMagic))
            return BitConverter.ToInt32(header[4..8]);
        return 0;
    }

    /// <summary>Works out the game build from the format of its main tiles pack.</summary>
    public static GameBuild DetectBuild(string tilesPackPath) => ReadFormatVersion(tilesPackPath) switch
    {
        null => GameBuild.Unknown,
        0 => GameBuild.Build41,
        _ => GameBuild.Build42,
    };
}
