using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Wigo.Helpers;
using Wigo.Models.Enums;
using Wigo.ViewModels;

namespace Wigo.Services.Rules;

public record LedgerEvidence(string Url, string Kind, string Label, bool IsPdf);

public record LedgerItem(int Id, string Code, string Title, string Date, decimal Amount, bool IsIncome, string Vendor, string Category,
    string StatusLabel, string DetailUrl, bool NoEvidence, IReadOnlyList<LedgerEvidence> Evidence, IReadOnlyList<string> Flags,
    IReadOnlyList<string>? Invoices = null);

public record LedgerGroup(string Label, decimal Total, int Count, bool IsIncome, IReadOnlyList<LedgerItem> Items);

/// <summary>Every answer carries its transactions and a way to open their evidence.</summary>
public record LedgerAnswer(string Text, IReadOnlyList<LedgerGroup> Groups, IReadOnlyList<string> Suggestions);

/// <summary>How the answer links out (public portal vs. admin).</summary>
public record LedgerLinks(Func<WigoExpense, string> Detail, Func<WigoExpense, int, string> Evidence);

/// <summary>
/// Chatbot tra cứu sổ Thu · Chi. Deterministic: the question is matched against categories, vendors,
/// funding sources, months and a few intents, and the answer is computed from the ledger — never invented.
/// </summary>
public static class LedgerQuery
{
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");
    private static string M(decimal v) => v.ToString("#,0", Vi) + "₫";

    private static readonly HashSet<string> Stop = new(new[]
    {
        "cho", "cua", "va", "the", "nao", "bao", "nhieu", "tien", "chi", "thu", "da", "duoc", "co", "khong", "la", "mot", "nhung",
        "cac", "tong", "bao", "voi", "trong", "tai", "o", "em", "du", "an", "nay", "do", "gi", "ra", "vao", "het", "mua", "xem",
        "hang", "muc", "tung", "khoan", "nao", "lon", "nhat", "con", "lai", "dau", "tu", "nhan", "dung", "giao", "dich", "nguon",
    });

    /// <summary>Từ thông dụng trong tên doanh nghiệp: một mình nó không đủ để xác định người bán.</summary>
    private static readonly HashSet<string> VendorGeneric = new(new[]
    {
        "nha", "cong", "ty", "tnhh", "cp", "co", "phan", "hang", "shop", "tiem", "dich", "vu", "quan", "cua", "sach", "xe", "an", "uong",
        "thuong", "mai", "san", "xuat", "khau", "tong", "dai", "ly", "chi", "nhanh", "mot", "thanh", "vien", "trung", "tam", "huu", "han",
    });

    public static readonly string[] PublicSuggestions =
    {
        "Đã chi bao nhiêu cho từng hạng mục?",
        "Tiền tài trợ đã nhận từ đâu?",
        "Khoản chi nào lớn nhất?",
        "Còn lại bao nhiêu tiền?",
    };

    public static readonly string[] AdminSuggestions =
    {
        "Giao dịch nào chờ lâu nhất?",
        "Có khoản nào bất thường?",
        "Đã chi bao nhiêu cho từng hạng mục?",
        "Khoản nào không có chứng từ?",
    };

