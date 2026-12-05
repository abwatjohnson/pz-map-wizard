using Microsoft.Win32;

namespace PzMapWizard.Core.Steam;

/// <summary>
/// Finds Steam and the library folders it installs games into.
/// </summary>
public static class SteamLibraries
{
    /// <summary>Default Steam install folders, checked when the registry has no answer.</summary>
    public static IEnumerable<string> DefaultSteamRoots()
    {
        if (OperatingSystem.IsWindows())
        {
            yield return @"C:\Program Files (x86)\Steam";
            yield return @"C:\Program Files\Steam";
        }
        else
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            yield return Path.Combine(home, ".steam", "steam");
            yield return Path.Combine(home, ".local", "share", "Steam");
            yield return Path.Combine(home, "Library", "Application Support", "Steam");
        }
    }

    /// <summary>Steam install folders to try, most likely first, without duplicates.</summary>
    public static IReadOnlyList<string> FindSteamRoots()
    {
        var candidates = new List<string>();
        if (OperatingSystem.IsWindows())
        {
            AddIfPresent(candidates, ReadRegistry(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath"));
            AddIfPresent(candidates, ReadRegistry(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath"));
            AddIfPresent(candidates, ReadRegistry(@"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam", "InstallPath"));
        }
        foreach (var root in DefaultSteamRoots())
            AddIfPresent(candidates, root);

        return candidates
            .Where(Directory.Exists)
            .Select(Path.GetFullPath)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Reads steamapps/libraryfolders.vdf under a Steam root and returns every
    /// library folder it lists, with the app ids installed in each.
    /// </summary>
    public static IReadOnlyList<SteamLibrary> ReadLibraries(string steamRoot)
    {
        var vdfPath = Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf");
        var libraries = new List<SteamLibrary>();
        if (!File.Exists(vdfPath))
        {
            // Very old Steam installs have no libraryfolders.vdf; the root is still a library.
            libraries.Add(new SteamLibrary(steamRoot, Array.Empty<string>()));
            return libraries;
        }

        return ParseLibraryFolders(File.ReadAllText(vdfPath), steamRoot);
    }

    /// <summary>Parses the text of libraryfolders.vdf.</summary>
    public static IReadOnlyList<SteamLibrary> ParseLibraryFolders(string vdfText, string? steamRoot = null)
    {
        var root = VdfParser.Parse(vdfText);
        var folders = root["libraryfolders"] ?? root["LibraryFolders"];
        var libraries = new List<SteamLibrary>();
        if (folders is not null)
        {
            foreach (var (key, node) in folders.Children)
            {
                if (!int.TryParse(key, out _))
                    continue;

                // Current format: "0" { "path" "..." "apps" { "108600" "size" } }
                // Older format:   "1" "D:\\SteamLibrary"
                var path = node.Value ?? node["path"]?.Value;
                if (string.IsNullOrWhiteSpace(path))
                    continue;
                var apps = node["apps"]?.Children.Keys.ToArray() ?? Array.Empty<string>();
                libraries.Add(new SteamLibrary(path, apps));
            }
        }

        if (steamRoot is not null &&
            !libraries.Any(l => PathsEqual(l.Path, steamRoot)))
        {
            libraries.Insert(0, new SteamLibrary(steamRoot, Array.Empty<string>()));
        }
        return libraries;
    }

    private static bool PathsEqual(string a, string b) =>
        string.Equals(
            Path.TrimEndingDirectorySeparator(a.Replace('\\', '/')),
            Path.TrimEndingDirectorySeparator(b.Replace('\\', '/')),
            StringComparison.OrdinalIgnoreCase);

    private static void AddIfPresent(List<string> list, string? path)
    {
        if (!string.IsNullOrWhiteSpace(path))
            list.Add(path.Replace('/', Path.DirectorySeparatorChar));
    }

    private static string? ReadRegistry(string key, string value)
    {
        if (!OperatingSystem.IsWindows())
            return null;
        try
        {
            return Registry.GetValue(key, value, null) as string;
        }
        catch (Exception)
        {
            return null;
        }
    }
}

/// <summary>A Steam library folder and the app ids Steam lists as installed in it.</summary>
public sealed record SteamLibrary(string Path, IReadOnlyCollection<string> AppIds)
{
    public string CommonPath => System.IO.Path.Combine(Path, "steamapps", "common");

    public bool ListsApp(string appId) => AppIds.Contains(appId);
}
