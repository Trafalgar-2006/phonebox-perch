using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using PhoneBox.Agent;
using Xunit;

public sealed class SessionDetailsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "pb-sessions-" + Guid.NewGuid());
    private readonly SessionMonitor _monitor = new(NullLogger<SessionMonitor>.Instance);
    private string Rollout(int daysAgo = 0)
    {
        var day = DateTime.Now.AddDays(-daysAgo);
        var dir = Path.Combine(_root, day.ToString("yyyy"), day.ToString("MM"), day.ToString("dd"));
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "rollout-2026-10-01-12345678-abcd.jsonl");
        File.WriteAllText(path, Line("session_meta", new { cwd = "/work/project" }));
        return path;
    }
    private static string Line(string type, object payload) => JsonSerializer.Serialize(new { type, timestamp = DateTimeOffset.UtcNow, payload }) + "\n";

    [Fact]
    public void Claude_NormalSession_IsReported()
    {
        var claudeDir = Path.Combine(_root, ".claude", "sessions");
        Directory.CreateDirectory(claudeDir);
        var json = JsonSerializer.Serialize(new
        {
            pid = 1122,
            sessionId = "sess-1",
            cwd = "/Users/test/workspace/my-app",
            status = "waiting",
            waitingFor = "permission prompt"
        });
        File.WriteAllText(Path.Combine(claudeDir, "1122.json"), json);

        var s = Assert.Single(SessionMonitor.ReadClaude(_root, pid => pid == 1122));
        Assert.Equal("claude", s.Tool);
        Assert.Equal("my-app", s.Project);
        Assert.Equal("waiting", s.Status);
        Assert.Equal("permission prompt", s.WaitingFor);
        Assert.Equal(1122, s.Pid);
    }

    [Fact]
    public void ExtraClaudeConfigFoldersShowTheirSessionsAndRememberWhereTheyRun()
    {
        var work = Path.Combine(_root, "claude-work");
        Directory.CreateDirectory(Path.Combine(work, "sessions"));
        File.WriteAllText(Path.Combine(work, "sessions", "4455.json"),
            JsonSerializer.Serialize(new { pid = 4455, sessionId = "abcdef12-work", cwd = "/work/api", status = "busy" }));
        var transcript = Path.Combine(work, "projects", "-work-api", "abcdef12-work.jsonl");
        Directory.CreateDirectory(Path.GetDirectoryName(transcript)!);
        File.WriteAllText(transcript, "");
        ClaudeCredentialDir[] dirs = [new() { Label = "work", Dir = work }, new() { Label = "again", Dir = work + "/" }];

        var (rows, folders) = _monitor.ReadExtraClaude(dirs, pid => pid == 4455);
        var s = Assert.Single(rows);
        Assert.Equal("claude:abcdef12-work", s.Id);
        Assert.Equal("api", s.Project);
        Assert.Equal(work, folders[s.Id]);
        Assert.Equal(transcript, ClaudeTranscript.FindFile("abcdef12-work", claudeDir: folders[s.Id]));

        // the same id already read from ~/.claude keeps that one source: no extra row, no extra folder for its conversation
        (rows, folders) = _monitor.ReadExtraClaude(dirs, pid => pid == 4455, taken: ["claude:abcdef12-work"]);
        Assert.Empty(rows);
        Assert.Empty(folders);

        (rows, folders) = _monitor.ReadExtraClaude([], pid => true);
        Assert.Empty(rows);
        Assert.Empty(folders);
    }

    [Theory]
    [InlineData("/Users/test/Projects/CodexBar", false)]
    [InlineData("/Users/test/Projects/CodexBar/Sources", false)]
    [InlineData("/Users/test/Projects/ClaudeProbeKit", false)]
    [InlineData("/Users/test/CodexBar/ClaudeProbe/subdir", false)]
    // claude-mem's background sessions write memory notes from ~/.claude-mem/observer-sessions/<n> (#275)
    [InlineData("/Users/test/.claude-mem/observer-sessions/108", true)]
    [InlineData(@"C:\Users\test\.claude-mem\observer-sessions\110\", true)]
    [InlineData("/home/test/.claude-mem/observer-sessions", true)]
    [InlineData("/home/test/.claude-mem", false)]
    [InlineData("/home/test/Projects/claude-mem/observer-sessions", false)]
    [InlineData("/home/test/Projects/claude-mem", false)]
    public void Claude_OnlyTheBackgroundToolDirectoriesAreIgnored(string cwd, bool ignored)
    {
        var claudeDir = Path.Combine(_root, ".claude", "sessions");
        Directory.CreateDirectory(claudeDir);
        File.WriteAllText(Path.Combine(claudeDir, "3344.json"),
            JsonSerializer.Serialize(new { pid = 3344, sessionId = "sess-x", cwd, status = "busy" }));

        var sessions = SessionMonitor.ReadClaude(_root, pid => pid == 3344).ToList();
        Assert.Equal(ignored ? 0 : 1, sessions.Count);
    }

    private string WriteAntigravityTranscript(string id, string lines, bool isCli = false, DateTime? writeUtc = null)
    {
        var root = Path.Combine(_root, ".gemini", isCli ? "antigravity-cli" : "antigravity");
        var logs = Path.Combine(root, "brain", id, ".system_generated", "logs");
        Directory.CreateDirectory(logs);
        var file = Path.Combine(logs, "transcript.jsonl");
        File.WriteAllText(file, lines);
        if (writeUtc is { } wt) File.SetLastWriteTimeUtc(file, wt);
        return file;
    }

    public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, true); }
}
