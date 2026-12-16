using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;

namespace GraphicsDriverAssistant;

public sealed class NvidiaSource : IDisposable
{
    private const string LookupEndpoint = "https://gfwsl.geforce.cn/services_toolkit/services/com/nvidia/services/AjaxDriverService.php";

    private readonly HttpClient _http;

    public HttpClient Http => _http;

    public NvidiaSource()
    {
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(90) };
        _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent",
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
        _http.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", "zh-CN,zh;q=0.9");
    }

    public async Task<List<DriverEntry>> LookupAsync(string psid, string pfid, string osId, string languageCode,
        bool studio, bool dch, int count = 50, CancellationToken ct = default, bool windows = true)
    {
        var url = LookupEndpoint
                  + "?func=DriverManualLookup"
                  + "&psid=" + psid
                  + "&pfid=" + pfid
                  + "&osID=" + osId
                  + "&languageCode=" + languageCode
                  + "&beta=0"
                  + "&isWHQL=0"
                  + "&dltype=-1"
                  + "&dch=" + (dch ? 1 : 0)
                  + "&upCRD=" + (studio ? 1 : 0)
                  + "&qnf=0"
                  + "&sort1=0"
                  + "&numberOfResults=" + count;

        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Referrer = new Uri("https://www.nvidia.cn/drivers/");
        using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        var text = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        return Parse(text, studio, dch, windows);
    }

    public static List<DriverEntry> Parse(string json, bool studio, bool dch, bool windows = true)
    {
        var list = new List<DriverEntry>();
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("IDS", out var ids) || ids.ValueKind != JsonValueKind.Array) return list;

        var type = DriverEntry.BuildTypeLabel(studio, dch, windows);

        foreach (var item in ids.EnumerateArray())
        {
            if (!item.TryGetProperty("downloadInfo", out var di)) continue;
            var version = Str(di, "Version");
            if (version.Length == 0) continue;
            list.Add(new DriverEntry
            {
                Version = version,
                Date = Str(di, "ReleaseDateTime"),
                Type = type,
                Size = Str(di, "DownloadURLFileSize"),
                Url = Str(di, "DownloadURL"),
                DetailsUrl = Str(di, "DetailsURL")
            });
        }
        return list;
    }

    private static string Str(JsonElement e, string name)
        => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    public async Task<ProbeResult?> ProbeAsync(string version, IReadOnlyList<string> urls, CancellationToken ct = default)
    {
        if (urls.Count == 0) return null;
        var tasks = urls.Select(u => ProbeOneAsync(version, u, ct)).ToList();
        var results = await Task.WhenAll(tasks).ConfigureAwait(false);
        return results.FirstOrDefault(r => r != null);
    }

    private async Task<ProbeResult?> ProbeOneAsync(string version, string url, CancellationToken ct)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.Referrer = new Uri("https://www.nvidia.cn/drivers/");
            req.Headers.Range = new RangeHeaderValue(0, 0);
            using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if (resp.StatusCode != HttpStatusCode.PartialContent && resp.StatusCode != HttpStatusCode.OK) return null;
            var total = resp.Content.Headers.ContentRange?.Length ?? resp.Content.Headers.ContentLength ?? 0;
            if (resp.StatusCode == HttpStatusCode.OK && resp.Content.Headers.ContentRange == null && total <= 0) return null;
            return new ProbeResult
            {
                Version = version,
                Url = url,
                SizeBytes = total,
                LastModified = resp.Content.Headers.LastModified
            };
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return null;
        }
    }

    public void Dispose() => _http.Dispose();
}
