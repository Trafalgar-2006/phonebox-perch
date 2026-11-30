using System.Text.RegularExpressions;

namespace PhoneBox.Agent;

/// <summary>
/// Video sites in a browser (Netflix, JioHotstar...) often give Windows no metadata: Chrome then reports the tab's title
/// ("Watch VisionQuest S1 Episode 8 on JioHotstar") and its own browser logo as the artwork. Such a session shows the
/// show's name with the site under it, and no artwork rather than the browser's logo. A site that does give metadata
/// (an artist: YouTube's channel, a music site's artist) is left as it is.
/// </summary>
internal static partial class BrowserMedia
{
    public static bool IsBrowser(string appId) => BrowserId().IsMatch(appId);

    /// <summary>The title and artist to show, and whether the session's artwork is real.</summary>
    public static (string Title, string Artist, bool RealArt) Tidy(string appId, string title, string artist)
    {
        title = title.Trim();
        if (!IsBrowser(appId) || artist.Trim().Length > 0) return (title, artist, true);
        if (WatchOn().Match(title) is { Success: true } w) return (w.Groups[1].Value.Trim(), w.Groups[2].Value.Trim(), false);
        if (SiteSuffix().Match(title) is { Success: true } s) return (s.Groups[1].Value.Trim(), s.Groups[2].Value.Trim(), false);
        return (title, "", false);
    }

    [GeneratedRegex(@"chrome|msedge|firefox|brave|opera|vivaldi", RegexOptions.IgnoreCase)]
    private static partial Regex BrowserId();

    // "Watch <show> on <site>" / "Watch <show> | <site>"
    [GeneratedRegex(@"^Watch\s+(.+?)\s+(?:on|\||-|–|—)\s+(\S.{0,30})$", RegexOptions.IgnoreCase)]
    private static partial Regex WatchOn();

    // "<show> | Netflix", "<video> - YouTube": the last separator, with a short site name after it
    [GeneratedRegex(@"^(.+)\s+[|\-–—]\s+([^|\-–—]{2,30})$")]
    private static partial Regex SiteSuffix();
}
