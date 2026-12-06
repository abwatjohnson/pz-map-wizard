using System.Diagnostics;

namespace PzMapWizard.Core.PzTools;

/// <summary>Starts WorldEd or TileZed with a file already open.</summary>
public static class ToolLauncher
{
    public const string WorldEd = "PZWorldEd.exe";
    public const string TileZed = "TileZed.exe";

    /// <summary>The program's full path, or null if this copy of the tools doesn't have it.</summary>
    public static string? ProgramPath(PzToolsInstall tools, string program)
    {
        var path = Path.Combine(tools.BinPath, program);
        return File.Exists(path) ? path : null;
    }

    /// <summary>WorldEd with a project open. Both programs take files to open as plain arguments.</summary>
    public static ProcessStartInfo? OpenInWorldEd(PzToolsInstall tools, string projectFile) =>
        Build(tools, WorldEd, projectFile);

    /// <summary>TileZed with one cell's map open for painting.</summary>
    public static ProcessStartInfo? OpenInTileZed(PzToolsInstall tools, string mapFile) =>
        Build(tools, TileZed, mapFile);

    private static ProcessStartInfo? Build(PzToolsInstall tools, string program, string file)
    {
        var exe = ProgramPath(tools, program);
        if (exe is null)
            return null;
        var info = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            // The tools find config/, settings/ and their DLLs relative to bin/.
            WorkingDirectory = tools.BinPath,
        };
        // Forward slashes, as Qt's own file dialogs give. WorldEd keys per-project
        // settings (such as which cell thumbnails to show) by the exact path text,
        // so a backslash path would not match what the wizard wrote.
        info.ArgumentList.Add(PzToolsSettings.ToQtPath(file));
        return info;
    }
}
