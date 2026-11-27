namespace PhoneBox.Agent;

/// <summary>
/// The Trackpad widget's multi-finger gestures on Windows, doing what this PC's own touchpad is set to do in Settings ›
/// Bluetooth &amp; devices › Touchpad (three- and four-finger gestures, and Advanced gestures): a gesture that is off there
/// does nothing here. The settings are the touchpad's values under HKCU\...\PrecisionTouchPad.
/// </summary>
internal static class WindowsGestures
{
    internal const string MiddleClick = "middleclick";

    // ponytail: Microsoft documents none of these numbers. The presets (…SlideEnabled, …TapEnabled) are the order of their
    // drop-downs; the per-direction codes of "Advanced gestures" are the order of its action list (Switch desktops = 4,
    // Volume up / down = 16 / 17 match a real PC's settings). "Custom shortcut" is stored elsewhere and does nothing here.
    private static readonly string?[] Advanced =
    [
        null, "alt+tab", "win+tab", "win+d", "desktops", "win+home", "ctrl+win+d", "ctrl+win+f4", "alt+right", "alt+left",
        "win+left", "win+right", "win+up", "win+down", "nexttrack", "prevtrack", "volumeup", "volumedown", "mute",
    ];

    /// <summary>
    /// The keys a gesture presses under the touchpad's settings (<see cref="MiddleClick"/> for the middle button), or null
    /// for none. <paramref name="setting"/> gives a value of the PrecisionTouchPad key, null when Windows never wrote it.
    /// </summary>
    internal static string? Resolve(string type, Func<string, int?> setting)
    {
        var m = TrackpadHandler.GestureName.Match(type);
        if (!m.Success || m.Groups["pinch"].Success) return null; // a spread or pinch of four fingers is the Mac's
        if (m.Groups["tap"].Success)
        {
            var four = m.Groups["tap"].Value == "4";
            // out of the box: three fingers open search, four the notification center
            return (setting(four ? "FourFingerTapEnabled" : "ThreeFingerTapEnabled") ?? (four ? 2 : 1)) switch
            {
                1 => "win+s", 2 => "win+n", 3 => "playpause", 4 => MiddleClick, _ => null,
            };
        }

        var fingers = m.Groups["n"].Value == "4" ? "Four" : "Three";
        var dir = m.Groups["dir"].Value;
        var sideways = dir is "left" or "right";
        // the content follows the fingers, as on the touchpad: swiping left brings in the desktop on the right
        var desktop = dir == "left" ? "ctrl+win+right" : "ctrl+win+left";
        // out of the box: three fingers switch apps, four switch desktops, and both show the desktop or Task view
        switch (setting(fingers + "FingerSlideEnabled") ?? (fingers == "Four" ? 2 : 1))
        {
            case 1: return sideways ? "alt+tab" : dir == "up" ? "win+tab" : "win+d";
            case 2: return sideways ? desktop : dir == "up" ? "win+tab" : "win+d";
            case 3: return dir switch { "up" => "volumeup", "down" => "volumedown", "right" => "nexttrack", _ => "prevtrack" };
            case 0xFFFF:
                var code = setting(fingers + "Finger" + char.ToUpperInvariant(dir[0]) + dir[1..]) ?? 0;
                var keys = code >= 0 && code < Advanced.Length ? Advanced[code] : null;
                return keys == "desktops" ? desktop : keys;
            default: return null;
        }
    }

    /// <summary>
    /// The volume keeps changing while the fingers keep sliding, as on the touchpad; every other action happens once per
    /// touch, so the steps the phone sends after the first are ignored for it.
    /// </summary>
    internal static bool Repeats(string? keys) => keys is "volumeup" or "volumedown";

#if WINDOWS
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\PrecisionTouchPad";
    private static readonly object Gate = new();
    private static Dictionary<string, int> _settings = new();
    private static long _readAt, _lastRunAt;

    /// <summary>Does what the touchpad would do for this gesture; <paramref name="step"/> &gt; 0 is the fingers sliding on.</summary>
    public static bool Run(string type, int step)
    {
        Dictionary<string, int> settings;
        lock (Gate)
        {
            var now = Environment.TickCount64;
            // one touch makes one gesture; a first step that follows at once is the same swipe, not a second one
            if (step == 0 && now - _lastRunAt < 350) return false;
            if (step == 0) _lastRunAt = now;
            if (_readAt == 0 || now - _readAt >= 2000)
            {
                _readAt = now;
                _settings = Read() ?? _settings; // a failed read keeps what the touchpad said before
            }
            settings = _settings;
        }
        var keys = Resolve(type, name => settings.TryGetValue(name, out var v) ? v : null);
        if (keys is null || (step > 0 && !Repeats(keys))) return false;
        if (keys == MiddleClick) KeySender.MouseMiddleClick();
        else KeySender.SendKeys(keys);
        return true;
    }

    private static Dictionary<string, int>? Read()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Key);
            if (key is null) return new();
            return key.GetValueNames().Select(n => (n, v: key.GetValue(n))).Where(x => x.v is int)
                .ToDictionary(x => x.n, x => (int)x.v!, StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or IOException or UnauthorizedAccessException) { return null; }
    }
#endif
}
