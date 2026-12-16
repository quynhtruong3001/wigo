using System.Globalization;
using Wigo.Models.Enums;
using Wigo.ViewModels;

namespace Wigo.Services.Rules;

/// <summary>One rule hit. <see cref="Reason"/> always states the numbers the rule used.</summary>
public record AnomalyFlag(string Code, string Title, string Reason, string Severity)
{
    /// <summary>high | medium | info</summary>
    public bool IsAlert => Severity is "high" or "medium";
}

/// <summary>
/// Cảnh báo bất thường bằng luật — no AI. Every rule is deterministic and explains itself, so a lead can
/// check the warning against the ledger. Thresholds live in <see cref="AnomalyRules"/> constants.
/// </summary>
public static class AnomalyRules
{
    /// <summary>"Sắp vượt" when a category reaches this share of its budget.</summary>
    public const decimal NearBudgetShare = 0.9m;
    /// <summary>Outlier: at least this many times the median of the same category …</summary>
    public const decimal OutlierFactor = 3m;
    /// <summary>… and at least this many other expenses in the category to compare with.</summary>
    public const int OutlierMinSamples = 3;
    /// <summary>"Sát ngưỡng duyệt" = from 85% up to (not including) the approval threshold.</summary>
    public const decimal NearThresholdShare = 0.85m;
    /// <summary>How many near-threshold expenses by the same person, within the window, raise the alert.</summary>
    public const int NearThresholdCount = 3;
    public const int NearThresholdWindowDays = 30;
    /// <summary>"Số tiền tròn" = multiple of this.</summary>
    public const decimal RoundUnit = 100_000m;
    /// <summary>How many round-amount payments to the same vendor raise the alert.</summary>
    public const int RoundVendorCount = 3;

    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");
    private static string M(decimal v) => v.ToString("#,0", Vi) + "₫";

