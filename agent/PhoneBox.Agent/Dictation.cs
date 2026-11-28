namespace PhoneBox.Agent;

/// <summary>
/// Dictation widget: the phone turns speech into text with its own recognizer and sends the text here, to be typed into
/// the app in front. With its keyboard on, the widget also types what the phone's keyboard writes, as it is written, and
/// presses a keyboard's keys (Enter, Backspace, the arrows, Ctrl + C...). Off unless the widget's own "Type the text on
/// the computer" option is on, on an enabled page of this phone. Spoken text has its control characters removed (a line
/// break would be Enter, which sends a chat message or runs a command), so Enter is pressed only with the widget's "Press
/// Enter after the text" option or as a key. Nothing typed is ever logged.
/// </summary>
public sealed class Dictation(ConfigStore config, ILogger<Dictation> log)
{
    public const string WidgetType = "dictate";
    /// <summary>
    /// The longest dictation, and the most a keystroke may type or erase. Its time budget: typing gets at most 3 s + 20 ms
    /// a character (23 s, KeySender) plus up to 2 s waiting for the previous text, inside the phone's 30 s request deadline.
    /// </summary>
    public const int MaxChars = 1000;

    internal Func<string, CancellationToken, bool> TypeText { get; set; } = KeySender.TryTypeText;
    internal Func<List<string>, bool> SendCombo { get; set; } = KeySender.SendCombo;
    internal Func<FocusedApp?> Focused { get; set; } = AppConsole.FocusedNow;
    internal bool CheckElevation { get; set; } = OperatingSystem.IsWindows();
    internal bool AgentElevated { get; set; } = Environment.IsPrivilegedProcess;

    private readonly SemaphoreSlim _typing = new(1, 1);

    /// <summary>One line of plain text: control characters become spaces, runs of spaces one, at most <see cref="MaxChars"/>.</summary>
    public static string Clean(string? text)
    {
        var line = string.Join(' ', Typed(text).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return line.Length > MaxChars ? line[..MaxChars] : line;
    }

    /// <summary>Typed text as it is, with each control character a space: one for one, so the phone's count of what it typed holds.</summary>
    public static string Typed(string? text) =>
        new((text ?? "").Select(ch => char.IsControl(ch)
            || char.GetUnicodeCategory(ch) is System.Globalization.UnicodeCategory.LineSeparator or System.Globalization.UnicodeCategory.ParagraphSeparator
            ? ' ' : ch).ToArray());

    /// <summary>
    /// The keys of a keyboard, with any of Ctrl / Alt / Shift / Win: editing keys, arrows, letters, digits and F1 to F12.
    /// Media keys, the keypad and macros stay with the shortcut keys.
    /// </summary>
    internal static bool KeyboardKey(string k) =>
        k is "enter" or "tab" or "esc" or "backspace" or "delete" or "insert" or "home" or "end" or "pageup" or "pagedown"
            or "up" or "down" or "left" or "right" or "space"
        || (k.Length == 1 && char.IsAsciiLetterOrDigit(k[0]))
        || (k.Length is 2 or 3 && k[0] == 'f' && int.TryParse(k[1..], out var n) && n is >= 1 and <= 12);

    /// <summary>Spoken text: typed with a space after it, and Enter after that with the widget's option.</summary>
    public async Task<(int Status, string? Error)> TypeAsync(string? deviceId, string? widget, string? text, CancellationToken ct)
    {
        if (Refused(deviceId, widget) is { } refused) return refused;
        if ((text ?? "").Length > MaxChars * 2) return (413, "the text is too long"); // the phone keeps to MaxChars
        var line = Clean(text);
        if (line.Length == 0) return (400, "nothing to type");
        return await Exclusive(deviceId, widget, ct, w =>
        {
            var enter = w.Bool("enter") == true;
            // a trailing space keeps the next dictation from running into this one
            if (!TypeText(enter ? line : line + " ", ct)) return (500, "the computer refused the typing");
            // a cancelled request never presses Enter: that would send or run what the caller gave up on
            ct.ThrowIfCancellationRequested();
            if (enter && !SendCombo(["enter"])) return (500, "the computer refused the Enter key");
            return (200, null);
        });
    }

    /// <summary>
    /// The phone's keyboard: <paramref name="back"/> Backspaces for what its field lost, then the text it gained, then one
    /// key (<c>enter</c>, <c>ctrl+c</c>...), each part optional and in that order.
    /// </summary>
    public async Task<(int Status, string? Error)> KeyboardAsync(string? deviceId, string? widget, int back, string? typed, string? key, CancellationToken ct)
    {
        if (Refused(deviceId, widget) is { } refused) return refused;
        if (back is < 0 or > MaxChars || (typed ?? "").Length > MaxChars) return (413, "too much at once");
        var text = Typed(typed);
        List<string>? combo = null;
        if (!string.IsNullOrWhiteSpace(key))
        {
            try
            {
                var combos = KeySender.Parse(key);
                if (combos.Count == 1 && combos[0].All(k => k is "ctrl" or "alt" or "shift" or "win" || KeyboardKey(k))) combo = combos[0];
            }
            catch (ArgumentException) { }
            if (combo is null) return (400, "not a key of the keyboard");
        }
        if (back == 0 && text.Length == 0 && combo is null) return (400, "nothing to type");
        return await Exclusive(deviceId, widget, ct, _ =>
        {
            for (var i = 0; i < back; i++)
            {
                ct.ThrowIfCancellationRequested();
                if (!SendCombo(["backspace"])) return (500, "the computer refused the Backspace key");
            }
            if (text.Length > 0 && !TypeText(text, ct)) return (500, "the computer refused the typing");
            ct.ThrowIfCancellationRequested();
            if (combo is not null && !SendCombo(combo)) return (500, "the computer refused the key");
            return (200, null);
        });
    }

    /// <summary>Why this widget may not type now, or null when it may.</summary>
    private (int, string?)? Refused(string? deviceId, string? widget)
    {
        if (PanelWidgets.Find(config.Get(), deviceId, widget, WidgetType)?.Bool("control") != true)
            return (403, "typing is off: turn on \"Type the text on the computer\" in the dictation widget's settings");
        // Windows drops input to an app running as administrator without a word (UIPI): say so instead
        if (CheckElevation && Focused() is { Elevated: true } && !AgentElevated)
            return (409, "the app in front runs as administrator, so Windows doesn't let the agent type into it");
        return null;
    }

    /// <summary>Runs <paramref name="type"/> after the text before it, if the widget still allows it then.</summary>
    private async Task<(int Status, string? Error)> Exclusive(string? deviceId, string? widget, CancellationToken ct, Func<WidgetConfig, (int, string?)> type)
    {
        if (!await _typing.WaitAsync(TimeSpan.FromSeconds(2), ct)) return (429, "still typing the previous text");
        try
        {
            // the switch can be turned off while this waited for the previous text: decide with the settings of now
            var w = PanelWidgets.Find(config.Get(), deviceId, widget, WidgetType);
            if (w?.Bool("control") != true) return (403, "typing was turned off");
            ct.ThrowIfCancellationRequested();
            return type(w);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning("dictation: typing failed ({Type})", ex.GetType().Name); // never the text
            return (500, "the text could not be typed");
        }
        finally { _typing.Release(); }
    }
}
