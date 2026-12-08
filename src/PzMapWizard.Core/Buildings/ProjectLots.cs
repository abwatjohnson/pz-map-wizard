using System.Globalization;
using System.Xml.Linq;

namespace PzMapWizard.Core.Buildings;

/// <summary>Places buildings (.tbx lots) in a WorldEd project (.pzw).</summary>
public static class ProjectLots
{
    /// <summary>
    /// Adds a building to cell (cellX, cellY) of the project with its top-left
    /// corner at square (x, y) of that cell, the way WorldEd's own "add lot" does.
    /// The project is saved with the building's path relative to the project.
    /// </summary>
    public static void Add(string projectFile, int cellX, int cellY, int x, int y, string tbxFile, int width, int height)
    {
        var doc = XDocument.Load(projectFile, LoadOptions.PreserveWhitespace);
        var world = doc.Root ?? throw new InvalidDataException($"{projectFile} is not a WorldEd project.");
        var worldWidth = (int?)world.Attribute("width") ?? 0;
        var worldHeight = (int?)world.Attribute("height") ?? 0;
        if (cellX < 0 || cellY < 0 || cellX >= worldWidth || cellY >= worldHeight)
            throw new ArgumentException($"Cell {cellX},{cellY} is outside the project, which is {worldWidth} x {worldHeight} cells.");

        var cellSize = (string?)world.Attribute("cellFormat") == "native-256" ? 256 : 300;
        if (x < 0 || y < 0 || x + width >= cellSize || y + height >= cellSize)
            throw new ArgumentException($"The building doesn't fit in the cell at {x},{y}: cells are {cellSize} squares across.");

        var cell = world.Elements("cell").FirstOrDefault(c => (int?)c.Attribute("x") == cellX && (int?)c.Attribute("y") == cellY);
        if (cell is null)
        {
            cell = new XElement("cell",
                new XAttribute("x", cellX), new XAttribute("y", cellY), new XAttribute("map", ""));
            world.Add(cell, new XText("\n"));
        }

        var projectDir = Path.GetDirectoryName(Path.GetFullPath(projectFile))!;
        var map = Path.GetRelativePath(projectDir, Path.GetFullPath(tbxFile)).Replace('\\', '/');
        static string N(int v) => v.ToString(CultureInfo.InvariantCulture);
        var lot = new XElement("lot",
            new XAttribute("x", N(x)), new XAttribute("y", N(y)), new XAttribute("level", "0"),
            // WorldEd sizes a building's lot one square bigger than the
            // building, to hold the walls on its east and south edges.
            new XAttribute("width", N(width + 1)), new XAttribute("height", N(height + 1)),
            new XAttribute("map", map));

        // Lots go before the cell's spawn points and other objects, as WorldEd writes them.
        var firstOther = cell.Elements().FirstOrDefault(e => e.Name != "lot");
        if (firstOther is not null)
            firstOther.AddBeforeSelf(lot, new XText("\n  "));
        else
            cell.Add(new XText("\n  "), lot, new XText("\n "));

        // Keep WorldEd's own style: no byte-order mark, single-quoted declaration.
        var xml = "<?xml version='1.0' encoding='UTF-8'?>\n" + world.ToString(SaveOptions.DisableFormatting) + "\n";
        File.WriteAllText(projectFile, xml, new System.Text.UTF8Encoding(false));
    }
}
