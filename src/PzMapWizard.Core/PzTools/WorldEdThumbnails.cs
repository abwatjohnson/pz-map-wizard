using System.Text;

namespace PzMapWizard.Core.PzTools;

/// <summary>
/// PZWorldEd only draws a cell's preview picture once "Show Thumbnail" is ticked
/// for that cell. The choice is kept per project in &lt;config&gt;/thumbnails.txt:
/// <code>
/// version = 1
/// world
/// {
///     file = C:/path/MyTown.pzw
///     visibleCells = 0,0 1,0
/// }
/// </code>
/// Cell positions are relative to the project, not the game world.
/// </summary>
public static class WorldEdThumbnails
{
    public const string FileName = "thumbnails.txt";

    /// <summary>Turns thumbnails on for the given cells of a project, keeping every other entry.</summary>
    public static void Show(string configDirectory, string projectFile, IEnumerable<(int X, int Y)> cells)
    {
        var path = Path.Combine(configDirectory, FileName);
        var text = File.Exists(path) ? File.ReadAllText(path) : "";
        File.WriteAllText(path, Update(text, PzToolsSettings.ToQtPath(projectFile), cells));
    }

    internal static string Update(string text, string qtProjectPath, IEnumerable<(int X, int Y)> cells)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n').ToList();
        if (lines.Count > 0 && lines[^1].Length == 0)
            lines.RemoveAt(lines.Count - 1);
        if (!lines.Any(l => IsKey(l, "version", out _)))
            lines.Insert(0, "version = 1");

        // Find an existing world block for this project.
        int blockStart = -1, blockEnd = -1, cellsLine = -1;
        var existing = new List<string>();
        for (var i = 0; i < lines.Count; i++)
        {
            if (lines[i].Trim() != "world" || i + 1 >= lines.Count || lines[i + 1].Trim() != "{")
                continue;
            var end = lines.FindIndex(i + 2, l => l.Trim() == "}");
            if (end < 0)
                break;
            var isOurs = false;
            var found = -1;
            for (var j = i + 2; j < end; j++)
            {
                if (IsKey(lines[j], "file", out var file) && SamePath(file, qtProjectPath))
                    isOurs = true;
                if (IsKey(lines[j], "visibleCells", out _))
                    found = j;
            }
            if (isOurs)
            {
                blockStart = i;
                blockEnd = end;
                cellsLine = found;
                if (found >= 0 && IsKey(lines[found], "visibleCells", out var v))
                    existing.AddRange(v.Split(' ', StringSplitOptions.RemoveEmptyEntries));
                break;
            }
            i = end;
        }

        foreach (var (x, y) in cells)
        {
            var cell = $"{x},{y}";
            if (!existing.Contains(cell))
                existing.Add(cell);
        }
        var cellsText = $"    visibleCells = {string.Join(' ', existing)}";

        if (blockStart < 0)
        {
            lines.Add("world");
            lines.Add("{");
            lines.Add($"    file = {qtProjectPath}");
            lines.Add(cellsText);
            lines.Add("}");
        }
        else if (cellsLine >= 0)
            lines[cellsLine] = cellsText;
        else
            lines.Insert(blockEnd, cellsText);

        var sb = new StringBuilder();
        foreach (var line in lines)
            sb.Append(line).Append('\n');
        return sb.ToString();
    }

    private static bool IsKey(string line, string key, out string value)
    {
        value = "";
        var eq = line.IndexOf('=');
        if (eq < 0 || line[..eq].Trim() != key)
            return false;
        value = line[(eq + 1)..].Trim();
        return true;
    }

    // Windows paths ignore case; the tools always write forward slashes.
    private static bool SamePath(string a, string b) =>
        string.Equals(a.Replace('\\', '/'), b.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase);
}
