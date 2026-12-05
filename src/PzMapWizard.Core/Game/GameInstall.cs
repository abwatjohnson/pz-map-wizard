namespace PzMapWizard.Core.Game;

/// <summary>Which major build the installed game's tile packs belong to.</summary>
public enum GameBuild
{
    Unknown,
    /// <summary>Build 41 or older: legacy version-0 texture packs and 300x300 cells.</summary>
    Build41,
    /// <summary>Build 42: PZPK version-1 texture packs and 256x256 cells.</summary>
    Build42,
}

/// <summary>A Project Zomboid install folder and what was found in it.</summary>
public sealed class GameInstall
{
    public const string SteamAppId = "108600";
    public const string SteamFolderName = "ProjectZomboid";

    public string RootPath { get; }
    public string MediaPath => Path.Combine(RootPath, "media");
    public string TexturePacksPath => Path.Combine(MediaPath, "texturepacks");
    public string MapsPath => Path.Combine(MediaPath, "maps");
    public string TileDefinitionsPath => Path.Combine(MediaPath, "newtiledefinitions.tiles");
    public string TilesPackPath => Path.Combine(TexturePacksPath, "Tiles2x.pack");

    public GameBuild Build { get; }

    private GameInstall(string rootPath, GameBuild build)
    {
        RootPath = rootPath;
        Build = build;
    }

    /// <summary>
    /// Checks whether a folder is a Project Zomboid install. Accepts the install
    /// root or its media folder. Returns null when the folder is not a game install.
    /// </summary>
    public static GameInstall? TryOpen(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
            return null;

        var root = Path.GetFullPath(path);
        if (string.Equals(Path.GetFileName(Path.TrimEndingDirectorySeparator(root)), "media",
                StringComparison.OrdinalIgnoreCase))
        {
            root = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(root))!;
        }

        var media = Path.Combine(root, "media");
        var looksLikeGame =
            Directory.Exists(Path.Combine(media, "texturepacks")) &&
            (File.Exists(Path.Combine(media, "newtiledefinitions.tiles")) ||
             Directory.Exists(Path.Combine(media, "maps")));
        if (!looksLikeGame)
            return null;

        var tilesPack = Path.Combine(media, "texturepacks", "Tiles2x.pack");
        return new GameInstall(root, TexturePack.DetectBuild(tilesPack));
    }

    public override string ToString() => $"{RootPath} ({Build})";
}
