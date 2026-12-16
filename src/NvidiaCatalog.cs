using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GraphicsDriverAssistant;

public sealed class NvidiaCatalogData
{
    public DateTime Updated { get; set; }
    public List<MenuNode> Categories { get; set; } = new();
    public List<MenuNode> Languages { get; set; } = new();
}

public sealed class NvidiaCatalog : IVendorCatalog
{
    private const string MenuEndpoint = "https://gfwsl.geforce.cn/nvidia_web_services/controller.php?com.nvidia.services.Drivers.getMenuArrays/";
    private const string MenuReferer = "https://www.nvidia.cn/drivers/";
    private const int MaxParallel = 8;

    private static readonly string CacheFile = Path.Combine(AppSettings.AppDir, "nvidia-catalog.json");
    private static readonly TimeSpan MaxAge = TimeSpan.FromDays(7);

    private readonly NvidiaCatalogData _data;

    public static async Task<NvidiaCatalog> RefreshAsync(HttpClient http, IReadOnlyList<ProductEntry> legacy, CancellationToken ct = default)
    {
        var fresh = await BuildAsync(http, legacy, ct).ConfigureAwait(false);
        await TrySaveCacheAsync(fresh, ct).ConfigureAwait(false);
        return new NvidiaCatalog(fresh);
    }

    public IReadOnlyList<MenuNode> Categories => _data.Categories;
    public IReadOnlyList<MenuNode> Languages => _data.Languages;

    private NvidiaCatalog(NvidiaCatalogData data) => _data = data;

    public static async Task<NvidiaCatalog> LoadAsync(HttpClient http, IReadOnlyList<ProductEntry> legacy, CancellationToken ct = default)
    {
        var cached = await TryLoadCacheAsync(ct).ConfigureAwait(false);
        if (cached != null && DateTime.UtcNow - cached.Updated < MaxAge)
        {
            return new NvidiaCatalog(cached);
        }

        try
        {
            var fresh = await BuildAsync(http, legacy, ct).ConfigureAwait(false);
            await TrySaveCacheAsync(fresh, ct).ConfigureAwait(false);
            return new NvidiaCatalog(fresh);
        }
        catch
        {
            if (cached != null) return new NvidiaCatalog(cached);
            throw;
        }
    }

    private static async Task<NvidiaCatalogData> BuildAsync(HttpClient http, IReadOnlyList<ProductEntry> legacy, CancellationToken ct)
    {
        List<MenuNode> categories;
        List<MenuNode> languages;
        List<MenuNode> firstSeries;

        using (var first = await RequestAsync(http, "1", null, ct).ConfigureAwait(false))
        {
            categories = ParseList(first.RootElement, 0);
            firstSeries = ParseList(first.RootElement, 1);
            languages = ParseList(first.RootElement, 5);
        }

        if (categories.Count == 0) throw new InvalidOperationException("菜单接口没有返回分类");
        if (languages.Count == 0) throw new InvalidOperationException("菜单接口没有返回语言列表");

        var seriesByCategory = new Dictionary<string, List<MenuNode>> { ["1"] = firstSeries };
        var tasks = new List<Task>();
        foreach (var c in categories)
        {
            if (c.Id == "1") continue;
            tasks.Add(LoadCategorySeriesAsync(http, c, seriesByCategory, ct));
        }
        await Task.WhenAll(tasks).ConfigureAwait(false);

        var sem = new SemaphoreSlim(MaxParallel);
        var jobs = new List<Task>();
        foreach (var c in categories)
        {
            if (!seriesByCategory.TryGetValue(c.Id, out var list)) continue;
            c.Children = list;
            foreach (var s in list)
            {
                jobs.Add(LoadSeriesAsync(http, sem, c.Id, s, legacy, ct));
            }
        }
        await Task.WhenAll(jobs).ConfigureAwait(false);

        return new NvidiaCatalogData
        {
            Updated = DateTime.UtcNow,
            Categories = categories,
            Languages = languages,
        };
    }

    private static async Task LoadCategorySeriesAsync(HttpClient http, MenuNode category,
        Dictionary<string, List<MenuNode>> map, CancellationToken ct)
    {
        try
        {
            using var doc = await RequestAsync(http, category.Id, null, ct).ConfigureAwait(false);
            var list = ParseList(doc.RootElement, 1);
            lock (map) map[category.Id] = list;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            lock (map) map[category.Id] = new List<MenuNode>();
        }
    }

