using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PhoneBox.Agent;

/// <param name="Kind">headphones, mouse, keyboard, controller, laptop or other (for the icon).</param>
public sealed record DeviceBattery(string Name, int Level, string Kind, bool? Charging);

/// <summary>
/// Battery levels of wireless devices: headphones, mice, keyboards, controllers (and a laptop's own battery on Linux).
///  - Windows: Bluetooth battery property via SetupAPI (what Settings › Bluetooth shows) and Razer USB HID devices.
///  - Linux: UPower (BlueZ devices, Logitech receivers, the laptop battery).
///  - macOS: ioreg (Magic Mouse / Keyboard / Trackpad) and system_profiler (AirPods and other headphones).
/// Read every 20 seconds (a minute on macOS, where system_profiler is slow), only while a phone shows the widget.
/// </summary>
public sealed partial class BatteryMonitor(ILogger<BatteryMonitor> log) : BackgroundService
{
    private const long NoRequest = long.MinValue;
    internal const long ActiveRefreshIntervalMs = 20_000;
    /// <summary>macOS reads headphones with system_profiler, which takes seconds of CPU: keep it at once a minute.</summary>
    internal const long MacRefreshIntervalMs = 60_000;
    internal static long RefreshIntervalMs(bool macOS) => macOS ? MacRefreshIntervalMs : ActiveRefreshIntervalMs;
    private volatile IReadOnlyList<DeviceBattery> _devices = [];
    private readonly object _publishLock = new();
    private IReadOnlyList<DeviceBattery> _btDevices = [];
    private IReadOnlyList<DeviceBattery> _razerDevices = [];
    private Task? _razerTask;
    private long _lastRequest = NoRequest;
    private long? _readAt;

