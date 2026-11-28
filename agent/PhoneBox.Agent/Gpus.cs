using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PhoneBox.Agent;

/// <summary>
/// The GPU list from several sources: nvidia-smi, LibreHardwareMonitor's web server, the Windows graphics kernel
/// (D3DKMT and the GPU performance counters, the same data Task Manager shows), Linux sysfs (and DRM fdinfo for Intel's
/// load) and macOS ioreg.
/// The same card can come from more than one source; the entries are matched by name and the earlier source wins,
/// a later one only fills what the earlier one left empty (except the Windows adapter's integrated flag, see Merge).
/// </summary>
internal static partial class Gpus
{
    private const double GiB = 1024.0 * 1024 * 1024;

    /// <summary>Merges the sources (highest priority first) and puts the main GPU first: discrete before integrated, then the most video memory.</summary>
    public static List<GpuInfo> Compose(params IReadOnlyList<GpuInfo>?[] sources)
    {
        var list = new List<GpuInfo>();
        foreach (var src in sources)
        {
            if (src is null) continue;
            var taken = new HashSet<int>(); // two identical cards: each entry is matched once per source
            foreach (var g in src)
            {
                var key = Key(g.Name);
                var i = -1;
                for (var j = 0; j < list.Count && i < 0; j++)
                    if (!taken.Contains(j) && Key(list[j].Name) == key) i = j;
                if (i < 0) { list.Add(g); taken.Add(list.Count - 1); }
                else { list[i] = Merge(list[i], g); taken.Add(i); }
            }
        }
        return list.Select((g, i) => (g, i))
            .OrderBy(t => t.g.Integrated)
            .ThenByDescending(t => t.g.VramTotal ?? 0)
            .ThenBy(t => t.i)
            .Select(t => t.g)
            .ToList();
    }

    /// <summary>
    /// Fields of <paramref name="a"/> win; <paramref name="b"/> fills the gaps. One exception: the Windows adapter list
    /// (merged last) marking a GPU integrated is kept, since Windows knows a hybrid laptop's integrated GPU that the name
    /// heuristic of the sources before it can miss. A guess such as sysfs's small-VRAM rule doesn't override an earlier source.
    /// </summary>
    public static GpuInfo Merge(GpuInfo a, GpuInfo b) => a with
    {
        Util = a.Util ?? b.Util,
        Temp = a.Temp ?? b.Temp,
        Power = a.Power ?? b.Power,
        PowerLimit = a.PowerLimit ?? b.PowerLimit,
        VramUsed = a.VramUsed ?? b.VramUsed,
        VramTotal = a.VramTotal ?? b.VramTotal,
        Fan = a.Fan ?? b.Fan,
        Clock = a.Clock ?? b.Clock,
        Vendor = a.Vendor ?? b.Vendor,
        Source = a.Source is null ? b.Source : b.Source is null || a.Source.Contains(b.Source) ? a.Source : a.Source + "+" + b.Source,
        Integrated = a.Integrated || (b.Integrated && b.Source == "windows"),
        HotSpot = a.HotSpot ?? b.HotSpot,
        MemTemp = a.MemTemp ?? b.MemTemp,
        MemClock = a.MemClock ?? b.MemClock,
        SharedUsed = a.SharedUsed ?? b.SharedUsed,
        SharedTotal = a.SharedTotal ?? b.SharedTotal,
        PowerPct = a.PowerPct ?? b.PowerPct,
        FanRpm = a.FanRpm ?? b.FanRpm,
        TempMax = a.TempMax ?? b.TempMax,
        Driver = a.Driver ?? b.Driver,
    };

    /// <summary>"AMD Radeon(TM) Graphics" and "AMD Radeon Graphics" are the same card.</summary>
    public static string Key(string name) =>
        NonAlnum().Replace(name.ToLowerInvariant().Replace("(tm)", "").Replace("(r)", ""), "");

    public static string? VendorOf(string name) =>
        name.Contains("nvidia", StringComparison.OrdinalIgnoreCase) || name.Contains("geforce", StringComparison.OrdinalIgnoreCase) ? "nvidia"
        : name.Contains("amd", StringComparison.OrdinalIgnoreCase) || name.Contains("radeon", StringComparison.OrdinalIgnoreCase) ? "amd"
        : name.Contains("intel", StringComparison.OrdinalIgnoreCase) ? "intel"
        : null;

    public static string? VendorOf(uint pciVendor) => pciVendor switch
    {
        0x10de => "nvidia",
        0x1002 or 0x1022 => "amd",
        0x8086 => "intel",
        0x106b => "apple",
        0x5143 => "qualcomm",
        _ => null,
    };

