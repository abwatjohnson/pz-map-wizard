using System.Text.Json;

namespace PzMapWizard.Core.RealPlace;

/// <summary>A point on Earth in degrees.</summary>
public readonly record struct LatLon(double Lat, double Lon);

/// <summary>
/// One OpenStreetMap feature with its shape: a line (road, river), a single
/// point (a tree) or an area made of rings (a park, a lake, a building).
/// Area rings are already joined and closed; for areas, inner rings are holes.
/// </summary>
public sealed record OsmFeature(
    IReadOnlyDictionary<string, string> Tags,
    IReadOnlyList<IReadOnlyList<LatLon>> Outer,
    IReadOnlyList<IReadOnlyList<LatLon>> Inner,
    bool IsArea)
{
    public string? Tag(string key) => Tags.TryGetValue(key, out var v) ? v : null;

    public bool Has(string key, string value) => Tag(key) == value;
}

/// <summary>
/// Reads the JSON that the Overpass API returns for "out geom" queries:
/// nodes with lat/lon, ways with a geometry list, and relations whose member
/// ways carry their own geometry. Multipolygon relations are joined into
/// closed rings.
/// </summary>
public static class OverpassJson
{
    public static IReadOnlyList<OsmFeature> Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var features = new List<OsmFeature>();
        if (!doc.RootElement.TryGetProperty("elements", out var elements))
            return features;

        foreach (var e in elements.EnumerateArray())
        {
            var type = e.GetProperty("type").GetString();
            var tags = ReadTags(e);
            switch (type)
            {
                case "node" when tags.Count > 0 && e.TryGetProperty("lat", out var lat):
                    var point = new LatLon(lat.GetDouble(), e.GetProperty("lon").GetDouble());
                    features.Add(new OsmFeature(tags, new[] { new[] { point } }, Array.Empty<LatLon[]>(), false));
                    break;
                case "way" when tags.Count > 0:
                    var line = ReadGeometry(e);
                    if (line.Count < 2)
                        break;
                    var closed = line.Count >= 4 && line[0] == line[^1];
                    var area = closed && LooksLikeArea(tags);
                    features.Add(new OsmFeature(tags, new[] { line }, Array.Empty<LatLon[]>(), area));
                    break;
                case "relation" when tags.Count > 0:
                    var kind = tags.TryGetValue("type", out var t) ? t : "";
                    if (kind != "multipolygon")
                        break;
                    var outer = new List<List<LatLon>>();
                    var inner = new List<List<LatLon>>();
                    if (e.TryGetProperty("members", out var members))
                    {
                        foreach (var m in members.EnumerateArray())
                        {
                            if (m.GetProperty("type").GetString() != "way")
                                continue;
                            var geometry = ReadGeometry(m);
                            if (geometry.Count < 2)
                                continue;
                            var role = m.TryGetProperty("role", out var r) ? r.GetString() : "";
                            (role == "inner" ? inner : outer).Add(geometry);
                        }
                    }
                    var outerRings = JoinRings(outer);
                    if (outerRings.Count > 0)
                        features.Add(new OsmFeature(tags, outerRings, JoinRings(inner), true));
                    break;
            }
        }
        return features;
    }

    private static Dictionary<string, string> ReadTags(JsonElement e)
    {
        var tags = new Dictionary<string, string>(StringComparer.Ordinal);
        if (e.TryGetProperty("tags", out var t))
            foreach (var p in t.EnumerateObject())
                tags[p.Name] = p.Value.GetString() ?? "";
        return tags;
    }

    private static List<LatLon> ReadGeometry(JsonElement e)
    {
        var points = new List<LatLon>();
        if (!e.TryGetProperty("geometry", out var g) || g.ValueKind != JsonValueKind.Array)
            return points;
        foreach (var p in g.EnumerateArray())
        {
            // Overpass writes null for nodes outside the query box in some outputs.
            if (p.ValueKind != JsonValueKind.Object)
                continue;
            points.Add(new LatLon(p.GetProperty("lat").GetDouble(), p.GetProperty("lon").GetDouble()));
        }
        return points;
    }

    /// <summary>Closed ways with these tags are areas; other closed ways (a roundabout, a fence) stay lines.</summary>
    internal static bool LooksLikeArea(IReadOnlyDictionary<string, string> tags)
    {
        if (tags.TryGetValue("area", out var a))
            return a == "yes";
        if (tags.ContainsKey("building") || tags.ContainsKey("landuse") || tags.ContainsKey("leisure")
            || tags.ContainsKey("amenity") || tags.ContainsKey("place"))
            return true;
        if (tags.TryGetValue("natural", out var n))
            return n is not ("tree_row" or "coastline" or "cliff" or "ridge");
        if (tags.TryGetValue("waterway", out var w))
            return w is "riverbank" or "dock" or "boatyard";
        return false;
    }

    /// <summary>Joins way pieces that share end points into closed rings. Pieces that never close are dropped.</summary>
    internal static List<IReadOnlyList<LatLon>> JoinRings(List<List<LatLon>> pieces)
    {
        var rings = new List<IReadOnlyList<LatLon>>();
        var open = new List<List<LatLon>>();
        foreach (var piece in pieces)
        {
            if (piece.Count >= 4 && piece[0] == piece[^1])
                rings.Add(piece);
            else
                open.Add(new List<LatLon>(piece));
        }

        while (open.Count > 0)
        {
            var ring = open[0];
            open.RemoveAt(0);
            var grew = true;
            while (ring[0] != ring[^1] && grew)
            {
                grew = false;
                for (var i = 0; i < open.Count; i++)
                {
                    var p = open[i];
                    if (p[0] == ring[^1]) ring.AddRange(p.Skip(1));
                    else if (p[^1] == ring[^1]) ring.AddRange(Enumerable.Reverse(p).Skip(1));
                    else if (p[^1] == ring[0]) ring.InsertRange(0, p.Take(p.Count - 1));
                    else if (p[0] == ring[0]) ring.InsertRange(0, Enumerable.Reverse(p).Take(p.Count - 1));
                    else continue;
                    open.RemoveAt(i);
                    grew = true;
                    break;
                }
            }
            if (ring.Count >= 4 && ring[0] == ring[^1])
                rings.Add(ring);
        }
        return rings;
    }
}
