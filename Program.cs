using System.Net;
using System.Text;
using System.Text.Json;

// quicksheet-openmeteo — live weather via Open-Meteo (free, no API key)
// Usage in QuickSheet cell: weather: London  |  weather: 51.5,-0.12  |  weather: Tokyo,JP

static string WmoEmoji(int code) => code switch {
    0      => "☀️",
    1      => "🌤️",
    2      => "⛅",
    3      => "☁️",
    45     => "🌫️",
    48     => "🌫️",
    51     => "🌦️",
    53     => "🌦️",
    55     => "🌧️",
    61     => "🌧️",
    63     => "🌧️",
    65     => "🌧️",
    71     => "🌨️",
    73     => "🌨️",
    75     => "❄️",
    77     => "🌨️",
    80     => "🌧️",
    81     => "🌧️",
    82     => "⛈️",
    85     => "🌨️",
    86     => "❄️",
    95     => "⛈️",
    96     => "⛈️",
    99     => "⛈️",
    _      => "🌡️"
};

static string WmoDescription(int code) => code switch {
    0      => "Clear sky",
    1      => "Mainly clear",
    2      => "Partly cloudy",
    3      => "Overcast",
    45     => "Foggy",
    48     => "Icy fog",
    51     => "Light drizzle",
    53     => "Moderate drizzle",
    55     => "Dense drizzle",
    61     => "Slight rain",
    63     => "Moderate rain",
    65     => "Heavy rain",
    71     => "Slight snow",
    73     => "Moderate snow",
    75     => "Heavy snow",
    77     => "Snow grains",
    80     => "Slight showers",
    81     => "Moderate showers",
    82     => "Violent showers",
    85     => "Slight snow showers",
    86     => "Heavy snow showers",
    95     => "Thunderstorm",
    96     => "Thunderstorm + hail",
    99     => "Thunderstorm + heavy hail",
    _      => "Unknown"
};

// Cache: (query → (timestamp, cells))
var cache = new Dictionary<string, (DateTime ts, List<(int r, int c, string v)> cells)>(StringComparer.OrdinalIgnoreCase);

using var http = new HttpClient();
http.DefaultRequestHeaders.Add("User-Agent", "quicksheet-openmeteo/1.0");
http.Timeout = TimeSpan.FromSeconds(10);

// Protocol: read JSON lines from stdin, write JSON lines to stdout
var stdin  = Console.OpenStandardInput();
var stdout = Console.OpenStandardOutput();
using var reader = new System.IO.StreamReader(stdin, Encoding.UTF8);
using var writer = new System.IO.StreamWriter(stdout, Encoding.UTF8) { AutoFlush = true };

while (true) {
    var line = await reader.ReadLineAsync();
    if (line is null) break;

    JsonDocument msg;
    try { msg = JsonDocument.Parse(line); }
    catch { continue; }

    var root = msg.RootElement;
    var type = root.TryGetProperty("type", out var t) ? t.GetString() : null;

    if (type == "init") {
        writer.WriteLine(JsonSerializer.Serialize(new {
            type = "register",
            name = "openmeteo",
            prefixes = new[] { "weather:" },
            version = "1.0.0",
            description = "Live weather from Open-Meteo (free, no API key). Usage: weather: London"
        }));
        continue;
    }

    if (type == "activate") {
        var id      = root.TryGetProperty("id",     out var idEl)     ? idEl.GetString()     : null;
        var prefix  = root.TryGetProperty("prefix", out var pfxEl)    ? pfxEl.GetString()    : null;
        var paramsEl = root.TryGetProperty("params", out var pEl) ? pEl : default;
        string? query = null;

        // Try params array first
        if (paramsEl.ValueKind == JsonValueKind.Array && paramsEl.GetArrayLength() > 0)
            query = paramsEl[0].GetString()?.Trim();

        // Fall back: strip prefix from raw cell value
        if (string.IsNullOrWhiteSpace(query) && prefix != null) {
            var value = root.TryGetProperty("value", out var vEl) ? vEl.GetString() : null;
            if (value != null)
                query = value.Substring(Math.Min(prefix.Length, value.Length)).Trim();
        }

        if (string.IsNullOrWhiteSpace(query)) {
            writer.WriteLine(JsonSerializer.Serialize(new {
                type = "write", id, cells = new[] { new { r = 0, c = 0, v = "weather: <city>" } }
            }));
            continue;
        }

        // Cache check (5 minutes)
        if (cache.TryGetValue(query, out var cached) && (DateTime.UtcNow - cached.ts).TotalMinutes < 5) {
            var cachedCells = cached.cells.Select(x => new { r = x.r, c = x.c, v = x.v }).ToList();
            writer.WriteLine(JsonSerializer.Serialize(new { type = "write", id, cells = cachedCells }));
            continue;
        }

        List<(int r, int c, string v)> cells;
        try {
            cells = await FetchWeather(query, http);
            cache[query] = (DateTime.UtcNow, cells);
        } catch (Exception ex) {
            cells = new() { (0, 0, $"Error: {ex.Message}") };
        }

        var payload = cells.Select(x => new { r = x.r, c = x.c, v = x.v }).ToList();
        writer.WriteLine(JsonSerializer.Serialize(new { type = "write", id, cells = payload }));
        continue;
    }

    if (type == "deactivate" || type == "shutdown") break;
}

