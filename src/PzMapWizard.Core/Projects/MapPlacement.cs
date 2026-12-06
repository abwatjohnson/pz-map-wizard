using System.Text;
using PzMapWizard.Core.Game;

namespace PzMapWizard.Core.Projects;

/// <summary>Helpers for choosing a new map's id and where it goes in the world.</summary>
public static class MapPlacement
{
    /// <summary>
    /// Turns a title such as "My Town 2" into a folder-safe id such as "MyTown2".
    /// Returns "" when the title has no usable letters.
    /// </summary>
    public static string IdFromTitle(string title)
    {
        var sb = new StringBuilder();
        var upperNext = true;
        foreach (var ch in title.Normalize(NormalizationForm.FormD))
        {
            if (ch is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9')
            {
                if (sb.Length == 0 && char.IsDigit(ch))
                    continue; // ids must start with a letter
                sb.Append(upperNext ? char.ToUpperInvariant(ch) : ch);
                upperNext = false;
            }
            else if (ch is ' ' or '-' or '_')
            {
                upperNext = true;
            }
            if (sb.Length == 64)
                break;
        }
        return sb.Length >= 2 ? sb.ToString() : "";
    }

    /// <summary>
    /// The first spot, scanning east of the vanilla map, where a map of this size
    /// clashes with nothing installed.
    /// </summary>
    public static CellPos SuggestOrigin(int width, int height, GameInstall? game, IEnumerable<string> modRoots)
    {
        var roots = modRoots.ToList();
        for (var y = 0; y < 200; y += Math.Max(height, 1))
        {
            for (var x = 100; x < 300; x += Math.Max(width, 1))
            {
                var origin = new CellPos(x, y);
                if (CellClashCheck.Find(MapCells.Footprint(origin, width, height), game, roots).Count == 0)
                    return origin;
            }
        }
        return new CellPos(100, 0);
    }
}
