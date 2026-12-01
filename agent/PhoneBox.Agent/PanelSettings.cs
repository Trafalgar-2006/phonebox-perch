using System.Globalization;
using System.Text.Json;

namespace PhoneBox.Agent;

/// <summary>
/// The tablet's Settings sheet: the page order, which pages show, and a few display switches. A narrow write path like
/// <see cref="NoteEdit"/>: nothing else in the settings can change from the phone.
/// </summary>
public static class PanelSettings
{
    public sealed record Result(int Status, string? Error = null, string? Version = null);

    /// <summary>The display switches the tablet may set.</summary>
    public static readonly string[] Switches = ["showSeconds", "hour12", "vibrate", "idleToPanel"];

    /// <param name="order">Every page id once, comma separated, in the new order; null leaves the order.</param>
    /// <param name="hidden">The page ids to hide, comma separated ("" shows all); null leaves them.</param>
    /// <param name="switches">Display switches by name (see <see cref="Switches"/>).</param>
    public static Result Apply(ConfigStore cfg, string? order, string? hidden, IReadOnlyDictionary<string, bool> switches, long? expectedVersion = null)
    {
        var version = expectedVersion ?? cfg.Version;
        // a copy: Get() is the shared, cached config, and the save may still refuse
        var copy = JsonSerializer.Deserialize<AgentConfig>(JsonSerializer.Serialize(cfg.Get(), ConfigStore.WriteOpts), ConfigStore.WriteOpts)!;
        if (order is not null)
        {
            var ids = Ids(order);
            if (ids.Length != copy.Pages.Count || ids.Distinct().Count() != ids.Length || ids.Any(id => copy.Pages.All(p => p.Id != id)))
                return new(400, "the order must list every page once");
            copy.Pages = [.. ids.Select(id => copy.Pages.First(p => p.Id == id))];
        }
        if (hidden is not null)
        {
            var hide = Ids(hidden).ToHashSet();
            if (hide.Any(id => copy.Pages.All(p => p.Id != id))) return new(400, "unknown page");
            if (copy.Pages.All(p => hide.Contains(p.Id))) return new(400, "at least one page must show");
            foreach (var p in copy.Pages) p.Enabled = !hide.Contains(p.Id);
        }
        var d = copy.Display;
        foreach (var (name, on) in switches)
        {
            switch (name)
            {
                case "showSeconds": d.ShowSeconds = on; break;
                case "hour12": d.Hour12 = on ? "true" : "false"; break;
                case "vibrate": d.Vibrate = on; break;
                case "idleToPanel": d.IdleToPanel = on; break;
                default: return new(400, "unknown switch");
            }
        }
        var err = cfg.Save(JsonSerializer.Serialize(copy, ConfigStore.WriteOpts), version, out var saved);
        if (err == ConfigStore.Conflict) return new(409, err);
        return err is null ? new(200, null, saved.ToString(CultureInfo.InvariantCulture)) : new(400, err);
    }

    private static string[] Ids(string list) => list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
