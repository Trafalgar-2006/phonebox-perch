using System.Runtime.InteropServices;

namespace PhoneBox.Agent;

/// <summary>
/// Sends key combinations and text to the computer for shortcut keys and macros: "ctrl+shift+m", "win+d", "f13",
/// "playpause"; several combos separated by commas are pressed one after another.
///  - Windows: SendInput.
///  - Linux: xdotool (X11), or wtype then ydotool (Wayland; GNOME needs ydotool), xdotool only when neither is installed.
///  - macOS: System Events via osascript (needs the Accessibility permission for the agent). The mouse (Trackpad
///    widget) is Quartz events, see Unix/MacMouse.cs.
/// </summary>
public static class KeySender
{
    /// <summary>
    /// What to do when macOS refuses to send keys. Fixed text, so the phone may show it as it is. An entry granted to an
    /// older, differently signed build (ad hoc before 0.9.22) stays in the list, even switched on, but no longer applies:
    /// only removing it and adding the agent again helps (#269).
    /// </summary>
    internal const string AccessibilityHint =
        "macOS refused: allow PhoneBoxAgent in System Settings › Privacy & Security › Accessibility. " +
        "If it is already listed, remove it there with − and add it again";

    internal record struct MouseCall(string Action, int Dx, int Dy, int Delta);
    internal static Action<MouseCall>? TestMouseSink;

    private static readonly string[] Modifiers = ["ctrl", "shift", "alt", "win"];

    /// <summary>Splits "Ctrl+Shift+M, Win+D" into combos of normalized key names; throws on unknown keys.</summary>
    public static List<List<string>> Parse(string spec)
    {
        var combos = new List<List<string>>();
        foreach (var part in spec.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var keys = part.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(Normalize).ToList();
            if (keys.Count == 0) continue;
            if (keys.Count(k => !Modifiers.Contains(k)) > 1) throw new ArgumentException($"\"{part}\" has more than one key besides Ctrl / Shift / Alt / Win");
            foreach (var k in keys) if (!Modifiers.Contains(k) && !IsKnown(k)) throw new ArgumentException($"unknown key \"{k}\"");
            combos.Add(keys);
        }
        if (combos.Count == 0) throw new ArgumentException("no keys given");
        return combos;
    }

    private static string Normalize(string k) => Numpad(k.ToLowerInvariant()) ?? k.ToLowerInvariant() switch
    {
        "control" or "ctl" => "ctrl",
        "cmd" or "command" or "super" or "meta" or "windows" or "⌘" => "win",
        "option" or "opt" or "⌥" => "alt",
        "return" => "enter",
        "escape" => "esc",
        "del" => "delete",
        "bksp" => "backspace",
        "pgup" => "pageup",
        "pgdn" or "pagedn" => "pagedown",
        "prtsc" or "print" => "printscreen",
        "play" or "pause" or "play/pause" => "playpause",
        "next" => "nexttrack",
        "prev" or "previous" => "prevtrack",
        "volup" => "volumeup",
        "[" or "openbracket" => "bracketleft",
        "]" or "closebracket" => "bracketright",
        "voldown" => "volumedown",
        var x => x,
    };

    // The keypad, under the names other tools use: numpad3, num3, kp3, KP_3 (xdotool), numpad_3; numpadadd, kpplus,
    // KP_Add... "numpad+" cannot be written, as + joins the keys of a combo (#270).
    private static readonly string[] NumpadPrefixes = ["numpad_", "numpad", "num_", "num", "kp_", "kp"];

    private static string? Numpad(string k)
    {
        var prefix = NumpadPrefixes.FirstOrDefault(k.StartsWith);
        if (prefix is null) return null;
        var rest = k[prefix.Length..];
        var name = rest switch
        {
            [var d] when char.IsAsciiDigit(d) => rest,
            "enter" or "return" => "enter",
            "add" or "plus" => "add",
            "subtract" or "sub" or "minus" => "subtract",
            "multiply" or "mul" or "times" or "*" => "multiply",
            "divide" or "div" or "slash" or "/" => "divide",
            "decimal" or "dec" or "period" or "dot" or "." or "comma" or "separator" => "decimal",
            _ => null,
        };
        return name is null ? null : "numpad" + name;
    }

