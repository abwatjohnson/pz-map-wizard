using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace PzMapWizard.Core.RealPlace;

/// <summary>
/// Finds a place by name ("Louisville, KY") with OpenStreetMap's Nominatim
/// search, or reads a typed position or map link straight away.
/// </summary>
public sealed class PlaceSearch
{
    public const string Server = "https://nominatim.openstreetmap.org/search";

    private readonly HttpClient _http;

    public PlaceSearch(HttpClient? http = null)
    {
        _http = http ?? CreateHttpClient();
    }

    private static HttpClient CreateHttpClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0";
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"PzMapWizard/{version} (+https://github.com/abwatjohnson/pz-map-wizard)");
        return http;
    }

    /// <summary>The place and its name, or null when nothing matches.</summary>
    public async Task<(LatLon Place, string Name)?> FindAsync(string text, CancellationToken cancel = default)
    {
        if (PlaceArea.ParsePosition(text) is { } typed)
            return (typed, text.Trim());
        if (string.IsNullOrWhiteSpace(text))
            return null;
        var url = $"{Server}?format=jsonv2&limit=1&q={Uri.EscapeDataString(text.Trim())}";
        var json = await _http.GetStringAsync(url, cancel).ConfigureAwait(false);
        return ParseResult(json);
    }

    internal static (LatLon, string)? ParseResult(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array || doc.RootElement.GetArrayLength() == 0)
            return null;
        var first = doc.RootElement[0];
        var lat = double.Parse(first.GetProperty("lat").GetString()!, CultureInfo.InvariantCulture);
        var lon = double.Parse(first.GetProperty("lon").GetString()!, CultureInfo.InvariantCulture);
        var name = first.TryGetProperty("display_name", out var n) ? n.GetString() ?? "" : "";
        return (new LatLon(lat, lon), name);
    }
}
