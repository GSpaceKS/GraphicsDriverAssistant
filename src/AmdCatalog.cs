using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GraphicsDriverAssistant;

public sealed class AmdCatalogData
{
    public DateTime Updated { get; set; }
    public List<MenuNode> Categories { get; set; } = new();
}

public sealed class AmdOsGroup
{
    public string Name { get; init; } = "";
    public List<DriverEntry> Drivers { get; init; } = new();
}

public sealed class AmdProductPage
{
    public string Url { get; init; } = "";
    public List<AmdOsGroup> Systems { get; init; } = new();
    public int TotalDrivers => Systems.Sum(s => s.Drivers.Count);
}

public sealed class AmdCatalog : IVendorCatalog
{
    private const string CatalogUrl = "https://www.amd.com/en/support/download/drivers.html";
    private static readonly string CacheFile = Path.Combine(AppSettings.AppDir, "amd-catalog.json");
    private static readonly TimeSpan MaxAge = TimeSpan.FromDays(7);
    private readonly AmdCatalogData _data;

    private AmdCatalog(AmdCatalogData data) => _data = data;

    public IReadOnlyList<MenuNode> Categories => _data.Categories;
    public IReadOnlyList<MenuNode> Languages => Array.Empty<MenuNode>();

    public static async Task<AmdCatalog> LoadAsync(HttpClient http, CancellationToken ct = default)
    {
        var cached = await TryLoadCacheAsync(ct).ConfigureAwait(false);
        if (cached != null && DateTime.UtcNow - cached.Updated < MaxAge) return new AmdCatalog(cached);
        try
        {
            var fresh = await BuildAsync(http, ct).ConfigureAwait(false);
            await TrySaveCacheAsync(fresh, ct).ConfigureAwait(false);
            return new AmdCatalog(fresh);
        }
        catch
        {
            if (cached != null) return new AmdCatalog(cached);
            throw;
        }
    }

    public static async Task<AmdCatalog> RefreshAsync(HttpClient http, CancellationToken ct = default)
    {
        var fresh = await BuildAsync(http, ct).ConfigureAwait(false);
        await TrySaveCacheAsync(fresh, ct).ConfigureAwait(false);
        return new AmdCatalog(fresh);
    }

    private static async Task<AmdCatalogData> BuildAsync(HttpClient http, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, CatalogUrl);
        req.Headers.Referrer = new Uri("https://www.amd.com/en/support");
        using var resp = await http.SendAsync(req, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        var html = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        return ParseCatalog(html);
    }

    public static AmdCatalogData ParseCatalog(string html)
    {
        var match = Regex.Match(html,
            @"<div[^>]*data-component=""coveo-browse-documentation""[^>]*data-json=""([^""]+)""",
            RegexOptions.Singleline);
        if (!match.Success)
        {
            match = Regex.Match(html,
                @"<div[^>]*data-json=""([^""]+)""[^>]*data-component=""coveo-browse-documentation""",
                RegexOptions.Singleline);
        }
        if (!match.Success) throw new InvalidOperationException("AMD 页面中没有找到产品目录数据");

        using var doc = JsonDocument.Parse(WebUtility.HtmlDecode(match.Groups[1].Value));
        var root = doc.RootElement;
        if (!root.TryGetProperty("productTypes", out var types) || types.ValueKind != JsonValueKind.Array)
            throw new InvalidOperationException("AMD 产品目录数据格式不正确");

        var graphics = default(JsonElement);
        var found = false;
        foreach (var pt in types.EnumerateArray())
        {
            if (!string.Equals(Str(pt, "title"), "Graphics", StringComparison.OrdinalIgnoreCase)) continue;
            graphics = pt;
            found = true;
            break;
        }
        if (!found) throw new InvalidOperationException("AMD 产品目录中没有找到显卡分类");

        var categories = new List<MenuNode>();
        foreach (var group in ArrayOf(graphics, "items"))
        {
            var catName = CleanTitle(Str(group, "title"));
            if (catName.Length == 0) continue;
            var category = new MenuNode { Id = catName, Name = catName };
            foreach (var seriesItem in ArrayOf(group, "items"))
            {
                var seriesName = CleanTitle(Str(seriesItem, "title"));
                var seriesUrl = Str(seriesItem, "url");
                if (seriesName.Length == 0) continue;
                var series = new MenuNode
                {
                    Id = seriesUrl.Length > 0 ? seriesUrl : seriesName,
                    Name = seriesName,
                    Url = seriesUrl
                };
                foreach (var productItem in ArrayOf(seriesItem, "items"))
                {
                    var productName = CleanTitle(Str(productItem, "title"));
                    var productUrl = Str(productItem, "url");
                    if (productName.Length == 0 || productUrl.Length == 0) continue;
                    series.Children.Add(new MenuNode { Id = productUrl, Name = productName, Url = productUrl });
                }
                if (series.Children.Count > 0) category.Children.Add(series);
            }
            if (category.Children.Count > 0) categories.Add(category);
        }
        if (categories.Count == 0) throw new InvalidOperationException("AMD 产品目录为空");

        return new AmdCatalogData { Updated = DateTime.UtcNow, Categories = categories };
    }

