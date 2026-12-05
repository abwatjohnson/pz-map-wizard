namespace PzMapWizard.Core.PzTools;

/// <summary>
/// A copy of the community PZ Mapping Tools (PZWorldEd, TileZed, BuildingEd).
/// Release builds put the programs in bin/ with config/ and settings/ beside it.
/// </summary>
public sealed class PzToolsInstall
{
    public static readonly string[] ProgramNames = { "PZWorldEd.exe", "TileZed.exe", "BuildingEd.exe" };

    /// <summary>The folder that holds bin/, config/ and settings/.</summary>
    public string RootPath { get; }
    public string BinPath { get; }
    public string ConfigPath => Path.Combine(RootPath, "config");
    public string SettingsFilePath => Path.Combine(RootPath, "settings", "PZTools.ini");

    private PzToolsInstall(string rootPath, string binPath)
    {
        RootPath = rootPath;
        BinPath = binPath;
    }

    /// <summary>
    /// Accepts the tools' root folder or its bin folder. Returns null when no
    /// TileZed or PZWorldEd program is found there.
    /// </summary>
    public static PzToolsInstall? TryOpen(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
            return null;

        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var candidates = new List<(string root, string bin)>
        {
            (full, Path.Combine(full, "bin")),
            (full, full),
        };
        if (string.Equals(Path.GetFileName(full), "bin", StringComparison.OrdinalIgnoreCase))
            candidates.Insert(0, (Path.GetDirectoryName(full)!, full));

        foreach (var (root, bin) in candidates)
        {
            if (ProgramNames.Any(p => File.Exists(Path.Combine(bin, p))))
                return new PzToolsInstall(root, bin);
        }
        return null;
    }
}
