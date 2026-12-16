using System.Text;

namespace GraphicsDriverAssistant;

internal static class SelfTest
{
    public static async Task<int> RunAsync()
    {
        try
        {
            Console.OutputEncoding = Encoding.UTF8;
        }
        catch
        {
        }

        var sb = new StringBuilder();
        try
        {
            using var nvidia = new NvidiaSource();
            var legacy = await NvidiaLegacyProducts.LoadAsync(nvidia.Http);
            sb.AppendLine($"legacy.count={legacy.Products.Count}");

            var catalog = await NvidiaCatalog.LoadAsync(nvidia.Http, legacy.Products);
            sb.AppendLine($"categories={catalog.Categories.Count}: " + string.Join(" | ", catalog.Categories.Select(c => c.Name)));
            sb.AppendLine($"languages={catalog.Languages.Count}: " + string.Join(" ; ", catalog.Languages.Select(l => l.Id + "=" + l.Name)));
            var totalSeries = catalog.Categories.Sum(c => c.Children.Count);
            var totalProducts = catalog.Categories.Sum(c => c.Children.Sum(s => s.Children.Count));
            sb.AppendLine($"series={totalSeries} products={totalProducts}");

            var l50 = catalog.Categories[0].Children.FirstOrDefault(s => s.Name == "GeForce RTX 50 Series");
            sb.AppendLine($"os(rtx50)={string.Join(",", (l50?.Systems ?? new()).Select(o => o.Name))}");

            var dev = LocalDevice.Detect();
            sb.AppendLine($"local.vendor={dev.Vendor}");
            sb.AppendLine($"local.gpu={dev.GpuName}");
            sb.AppendLine($"local.driver={dev.DriverVersion}");
            sb.AppendLine($"local.os={dev.OsName} osId={dev.OsId} build={dev.Build}");

            var hit = catalog.Match(dev.GpuName.Length > 0 ? dev.GpuName : "NVIDIA GeForce RTX 3080")
                      ?? catalog.Match("NVIDIA GeForce RTX 3080");
            sb.AppendLine($"match={hit?.Category.Name} / {hit?.Series.Name} / {hit?.Product.Name} (psid={hit?.Series.Id} pfid={hit?.Product.Id})");

            if (hit != null)
            {
                var osId = hit.Series.Systems.Any(o => o.Id == dev.OsId) ? dev.OsId : (hit.Series.Systems.FirstOrDefault()?.Id ?? "57");
                var list = await nvidia.LookupAsync(hit.Series.Id, hit.Product.Id, osId, "2052", studio: false, dch: true, count: 6);
                sb.AppendLine($"lookup.os={osId} count={list.Count} first={(list.FirstOrDefault()?.Version ?? "-")}");
            }

            var probeCandidates = VersionProbe.BuildCandidates("552.22", null, studio: false, dch: true, notebook: true, osName: "Windows 11");
            var probed = await nvidia.ProbeAsync("552.22", probeCandidates);
            sb.AppendLine($"probe.552.22 url={probed?.Url ?? "-"} size={probed?.SizeBytes ?? 0}");
            var missing = await nvidia.ProbeAsync("599.99", VersionProbe.BuildCandidates("599.99", null, studio: false, dch: true, notebook: true, osName: "Windows 11"));
            sb.AppendLine($"probe.599.99={(missing == null ? "not-found" : "unexpected-found")}");

            var amd = await AmdCatalog.LoadAsync(nvidia.Http);
            sb.AppendLine($"amd.categories={amd.Categories.Count}: " + string.Join(" | ", amd.Categories.Select(c => c.Name)));
            sb.AppendLine($"amd.series={amd.Categories.Sum(c => c.Children.Count)} products={amd.Categories.Sum(c => c.Children.Sum(s => s.Children.Count))}");

            var amdMatch = amd.Match("AMD Radeon RX 7800 XT") ?? amd.Search("7800 XT").FirstOrDefault();
            sb.AppendLine($"amd.match={amdMatch?.Category.Name} / {amdMatch?.Series.Name} / {amdMatch?.Product.Name} url={amdMatch?.Product.Url}");
            if (amdMatch != null)
            {
                var page = await AmdCatalog.LoadDriversAsync(nvidia.Http, amdMatch.Product.Url);
                sb.AppendLine($"amd.page url={AmdCatalog.ToPreviousDriversUrl(amdMatch.Product.Url)}");
                sb.AppendLine($"amd.page systems={page.Systems.Count}: " + string.Join(" | ", page.Systems.Select(s => s.Name + "=" + s.Drivers.Count)));
                var win11 = page.Systems.FirstOrDefault(s => s.Name.Contains("Windows 11")) ?? page.Systems.FirstOrDefault();
                if (win11 != null)
                {
                    foreach (var d in win11.Drivers.Take(4))
                        sb.AppendLine($"  {d.Version} | {d.Date} | {d.Type} | {d.Size} | {d.Status} | {d.Url}");
                    sb.AppendLine("  status=" + string.Join(",", win11.Drivers.GroupBy(d => d.Status).Select(g => g.Key + ":" + g.Count())));
                }
            }

            var legacyHit = amd.Search("HD 5450").FirstOrDefault();
            if (legacyHit != null)
            {
                var legacyPage = await AmdCatalog.LoadDriversAsync(nvidia.Http, legacyHit.Product.Url);
                sb.AppendLine($"amd.empty {legacyHit.Product.Name}: systems={legacyPage.Systems.Count}");
            }

            var proHit = amd.Search("W7900").FirstOrDefault();
            if (proHit != null)
            {
                var proPage = await AmdCatalog.LoadDriversAsync(nvidia.Http, proHit.Product.Url);
                sb.AppendLine($"amd.pro {proHit.Product.Name}: systems={string.Join(" | ", proPage.Systems.Select(s => s.Name + "=" + s.Drivers.Count))}");
                var proWin = proPage.Systems.FirstOrDefault();
                if (proWin != null)
                    sb.AppendLine($"  sample={proWin.Drivers.FirstOrDefault()?.Version} | {proWin.Drivers.FirstOrDefault()?.Type}");
            }

            Console.WriteLine(sb.ToString());
            return 0;
        }
        catch (Exception ex)
        {
            sb.AppendLine("ERROR: " + ex);
            Console.WriteLine(sb.ToString());
            return 1;
        }
    }
}
