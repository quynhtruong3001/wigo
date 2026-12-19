using System.Text.Json;
using System.Text.Json.Serialization;

namespace Wigo.Services.Demo;

/// <summary>Một khoản điều chỉnh trên hóa đơn trong manifest (đúng dữ liệu của <c>InvoiceAdjustment</c>).</summary>
public class DemoAdjustment
{
    public string Kind { get; set; } = "other";
    public string? Label { get; set; }
    public decimal Amount { get; set; }
    public decimal? Rate { get; set; }
    public bool? Included { get; set; }
}

public class DemoItemDiscount
{
    public string? Label { get; set; }
    public decimal Amount { get; set; }
}

public class DemoItem
{
    public string Name { get; set; } = "";
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public List<DemoItemDiscount> Discounts { get; set; } = new();
    public decimal? VatRate { get; set; }
    public decimal LineTotal { get; set; }
}

/// <summary>Ô đen che trên ảnh (pixel): [x, y, rộng, cao].</summary>
public class DemoRedaction
{
    public string File { get; set; } = "";
    public List<List<int>> Boxes { get; set; } = new();
}

/// <summary>
/// Một chứng từ demo (hóa đơn, ảnh chuyển khoản, ảnh hoàn tiền, minh chứng quyền lợi) trong <c>DemoAssets/manifest.json</c>.
/// Manifest do <c>tools/demo-seed/make_demo_assets.py</c> sinh ra, là nguồn số liệu duy nhất: số trong ảnh khớp số ở đây.
/// </summary>
public class DemoAsset
{
    public string Key { get; set; } = "";
    /// <summary>invoice | transfer | refund | contribution | benefit</summary>
    public string Kind { get; set; } = "";
    public string File { get; set; } = "";
    public string FileName { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public string? Vendor { get; set; }
    public string? InvoiceNumber { get; set; }
    public string? TaxCode { get; set; }
    public string? Symbol { get; set; }
    public int DaysAgo { get; set; }
    /// <summary>HH:mm; null = không in giờ.</summary>
    public string? Time { get; set; }
    public List<DemoItem> Items { get; set; } = new();
    public List<DemoAdjustment> Adjustments { get; set; } = new();
    /// <summary>Tạm tính in trên hóa đơn; null khi hóa đơn không in.</summary>
    public decimal? Subtotal { get; set; }
    /// <summary>Hóa đơn: số tiền tổng (đã trả). Chuyển khoản: số tiền chuyển.</summary>
    public decimal Total { get; set; }
    public decimal Amount { get; set; }
    public string? From { get; set; }
    public string? To { get; set; }
    public string? Bank { get; set; }
    /// <summary>Ảnh chuyển khoản: số tài khoản người nhận và ngân hàng của người chuyển, đúng chữ in trên ảnh (người chuyển: From; ngân hàng người nhận: Bank).</summary>
    public string? ToAccount { get; set; }
    public string? FromBank { get; set; }
    public string? Content { get; set; }
    public string? Code { get; set; }
    public bool Income { get; set; }
    public DemoRedaction? Redacted { get; set; }

    [JsonIgnore] public string Url => DemoAssets.UrlOf(File);
    [JsonIgnore] public string? RedactedUrl => Redacted == null ? null : DemoAssets.UrlOf(Redacted.File);
}

public class DemoManifest
{
    public string Anchor { get; set; } = "";
    public List<DemoAsset> Assets { get; set; } = new();

    public DemoAsset Get(string key) => Assets.FirstOrDefault(a => a.Key == key)
        ?? throw new InvalidOperationException($"Manifest demo không có chứng từ \"{key}\". Chạy lại tools/demo-seed/make_demo_assets.py.");
}

public static class DemoAssets
{
    public const string UploadFolder = "demo";

    public static string UrlOf(string file) => $"/uploads/{UploadFolder}/{file}";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Thư mục DemoAssets cạnh file chạy (publish) hoặc ở thư mục gốc dự án (dotnet run); null nếu không có.</summary>
    public static string? FindDirectory(string contentRoot)
    {
        foreach (var dir in new[] { Path.Combine(AppContext.BaseDirectory, "DemoAssets"), Path.Combine(contentRoot, "DemoAssets") })
            if (File.Exists(Path.Combine(dir, "manifest.json"))) return dir;
        return null;
    }

    public static DemoManifest? Load(string contentRoot)
    {
        var dir = FindDirectory(contentRoot);
        if (dir == null) return null;
        return JsonSerializer.Deserialize<DemoManifest>(File.ReadAllText(Path.Combine(dir, "manifest.json")), Json);
    }

    /// <summary>
    /// Chép các file còn thiếu từ DemoAssets/ sang wwwroot/uploads/demo/ (idempotent: file đã có thì bỏ qua). Trả số file đã chép.
    /// Gọi ở mỗi lần khởi động để host luôn có ảnh khi lệnh reset-demo (chạy từ máy local) ghi đường dẫn vào database.
    /// </summary>
    public static int InstallToUploads(string contentRoot, string webRoot)
    {
        var source = FindDirectory(contentRoot);
        if (source == null) return 0;
        var target = Path.Combine(webRoot, "uploads", UploadFolder);
        Directory.CreateDirectory(target);
        var copied = 0;
        foreach (var file in Directory.EnumerateFiles(source))
        {
            var name = Path.GetFileName(file);
            if (name.Equals("manifest.json", StringComparison.OrdinalIgnoreCase)) continue;
            var dest = Path.Combine(target, name);
            if (File.Exists(dest)) continue;
            File.Copy(file, dest);
            copied++;
        }
        return copied;
    }
}