    /// <param name="admin">Admin sees every status and the rule-based flags; the public portal only recorded rows.</param>
    public static LedgerAnswer Ask(string? question, WigoProject project, IReadOnlyList<WigoExpense> expenses, LedgerLinks links,
        bool admin, IReadOnlyDictionary<int, List<AnomalyFlag>>? flags = null)
    {
        var q = Normalize(question ?? string.Empty);
        var suggestions = admin ? AdminSuggestions : PublicSuggestions;
        var scope = (admin ? expenses.Where(e => e.Status != ExpenseStatus.Rejected) : expenses.Where(e => e.Status == ExpenseStatus.Recorded)).ToList();
        var recorded = scope.Where(e => e.Status == ExpenseStatus.Recorded).ToList();
        string scopeNote = admin ? "" : " Chỉ tính các khoản đã được ban tổ chức ghi nhận.";

        LedgerItem Item(WigoExpense e) => new(
            e.Id, e.Code, e.Title, e.Date, e.Amount, e.IsIncome, e.Vendor, e.Category, WigoUi.StatusLabel(e.Status), links.Detail(e), e.NoEvidence,
            e.NoEvidence ? Array.Empty<LedgerEvidence>() : Evidence(e, links),
            admin && flags != null && flags.TryGetValue(e.Id, out var f) ? f.Where(x => x.IsAlert).Select(x => x.Title + ": " + x.Reason).ToList() : Array.Empty<string>(),
            InvoiceLines(e));

        // Giao dịch có từ 2 hóa đơn thì liệt kê từng hóa đơn (người bán · số · ngày · tổng).
        static IReadOnlyList<string> InvoiceLines(WigoExpense e) => e.EffectiveInvoices.Count < 2 ? Array.Empty<string>()
            : e.EffectiveInvoices.Select((i, n) => $"Hóa đơn {n + 1}: {(string.IsNullOrWhiteSpace(i.Vendor) ? "không rõ người bán" : i.Vendor)}"
                + (string.IsNullOrWhiteSpace(i.InvoiceNumber) ? "" : $" · số {i.InvoiceNumber}") + $" · {e.InvoiceDateOf(i):dd/MM/yyyy} · {M(i.Amount)}").ToList();
        static string AdjLabel(Wigo.Models.InvoiceAdjustment a) => string.IsNullOrWhiteSpace(a.Label)
            ? a.Kind switch { "discount" => "Giảm giá", "fee" => "Phí", "tax" => "Thuế", _ => "Khác" } : a.Label!.Trim();

        LedgerGroup Group(string label, IEnumerable<WigoExpense> rows, bool? income = null)
        {
            var list = rows.OrderByDescending(e => e.TransactionDate).ToList();
            return new LedgerGroup(label, list.Sum(e => e.Amount), list.Count, income ?? list.All(e => e.IsIncome) && list.Count > 0, list.Select(Item).ToList());
        }

        string Line(LedgerGroup g) => $"{g.Label}: {M(g.Total)}, gồm {g.Count} khoản";

        // Khớp theo hóa đơn / món (C4): số tiền của mục là tổng các hóa đơn KHỚP (không phải cả giao dịch), dòng chú thích ghi rõ thuộc giao dịch nào.
        // Hóa đơn thiếu số tiền thì giữ số tiền cả giao dịch.
        LedgerGroup HitGroup(string label, IEnumerable<(WigoExpense E, IReadOnlyList<WigoInvoice> Inv)> hits)
        {
            var items = hits.OrderByDescending(h => h.E.TransactionDate).Select(h =>
            {
                var it = Item(h.E);
                if (h.Inv.Count == 0 || h.Inv.Any(i => i.Amount <= 0)) return it;
                var lines = h.Inv.Select(i => "Hóa đơn" + (string.IsNullOrWhiteSpace(i.InvoiceNumber) ? "" : $" số {i.InvoiceNumber}")
                    + $": {(string.IsNullOrWhiteSpace(i.Vendor) ? "không rõ người bán" : i.Vendor)} · {h.E.InvoiceDateOf(i):dd/MM/yyyy} · {M(i.Amount)}"
                    + $" — thuộc giao dịch {h.E.Code} “{h.E.Title}” (tổng giao dịch {M(h.E.Amount)})").ToList();
                return it with { Amount = h.Inv.Sum(i => i.Amount), Invoices = lines };
            }).ToList();
            return new LedgerGroup(label, items.Sum(i => i.Amount), items.Count, items.Count > 0 && items.All(i => i.IsIncome), items);
        }

        if (string.IsNullOrWhiteSpace(q))
            return new LedgerAnswer("Bạn muốn tra cứu khoản nào? Có thể hỏi theo hạng mục, nhà cung cấp, nguồn tài trợ hoặc tháng.", Array.Empty<LedgerGroup>(), suggestions);

        // ---------- filters that narrow every intent ----------
        var month = Regex.Match(q, @"thang\s*(\d{1,2})");
        if (month.Success && int.TryParse(month.Groups[1].Value, out var m) && m is >= 1 and <= 12)
        {
            scope = scope.Where(e => e.TransactionDate.Month == m).ToList();
            recorded = recorded.Where(e => e.TransactionDate.Month == m).ToList();
            scopeNote = $" Trong tháng {m}." + scopeNote;
        }

        bool Has(params string[] words) => words.Any(w => Regex.IsMatch(q, $@"(^|\s){Regex.Escape(w)}(\s|$)"));
        var wantsIncome = Has("thu", "tien vao", "tai tro", "nhan", "ung ho", "quyen gop", "doanh thu", "nguon");
        var wantsCost = Has("chi", "tien ra", "mua", "thue", "da dung", "su dung", "tieu", "chi phi");

        // ---------- admin-only intents ----------
        if (admin)
        {
            if (Has("bat thuong", "canh bao", "rui ro", "nghi", "trung", "dang ngo", "gian lan"))
            {
                var flagged = scope.Where(e => flags != null && flags.TryGetValue(e.Id, out var f) && f.Any(x => x.IsAlert)).ToList();
                var groups = flagged.GroupBy(e => flags![e.Id].First(x => x.IsAlert).Title)
                    .Select(g => Group(g.Key, g)).OrderByDescending(g => g.Count).ToList();
                var text = groups.Count == 0
                    ? "Không có giao dịch nào vi phạm luật cảnh báo (ngân sách, trùng lặp, sát ngưỡng duyệt, nhà cung cấp lặp lại, ngoài thời gian dự án)."
                    : $"Có {flagged.Count} giao dịch bị luật cảnh báo (mở từng nhóm để xem lý do):\n" + string.Join("\n", groups.Select(g => "• " + Line(g))) + ".";
                return new LedgerAnswer(text, groups, suggestions);
            }
            if (Has("cho duyet", "cho", "lau nhat", "chua duyet", "hang cho"))
            {
                var pending = scope.Where(e => e.Status == ExpenseStatus.Pending).OrderBy(e => e.SubmittedAt).ToList();
                var g = new LedgerGroup("Chờ duyệt (cũ nhất trước)", pending.Sum(e => e.Amount), pending.Count, false, pending.Select(Item).ToList());
                var text = pending.Count == 0 ? "Không còn giao dịch chờ duyệt." : $"{pending.Count} giao dịch chờ duyệt. Lâu nhất: {pending[0].Code} “{pending[0].Title}” nộp lúc {pending[0].SubmittedText}.";
                return new LedgerAnswer(text, pending.Count == 0 ? Array.Empty<LedgerGroup>() : new[] { g }, suggestions);
            }
            if (Has("bo sung", "can bo sung"))
            {
                var more = scope.Where(e => e.Status == ExpenseStatus.NeedsMore).ToList();
                return new LedgerAnswer(more.Count == 0 ? "Không có giao dịch cần bổ sung." : $"{more.Count} giao dịch đang chờ người nộp bổ sung.",
                    more.Count == 0 ? Array.Empty<LedgerGroup>() : new[] { Group("Cần bổ sung", more) }, suggestions);
            }
            if (Has("bao cao"))
            {
                var unresolved = scope.Where(e => e.IsUnresolved).ToList();
                var text = unresolved.Count == 0
                    ? $"Báo cáo đã sẵn sàng: {recorded.Count} giao dịch đã ghi nhận, không còn khoản chờ xử lý."
                    : $"Còn {unresolved.Count} giao dịch chưa xử lý; báo cáo hiện chỉ gồm {recorded.Count} khoản đã ghi nhận.";
                return new LedgerAnswer(text, unresolved.Count == 0 ? Array.Empty<LedgerGroup>() : new[] { Group("Chưa xử lý", unresolved) }, suggestions);
            }
        }

        if (Has("khong co chung tu", "thieu chung tu", "khong chung tu", "nhap tay", "khong minh chung"))
        {
            var none = scope.Where(e => e.NoEvidence).ToList();
            return new LedgerAnswer(none.Count == 0 ? "Tất cả giao dịch đều có chứng từ." : $"{none.Count} giao dịch được nhập tay, không kèm chứng từ.{scopeNote}",
                none.Count == 0 ? Array.Empty<LedgerGroup>() : new[] { Group("Không có chứng từ", none) }, suggestions);
        }

        // ---------- entity matches ----------
        // Số hóa đơn (tìm theo từng hóa đơn): một từ trong câu hỏi trùng số hóa đơn đã chuẩn hóa (bỏ ký tự khác chữ/số), từ 3 ký tự trở lên.
        // Số hóa đơn hay có dấu gạch ("HD-028491") nên câu hỏi chuẩn hóa thành hai từ: thử cả các từ ghép liền nhau (tối đa 3 từ).
        var qRaw = q.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => Regex.Replace(w, "[^a-z0-9]", "")).Where(w => w.Length > 0).ToList();
        var qTokens = qRaw.Where(w => w.Length >= 3).ToHashSet();
        for (var n = 2; n <= 3; n++)
            for (var s = 0; s + n <= qRaw.Count; s++)
            {
                var joined = string.Concat(qRaw.Skip(s).Take(n));
                if (joined.Length >= 3 && joined.Any(char.IsDigit)) qTokens.Add(joined);
            }
        bool NumberMatches(WigoInvoice i) => !string.IsNullOrWhiteSpace(i.InvoiceNumber) && qTokens.Contains(Regex.Replace(Normalize(i.InvoiceNumber!), "[^a-z0-9]", ""));
        var numberHits = scope.Where(e => e.EffectiveInvoices.Any(NumberMatches)).ToList();
        if (numberHits.Count > 0)
        {
            var g = HitGroup("Khớp số hóa đơn", numberHits.Select(e => (e, (IReadOnlyList<WigoInvoice>)e.EffectiveInvoices.Where(NumberMatches).ToList())));
            return new LedgerAnswer($"{Line(g)}.{scopeNote}", new[] { g }, suggestions);
        }

