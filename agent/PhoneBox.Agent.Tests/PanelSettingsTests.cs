using PhoneBox.Agent;
using Xunit;

public class PanelSettingsTests
{
    private static readonly Dictionary<string, bool> None = [];

    private static (ConfigStore Store, string Path) Make()
    {
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"phonebox-panelset-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, """
            {"pages":[{"id":"a","title":"A","widgets":[{"id":"c","type":"clock"}]},
                      {"id":"b","title":"B","widgets":[{"id":"c","type":"clock"}]},
                      {"id":"c","title":"C","enabled":false,"widgets":[{"id":"c","type":"clock"}]}]}
            """);
        return (new ConfigStore(path), path);
    }

    private static void Cleanup(string path) { File.Delete(path); File.Delete(path + ".bak"); }

    [Fact]
    public void ThePagesTakeTheNewOrderAndTheShownSet()
    {
        var (cfg, path) = Make();
        try
        {
            var r = PanelSettings.Apply(cfg, "c,a,b", "b", None);
            Assert.Equal(200, r.Status);
            Assert.Equal(["c", "a", "b"], cfg.Get().Pages.Select(p => p.Id));
            Assert.Equal([true, true, false], cfg.Get().Pages.Select(p => p.Enabled));
        }
        finally { Cleanup(path); }
    }

    [Theory]
    [InlineData("a,b", null)]        // a page left out
    [InlineData("a,a,b", null)]      // a page twice
    [InlineData("a,b,x", null)]      // a page that does not exist
    [InlineData(null, "x")]          // hiding a page that does not exist
    [InlineData(null, "a,b,c")]      // hiding every page
    public void ABadListChangesNothing(string? order, string? hidden)
    {
        var (cfg, path) = Make();
        try
        {
            var before = cfg.Version;
            Assert.Equal(400, PanelSettings.Apply(cfg, order, hidden, None).Status);
            Assert.Equal(before, cfg.Version);
            Assert.Equal(["a", "b", "c"], cfg.Get().Pages.Select(p => p.Id));
        }
        finally { Cleanup(path); }
    }

    [Fact]
    public void OnlyTheDisplaySwitchesOnTheListCanBeSet()
    {
        var (cfg, path) = Make();
        try
        {
            Assert.Equal(200, PanelSettings.Apply(cfg, null, null, new Dictionary<string, bool> { ["showSeconds"] = false, ["hour12"] = true, ["vibrate"] = false, ["idleToPanel"] = true }).Status);
            var d = cfg.Get().Display;
            Assert.False(d.ShowSeconds); Assert.Equal("true", d.Hour12); Assert.False(d.Vibrate); Assert.True(d.IdleToPanel);
            Assert.Equal(400, PanelSettings.Apply(cfg, null, null, new Dictionary<string, bool> { ["homeScreen"] = true }).Status);
        }
        finally { Cleanup(path); }
    }
}