    private static IEnumerable<JsonElement> ArrayOf(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Array)
            return Array.Empty<JsonElement>();
        return value.EnumerateArray();
    }

    private static string Str(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";

    private static async Task<AmdCatalogData?> TryLoadCacheAsync(CancellationToken ct)
    {
        try
        {
            if (!File.Exists(CacheFile)) return null;
            var json = await File.ReadAllTextAsync(CacheFile, ct).ConfigureAwait(false);
            var data = JsonSerializer.Deserialize<AmdCatalogData>(json);
            return data is { Categories.Count: > 0 } ? data : null;
        }
        catch
        {
            return null;
        }
    }

    private static async Task TrySaveCacheAsync(AmdCatalogData data, CancellationToken ct)
    {
        try
        {
            Directory.CreateDirectory(AppSettings.AppDir);
            await File.WriteAllTextAsync(CacheFile, JsonSerializer.Serialize(data), ct).ConfigureAwait(false);
        }
        catch
        {
        }
    }

    public CatalogHit? Match(string gpuName)
    {
        var target = Normalize(gpuName);
        if (target.Length == 0) return null;
        CatalogHit? best = null;
        var bestScore = int.MaxValue;
        foreach (var c in Categories)
        foreach (var s in c.Children)
        foreach (var p in s.Children)
        {
            var n = Normalize(p.Name);
            int score;
            if (n == target)
            {
                score = 0;
            }
            else if (n.Contains(target) || target.Contains(n))
            {
                score = 100 + Math.Abs(n.Length - target.Length);
            }
            else
            {
                var a = Strip(n);
                var b = Strip(target);
                if (a == b) score = 200;
                else if (a.Contains(b) || b.Contains(a)) score = 300 + Math.Abs(a.Length - b.Length);
                else continue;
            }
            if (score < bestScore)
            {
                bestScore = score;
                best = new CatalogHit { Category = c, Series = s, Product = p };
            }
        }
        return best;
    }

    public List<CatalogHit> Search(string text)
    {
        var q = text.Trim();
        if (q.Length == 0) return new List<CatalogHit>();
        var found = new List<(int Score, CatalogHit Hit)>();
        foreach (var c in Categories)
        foreach (var s in c.Children)
        foreach (var p in s.Children)
        {
            if (!p.Name.Contains(q, StringComparison.OrdinalIgnoreCase)) continue;
            var score = string.Equals(p.Name, q, StringComparison.OrdinalIgnoreCase)
                ? 0
                : p.Name.StartsWith(q, StringComparison.OrdinalIgnoreCase)
                    ? 100 + p.Name.Length
                    : 500 + p.Name.Length;
            found.Add((score, new CatalogHit { Category = c, Series = s, Product = p }));
        }
        return found.OrderBy(x => x.Score).ThenBy(x => x.Hit.Product.Name).Select(x => x.Hit).Take(50).ToList();
    }

    public CatalogHit? FindByName(string name)
    {
        var q = name.Trim();
        if (q.Length == 0) return null;
        foreach (var c in Categories)
        foreach (var s in c.Children)
        foreach (var p in s.Children)
        {
            if (string.Equals(p.Name, q, StringComparison.OrdinalIgnoreCase))
                return new CatalogHit { Category = c, Series = s, Product = p };
        }
        return null;
    }

    internal static string CleanTitle(string s)
    {
        var t = s.Replace("\u2122", "").Replace("\u00ae", "").Replace("\u00a9", "").Replace("\u200b", "");
        t = t.Replace("|", " / ");
        return Regex.Replace(t, @"\s+", " ").Trim();
    }

    private static string Normalize(string s)
    {
        var t = s.ToUpperInvariant().Replace("\u2122", " ").Replace("\u00ae", " ");
        t = Regex.Replace(t, @"\((TM|R|C)\)", " ");
        t = t.Replace("AMD ", "").Replace("ATI ", "");
        return Regex.Replace(t, @"\s+", " ").Trim();
    }

    private static string Strip(string s)
        => s.Replace(" GRAPHICS", "").Trim();

    public static string ToPreviousDriversUrl(string productUrl)
    {
        if (productUrl.Contains("/downloads/previous-drivers.html/", StringComparison.OrdinalIgnoreCase))
            return productUrl;
        return productUrl.Replace("/downloads/drivers.html/", "/downloads/previous-drivers.html/",
            StringComparison.OrdinalIgnoreCase);
    }

    public static async Task<AmdProductPage> LoadDriversAsync(HttpClient http, string productUrl,
        CancellationToken ct = default)
    {
        var pageUrl = ToPreviousDriversUrl(productUrl);
        using var req = new HttpRequestMessage(HttpMethod.Get, pageUrl);
        req.Headers.Referrer = new Uri("https://www.amd.com/en/support");
        using var resp = await http.SendAsync(req, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        var html = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        return ParseDriversPage(html, productUrl);
    }

    public static AmdProductPage ParseDriversPage(string html, string productUrl)
    {
        var panels = new List<(string Id, string Name)>();
        var seenPanels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var panelMatches = Regex.Matches(html,
            @"<button[^>]*aria-controls=""(content-component-[^""]+-panel-\d+)""[^>]*>(.*?)</button>",
            RegexOptions.Singleline);
        foreach (Match m in panelMatches)
        {
            var id = m.Groups[1].Value;
            var name = CleanText(m.Groups[2].Value);
            if (name.Length == 0 || !seenPanels.Add(id)) continue;
            panels.Add((id, name));
        }

        var groups = new List<AmdOsGroup>();
        for (var i = 0; i < panels.Count; i++)
        {
            var start = html.IndexOf("id=\"" + panels[i].Id + "\"", StringComparison.Ordinal);
            if (start < 0) continue;
            var end = html.Length;
            for (var j = i + 1; j < panels.Count; j++)
            {
                var next = html.IndexOf("id=\"" + panels[j].Id + "\"", start + 1, StringComparison.Ordinal);
                if (next > 0)
                {
                    end = next;
                    break;
                }
            }
            var segment = html.Substring(start, end - start);
            var drivers = new List<DriverEntry>();
            var seenDrivers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match am in Regex.Matches(segment,
                         @"<article class=""container-fluid driver-download-details"".*?</article>",
                         RegexOptions.Singleline))
            {
                var entry = ParseArticle(am.Value);
                if (entry == null) continue;
                if (seenDrivers.Add(entry.Version + "|" + entry.Type + "|" + entry.Url)) drivers.Add(entry);
            }
            if (drivers.Count > 0) groups.Add(new AmdOsGroup { Name = panels[i].Name, Drivers = drivers });
        }
        return new AmdProductPage { Url = productUrl, Systems = groups };
    }

    private static DriverEntry? ParseArticle(string article)
    {
        var title = MatchText(article, @"<h4>(.*?)</h4>");
        var revision = MatchText(article, @"Revision Number</strong>\s*<p>(.*?)</p>");
        if (revision.Length == 0) return null;

        var size = MatchText(article, @"File Size</strong>\s*<p>(.*?)</p>");
        var date = NormalizeDate(MatchText(article, @"Release Date</strong>\s*<p>(.*?)</p>"));

        var download = "";
        var details = "";
        var other = "";
        foreach (Match lm in Regex.Matches(article, @"href=""([^""]+)""", RegexOptions.IgnoreCase))
        {
            var href = WebUtility.HtmlDecode(lm.Groups[1].Value).Trim();
            if (href.Length == 0 || href.StartsWith("#") ||
                href.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase)) continue;
            var url = AbsoluteUrl(href);
            if (url.Length == 0) continue;
            if (href.Contains("release-notes", StringComparison.OrdinalIgnoreCase))
            {
                if (details.Length == 0) details = url;
                continue;
            }
            if (IsDownloadLink(href))
            {
                if (download.Length == 0) download = url;
                continue;
            }
            if (other.Length == 0) other = url;
        }
        if (details.Length == 0) details = other;

        var version = ExtractVersion(revision);
        if (version.Length == 0) version = revision.Trim();

        var hasOptional = revision.Contains("Optional", StringComparison.OrdinalIgnoreCase);
        var hasRecommended = revision.Contains("Recommended", StringComparison.OrdinalIgnoreCase) ||
                             revision.Contains("WHQL", StringComparison.OrdinalIgnoreCase);
        var status = hasOptional ? DriverStatus.Optional
            : hasRecommended ? DriverStatus.Recommended
            : DriverStatus.None;

        var edition = EditionLabel(title);
        var statusText = status switch
        {
            DriverStatus.Recommended => "WHQL 推荐",
            DriverStatus.Optional => "可选",
            _ => "",
        };
        var type = statusText.Length > 0 ? edition + " · " + statusText : edition;

        return new DriverEntry
        {
            Version = version,
            Date = date,
            Type = type,
            Size = size,
            Url = download,
            DetailsUrl = details,
            Vendor = VendorKind.Amd,
            Status = status
        };
    }

    private static string MatchText(string html, string pattern)
    {
        var m = Regex.Match(html, pattern, RegexOptions.Singleline);
        return m.Success ? CleanText(m.Groups[1].Value) : "";
    }

    private static string CleanText(string html)
    {
        var s = Regex.Replace(html, @"<[^>]+>", " ");
        s = WebUtility.HtmlDecode(s);
        s = s.Replace("\u200b", "").Replace("\u00ae", "").Replace("\u2122", "");
        return Regex.Replace(s, @"\s+", " ").Trim();
    }

    private static string NormalizeDate(string text)
    {
        var t = text.Trim();
        if (t.Length == 0) return "";
        if (DateTime.TryParse(t, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
            return $"{dt.Year}-{dt.Month}-{dt.Day}";
        return t;
    }

    private static string ExtractVersion(string revision)
    {
        var m = Regex.Match(revision, @"(?<![\w.])(\d{2,3}\.\d{1,2}(?:\.\d{1,2})?)(?![\w.])");
        if (m.Success) return m.Groups[1].Value;
        var q = Regex.Match(revision, @"(?<![\w.])(\d{2})\.Q(\d)(?![\w.])", RegexOptions.IgnoreCase);
        if (q.Success) return q.Groups[1].Value + ".Q" + q.Groups[2].Value;
        return "";
    }

    private static string EditionLabel(string title)
    {
        var s = title.Trim();
        if (s.Length == 0) return "驱动";
        if (s.Contains("Linux", StringComparison.OrdinalIgnoreCase)) return "Linux";
        if (s.Contains("PRO", StringComparison.OrdinalIgnoreCase) ||
            s.Contains("Enterprise", StringComparison.OrdinalIgnoreCase)) return "PRO Edition";
        if (s.Contains("Adrenalin", StringComparison.OrdinalIgnoreCase)) return "Adrenalin";
        if (s.Contains("Radeon Software", StringComparison.OrdinalIgnoreCase)) return "Radeon Software";
        return s.Length > 24 ? s[..24] : s;
    }

    private static string AbsoluteUrl(string href)
    {
        if (href.StartsWith("//", StringComparison.Ordinal)) href = "https:" + href;
        if (href.StartsWith("/", StringComparison.Ordinal)) href = "https://www.amd.com" + href;
        return Uri.TryCreate(href, UriKind.Absolute, out var uri) &&
               (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            ? href
            : "";
    }

    private static readonly string[] DownloadExtensions =
    {
        ".exe", ".msi", ".zip", ".rpm", ".deb", ".run", ".tar.xz", ".tar.gz", ".tgz"
    };

    private static bool IsDownloadLink(string href)
    {
        if (href.Contains("drivers.amd.com", StringComparison.OrdinalIgnoreCase)) return true;
        var clean = href.Split('?', '#')[0];
        foreach (var ext in DownloadExtensions)
        {
            if (clean.EndsWith(ext, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }
}
