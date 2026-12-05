using PzMapWizard.Core.Game;
using PzMapWizard.Core.Steam;

namespace PzMapWizard.Core.Projects;

/// <summary>A map that already uses some of the cells a new map wants.</summary>
public sealed record CellClash(string MapName, string Source, IReadOnlyList<CellPos> Cells);

/// <summary>
/// Checks a new map's cells against the vanilla map and installed map mods.
/// Two maps on the same cells overwrite each other in game.
/// </summary>
public static class CellClashCheck
{
    /// <summary>Folders where installed or in-progress mods live on this computer.</summary>
    public static IEnumerable<string> DefaultModRoots(GameInstall? game)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        yield return Path.Combine(home, "Zomboid", "Workshop");
        yield return Path.Combine(home, "Zomboid", "mods");
        if (game is not null)
        {
            yield return Path.Combine(game.RootPath, "mods");
            // Subscribed Workshop items live in steamapps/workshop/content/108600 of the game's library.
            var steamapps = Path.GetDirectoryName(Path.GetDirectoryName(game.RootPath));
            if (steamapps is not null)
                yield return Path.Combine(steamapps, "workshop", "content", GameInstall.SteamAppId);
        }
    }

    public static IReadOnlyList<CellClash> Find(
        IEnumerable<CellPos> footprint,
        GameInstall? game,
        IEnumerable<string> modRoots,
        string? ignoreMapFolder = null)
    {
        var wanted = footprint.ToHashSet();
        var clashes = new List<CellClash>();

        if (game is not null)
        {
            var vanilla = MapCells.VanillaCells(game);
            var overlap = wanted.Where(vanilla.Contains).OrderBy(c => c.Y).ThenBy(c => c.X).ToList();
            if (overlap.Count > 0)
                clashes.Add(new CellClash("Muldraugh, KY", "the vanilla map", overlap));
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, folder) in MapCells.FindModMaps(modRoots))
        {
            var full = Path.GetFullPath(folder);
            if (!seen.Add(full))
                continue;
            if (ignoreMapFolder is not null &&
                string.Equals(full, Path.GetFullPath(ignoreMapFolder), StringComparison.OrdinalIgnoreCase))
                continue;
            var cells = MapCells.ReadCells(folder);
            var overlap = wanted.Where(cells.Contains).OrderBy(c => c.Y).ThenBy(c => c.X).ToList();
            if (overlap.Count > 0)
                clashes.Add(new CellClash(name, full, overlap));
        }
        return clashes;
    }
}
