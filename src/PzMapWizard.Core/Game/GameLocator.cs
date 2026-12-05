using PzMapWizard.Core.Steam;

namespace PzMapWizard.Core.Game;

/// <summary>Finds Project Zomboid installs through Steam's library list.</summary>
public static class GameLocator
{
    /// <summary>Every Project Zomboid install found in any Steam library on this computer.</summary>
    public static IReadOnlyList<GameInstall> FindInstalls() =>
        FindInstalls(SteamLibraries.FindSteamRoots().SelectMany(SteamLibraries.ReadLibraries));

    /// <summary>
    /// Looks for the game in the given libraries. Libraries that list the game's
    /// app id are checked first, then every other library in case the list is stale.
    /// </summary>
    public static IReadOnlyList<GameInstall> FindInstalls(IEnumerable<SteamLibrary> libraries)
    {
        var ordered = libraries
            .OrderByDescending(l => l.ListsApp(GameInstall.SteamAppId))
            .ToList();

        var found = new List<GameInstall>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var library in ordered)
        {
            var candidate = Path.Combine(library.CommonPath, GameInstall.SteamFolderName);
            var install = GameInstall.TryOpen(candidate);
            if (install is not null && seen.Add(install.RootPath))
                found.Add(install);
        }
        return found;
    }
}
