using System.Text.RegularExpressions;

namespace GraphicsDriverAssistant;

public sealed class ProbeResult
{
    public string Version { get; init; } = "";
    public string Url { get; init; } = "";
    public long SizeBytes { get; init; }
    public DateTimeOffset? LastModified { get; init; }
}

public static class VersionProbe
{
    private const string CdnBase = "https://cn.download.nvidia.cn";
    private static readonly Regex VersionPattern = new(@"^\d{2,3}\.\d{1,2}(?:\.\d{1,2})?$", RegexOptions.Compiled);
    private static readonly Regex TokenPattern = new(@"(?<![\w.])\d{2,3}\.\d{1,2}(?:\.\d{1,2})?(?![\w.])", RegexOptions.Compiled);

    public static bool IsValidVersion(string text) => VersionPattern.IsMatch(text);

    public static bool NeedsFourParts(string text) => text.Count(c => c == '.') != 2;

    public static bool IsWindows(string osName)
        => osName.Length == 0 || osName.Contains("Windows", StringComparison.OrdinalIgnoreCase);

    public static List<string> BuildCandidates(string version, string? templateUrl,
        bool studio, bool dch, bool notebook, string osName)
    {
        var urls = new List<string>();
        void Add(string url)
        {
            if (!urls.Contains(url, StringComparer.OrdinalIgnoreCase)) urls.Add(url);
        }

        if (!string.IsNullOrWhiteSpace(templateUrl)
            && Uri.TryCreate(templateUrl, UriKind.Absolute, out var uri))
        {
            var path = TokenPattern.Replace(uri.AbsolutePath, version);
            if (!string.Equals(path, uri.AbsolutePath, StringComparison.Ordinal))
            {
                Add(CdnBase + path);
            }
        }

        var os = osName.ToLowerInvariant();
        if (IsWindows(osName))
        {
            var plat = notebook ? "notebook" : "desktop";
            var nsd = studio ? "nsd-" : "";
            if (dch)
            {
                Add($"{CdnBase}/Windows/{version}/{version}-{plat}-win10-win11-64bit-international-{nsd}dch-whql.exe");
            }
            else
            {
                Add($"{CdnBase}/Windows/{version}/{version}-{plat}-win10-win11-64bit-international-{nsd}whql.exe");
                if (!studio)
                {
                    Add($"{CdnBase}/Windows/{version}/{version}-{plat}-win8-win7-64bit-international-whql.exe");
                }
            }
        }
        else if (os.Contains("linux"))
        {
            var aarch = os.Contains("aarch64");
            var dir = aarch ? "XFree86/aarch64" : "XFree86/Linux-x86_64";
            var file = aarch ? "NVIDIA-Linux-aarch64" : "NVIDIA-Linux-x86_64";
            Add($"{CdnBase}/{dir}/{version}/{file}-{version}.run");
        }
        else if (os.Contains("freebsd"))
        {
            Add($"{CdnBase}/XFree86/FreeBSD-x86_64/{version}/NVIDIA-FreeBSD-x86_64-{version}.tar.xz");
        }

        return urls;
    }
}