        // Người bán: tìm theo từng hóa đơn (một giao dịch nhiều hóa đơn có thể có nhiều người bán).
        // Khớp khi câu hỏi chứa nguyên tên đã chuẩn hóa (bỏ dấu, không phân biệt hoa thường), hoặc chứa một đoạn từ liên tiếp của tên:
        // đoạn ≥2 từ (≥5 ký tự) hoặc một từ ≥4 ký tự không phải từ dừng / từ thông dụng của tên doanh nghiệp. Khớp nhiều từ hơn thắng; hòa thì hiện cả các người bán hòa.
        var qWordList = q.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        int VendorScore(string key)
        {
            if (key.Length < 3) return 0;
            if (q.Contains(key)) return 1000 + key.Length;
            var kw = key.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var best = 0;
            for (var s = 0; s < qWordList.Length; s++)
                for (var len = Math.Min(kw.Length, qWordList.Length - s); len >= 1; len--)
                {
                    var run = qWordList.Skip(s).Take(len).ToArray();
                    if (!(" " + string.Join(" ", kw) + " ").Contains(" " + string.Join(" ", run) + " ")) continue;
                    var text = string.Join(" ", run);
                    var ok = len >= 2 ? text.Length >= 5 && run.Any(w => !Stop.Contains(w) && !VendorGeneric.Contains(w))
                        : run[0].Length >= 4 && !Stop.Contains(run[0]) && !VendorGeneric.Contains(run[0]);
                    if (ok) best = Math.Max(best, len * 10 + text.Length);
                    break;
                }
            return best;
        }
        var vendorScores = scope.SelectMany(e => e.VendorNames).Distinct()
            .Select(v => (Name: v, Score: VendorScore(Normalize(v)))).Where(v => v.Score > 0).OrderByDescending(v => v.Score).ToList();
        if (vendorScores.Count > 0)
        {
            var top = vendorScores.Where(v => v.Score == vendorScores[0].Score).Take(3).ToList();
            var vgroups = top.Select(v => Group(v.Name, scope.Where(e => e.VendorNames.Contains(v.Name)))).ToList();
            return new LedgerAnswer(string.Join("\n", vgroups.Select(g => Line(g))) + "." + scopeNote, vgroups, suggestions);
        }

