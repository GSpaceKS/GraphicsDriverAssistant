using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GraphicsDriverAssistant;

public sealed class UpdateRelease
{
    public string Tag { get; init; } = "";
    public string Version { get; init; } = "";
    public string Channel { get; init; } = "stable";
    public int ChannelOrder { get; init; }
    public bool IsPrerelease { get; init; }
    public string PublishedAt { get; init; } = "";
    public string Summary { get; init; } = "";
    public string HtmlUrl { get; init; } = "";
    public string DownloadUrl { get; init; } = "";
    public string DownloadName { get; init; } = "";
    public bool IsNewer { get; init; }
}

public static class UpdateService
{
    private const string Api = "https://api.github.com/repos/GSpaceKS/GraphicsDriverAssistant/releases?per_page=100";
    private static readonly Regex VersionRx = new(@"^v?(?<ver>\d+(\.\d+){1,3})(?:[-.](?<chan>dev|beta)(?:\.(?<num>\d+))?)?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static async Task<List<UpdateRelease>> FetchAsync(HttpClient http, string token, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, Api);
        req.Headers.UserAgent.ParseAdd("GraphicsDriverAssistant/" + (typeof(MainForm).Assembly.GetName().Version?.ToString() ?? "1.0.0"));
        req.Headers.Accept.ParseAdd("application/vnd.github+json");
        if (!string.IsNullOrWhiteSpace(token))
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Trim());
        using var resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        if (resp.StatusCode == System.Net.HttpStatusCode.Forbidden || (int)resp.StatusCode == 429)
            throw new InvalidOperationException("GitHub API 请求被限流（匿名每小时 60 次），可在更新页填写 GitHub 令牌");
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException("GitHub API 请求失败：HTTP " + (int)resp.StatusCode);
        await using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
        var list = new List<UpdateRelease>();
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return list;
        foreach (var el in doc.RootElement.EnumerateArray())
        {
            var r = ParseRelease(el);
            if (r != null) list.Add(r);
        }
        return list;
    }

    public static UpdateRelease? ParseRelease(JsonElement el)
    {
        var tag = GetString(el, "tag_name");
        if (string.IsNullOrWhiteSpace(tag)) return null;
        var m = VersionRx.Match(tag.Trim());
        if (!m.Success) return null;
        var ver = m.Groups["ver"].Value;
        var chan = m.Groups["chan"].Success ? m.Groups["chan"].Value.ToLowerInvariant() : "stable";
        var num = 0;
        if (m.Groups["num"].Success) int.TryParse(m.Groups["num"].Value, out num);
        var order = chan switch { "dev" => 0, "beta" => 1, _ => 2 };
        var name = GetString(el, "name");
        var body = GetString(el, "body");
        var summary = name;
        if (string.IsNullOrWhiteSpace(summary)) summary = body;
        summary = (summary ?? "").Replace("\r", "").Trim();
        if (summary.Length > 160) summary = summary[..160] + "…";
        string downloadUrl = "", downloadName = "";
        if (el.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
        {
            foreach (var a in assets.EnumerateArray())
            {
                var n = GetString(a, "name") ?? "";
                if (!n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && !n.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) continue;
                downloadUrl = GetString(a, "browser_download_url") ?? "";
                downloadName = n;
                break;
            }
        }
        var pub = GetString(el, "published_at") ?? GetString(el, "created_at") ?? "";
        var pubText = DateTimeOffset.TryParse(pub, out var dt) ? dt.ToLocalTime().ToString("yyyy-MM-dd") : pub;
        return new UpdateRelease
        {
            Tag = tag.Trim(),
            Version = ver,
            Channel = chan,
            ChannelOrder = order,
            IsPrerelease = chan != "stable" || GetBool(el, "prerelease"),
            PublishedAt = pubText,
            Summary = summary,
            HtmlUrl = GetString(el, "html_url") ?? "",
            DownloadUrl = downloadUrl,
            DownloadName = downloadName,
        };
    }

    private static string? GetString(JsonElement el, string name)
        => el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static bool GetBool(JsonElement el, string name)
        => el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    public static int Compare(UpdateRelease a, UpdateRelease b)
    {
        var c = CompareVersion(a.Version, b.Version);
        if (c != 0) return c;
        c = a.ChannelOrder.CompareTo(b.ChannelOrder);
        if (c != 0) return c;
        return a.Tag.CompareTo(b.Tag);
    }

    public static int CompareVersion(string a, string b)
    {
        var pa = a.Split('.');
        var pb = b.Split('.');
        for (var i = 0; i < Math.Max(pa.Length, pb.Length); i++)
        {
            int na = 0, nb = 0;
            if (i < pa.Length) int.TryParse(pa[i], out na);
            if (i < pb.Length) int.TryParse(pb[i], out nb);
            if (na != nb) return na.CompareTo(nb);
        }
        return 0;
    }

    public static bool IsVisible(UpdateRelease r, bool includePrerelease, string channel)
    {
        if (!includePrerelease) return r.Channel == "stable";
        return channel == "beta" ? r.Channel == "stable" || r.Channel == "beta" : true;
    }

    public static UpdateRelease? PickNewer(List<UpdateRelease> releases, string currentVersion, bool includePrerelease, string channel)
    {
        UpdateRelease? best = null;
        foreach (var r in releases)
        {
            if (!IsVisible(r, includePrerelease, channel)) continue;
            if (CompareVersion(r.Version, currentVersion) <= 0) continue;
            if (best == null || Compare(r, best) > 0) best = r;
        }
        return best;
    }
}