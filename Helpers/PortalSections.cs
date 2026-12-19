namespace Wigo.Helpers;

/// <summary>Các phần của cổng minh bạch có thể ẩn riêng cho từng dự án.</summary>
public static class PortalSections
{
    public const string Categories = "categories";
    public const string Trust = "trust";
    public const string Ledger = "ledger";
    public const string Impact = "impact";
    public const string Chat = "chat";
    public const string Pdf = "pdf";

    /// <summary>Tất cả phần theo thứ tự hiển thị trên cổng.</summary>
    public static readonly IReadOnlyList<(string Key, string Label)> All = new (string Key, string Label)[]
    {
        (Categories, "Chi theo hạng mục"),
        (Trust, "Khung Dữ liệu công khai"),
        (Ledger, "Sổ Thu · Chi công khai"),
        (Impact, "Kết quả hoạt động"),
        (Chat, "Hỏi WIGO (tra cứu sổ)"),
        (Pdf, "Tải báo cáo PDF"),
    };

    /// <summary>Phần <paramref name="key"/> có hiển thị không (true trừ khi nằm trong danh sách ẩn).</summary>
    public static bool IsShown(string? hidden, string key)
    {
        if (string.IsNullOrWhiteSpace(hidden)) return true;
        return !hidden.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Dựng danh sách phần bị ẩn từ danh sách phần được hiện; null khi hiện tất cả.</summary>
    public static string? FromShown(IEnumerable<string>? shownKeys)
    {
        var shown = (shownKeys ?? Array.Empty<string>()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var hidden = All.Select(x => x.Key).Where(k => !shown.Contains(k)).ToList();
        return hidden.Count == 0 ? null : string.Join(',', hidden);
    }
}