    private static bool IsKnown(string k) =>
        (k.Length == 1 && char.IsAsciiLetterOrDigit(k[0])) || Special.ContainsKey(k) || (k.Length is 2 or 3 && k[0] == 'f' && int.TryParse(k[1..], out var n) && n is >= 1 and <= 24);

    // name -> (Windows virtual key, xdotool name, macOS key code)
    private static readonly Dictionary<string, (byte Vk, string X, int Mac)> Special = new()
    {
        ["enter"] = (0x0D, "Return", 36), ["tab"] = (0x09, "Tab", 48), ["esc"] = (0x1B, "Escape", 53), ["space"] = (0x20, "space", 49),
        ["backspace"] = (0x08, "BackSpace", 51), ["delete"] = (0x2E, "Delete", 117), ["insert"] = (0x2D, "Insert", 114),
        ["home"] = (0x24, "Home", 115), ["end"] = (0x23, "End", 119), ["pageup"] = (0x21, "Prior", 116), ["pagedown"] = (0x22, "Next", 121),
        ["up"] = (0x26, "Up", 126), ["down"] = (0x28, "Down", 125), ["left"] = (0x25, "Left", 123), ["right"] = (0x27, "Right", 124),
        ["printscreen"] = (0x2C, "Print", 105), ["minus"] = (0xBD, "minus", 27), ["equals"] = (0xBB, "equal", 24),
        ["comma"] = (0xBC, "comma", 43), ["period"] = (0xBE, "period", 47), ["slash"] = (0xBF, "slash", 44), ["semicolon"] = (0xBA, "semicolon", 41),
        ["bracketleft"] = (0xDB, "bracketleft", 33), ["bracketright"] = (0xDD, "bracketright", 30),
        ["playpause"] = (0xB3, "XF86AudioPlay", -1), ["nexttrack"] = (0xB0, "XF86AudioNext", -1), ["prevtrack"] = (0xB1, "XF86AudioPrev", -1),
        ["mute"] = (0xAD, "XF86AudioMute", -1), ["volumeup"] = (0xAF, "XF86AudioRaiseVolume", -1), ["volumedown"] = (0xAE, "XF86AudioLowerVolume", -1),
        // the keypad (#270): its own keys, not the number row, so a shortcut bound to Numpad3 (Discord, games) is matched
        ["numpad0"] = (0x60, "KP_0", 82), ["numpad1"] = (0x61, "KP_1", 83), ["numpad2"] = (0x62, "KP_2", 84), ["numpad3"] = (0x63, "KP_3", 85),
        ["numpad4"] = (0x64, "KP_4", 86), ["numpad5"] = (0x65, "KP_5", 87), ["numpad6"] = (0x66, "KP_6", 88), ["numpad7"] = (0x67, "KP_7", 89),
        ["numpad8"] = (0x68, "KP_8", 91), ["numpad9"] = (0x69, "KP_9", 92),
        ["numpadmultiply"] = (0x6A, "KP_Multiply", 67), ["numpadadd"] = (0x6B, "KP_Add", 69), ["numpadsubtract"] = (0x6D, "KP_Subtract", 78),
        ["numpaddecimal"] = (0x6E, "KP_Decimal", 65), ["numpaddivide"] = (0x6F, "KP_Divide", 75),
        // Windows has no key code of its own for the keypad's Enter: it is VK_RETURN with the extended flag (WinExtended)
        ["numpadenter"] = (0x0D, "KP_Enter", 76),
    };

    /// <summary>
    /// Keys that Windows tells apart from another key only by the "extended" flag: the keypad's Enter (VK_RETURN, like the
    /// main Enter) and its / (whose scan code is the main / key's).
    /// </summary>
    internal static bool WinExtended(string k) => k is "numpadenter" or "numpaddivide";

    public static void SendKeys(string spec)
    {
        var combos = Parse(spec);
        foreach (var combo in combos)
        {
            Send(combo);
            if (combos.Count > 1) Thread.Sleep(60);
        }
    }

