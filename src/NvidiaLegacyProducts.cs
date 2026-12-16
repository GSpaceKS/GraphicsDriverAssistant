using System.Text.Json;
using System.Text.RegularExpressions;

namespace GraphicsDriverAssistant;

public sealed class NvidiaLegacyProducts
{
    private const string PageUrl = "https://www.nvidia.cn/geforce/drivers/";

    private static readonly string CacheFile = Path.Combine(AppSettings.AppDir, "nvidia-products.json");

    public IReadOnlyList<ProductEntry> Products { get; private set; } = Array.Empty<ProductEntry>();

    public static async Task<NvidiaLegacyProducts> LoadAsync(HttpClient http, CancellationToken ct = default)
    {
        var catalog = new NvidiaLegacyProducts();

        var cached = await TryReadCacheAsync(ct).ConfigureAwait(false);
        if (cached != null)
        {
            catalog.Products = cached;
            return catalog;
        }

        var html = await http.GetStringAsync(PageUrl, ct).ConfigureAwait(false);
        var parsed = Parse(html);
        if (parsed.Count == 0) throw new InvalidOperationException("无法从 NVIDIA 驱动页面解析产品列表");
        catalog.Products = parsed;
        await TryWriteCacheAsync(parsed, ct).ConfigureAwait(false);
        return catalog;
    }

    private static async Task<List<ProductEntry>?> TryReadCacheAsync(CancellationToken ct)
    {
        try
        {
            if (!File.Exists(CacheFile)) return null;
            var json = await File.ReadAllTextAsync(CacheFile, ct).ConfigureAwait(false);
            var list = JsonSerializer.Deserialize<List<ProductEntry>>(json);
            return list is { Count: > 100 } ? list : null;
        }
        catch
        {
            return null;
        }
    }

    private static async Task TryWriteCacheAsync(List<ProductEntry> list, CancellationToken ct)
    {
        try
        {
            Directory.CreateDirectory(AppSettings.AppDir);
            await File.WriteAllTextAsync(CacheFile, JsonSerializer.Serialize(list), ct).ConfigureAwait(false);
        }
        catch
        {
        }
    }

    public static List<ProductEntry> Parse(string html)
    {
        var jsonMatch = Regex.Match(html, @"nvProductsJson\s*=\s*\[(.*?)\];", RegexOptions.Singleline);
        var nameMatch = Regex.Match(html, @"var\s+nvProducts\s*=\s*\[(.*?)\];", RegexOptions.Singleline);
        if (!jsonMatch.Success || !nameMatch.Success) return new List<ProductEntry>();

        var jsonItems = Regex.Matches(jsonMatch.Groups[1].Value, @"'(\{[^']*\})'");
        var names = Regex.Matches(nameMatch.Groups[1].Value, "\"([^\"]*)\"");

        var list = new List<ProductEntry>();
        var count = Math.Min(jsonItems.Count, names.Count);
        for (var i = 0; i < count; i++)
        {
            try
            {
                using var doc = JsonDocument.Parse(jsonItems[i].Groups[1].Value);
                var root = doc.RootElement;
                var parts = names[i].Groups[1].Value.Split(" | ");
                list.Add(new ProductEntry
                {
                    Category = parts.Length > 0 ? parts[0] : "",
                    Series = parts.Length > 1 ? parts[1] : "",
                    Name = parts.Length > 2 ? parts[2] : parts[^1],
                    Psid = Get(root, "pst"),
                    Pfid = Get(root, "d2"),
                    OsId = Get(root, "d4")
                });
            }
            catch
            {
            }
        }
        return list;
    }

    private static string Get(JsonElement e, string name)
        => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
}
