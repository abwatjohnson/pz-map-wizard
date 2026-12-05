namespace PzMapWizard.Core.PzTools;

/// <summary>
/// The mapping Tiles folder: tile sheet PNGs, either loose or in 1x, 2x or
/// custom subfolders. Mirrors normalizedTilesPath and isTilesPath in
/// PZ Mapping Tools, so the wizard accepts exactly what the tools accept.
/// </summary>
public static class TilesDirectory
{
    private static readonly string[] ScaleFolders = { "1x", "2x", "custom" };

    /// <summary>
    /// Turns a picked folder into the Tiles root the tools expect: steps up out
    /// of a 1x, 2x or custom folder, and into a nested Tiles folder if needed.
    /// </summary>
    public static string Normalize(string path)
    {
        var directory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (ScaleFolders.Contains(Path.GetFileName(directory), StringComparer.OrdinalIgnoreCase))
            directory = Path.GetDirectoryName(directory)!;

        if (!ContainsTiles(directory))
        {
            var nested = Path.Combine(directory, "Tiles");
            if (ContainsTiles(nested))
                directory = nested;
        }
        return directory;
    }

    /// <summary>True when the folder, after Normalize, holds at least one tile sheet PNG.</summary>
    public static bool IsValid(string path) =>
        !string.IsNullOrWhiteSpace(path) && ContainsTiles(Normalize(path));

    private static bool ContainsTiles(string directory)
    {
        if (!Directory.Exists(directory))
            return false;
        if (HasPng(directory))
            return true;
        return ScaleFolders.Any(scale => HasPng(Path.Combine(directory, scale)));
    }

    private static bool HasPng(string directory) =>
        Directory.Exists(directory) &&
        Directory.EnumerateFiles(directory, "*.png").Any();
}