    /// <summary>
    /// Integrated graphics by name: AMD APUs are "Radeon(TM) Graphics", "Radeon 780M Graphics", "Radeon RX Vega 11 Graphics";
    /// Intel's are everything but the Arc A/B cards ("Arc(TM) Graphics" and "Arc(TM) 140V GPU" are integrated too).
    /// </summary>
    public static bool LooksIntegrated(string name)
    {
        if (name.Contains("intel", StringComparison.OrdinalIgnoreCase))
            return !IntelDiscrete().IsMatch(name);
        if (name.Contains("radeon", StringComparison.OrdinalIgnoreCase) || name.StartsWith("AMD", StringComparison.OrdinalIgnoreCase))
            return name.TrimEnd().EndsWith("Graphics", StringComparison.OrdinalIgnoreCase) && !AmdDiscrete().IsMatch(name);
        return false;
    }

    // ---------------------------------------------------------------- nvidia-smi

    /// <summary>One line of <c>--query-gpu=index,utilization.gpu,temperature.gpu,power.draw,power.limit,memory.used,memory.total,fan.speed,clocks.gr,clocks.mem</c>.</summary>
    public static (int Index, GpuInfo Gpu)? ParseNvidiaLine(string line, IReadOnlyDictionary<int, (string Name, string? Driver)> names)
    {
        var f = line.Split(',').Select(s => double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : (double?)null).ToArray();
        if (f.Length < 9 || f[0] is not { } idx || idx < 0) return null;
        var (name, driver) = names.TryGetValue((int)idx, out var n) ? n : ("NVIDIA GPU", null);
        return ((int)idx, new GpuInfo(name, f[1], f[2], f[3], f[4], f[5] / 1024, f[6] / 1024, f[7], f[8],
            Vendor: "nvidia", Source: "nvidia-smi", MemClock: f.Length > 9 ? f[9] : null, Driver: driver));
    }

    /// <summary>The <c>--query-gpu=index,name,driver_version</c> answer.</summary>
    public static Dictionary<int, (string Name, string? Driver)> ParseNvidiaNames(string text)
    {
        var map = new Dictionary<int, (string, string?)>();
        foreach (var line in text.Split('\n'))
        {
            var first = line.IndexOf(',');
            if (first <= 0 || !int.TryParse(line[..first].Trim(), CultureInfo.InvariantCulture, out var i)) continue;
            var last = line.LastIndexOf(',');
            var name = (last > first ? line[(first + 1)..last] : line[(first + 1)..]).Trim();
            if (name.Length == 0) continue;
            var drv = last > first ? line[(last + 1)..].Trim() : "";
            map[i] = (name, drv.Length > 0 && drv != "[N/A]" ? drv : null);
        }
        return map;
    }

    // ---------------------------------------------------------------- LibreHardwareMonitor (web server, /data.json)

    /// <summary>
    /// The GPUs in LibreHardwareMonitor's tree. A GPU node is recognised by its HardwareId ("/gpu-amd/0", "/gpu-nvidia/0",
    /// "/gpu-intel-integrated/…") or, on older versions without ids, by its icon (ati.png, nvidia.png, intel.png).
    /// Values are formatted strings in the user's culture ("45,0 °C", "1.5 GB", "8192.0 MB"), so they are read with their unit.
    /// </summary>
    public static List<GpuInfo> ParseLhm(JsonElement root)
    {
        var list = new List<GpuInfo>();
        Walk(root);
        return list;

        void Walk(JsonElement node)
        {
            if (node.ValueKind != JsonValueKind.Object) return;
            if (LhmGpuVendor(node) is { } vendor && Str(node, "Text") is { Length: > 0 } name)
            {
                list.Add(LhmGpu(node, name, vendor));
                return;
            }
            if (node.TryGetProperty("Children", out var kids) && kids.ValueKind == JsonValueKind.Array)
                foreach (var k in kids.EnumerateArray()) Walk(k);
        }
    }

    private static string? LhmGpuVendor(JsonElement node)
    {
        if (Str(node, "HardwareId") is { } id)
            return id.StartsWith("/gpu-nvidia", StringComparison.Ordinal) ? "nvidia"
                : id.StartsWith("/gpu-amd", StringComparison.Ordinal) || id.StartsWith("/atigpu", StringComparison.Ordinal) ? "amd"
                : id.StartsWith("/gpu-intel", StringComparison.Ordinal) ? "intel"
                : id.StartsWith("/gpu", StringComparison.Ordinal) ? VendorOf(Str(node, "Text") ?? "") ?? "gpu"
                : null;
        if (Str(node, "SensorId") is not null) return null;
        return Str(node, "ImageURL") switch
        {
            { } u when u.EndsWith("/nvidia.png", StringComparison.Ordinal) => "nvidia",
            { } u when u.EndsWith("/ati.png", StringComparison.Ordinal) => "amd",
            { } u when u.EndsWith("/intel.png", StringComparison.Ordinal) => "intel",
            _ => null,
        };
    }

