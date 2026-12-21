using System.Globalization;
using System.Text.RegularExpressions;

namespace PzMapWizard.Core.RealPlace;

/// <summary>
/// The real-world area a map covers: a centre point, a size in 256-square
/// cells, and how many metres one map square stands for. Converts between
/// latitude/longitude and map squares, with square (0,0) at the north-west
/// corner and y growing southwards, as in WorldEd.
/// </summary>
public sealed partial record PlaceArea(LatLon Centre, int WidthCells, int HeightCells, double MetresPerSquare = 1.0)
{
    public const int CellSize = 256;

    /// <summary>
    /// Largest real place, in cells on each side. Eight cells at one metre per
    /// square is about 2 km across: big enough for a small town, small enough
    /// for the free OpenStreetMap servers to answer quickly.
    /// </summary>
    public const int MaxCellsPerSide = 8;

    private const double MetresPerDegreeLat = 111_320.0;

    public int WidthSquares => WidthCells * CellSize;
    public int HeightSquares => HeightCells * CellSize;

    private double MetresPerDegreeLon => MetresPerDegreeLat * Math.Cos(Centre.Lat * Math.PI / 180.0);

    /// <summary>Map position (in squares, fractional) of a point.</summary>
    public (double X, double Y) ToSquares(LatLon p)
    {
        var east = (p.Lon - Centre.Lon) * MetresPerDegreeLon;
        var north = (p.Lat - Centre.Lat) * MetresPerDegreeLat;
        return (WidthSquares / 2.0 + east / MetresPerSquare, HeightSquares / 2.0 - north / MetresPerSquare);
    }

    /// <summary>South, west, north, east edges in degrees, for the download.</summary>
    public (double South, double West, double North, double East) Bounds()
    {
        var halfWidth = WidthSquares * MetresPerSquare / 2.0 / MetresPerDegreeLon;
        var halfHeight = HeightSquares * MetresPerSquare / 2.0 / MetresPerDegreeLat;
        return (Centre.Lat - halfHeight, Centre.Lon - halfWidth, Centre.Lat + halfHeight, Centre.Lon + halfWidth);
    }

    /// <summary>Problems with the area, in plain language. Empty when it is fine.</summary>
    public IReadOnlyList<string> Validate()
    {
        var problems = new List<string>();
        if (Math.Abs(Centre.Lat) > 80 || Math.Abs(Centre.Lon) > 180)
            problems.Add("The place's position must be a latitude between -80 and 80 and a longitude between -180 and 180.");
        if (WidthCells < 1 || HeightCells < 1 || WidthCells > MaxCellsPerSide || HeightCells > MaxCellsPerSide)
            problems.Add($"A real place map can be at most {MaxCellsPerSide} x {MaxCellsPerSide} cells.");
        if (MetresPerSquare is < 0.5 or > 4)
            problems.Add("The scale must be between 0.5 and 4 metres per square.");
        return problems;
    }

    [GeneratedRegex(@"(-?\d{1,3}(?:\.\d+)?)\s*[, ]\s*(-?\d{1,3}(?:\.\d+)?)")]
    private static partial Regex PairPattern();

    [GeneratedRegex(@"@(-?\d{1,3}\.\d+),(-?\d{1,3}\.\d+)")]
    private static partial Regex GoogleAtPattern();

    [GeneratedRegex(@"[#&?]map=\d+(?:\.\d+)?/(-?\d{1,3}\.\d+)/(-?\d{1,3}\.\d+)")]
    private static partial Regex OsmMapPattern();

    /// <summary>
    /// Reads a position the way people copy it: "38.2025, -85.7620" (Google
    /// Maps right-click), a Google Maps link with "@lat,lon", or an
    /// openstreetmap.org link with "map=zoom/lat/lon". Null when none is found.
    /// </summary>
    public static LatLon? ParsePosition(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;
        foreach (var pattern in new[] { OsmMapPattern(), GoogleAtPattern(), PairPattern() })
        {
            var m = pattern.Match(text);
            if (!m.Success)
                continue;
            var lat = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            var lon = double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            if (Math.Abs(lat) <= 90 && Math.Abs(lon) <= 180)
                return new LatLon(lat, lon);
        }
        return null;
    }
}