        var source = project.FundingSources.Select(f => (f.Name, Key: Normalize(f.Name))).Where(f => f.Key.Length >= 3 && q.Contains(f.Key)).FirstOrDefault();
        if (source.Name != null)
        {
            var fs = project.FundingSources.First(f => f.Name == source.Name);
            var rows = recorded.Where(e => !e.IsIncome && e.FundingSource == source.Name).ToList();
            var g = Group($"Chi từ {source.Name}", rows, false);
            return new LedgerAnswer($"{source.Name} tài trợ {M(fs.Amount)}; đã sử dụng {M(g.Total)} qua {g.Count} khoản, còn {M(fs.Amount - g.Total)}.{scopeNote}", new[] { g }, suggestions);
        }

        // Nhãn điều chỉnh (1w29 đợt 3), sau các thực thể có tên (số HĐ, người bán, nguồn, hạng mục). key = nhãn bỏ số, %, dấu câu.
        // Khớp khi: câu hỏi chứa nguyên key (từ 3 ký tự), hoặc một đoạn ≥2 từ liên tiếp không phải từ dừng của câu hỏi nằm trong key,
        // hoặc một từ không phải từ dừng dài ≥5 ký tự của câu hỏi bằng một từ của key ("voucher").
        var qSeq = q.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        static string AdjHintLabel(Wigo.Models.InvoiceAdjustment a) => Regex.Replace(Regex.Replace(AdjLabel(a), @"\b\d+([.,]\d+)?\s*%", " "), @"\s+", " ").Trim();
        static string AdjKey(Wigo.Models.InvoiceAdjustment a) => Regex.Replace(Regex.Replace(Normalize(AdjLabel(a)), @"[0-9%]", " "), @"\s+", " ").Trim();
        // Số từ của đoạn khớp (0 = không khớp): nguyên key = số từ của key, đoạn 2 từ = 2, một từ dài = 1. Dùng để so với hạng mục (khớp dài hơn thắng).
        int AdjWords(Wigo.Models.InvoiceAdjustment a)
        {
            var key = AdjKey(a);
            if (key.Length < 3) return 0;
            if (q.Contains(key)) return key.Split(' ').Length;
            var kw = key.Split(' ');
            var words = 0;
            for (var i = 0; i < qSeq.Length; i++)
            {
                if (qSeq[i].Length >= 5 && !Stop.Contains(qSeq[i]) && kw.Contains(qSeq[i])) words = Math.Max(words, 1);
                if (i + 1 < qSeq.Length && !Stop.Contains(qSeq[i]) && !Stop.Contains(qSeq[i + 1]) && (" " + key + " ").Contains(" " + qSeq[i] + " " + qSeq[i + 1] + " ")) words = Math.Max(words, 2);
            }
            return words;
        }
        bool AdjMatches(Wigo.Models.InvoiceAdjustment a) => AdjWords(a) > 0;
        var categoryNames = scope.Select(e => e.Category).Concat(project.Categories.Select(c => c.Name)).Where(c => !string.IsNullOrWhiteSpace(c)).Distinct().ToList();
        var matched = categoryNames
            .Select(c => (Name: c, Score: Score(q, c)))
            .Where(x => x.Score > 0).OrderByDescending(x => x.Score).ToList();
        var catOk = matched.Count > 0;
        // Số từ của khớp hạng mục tốt nhất (nguyên tên = số từ của tên, khớp từng từ = số từ khớp).
        var bestCat = catOk ? matched.Where(x => x.Score == matched[0].Score).OrderByDescending(x => x.Score >= 100 ? Normalize(x.Name).Split(' ').Length : x.Score).First() : default;
        var catWords = !catOk ? 0 : bestCat.Score >= 100 ? Normalize(bestCat.Name).Split(' ').Length : bestCat.Score;
        var adjHits = scope.Where(e => e.EffectiveInvoices.Any(i => i.Adjustments.Any(AdjMatches))).ToList();
        var adjOk = adjHits.Count > 0;
        var adjBest = adjOk ? adjHits.SelectMany(e => e.EffectiveInvoices).SelectMany(i => i.Adjustments).Where(AdjMatches).OrderByDescending(AdjWords).First() : null;
        var adjWords = adjOk ? AdjWords(adjBest!) : 0;
        // Gợi ý trỏ sang kết quả còn lại: đặt lên đầu, giữ các gợi ý mặc định phía sau.
        IReadOnlyList<string> WithHint(string hint) => new[] { hint }.Concat(suggestions).ToList();
        // Khớp dài hơn (nhiều từ hơn) thắng; bằng nhau thì hạng mục thắng. Câu hỏi có "điều chỉnh" thì ưu tiên khoản điều chỉnh.
        var preferAdj = adjOk && (Has("dieu chinh") || q.Contains("dieu chinh"));
        if (catOk && !preferAdj && (!adjOk || catWords >= adjWords))
        {
            var best = matched[0].Score;
            var groups = matched.Where(x => x.Score == best).Select(x => Group(x.Name, scope.Where(e => e.Category == x.Name))).ToList();
            var lines = groups.Select(g =>
            {
                var cat = project.Categories.FirstOrDefault(c => c.Name == g.Label);
                return cat == null || g.IsIncome ? Line(g) : $"{Line(g)} (ngân sách {M(cat.Total)}, còn {M(Math.Max(0, cat.Total - g.Items.Where(i => i.StatusLabel == WigoUi.StatusLabel(ExpenseStatus.Recorded)).Sum(i => i.Amount)))})";
            });
            return new LedgerAnswer(string.Join("\n", lines) + "." + scopeNote, groups, adjOk ? WithHint("điều chỉnh " + AdjHintLabel(adjBest!)) : suggestions);
        }

