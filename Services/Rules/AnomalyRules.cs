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

        // Hóa đơn của giao dịch (1w23 đợt 3): mọi luật cấp hóa đơn chạy trên từng hóa đơn; giao dịch chưa có hàng hóa đơn dùng hóa đơn tổng hợp từ cột cũ.
        var invoices = target.EffectiveInvoices;
        var multi = invoices.Count > 1;
        string Pre(int i) => multi ? $"Hóa đơn {i + 1}: " : "";

        // 2. Trùng lặp theo từng hóa đơn: mã số thuế + ký hiệu + số hóa đơn khi đủ; thiếu thì số hóa đơn + người bán; hoặc cùng số tiền + ngày + người bán.
        var targetEntries = Entries(target);
        var otherEntries = others.Select(o => (Expense: o, Entries: Entries(o))).ToList();
        for (var i = 0; i < targetEntries.Count; i++)
        {
            var t = targetEntries[i];
            var hit = false;
            foreach (var (o, entries) in otherEntries)
            {
                foreach (var oe in entries)
                {
                    var strong = t.Tax != null && t.Symbol != null && t.Number != null && oe.Tax == t.Tax && oe.Symbol == t.Symbol && oe.Number == t.Number;
                    var taxClash = t.Tax != null && oe.Tax != null && t.Tax != oe.Tax;
                    var symbolClash = t.Symbol != null && oe.Symbol != null && t.Symbol != oe.Symbol;
                    var sameNumber = !strong && t.Number != null && t.Number == oe.Number && !taxClash && !symbolClash
                        && (t.Vendor.Length == 0 || oe.Vendor.Length == 0 || t.Vendor == oe.Vendor);
                    var numbersDiffer = t.Number != null && oe.Number != null && t.Number != oe.Number;
                    var sameTriple = !numbersDiffer && oe.Amount == t.Amount && o.IsIncome == target.IsIncome && oe.Date == t.Date && t.Vendor == oe.Vendor;
                    if (!(strong || sameNumber || sameTriple)) continue;
                    var why = strong
                        ? $"Trùng mã số thuế {t.TaxRaw}, ký hiệu {t.SymbolRaw}, số hóa đơn {t.NumberRaw} với {o.Code} ({M(oe.Amount)}, {o.Date})."
                        : sameNumber
                            ? $"Trùng số hóa đơn {t.NumberRaw} với {o.Code} ({M(oe.Amount)}, {o.Date})."
                            : $"Trùng số tiền {M(oe.Amount)}, ngày {oe.Date:dd/MM/yyyy} và đơn vị “{oe.VendorRaw}” với {o.Code}.";
                    flags.Add(new("duplicate", "Nghi trùng giao dịch", Pre(i) + why, "high"));
                    hit = true;
                    break;
                }
                if (hit) break;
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

        // 2c. Số tiền người nộp ghi khác số tiền AI đọc từ chứng từ, theo từng hóa đơn, kèm lý do sửa người nộp ghi (1w29)
        // (ngày/đơn vị/số hóa đơn lệch chỉ tô đậm ở trang chi tiết)
        for (var i = 0; i < invoices.Count; i++)
        {
            var amountRow = invoices[i].Ocr?.Row("amount");
            if (amountRow is { Match: false } && decimal.TryParse(amountRow.Ai, NumberStyles.Number, CultureInfo.InvariantCulture, out var aiAmount)
                && decimal.TryParse(amountRow.Submitted, NumberStyles.Number, CultureInfo.InvariantCulture, out var submittedAmount))
            {
                var reason = string.IsNullOrWhiteSpace(invoices[i].AmountEditReason) ? "không ghi lý do" : invoices[i].AmountEditReason!.Trim();
                flags.Add(new("ocr_mismatch", "Số tiền khác AI đọc",
                    $"{Pre(i)}Người nộp ghi {M(submittedAmount)}, AI đọc {M(aiAmount)} trên chứng từ. Lý do sửa: “{reason}”.", "high"));
            }
        }

        // 2c-bis. Tổng ảnh chuyển khoản ≠ số tiền giao dịch (chỉ cảnh báo, không chặn). Chỉ so khi có ảnh chuyển khoản và MỌI ảnh đã đọc được số tiền.
        if (target.Transfers.Count > 0)
        {
            if (target.Transfers.All(t => t.Amount is > 0))
            {
                var transferSum = target.Transfers.Sum(t => t.Amount!.Value);
                if (transferSum != target.Amount)
                    flags.Add(new("evidence_amount_mismatch", "Chuyển khoản lệch số tiền giao dịch",
                        $"Chuyển khoản {M(transferSum)}{(target.Transfers.Count > 1 ? $" ({string.Join(" + ", target.Transfers.Select(t => M(t.Amount!.Value)))})" : "")} ≠ {(target.Invoices.Count > 0 ? "tổng hóa đơn" : "số tiền giao dịch")} {M(target.Amount)}.", "medium"));
            }
        }
        // Dự phòng giao dịch cũ không có hàng hóa đơn lẫn ảnh chuyển khoản: các file chứng từ trong OcrData cấp giao dịch lệch số tiền nhau (luật 1w9 cũ).
        else if (target.Invoices.Count == 0 && OcrComparison.EvidenceAmountConflict(target.Ocr) is { } conflict)
            flags.Add(new("evidence_amount_mismatch", "Chứng từ lệch số tiền nhau", conflict, "medium"));

        // 2c-ter. Người nhận trên ảnh chuyển khoản khác người bán / người nhận / chủ tài khoản hoàn tiền (1w25). Chỉ thông tin, không chặn;
        // chỉ chạy với khoản chi khi ảnh có tên người nhận và giao dịch có tên để đối chiếu.
        if (!target.IsIncome)
        {
            var expected = target.VendorNames.Concat(new[] { target.RecipientNameRaw, target.RefundAccountName })
                .Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n!.Trim()).Distinct().ToList();
            var wrong = target.Transfers.Where(t => !string.IsNullOrWhiteSpace(t.ReceiverName) && !expected.Any(n => SameParty(n, t.ReceiverName!))).ToList();
            if (expected.Count > 0 && wrong.Count > 0)
                flags.Add(new("transfer_party_mismatch", "Người nhận chuyển khoản khác người bán",
                    $"Ảnh chuyển khoản ghi người nhận “{string.Join("”, “", wrong.Select(t => t.ReceiverName!.Trim()).Distinct())}” không khớp “{string.Join("”, “", expected.Take(3))}”. Có thể chuyển nhầm hoặc nhờ người khác thanh toán hộ; người duyệt nên đối chiếu.", "info"));
        }

        // 2d. Số liệu hóa đơn không khớp (1w29): món (kể cả giảm giá riêng từng món), tạm tính, các dòng điều chỉnh (giảm giá, phí, VAT cộng thêm, làm tròn…)
        // và số tiền hóa đơn; chi tiết phép tính ở InvoiceMath.Check. Mỗi hóa đơn tối đa một cảnh báo, ghép các phát hiện.
        for (var i = 0; i < invoices.Count; i++)
        {
            var inv = invoices[i];
            var findings = InvoiceMath.Check(inv.Items, inv.Adjustments, inv.Subtotal, inv.Amount);
            if (findings.Count > 0)
                flags.Add(new("items_mismatch", "Tổng món không khớp", Pre(i) + string.Join(" ", findings.Select(f => f.Message)), "medium"));
        }

        // 2e. File có thể không phải chứng từ (1w33): AI phân loại ảnh là "khác" hoặc không giống bằng chứng thanh toán. Chỉ cảnh báo.
        var suspicious = new List<(string? Sha, string? Name, string? Kind, double? Other, double? Evidence)>();
        if (target.Ocr?.Files != null)
            suspicious.AddRange(target.Ocr.Files.Where(f => f != null && f.DocSuspicious == true)
                .Select(f => ((string?)f.Sha256, f.FileName, f.DocKind, f.DocOther, f.DocEvidence)));
        for (var i = 0; i < target.Invoices.Count; i++)
            if (target.Invoices[i].Ocr?.Files != null)
                suspicious.AddRange(target.Invoices[i].Ocr!.Files.Where(f => f != null && f.DocSuspicious == true)
                    .Select(f => ((string?)f.Sha256, f.FileName, f.DocKind, f.DocOther, f.DocEvidence)));
        suspicious.AddRange(target.Transfers.Where(t => t.DocSuspicious == true)
            .Select(t => (t.FileSha256, t.FileName, t.DocKind, t.DocOther, t.DocEvidence)));
        var suspiciousFiles = suspicious.DistinctBy(x => x.Sha?.ToLowerInvariant() ?? x.Name ?? "").ToList();
        if (suspiciousFiles.Count > 0)
        {
            static string DocLabel(string? kind) => kind switch
            {
                "receipt" => "hóa đơn",
                "bank_transfer" => "ảnh chuyển khoản",
                _ => "ảnh khác",
            };
            var reason = string.Join("; ", suspiciousFiles.Select(f =>
                    $"“{f.Name ?? "file"}”: AI xếp loại {DocLabel(f.Kind)} (khả năng là ảnh khác {(f.Other ?? 0).ToString("P0", Vi)}, khả năng là bằng chứng thanh toán {(f.Evidence ?? 0).ToString("P0", Vi)})"))
                + ". Người duyệt nên mở file để kiểm tra.";
            flags.Add(new("not_document", "Có thể không phải chứng từ", reason, "medium"));
        }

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

            // 6. Cùng nhà cung cấp lặp lại với số tiền tròn (theo từng hóa đơn)
            for (var i = 0; i < targetEntries.Count; i++)
            {
                var t = targetEntries[i];
                if (!IsRound(t.Amount) || t.Vendor.Length == 0) continue;
                var sameVendorRound = otherEntries.Where(x => !x.Expense.IsIncome)
                    .SelectMany(x => x.Entries.Where(en => en.Vendor == t.Vendor && IsRound(en.Amount)).Select(en => (x.Expense, Entry: en)))
                    .OrderBy(x => x.Entry.Date).ToList();
                if (sameVendorRound.Count + 1 >= RoundVendorCount)
                    flags.Add(new("round_vendor", "Lặp lại nhà cung cấp, số tiền tròn",
                        $"{Pre(i)}“{t.VendorRaw}” xuất hiện {sameVendorRound.Count + 1} lần với số tiền tròn ({string.Join(", ", sameVendorRound.Take(4).Select(x => M(x.Entry.Amount)).Append(M(t.Amount)))}). Nên đối chiếu báo giá hoặc hợp đồng.", "medium"));
            }
        }

        // 7. Chi ngoài thời gian chương trình: kiểm ngày của TỪNG hóa đơn (giao dịch không có hóa đơn: ngày giao dịch)
        bool Outside(DateTime day) => project.StartDate.HasValue && day < project.StartDate.Value.Date || project.EndDate.HasValue && day > project.EndDate.Value.Date;
        var title7 = target.IsIncome ? "Thu ngoài thời gian chương trình" : "Chi ngoài thời gian chương trình";
        if (invoices.Count == 0)
        {
            if (Outside(target.TransactionDate.Date))
                flags.Add(new("out_of_period", title7, $"Ngày giao dịch {target.Date} nằm ngoài thời gian dự án {project.Period}.", "medium"));
        }
        else
            for (var i = 0; i < invoices.Count; i++)
            {
                var day = target.InvoiceDateOf(invoices[i]);
                if (Outside(day))
                    flags.Add(new("out_of_period", title7, $"{Pre(i)}Ngày {(multi ? "hóa đơn" : "giao dịch")} {day:dd/MM/yyyy} nằm ngoài thời gian dự án {project.Period}.", "medium"));
            }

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

    /// <summary>Khóa so trùng của một hóa đơn (hoặc của cả giao dịch khi không có hóa đơn nào).</summary>
    private sealed record Entry(string? Tax, string? TaxRaw, string? Symbol, string? SymbolRaw, string? Number, string? NumberRaw, string Vendor, string VendorRaw, decimal Amount, DateTime Date);

    private static List<Entry> Entries(WigoExpense e)
    {
        var invoices = e.EffectiveInvoices;
        if (invoices.Count == 0)
            return new() { new(null, null, null, null, null, null, string.Empty, string.Empty, e.Amount, e.TransactionDate.Date) };
        return invoices.Select(i => new Entry(Clean(i.TaxCode), i.TaxCode?.Trim(), Clean(i.InvoiceSymbol), i.InvoiceSymbol?.Trim(), Clean(i.InvoiceNumber), i.InvoiceNumber?.Trim(),
            Norm(i.Vendor), i.Vendor?.Trim() ?? string.Empty, i.Amount, e.InvoiceDateOf(i))).ToList();
    }

    /// <summary>Tên người / đơn vị khớp nhau: bỏ dấu, không phân biệt hoa thường; bằng nhau, chứa nhau, hoặc chung ít nhất 2 từ (từ ≥2 ký tự) chiếm từ nửa số từ của tên ngắn hơn.</summary>
    internal static bool SameParty(string a, string b)
    {
        static string Key(string s)
        {
            var d = s.Trim().ToLowerInvariant().Replace('đ', 'd').Normalize(System.Text.NormalizationForm.FormD);
            var sb = new System.Text.StringBuilder();
            foreach (var ch in d)
            {
                var cat = CharUnicodeInfo.GetUnicodeCategory(ch);
                if (cat == UnicodeCategory.NonSpacingMark) continue;
                sb.Append(char.IsLetterOrDigit(ch) ? ch : ' ');
            }
            return string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        }
        var ka = Key(a); var kb = Key(b);
        if (ka.Length == 0 || kb.Length == 0) return true;   // thiếu dữ liệu: không cảnh báo
        if (ka == kb || ka.Contains(kb) || kb.Contains(ka)) return true;
        var wa = ka.Split(' ').Where(w => w.Length >= 2).ToHashSet(); var wb = kb.Split(' ').Where(w => w.Length >= 2).ToHashSet();
        var common = wa.Intersect(wb).Count();
        return common >= 2 && common * 2 >= Math.Min(wa.Count, wb.Count);
    }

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
