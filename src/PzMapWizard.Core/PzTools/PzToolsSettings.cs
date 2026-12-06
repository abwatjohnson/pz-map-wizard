using PzMapWizard.Core.Game;

namespace PzMapWizard.Core.PzTools;

/// <summary>The three shared folders all PZ Mapping Tools programs read on start-up.</summary>
public sealed record PzToolsPaths(string? TilesDirectory, string? ConfigDirectory, string? GameDirectory);

/// <summary>
/// Reads and writes settings/PZTools.ini, the file PZWorldEd, TileZed and
/// BuildingEd share. Writing it means their first-run setup is already done.
/// </summary>
public static class PzToolsSettings
{
    /// <summary>Matches SETTINGS_SCHEMA_VERSION in PZ Mapping Tools' portablesettings.h.
    /// If this is missing or different, the tools reset the file on start-up.</summary>
    public const int SchemaVersion = 2;

    /// <summary>Qt writes the group named "General" as [%General]; a plain
    /// [General] section holds root-level keys instead.</summary>
    public const string GeneralSection = "%General";
    public const string SchemaKey = "SettingsSchema";

    public const string PathsSection = "Paths";
    public const string TilesKey = "TilesDirectory";
    public const string ConfigKey = "ConfigDirectory";
    public const string GameKey = "ProjectZomboidDirectory";

    public static PzToolsPaths Read(PzToolsInstall tools)
    {
        var ini = QtIniFile.Load(tools.SettingsFilePath);
        return new PzToolsPaths(
            ini.Get(PathsSection, TilesKey),
            ini.Get(PathsSection, ConfigKey),
            ini.Get(PathsSection, GameKey));
    }

    /// <summary>
    /// Writes the tiles folder, config folder and game folder into PZTools.ini.
    /// A null config folder uses the tools' own config/ folder. Other settings in
    /// the file are kept.
    /// </summary>
    public static void Write(PzToolsInstall tools, string tilesDirectory, GameInstall game, string? configDirectory = null)
    {
        var ini = QtIniFile.Load(tools.SettingsFilePath);
        ini.Remove("General", SchemaKey); // written there by older wizard builds
        ini.Set(GeneralSection, SchemaKey, SchemaVersion.ToString());
        ini.Set(PathsSection, ConfigKey, ToQtPath(configDirectory ?? tools.ConfigPath));
        ini.Set(PathsSection, TilesKey, ToQtPath(tilesDirectory));
        ini.Set(PathsSection, GameKey, ToQtPath(game.RootPath));
        ini.Save(tools.SettingsFilePath);
    }

    /// <summary>The config folder the tools use: the one in PZTools.ini, else their own config/.</summary>
    public static string ConfigDirectoryFor(PzToolsInstall tools)
    {
        var configured = Read(tools).ConfigDirectory;
        return string.IsNullOrWhiteSpace(configured) ? tools.ConfigPath : configured;
    }

    /// <summary>Qt stores paths with forward slashes and no trailing slash.</summary>
    public static string ToQtPath(string path) =>
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)).Replace('\\', '/');
}