    private sealed record LhmSensor(string Name, string Kind, double Value);

    private static GpuInfo LhmGpu(JsonElement hw, string name, string vendor)
    {
        var sensors = new List<LhmSensor>();
        Collect(hw, null);

        double? Get(string kind, params string[] names)
        {
            foreach (var n in names)
                if (sensors.FirstOrDefault(s => s.Kind == kind && s.Name.Equals(n, StringComparison.OrdinalIgnoreCase)) is { } s) return s.Value;
            return null;
        }

        var fanRpm = sensors.FirstOrDefault(s => s.Kind == "rpm" && s.Name.StartsWith("GPU Fan", StringComparison.OrdinalIgnoreCase))?.Value;
        var integrated = Str(hw, "HardwareId")?.Contains("integrated", StringComparison.Ordinal) == true || LooksIntegrated(name);
        return new GpuInfo(name,
            Util: Get("load", "GPU Core"),
            Temp: Get("temp", "GPU Core"),
            Power: Get("power", "GPU Package", "GPU Total", "GPU Power", "GPU PPT", "GPU Core"),
            PowerLimit: null,
            VramUsed: Get("data", "GPU Memory Used", "D3D Dedicated Memory Used"),
            VramTotal: Get("data", "GPU Memory Total", "D3D Dedicated Memory Total"),
            Fan: Get("control", "GPU Fan"),
            Clock: Get("clock", "GPU Core"),
            Vendor: vendor,
            Source: "lhm",
            Integrated: integrated,
            HotSpot: Get("temp", "GPU Hot Spot"),
            MemTemp: Get("temp", "GPU Memory"),
            MemClock: Get("clock", "GPU Memory"),
            SharedUsed: Get("data", "D3D Shared Memory Used"),
            SharedTotal: Get("data", "D3D Shared Memory Total"),
            FanRpm: fanRpm);

        void Collect(JsonElement node, string? group)
        {
            if (node.TryGetProperty("Children", out var kids) && kids.ValueKind == JsonValueKind.Array && kids.GetArrayLength() > 0)
            {
                var g = Str(node, "Text");
                foreach (var k in kids.EnumerateArray()) Collect(k, g);
                return;
            }
            if (Str(node, "Text") is not { } text || Str(node, "Value") is not { } value) return;
            if (ParseLhmValue(value, Str(node, "Type") ?? group) is { } parsed)
                sensors.Add(new LhmSensor(text, parsed.Kind, parsed.Value));
        }
    }

    /// <summary>"45,0 °C" → (temp, 45). Data values come back in GB; % values are load unless the sensor is a control (fan duty).</summary>
    internal static (string Kind, double Value)? ParseLhmValue(string value, string? typeOrGroup)
    {
        var m = LhmValue().Match(value);
        if (!m.Success) return null;
        if (!double.TryParse(m.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) return null;
        var unit = m.Groups[2].Value;
        var control = typeOrGroup is "Control" or "Controls";
        return unit switch
        {
            "°C" => ("temp", v),
            "°F" => ("temp", Math.Round((v - 32) / 1.8, 1)),
            "%" => (control ? "control" : "load", v),
            "MHz" => ("clock", v),
            "GHz" => ("clock", v * 1000),
            "W" => ("power", v),
            "RPM" => ("rpm", v),
            "B" => ("data", v / GiB),
            "KB" => ("data", v / (1024.0 * 1024)),
            "MB" => ("data", Math.Round(v / 1024, 3)),
            "GB" => ("data", v),
            "TB" => ("data", v * 1024),
            _ => null,
        };
    }

    private static string? Str(JsonElement node, string key) =>
        node.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    [GeneratedRegex("[^a-z0-9]")] private static partial Regex NonAlnum();
    [GeneratedRegex(@"Arc(?:\(TM\)|™)?\s+(?:Pro\s+)?[AB]\d{2,3}", RegexOptions.IgnoreCase)] private static partial Regex IntelDiscrete();
    [GeneratedRegex(@"\bRX\s+\d{3,4}|\bPro\s+W\d|\bW\d{4}", RegexOptions.IgnoreCase)] private static partial Regex AmdDiscrete();
    [GeneratedRegex(@"^\s*(-?\d+(?:[.,]\d+)?)\s*(°C|°F|%|MHz|GHz|W|RPM|B|KB|MB|GB|TB)\s*$")] private static partial Regex LhmValue();
}
