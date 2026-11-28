using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace PhoneBox.Agent;

/// <param name="Status">busy | waiting | shell | idle</param>
/// <param name="Title">The chat's title: carried only while the user shares session titles (Claude Code's own setting).</param>
public sealed record AgentSession(string Id, string Tool, string Name, string Project, string Status,
    string? WaitingFor, long Since, long StartedAt, int? Pid = null,
    string? Model = null, string? Effort = null, long? TotalTokens = null, long? InputTokens = null,
    long? OutputTokens = null, long? CachedInputTokens = null, long? ReasoningTokens = null,
    long? LastInputTokens = null, long? ContextWindow = null, long? TurnStartedAt = null,
    string? Outcome = null, string? LastTool = null, string? Title = null);

/// <summary>
/// Watches running Claude Code sessions (local and read-only): ~/.claude/sessions/{pid}.json, the status files Claude
/// Code writes itself, plus the extra Claude Code config folders and, when that is on, Claude Code inside WSL.
/// </summary>
public sealed partial class SessionMonitor(ILogger<SessionMonitor> log, ConfigStore? config = null) : BackgroundService
{
    private static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    // the rows and the extra Claude Code folder each was read from (session id -> folder), published together so a
    // conversation is read from the folder that produced its row
    private sealed record Published(IReadOnlyList<AgentSession> Sessions, IReadOnlyDictionary<string, string> ExtraDirs);
    private volatile Published _pub = new([], new Dictionary<string, string>());

    /// <summary>
    /// The sessions, for everything that sends them anywhere (the live stream, /api/work, the rules). This is the one
    /// place they leave this class, so the title setting is applied here: Claude Code's chats carry a title only
    /// while Settings › Claude Code › "Show session titles on the phone" is on.
    /// </summary>
    public IReadOnlyList<AgentSession> Snapshot() => Shown(_pub.Sessions);

    /// <summary>The sessions (as <see cref="Snapshot"/>) and the extra Claude Code config folder <paramref name="sessionId"/>
    /// runs from (null for ~/.claude and WSL), both from one published read.</summary>
    public (IReadOnlyList<AgentSession> Sessions, string? ClaudeDir) ConversationSource(string sessionId)
    {
        var p = _pub;
        return (Shown(p.Sessions), p.ExtraDirs.GetValueOrDefault(sessionId));
    }

    private IReadOnlyList<AgentSession> Shown(IReadOnlyList<AgentSession> all) =>
        ShareTitles || !all.Any(s => s.Title is not null) ? all : all.Select(s => s with { Title = null }).ToList();

    private bool ShareTitles => config?.Get().Claude.ShareSessionTitles ?? false;

