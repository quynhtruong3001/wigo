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
    /// <summary>1w32: quyền lợi nhà tài trợ. Mặc định TẮT (chỉ hiện khi dự án chủ động bật).</summary>
    public const string Benefits = "benefits";

    /// <summary>Tất cả phần theo thứ tự hiển thị trên cổng.</summary>
    public static readonly IReadOnlyList<(string Key, string Label)> All = new (string Key, string Label)[]
    {
        (Categories, "Chi theo hạng mục"),
        (Trust, "Khung Dữ liệu công khai"),
        (Ledger, "Sổ Thu · Chi công khai"),
        (Impact, "Kết quả hoạt động"),
        (Chat, "Hỏi WIGO (tra cứu sổ)"),
        (Pdf, "Tải báo cáo PDF"),
        (Benefits, "Quyền lợi nhà tài trợ"),
    };

    /// <summary>
    /// Các phần mặc định TẮT. Chuỗi lưu ở Project.PortalHiddenSections là danh sách phần bị ẩn; phần mặc định tắt được lưu dạng "on:khóa" khi đã bật,
    /// nên dự án cũ (null / chỉ có khóa ẩn) tự động không hiện phần mới.
    /// </summary>
    private static readonly string[] OffByDefault = { Benefits };

    private const string OnPrefix = "on:";

    /// <summary>Phần <paramref name="key"/> có hiển thị không (true trừ khi nằm trong danh sách ẩn).</summary>
    public static bool IsShown(string? hidden, string key)
    {
        if (Array.Exists(OffByDefault, k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase)))
            return !string.IsNullOrWhiteSpace(hidden) && hidden.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Any(k => string.Equals(k, OnPrefix + key, StringComparison.OrdinalIgnoreCase));
        if (string.IsNullOrWhiteSpace(hidden)) return true;
        return !hidden.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Dựng danh sách phần bị ẩn từ danh sách phần được hiện; null khi hiện tất cả.</summary>
    public static string? FromShown(IEnumerable<string>? shownKeys)
    {
        var shown = (shownKeys ?? Array.Empty<string>()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var hidden = All.Select(x => x.Key).Where(k => !OffByDefault.Contains(k) && !shown.Contains(k)).ToList();
        hidden.AddRange(OffByDefault.Where(shown.Contains).Select(k => OnPrefix + k));
        return hidden.Count == 0 ? null : string.Join(',', hidden);
    }
}