        if (adjOk)
        {
            var g = Group($"Khớp điều chỉnh “{question!.Trim()}”", adjHits);
            string Fmt(Wigo.Models.InvoiceAdjustment a) => $"{AdjLabel(a)} {(a.Amount < 0 ? "−" : "+")}{M(Math.Abs(a.Amount))}";
            var withLines = g.Items.Select(it =>
            {
                var e = adjHits.First(x => x.Id == it.Id);
                var extra = e.EffectiveInvoices.SelectMany(i => i.Adjustments).Where(AdjMatches).Select(a => "Điều chỉnh: " + Fmt(a));
                return it with { Invoices = (it.Invoices ?? Array.Empty<string>()).Concat(extra).ToList() };
            }).ToList();
            g = g with { Items = withLines };
            var matchedAdj = adjHits.SelectMany(e => e.EffectiveInvoices).SelectMany(i => i.Adjustments).Where(AdjMatches).Take(3).Select(Fmt);
            return new LedgerAnswer($"{Line(g)}, có khoản điều chỉnh khớp: {string.Join("; ", matchedAdj)}.{scopeNote}", new[] { g }, catOk ? WithHint("hạng mục " + bestCat.Name) : suggestions);
        }

        // ---------- transaction titles / item names ("bánh trung thu", "poster") ----------
        var significant = q.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length >= 3 && !Stop.Contains(w)).Distinct().ToList();
        bool TextMatches(string text)
        {
            var words = text.Split(' ');
            return (q.Length >= 4 && text.Contains(q)) || (significant.Count >= 2 && significant.Count(w => words.Contains(w)) >= 2);
        }
        var titleHits = scope.Where(e => TextMatches(Normalize(e.Title + " " + string.Join(" ", e.Items.Select(i => i.Name))))).ToList();
        if (titleHits.Count > 0)
        {
            // Hóa đơn khớp riêng bằng tên món của chính nó; khớp ở tiêu đề giao dịch thì lấy cả giao dịch.
            var g = HitGroup($"Khớp “{question!.Trim()}”", titleHits.Select(e =>
            {
                if (e.EffectiveInvoices.Count == 0 || TextMatches(Normalize(e.Title))) return (e, (IReadOnlyList<WigoInvoice>)Array.Empty<WigoInvoice>());
                var inv = e.EffectiveInvoices.Where(i => TextMatches(Normalize(string.Join(" ", i.Items.Select(x => x.Name))))).ToList();
                return (e, (IReadOnlyList<WigoInvoice>)inv);
            }));
            return new LedgerAnswer($"{Line(g)}.{scopeNote}", new[] { g }, suggestions);
        }

        // ---------- intents over the whole ledger ----------
        if (Has("lon nhat", "cao nhat", "nhieu nhat", "dat nhat"))
        {
            var top = scope.Where(e => wantsIncome && !wantsCost ? e.IsIncome : !e.IsIncome).OrderByDescending(e => e.Amount).Take(5).ToList();
            var g = new LedgerGroup(wantsIncome && !wantsCost ? "Khoản thu lớn nhất" : "Khoản chi lớn nhất", top.Sum(e => e.Amount), top.Count, wantsIncome && !wantsCost, top.Select(Item).ToList());
            var text = top.Count == 0 ? "Chưa có giao dịch phù hợp." : $"Lớn nhất là {top[0].Code} “{top[0].Title}”: {M(top[0].Amount)}.{scopeNote}";
            return new LedgerAnswer(text, top.Count == 0 ? Array.Empty<LedgerGroup>() : new[] { g }, suggestions);
        }

        if (Has("gan day", "moi nhat", "vua nop", "vua roi"))
        {
            var latest = scope.OrderByDescending(e => e.SubmittedAt).Take(5).ToList();
            return new LedgerAnswer($"{latest.Count} giao dịch gần nhất.{scopeNote}", latest.Count == 0 ? Array.Empty<LedgerGroup>() : new[] { Group("Gần nhất", latest) }, suggestions);
        }

        var spent = recorded.Where(e => !e.IsIncome).Sum(e => e.Amount);
        var incomeRecorded = recorded.Where(e => e.IsIncome).Sum(e => e.Amount);
        var sponsorTotal = project.FundingSources.Sum(f => f.Amount);

        if (Has("con lai", "so du", "ton quy", "con bao nhieu", "ngan sach"))
        {
            var groups = project.Categories.Select(c => Group(c.Name, recorded.Where(e => !e.IsIncome && e.Category == c.Name), false)).ToList();
            var lines = project.Categories.Select(c => $"• {c.Name}: còn {M(Math.Max(0, c.Total - c.Spent))} / {M(c.Total)}");
            var text = $"Tiền vào {M(project.Received)}, đã chi {M(project.Spent)}, còn {M(project.Received - project.Spent)}." + (project.Categories.Count > 0 ? "\n" + string.Join("\n", lines) + "." : "") + scopeNote;
            return new LedgerAnswer(text, groups.Where(g => g.Count > 0).ToList(), suggestions);
        }

        if (wantsIncome && !wantsCost)
        {
            var incomeRows = scope.Where(e => e.IsIncome).ToList();
            var groups = incomeRows.GroupBy(e => e.Category).Select(g => Group(g.Key, g, true)).OrderByDescending(g => g.Total).ToList();
            var sponsors = string.Join(", ", project.FundingSources.Select(f => $"{f.Name} {M(f.Amount)}"));
            var text = $"Tài trợ đã nhận {M(sponsorTotal)}" + (sponsors.Length > 0 ? $" ({sponsors})" : "") +
                       (groups.Count > 0 ? $"; thu thêm {M(incomeRecorded)}:\n" + string.Join("\n", groups.Select(g => "• " + Line(g))) + "." : ".") + scopeNote;
            return new LedgerAnswer(text, groups, suggestions);
        }

        // default: chi theo hạng mục
        var byCategory = scope.Where(e => !e.IsIncome).GroupBy(e => e.Category)
            .Select(g => Group(g.Key, g, false)).OrderByDescending(g => g.Total).ToList();
        if (byCategory.Count == 0)
            return new LedgerAnswer($"Chưa có khoản chi nào khớp với “{question}”.{scopeNote}", Array.Empty<LedgerGroup>(), suggestions);
        var header = wantsCost || Has("hang muc", "tung") ? "Chi theo hạng mục:" : $"Không thấy hạng mục hay nhà cung cấp khớp với “{question}”. Đây là chi theo hạng mục:";
        return new LedgerAnswer(header + "\n" + string.Join("\n", byCategory.Select(g => "• " + Line(g))) + "." + scopeNote, byCategory, suggestions);
    }

    private static IReadOnlyList<LedgerEvidence> Evidence(WigoExpense e, LedgerLinks links)
    {
        var count = Math.Max(e.EvidenceUrls.Count, e.Evidence.Count);
        var list = new List<LedgerEvidence>();
        for (var i = 0; i < count; i++)
        {
            var kind = e.Evidence.ElementAtOrDefault(i) ?? e.Evidence.LastOrDefault() ?? "invoice";
            var raw = e.EvidenceUrls.ElementAtOrDefault(i);
            var isPdf = (raw ?? "").EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) || kind == "invoice_pdf";
            var label = kind switch { "transfer" => "Ảnh chuyển khoản", "ecommerce" => "Đơn hàng trực tuyến", "invoice_pdf" => "Hóa đơn điện tử", _ => "Hóa đơn / biên nhận" };
            list.Add(new LedgerEvidence(raw == null ? string.Empty : links.Evidence(e, i), kind, label, isPdf));
        }
        return list;
    }

    /// <summary>How well a category name matches the question (number of significant words found).</summary>
    private static int Score(string q, string category)
    {
        var key = Normalize(category);
        if (key.Length >= 3 && q.Contains(key)) return 100;
        var qWords = new HashSet<string>(q.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        var score = 0;
        foreach (var w in key.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            if (w.Length >= 3 && !Stop.Contains(w) && qWords.Contains(w)) score++;
        return score;
    }

    /// <summary>Lower case, no diacritics, đ→d, punctuation → spaces.</summary>
    public static string Normalize(string text)
    {
        var d = text.ToLowerInvariant().Replace('đ', 'd').Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(d.Length);
        foreach (var ch in d)
        {
            var cat = CharUnicodeInfo.GetUnicodeCategory(ch);
            if (cat == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(char.IsLetterOrDigit(ch) ? ch : ' ');
        }
        return Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
    }
}
