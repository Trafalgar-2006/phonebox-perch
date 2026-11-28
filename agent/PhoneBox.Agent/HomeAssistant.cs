using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace PhoneBox.Agent;

public sealed record HaListing(string Id, string Name, bool Switchable);

/// <summary>
/// Other addresses the phone may try for Home Assistant (Home Assistant dashboard widget). A ".local" name
/// (homeassistant.local, which Home Assistant suggests) is found by mDNS, which some Android versions cannot do in a
/// WebView; the phone then tries the IPv4 addresses the name has on this computer. They come second, after the name
/// itself: this computer may be on another network than the phone (a VPN, a second Wi-Fi), with an address the phone
/// cannot reach.
/// </summary>
public static class HaAddress
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (string[] Ips, DateTime At)> Resolved = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The address as the phone gets it: http or https only, and never a user name or password written into it.</summary>
    public static string? ForPhone(string? url)
    {
        var text = url?.Trim();
        if (!Uri.TryCreate(text, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https")) return null;
        if (u.UserInfo.Length == 0) return text;
        var clean = new UriBuilder(u) { UserName = "", Password = "" }.Uri.ToString();
        return text!.EndsWith('/') ? clean : clean.TrimEnd('/');
    }

    public static string[] Alternatives(string? url, Func<string, string[]>? resolve = null)
    {
        if (!Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https")
            || !u.Host.EndsWith(".local", StringComparison.OrdinalIgnoreCase)) return [];
        var slash = url!.Trim().EndsWith('/');
        return (resolve ?? Lookup)(u.Host).Select(ip =>
        {
            var phone = new UriBuilder(u) { Host = ip }.Uri.ToString();
            return slash ? phone : phone.TrimEnd('/');
        }).Distinct().ToArray();
    }

    // remembered for 10 minutes (a failure for 1), so building the phone's config rarely waits for a lookup
    private static string[] Lookup(string host)
    {
        if (Resolved.TryGetValue(host, out var r) && DateTime.UtcNow - r.At < TimeSpan.FromMinutes(r.Ips.Length == 0 ? 1 : 10)) return r.Ips;
        string[] ips = [];
        try
        {
            var task = System.Net.Dns.GetHostAddressesAsync(host);
            if (task.Wait(TimeSpan.FromSeconds(2)))
                ips = task.Result.Where(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !System.Net.IPAddress.IsLoopback(a))
                    .Select(a => a.ToString()).ToArray();
        }
        catch { /* not found: the phone has only the name */ }
        Resolved[host] = (ips, DateTime.UtcNow);
        return ips;
    }
}

/// <summary>
/// Home Assistant over its REST API with a long-lived access token (Settings › General), for battery care's smart plug
/// and the entity picker in Settings. The token never leaves this computer.
/// </summary>
public sealed class HomeAssistant(ConfigStore config, ILogger<HomeAssistant> log)
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };

    /// <summary>Every entity Home Assistant knows (id and name), for the entity picker in Settings. Local only: the phone never gets this.</summary>
    public async Task<object> ListEntitiesAsync()
    {
        var ha = config.Get().HomeAssistant;
        if (string.IsNullOrWhiteSpace(ha.Url) || string.IsNullOrWhiteSpace(ha.Token))
            return new { configured = false, error = "Set up Home Assistant in Settings › General", entities = Array.Empty<object>() };
        try
        {
            using var req = Request(HttpMethod.Get, "/api/states");
            using var res = await Http.SendAsync(req);
            if (!res.IsSuccessStatusCode) return new { configured = true, error = $"Home Assistant answered {(int)res.StatusCode} {res.ReasonPhrase}", entities = Array.Empty<object>() };
            using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
            var list = new List<HaListing>();
            foreach (var e in doc.RootElement.EnumerateArray())
            {
                if (e.GetProperty("entity_id").GetString() is not { } id) continue;
                string? name = e.TryGetProperty("attributes", out var a) && a.ValueKind == JsonValueKind.Object && a.TryGetProperty("friendly_name", out var f) && f.ValueKind == JsonValueKind.String ? f.GetString() : null;
                list.Add(new HaListing(id, name ?? id, Switchable(id.Split('.')[0])));
            }
            return new { configured = true, error = (string?)null, entities = list.OrderBy(x => x.Id, StringComparer.Ordinal).ToList() };
        }
        catch (Exception ex) { return new { configured = true, error = ex is TaskCanceledException ? "Home Assistant did not answer" : ex.Message, entities = Array.Empty<object>() }; }
    }

    private static bool Switchable(string domain) => domain is "light" or "switch" or "fan" or "input_boolean" or "automation" or "siren" or "humidifier"
        or "group" or "cover" or "media_player" or "scene" or "script" or "button" or "input_button" or "lock" or "vacuum";

    /// <summary>Turns an entity on or off (the charge guard's smart plug; set in the local-only settings).</summary>
    public async Task<string?> SwitchAsync(string id, bool on) =>
        (await SwitchAsync(id, on, config.Get().HomeAssistant)).Error;

    internal sealed record PowerSwitchResult(string? Error, bool Submitted);

    internal async Task<PowerSwitchResult> SwitchAsync(string id, bool on, HomeAssistantConfig settings)
    {
        if (!id.Contains('.')) return new("not an entity id", false);
        if (!Uri.TryCreate(settings.Url, UriKind.Absolute, out var address)
            || address.Scheme is not ("http" or "https"))
            return new("Home Assistant address must be an absolute HTTP or HTTPS URL", false);
        var submitted = false;
        try
        {
            using var req = Request(HttpMethod.Post, $"/api/services/homeassistant/{(on ? "turn_on" : "turn_off")}", settings);
            req.Content = new StringContent(JsonSerializer.Serialize(new { entity_id = id }), Encoding.UTF8, "application/json");
            submitted = true;
            using var res = await Http.SendAsync(req);
            log.LogInformation("home assistant: {Service} {Id} -> {Code}", on ? "turn_on" : "turn_off", id, (int)res.StatusCode);
            return new(res.IsSuccessStatusCode ? null : $"Home Assistant answered {(int)res.StatusCode}", true);
        }
        catch (Exception ex) { return new(ex is TaskCanceledException ? "Home Assistant did not answer" : ex.Message, submitted); }
    }

    /// <summary>Settings › Test: checks a URL and token (possibly unsaved).</summary>
    public static async Task<string> TestAsync(string url, string token)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url.TrimEnd('/') + "/api/");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var res = await Http.SendAsync(req);
            return res.IsSuccessStatusCode ? "Connected" : res.StatusCode == System.Net.HttpStatusCode.Unauthorized ? "The token was rejected" : $"Home Assistant answered {(int)res.StatusCode}";
        }
        catch (Exception ex) { return ex is TaskCanceledException ? "No answer (check the address)" : ex.Message; }
    }

    private HttpRequestMessage Request(HttpMethod method, string path, HomeAssistantConfig? settings = null)
    {
        var ha = settings ?? config.Get().HomeAssistant;
        var req = new HttpRequestMessage(method, ha.Url!.TrimEnd('/') + path);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ha.Token);
        return req;
    }
}
