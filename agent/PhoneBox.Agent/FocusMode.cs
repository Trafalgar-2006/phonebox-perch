using Windows.UI.Shell;

namespace PhoneBox.Agent;

/// <summary>
/// The Pomodoro widget's "Focus on the computer": a Windows Focus session (Do not disturb, and the timer in the Clock app)
/// for each focus step, ended when the step ends or pauses. Only a session this agent started is ended: one the user
/// started on the computer stays as it is.
/// </summary>
internal static class FocusMode
{
    private static readonly object Gate = new();
    private static bool _ours;

    /// <summary>Only while a Pomodoro widget on a shown page has the option on: the phone can't silence the computer otherwise.</summary>
    public static bool Allowed(AgentConfig config) =>
        config.Widgets(enabledPagesOnly: true).Any(w => w.Type == "pomodoro" && w.Bool("pcFocus") == true);

    /// <summary>Starts a session of <paramref name="minutes"/> or ends ours; an error message, or null.</summary>
    public static string? Set(bool on, int minutes)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621)) return "Focus sessions need Windows 11";
        lock (Gate)
        {
            try
            {
                if (!FocusSessionManager.IsSupported) return "Focus sessions are not available on this computer";
                // the tests run this build: they never start a session on the real computer (see SideEffects)
                if (SideEffects.Blocked) { _ours = on; return null; }
                var manager = FocusSessionManager.GetDefault();
                if (on)
                {
                    if (manager.IsFocusActive) return null; // a session is on already (perhaps the user's own): leave it
                    manager.TryStartFocusSession(DateTimeOffset.Now.AddMinutes(Math.Clamp(minutes, 1, 240)));
                    _ours = true;
                }
                else if (_ours)
                {
                    _ours = false;
                    if (manager.IsFocusActive) manager.DeactivateFocus();
                }
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }
    }
}
