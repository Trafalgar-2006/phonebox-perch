using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;

namespace PhoneBox.Agent;

/// <summary>
/// "Show this PC's notifications on the panel" (Settings): new Windows toasts (WhatsApp, Teams, Outlook...) appear on the
/// panel as its notification toast. Windows keeps them in a SQLite database that its notification service holds open;
/// when that file changes, a private copy is read with Windows' own SQLite (winsqlite3), so nothing here locks or writes
/// the live one. Only notifications that arrive after the switch is turned on are shown.
/// </summary>
public sealed class WindowsNotifications(ConfigStore config, PushStore push, ILogger<WindowsNotifications> log) : BackgroundService
{
    private static readonly string Live = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Microsoft", "Windows", "Notifications", "wpndatabase.db");
    private const int MaxPerLook = 4;

    public sealed record Toast(long Id, string App, string Title, string Text);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        long last = -1; // -1: not looked yet; the first look only notes where "new" starts
        var seen = DateTime.MinValue;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(2), ct);
                if (!config.Get().Bridge.PcNotifications || !File.Exists(Live)) { last = -1; continue; }
                var stamp = new[] { Live, Live + "-wal" }.Where(File.Exists).Max(File.GetLastWriteTimeUtc);
                if (stamp == seen && last >= 0) continue;
                seen = stamp;
                var (max, toasts) = Read(last);
                if (last < 0) { last = max; continue; }
                last = Math.Max(last, max);
                foreach (var t in toasts.Take(MaxPerLook))
                    push.Emit("notify", JsonSerializer.SerializeToElement(new { title = t.App + " · " + t.Title, text = t.Text, level = "info", vibrate = false }));
                if (toasts.Count > MaxPerLook)
                    push.Emit("notify", JsonSerializer.SerializeToElement(new { title = "This PC", text = $"{toasts.Count - MaxPerLook} more notifications", level = "info", vibrate = false }));
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { log.LogDebug(ex, "pc notifications"); }
        }
    }

    /// <summary>The newest notification id, and the toasts newer than <paramref name="after"/> (none when after is -1).</summary>
    private static (long Max, List<Toast> Toasts) Read(long after)
    {
        var dir = Path.Combine(Path.GetTempPath(), "perch-wpn-" + Environment.ProcessId);
        Directory.CreateDirectory(dir);
        var copy = Path.Combine(dir, "wpn.db");
        try
        {
            foreach (var suffix in new[] { "", "-wal", "-shm" })
            {
                var from = Live + suffix;
                if (!File.Exists(from)) { File.Delete(copy + suffix); continue; }
                // the notification service has it open: read it sharing everything, never lock it
                using var src = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var dst = new FileStream(copy + suffix, FileMode.Create, FileAccess.Write);
                src.CopyTo(dst);
            }
            using var db = Sqlite.Open(copy);
            var max = db.Scalar("SELECT ifnull(max(Id), 0) FROM Notification");
            var toasts = new List<Toast>();
            if (after < 0) return (max, toasts);
            foreach (var (id, payload, handler) in db.Rows(
                "SELECT n.Id, n.Payload, h.PrimaryId FROM Notification n JOIN NotificationHandler h ON h.RecordId = n.HandlerId " +
                $"WHERE n.Type = 'toast' AND n.Id > {after} ORDER BY n.Id LIMIT 50"))
                if (Parse(id, payload, handler) is { } t) toasts.Add(t);
            return (max, toasts);
        }
        finally { try { Directory.Delete(dir, true); } catch { /* a copy still open is removed next time */ } }
    }

    /// <summary>A toast's app, title and text from its XML; null for one with no text (a silent update).</summary>
    internal static Toast? Parse(long id, string payload, string handler)
    {
        try
        {
            var texts = XDocument.Parse(payload).Descendants("text").Select(t => t.Value.Trim()).Where(t => t.Length > 0).ToList();
            if (texts.Count == 0) return null;
            var text = string.Join(" · ", texts.Skip(1));
            return new Toast(id, AppName(handler), Cut(texts[0], 120), Cut(text, 400));
        }
        catch (System.Xml.XmlException) { return null; }
    }

    /// <summary>
    /// A readable app name from the handler's id: "5319275A.WhatsAppDesktop_cv1g1gvanyjgm!App" is WhatsApp,
    /// "MSTeams_8wekyb3d8bbwe!MSTeams" Teams, "com.squirrel.Discord.Discord" Discord.
    /// </summary>
    internal static string AppName(string handler)
    {
        var id = handler.Split('!')[0];
        if (id.Contains('\\')) id = Path.GetFileNameWithoutExtension(id); // a Win32 app named by its path
        id = id.Split('_')[0];
        var name = id.Split('.', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? id;
        if (Guid.TryParse(name, out _) || name.Length == 0) return "Windows";
        name = Known.TryGetValue(name, out var known) ? known : name;
        foreach (var suffix in new[] { "Desktop", "ForWindows" })
            if (name.Length > suffix.Length && name.EndsWith(suffix, StringComparison.Ordinal)) name = name[..^suffix.Length];
        return name;
    }

    private static readonly Dictionary<string, string> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        ["MSTeams"] = "Teams", ["OutlookForWindows"] = "Outlook", ["Explorer"] = "Windows", ["SecurityAndMaintenance"] = "Windows",
        ["windowscommunicationsapps"] = "Mail", ["YourPhone"] = "Phone Link", ["WindowsStore"] = "Store",
    };

    private static string Cut(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";

    /// <summary>Just enough of Windows' built-in SQLite (System32\winsqlite3.dll) to read the copy.</summary>
    private sealed class Sqlite : IDisposable
    {
        private nint _db;
        private Sqlite(nint db) => _db = db;

        public static Sqlite Open(string path)
        {
            if (sqlite3_open_v2(Encoding.UTF8.GetBytes(path + "\0"), out var db, 0x2 /* READWRITE: the copy, for its WAL */, 0) != 0)
            {
                sqlite3_close_v2(db);
                throw new IOException("could not open the notification list");
            }
            return new Sqlite(db);
        }

        public long Scalar(string sql)
        {
            var st = Prepare(sql);
            try { return sqlite3_step(st) == 100 /* ROW */ ? sqlite3_column_int64(st, 0) : 0; }
            finally { sqlite3_finalize(st); }
        }

        public IEnumerable<(long Id, string Payload, string Handler)> Rows(string sql)
        {
            var st = Prepare(sql);
            try
            {
                while (sqlite3_step(st) == 100)
                {
                    var n = sqlite3_column_bytes(st, 1);
                    var payload = n > 0 ? Encoding.UTF8.GetString(Bytes(sqlite3_column_blob(st, 1), n)) : "";
                    yield return (sqlite3_column_int64(st, 0), payload, Marshal.PtrToStringUni(sqlite3_column_text16(st, 2)) ?? "");
                }
            }
            finally { sqlite3_finalize(st); }
        }

        private static byte[] Bytes(nint p, int n) { var b = new byte[n]; Marshal.Copy(p, b, 0, n); return b; }

        private nint Prepare(string sql)
        {
            if (sqlite3_prepare16_v2(_db, sql, -1, out var st, 0) != 0) throw new IOException("the notification list has another shape");
            return st;
        }

        public void Dispose() { if (_db != 0) { sqlite3_close_v2(_db); _db = 0; } }

        [DllImport("winsqlite3.dll")] private static extern int sqlite3_open_v2(byte[] filename, out nint db, int flags, nint vfs);
        [DllImport("winsqlite3.dll")] private static extern int sqlite3_close_v2(nint db);
        [DllImport("winsqlite3.dll", CharSet = CharSet.Unicode)] private static extern int sqlite3_prepare16_v2(nint db, string sql, int bytes, out nint stmt, nint tail);
        [DllImport("winsqlite3.dll")] private static extern int sqlite3_step(nint stmt);
        [DllImport("winsqlite3.dll")] private static extern int sqlite3_finalize(nint stmt);
        [DllImport("winsqlite3.dll")] private static extern long sqlite3_column_int64(nint stmt, int col);
        [DllImport("winsqlite3.dll")] private static extern nint sqlite3_column_blob(nint stmt, int col);
        [DllImport("winsqlite3.dll")] private static extern int sqlite3_column_bytes(nint stmt, int col);
        [DllImport("winsqlite3.dll")] private static extern nint sqlite3_column_text16(nint stmt, int col);
    }
}