static async Task<List<(int r, int c, string v)>> FetchWeather(string query, HttpClient http) {
    double lat, lon;
    string locationName;

    // Check if query is lat,lon coordinates
    var parts = query.Split(',');
    if (parts.Length == 2 && double.TryParse(parts[0].Trim(), System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out double pLat) &&
        double.TryParse(parts[1].Trim(), System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out double pLon)) {
        lat = pLat;
        lon = pLon;
        locationName = $"{lat:F2},{lon:F2}";
    } else {
        // Geocoding via Open-Meteo geocoding API
        var geoUrl = $"https://geocoding-api.open-meteo.com/v1/search?name={Uri.EscapeDataString(query)}&count=1&language=en&format=json";
        var geoJson = await http.GetStringAsync(geoUrl);
        using var geoDoc = JsonDocument.Parse(geoJson);
        var results = geoDoc.RootElement.TryGetProperty("results", out var r) ? r : default;
        if (results.ValueKind != JsonValueKind.Array || results.GetArrayLength() == 0)
            throw new Exception($"Location not found: {query}");

        var first = results[0];
        lat = first.GetProperty("latitude").GetDouble();
        lon = first.GetProperty("longitude").GetDouble();
        var city    = first.TryGetProperty("name",    out var n) ? n.GetString() : query;
        var country = first.TryGetProperty("country", out var co) ? co.GetString() : "";
        locationName = string.IsNullOrEmpty(country) ? city! : $"{city}, {country}";
    }

    // Weather from Open-Meteo
    var weatherUrl = $"https://api.open-meteo.com/v1/forecast" +
        $"?latitude={lat.ToString(System.Globalization.CultureInfo.InvariantCulture)}" +
        $"&longitude={lon.ToString(System.Globalization.CultureInfo.InvariantCulture)}" +
        $"&current=temperature_2m,apparent_temperature,weather_code,wind_speed_10m,wind_direction_10m,relative_humidity_2m,precipitation,surface_pressure" +
        $"&wind_speed_unit=kmh&temperature_unit=celsius&timezone=auto";

    var wJson = await http.GetStringAsync(weatherUrl);
    using var wDoc = JsonDocument.Parse(wJson);

    var cur = wDoc.RootElement.GetProperty("current");
    var units = wDoc.RootElement.GetProperty("current_units");

    double GetD(string key) => cur.TryGetProperty(key, out var e) && e.ValueKind != JsonValueKind.Null ? e.GetDouble() : 0;
    string GetUnit(string key) => units.TryGetProperty(key, out var e) ? e.GetString() ?? "" : "";

    double temp      = GetD("temperature_2m");
    double feelsLike = GetD("apparent_temperature");
    int    wmoCode   = (int)GetD("weather_code");
    double wind      = GetD("wind_speed_10m");
    double windDir   = GetD("wind_direction_10m");
    double humidity  = GetD("relative_humidity_2m");
    double precip    = GetD("precipitation");
    double pressure  = GetD("surface_pressure");

    string tempUnit  = GetUnit("temperature_2m");
    string windUnit  = GetUnit("wind_speed_10m");

    string WindArrow(double deg) => deg switch {
        var d when d < 22.5  || d >= 337.5 => "↑",
        var d when d < 67.5  => "↗",
        var d when d < 112.5 => "→",
        var d when d < 157.5 => "↘",
        var d when d < 202.5 => "↓",
        var d when d < 247.5 => "↙",
        var d when d < 292.5 => "←",
        _                    => "↖"
    };

    var now = DateTime.UtcNow.ToString("HH:mm") + " UTC";

    return new List<(int, int, string)> {
        (0, 0, $"{WmoEmoji(wmoCode)} {locationName}"),
        (0, 1, WmoDescription(wmoCode)),
        (1, 0, $"🌡️  {temp}{tempUnit}"),
        (1, 1, $"Feels like {feelsLike}{tempUnit}"),
        (2, 0, $"💨 {wind} {windUnit} {WindArrow(windDir)}"),
        (2, 1, $"💧 {humidity}% humidity"),
        (3, 0, $"🌧️ {precip} mm precip"),
        (3, 1, $"🔽 {pressure} hPa"),
        (4, 0, $"Updated {now}")
    };
}
