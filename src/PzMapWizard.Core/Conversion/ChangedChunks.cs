namespace PzMapWizard.Core.Conversion;

/// <summary>What one converted cell holds compared with the game's own map.</summary>
/// <param name="Selected">Chunks (index x + y * 32) to export; the game's own map shows everywhere else.</param>
/// <param name="WithContent">Chunks where the old map has any tiles.</param>
/// <param name="SmallChanges">Chunks with a few differences, left as the game's own map.</param>
/// <param name="HasVanillaCell">False when the game has no map here, so the whole old map is kept.</param>
public sealed record ChunkSelection(
    IReadOnlyList<int> Selected,
    int WithContent,
    int SmallChanges,
    bool HasVanillaCell)
{
    public bool IsEmpty => Selected.Count == 0;
    public bool IsWholeCell => Selected.Count == Build42Lots.ChunksPerSide * Build42Lots.ChunksPerSide;
}

/// <summary>How many squares differ from the game's map in each chunk (index x + y * 32) of one cell.</summary>
public sealed record ChunkChanges(int[] ChangedSquares, int WithContent, bool HasVanillaCell);

/// <summary>
/// Finds the parts of a converted old map that the mod actually changed.
/// </summary>
/// <remarks>
/// Old maps replaced whole 300x300 cells, so they carry a copy of the
/// Build 41 town around the mod's own work. Exporting all of it would paste
/// that old copy over the Build 42 town. Instead each 8x8 chunk is compared
/// with the game's current map, and only chunks where a good part of the
/// squares differ are kept. PZWorldEd exports just those chunks (its Partial
/// Chunks feature), and the game shows its own map everywhere else.
/// </remarks>
public static class ChangedChunks
{
    /// <summary>
    /// A chunk is kept when at least this many of its 64 squares differ. Half a
    /// chunk separates real changes (a building, a dock) from the small tidy-ups
    /// the game's own map got between builds (a moved bin, a new kerb).
    /// </summary>
    public const int MinChangedSquares = 32;

    private const int ChunksPerCell = Build42Lots.ChunksPerSide * Build42Lots.ChunksPerSide;

    /// <summary>Counts, for each chunk of a converted cell, how many squares differ from the game's map.</summary>
    public static ChunkChanges Measure(CellMapFile converted, Build42Lots? vanilla)
    {
        if (converted.Width != Build42Lots.CellSize || converted.Height != Build42Lots.CellSize)
            throw new InvalidDataException(
                $"The cell map is {converted.Width}x{converted.Height}; it needs to be 256x256 (the Build 42 grid).");

        var changedSquares = new int[ChunksPerCell];
        var withContent = 0;
        const int n = Build42Lots.ChunksPerSide;
        const int size = Build42Lots.ChunkSize;

        for (var cy = 0; cy < n; cy++)
        {
            for (var cx = 0; cx < n; cx++)
            {
                var hasContent = false;
                for (var y = 0; y < size && !hasContent; y++)
                    for (var x = 0; x < size && !hasContent; x++)
                        hasContent = converted.HasTile(cx * size + x, cy * size + y);
                if (!hasContent)
                    continue;
                withContent++;

                if (vanilla is null)
                {
                    changedSquares[cx + cy * n] = size * size;
                    continue;
                }

                // Only squares the old map covers count: along the edge of an old
                // 300-square cell a chunk is partly outside it, and those squares
                // are empty because the old map says nothing about them.
                var theirs = vanilla.ReadChunk(cx, cy);
                var changed = 0;
                for (var y = 0; y < size; y++)
                {
                    for (var x = 0; x < size; x++)
                    {
                        var ours = converted.SquareTiles(cx * size + x, cy * size + y);
                        if (ours.Count > 0 && !SameSquare(ours, theirs, x, y))
                            changed++;
                    }
                }

                changedSquares[cx + cy * n] = changed;
            }
        }

        return new ChunkChanges(changedSquares, withContent, vanilla is not null);
    }

    /// <summary>Picks the chunks to keep in a single cell.</summary>
    public static ChunkSelection Find(CellMapFile converted, Build42Lots? vanilla) =>
        Select(new Dictionary<(int, int), ChunkChanges> { [(0, 0)] = Measure(converted, vanilla) })[(0, 0)];

