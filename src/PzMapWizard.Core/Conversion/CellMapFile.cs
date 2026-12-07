using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace PzMapWizard.Core.Conversion;

/// <summary>
/// A TileZed cell map (.tmx) with CSV layers, as PZ Reverse Mapper and the
/// tools write them. Reads which tiles sit on each square and can take whole
/// tile sets out of the map while leaving everything else byte for byte.
/// </summary>
public sealed partial class CellMapFile
{
    public sealed record TileSet(int FirstGid, string Name);

    /// <summary>One CSV layer: its level (from the "N_" name prefix; none means 0) and its tile ids.</summary>
    public sealed record Layer(string Name, int Level, int[] Gids);

    [GeneratedRegex("<map [^>]*\\swidth=\"(\\d+)\"[^>]*\\sheight=\"(\\d+)\"")]
    private static partial Regex MapSize();

    [GeneratedRegex("<tileset firstgid=\"(\\d+)\" name=\"([^\"]+)\"")]
    private static partial Regex TileSetTag();

    [GeneratedRegex("<layer name=\"([^\"]+)\"[^>]*>\\s*<data encoding=\"csv\">(.*?)</data>", RegexOptions.Singleline)]
    private static partial Regex CsvLayer();

    [GeneratedRegex("^(-?\\d+)_")]
    private static partial Regex LevelPrefix();

    public string Text { get; private set; }
    public int Width { get; }
    public int Height { get; }
    public IReadOnlyList<TileSet> TileSets { get; private set; }
    public IReadOnlyList<Layer> Layers { get; private set; }

    private CellMapFile(string text)
    {
        Text = text;
        var size = MapSize().Match(text);
        if (!size.Success)
            throw new InvalidDataException("This doesn't look like a TileZed map: it has no <map> size.");
        Width = int.Parse(size.Groups[1].Value, CultureInfo.InvariantCulture);
        Height = int.Parse(size.Groups[2].Value, CultureInfo.InvariantCulture);
        TileSets = ReadTileSets(text);
        Layers = ReadLayers(text, Width * Height);
    }

    public static CellMapFile Load(string path) => Parse(File.ReadAllText(path));

    public static CellMapFile Parse(string text) => new(text.TrimStart('﻿'));

    public void Save(string path) =>
        File.WriteAllText(path, Text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

    /// <summary>The tile name for a tile id, such as "fixtures_doors_01_4", or null for an empty id.</summary>
    public string? TileName(int gid)
    {
        if (gid <= 0)
            return null;
        TileSet? owner = null;
        foreach (var set in TileSets)
        {
            if (set.FirstGid > gid)
                break;
            owner = set;
        }
        return owner is null ? null : $"{owner.Name}_{gid - owner.FirstGid}";
    }

    /// <summary>True when any layer has a tile on the square.</summary>
    public bool HasTile(int x, int y)
    {
        var index = y * Width + x;
        return Layers.Any(layer => layer.Gids[index] > 0);
    }

    /// <summary>The tile names on one square, by level, sorted so two maps can be compared.</summary>
    public SortedDictionary<int, List<string>> SquareTiles(int x, int y)
    {
        var index = y * Width + x;
        var result = new SortedDictionary<int, List<string>>();
        foreach (var layer in Layers)
        {
            var name = TileName(layer.Gids[index]);
            if (name is null)
                continue;
            if (!result.TryGetValue(layer.Level, out var list))
                result[layer.Level] = list = new List<string>();
            list.Add(name);
        }
        foreach (var list in result.Values)
            list.Sort(StringComparer.Ordinal);
        return result;
    }

    /// <summary>
    /// Takes the named tile sets out of the map: their tiles become empty and
    /// their &lt;tileset&gt; entries go. Returns the squares that lost a tile.
    /// </summary>
    public IReadOnlyList<(int X, int Y)> RemoveTileSets(IReadOnlyCollection<string> names)
    {
        var doomed = TileSets
            .Select((set, i) => (set, end: i + 1 < TileSets.Count ? TileSets[i + 1].FirstGid : int.MaxValue))
            .Where(t => names.Contains(t.set.Name))
            .ToList();
        if (doomed.Count == 0)
            return Array.Empty<(int, int)>();

        bool Doomed(int gid) => doomed.Any(d => gid >= d.set.FirstGid && gid < d.end);

        var touched = new HashSet<(int, int)>();
        var text = CsvLayer().Replace(Text, match =>
        {
            var csv = match.Groups[2];
            var parts = csv.Value.Split(',');
            for (var i = 0; i < parts.Length; i++)
            {
                var trimmed = parts[i].Trim();
                if (trimmed.Length == 0 || !int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out var gid) || !Doomed(gid))
                    continue;
                parts[i] = parts[i].Replace(trimmed, "0", StringComparison.Ordinal);
                touched.Add((i % Width, i / Width));
            }
            var start = csv.Index - match.Index;
            return match.Value[..start] + string.Join(',', parts) + match.Value[(start + csv.Length)..];
        });

        foreach (var (set, _) in doomed)
        {
            var tag = new Regex(
                "[ \\t]*<tileset firstgid=\"" + set.FirstGid + "\" name=\"" + Regex.Escape(set.Name) +
                "\"(?:[^>]*/>|.*?</tileset>)\\r?\\n?",
                RegexOptions.Singleline);
            text = tag.Replace(text, "", 1);
        }

        Text = text;
        TileSets = ReadTileSets(text);
        Layers = ReadLayers(text, Width * Height);
        return touched.ToList();
    }

    private static List<TileSet> ReadTileSets(string text) =>
        TileSetTag().Matches(text)
            .Select(m => new TileSet(int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), m.Groups[2].Value))
            .OrderBy(s => s.FirstGid)
            .ToList();

    private static List<Layer> ReadLayers(string text, int squares)
    {
        var layers = new List<Layer>();
        foreach (Match match in CsvLayer().Matches(text))
        {
            var name = match.Groups[1].Value;
            var prefix = LevelPrefix().Match(name);
            var level = prefix.Success ? int.Parse(prefix.Groups[1].Value, CultureInfo.InvariantCulture) : 0;
            var gids = new int[squares];
            var i = 0;
            foreach (var part in match.Groups[2].Value.Split(','))
            {
                var trimmed = part.Trim();
                if (trimmed.Length == 0)
                    continue;
                if (i >= squares)
                    break;
                // Tiled stores flip flags in the top bits; the tools never set them, but mask them anyway.
                gids[i++] = (int)(uint.Parse(trimmed, CultureInfo.InvariantCulture) & 0x1FFFFFFF);
            }
            layers.Add(new Layer(name, level, gids));
        }
        return layers;
    }
}
