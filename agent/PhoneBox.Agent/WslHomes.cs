using System.Diagnostics;

namespace PhoneBox.Agent;

/// <summary>
/// The home folders of the running WSL distros' default users, as seen from Windows (\\wsl.localhost\&lt;distro&gt;\...),
/// so Claude Code running inside WSL can be watched like the native one: only distros that are running right now, and
/// only the default user's home. A share
/// of a stopped distro is never touched, because opening it would start the distro: callers ask for a fresh list
/// (<see cref="Running"/>) right before they read files under it.
/// </summary>
public static class WslHomes
{
    private const int MaxDistros = 8;

    /// <param name="Distro">The distro's name, as wsl.exe lists it.</param>
    /// <param name="Root">The distro's share: \\wsl.localhost\&lt;distro&gt;.</param>
    /// <param name="Home">The default user's home under the share.</param>
    public sealed record Entry(string Distro, string Root, string Home);

    // Looking the default user's home up reads two files and the registry, so a found home is kept per distro for a
    // minute: a default user changed in /etc/wsl.conf takes over within that. A failed lookup (a share still waking
    // up) is not kept, so the next refresh tries again.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (string Home, long At)> HomeCache = new();
    private const int HomeCacheMs = 60_000;

    /// <summary>
    /// The running distros' homes, from a `wsl.exe --list --running` query made now (Windows only; elsewhere, and
    /// without WSL, empty). Tests give the distro names and the share root.
    /// </summary>
    public static IReadOnlyList<Entry> Running(IReadOnlyList<string>? distroNames = null, string? shareRoot = null)
    {
        if (distroNames is null && !OperatingSystem.IsWindows()) return [];
        var names = distroNames ?? ParseRunningDistros(RunningListOutput());
        var homes = new List<Entry>();
        foreach (var name in names.Take(MaxDistros))
        {
            var root = (shareRoot ?? @"\\wsl.localhost\") + name;
            var now = Environment.TickCount64;
            string? home;
            if (HomeCache.TryGetValue(root, out var cached) && now - cached.At < HomeCacheMs) home = cached.Home;
            else
            {
                home = DefaultUserHome(root, name);
                if (home is null) { HomeCache.TryRemove(root, out _); continue; }
                HomeCache[root] = (home, now);
            }
            // the home from /etc/passwd is distro-absolute (/home/user, /root): it sits under the share root, written
            // with this system's separators (\\wsl.localhost\<distro>\home\user, not ...\home/user)
            homes.Add(new Entry(name, root, Path.Combine(root, home.TrimStart('/', '\\').Replace('/', Path.DirectorySeparatorChar))));
        }
        return homes;
    }

    /// <summary>Whether a distro runs right now (a fresh `wsl.exe --list --running` query; false without WSL).</summary>
    public static bool IsRunning(string distro) =>
        OperatingSystem.IsWindows()
        && ParseRunningDistros(RunningListOutput()).Contains(distro, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Whether Linux process <paramref name="pid"/> runs in the distro behind <paramref name="root"/>, read from its
    /// /proc. With <paramref name="procStart"/> (Claude Code writes the process's start time in clock ticks, field 22 of
    /// /proc/&lt;pid&gt;/stat) a process that only reuses the PID of a session that was killed does not count.
    /// </summary>
    public static bool Alive(string root, int pid, long? procStart)
    {
        if (pid <= 0) return false;
        try
        {
            var stat = File.ReadAllText(Path.Combine(root, "proc", pid.ToString(System.Globalization.CultureInfo.InvariantCulture), "stat"));
            return procStart is not { } expected || StartTime(stat) is not { } actual || actual == expected;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Field 22 (starttime) of a /proc/&lt;pid&gt;/stat line, or null when the line cannot be read. The
    /// command name (field 2) is in parentheses and may itself hold spaces and ")", so fields are counted from the last ")".</summary>
    internal static long? StartTime(string stat)
    {
        var close = stat.LastIndexOf(')');
        if (close < 0) return null;
        // after ") " come fields 3, 4, ...: starttime (22) is the 20th of them
        var rest = stat[(close + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return rest.Length >= 20 && long.TryParse(rest[19], System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out var ticks) ? ticks : null;
    }

    /// <summary>
    /// The home directory of the distro's default user — the one Claude Code in that distro runs under — so
    /// another user's own loopback service is never read. Resolved from /etc/wsl.conf's [user] default= first, then
    /// the registry's DefaultUid for the distro, each mapped to a home through /etc/passwd; a /home/&lt;name&gt; that
    /// exists is the fallback for a named user. null = could not be determined: the distro is skipped.
    /// </summary>
    internal static string? DefaultUserHome(string root, string distroName)
    {
        try
        {
            var name = WslConfDefaultUser(root);
            var uid = name is null ? RegistryDefaultUid(distroName) : null;
            if (name is null && uid is null) return null;
            var passwd = ReadSmallFile(Path.Combine(root, "etc", "passwd"));
            if (passwd is not null)
            {
                foreach (var line in passwd.Split('\n'))
                {
                    var f = line.TrimEnd('\r').Split(':');
                    if (f.Length < 6) continue;
                    var matchesUser = name is not null && f[0] == name;
                    var matchesUid = uid is int u && f.Length > 2 && int.TryParse(f[2], out var fu) && fu == u;
                    if (matchesUser || matchesUid) return f[5].Length > 0 ? f[5] : null;
                }
            }
            if (name is not null)
            {
                // distro-absolute like the passwd answer: the caller puts it under the share root
                if (Directory.Exists(Path.Combine(root, "home", name))) return "/home/" + name;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return null;
    }

    /// <summary>The default= name under [user] in the distro's /etc/wsl.conf, or null.</summary>
    private static string? WslConfDefaultUser(string root)
    {
        var conf = ReadSmallFile(Path.Combine(root, "etc", "wsl.conf"));
        if (conf is null) return null;
        var inUser = false;
        foreach (var raw in conf.Split('\n'))
        {
            var line = raw.TrimEnd('\r').Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            if (line.StartsWith('[')) { inUser = line.Equals("[user]", StringComparison.OrdinalIgnoreCase); continue; }
            if (inUser && line.StartsWith("default=", StringComparison.OrdinalIgnoreCase))
            {
                var name = line["default=".Length..].Trim().Trim('"');
                return name.Length > 0 ? name : null;
            }
        }
        return null;
    }

    /// <summary>The distro's DefaultUid from the registry (no share access, no VM start), or null.</summary>
    private static int? RegistryDefaultUid(string distroName)
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            using var lxss = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Lxss");
            if (lxss is null) return null;
            foreach (var guid in lxss.GetSubKeyNames())
            {
                using var key = lxss.OpenSubKey(guid);
                if ((key?.GetValue("DistributionName") as string) == distroName)
                    return key?.GetValue("DefaultUid") as int?;
            }
        }
        catch (Exception ex) when (ex is System.IO.IOException or System.Security.SecurityException) { }
        return null;
    }

    private static string? ReadSmallFile(string path)
    {
        try { return File.ReadAllText(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>stdout of `wsl.exe --list --running --quiet`, or null when the query could not run (no WSL, no
    /// wsl.exe). --quiet prints just the names: no localized header, no " (Default)" marker, no "no distributions"
    /// line that a parser could mistake for a name.</summary>
    internal static string? RunningListOutput()
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "wsl.exe",
                ArgumentList = { "--list", "--running", "--quiet" }, // a query: it never starts the VM or a distro
                UseShellExecute = false,
                RedirectStandardOutput = true,
                CreateNoWindow = true,
            };
            using var p = Process.Start(psi);
            if (p is null) return null;
            // Drained asynchronously, so a wsl.exe that hangs with stdout open cannot block past the deadline
            // below — a synchronous ReadToEnd would wait forever before the timeout even runs. A complete
            // --list --running answer is a few hundred bytes and lands long before the deadline; whatever has
            // arrived by then is what gets parsed.
            var read = p.StandardOutput.ReadToEndAsync();
            if (!p.WaitForExit(5000))
            {
                try { p.Kill(entireProcessTree: true); } catch (Exception) { }
                read.Wait(1000); // let the reader finish so the handles close; the output is not used
                return null;
            }
            return read.GetAwaiter().GetResult(); // the process has exited: the pipe closes and the read completes
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or AggregateException)
        {
            return null; // no WSL installed, or the query could not start
        }
    }

    /// <summary>The distro names in `wsl.exe` list output: NULs (piped UTF-16) and any header or footer line
    /// dropped. --quiet makes both unlikely, but older builds may not honour it.</summary>
    internal static List<string> ParseRunningDistros(string? output)
    {
        var names = new List<string>();
        if (string.IsNullOrEmpty(output)) return names;
        foreach (var raw in output.Replace("\0", "").Split('\r', '\n'))
        {
            var name = raw.Trim();
            if (name.Length == 0 || name.Contains(':')) continue; // "Windows Subsystem for Linux Distributions:"
            var cut = name.IndexOf(" (Default)", StringComparison.OrdinalIgnoreCase);
            if (cut > 0) name = name[..cut].Trim();
            if (name.Length > 0) names.Add(name);
        }
        return names;
    }
}
