using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace PhoneBox.Agent;

/// <summary>
/// Home Assistant over its REST API with a long-lived access token (Settings › General), for battery care's smart plug.
/// The token never leaves this computer.
/// </summary>
public sealed class HomeAssistant(ConfigStore config, ILogger<HomeAssistant> log)
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };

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
