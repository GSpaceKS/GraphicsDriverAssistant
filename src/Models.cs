namespace GraphicsDriverAssistant;

public enum VendorKind
{
    Nvidia,
    Amd
}

public enum DriverStatus
{
    None,
    Recommended,
    Optional
}

public sealed class ProductEntry
{
    public string Category { get; init; } = "";
    public string Series { get; init; } = "";
    public string Name { get; init; } = "";
    public string Psid { get; init; } = "";
    public string Pfid { get; init; } = "";
    public string OsId { get; init; } = "";
}

public sealed class DriverEntry
{
    public string Version { get; init; } = "";
    public string Date { get; init; } = "";
    public string Type { get; init; } = "";
    public string Size { get; init; } = "";
    public string Url { get; init; } = "";
    public string DetailsUrl { get; init; } = "";
    public bool IsProbed { get; init; }
    public VendorKind Vendor { get; init; } = VendorKind.Nvidia;
    public DriverStatus Status { get; init; } = DriverStatus.None;

    public static string BuildTypeLabel(bool studio, bool dch, bool windows, bool probed = false)
    {
        var type = studio ? "Studio" : "Game Ready";
        if (windows) type += dch ? " · DCH" : " · 标准版";
        if (probed) type += " · 探测";
        return type;
    }
}

public sealed class MenuNode
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Url { get; set; } = "";
    public List<MenuNode> Children { get; set; } = new();
    public List<MenuNode> Systems { get; set; } = new();

    public override string ToString() => Name;
}

public sealed class CatalogHit
{
    public MenuNode Category { get; init; } = null!;
    public MenuNode Series { get; init; } = null!;
    public MenuNode Product { get; init; } = null!;
}

public interface IVendorCatalog
{
    IReadOnlyList<MenuNode> Categories { get; }
    IReadOnlyList<MenuNode> Languages { get; }
    CatalogHit? Match(string gpuName);
    List<CatalogHit> Search(string text);
    CatalogHit? FindByName(string name);
}
