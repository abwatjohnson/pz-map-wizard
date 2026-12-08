using System.Globalization;
using System.Xml.Linq;
using Clipper2Lib;

namespace PzMapWizard.Core.Conversion;

/// <summary>
/// Redraws an old map's mini map data (worldmap.xml) for Build 42.
/// Build 41 files describe the map in 300-square cells. Build 42 reads them as 256-square cells,
/// and refuses Build 41's worldmap.xml.bin outright, so every shape is cut along the new cell
/// edges and written again with positions measured from its new cell.
/// The game only reads the .bin copy reliably: Build 42's XML reader stores each ring's length
/// doubled and fails on every shape, so a version 2 .bin is always written next to the XML.
/// </summary>
public static class OldWorldMap
{
    public const int Build41CellSize = 300;
    public const int Build42CellSize = 256;

    /// <summary>The mini map files the game reads from a map folder, in the order it reads them.</summary>
    public static readonly string[] XmlFiles = ["worldmap-forest.xml", "worldmap.xml"];

    sealed record Feature(string Type, List<Path64> Rings, XElement? Properties);

    /// <summary>
    /// Converts one file into <paramref name="build42Xml"/> and its .bin copy.
    /// Returns the number of shapes written, 0 when there was nothing to write.
    /// </summary>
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
        var doc = new XDocument(new XDeclaration("1.0", "UTF-8", null), world);
        doc.Save(build42Xml);
        WriteBinary(doc, build42Xml + ".bin");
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

    /// <summary>Writes the game's binary map format (IGMB version 2, 256-square cells) from a Build 42 XML document.</summary>
    internal static void WriteBinary(XDocument doc, string path)
    {
        var cells = doc.Root!.Elements("cell").ToDictionary(c => (X: Int(c, "x"), Y: Int(c, "y")));
        if (cells.Count == 0)
            throw new InvalidDataException("A world map needs at least one cell.");
        int minX = cells.Keys.Min(k => k.X), minY = cells.Keys.Min(k => k.Y);
        int width = cells.Keys.Max(k => k.X) - minX + 1, height = cells.Keys.Max(k => k.Y) - minY + 1;

        var strings = new List<string>();
        var index = new Dictionary<string, short>(StringComparer.Ordinal);
        short Str(string value)
        {
            if (!index.TryGetValue(value, out var i))
            {
                i = checked((short)strings.Count);
                index[value] = i;
                strings.Add(value);
            }
            return i;
        }

        using var body = new MemoryStream();
        using (var w = new BinaryWriter(body, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            for (var y = minY; y < minY + height; y++)
                for (var x = minX; x < minX + width; x++)
                {
                    if (!cells.TryGetValue((x, y), out var cell))
                    {
                        w.Write(-1);
                        continue;
                    }
                    var features = cell.Elements("feature").Where(f => f.Element("geometry") is not null).ToList();
                    w.Write(x);
                    w.Write(y);
                    w.Write(features.Count);
                    foreach (var feature in features)
                    {
                        var geometry = feature.Element("geometry")!;
                        var rings = geometry.Elements("coordinates").ToList();
                        w.Write(Str((string?)geometry.Attribute("type") ?? "Polygon"));
                        w.Write(checked((byte)rings.Count));
                        foreach (var ring in rings)
                        {
                            var points = ring.Elements("point").ToList();
                            w.Write(checked((short)points.Count));
                            foreach (var p in points)
                            {
                                w.Write(checked((short)Int(p, "x")));
                                w.Write(checked((short)Int(p, "y")));
                            }
                        }
                        var properties = feature.Element("properties")?.Elements("property").ToList() ?? [];
                        w.Write(checked((byte)properties.Count));
                        foreach (var property in properties)
                        {
                            w.Write(Str((string?)property.Attribute("name") ?? ""));
                            w.Write(Str((string?)property.Attribute("value") ?? ""));
                        }
                    }
                }
        }

        using var file = File.Create(path);
        using var o = new BinaryWriter(file);
        o.Write("IGMB"u8.ToArray());
        o.Write(2);
        o.Write(Build42CellSize);
        o.Write(width);
        o.Write(height);
        o.Write(strings.Count);
        foreach (var value in strings)
        {
            var bytes = System.Text.Encoding.UTF8.GetBytes(value);
            o.Write(checked((short)bytes.Length));
            o.Write(bytes);
        }
        body.Position = 0;
        body.CopyTo(file);
    }

    static int FloorDiv(long value) => (int)Math.Floor(value / (double)Build42CellSize);

    static int Int(XElement e, string name) =>
        int.TryParse((string?)e.Attribute(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;
}