    /// <param name="project">Project with categories, dates and approval threshold.</param>
    /// <param name="target">The expense being checked.</param>
    /// <param name="all">Every expense of the project (the target may be included; it is skipped).</param>
    public static List<AnomalyFlag> Evaluate(WigoProject project, WigoExpense target, IEnumerable<WigoExpense> all)
    {
        var flags = new List<AnomalyFlag>();
        var others = all.Where(e => e.Id != target.Id && e.Status != ExpenseStatus.Rejected).ToList();
        var costs = others.Where(e => !e.IsIncome).ToList();

        // 1. Không có chứng từ
        if (target.NoEvidence)
            flags.Add(new("no_evidence", "Không có chứng từ",
                $"Giao dịch được nhập tay/giọng nói, không kèm ảnh. Lý do người nộp ghi: “{(string.IsNullOrWhiteSpace(target.NoEvidenceReason) ? "không ghi lý do" : target.NoEvidenceReason)}”.", "high"));

        // 2. Trùng lặp: cùng số tiền + ngày + đơn vị, hoặc cùng số hóa đơn
        var invoice = Clean(target.InvoiceNumber);
        foreach (var o in others)
        {
            var sameInvoice = invoice != null && Clean(o.InvoiceNumber) == invoice;
            var sameTriple = o.Amount == target.Amount && o.IsIncome == target.IsIncome && o.TransactionDate.Date == target.TransactionDate.Date
                && string.Equals(Norm(o.Vendor), Norm(target.Vendor), StringComparison.Ordinal);
            if (sameInvoice || sameTriple)
            {
                var why = sameInvoice
                    ? $"Trùng số hóa đơn {target.InvoiceNumber} với {o.Code} ({M(o.Amount)}, {o.Date})."
                    : $"Trùng số tiền {M(o.Amount)}, ngày {o.Date} và đơn vị “{o.Vendor}” với {o.Code}.";
                flags.Add(new("duplicate", "Nghi trùng giao dịch", why, "high"));
                break;
            }
        }

        // 2b. Trùng file chứng từ (cùng SHA-256) với giao dịch còn tồn tại khác trong dự án — kể cả giao dịch đã bị từ chối.
        var targetHashes = target.EvidenceUrls.Select(Wigo.Helpers.UploadedFiles.HashOfUrl).Where(h => h != null).ToHashSet();
        if (targetHashes.Count > 0)
        {
            var sameFile = all.Where(e => e.Id != target.Id && e.EvidenceUrls.Any(u => Wigo.Helpers.UploadedFiles.HashOfUrl(u) is { } h && targetHashes.Contains(h))).ToList();
            if (sameFile.Count > 0)
                flags.Add(new("duplicate", "Chứng từ trùng file",
                    $"Chứng từ trùng file với giao dịch {string.Join(", ", sameFile.Take(3).Select(o => o.Code))}{(sameFile.Count > 3 ? $" và {sameFile.Count - 3} giao dịch khác" : "")}.", "high"));
        }

        // 2c. Số tiền người nộp ghi khác số tiền AI đọc từ chứng từ (ngày/đơn vị/số hóa đơn lệch chỉ tô đậm ở trang chi tiết)
        var amountRow = target.Ocr?.Row("amount");
        if (amountRow is { Match: false } && decimal.TryParse(amountRow.Ai, NumberStyles.Number, CultureInfo.InvariantCulture, out var aiAmount)
            && decimal.TryParse(amountRow.Submitted, NumberStyles.Number, CultureInfo.InvariantCulture, out var submittedAmount))
            flags.Add(new("ocr_mismatch", "Số tiền khác AI đọc",
                $"Người nộp ghi {M(submittedAmount)}, AI đọc {M(aiAmount)} trên chứng từ.", "high"));

        // 2c-bis. Các file chứng từ lệch số tiền nhau (chỉ cảnh báo, không chặn)
        if (OcrComparison.EvidenceAmountConflict(target.Ocr) is { } conflict)
            flags.Add(new("evidence_amount_mismatch", "Chứng từ lệch số tiền nhau", conflict, "medium"));

        // 2d. Tổng các món trừ giảm giá không khớp số tiền đã ghi (so đúng, không dung sai)
        var discount = target.DiscountAmount ?? 0;
        // Nhánh món: đơn giá ở form là thành tiền làm tròn / số lượng, nên cho dung sai 1₫ mỗi đơn vị (tối đa 1.000₫);
        // bỏ qua khi mọi món đều đơn giá 0 (chỉ nhập tên món, không có giá).
        if (target.Items.Count > 0 && target.Items.Any(i => i.UnitPrice != 0))
        {
            var itemsSum = target.Items.Sum(i => i.Total);
            var tolerance = Math.Min(1000m, target.Items.Sum(i => (decimal)Math.Abs(i.Quantity)));
            if (Math.Abs(itemsSum - discount - target.Amount) > tolerance)
                flags.Add(new("items_mismatch", "Tổng món không khớp",
                    $"Tổng các món {M(itemsSum)}{(discount > 0 ? $" trừ giảm giá {M(discount)}" : "")} = {M(itemsSum - discount)}, nhưng số tiền ghi là {M(target.Amount)} (lệch {M(Math.Abs(itemsSum - discount - target.Amount))}).", "medium"));
        }
        else if (target.Items.Count == 0 && target.Subtotal is > 0 && target.Subtotal.Value - discount != target.Amount)
            flags.Add(new("items_mismatch", "Tổng món không khớp",
                $"Tạm tính {M(target.Subtotal.Value)}{(discount > 0 ? $" trừ giảm giá {M(discount)}" : "")} = {M(target.Subtotal.Value - discount)}, nhưng số tiền ghi là {M(target.Amount)} (lệch {M(Math.Abs(target.Subtotal.Value - discount - target.Amount))}).", "medium"));

        if (!target.IsIncome)
        {
            var category = project.Categories.FirstOrDefault(c => string.Equals(c.Name, target.Category, StringComparison.OrdinalIgnoreCase));

            // 3. Vượt / sắp vượt ngân sách hạng mục (recorded spend + this expense if it is not recorded yet)
            if (category != null && category.Total > 0)
            {
                var recordedOthers = costs.Where(e => e.Status == ExpenseStatus.Recorded && SameCategory(e, category.Name)).Sum(e => e.Amount);
                var after = recordedOthers + target.Amount;
                if (after > category.Total)
                    flags.Add(new("budget_over", "Vượt ngân sách hạng mục",
                        $"Hạng mục “{category.Name}” đã chi {M(recordedOthers)}/{M(category.Total)}. Thêm khoản này ({M(target.Amount)}) sẽ thành {M(after)}, vượt {M(after - category.Total)}.", "high"));
                else if (after >= category.Total * NearBudgetShare)
                    flags.Add(new("budget_near", "Sắp vượt ngân sách hạng mục",
                        $"Sau khoản này hạng mục “{category.Name}” dùng {Percent(after, category.Total)}% ngân sách ({M(after)}/{M(category.Total)}), chỉ còn {M(category.Total - after)}.", "medium"));
            }
            else if (project.Categories.Count > 0 && !string.IsNullOrWhiteSpace(target.Category))
            {
                flags.Add(new("category_unknown", "Hạng mục ngoài ngân sách",
                    $"“{target.Category}” không có trong {project.Categories.Count} hạng mục ngân sách của dự án.", "medium"));
            }

            // 4. Khoản lớn bất thường so với cùng hạng mục
            var peers = costs.Where(e => SameCategory(e, target.Category)).Select(e => e.Amount).OrderBy(v => v).ToList();
            if (peers.Count >= OutlierMinSamples)
            {
                var median = Median(peers);
                if (median > 0 && target.Amount >= median * OutlierFactor)
                    flags.Add(new("outlier", "Khoản lớn bất thường",
                        $"{M(target.Amount)} gấp {(target.Amount / median).ToString("0.#", Vi)} lần mức thường gặp của hạng mục “{target.Category}” (trung vị {M(median)} trên {peers.Count} khoản khác).", "medium"));
            }

            // 5. Vượt ngưỡng duyệt / nhiều khoản sát ngưỡng duyệt (dấu hiệu chia nhỏ)
            var threshold = project.ApprovalThreshold;
            if (threshold > 0)
            {
                if (target.Amount >= threshold)
                    flags.Add(new("over_threshold", "Vượt ngưỡng duyệt",
                        $"{M(target.Amount)} ≥ ngưỡng duyệt {M(threshold)}: cần người có quyền duyệt xác nhận.", "info"));
                else if (target.Amount >= threshold * NearThresholdShare)
                {
                    var from = target.TransactionDate.Date.AddDays(-NearThresholdWindowDays);
                    var near = costs.Where(e => string.Equals(Norm(e.Submitter), Norm(target.Submitter), StringComparison.Ordinal)
                            && e.Amount >= threshold * NearThresholdShare && e.Amount < threshold
                            && e.TransactionDate.Date >= from && e.TransactionDate.Date <= target.TransactionDate.Date.AddDays(NearThresholdWindowDays))
                        .OrderBy(e => e.TransactionDate).ToList();
                    if (near.Count + 1 >= NearThresholdCount)
                        flags.Add(new("near_threshold", "Nhiều khoản sát ngưỡng duyệt",
                            $"{target.Submitter} có {near.Count + 1} khoản trong {NearThresholdWindowDays} ngày đều từ {Percent(threshold * NearThresholdShare, threshold)}% đến dưới ngưỡng duyệt {M(threshold)} ({string.Join(", ", near.Take(4).Select(e => $"{e.Code} {M(e.Amount)}").Append($"{target.Code} {M(target.Amount)}"))}). Có thể là chia nhỏ khoản chi.", "high"));
                }
            }

            // 6. Cùng nhà cung cấp lặp lại với số tiền tròn
            if (IsRound(target.Amount) && Clean(target.Vendor) != null)
            {
                var sameVendorRound = costs.Where(e => string.Equals(Norm(e.Vendor), Norm(target.Vendor), StringComparison.Ordinal) && IsRound(e.Amount)).OrderBy(e => e.TransactionDate).ToList();
                if (sameVendorRound.Count + 1 >= RoundVendorCount)
                    flags.Add(new("round_vendor", "Lặp lại nhà cung cấp, số tiền tròn",
                        $"“{target.Vendor}” xuất hiện {sameVendorRound.Count + 1} lần với số tiền tròn ({string.Join(", ", sameVendorRound.Take(4).Select(e => M(e.Amount)).Append(M(target.Amount)))}). Nên đối chiếu báo giá hoặc hợp đồng.", "medium"));
            }
        }

        // 7. Chi ngoài thời gian chương trình
        var day = target.TransactionDate.Date;
        if (project.StartDate.HasValue && day < project.StartDate.Value.Date || project.EndDate.HasValue && day > project.EndDate.Value.Date)
            flags.Add(new("out_of_period", target.IsIncome ? "Thu ngoài thời gian chương trình" : "Chi ngoài thời gian chương trình",
                $"Ngày giao dịch {target.Date} nằm ngoài thời gian dự án {project.Period}.", "medium"));

        return flags;
    }

    /// <summary>Evaluate every unresolved or recorded expense of a project (the review list / chatbot use this).</summary>
    public static Dictionary<int, List<AnomalyFlag>> EvaluateAll(WigoProject project, IReadOnlyList<WigoExpense> all) =>
        all.Where(e => e.Status != ExpenseStatus.Rejected).ToDictionary(e => e.Id, e => Evaluate(project, e, all));

    /// <summary>Short legacy risk code kept on the Expense row (first alert).</summary>
    public static string RiskCode(IEnumerable<AnomalyFlag> flags) => flags.FirstOrDefault(f => f.IsAlert)?.Code switch
    {
        null => "none",
        "duplicate" => "duplicate",
        "budget_over" or "budget_near" => "budget",
        "category_unknown" => "category",
        "no_evidence" => "missing",
        var other => other!.Length > 20 ? other[..20] : other,
    };

    private static bool SameCategory(WigoExpense e, string? category) => string.Equals(e.Category, category, StringComparison.OrdinalIgnoreCase);
    private static bool IsRound(decimal v) => v >= RoundUnit && v % RoundUnit == 0;
    private static int Percent(decimal part, decimal total) => total <= 0 ? 0 : (int)Math.Round(part / total * 100);
    private static string? Clean(string? v) => string.IsNullOrWhiteSpace(v) || v.Trim() is "—" or "-" ? null : v.Trim().ToUpperInvariant();
    private static string Norm(string? v) => Clean(v) ?? string.Empty;

    private static decimal Median(List<decimal> sorted)
    {
        var n = sorted.Count;
        return n % 2 == 1 ? sorted[n / 2] : (sorted[n / 2 - 1] + sorted[n / 2]) / 2;
    }
}
