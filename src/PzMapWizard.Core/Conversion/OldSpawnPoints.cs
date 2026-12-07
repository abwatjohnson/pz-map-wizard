using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace PzMapWizard.Core.Conversion;

/// <summary>A spawn point at an absolute world square, for one profession.</summary>
public sealed record SpawnPoint(string Profession, int X, int Y, int Z);

/// <summary>Reads Build 41 spawnpoints.lua and writes the Build 42 form.</summary>
public static partial class OldSpawnPoints
{
    [GeneratedRegex(@"([A-Za-z_][A-Za-z0-9_]*)\s*=\s*\{((?:\s*\{[^{}]*\}\s*,?)*)\s*\}", RegexOptions.Singleline)]
    private static partial Regex ProfessionBlock();

    [GeneratedRegex(@"\{([^{}]*)\}")]
    private static partial Regex Entry();

    [GeneratedRegex(@"(worldX|worldY|posX|posY|posZ)\s*=\s*(-?\d+)")]
    private static partial Regex Field();

    /// <summary>
    /// Reads every spawn point. Build 41 files give a 300-square cell
    /// (worldX, worldY) and a square inside it (posX, posY); entries without
    /// worldX/worldY are already absolute.
    /// </summary>
    public static IReadOnlyList<SpawnPoint> Parse(string lua)
    {
        var points = new List<SpawnPoint>();
        foreach (Match block in ProfessionBlock().Matches(lua))
        {
            var profession = block.Groups[1].Value;
            foreach (Match entry in Entry().Matches(block.Groups[2].Value))
            {
                var values = Field().Matches(entry.Groups[1].Value)
                    .ToDictionary(m => m.Groups[1].Value, m => int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture));
                if (!values.TryGetValue("posX", out var x) || !values.TryGetValue("posY", out var y))
                    continue;
                x += values.GetValueOrDefault("worldX") * OldMaps.Build41CellSize;
                y += values.GetValueOrDefault("worldY") * OldMaps.Build41CellSize;
                points.Add(new SpawnPoint(profession, x, y, values.GetValueOrDefault("posZ")));
            }
        }
        return points;
    }

    /// <summary>
    /// Writes absolute positions only: the game still multiplies worldX/worldY
    /// by 300 in Build 42, so cell-relative points can't be trusted on the new grid.
    /// </summary>
    public static string ToLua(IEnumerable<SpawnPoint> points)
    {
        var sb = new StringBuilder("function SpawnPoints()\n    return {\n");
        foreach (var group in points.GroupBy(p => p.Profession))
        {
            sb.Append("        ").Append(group.Key).Append(" = {\n");
            foreach (var p in group)
                sb.Append(CultureInfo.InvariantCulture, $"            {{ posX = {p.X}, posY = {p.Y}, posZ = {p.Z} }},\n");
            sb.Append("        },\n");
        }
        sb.Append("    }\nend\n");
        return sb.ToString();
    }
}