    /// <summary>
    /// The Windows virtual-key code for a normalized key name. Modifiers are the left-hand keys (VK_LSHIFT, not the
    /// generic VK_SHIFT): apps that read raw input, Discord among them, could not tell which Shift went down (#98).
    /// </summary>
    internal static byte WinVk(string k) => k switch
    {
        "ctrl" => 0xA2, "shift" => 0xA0, "alt" => 0xA4, "win" => 0x5B,
        _ when Special.TryGetValue(k, out var s) => s.Vk,
        _ when k[0] == 'f' && k.Length > 1 => (byte)(0x70 + int.Parse(k[1..]) - 1),
        _ => (byte)char.ToUpperInvariant(k[0]),
    };

    private static void Send(List<string> combo) => SendCombo(combo);

    /// <summary>
    /// A mouse "move" of zero pixels: nothing on screen changes, but this process becomes the one that received the last
    /// input, which Windows requires before it lets a process bring a window to the front.
    /// </summary>
    internal static bool NudgeInput() =>
        SendInput(1, [new INPUT { type = 0 /* MOUSE */, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 1 /* MOVE, by 0 */ } } }], Marshal.SizeOf<INPUT>()) == 1;

    /// <summary>Presses one parsed combo; false when Windows took none or only part of the input.</summary>
    public static bool SendCombo(List<string> combo)
    {
        var keys = combo.Select(k => (Vk: WinVk(k), Extended: WinExtended(k))).ToList();
        var inputs = new List<INPUT>();
        foreach (var (vk, ext) in keys) inputs.Add(Key(vk, false, ext));
        foreach (var (vk, ext) in Enumerable.Reverse(keys)) inputs.Add(Key(vk, true, ext));
        return SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<INPUT>()) == inputs.Count;
    }

    public static void TypeText(string text) => TryTypeText(text, CancellationToken.None);

    /// <summary>Types the text; false when Windows took none or only part of the input (SendInput doesn't wait).</summary>
    public static bool TryTypeText(string text, CancellationToken ct)
    {
        var inputs = new List<INPUT>();
        foreach (var ch in text.Replace("\r\n", "\n"))
        {
            if (ch == '\n') { inputs.Add(Key(0x0D, false)); inputs.Add(Key(0x0D, true)); continue; }
            inputs.Add(Unicode(ch, false));
            inputs.Add(Unicode(ch, true));
        }
        return SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<INPUT>()) == inputs.Count;
    }

    // arrows, Home/End, Insert/Delete, PageUp/PageDown and the right-hand keys need the "extended" flag
    private static bool Extended(byte vk) => vk is >= 0x21 and <= 0x2E or 0x5B;

    private static INPUT Key(byte vk, bool up, bool forceExtended = false)
    {
        // the scan code too: raw-input apps tell keys apart (and left from right) by it, and 0 is no key at all.
        // MAPVK_VK_TO_VSC_EX marks the media keys with E0; the arrows and the Home/End block share their codes with
        // the keypad, so they still come from the list above.
        var sc = MapVirtualKeyW(vk, 4);
        var extended = forceExtended || Extended(vk) || (sc >> 8) is 0xE0 or 0xE1;
        return new()
        {
            type = 1,
            u = new InputUnion { ki = new KEYBDINPUT { wVk = vk, wScan = (ushort)(sc & 0xFF), dwFlags = (up ? 2u : 0u) | (extended ? 1u : 0u) } },
        };
    }

    private static INPUT Unicode(char ch, bool up) => new()
    {
        type = 1,
        u = new InputUnion { ki = new KEYBDINPUT { wScan = ch, dwFlags = 4u /* UNICODE */ | (up ? 2u : 0u) } },
    };

    [DllImport("user32.dll")] private static extern uint MapVirtualKeyW(uint code, uint mapType);
    [DllImport("user32.dll", EntryPoint = "SendInput", SetLastError = true)] private static extern uint SendInputNative(uint count, INPUT[] inputs, int size);
    // the tests run this build: their keys and mouse never reach the desktop (see SideEffects)
    private static uint SendInput(uint count, INPUT[] inputs, int size) => SideEffects.Blocked ? count : SendInputNative(count, inputs, size);
    [StructLayout(LayoutKind.Sequential)] private struct INPUT { public uint type; public InputUnion u; }
    [StructLayout(LayoutKind.Explicit)] private struct InputUnion { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
    [StructLayout(LayoutKind.Sequential)] private struct KEYBDINPUT { public ushort wVk; public ushort wScan; public uint dwFlags; public uint time; public nint dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)] private struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public nint dwExtraInfo; }

    private const uint INPUT_MOUSE = 0;
    private const uint MOUSEEVENTF_MOVE = 0x0001;
    private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
    private const uint MOUSEEVENTF_LEFTUP = 0x0004;
    private const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
    private const uint MOUSEEVENTF_RIGHTUP = 0x0010;
    private const uint MOUSEEVENTF_WHEEL = 0x0800;
    private const uint MOUSEEVENTF_HWHEEL = 0x01000;

    private static INPUT MouseInput(int dx, int dy, uint mouseData, uint flags) => new()
    {
        type = INPUT_MOUSE,
        u = new InputUnion { mi = new MOUSEINPUT { dx = dx, dy = dy, mouseData = mouseData, dwFlags = flags } },
    };

    /// <summary>
    /// Moves the pointer by the panel's movement, in the screen's logical pixels. A relative SendInput move would go
    /// through Windows' pointer speed and "Enhance pointer precision" on top of the panel's own acceleration (the
    /// pointer then overshoots); this places the pointer absolutely instead, so the panel's curve is the only one.
    /// </summary>
    public static void MouseMove(int dx, int dy)
    {
        if (TestMouseSink is not null) { TestMouseSink(new MouseCall("move", dx, dy, 0)); return; }
        // physical pixels for the cursor, the monitor and the virtual desktop, whatever this process's DPI mode is
        var previous = SetThreadDpiAwarenessContext(PerMonitorAwareV2);
        try
        {
            if (!GetCursorPos(out var at)) { SendRelative(dx, dy); return; }
            var monitor = MonitorFromPoint(at, 2 /* NEAREST */);
            var scale = GetDpiForMonitor(monitor, 0 /* EFFECTIVE */, out var dpi, out _) == 0 && dpi > 0 ? dpi / 96.0 : 1.0;
            lock (MoveGate)
            {
                // fractions of a pixel carry over, so slow moves on a scaled screen don't stall
                if (Environment.TickCount64 - _lastMove > 500) _restX = _restY = 0;
                _lastMove = Environment.TickCount64;
                _restX += dx * scale; _restY += dy * scale;
                var mx = (int)Math.Truncate(_restX); var my = (int)Math.Truncate(_restY);
                _restX -= mx; _restY -= my;
                if (mx == 0 && my == 0) return;
                int left = GetSystemMetrics(76), top = GetSystemMetrics(77), width = GetSystemMetrics(78), height = GetSystemMetrics(79);
                if (width <= 0 || height <= 0) { SendRelative(mx, my); return; }
                var x = Math.Clamp(at.X + mx, left, left + width - 1);
                var y = Math.Clamp(at.Y + my, top, top + height - 1);
                INPUT[] inputs = [MouseInput(Normalized(x - left, width), Normalized(y - top, height), 0, MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK)];
                SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
            }
        }
        finally { if (previous != 0) SetThreadDpiAwarenessContext(previous); }
    }

    /// <summary>
    /// The 0..65535 coordinate Windows maps back to exactly this pixel (it takes floor(n * size / 65536)): rounding
    /// instead could land a pixel short and make one-pixel moves stall.
    /// </summary>
    internal static int Normalized(int pixel, int size) => (int)(((long)pixel * 65536 + size - 1) / size);

    private static void SendRelative(int dx, int dy)
    {
        INPUT[] inputs = [MouseInput(dx, dy, 0, MOUSEEVENTF_MOVE)];
        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
    }

    private static readonly object MoveGate = new();
    private static double _restX, _restY;
    private static long _lastMove;
    private static readonly nint PerMonitorAwareV2 = -4;
    private const uint MOUSEEVENTF_ABSOLUTE = 0x8000;
    private const uint MOUSEEVENTF_VIRTUALDESK = 0x4000;
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [DllImport("user32.dll")] private static extern nint SetThreadDpiAwarenessContext(nint context);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT point);
    [DllImport("user32.dll")] private static extern nint MonitorFromPoint(POINT point, uint flags);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(nint monitor, int type, out uint dpiX, out uint dpiY);

    public static void MouseClick()
    {
        if (TestMouseSink is not null) { TestMouseSink(new MouseCall("click", 0, 0, 0)); return; }
        INPUT[] inputs = [MouseInput(0, 0, 0, MOUSEEVENTF_LEFTDOWN), MouseInput(0, 0, 0, MOUSEEVENTF_LEFTUP)];
        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
    }

    public static void MouseRightClick()
    {
        if (TestMouseSink is not null) { TestMouseSink(new MouseCall("rightClick", 0, 0, 0)); return; }
        INPUT[] inputs = [MouseInput(0, 0, 0, MOUSEEVENTF_RIGHTDOWN), MouseInput(0, 0, 0, MOUSEEVENTF_RIGHTUP)];
        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
    }

    public static void MouseScroll(int delta)
    {
        if (delta == 0) return;
        if (TestMouseSink is not null) { TestMouseSink(new MouseCall("scroll", 0, 0, delta)); return; }
        INPUT[] inputs = [MouseInput(0, 0, (uint)delta, MOUSEEVENTF_WHEEL)];
        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
    }

    public static void MouseHorizontalScroll(int delta)
    {
        if (delta == 0) return;
        if (TestMouseSink is not null) { TestMouseSink(new MouseCall("hscroll", 0, 0, delta)); return; }
        INPUT[] inputs = [MouseInput(0, 0, (uint)delta, MOUSEEVENTF_HWHEEL)];
        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
    }

    public static void MouseDown()
    {
        if (TestMouseSink is not null) { TestMouseSink(new MouseCall("mouseDown", 0, 0, 0)); return; }
        INPUT[] inputs = [MouseInput(0, 0, 0, MOUSEEVENTF_LEFTDOWN)];
        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
    }

    public static void MouseUp()
    {
        if (TestMouseSink is not null) { TestMouseSink(new MouseCall("mouseUp", 0, 0, 0)); return; }
        INPUT[] inputs = [MouseInput(0, 0, 0, MOUSEEVENTF_LEFTUP)];
        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
    }
    /// <summary>Ctrl + the wheel in one go, so Ctrl is never left down: how a touchpad's pinch zooms.</summary>
    public static void MouseZoom(int delta)
    {
        if (delta == 0) return;
        if (TestMouseSink is not null) { TestMouseSink(new MouseCall("zoom", 0, 0, delta)); return; }
        INPUT[] inputs = [Key(0xA2, false), MouseInput(0, 0, (uint)delta, MOUSEEVENTF_WHEEL), Key(0xA2, true)];
        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
    }

    public static void MouseMiddleClick()
    {
        if (TestMouseSink is not null) { TestMouseSink(new MouseCall("middleClick", 0, 0, 0)); return; }
        INPUT[] inputs = [MouseInput(0, 0, 0, 0x0020 /* MIDDLEDOWN */), MouseInput(0, 0, 0, 0x0040 /* MIDDLEUP */)];
        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
    }

    /// <summary>
    /// A three- or four-finger swipe or tap from the Trackpad widget, doing what this PC's touchpad settings say (see
    /// WindowsGestures.cs); <paramref name="step"/> &gt; 0 is a swipe whose fingers slide on.
    /// </summary>
    public static bool MouseGesture(string type, Action<Exception>? onFailure = null, int step = 0)
    {
        if (TestMouseSink is not null) { TestMouseSink(new MouseCall(type, 0, 0, step)); return true; }
        try { return WindowsGestures.Run(type, step); }
        catch (Exception ex) { onFailure?.Invoke(ex); return false; }
    }
}