    /// <summary>
    /// Picks the chunks to keep from the number of changed squares in each:
    /// chunks with a real change, plus any changed chunk right next to one (so a
    /// building that pokes a few squares into the next chunk isn't cut off).
    /// Isolated small differences are left as the game's own map.
    /// </summary>
    public static Dictionary<(int X, int Y), ChunkSelection> Select(IReadOnlyDictionary<(int X, int Y), ChunkChanges> cells)
    {
        const int n = Build42Lots.ChunksPerSide;
        // Work in world chunk positions so a change at a cell's edge reaches into the next cell.
        var strong = new HashSet<(int, int)>();
        foreach (var ((cellX, cellY), changes) in cells)
            for (var i = 0; i < changes.ChangedSquares.Length; i++)
                if (changes.ChangedSquares[i] >= MinChangedSquares)
                    strong.Add((cellX * n + i % n, cellY * n + i / n));

        var result = new Dictionary<(int, int), ChunkSelection>();
        foreach (var ((cellX, cellY), changes) in cells)
        {
            var selected = new List<int>();
            var small = 0;
            for (var i = 0; i < changes.ChangedSquares.Length; i++)
            {
                if (changes.ChangedSquares[i] == 0)
                    continue;
                int wx = cellX * n + i % n, wy = cellY * n + i / n;
                var keep = strong.Contains((wx, wy));
                for (var dy = -1; dy <= 1 && !keep; dy++)
                    for (var dx = -1; dx <= 1 && !keep; dx++)
                        keep = strong.Contains((wx + dx, wy + dy));
                if (keep)
                    selected.Add(i);
                else
                    small++;
            }
            result[(cellX, cellY)] = new ChunkSelection(selected, changes.WithContent, small, changes.HasVanillaCell);
        }
        return result;
    }

    private static bool SameSquare(
        SortedDictionary<int, List<string>> ours,
        Dictionary<(int X, int Y, int Level), string[]> theirs,
        int x, int y)
    {
        var levels = new HashSet<int>(ours.Keys);
        foreach (var key in theirs.Keys)
            if (key.X == x && key.Y == y)
                levels.Add(key.Level);

        foreach (var level in levels)
        {
            ours.TryGetValue(level, out var a);
            theirs.TryGetValue((x, y, level), out var b);
            var left = Comparable(a ?? Enumerable.Empty<string>());
            var right = Comparable(b ?? Enumerable.Empty<string>());
            if (!left.SetEquals(right))
                return false;
        }
        return true;
    }

    private static HashSet<string> Comparable(IEnumerable<string> tiles)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        foreach (var tile in tiles)
        {
            var key = ComparableTile(tile);
            if (key is not null)
                result.Add(key);
        }
        return result;
    }

    /// <summary>
    /// What a tile counts as when comparing old and new maps, or null when it
    /// doesn't count. Build 42 repainted and replanted the countryside with
    /// other variants, so grass of any shade, wild trees and bushes, grass
    /// tufts, vines and dirt marks don't count as a change the mod made.
    /// Sand, dirt, water, crops, hedges and everything built still do.
    /// </summary>
    internal static string? ComparableTile(string tile)
    {
        if (tile.Length == 0)
            return null;
        const string ground = "blends_natural_01_";
        if (tile.StartsWith(ground, StringComparison.Ordinal) &&
            int.TryParse(tile.AsSpan(ground.Length), out var index))
        {
            // The sheet has 16 tiles per kind: 0 sand, 1-3 grass from dark to light, 4 and on dirt.
            var kind = index / 16;
            return kind is >= 1 and <= 3 ? null : ground + "kind" + kind;
        }
        return IsWildPlant(tile) ? null : tile;
    }

    private static bool IsWildPlant(string tile) =>
        tile.StartsWith("vegetation_trees_", StringComparison.Ordinal) ||
        tile.StartsWith("vegetation_groundcover_", StringComparison.Ordinal) ||
        tile.StartsWith("vegetation_foliage_", StringComparison.Ordinal) ||
        tile.StartsWith("jumbo_tree", StringComparison.Ordinal) ||
        tile.StartsWith("blends_grassoverlays", StringComparison.Ordinal) ||
        tile.StartsWith("e_", StringComparison.Ordinal) ||
        tile.StartsWith("f_", StringComparison.Ordinal) ||
        tile.StartsWith("d_", StringComparison.Ordinal);
}
