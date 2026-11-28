using PhoneBox.Agent;
using Xunit;

/// <summary>A gesture on the Trackpad widget does what the PC's own touchpad is set to do in Windows' Touchpad settings.</summary>
public sealed class WindowsGesturesTests
{
    private static Func<string, int?> Settings(params (string Name, int Value)[] values) =>
        name => values.Where(v => v.Name == name).Select(v => (int?)v.Value).FirstOrDefault();

    [Theory]
    // a PC whose touchpad settings were never changed
    [InlineData("swipe3up", "win+tab")]
    [InlineData("swipe3down", "win+d")]
    [InlineData("swipe3left", "alt+tab")]
    [InlineData("swipe3right", "alt+tab")]
    [InlineData("swipe4left", "ctrl+win+right")]
    [InlineData("swipe4right", "ctrl+win+left")]
    [InlineData("tap3", "win+s")]
    [InlineData("tap4", "win+n")]
    [InlineData("spread", null)]
    [InlineData("nonsense", null)]
    public void OutOfTheBoxGestures(string type, string? keys) => Assert.Equal(keys, WindowsGestures.Resolve(type, Settings()));

    [Theory]
    // this PC: four fingers set one by one in Advanced gestures (up volume up, down volume down, sideways desktops)
    [InlineData("swipe4up", "volumeup")]
    [InlineData("swipe4down", "volumedown")]
    [InlineData("swipe4left", "ctrl+win+right")]
    [InlineData("swipe4right", "ctrl+win+left")]
    [InlineData("swipe3up", "win+tab")]
    public void AdvancedGesturesAreFollowedPerDirection(string type, string keys)
    {
        var pc = Settings(("FourFingerSlideEnabled", 0xFFFF), ("FourFingerUp", 16), ("FourFingerDown", 17), ("FourFingerLeft", 4), ("FourFingerRight", 4));
        Assert.Equal(keys, WindowsGestures.Resolve(type, pc));
    }

    [Fact]
    public void AGestureTurnedOffOrUnknownDoesNothing()
    {
        Assert.Null(WindowsGestures.Resolve("swipe3up", Settings(("ThreeFingerSlideEnabled", 0))));
        Assert.Null(WindowsGestures.Resolve("tap3", Settings(("ThreeFingerTapEnabled", 0))));
        // "Custom shortcut" and codes from a newer Windows: nothing rather than a wrong action
        Assert.Null(WindowsGestures.Resolve("swipe3up", Settings(("ThreeFingerSlideEnabled", 0xFFFF), ("ThreeFingerUp", 99))));
        Assert.Null(WindowsGestures.Resolve("swipe3up", Settings(("ThreeFingerSlideEnabled", 0xFFFF))));
    }

    [Fact]
    public void AudioPresetAndTapChoices()
    {
        var audio = Settings(("ThreeFingerSlideEnabled", 3), ("ThreeFingerTapEnabled", 4), ("FourFingerTapEnabled", 3));
        Assert.Equal("volumeup", WindowsGestures.Resolve("swipe3up", audio));
        Assert.Equal("nexttrack", WindowsGestures.Resolve("swipe3right", audio));
        Assert.Equal("prevtrack", WindowsGestures.Resolve("swipe3left", audio));
        Assert.Equal(WindowsGestures.MiddleClick, WindowsGestures.Resolve("tap3", audio));
        Assert.Equal("playpause", WindowsGestures.Resolve("tap4", audio));
    }

    [Fact]
    public void OnlyTheVolumeRepeatsWhileTheFingersSlideOn()
    {
        Assert.True(WindowsGestures.Repeats("volumeup"));
        Assert.True(WindowsGestures.Repeats("volumedown"));
        Assert.False(WindowsGestures.Repeats("win+tab"));
        Assert.False(WindowsGestures.Repeats(null));
    }

    [Fact]
    public void EveryActionIsAKeySpecTheKeySenderKnows()
    {
        foreach (var keys in new[] { "alt+tab", "win+tab", "win+d", "win+home", "ctrl+win+d", "ctrl+win+f4", "alt+right", "alt+left",
                     "win+left", "win+right", "win+up", "win+down", "nexttrack", "prevtrack", "volumeup", "volumedown", "mute",
                     "ctrl+win+left", "ctrl+win+right", "win+s", "win+n", "playpause" })
            Assert.Single(KeySender.Parse(keys));
    }
}
