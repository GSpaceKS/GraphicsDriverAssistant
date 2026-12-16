using Microsoft.Win32;

namespace GraphicsDriverAssistant;

public sealed class LocalDevice
{
    public string GpuName { get; init; } = "";
    public string NvidiaGpuName { get; init; } = "";
    public string AmdGpuName { get; init; } = "";
    public string DriverVersion { get; init; } = "";
    public string OsName { get; init; } = "";
    public string OsId { get; init; } = "57";
    public int Build { get; init; }
    public VendorKind Vendor { get; init; } = VendorKind.Nvidia;

    public string GpuNameFor(VendorKind vendor)
        => vendor == VendorKind.Amd ? AmdGpuName : NvidiaGpuName;

    public static LocalDevice Detect()
    {
        var adapters = new List<(string Desc, string RawDriver)>();
        try
        {
            using var classKey = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (classKey != null)
            {
                foreach (var sub in classKey.GetSubKeyNames())
                {
                    using var k = classKey.OpenSubKey(sub);
                    var desc = k?.GetValue("DriverDesc") as string;
                    if (string.IsNullOrWhiteSpace(desc)) continue;
                    adapters.Add((desc.Trim(), k?.GetValue("DriverVersion") as string ?? ""));
                }
            }
        }
        catch
        {
        }

        var gpu = "";
        var driver = "";
        var vendor = VendorKind.Nvidia;

        string? nvidiaDesc = null, nvidiaDriver = null;
        var amdAdapters = new List<(string Desc, string RawDriver)>();
        foreach (var a in adapters)
        {
            if (nvidiaDesc == null && a.Desc.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase))
            {
                nvidiaDesc = a.Desc;
                nvidiaDriver = a.RawDriver;
            }
            else if (a.Desc.Contains("AMD", StringComparison.OrdinalIgnoreCase)
                     || a.Desc.Contains("ATI", StringComparison.OrdinalIgnoreCase)
                     || a.Desc.Contains("Radeon", StringComparison.OrdinalIgnoreCase))
            {
                amdAdapters.Add(a);
            }
        }
        string? amdDesc = null, amdDriver = null;
        if (amdAdapters.Count > 0)
        {
            var pick = amdAdapters.FirstOrDefault(a => !a.Desc.Contains("Graphics", StringComparison.OrdinalIgnoreCase));
            if (string.IsNullOrEmpty(pick.Desc)) pick = amdAdapters[0];
            amdDesc = pick.Desc;
            amdDriver = pick.RawDriver;
        }

        var nvidiaGpu = "";
        var amdGpu = "";
        if (nvidiaDesc != null)
        {
            nvidiaGpu = nvidiaDesc;
            gpu = nvidiaDesc;
            driver = ToNvidiaVersion(nvidiaDriver ?? "");
            vendor = VendorKind.Nvidia;
        }
        else if (amdDesc != null)
        {
            gpu = amdDesc;
            driver = ToAmdVersion(amdDriver ?? "");
            vendor = VendorKind.Amd;
        }
        else if (adapters.Count > 0)
        {
            nvidiaGpu = adapters[0].Desc;
            gpu = adapters[0].Desc;
            driver = adapters[0].RawDriver;
            vendor = VendorKind.Nvidia;
        }
        if (amdDesc != null) amdGpu = amdDesc;

        var build = 0;
        try
        {
            using var cv = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            if (cv?.GetValue("CurrentBuildNumber") is string s) int.TryParse(s, out build);
        }
        catch
        {
        }

        var x64 = Environment.Is64BitOperatingSystem;
        var os = build switch
        {
            >= 22000 => "Windows 11",
            >= 10240 => "Windows 10",
            >= 9200 => "Windows 8 / 8.1",
            _ => "Windows"
        };
        os += x64 ? " 64-bit" : " 32-bit";
        var osId = build >= 22000 ? "135" : build >= 10240 ? (x64 ? "57" : "56") : "19";

        return new LocalDevice
        {
            GpuName = gpu,
            NvidiaGpuName = nvidiaGpu,
            AmdGpuName = amdGpu,
            DriverVersion = driver,
            OsName = os,
            OsId = osId,
            Build = build,
            Vendor = vendor
        };
    }

    public static string ToNvidiaVersion(string raw)
    {
        var parts = raw.Split('.');
        if (parts.Length != 4) return raw;
        if (!int.TryParse(parts[2], out var c) || !int.TryParse(parts[3], out var d)) return raw;
        var code = (c * 10000 + d).ToString();
        if (code.Length < 6) return raw;
        code = code[1..];
        return code.Length == 5 ? code[..3] + "." + code[3..] : raw;
    }

    private static string ToAmdVersion(string raw)
    {
        try
        {
            foreach (var path in new[] { @"SOFTWARE\AMD\CN", @"SOFTWARE\WOW6432Node\AMD\CN" })
            {
                using var k = Registry.LocalMachine.OpenSubKey(path);
                if (k?.GetValue("ReleaseVersion") is not string rv) continue;
                var s = rv.Trim();
                var dash = s.IndexOf('-');
                if (dash > 0) s = s[..dash];
                if (s.Length > 0) return s;
            }
        }
        catch
        {
        }
        return raw;
    }
}
