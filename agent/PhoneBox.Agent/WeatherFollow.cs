using System.Globalization;
using System.Text.Json;
using Windows.Devices.Geolocation;

namespace PhoneBox.Agent;

/// <summary>
/// "Follow this computer's location" (weather.followPc): every 30 minutes the weather place follows where Windows says
/// the laptop is. A move under 10 km changes nothing; a longer one saves the new place, named by OpenStreetMap's
/// reverse lookup (coordinates rounded to about 1 km before they leave the computer).
/// </summary>
public sealed class WeatherFollow(ConfigStore config, ILogger<WeatherFollow> log) : BackgroundService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("PhoneBox-desk-panel/1.0 (weather place lookup)");
        var next = DateTime.MinValue;
        while (!ct.IsCancellationRequested)
        {
            if (!config.Get().Weather.FollowPc) next = DateTime.MinValue; // switched on, it looks at once
            else if (DateTime.UtcNow >= next)
            {
                next = DateTime.UtcNow.AddMinutes(30);
                try { await Follow(ct); }
                catch (Exception ex) when (ex is not OperationCanceledException) { log.LogInformation("weather place: {Msg}", ex.Message); }
            }
            await Task.Delay(TimeSpan.FromSeconds(5), ct);
        }
    }

    private async Task Follow(CancellationToken ct)
    {
        var pos = await new Geolocator().GetGeopositionAsync().AsTask(ct);
        double lat = Math.Round(pos.Coordinate.Point.Position.Latitude, 2), lon = Math.Round(pos.Coordinate.Point.Position.Longitude, 2);
        var w = config.Get().Weather;
        if (Km(w.Lat, w.Lon, lat, lon) < 10) return;
        string? name = null;
        try
        {
            var url = string.Create(CultureInfo.InvariantCulture, $"https://nominatim.openstreetmap.org/reverse?format=jsonv2&zoom=10&accept-language=en&lat={lat}&lon={lon}");
            name = PlaceName(await Http.GetStringAsync(url, ct));
        }
        catch (HttpRequestException ex) { log.LogInformation("weather place name: {Msg}", ex.Message); }
        name ??= string.Create(CultureInfo.InvariantCulture, $"{lat:0.00}, {lon:0.00}");

        // a copy: Get() is the shared cached config, and the save may still refuse (a newer save wins; next round retries)
        var version = config.Version;
        var copy = JsonSerializer.Deserialize<AgentConfig>(JsonSerializer.Serialize(config.Get(), ConfigStore.WriteOpts), ConfigStore.WriteOpts)!;
        copy.Weather.City = name; copy.Weather.Lat = lat; copy.Weather.Lon = lon;
        var err = config.Save(JsonSerializer.Serialize(copy, ConfigStore.WriteOpts), version);
        log.LogInformation("weather place: {Name} ({Result})", name, err ?? "saved");
    }

    /// <summary>The town (or the nearest named area) in a Nominatim reverse answer, or null.</summary>
    internal static string? PlaceName(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("address", out var a)) return null;
        foreach (var k in new[] { "city", "town", "village", "municipality", "county", "state_district", "state" })
            if (a.TryGetProperty(k, out var v) && v.GetString() is { Length: > 0 } s) return s;
        return null;
    }

    /// <summary>Great-circle distance in km.</summary>
    internal static double Km(double lat1, double lon1, double lat2, double lon2)
    {
        double R(double d) => d * Math.PI / 180;
        var h = Math.Pow(Math.Sin(R(lat2 - lat1) / 2), 2) + Math.Cos(R(lat1)) * Math.Cos(R(lat2)) * Math.Pow(Math.Sin(R(lon2 - lon1) / 2), 2);
        return 2 * 6371 * Math.Asin(Math.Sqrt(h));
    }
}