    public IReadOnlyList<DeviceBattery> Snapshot()
    {
        Interlocked.Exchange(ref _lastRequest, Environment.TickCount64);
        return _devices;
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var lastRequest = Interlocked.Read(ref _lastRequest);
            var now = Environment.TickCount64;
            var wanted = lastRequest != NoRequest && now - lastRequest < 120_000;
            if (wanted && (_readAt is null || now - _readAt.Value > RefreshIntervalMs(OperatingSystem.IsMacOS())))
            {
                _readAt = now;
                try
                {
                    var bt = await Task.Run(Windows, ct);
                    lock (_publishLock)
                    {
                        _btDevices = bt;
                        _devices = SortDevices(MergeRazerIntoBluetooth(_btDevices, _razerDevices));
                    }
                }
                catch (Exception ex) { log.LogDebug("batteries: {Msg}", ex.Message); }

                if (_razerTask is null || _razerTask.IsCompleted)
                {
                    _razerTask = Task.Run(() =>
                    {
                        var (razer, error) = WindowsRazer();
                        if (error is not null) log.LogDebug("batteries (razer): {Msg}", error);
                        lock (_publishLock)
                        {
                            _razerDevices = razer;
                            _devices = SortDevices(MergeRazerIntoBluetooth(_btDevices, _razerDevices));
                        }
                    }, ct);
                }
            }
            await Task.Delay(1000, ct);
        }
    }

    private static List<DeviceBattery> SortDevices(IEnumerable<DeviceBattery> list)
        => list.OrderBy(d => d.Kind == "laptop" ? 1 : 0).ThenBy(d => d.Name).ToList();


    /// <summary>Guesses the kind of device from its name.</summary>
    public static string KindOf(string name)
    {
        var n = name.ToLowerInvariant();
        if (System.Text.RegularExpressions.Regex.IsMatch(n, @"buds|airpods|headphone|headset|earbud|earphone|\bwh-|\bwf-|jabra|bose|beats|sennheiser|soundcore|\bqc\d|xm\d|arctis|hyperx cloud|blackshark|barracuda|kraken|nari|kaira|opus")) return "headphones";
        if (System.Text.RegularExpressions.Regex.IsMatch(n, @"mouse|mx master|mx anywhere|pebble|trackball|trackpad|\bm\d{3}\b|g\d{3} |basilisk|viper|deathadder|naga|orochi|cobra|lancehead|mamba")) return "mouse";
        if (System.Text.RegularExpressions.Regex.IsMatch(n, @"keyboard|keys|\bk\d{3}\b|slim|craft|magic keyboard|blackwidow|huntsman|deathstalker|ornata|tartarus")) return "keyboard";
        if (System.Text.RegularExpressions.Regex.IsMatch(n, @"controller|gamepad|xbox|dualsense|dualshock|joy-con|8bitdo")) return "controller";
        if (System.Text.RegularExpressions.Regex.IsMatch(n, @"pencil|stylus|pen\b")) return "pen";
        return "other";
    }

    internal static bool IncludeWindowsBatteryDevice(bool hasConnectedProperty, ReadOnlySpan<byte> value)
        => !hasConnectedProperty || value.Length == 0 || value[0] != 0;

    internal static string WindowsInstanceId(ReadOnlySpan<char> buffer)
    {
        var end = buffer.IndexOf('\0');
        return new string(end < 0 ? buffer : buffer[..end]);
    }

    internal sealed record BluetoothBatteryNode(string Id, bool? Connected, string? Name = null, int? Level = null);

    [GeneratedRegex(@"^(?:BTH(?:ENUM|LE)\\DEV_|BTHENUM\\[^\\]+\\[^\\]*&)([0-9A-F]{12})(?:_C[0-9A-F]{8}(?=$)|(?=\\|$))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BluetoothAddressPattern();

    internal static List<DeviceBattery> WindowsBluetoothBatteries(IEnumerable<BluetoothBatteryNode> nodes)
    {
        var devices = nodes.Select(node =>
            (Node: node, Address: BluetoothAddressPattern().Match(node.Id).Groups[1].Value)).ToList();
        // The connected node of a classic Bluetooth device may have no battery reading of its own.
        var connected = devices.Where(d => d.Node.Connected == true && d.Address.Length > 0)
            .Select(d => d.Address).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var readings = devices.Where(d => d.Node.Level is >= 0 and <= 100
                && (d.Node.Connected != false || connected.Contains(d.Address)))
            .GroupBy(d => d.Address.Length == 0 ? d.Node.Id : d.Address, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.OrderByDescending(d => d.Node.Connected == true)
                .ThenByDescending(d => KindOf(d.Node.Name ?? "") != "other")
                .ThenByDescending(d => !string.IsNullOrWhiteSpace(d.Node.Name)).First())
            .Select(d => (Name: d.Node.Name ?? "Bluetooth device", Level: d.Node.Level!.Value, d.Address)).ToList();

        return readings.Select(d =>
        {
            // The same model can be paired more than once. Show the address suffix in that case only.
            var duplicate = readings.Count(x => string.Equals(x.Name, d.Name, StringComparison.OrdinalIgnoreCase)) > 1;
            var name = duplicate && d.Address.Length > 0 ? $"{d.Name} ({d.Address[^4..]})" : d.Name;
            return new DeviceBattery(name, d.Level, KindOf(d.Name), null);
        }).ToList();
    }

    // ---------------------------------------------------------------- Windows
    private static List<DeviceBattery> Windows()
    {
        var found = new List<BluetoothBatteryNode>();
        var battery = new DEVPROPKEY { fmtid = new Guid("104EA319-6EE2-4701-BD47-8DDBF425BBE5"), pid = 2 };
        var friendly = new DEVPROPKEY { fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 14 };
        var connected = new DEVPROPKEY { fmtid = new Guid("83DA6326-97A6-4088-9453-A1923F573B29"), pid = 15 };
        var set = SetupDiGetClassDevsW(IntPtr.Zero, null, IntPtr.Zero, 0x2 | 0x4); // DIGCF_PRESENT | DIGCF_ALLCLASSES
        if (set == IntPtr.Zero || set == new IntPtr(-1)) return [];
        try
        {
            var data = new SP_DEVINFO_DATA { cbSize = (uint)Marshal.SizeOf<SP_DEVINFO_DATA>() };
            var buf = new byte[1024];
            var idBuf = new char[512];
            for (uint i = 0; SetupDiEnumDeviceInfo(set, i, ref data); i++)
            {
                if (!SetupDiGetDeviceInstanceIdW(set, ref data, idBuf, idBuf.Length, out _)) continue;
                var id = WindowsInstanceId(idBuf);
                if (!id.StartsWith("BTH", StringComparison.OrdinalIgnoreCase)) continue;
                var hasConnected = SetupDiGetDevicePropertyW(set, ref data, ref connected, out _, buf, (uint)buf.Length, out var connectedSize, 0);
                bool? isConnected = hasConnected && connectedSize > 0 ? IncludeWindowsBatteryDevice(true, buf.AsSpan(0, 1)) : null;
                if (!SetupDiGetDevicePropertyW(set, ref data, ref battery, out _, buf, (uint)buf.Length, out var size, 0) || size < 1)
                {
                    if (isConnected == true) found.Add(new BluetoothBatteryNode(id, true));
                    continue;
                }
                int level = buf[0];
                var name = SetupDiGetDevicePropertyW(set, ref data, ref friendly, out _, buf, (uint)buf.Length, out size, 0)
                    ? System.Text.Encoding.Unicode.GetString(buf, 0, (int)size).TrimEnd('\0') : null;
                found.Add(new BluetoothBatteryNode(id, isConnected, name, level));
            }
        }
        finally { SetupDiDestroyDeviceInfoList(set); }

        return WindowsBluetoothBatteries(found);
    }

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] private static extern IntPtr SetupDiGetClassDevsW(IntPtr guid, string? enumerator, IntPtr parent, uint flags);
    [DllImport("setupapi.dll")] private static extern bool SetupDiEnumDeviceInfo(IntPtr set, uint index, ref SP_DEVINFO_DATA data);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] private static extern bool SetupDiGetDeviceInstanceIdW(IntPtr set, ref SP_DEVINFO_DATA data, char[] id, int size, out int required);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] private static extern bool SetupDiGetDevicePropertyW(IntPtr set, ref SP_DEVINFO_DATA data, ref DEVPROPKEY key, out uint type, byte[] buffer, uint size, out uint required, uint flags);
    [DllImport("setupapi.dll")] private static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
    [StructLayout(LayoutKind.Sequential)] private struct SP_DEVINFO_DATA { public uint cbSize; public Guid ClassGuid; public uint DevInst; public IntPtr Reserved; }
    [StructLayout(LayoutKind.Sequential)] private struct DEVPROPKEY { public Guid fmtid; public uint pid; }

}
