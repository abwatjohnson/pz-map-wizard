namespace PzMapWizard.Core.RealPlace;

/// <summary>
/// Turns OpenStreetMap features into a <see cref="PlaceTerrain"/>. Features
/// are painted in layers, so later layers win: land use and nature areas,
/// then water, then roads and paths, then building plots.
/// </summary>
public static class TerrainBuilder
{
    public static PlaceTerrain Build(PlaceArea area, IReadOnlyList<OsmFeature> features)
    {
        var t = new PlaceTerrain(area);
        var painter = new Painter(t);

        // 1. Areas of land: fields, parks, woods, sand.
        foreach (var f in features.Where(f => f.IsArea && !IsWaterArea(f) && f.Tag("building") is null))
        {
            var look = AreaLook(f);
            if (look is not null)
                painter.FillArea(f, look.Value.Ground, look.Value.Veg);
        }

        // 2. Water: lakes, ponds, river areas, then river and stream lines.
        foreach (var f in features.Where(f => f.IsArea && IsWaterArea(f)))
            painter.FillArea(f, Ground.Water, Vegetation.None);
        foreach (var f in features.Where(f => !f.IsArea && f.Tag("waterway") is { } w && f.Tag("tunnel") is null or "no"))
        {
            var width = f.Tag("waterway") switch
            {
                "river" => 14.0,
                "canal" => 8.0,
                "stream" => 3.0,
                "ditch" or "drain" => 2.0,
                _ => 0.0,
            };
            if (width > 0)
                painter.StrokeLine(f, width, Ground.Water);
        }

        // 3. Roads and paths, smallest first so main roads sit on top at junctions.
        var roads = features
            .Where(f => !f.IsArea && f.Tag("highway") is not null && f.Tag("tunnel") is null or "no")
            .Select(f => (Feature: f, Style: RoadStyle(f)))
            .Where(r => r.Style is not null)
            .OrderBy(r => r.Style!.Value.Width)
            .ToList();
        foreach (var (f, style) in roads)
        {
            painter.StrokeLine(f, style!.Value.Width, style.Value.Ground);
            t.RoadCount++;
        }
        foreach (var f in features.Where(f => f.IsArea && f.Tag("highway") is "pedestrian" or "footway"))
            painter.FillArea(f, Ground.PavingStone, Vegetation.None);

        // 4. Real buildings: a light paved plot where a BuildingEd building can go.
        var points = features.Where(f => !f.IsArea && f.Outer.Count == 1 && f.Outer[0].Count == 1
                                          && (f.Tag("shop") is not null || f.Tag("amenity") is not null)).ToList();
        foreach (var f in features.Where(f => f.IsArea && f.Tag("building") is { } b && b != "no"))
        {
            var painted = painter.FillArea(f, Ground.PavingStone, Vegetation.None, building: true);
            if (painted.Count > 0)
                t.Buildings.Add(Footprint(f, painted, points, area));
        }

        // 5. Single trees, on grass only.
        foreach (var f in features.Where(f => !f.IsArea && f.Has("natural", "tree")))
            painter.Tree(f.Outer[0][0]);
        foreach (var f in features.Where(f => !f.IsArea && f.Has("natural", "tree_row")))
            painter.StrokeVegetation(f, 2.0, Vegetation.Trees);

        return t;
    }

    private static BuildingFootprint Footprint(OsmFeature f, List<(int X, int Y)> squares, List<OsmFeature> points, PlaceArea area)
    {
        var minX = squares.Min(p => p.X);
        var minY = squares.Min(p => p.Y);
        var w = squares.Max(p => p.X) - minX + 1;
        var h = squares.Max(p => p.Y) - minY + 1;
        var fill = Math.Round(squares.Count / (double)(w * h), 2);

        // A shop or service point inside the outline says what the building is.
        var inside = new HashSet<(int, int)>(squares);
        var point = points.FirstOrDefault(p =>
        {
            var (px, py) = area.ToSquares(p.Outer[0][0]);
            return inside.Contains(((int)Math.Floor(px), (int)Math.Floor(py)));
        });
        // A shop or service inside is more specific than the building type ("retail").
        var kind = (point is null ? null : BuildingKind(point)) ?? BuildingKind(f);

        int? storeys = null;
        if (int.TryParse(f.Tag("building:levels"), System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out var levels) && levels > 0)
            storeys = Math.Min(levels, 3);
        var name = f.Tag("name") ?? point?.Tag("name");
        return new BuildingFootprint(minX, minY, w, h, fill, kind, storeys, name, f.Tag("building") ?? "yes");
    }

