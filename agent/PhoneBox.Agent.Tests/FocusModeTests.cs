using PhoneBox.Agent;
using Xunit;

/// <summary>The phone may put the computer in a Focus session only while a shown Pomodoro widget allows it.</summary>
public class FocusModeTests
{
    private static AgentConfig Config(string widgets, bool pageEnabled = true)
    {
        var path = Path.Combine(Path.GetTempPath(), "pb-focus-" + Guid.NewGuid() + ".json");
        try
        {
            File.WriteAllText(path, $$"""
            { "pages": [ { "id": "focus", "title": "Focus", "enabled": {{(pageEnabled ? "true" : "false")}}, "widgets": [ {{widgets}} ] },
                         { "id": "home", "title": "Home", "widgets": [ { "type": "clock", "x": 0, "y": 0, "w": 3, "h": 2 } ] } ] }
            """);
            return new ConfigStore(path).Get();
        }
        finally { File.Delete(path); File.Delete(path + ".bak"); }
    }

    [Theory]
    [InlineData("""{ "type": "pomodoro", "x": 0, "y": 0, "w": 4, "h": 3, "options": { "pcFocus": true } }""", true, true)]
    [InlineData("""{ "type": "pomodoro", "x": 0, "y": 0, "w": 4, "h": 3, "options": { "pcFocus": true } }""", false, false)] // page hidden
    [InlineData("""{ "type": "pomodoro", "x": 0, "y": 0, "w": 4, "h": 3 }""", true, false)] // option off
    [InlineData("""{ "type": "note", "x": 0, "y": 0, "w": 4, "h": 3, "options": { "pcFocus": true } }""", true, false)] // not a Pomodoro
    public void OnlyAShownPomodoroWithTheOptionAllowsIt(string widget, bool pageEnabled, bool allowed) =>
        Assert.Equal(allowed, FocusMode.Allowed(Config(widget, pageEnabled)));

    [Fact]
    public void TheTestsNeverStartARealSession()
    {
        // SideEffects.Blocked is set for the whole test run: Set answers without touching Windows' Focus
        Assert.True(SideEffects.Blocked);
        var on = FocusMode.Set(true, 25);
        var off = FocusMode.Set(false, 0);
        // on a computer without Focus sessions both say so; with them, neither fails
        Assert.Equal(on is null, off is null);
    }
}
