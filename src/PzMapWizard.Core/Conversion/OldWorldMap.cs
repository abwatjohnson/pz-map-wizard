using System.Globalization;
using System.Xml.Linq;
using Clipper2Lib;

namespace PzMapWizard.Core.Conversion;

/// <summary>
/// Redraws an old map's mini map data (worldmap.xml) for Build 42.
/// Build 41 files describe the map in 300-square cells. Build 42 reads them as 256-square cells,
/// and refuses Build 41's worldmap.xml.bin outright, so every shape is cut along the new cell
/// edges and written again with positions measured from its new cell.
/// </summary>
public static class OldWorldMap
{
    public const int Build41CellSize = 300;
    public const int Build42CellSize = 256;

    /// <summary>The mini map files the game reads from a map folder, in the order it reads them.</summary>
    public static readonly string[] XmlFiles = ["worldmap-forest.xml", "worldmap.xml"];

    sealed record Feature(string Type, List<Path64> Rings, XElement? Properties);

    /// <summary>Converts one file. Returns the number of shapes written, 0 when there was nothing to write.</summary>
    public static int Convert(string build41Xml, string build42Xml)
    {
        var cells = new SortedDictionary<(int Y, int X), List<XElement>>();
        foreach (var feature in Read(XDocument.Load(build41Xml)))
            foreach (var (cell, element) in Cut(feature))
            {
                if (!cells.TryGetValue((cell.Y, cell.X), out var list))
                    cells[(cell.Y, cell.X)] = list = [];
                list.Add(element);
            }

        if (cells.Count == 0)
            return 0;

        var world = new XElement("world", new XAttribute("version", "1.0"));
        foreach (var ((y, x), features) in cells)
            world.Add(new XElement("cell", new XAttribute("x", x), new XAttribute("y", y), features));
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(build42Xml))!);
        new XDocument(new XDeclaration("1.0", "UTF-8", null), world).Save(build42Xml);
        return cells.Values.Sum(f => f.Count);
    }

    static IEnumerable<Feature> Read(XDocument doc)
    {
        foreach (var cell in doc.Root?.Elements("cell") ?? [])
        {
            long originX = Int(cell, "x") * (long)Build41CellSize;
            long originY = Int(cell, "y") * (long)Build41CellSize;
            foreach (var feature in cell.Elements("feature"))
            {
                var geometry = feature.Element("geometry");
                var type = (string?)geometry?.Attribute("type");
                if (geometry is null || type is null)
                    continue;
                var rings = geometry.Elements("coordinates")
                    .Select(c => new Path64(c.Elements("point")
                        .Select(p => new Point64(originX + Int(p, "x"), originY + Int(p, "y")))))
                    .Where(r => r.Count > 0)
                    .ToList();
                if (rings.Count > 0)
                    yield return new Feature(type, rings, feature.Element("properties"));
            }
        }
    }

    static IEnumerable<((int X, int Y) Cell, XElement Element)> Cut(Feature feature)
    {
        var bounds = Clipper.GetBounds(new Paths64(feature.Rings));
        for (var cy = FloorDiv(bounds.top); cy <= FloorDiv(bounds.bottom); cy++)
            for (var cx = FloorDiv(bounds.left); cx <= FloorDiv(bounds.right); cx++)
            {
                var rect = new Rect64(cx * (long)Build42CellSize, cy * (long)Build42CellSize,
                    (cx + 1) * (long)Build42CellSize, (cy + 1) * (long)Build42CellSize);
                foreach (var rings in CutToCell(feature, rect))
                    yield return ((cx, cy), Element(feature, rings, rect.left, rect.top));
            }
    }

    static IEnumerable<List<Path64>> CutToCell(Feature feature, Rect64 rect)
    {
        switch (feature.Type)
        {
            case "Point":
                var inside = feature.Rings[0].Where(p =>
                    p.X >= rect.left && p.X < rect.right && p.Y >= rect.top && p.Y < rect.bottom).ToList();
                if (inside.Count > 0)
                    yield return [new Path64(inside)];
                break;

            case "LineString":
                foreach (var line in Clipper.RectClipLines(rect, new Paths64(feature.Rings)))
                    if (line.Count >= 2)
                        yield return [line];
                break;

            case "Polygon":
                var clipper = new Clipper64();
                clipper.AddSubject(new Paths64(feature.Rings));
                clipper.AddClip(new Paths64 { rect.AsPath() });
                var tree = new PolyTree64();
                clipper.Execute(ClipType.Intersection, FillRule.EvenOdd, tree);
                foreach (var polygon in Polygons(tree))
                    yield return polygon;
                break;
        }
    }

    /// <summary>Each outer ring with the holes directly inside it; islands inside holes become shapes of their own.</summary>
    static IEnumerable<List<Path64>> Polygons(PolyPath64 parent)
    {
        for (var i = 0; i < parent.Count; i++)
        {
            var outer = (PolyPath64)parent[i];
            if (outer.Polygon is null || outer.Polygon.Count < 3)
                continue;
            var rings = new List<Path64> { outer.Polygon };
            for (var h = 0; h < outer.Count; h++)
            {
                var hole = (PolyPath64)outer[h];
                if (hole.Polygon is { Count: >= 3 })
                    rings.Add(hole.Polygon);
                foreach (var island in Polygons(hole))
                    yield return island;
            }
            yield return rings;
        }
    }

    static XElement Element(Feature feature, List<Path64> rings, long originX, long originY)
    {
        var geometry = new XElement("geometry", new XAttribute("type", feature.Type),
            rings.Select(ring => new XElement("coordinates", ring.Select(p => new XElement("point",
                new XAttribute("x", p.X - originX), new XAttribute("y", p.Y - originY))))));
        var element = new XElement("feature", geometry);
        if (feature.Properties is not null)
            element.Add(new XElement(feature.Properties));
        return element;
    }

    static int FloorDiv(long value) => (int)Math.Floor(value / (double)Build42CellSize);

    static int Int(XElement e, string name) =>
        int.TryParse((string?)e.Attribute(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;
}