    /// <summary>The pzagent building kind for OpenStreetMap tags, or null when they don't say.</summary>
    internal static string? BuildingKind(OsmFeature f)
    {
        switch (f.Tag("amenity"))
        {
            case "fuel": return "gasstation";
            case "restaurant" or "fast_food" or "cafe": return "diner";
            case "bank": return "bank";
            case "police": return "police";
            case "pharmacy": return "store";
        }
        switch (f.Tag("shop"))
        {
            case null: break;
            case "supermarket" or "grocery" or "greengrocer": return "grocery";
            case "car_repair" or "car" or "tyres" or "car_parts": return "mechanic";
            default: return "store";
        }
        return f.Tag("building") switch
        {
            "house" or "detached" or "semidetached_house" or "terrace" or "bungalow" or "residential" => "house",
            "barn" or "farm_auxiliary" or "stable" => "barn",
            "cabin" or "hut" => "cabin",
            "static_caravan" => "trailer",
            "retail" or "kiosk" => "store",
            "supermarket" => "grocery",
            _ => null,
        };
    }

    private static bool IsWaterArea(OsmFeature f) =>
        f.Has("natural", "water") || f.Has("natural", "bay") || f.Has("waterway", "riverbank")
        || f.Has("waterway", "dock") || f.Has("landuse", "reservoir") || f.Has("landuse", "basin")
        || f.Has("leisure", "swimming_pool");

    /// <summary>How a land area looks, or null to leave the default grass.</summary>
    internal static (Ground Ground, Vegetation Veg)? AreaLook(OsmFeature f)
    {
        switch (f.Tag("natural"))
        {
            case "wood": return (Ground.DarkGrass, Vegetation.DenseTrees);
            case "scrub" or "heath": return (Ground.DarkGrass, Vegetation.Bushes);
            case "grassland": return (Ground.MediumGrass, Vegetation.LongGrass);
            case "wetland": return (Ground.DarkGrass, Vegetation.Shoreline);
            case "sand" or "beach": return (Ground.Sand, Vegetation.None);
            case "bare_rock" or "scree" or "shingle": return (Ground.GravelDirt, Vegetation.None);
        }
        switch (f.Tag("landuse"))
        {
            case "forest": return (Ground.DarkGrass, Vegetation.DenseTrees);
            case "meadow": return (Ground.MediumGrass, Vegetation.LongGrass);
            case "grass" or "village_green" or "recreation_ground": return (Ground.LightGrass, Vegetation.ShortGrass);
            case "farmland": return (Ground.DirtGrass, Vegetation.None);
            case "orchard" or "vineyard": return (Ground.MediumGrass, Vegetation.FewTrees);
            case "cemetery": return (Ground.MediumGrass, Vegetation.ShortGrass);
            case "farmyard": return (Ground.Dirt, Vegetation.None);
            case "construction" or "brownfield" or "landfill" or "quarry": return (Ground.Dirt, Vegetation.None);
            case "industrial" or "railway": return (Ground.MediumAsphalt, Vegetation.None);
        }
        switch (f.Tag("leisure"))
        {
            case "park" or "garden": return (Ground.LightGrass, Vegetation.FewTrees);
            case "pitch" or "golf_course" or "playground": return (Ground.LightGrass, Vegetation.None);
            case "nature_reserve": return (Ground.DarkGrass, Vegetation.Trees);
        }
        if (f.Has("amenity", "parking"))
            return (Ground.MediumAsphalt, Vegetation.None);
        return null;
    }

    /// <summary>Road width in metres and surface, or null for things that aren't drawn (proposed roads, rail).</summary>
    internal static (double Width, Ground Ground)? RoadStyle(OsmFeature f)
    {
        var unpaved = f.Tag("surface") is "unpaved" or "dirt" or "gravel" or "ground" or "grass" or "compacted" or "sand";
        (double, Ground)? style = f.Tag("highway") switch
        {
            "motorway" or "trunk" => (16.0, Ground.DarkAsphalt),
            "motorway_link" or "trunk_link" or "primary" => (12.0, Ground.DarkAsphalt),
            "primary_link" or "secondary" => (10.0, Ground.DarkAsphalt),
            "secondary_link" or "tertiary" or "tertiary_link" => (9.0, Ground.DarkAsphalt),
            "residential" or "unclassified" or "living_street" or "road" => (7.0, Ground.DarkAsphalt),
            "service" => (4.0, Ground.MediumAsphalt),
            "track" => (3.0, Ground.GravelDirt),
            "pedestrian" => (5.0, Ground.PavingStone),
            "footway" or "cycleway" or "steps" => (2.0, Ground.LightAsphalt),
            "path" or "bridleway" => (2.0, Ground.Dirt),
            _ => null,
        };
        if (style is { } s && unpaved && s.Item2 is Ground.DarkAsphalt or Ground.MediumAsphalt or Ground.LightAsphalt)
            return (s.Item1, Ground.GravelDirt);
        return style;
    }

    private sealed class Painter
    {
        private readonly PlaceTerrain _t;
        private readonly PlaceArea _a;

        public Painter(PlaceTerrain t)
        {
            _t = t;
            _a = t.Area;
        }

