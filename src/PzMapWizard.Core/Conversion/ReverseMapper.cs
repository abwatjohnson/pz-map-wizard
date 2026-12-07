using System.Diagnostics;
using PzMapWizard.Core.Game;

namespace PzMapWizard.Core.Conversion;

/// <summary>
/// Works with PZ Reverse Mapper by Alree / Unjammer, which rebuilds editable
/// maps from compiled ones. Its licence allows personal use only, so the wizard
/// never ships or copies it: it tells the user what to enter in Reverse Mapper
/// Studio, or runs a Reverse Mapper the user already has on their computer.
/// </summary>
public static class ReverseMapper
{
    public const string StudioExe = "PZReverseMapper.exe";
    public const string CliExe = "PZReverseMapper.Cli.exe";
    public const string DownloadPage = "https://github.com/Unjammer/PZReverseMapper/releases";

    /// <summary>The text of Reverse Mapper Studio's "Output grid" choice the wizard needs.</summary>
    public const string StudioOutputGrid = "Native TMX 256 x 256";

    /// <summary>The command-line Reverse Mapper in a folder (or its cli subfolder), or null.</summary>
    public static string? FindCli(string? folder) => Find(folder, CliExe);

    /// <summary>Reverse Mapper Studio in a folder, or null.</summary>
    public static string? FindStudio(string? folder) => Find(folder, StudioExe);

    private static string? Find(string? folder, string exe)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
            return null;
        foreach (var candidate in new[] { Path.Combine(folder, exe), Path.Combine(folder, "cli", exe) })
            if (File.Exists(candidate))
                return candidate;
        return null;
    }

    /// <summary>Where the wizard asks Reverse Mapper to put a map's rebuilt project.</summary>
    public static string OutputFolder(string projectsFolder, string id) =>
        Path.Combine(projectsFolder, id);

    /// <summary>The folder to give Reverse Mapper as "Tiles/media": the game's tile definitions.</summary>
    public static string TilesFolder(GameInstall game)
    {
        var definitions = Path.Combine(game.MediaPath, "tile_definitions");
        return Directory.Exists(definitions) ? definitions : game.MediaPath;
    }

    public static IReadOnlyList<string> Arguments(OldMap map, string outputFolder, GameInstall game, string name) => new[]
    {
        "--input", map.MapFolder,
        "--output", outputFolder,
        "--tiles", TilesFolder(game),
        "--name", name,
        "--target-cell-size", "256",
    };

    /// <summary>Runs the command-line Reverse Mapper and waits for it. Throws with its message if it fails.</summary>
    public static void Run(string cli, OldMap map, string outputFolder, GameInstall game, string name)
    {
        Directory.CreateDirectory(outputFolder);
        var info = new ProcessStartInfo(cli)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(cli)!,
        };
        foreach (var argument in Arguments(map, outputFolder, game, name))
            info.ArgumentList.Add(argument);

        using var process = Process.Start(info) ?? throw new InvalidOperationException("Reverse Mapper didn't start.");
        process.StandardInput.Close();
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            var message = (error.Result.Trim().Length > 0 ? error.Result : output.Result).Trim();
            throw new InvalidOperationException($"Reverse Mapper stopped with an error: {message}");
        }
    }
}
