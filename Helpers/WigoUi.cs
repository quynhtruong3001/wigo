using System.Globalization;
using Wigo.Models.Enums;

namespace Wigo.Helpers;

/// <summary>
/// View helpers ported from the tranbaoanh app (lib/demo-data.ts + components/product/shared.tsx)
/// so Razor views format numbers and statuses exactly like the React UI.
/// </summary>
public static class WigoUi
{
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

    private static readonly TimeZoneInfo VnZone = FindVnZone();

    private static TimeZoneInfo FindVnZone()
    {
        foreach (var id in new[] { "Asia/Ho_Chi_Minh", "SE Asia Standard Time" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch { /* try next id */ }
        }
        return TimeZoneInfo.CreateCustomTimeZone("ICT", TimeSpan.FromHours(7), "ICT", "ICT");
    }

    /// <summary>Database timestamps are UTC; screens show Vietnam time.</summary>
    public static DateTime ToLocal(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), VnZone);

    public static DateTime NowLocal() => ToLocal(DateTime.UtcNow);

    /// <summary>money(): 1250000 → "1.250.000₫"</summary>
    public static string Money(decimal value) => $"{value.ToString("N0", Vi)}₫";

    /// <summary>Signed amount used in ledgers: "+1.250.000₫" / "−690.000₫".</summary>
    public static string SignedMoney(decimal value) => $"{(value >= 0 ? "+" : "−")}{Money(Math.Abs(value))}";

    /// <summary>shortMoney(): values ≥ 1 million become "4,91 triệu".</summary>
    public static string ShortMoney(decimal value) =>
        Math.Abs(value) >= 1_000_000 ? $"{(value / 1_000_000).ToString("0.##", Vi)} triệu" : Money(value);

    /// <summary>Transaction code shown in lists, e.g. 248 → "UII-0248".</summary>
    public static string Code(int id) => $"UII-{id:D4}";

    public static int Percent(decimal part, decimal total) => total > 0 ? (int)Math.Round(part / total * 100) : 0;

    public static string StatusLabel(ExpenseStatus status) => status switch
    {
        ExpenseStatus.Pending => "Chờ duyệt",
        ExpenseStatus.NeedsMore => "Cần bổ sung",
        ExpenseStatus.Recorded => "Đã ghi nhận",
        ExpenseStatus.Rejected => "Đã từ chối",
        _ => "Không xác định"
    };

    /// <summary>ExpenseStatusBadge styles.</summary>
    public static string StatusBadgeClass(ExpenseStatus status) => status switch
    {
        ExpenseStatus.NeedsMore => "border-[#efcf8f] bg-warning-soft text-warning",
        ExpenseStatus.Recorded => "border-[#bbdfd1] bg-success-soft text-success",
        ExpenseStatus.Rejected => "border-[#eabfc3] bg-danger-soft text-destructive",
        _ => "border-[#ddd8cf] bg-[#f3f1ed] text-[#625c53]"
    };

    public static string ProjectStatusLabel(ProjectStatus status) => status switch
    {
        ProjectStatus.Active => "Đang chạy",
        ProjectStatus.Preparing => "Chuẩn bị",
        _ => "Đã lưu trữ"
    };

    /// <summary>ProjectStatusBadge styles.</summary>
    public static string ProjectStatusBadgeClass(ProjectStatus status) => status switch
    {
        ProjectStatus.Active => "border-[#bbdfd1] bg-success-soft text-success",
        ProjectStatus.Preparing => "border-[#c9d7e7] bg-info-soft text-info",
        _ => "border-[#ddd8cf] bg-[#f3f1ed] text-[#625c53]"
    };

    /// <summary>Accent bar colour for &lt;Metric /&gt;: "purple" | "orange" | "green".</summary>
    public static string MetricAccent(string? accent) => accent switch
    {
        "orange" => "bg-brand-orange",
        "green" => "bg-success",
        _ => "bg-brand-purple"
    };
}

/// <summary>Model for Views/Shared/_Metric.cshtml (port of &lt;Metric /&gt;).</summary>
public record MetricCard(string Label, string Value, string Note, string? Accent = null);