        private void Set(int x, int y, Ground g, Vegetation? v, bool building = false)
        {
            if (x < 0 || y < 0 || x >= _t.Width || y >= _t.Height)
                return;
            var i = x + y * _t.Width;
            _t.GroundMap[i] = g;
            if (building)
                _t.BuildingMap[i] = true;
            else if (g is not Ground.PavingStone)
                _t.BuildingMap[i] = false;
            // Trees and grass only grow on grass; anything else clears them.
            if (!TerrainColours.IsGrass(g))
                _t.VegetationMap[i] = Vegetation.None;
            else if (v is { } veg)
                _t.VegetationMap[i] = veg;
        }

        /// <summary>Fills an area's rings with the even-odd rule, so inner rings become holes.</summary>
        public List<(int X, int Y)> FillArea(OsmFeature f, Ground g, Vegetation v, bool building = false)
        {
            var painted = new List<(int X, int Y)>();
            var rings = f.Outer.Concat(f.Inner)
                .Select(r => r.Select(_a.ToSquares).ToArray())
                .Where(r => r.Length >= 3)
                .ToList();
            if (rings.Count == 0)
                return painted;
            var minY = Math.Max(0, (int)Math.Floor(rings.Min(r => r.Min(p => p.Y))));
            var maxY = Math.Min(_t.Height - 1, (int)Math.Ceiling(rings.Max(r => r.Max(p => p.Y))));
            var crossings = new List<double>();
            for (var y = minY; y <= maxY; y++)
            {
                var sy = y + 0.5;
                crossings.Clear();
                foreach (var ring in rings)
                {
                    for (var i = 0; i < ring.Length; i++)
                    {
                        var (x1, y1) = ring[i];
                        var (x2, y2) = ring[(i + 1) % ring.Length];
                        if ((y1 <= sy && y2 > sy) || (y2 <= sy && y1 > sy))
                            crossings.Add(x1 + (sy - y1) / (y2 - y1) * (x2 - x1));
                    }
                }
                crossings.Sort();
                for (var k = 0; k + 1 < crossings.Count; k += 2)
                {
                    var from = Math.Max(0, (int)Math.Ceiling(crossings[k] - 0.5));
                    var to = Math.Min(_t.Width - 1, (int)Math.Floor(crossings[k + 1] - 0.5));
                    for (var x = from; x <= to; x++)
                    {
                        Set(x, y, g, v, building);
                        painted.Add((x, y));
                    }
                }
            }
            return painted;
        }

        /// <summary>Paints a line of the given width in metres (at least one square wide).</summary>
        public void StrokeLine(OsmFeature f, double widthMetres, Ground g) =>
            Stroke(f, widthMetres, (x, y) => Set(x, y, g, Vegetation.None));

        public void StrokeVegetation(OsmFeature f, double widthMetres, Vegetation v) =>
            Stroke(f, widthMetres, (x, y) =>
            {
                if (x >= 0 && y >= 0 && x < _t.Width && y < _t.Height && TerrainColours.IsGrass(_t.GroundAt(x, y)))
                    _t.VegetationMap[x + y * _t.Width] = v;
            });

        private void Stroke(OsmFeature f, double widthMetres, Action<int, int> plot)
        {
            var half = Math.Max(0.5, widthMetres / _a.MetresPerSquare / 2.0);
            foreach (var line in f.Outer)
            {
                var pts = line.Select(_a.ToSquares).ToArray();
                for (var i = 0; i + 1 < pts.Length; i++)
                    Segment(pts[i], pts[i + 1], half, plot);
            }
        }

        private void Segment((double X, double Y) a, (double X, double Y) b, double half, Action<int, int> plot)
        {
            var minX = Math.Max(0, (int)Math.Floor(Math.Min(a.X, b.X) - half));
            var maxX = Math.Min(_t.Width - 1, (int)Math.Ceiling(Math.Max(a.X, b.X) + half));
            var minY = Math.Max(0, (int)Math.Floor(Math.Min(a.Y, b.Y) - half));
            var maxY = Math.Min(_t.Height - 1, (int)Math.Ceiling(Math.Max(a.Y, b.Y) + half));
            if (minX > maxX || minY > maxY)
                return;
            var dx = b.X - a.X;
            var dy = b.Y - a.Y;
            var len2 = dx * dx + dy * dy;
            var half2 = half * half;
            for (var y = minY; y <= maxY; y++)
            {
                for (var x = minX; x <= maxX; x++)
                {
                    var px = x + 0.5 - a.X;
                    var py = y + 0.5 - a.Y;
                    var tt = len2 == 0 ? 0 : Math.Clamp((px * dx + py * dy) / len2, 0, 1);
                    var ex = px - tt * dx;
                    var ey = py - tt * dy;
                    if (ex * ex + ey * ey <= half2)
                        plot(x, y);
                }
            }
        }

        public void Tree(LatLon p)
        {
            var (fx, fy) = _a.ToSquares(p);
            var x = (int)Math.Floor(fx);
            var y = (int)Math.Floor(fy);
            if (x < 0 || y < 0 || x >= _t.Width || y >= _t.Height)
                return;
            if (TerrainColours.IsGrass(_t.GroundAt(x, y)) && !_t.IsBuilding(x, y))
                _t.VegetationMap[x + y * _t.Width] = Vegetation.Trees;
        }
    }
}
