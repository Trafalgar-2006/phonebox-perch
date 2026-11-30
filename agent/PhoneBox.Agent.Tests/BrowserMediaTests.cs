using PhoneBox.Agent;
using Xunit;

/// <summary>A video site in a browser that gives Windows no metadata shows the show's name and the site, without the browser's logo.</summary>
public class BrowserMediaTests
{
    [Theory]
    [InlineData("Chrome", "Watch VisionQuest S1 Episode 8 on JioHotstar", "", "VisionQuest S1 Episode 8", "JioHotstar", false)]
    [InlineData("Chrome", "Stranger Things | Netflix", "", "Stranger Things", "Netflix", false)]
    [InlineData("MSEdge", "Lo-fi beats to study to - YouTube", "", "Lo-fi beats to study to", "YouTube", false)]
    [InlineData("Chrome", "Netflix", "", "Netflix", "", false)]
    // a site that gives metadata keeps it, with its artwork
    [InlineData("Chrome", "Never Gonna Give You Up", "Rick Astley", "Never Gonna Give You Up", "Rick Astley", true)]
    // not a browser: untouched, even with a separator in the title
    [InlineData("Spotify.exe", "Song - Remastered 2011", "", "Song - Remastered 2011", "", true)]
    [InlineData("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", "Watch Me on Repeat", "", "Watch Me on Repeat", "", true)]
    public void TidiesWhatABrowserReports(string app, string title, string artist, string wantTitle, string wantArtist, bool realArt) =>
        Assert.Equal((wantTitle, wantArtist, realArt), BrowserMedia.Tidy(app, title, artist));
}
