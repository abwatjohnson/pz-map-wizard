namespace PzMapWizard.Core.RealPlace;

/// <summary>
/// The "slippy map" maths behind OpenStreetMap's map pictures: the world is a
/// square of 256 x 2^zoom pixels, cut into 256-pixel tiles.
/// </summary>
public static class WebMercator
{
    public const int TileSize = 256;
    public const int MinZoom = 3;
    public const int MaxZoom = 19;
    private const double EarthCircumference = 40_075_016.686;
    private const double MaxLat = 85.05112878;

    public static double WorldSize(double zoom) => TileSize * Math.Pow(2, zoom);

    /// <summary>World pixel position of a point at a zoom level.</summary>
    public static (double X, double Y) ToPixels(LatLon p, double zoom)
    {
        var size = WorldSize(zoom);
        var lat = Math.Clamp(p.Lat, -MaxLat, MaxLat) * Math.PI / 180;
        var x = (p.Lon + 180) / 360 * size;
        var y = (1 - Math.Log(Math.Tan(lat) + 1 / Math.Cos(lat)) / Math.PI) / 2 * size;
        return (x, y);
    }

    public static LatLon FromPixels(double x, double y, double zoom)
    {
        var size = WorldSize(zoom);
        var lon = x / size * 360 - 180;
        var n = Math.PI - 2 * Math.PI * y / size;
        var lat = 180 / Math.PI * Math.Atan(Math.Sinh(n));
        return new LatLon(Math.Clamp(lat, -MaxLat, MaxLat), ((lon + 540) % 360) - 180);
    }

    /// <summary>Screen pixels per metre on the ground at a latitude.</summary>
    public static double PixelsPerMetre(double lat, double zoom) =>
        WorldSize(zoom) / (EarthCircumference * Math.Cos(lat * Math.PI / 180));

    /// <summary>
    /// The zoom level at which an area of the given size in metres fills
    /// about <paramref name="share"/> of a view, whole levels only.
    /// </summary>
    public static int ZoomToFit(double widthMetres, double heightMetres, double lat, double viewWidth, double viewHeight, double share = 0.6)
    {
        for (var z = MaxZoom - 1; z > MinZoom; z--)
        {
            var ppm = PixelsPerMetre(lat, z);
            if (widthMetres * ppm <= viewWidth * share && heightMetres * ppm <= viewHeight * share)
                return z;
        }
        return MinZoom;
    }

    /// <summary>OpenStreetMap's standard map picture for a tile.</summary>
    public static string TileUrl(int zoom, int x, int y) => $"https://tile.openstreetmap.org/{zoom}/{x}/{y}.png";
}
