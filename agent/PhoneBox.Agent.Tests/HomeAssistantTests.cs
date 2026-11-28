using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using PhoneBox.Agent;
using Xunit;

/// <summary>Talks to a fake Home Assistant: the entity picker in Settings and the connection test.</summary>
public sealed class HomeAssistantTests : IDisposable
{
    private readonly HttpListener _server;
    private readonly string _url;
    private readonly string _configPath = Path.Combine(Path.GetTempPath(), $"phonebox-test-{Guid.NewGuid():N}.json");
    private readonly List<string> _calls = [];
    private string _doorState = "locked";
    private readonly Task _loop;

    public HomeAssistantTests()
    {
        _server = TestPorts.Listen();
        _url = _server.Prefixes.Single().TrimEnd('/');
        _loop = Task.Run(Serve);
    }

    private async Task Serve()
    {
        while (_server.IsListening)
        {
            HttpListenerContext ctx;
            try { ctx = await _server.GetContextAsync(); } catch { return; }
            var path = ctx.Request.Url!.AbsolutePath;
            string body;
            if (ctx.Request.Headers["Authorization"] != "Bearer secret") { ctx.Response.StatusCode = 401; body = "{}"; }
            else if (path == "/api/states")
                body = $$$"""
                [
                  {"entity_id":"light.desk","state":"on","attributes":{"friendly_name":"Desk lamp"},"last_changed":"2026-11-07T10:00:00+00:00"},
                  {"entity_id":"sensor.temp","state":"21.43","attributes":{"friendly_name":"Office","unit_of_measurement":"°C","device_class":"temperature"}},
                  {"entity_id":"lock.door","state":"{{{_doorState}}}","attributes":{"friendly_name":"Door"}},
                  {"entity_id":"switch.secret","state":"off","attributes":{"friendly_name":"Not in any widget"}}
                ]
                """;
            else
            {
                using var r = new StreamReader(ctx.Request.InputStream);
                var call = path + " " + await r.ReadToEndAsync();
                lock (_calls) _calls.Add(call);
                if (path == "/api/services/lock/unlock") _doorState = "unlocked";
                else if (path == "/api/services/lock/lock") _doorState = "locked";
                body = "[]";
            }
            var bytes = Encoding.UTF8.GetBytes(body);
            ctx.Response.ContentType = "application/json";
            await ctx.Response.OutputStream.WriteAsync(bytes);
            ctx.Response.Close();
        }
    }

    private HomeAssistant Client(bool control, object? items = null, bool pageEnabled = true)
    {
        var cfg = new
        {
            homeAssistant = new { url = _url, token = "secret" },
            pages = new[]
            {
                new { id = "home", title = "Home", enabled = pageEnabled, widgets = new object[]
                {
                    new { id = "ha", type = "ha", x = 0, y = 0, w = 6, h = 3, options = items is null ? (object)new { entities = "light.desk, sensor.temp, lock.door", control } : new { entities = "switch.secret", control, items } },
                } },
                new { id = "other", title = "Other", enabled = true, widgets = Array.Empty<object>() }, // keeps the config valid when "home" is hidden
            },
        };
        File.WriteAllText(_configPath, JsonSerializer.Serialize(cfg));
        return new HomeAssistant(new ConfigStore(_configPath), NullLogger<HomeAssistant>.Instance);
    }

    private static JsonElement Json(object o) => JsonSerializer.SerializeToElement(o, new JsonSerializerOptions(JsonSerializerDefaults.Web));

    [Fact]
    public async Task TheEntityPickerListsEverythingHomeAssistantKnows()
    {
        var ha = Client(control: false);
        var r = Json(await ha.ListEntitiesAsync());
        var all = r.GetProperty("entities").EnumerateArray().ToList();
        Assert.Equal(["light.desk", "lock.door", "sensor.temp", "switch.secret"], all.Select(e => e.GetProperty("id").GetString()).ToList());
        Assert.True(all[0].GetProperty("switchable").GetBoolean());
        Assert.False(all[2].GetProperty("switchable").GetBoolean());
        Assert.Equal("Desk lamp", all[0].GetProperty("name").GetString());
    }

    [Fact]
    public async Task TheEntityPickerNeedsAConfiguredHomeAssistant()
    {
        File.WriteAllText(_configPath, "{}");
        var ha = new HomeAssistant(new ConfigStore(_configPath), NullLogger<HomeAssistant>.Instance);
        Assert.False(Json(await ha.ListEntitiesAsync()).GetProperty("configured").GetBoolean());
    }

    [Fact]
    public async Task TestReportsABadToken()
    {
        Assert.Equal("Connected", await HomeAssistant.TestAsync(_url, "secret"));
        Assert.Equal("The token was rejected", await HomeAssistant.TestAsync(_url, "wrong"));
    }

    public void Dispose()
    {
        // On Unix, Stop followed by Close can make HttpListener rebind an already removed endpoint during cleanup.
        _server.Close();
        try { File.Delete(_configPath); } catch { }
    }
}