    /// <summary>For tests: what the monitor has read, without running its loop.</summary>
    internal IReadOnlyList<AgentSession> Sessions { set => _pub = _pub with { Sessions = value }; }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var list = new List<AgentSession>();
            try { list.AddRange(ReadClaude(titles: ShareTitles)); } catch (Exception ex) { log.LogDebug("claude sessions: {Msg}", ex.Message); }
            var (extraRows, extraDirs) = ReadExtraClaude(config?.Get().Claude.ExtraCredentialDirs ?? [], taken: list.Select(s => s.Id).ToList());
            list.AddRange(extraRows);
            // Claude Code inside WSL (Windows only; off until "Also watch Claude Code in WSL" is on)
            try { list.AddRange(ReadWsl(config?.Get().Claude.WatchWsl == true)); }
            catch (Exception ex) { log.LogDebug("wsl sessions: {Msg}", ex.Message); }
            _pub = new(list, extraDirs);
            ClaudeTranscript.Trim(list.Where(s => s.Tool == "claude").Select(s => s.Id["claude:".Length..]), config?.Get().Claude.ShareConversation ?? false);
            await Task.Delay(2000, ct);
        }
    }

    // WSL is read less often than the native folders: a share read is a round trip into the VM, and each round
    // starts with a `wsl.exe --list --running` query.
    private const int WslRefreshMs = 5000;
    private IReadOnlyList<AgentSession> _wslSessions = [];
    private long _nextWsl;
    // the distro and home each WSL Claude Code session was read from, for its conversation (session id -> where)
    private volatile IReadOnlyDictionary<string, (string Distro, string Home)> _wslHomes = new Dictionary<string, (string, string)>();

    /// <summary>The distro and home a Claude Code session's files are under when it runs inside WSL (null for a native
    /// one), so its conversation is read from the distro.</summary>
    public (string Distro, string Home)? WslOf(string sessionId) => _wslHomes.TryGetValue(sessionId, out var where) ? where : null;

    /// <summary>The home to read a session's conversation from: null for a native session, and for a WSL session only
    /// while its distro still runs (asked right before the read, so a distro that stopped since is not started by it).</summary>
    /// <param name="usable">False for a WSL session whose distro has stopped: nothing may be read for it.</param>
    /// <summary>Claude Code sessions of the extra config folders (Settings › Claude Code › other accounts). An id in
    /// <paramref name="taken"/> (already read from ~/.claude) is left out, so its row and its conversation come from one folder. Also returns the folder each row was read from (session id -> folder).</summary>
    internal (List<AgentSession> Rows, Dictionary<string, string> Dirs) ReadExtraClaude(IReadOnlyList<ClaudeCredentialDir> extra, Func<int, bool>? isAlive = null, IEnumerable<string>? taken = null)
    {
        var list = new List<AgentSession>();
        var dirs = new Dictionary<string, string>();
        var seen = new HashSet<string>(taken ?? []);
        foreach (var d in extra)
        {
            var dir = d.FullPath();
            try
            {
                foreach (var s in ReadClaude(isAlive: isAlive, titles: ShareTitles, configDir: dir))
                {
                    // one source per id: a folder listed twice, or a session copied from another account, shows once
                    if (!seen.Add(s.Id)) continue;
                    list.Add(s);
                    dirs[s.Id] = dir;
                }
            }
            catch (Exception ex) { log.LogDebug("claude sessions ({Label}): {Msg}", d.Label, ex.Message); }
        }
        return (list, dirs);
    }

    public string? ConversationHome(string sessionId, out bool usable, Func<string, bool>? isRunning = null)
    {
        usable = true;
        if (WslOf(sessionId) is not { } where) return null;
        usable = (isRunning ?? WslHomes.IsRunning)(where.Distro);
        return usable ? where.Home : null;
    }

    /// <summary>
    /// Claude Code sessions of the running WSL distros' default users, refreshed every <see cref="WslRefreshMs"/>. The
    /// running-distro query comes right before the reads under its shares, so a distro that has stopped is not on the
    /// list and is not started by a read.
    /// </summary>
    /// <param name="running">The running distros; tests give their own, production asks wsl.exe.</param>
    internal IReadOnlyList<AgentSession> ReadWsl(bool claude, Func<IReadOnlyList<WslHomes.Entry>>? running = null)
    {
        if (!claude) { _wslSessions = []; _wslHomes = new Dictionary<string, (string, string)>(); _nextWsl = 0; return []; }
        if (Environment.TickCount64 < _nextWsl) return _wslSessions;
        _nextWsl = Environment.TickCount64 + WslRefreshMs;
        var list = new List<AgentSession>();
        var homes = new Dictionary<string, (string Distro, string Home)>();
        foreach (var wsl in (running ?? (() => WslHomes.Running()))())
        {
            try
            {
                foreach (var s in ReadClaude(wsl.Home, titles: ShareTitles, linuxAlive: (pid, start) => WslHomes.Alive(wsl.Root, pid, start)))
                {
                    list.Add(s);
                    homes[s.Id] = (wsl.Distro, wsl.Home);
                }
            }
            catch (Exception ex) { log.LogDebug("claude sessions in {Distro}: {Msg}", wsl.Distro, ex.Message); }
        }
        _wslHomes = homes;
        return _wslSessions = list;
    }

    // claude-mem starts short background Claude Code sessions in ~/.claude-mem/observer-sessions/<n> to write its memory notes.
    // They are not the user's work, and each one that finished showed a "finished" toast on the phone (#275).
    internal static bool IsClaudeMemObserver(string cwd) =>
        (cwd.Replace('\\', '/').TrimEnd('/') + "/").Contains("/.claude-mem/observer-sessions/", StringComparison.OrdinalIgnoreCase);

    /// <param name="linuxAlive">For sessions running inside WSL (<paramref name="homeDir"/> is then the distro user's
    /// home on the \\wsl.localhost share): whether the Linux process with this PID and start time (the status file's
    /// procStart, in clock ticks) still runs. Its PIDs mean nothing to Windows, so they are neither checked against
    /// Windows processes nor handed on (<see cref="AgentSession.Pid"/> stays null).</param>
    /// <param name="configDir">A Claude Code config folder (CLAUDE_CONFIG_DIR) to read instead of &lt;home&gt;/.claude.</param>
    internal static IEnumerable<AgentSession> ReadClaude(string? homeDir = null, Func<int, bool>? isAlive = null, bool titles = false,
        Func<int, long?, bool>? linuxAlive = null, string? configDir = null)
    {
        var claudeDir = configDir ?? Path.Combine(homeDir ?? Home, ".claude");
        var aliveCheck = isAlive ?? Alive;
        var dir = Path.Combine(claudeDir, "sessions");
        if (!Directory.Exists(dir)) yield break;
        foreach (var file in Directory.EnumerateFiles(dir, "*.json"))
        {
            AgentSession? s = null;
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                var r = doc.RootElement;
                var pid = r.TryGetProperty("pid", out var p) && p.TryGetInt32(out var pi) ? pi : 0;
                if (pid == 0) continue;
                var hasStart = long.TryParse(Str(r, "procStart"), out var procStart);
                if (linuxAlive is not null)
                {
                    if (!linuxAlive(pid, hasStart ? procStart : null)) continue;
                }
                else
                {
                    if (!aliveCheck(pid)) continue;
                    // a session that was killed leaves its file behind; Windows may give its PID to another program later
                    if (OperatingSystem.IsWindows() && hasStart && !SameStart(pid, procStart)) continue;
                }
                var cwd = Str(r, "cwd") ?? "";
                var name = Str(r, "name") ?? Path.GetFileName(cwd.TrimEnd('\\', '/'));
                var project = Path.GetFileName(cwd.TrimEnd('\\', '/'));

                if (IsClaudeMemObserver(cwd)) continue;

                s = new AgentSession(
                    Id: "claude:" + (Str(r, "sessionId") ?? pid.ToString()),
                    Tool: "claude",
                    Name: name,
                    Project: project,
                    Status: Str(r, "status") ?? "idle",
                    WaitingFor: Str(r, "waitingFor"),
                    Since: Long(r, "statusUpdatedAt") ?? Long(r, "updatedAt") ?? 0,
                    StartedAt: Long(r, "startedAt") ?? 0,
                    Pid: linuxAlive is null ? pid : null,
                    Title: titles ? ClaudeTitle(claudeDir, r, cwd, name, project) : null);
            }
            catch { /* file was being written: retry on the next pass */ }
            if (s is not null) yield return s;
        }
    }

    private sealed record TitleCacheEntry(long Length, DateTime Written, string? Custom, string? Ai);
    private static readonly ConcurrentDictionary<string, TitleCacheEntry> TitleCache = new();
    // the title is written again and again as the chat goes on, so the end of the file is enough
    private const int TitleTailBytes = 512 * 1024;

    /// <summary>
    /// The title Claude Code shows for a chat (a name you gave it, else the one it wrote itself), from the
    /// transcript at ~/.claude/projects/&lt;folder&gt;/&lt;sessionId&gt;.jsonl. Only the two title records are read: no
    /// prompts, replies or tool arguments. Null while the chat has no title yet.
    /// </summary>
    internal static string? ReadClaudeTitle(string claudeDir, string cwd, string sessionId)
    {
        try
        {
            // Claude Code names the folder after the working directory with every other character turned into "-"
            var folder = System.Text.RegularExpressions.Regex.Replace(cwd, "[^A-Za-z0-9]", "-");
            var path = Path.Combine(claudeDir, "projects", folder, sessionId + ".jsonl");
            var info = new FileInfo(path);
            if (!info.Exists) return null;
            TitleCache.TryGetValue(path, out var cached);
            if (cached is not null && cached.Length == info.Length && cached.Written == info.LastWriteTimeUtc)
                return cached.Custom ?? cached.Ai;

            // A title that has scrolled out of the tail we read is carried over, but only while the file only grew; a
            // shorter or replaced file starts again, and a file read whole has nothing to carry over.
            var carry = cached is not null && info.Length >= cached.Length && info.Length > TitleTailBytes;
            string? custom = carry ? cached!.Custom : null, ai = carry ? cached!.Ai : null;
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var length = fs.Length;
            var start = Math.Max(0, length - TitleTailBytes);
            fs.Seek(start, SeekOrigin.Begin);
            var buf = new byte[length - start];
            var read = 0;
            while (read < buf.Length) { var n = fs.Read(buf, read, buf.Length - read); if (n <= 0) break; read += n; }
            var lines = Encoding.UTF8.GetString(buf, 0, read).Split('\n');
            for (var i = start > 0 ? 1 : 0; i < lines.Length; i++) // after a seek the first line is cut off
            {
                var line = lines[i];
                var isCustom = line.Contains("\"custom-title\"", StringComparison.Ordinal);
                if (!isCustom && !line.Contains("\"ai-title\"", StringComparison.Ordinal)) continue;
                try
                {
                    using var doc = JsonDocument.Parse(line);
                    var rec = doc.RootElement;
                    var type = Str(rec, "type");
                    if (type == "custom-title") custom = CleanTitle(Str(rec, "customTitle")) ?? custom;
                    else if (type == "ai-title") ai = CleanTitle(Str(rec, "aiTitle")) ?? ai;
                }
                catch (JsonException) { /* a line still being written */ }
            }
            TitleCache[path] = new TitleCacheEntry(length, info.LastWriteTimeUtc, custom, ai);
            return custom ?? ai;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    internal const int MaxTitleChars = 200;

    /// <summary>A title as the phone gets it, whichever file it came from: trimmed and no longer than <see cref="MaxTitleChars"/>.</summary>
    internal static string? CleanTitle(string? title) =>
        string.IsNullOrWhiteSpace(title) ? null : title.Trim() is { Length: > MaxTitleChars } t ? t[..MaxTitleChars] : title.Trim();

    /// <summary>
    /// The chat's title: what the user named it, else the title Claude Code wrote (a derived name in the status file is
    /// only a placeholder such as "develop-int-61"). Null when there is none yet, or it is just the folder name.
    /// </summary>
    private static string? ClaudeTitle(string claudeDir, JsonElement status, string cwd, string name, string project)
    {
        var fromName = Str(status, "nameSource") != "derived" && Str(status, "name") is not null;
        var title = CleanTitle(fromName ? name : Str(status, "sessionId") is { Length: > 0 } id ? ReadClaudeTitle(claudeDir, cwd, id) : null);
        return title is null || title == project ? null : title;
    }

    /// <summary>Claude Code writes its process' start time (a FILETIME) into the session file; another process with the same PID started later.</summary>
    private static bool SameStart(int pid, long fileTimeUtc)
    {
        try { using var p = Process.GetProcessById(pid); return Math.Abs(p.StartTime.ToFileTimeUtc() - fileTimeUtc) < 10_000_000; } // 1 s
        catch { return true; }
    }

    private static bool Alive(int pid)
    {
        try { using var p = Process.GetProcessById(pid); return !p.HasExited; }
        catch { return false; }
    }

    private static string? Str(JsonElement e, string p) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    private static long? Long(JsonElement e, string p) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var l) ? l : null;
}

/// <summary>The "work" data the phone gets, on the live stream and on the polling path alike: the sessions.</summary>
public static class WorkFeed
{
    public static object Build(SessionMonitor sessions) => new { sessions = sessions.Snapshot() };
}