    private static async Task LoadSeriesAsync(HttpClient http, SemaphoreSlim sem, string pt, MenuNode series,
        IReadOnlyList<ProductEntry> legacy, CancellationToken ct)
    {
        await sem.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            for (var attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    using var doc = await RequestAsync(http, pt, series.Id, ct).ConfigureAwait(false);
                    var products = ParseList(doc.RootElement, 2);
                    var systems = ParseList(doc.RootElement, 4);
                    if (products.Count == 0) products = LegacyProducts(legacy, series.Id);
                    series.Children = products;
                    series.Systems = systems;
                    return;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch
                {
                    if (attempt == 2) break;
                    await Task.Delay(250 * (attempt + 1), ct).ConfigureAwait(false);
                }
            }
            series.Children = LegacyProducts(legacy, series.Id);
        }
        finally
        {
            sem.Release();
        }
    }

    private static List<MenuNode> LegacyProducts(IReadOnlyList<ProductEntry> legacy, string seriesId)
    {
        var seen = new HashSet<string>();
        var list = new List<MenuNode>();
        foreach (var p in legacy)
        {
            if (p.Psid != seriesId || p.Pfid.Length == 0) continue;
            if (!seen.Add(p.Pfid)) continue;
            list.Add(new MenuNode { Id = p.Pfid, Name = p.Name });
        }
        return list;
    }

    private static async Task<JsonDocument> RequestAsync(HttpClient http, string pt, string? pst, CancellationToken ct)
    {
        var sb = new StringBuilder();
        sb.Append("{\"pt\":").Append(pt).Append(",\"cookieEmpty\":true,\"sa\":\"1\",\"driverType\":\"all\"");
        if (!string.IsNullOrEmpty(pst)) sb.Append(",\"pst\":\"").Append(pst).Append('"');
        sb.Append('}');

        var url = MenuEndpoint + Uri.EscapeDataString(sb.ToString());
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Referrer = new Uri(MenuReferer);
        using var resp = await http.SendAsync(req, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        var text = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        return JsonDocument.Parse(text);
    }

    private static List<MenuNode> ParseList(JsonElement root, int index)
    {
        var list = new List<MenuNode>();
        if (root.ValueKind != JsonValueKind.Array || index >= root.GetArrayLength()) return list;
        var arr = root[index];
        if (arr.ValueKind != JsonValueKind.Array) return list;
        foreach (var item in arr.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            var id = IdText(item, "id");
            var name = item.TryGetProperty("menutext", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() ?? "" : "";
            if (id.Length == 0 || name.Length == 0) continue;
            list.Add(new MenuNode { Id = id, Name = name });
        }
        return list;
    }

    private static string IdText(JsonElement item, string prop)
    {
        if (!item.TryGetProperty(prop, out var v)) return "";
        return v.ValueKind switch
        {
            JsonValueKind.Number => v.GetRawText(),
            JsonValueKind.String => v.GetString() ?? "",
            _ => "",
        };
    }

    private static async Task<NvidiaCatalogData?> TryLoadCacheAsync(CancellationToken ct)
    {
        try
        {
            if (!File.Exists(CacheFile)) return null;
            var json = await File.ReadAllTextAsync(CacheFile, ct).ConfigureAwait(false);
            var data = JsonSerializer.Deserialize<NvidiaCatalogData>(json);
            if (data == null || data.Categories.Count == 0 || data.Languages.Count == 0) return null;
            return data;
        }
        catch
        {
            return null;
        }
    }

    private static async Task TrySaveCacheAsync(NvidiaCatalogData data, CancellationToken ct)
    {
        try
        {
            Directory.CreateDirectory(AppSettings.AppDir);
            var json = JsonSerializer.Serialize(data);
            await File.WriteAllTextAsync(CacheFile, json, ct).ConfigureAwait(false);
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

    private static string Normalize(string s)
        => Regex.Replace(s.ToUpperInvariant(), @"\s+", " ").Trim().Replace("NVIDIA ", "");

    private static string Strip(string s)
        => s.Replace(" LAPTOP GPU", "").Replace(" NOTEBOOK", "").Replace(" GPU", "");
}
