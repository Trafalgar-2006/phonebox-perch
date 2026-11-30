using PhoneBox.Agent;
using Xunit;

/// <summary>A Windows toast's XML and handler id become the panel's notification: app, title and text.</summary>
public class WindowsNotificationsTests
{
    [Theory]
    [InlineData("5319275A.WhatsAppDesktop_cv1g1gvanyjgm!App", "WhatsApp")]
    [InlineData("MSTeams_8wekyb3d8bbwe!MSTeams", "Teams")]
    [InlineData("Microsoft.OutlookForWindows_8wekyb3d8bbwe!Microsoft.OutlookforWindows", "Outlook")]
    [InlineData("com.squirrel.Discord.Discord", "Discord")]
    [InlineData("Microsoft.Windows.Explorer", "Windows")]
    [InlineData("1A2B3C4D-1111-2222-3333-444455556666_abc", "Windows")]
    [InlineData(@"C:\Program Files\Google\Chrome\Application\chrome.exe", "chrome")]
    public void TheAppIsNamedFromItsHandler(string handler, string name) =>
        Assert.Equal(name, WindowsNotifications.AppName(handler));

    [Fact]
    public void TitleAndTextComeFromTheToastsTextLines()
    {
        var t = WindowsNotifications.Parse(7, """
            <toast><visual><binding template="ToastGeneric"><text>Mom</text><text>Dinner at 8?</text><text hint-style="caption">2 new</text></binding></visual></toast>
            """, "5319275A.WhatsAppDesktop_cv1g1gvanyjgm!App");
        Assert.Equal(new WindowsNotifications.Toast(7, "WhatsApp", "Mom", "Dinner at 8? · 2 new"), t);
    }

    [Theory]
    [InlineData("<toast><visual><binding template=\"ToastGeneric\"><image src=\"x.png\"/></binding></visual></toast>")] // no text
    [InlineData("not xml at all")]
    public void AToastWithoutTextIsSkipped(string payload) =>
        Assert.Null(WindowsNotifications.Parse(1, payload, "App"));

    [Fact]
    public void LongTextIsCut()
    {
        var t = WindowsNotifications.Parse(1, $"<toast><visual><binding><text>T</text><text>{new string('a', 900)}</text></binding></visual></toast>", "App")!;
        Assert.Equal(400, t.Text.Length);
        Assert.EndsWith("…", t.Text);
    }
}
