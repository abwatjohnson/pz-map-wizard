using System.Globalization;
using System.Text;
using System.Xml;

namespace PzMapWizard.Core.Buildings;

/// <summary>
/// Writes a <see cref="Building"/> as a BuildingEd .tbx file (format version 4,
/// the version BuildingEd itself saves). WorldEd places .tbx files directly as
/// lots, and BuildingEd opens them for editing.
/// </summary>
public static class TbxWriter
{
    public const int Version = 4;

    public static void Write(Building building, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, ToXml(building), new UTF8Encoding(false));
    }

    public static string ToXml(Building b)
    {
        // Tile entries and furniture are stored once and referred to by number:
        // entries count from 1 (0 means none), furniture from 0.
        var entries = new List<TileEntry>();
        string E(TileEntry? e)
        {
            if (e is null)
                return "0";
            var i = entries.IndexOf(e);
            if (i < 0)
            {
                entries.Add(e);
                i = entries.Count - 1;
            }
            return (i + 1).ToString(CultureInfo.InvariantCulture);
        }

        var furniture = new List<Furniture>();
        foreach (var f in b.Floors.SelectMany(f => f.Objects).OfType<FurnitureObject>())
            if (!furniture.Contains(f.Furniture))
                furniture.Add(f.Furniture);

        // Number every entry up front, in the order BuildingEd reads them.
        var buildingTiles = new[] { b.ExteriorWall, null, b.Door, b.DoorFrame, b.Window, b.Curtains, null, null,
                                    b.RoofCap, b.RoofSlope, b.RoofTop, null };
        foreach (var e in buildingTiles) E(e);
        foreach (var r in b.Rooms)
        {
            E(r.InteriorWall); E(r.InteriorWallTrim); E(r.Floor); E(r.Ceiling);
        }
        foreach (var o in b.Floors.SelectMany(f => f.Objects))
        {
            switch (o)
            {
                case DoorObject d: E(d.Door); E(d.Frame); break;
                case WindowObject w: E(w.Window); E(w.Curtains); break;
                case RoofObject r: E(r.Cap); E(r.Slope); E(r.Top); break;
            }
        }

        var sb = new StringBuilder();
        var settings = new XmlWriterSettings
        {
            Indent = true,
            IndentChars = " ",
            Encoding = new UTF8Encoding(false),
            OmitXmlDeclaration = true,
            NewLineChars = "\n",
        };
        sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n");
        using (var w = XmlWriter.Create(sb, settings))
        {
            w.WriteStartElement("building");
            w.WriteAttributeString("version", Version.ToString(CultureInfo.InvariantCulture));
            w.WriteAttributeString("width", b.Width.ToString(CultureInfo.InvariantCulture));
            w.WriteAttributeString("height", b.Height.ToString(CultureInfo.InvariantCulture));
            var names = new[] { "ExteriorWall", "ExteriorWallTrim", "Door", "DoorFrame", "Window", "Curtains",
                                "Shutters", "Stairs", "RoofCap", "RoofSlope", "RoofTop", "GrimeWall" };
            for (var i = 0; i < names.Length; i++)
                w.WriteAttributeString(names[i], E(buildingTiles[i]));

            foreach (var e in entries)
            {
                w.WriteStartElement("tile_entry");
                w.WriteAttributeString("category", e.Category);
                foreach (var (slot, tile) in e.Tiles)
                {
                    w.WriteStartElement("tile");
                    w.WriteAttributeString("enum", slot);
                    w.WriteAttributeString("tile", tile);
                    if (e.Offsets.TryGetValue(slot, out var off))
                        w.WriteAttributeString("offset", string.Create(CultureInfo.InvariantCulture, $"{off.X},{off.Y}"));
                    w.WriteEndElement();
                }
                w.WriteEndElement();
            }

            foreach (var f in furniture)
            {
                w.WriteStartElement("furniture");
                if (f.Corners)
                    w.WriteAttributeString("corners", "true");
                if (f.Layer is not null)
                    w.WriteAttributeString("layer", f.Layer);
                foreach (var orient in Enum.GetValues<Orient>())
                {
                    if (!f.Entries.TryGetValue(orient, out var tiles))
                        continue;
                    w.WriteStartElement("entry");
                    w.WriteAttributeString("orient", orient.ToString());
                    if (!f.Grime)
                        w.WriteAttributeString("grime", "false");
                    foreach (var (x, y, tile) in tiles.OrderBy(t => t.X).ThenBy(t => t.Y))
                    {
                        w.WriteStartElement("tile");
                        w.WriteAttributeString("x", x.ToString(CultureInfo.InvariantCulture));
                        w.WriteAttributeString("y", y.ToString(CultureInfo.InvariantCulture));
                        w.WriteAttributeString("name", tile);
                        w.WriteEndElement();
                    }
                    w.WriteEndElement();
                }
                w.WriteEndElement();
            }

            w.WriteStartElement("user_tiles");
            w.WriteEndElement();
            w.WriteElementString("used_tiles", "");
            w.WriteElementString("used_furniture", "");

            foreach (var r in b.Rooms)
            {
                w.WriteStartElement("room");
                w.WriteAttributeString("Name", r.Name);
                w.WriteAttributeString("InternalName", r.InternalName);
                w.WriteAttributeString("Color", $"{r.Color.R} {r.Color.G} {r.Color.B}");
                w.WriteAttributeString("InteriorWall", E(r.InteriorWall));
                w.WriteAttributeString("InteriorWallTrim", E(r.InteriorWallTrim));
                w.WriteAttributeString("Floor", E(r.Floor));
                w.WriteAttributeString("GrimeFloor", "0");
                w.WriteAttributeString("GrimeWall", "0");
                w.WriteAttributeString("Ceiling", E(r.Ceiling));
                w.WriteEndElement();
            }

            foreach (var floor in b.Floors)
            {
                w.WriteStartElement("floor");
                foreach (var o in floor.Objects)
                    WriteObject(w, o, E, furniture);
                w.WriteStartElement("rooms");
                w.WriteString(Grid(b.Width, b.Height, (x, y) => floor.Rooms[x, y]));
                w.WriteEndElement();
                w.WriteEndElement();
            }

            w.WriteEndElement();
        }
        sb.Append('\n');
        return sb.ToString();
    }

    private static void WriteObject(XmlWriter w, BuildingObject o, Func<TileEntry?, string> E, List<Furniture> furniture)
    {
        static string N(int v) => v.ToString(CultureInfo.InvariantCulture);
        static string B(bool v) => v ? "true" : "false";
        w.WriteStartElement("object");
        switch (o)
        {
            case DoorObject d:
                w.WriteAttributeString("type", "door");
                w.WriteAttributeString("FrameTile", E(d.Frame));
                w.WriteAttributeString("x", N(d.X));
                w.WriteAttributeString("y", N(d.Y));
                w.WriteAttributeString("dir", d.Dir.ToString());
                w.WriteAttributeString("Tile", E(d.Door));
                break;
            case WindowObject win:
                w.WriteAttributeString("type", "window");
                w.WriteAttributeString("CurtainsTile", E(win.Curtains));
                w.WriteAttributeString("ShuttersTile", "0");
                w.WriteAttributeString("x", N(win.X));
                w.WriteAttributeString("y", N(win.Y));
                w.WriteAttributeString("dir", win.Dir.ToString());
                w.WriteAttributeString("Tile", E(win.Window));
                break;
            case FurnitureObject f:
                w.WriteAttributeString("type", "furniture");
                w.WriteAttributeString("FurnitureTiles", N(furniture.IndexOf(f.Furniture)));
                w.WriteAttributeString("orient", f.Orient.ToString());
                w.WriteAttributeString("x", N(f.X));
                w.WriteAttributeString("y", N(f.Y));
                break;
            case RoofObject r:
                w.WriteAttributeString("type", "roof");
                w.WriteAttributeString("width", N(r.Width));
                w.WriteAttributeString("height", N(r.Height));
                w.WriteAttributeString("RoofType", r.RoofType);
                w.WriteAttributeString("Depth", r.Depth);
                w.WriteAttributeString("cappedW", B(r.CappedW));
                w.WriteAttributeString("cappedN", B(r.CappedN));
                w.WriteAttributeString("cappedE", B(r.CappedE));
                w.WriteAttributeString("cappedS", B(r.CappedS));
                w.WriteAttributeString("CapTiles", E(r.Cap));
                w.WriteAttributeString("SlopeTiles", E(r.Slope));
                w.WriteAttributeString("TopTiles", E(r.Top));
                w.WriteAttributeString("x", N(r.X));
                w.WriteAttributeString("y", N(r.Y));
                break;
            default:
                throw new InvalidOperationException($"Unknown building object {o.GetType().Name}.");
        }
        w.WriteEndElement();
    }

    private static string Grid(int width, int height, Func<int, int, int> value)
    {
        var sb = new StringBuilder("\n");
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                sb.Append(value(x, y).ToString(CultureInfo.InvariantCulture));
                if (x < width - 1 || y < height - 1)
                    sb.Append(',');
            }
            sb.Append('\n');
        }
        return sb.ToString();
    }
}
