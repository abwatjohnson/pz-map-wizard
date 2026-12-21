using System.Globalization;
using System.Net;
using System.Reflection;

namespace PzMapWizard.Core.RealPlace;

/// <summary>
/// Downloads the OpenStreetMap features a map needs (roads, water, land use,
/// parks, woods, buildings and single trees) from the public Overpass API.
/// The data is © OpenStreetMap contributors, under the Open Database Licence.
/// </summary>
public sealed class OverpassClient
{
    /// <summary>Public Overpass servers, tried in order when one is busy.</summary>
    public static readonly string[] DefaultServers =
    {
        "https://overpass-api.de/api/interpreter",
        "https://overpass.kumi.systems/api/interpreter",
    };

    private readonly HttpClient _http;
    private readonly IReadOnlyList<string> _servers;

    public OverpassClient(HttpClient? http = null, IReadOnlyList<string>? servers = null)
    {
        _http = http ?? CreateHttpClient();
        _servers = servers ?? DefaultServers;
    }

    private static HttpClient CreateHttpClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
        var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0";
        // Overpass asks clients to say who they are; a plain app name is enough.
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"PzMapWizard/{version}");
        return http;
    }

    /// <summary>The Overpass QL query for an area.</summary>
    public static string BuildQuery(PlaceArea area)
    {
        var (s, w, n, e) = area.Bounds();
        var box = string.Create(CultureInfo.InvariantCulture, $"({s:0.000000},{w:0.000000},{n:0.000000},{e:0.000000})");
        return "[out:json][timeout:120];\n(\n" +
               $"  way[\"highway\"]{box};\n" +
               $"  way[\"waterway\"]{box};\n" +
               $"  way[\"natural\"]{box};\n" +
               $"  way[\"landuse\"]{box};\n" +
               $"  way[\"leisure\"]{box};\n" +
               $"  way[\"building\"]{box};\n" +
               $"  way[\"amenity\"=\"parking\"]{box};\n" +
               $"  relation[\"type\"=\"multipolygon\"][\"natural\"]{box};\n" +
               $"  relation[\"type\"=\"multipolygon\"][\"landuse\"]{box};\n" +
               $"  relation[\"type\"=\"multipolygon\"][\"leisure\"]{box};\n" +
               $"  relation[\"type\"=\"multipolygon\"][\"waterway\"]{box};\n" +
               $"  relation[\"type\"=\"multipolygon\"][\"building\"]{box};\n" +
               $"  node[\"natural\"=\"tree\"]{box};\n" +
               // Shops and services are often a point inside the building rather than tags on it.
               $"  node[\"shop\"]{box};\n" +
               $"  node[\"amenity\"~\"^(fuel|restaurant|fast_food|cafe|bank|police|pharmacy)$\"]{box};\n" +
               ");\nout geom;\n";
    }

    /// <summary>Downloads the area's features. Throws <see cref="HttpRequestException"/> with a plain message when every server fails.</summary>
    public async Task<IReadOnlyList<OsmFeature>> FetchAsync(PlaceArea area, CancellationToken cancel = default)
    {
        var json = await FetchJsonAsync(area, cancel).ConfigureAwait(false);
        return OverpassJson.Parse(json);
    }

    public async Task<string> FetchJsonAsync(PlaceArea area, CancellationToken cancel = default)
    {
        var query = BuildQuery(area);
        var reasons = new List<string>();
        foreach (var server in _servers)
        {
            try
            {
                using var content = new FormUrlEncodedContent(new[] { new KeyValuePair<string, string>("data", query) });
                using var response = await _http.PostAsync(server, content, cancel).ConfigureAwait(false);
                if (response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.GatewayTimeout
                    or HttpStatusCode.ServiceUnavailable or HttpStatusCode.BadGateway)
                {
                    reasons.Add($"{new Uri(server).Host} is busy ({(int)response.StatusCode})");
                    continue;
                }
                response.EnsureSuccessStatusCode();
                var json = await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(false);
                if (json.Contains("\"remark\"") && json.Contains("runtime error"))
                {
                    reasons.Add($"{new Uri(server).Host} gave up on the request (try a smaller area)");
                    continue;
                }
                return json;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancel.IsCancellationRequested)
            {
                reasons.Add($"{new Uri(server).Host}: {ex.Message}");
            }
        }
        throw new HttpRequestException(
            "Couldn't download the map data from OpenStreetMap. " + string.Join("; ", reasons) +
            ". Check your internet connection, or try again in a minute.");
    }
}
