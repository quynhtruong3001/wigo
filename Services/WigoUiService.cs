using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Wigo.Data;
using Wigo.Helpers;
using Wigo.Models;
using Wigo.Models.Enums;
using Wigo.Services.Rules;
using Wigo.ViewModels;

namespace Wigo.Services;

/// <summary>
/// Data for the screens ported from the tranbaoanh app. Totals follow lib/demo-selectors.ts:
///   spent    = recorded expenses (khoản chi)
///   received = funding sources + recorded income (khoản thu)
///   pending  = Pending + NeedsMore, recorded = Recorded
/// </summary>
public interface IWigoUiService
{
    Task<WigoOrganizationVm> GetOrganizationAsync(HashSet<int>? visible = null);
    Task<WigoProjectPageVm?> GetProjectPageAsync(int projectId);
    Task<WigoProject?> GetProjectAsync(int projectId);
    Task<WigoExpensePageVm?> GetExpenseAsync(int expenseId);
    Task<WigoExpense?> GetExpenseByTokenAsync(string token);
    Task<int?> DefaultProjectIdAsync();
    /// <summary>Dự án đang nhận chứng từ (chưa lưu trữ, đã mở nhận) trong tập được phép (null = tất cả).</summary>
    Task<List<WigoSubmitProject>> GetSubmittableProjectsAsync(HashSet<int>? allowedProjectIds);
    Task<int> CreateProjectAsync(WigoCreateProjectInput input, string? userId);
    Task<bool> UpdateProjectAsync(WigoEditProjectInput input);
    Task<bool> DeleteProjectAsync(int projectId);
    Task<bool> SetPublicAsync(int projectId, bool enabled);
    Task<bool> SetListedOnOrgPageAsync(int projectId, bool listed);
    /// <summary>Tạo lại mã link công khai; link cũ ngừng hoạt động. Trả mã mới, null nếu không tìm thấy dự án.</summary>
    Task<string?> RegeneratePublicTokenAsync(int projectId);
    /// <summary>Đặt các phần được hiện trên cổng; phần còn lại bị ẩn.</summary>
    Task<bool> SetPortalSectionsAsync(int projectId, IEnumerable<string>? shownKeys);
    /// <summary>Tìm dự án theo mã link công khai (không kiểm tra PublicEnabled).</summary>
    Task<int?> ProjectIdByPublicTokenAsync(string? token);
    /// <summary>Bật/tắt hiển thị một khoản đã ghi sổ trên cổng minh bạch.</summary>
    Task<bool> SetExpensePublicAsync(int expenseId, bool isPublic);
    Task<bool> SetSubmissionsOpenAsync(int projectId, bool open);
    Task<bool> AddCategoryAsync(int projectId, string name, decimal total, string? color);
    Task<bool> AddFundingSourceAsync(int projectId, string name, decimal amount);
    /// <summary>Đổi tên nguồn tài trợ; khoản chi lưu TÊN nguồn nên đổi theo trong cùng lần lưu. Error khác null khi bị từ chối.</summary>
    Task<(bool Ok, string? Error)> RenameFundingSourceAsync(int projectId, int sourceId, string name);
    Task<WigoExpense?> DecideAsync(int expenseId, string decision, string? note);
    /// <summary>guest != null: nộp của người ngoài qua link ngắn hạn (1w1 đợt E): userId = null, giới hạn của link được kiểm trước khi lưu file.</summary>
    Task<(bool Success, string? Error, int ExpenseId)> SubmitAsync(WigoSubmitInput input, string? userId, GuestSubmitContext? guest = null);
    /// <summary>Bổ sung chứng từ: chỉ khi giao dịch đang ở "cần bổ sung". kinds[i] = invoice | transfer cho files[i] (mặc định hóa đơn).</summary>
    Task<(bool Ok, string Message)> ResubmitAsync(int expenseId, List<IFormFile>? files, List<string>? kinds = null);
    Task<bool> IsNeedsMoreAsync(int expenseId);
    Task<WigoMemberBillsVm> GetMemberBillsAsync(string? userId, string? memberName, int? projectId, IReadOnlyCollection<string>? tokens = null);
    /// <summary>isManager = người có quyền duyệt (CanApprove) trên dự án của giao dịch hoặc Admin; không còn đặc quyền toàn cục cho mọi FinanceLead.</summary>
    Task<bool> CanResubmitAsync(int expenseId, string? userId, bool isManager, IReadOnlyCollection<string> tokens);
    Task<WigoPublicOrganizationVm> GetPublicOrganizationAsync(string? year, string? source);

    // ---- traceability, alerts, branding ----
    Task<List<WigoNotification>> GetNotificationsAsync(HashSet<int>? projectIds, int take = 20);
    Task MarkNotificationsReadAsync(HashSet<int>? projectIds, long? id = null);
    Task<WigoBranding> GetBrandingAsync();
    Task SaveBrandingAsync(WigoBranding input, IFormFile? logo, IFormFile? stamp);
    Task<WigoSponsorReportVm?> GetSponsorReportAsync(int projectId, int sourceId, bool? watermark);
    Task LogAsync(int? projectId, int? expenseId, string action, string? detail);
    /// <summary>Chạy luật cảnh báo trên một giao dịch đã lưu: ghi cờ rủi ro (<c>Expense.Risk</c>) và tạo thông báo cho người duyệt. Dùng sau khi nộp và khi seed dữ liệu demo (1w36).</summary>
    Task CheckAndNotifyAsync(int expenseId, string kind);
    /// <summary>Tên và mã tài khoản của người đang thao tác (theo phiên đăng nhập hiện tại).</summary>
    Task<(string Name, string? UserId)> GetActorInfoAsync();
    Task<List<WigoAuditEntry>> GetHistoryAsync(int projectId, int take = 50);
}

public class WigoUiService : IWigoUiService
{
    private readonly WigoDbContext _ctx;
    private readonly IWebHostEnvironment _env;
    private readonly IHttpContextAccessor _http;
    private readonly IExpenseDraftService _drafts;
    private readonly ICachedOcrService _ocrCache;
    private readonly IDocumentCheckService _docCheck;

    public WigoUiService(WigoDbContext ctx, IWebHostEnvironment env, IHttpContextAccessor http, IExpenseDraftService drafts, ICachedOcrService ocrCache, IDocumentCheckService docCheck)
    {
        _ocrCache = ocrCache;
        _docCheck = docCheck;
        _ctx = ctx;
        _env = env;
        _http = http;
        _drafts = drafts;
    }

    // ------------------------------------------------------------------ audit trail ("Lịch sử thao tác")

    private record Actor(string Name, string? UserId, string Role, string? Ip);

    private async Task<Actor> CurrentActorAsync(string? fallbackName = null, string anonymousRole = "member")
    {
        var http = _http.HttpContext;
        var ip = http?.Connection.RemoteIpAddress?.ToString();
        var user = http?.User;
        var id = user?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        if (id == null) return new Actor(string.IsNullOrWhiteSpace(fallbackName) ? "Thành viên dự án" : fallbackName.Trim(), null, anonymousRole, ip);
        var name = await _ctx.Users.AsNoTracking().Where(u => u.Id == id).Select(u => u.FullName ?? u.Email).FirstOrDefaultAsync();
        var role = user!.IsInRole("FinanceLead") || user.IsInRole("Admin") ? "lead" : anonymousRole;
        return new Actor(name ?? user.Identity?.Name ?? fallbackName ?? "Người dùng", id, role, ip);
    }

    private void AddLog(Actor actor, string action, int? projectId, int? expenseId, string? detail) =>
        _ctx.AuditLogs.Add(new AuditLog
        {
            ProjectId = projectId, ExpenseId = expenseId, Action = action, ActorName = actor.Name, ActorUserId = actor.UserId,
            ActorRole = actor.Role, Detail = detail?.Length > 1000 ? detail[..1000] : detail, IpAddress = actor.Ip, CreatedAt = DateTime.UtcNow,
        });

    public async Task LogAsync(int? projectId, int? expenseId, string action, string? detail)
    {
        AddLog(await CurrentActorAsync(), action, projectId, expenseId, detail);
        await _ctx.SaveChangesAsync();
    }

    public async Task<(string Name, string? UserId)> GetActorInfoAsync()
    {
        var actor = await CurrentActorAsync();
        return (actor.Name, actor.UserId);
    }

    private static WigoAuditEntry MapLog(AuditLog a) => new()
    {
        Action = a.Action, ActorName = a.ActorName ?? "—", ActorRole = a.ActorRole, Detail = a.Detail, At = ToLocal(a.CreatedAt), ExpenseId = a.ExpenseId,
    };

    public async Task<List<WigoAuditEntry>> GetHistoryAsync(int projectId, int take = 50) =>
        (await _ctx.AuditLogs.AsNoTracking().Where(a => a.ProjectId == projectId).OrderByDescending(a => a.CreatedAt).Take(take).ToListAsync())
        .Select(MapLog).ToList();

    /// <summary>
    /// Nhật ký truy vết of one transaction. Rows created before the audit log existed get their
    /// submit / review steps rebuilt from the expense itself.
    /// </summary>
    private async Task<List<WigoAuditEntry>> TrailAsync(Expense e, WigoExpense row)
    {
        var logs = (await _ctx.AuditLogs.AsNoTracking().Where(a => a.ExpenseId == e.Id).OrderBy(a => a.CreatedAt).ToListAsync()).Select(MapLog).ToList();
        if (!logs.Any(l => l.Action == "submitted"))
            logs.Insert(0, new WigoAuditEntry { Action = "submitted", ActorName = row.Submitter, ActorRole = "member", At = row.SubmittedAt, ExpenseId = e.Id, Detail = $"{(row.IsIncome ? "+" : "−")}{WigoUi.Money(row.Amount)} · {row.Category}" });
        if (e.ReviewedAt.HasValue && !logs.Any(l => l.Action is "approved" or "rejected" or "needs_more"))
            logs.Add(new WigoAuditEntry { Action = e.Status switch { ExpenseStatus.Recorded => "approved", ExpenseStatus.Rejected => "rejected", _ => "needs_more" }, ActorName = e.ReviewedByName ?? "Người phụ trách", ActorRole = "lead", At = ToLocal(e.ReviewedAt.Value), ExpenseId = e.Id, Detail = e.ReviewNote });
        return logs.OrderBy(l => l.At).ToList();
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>CreatedDate values are stored in UTC.</summary>
    public static DateTime ToLocal(DateTime utc) => WigoUi.ToLocal(utc);

    public static DateTime NowLocal() => WigoUi.NowLocal();

    private static string StatusKey(Project p) =>
        p.IsArchived || p.Status == ProjectStatus.Closed ? "archived" : p.Status == ProjectStatus.Preparing ? "preparing" : "active";

    private static List<WigoExpenseItem> ParseItems(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new();
        try
        {
            using var doc = JsonDocument.Parse(json);
            var list = new List<WigoExpenseItem>();
            foreach (var el in doc.RootElement.EnumerateArray())
            {
                var name = el.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                var qty = el.TryGetProperty("quantity", out var q) && q.TryGetInt32(out var qi) ? qi : 1;
                var price = el.TryGetProperty("unitPrice", out var u) && u.TryGetDecimal(out var ud) ? ud : 0;
                // 1w29: giảm giá riêng của món, % VAT và thành tiền in trên hóa đơn (đều tùy chọn; JSON cũ không có thì để null).
                List<InvoiceItemDiscount>? discounts = null;
                if (el.TryGetProperty("discounts", out var ds) && ds.ValueKind == JsonValueKind.Array)
                {
                    discounts = new();
                    foreach (var d in ds.EnumerateArray())
                        if (d.ValueKind == JsonValueKind.Object && d.TryGetProperty("amount", out var da) && da.TryGetDecimal(out var damt))
                            discounts.Add(new InvoiceItemDiscount(d.TryGetProperty("label", out var dl) && dl.ValueKind == JsonValueKind.String ? dl.GetString() : null, damt));
                    if (discounts.Count == 0) discounts = null;
                }
                decimal? vat = el.TryGetProperty("vatRate", out var vr) && vr.ValueKind == JsonValueKind.Number && vr.TryGetDecimal(out var vrd) ? vrd : null;
                decimal? lineTotal = el.TryGetProperty("lineTotal", out var lt) && lt.ValueKind == JsonValueKind.Number && lt.TryGetDecimal(out var ltd) ? ltd : null;
                if (!string.IsNullOrWhiteSpace(name)) list.Add(new WigoExpenseItem(name, qty, price, discounts, vat, lineTotal));
            }
            return list;
        }
        catch (JsonException) { return new(); }
    }

    private static List<string> EvidenceKinds(Expense e)
    {
        var kinds = (e.EvidenceKinds ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().ToList();
        if (kinds.Count == 0)
        {
            var url = (e.ReceiptUrl ?? "").ToLowerInvariant();
            kinds.Add(url.EndsWith(".pdf") ? "invoice_pdf" : (e.DocumentType ?? "").Contains("chuyển", StringComparison.OrdinalIgnoreCase) ? "transfer" : "invoice");
        }
        return kinds;
    }

    public static WigoExpense MapExpense(Expense e, string projectName)
    {
        var urls = (e.EvidenceUrls ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (urls.Count == 0 && !string.IsNullOrWhiteSpace(e.ReceiptUrl)) urls.Add(e.ReceiptUrl);
        var submitted = ToLocal(e.CreatedDate);
        // 1w23 đợt 3: có hàng hóa đơn thì mọi số liệu hóa đơn lấy từ đó; các cột hóa đơn cũ trên Expense chỉ dùng cho giao dịch chưa có hóa đơn nào.
        var invoices = (e.Invoices ?? new List<ExpenseInvoice>()).OrderBy(i => i.SortOrder).Select(i => new WigoInvoice
        {
            Id = i.Id, FileUrl = i.FileUrl, FileName = i.FileName, Vendor = i.Vendor, TaxCode = i.TaxCode,
            InvoiceSymbol = i.InvoiceSymbol, InvoiceNumber = i.InvoiceNumber, InvoiceDate = i.InvoiceDate,
            Items = ParseItems(i.ItemsJson), Subtotal = i.Subtotal, Amount = i.Amount, Ocr = OcrComparison.Parse(i.OcrData),
            // 1w29: AdjustmentsJson là nguồn sự thật (cột giảm giá cũ đã bỏ ở migration DropInvoiceDiscountColumns).
            Adjustments = InvoiceMath.ParseAdjustments(i.AdjustmentsJson),
            AmountEditReason = i.AmountEditReason,
        }).ToList();
        var hasInvoices = invoices.Count > 0;
        static string? Join(IEnumerable<string?> values)
        {
            var list = values.Select(v => v?.Trim()).Where(v => !string.IsNullOrWhiteSpace(v)).Distinct().ToList();
            return list.Count == 0 ? null : string.Join(", ", list);
        }
        var vendor = hasInvoices ? Join(invoices.Select(i => i.Vendor)) : e.Vendor;
        var invoiceNumber = hasInvoices ? Join(invoices.Select(i => i.InvoiceNumber)) : e.InvoiceNumber;
        return new WigoExpense
        {
            Id = e.Id,
            ProjectId = e.ProjectId,
            ProjectName = projectName,
            Title = string.IsNullOrWhiteSpace(e.Description) ? "Giao dịch" : e.Description!,
            Submitter = e.SubmitterName ?? e.CreatedByUser?.FullName ?? "Thành viên dự án",
            CreatedByUserId = e.CreatedByUserId,
            SubmitLinkId = e.SubmitLinkId,
            Payer = e.PayerName ?? e.SubmitterName ?? "—",
            Activity = e.Activity,
            Amount = Math.Abs(e.Amount),
            IsIncome = e.Amount > 0,
            TransactionDate = e.DateTo ?? e.TransactionDate ?? submitted,
            DateFrom = e.DateFrom,
            DateTo = e.DateTo,
            Invoices = invoices,
            Transfers = (e.Transfers ?? new List<ExpenseTransfer>()).OrderBy(t => t.SortOrder).Select(t => new WigoTransfer
            {
                Id = t.Id, FileUrl = t.FileUrl, FileSha256 = t.FileSha256, FileName = t.FileName, Amount = t.Amount, TransferDate = t.TransferDate,
                SenderName = t.SenderName, SenderAccount = t.SenderAccount, SenderBank = t.SenderBank,
                ReceiverName = t.ReceiverName, ReceiverAccount = t.ReceiverAccount, ReceiverBank = t.ReceiverBank,
                DocKind = t.DocKind, DocOther = t.DocOther, DocEvidence = t.DocEvidence, DocSuspicious = t.DocSuspicious,
            }).ToList(),
            SubmittedAt = submitted,
            Category = e.Category ?? (e.Amount > 0 ? "Khoản thu" : "Chưa phân hạng mục"),
            FundingSource = e.FundingSourceName ?? "—",
            Vendor = vendor ?? "—",
            InvoiceNumber = invoiceNumber ?? "—",
            Status = e.Status,
            IsPublic = e.IsPublic,
            Evidence = e.NoEvidence && urls.Count == 0 ? new List<string>() : EvidenceKinds(e),
            EvidenceUrls = urls,
            NoEvidence = e.NoEvidence && urls.Count == 0,
            NoEvidenceReason = e.NoEvidenceReason,
            Recipient = !string.IsNullOrWhiteSpace(e.RecipientName) ? e.RecipientName! : e.Amount > 0 ? "Quỹ dự án" : (vendor ?? "—"),
            RecipientNameRaw = string.IsNullOrWhiteSpace(e.RecipientName) ? null : e.RecipientName,
            RefundAccountName = string.IsNullOrWhiteSpace(e.RefundAccountName) ? null : e.RefundAccountName,
            ReviewedBy = e.ReviewedByName,
            ReviewedAt = e.ReviewedAt.HasValue ? ToLocal(e.ReviewedAt.Value) : null,
            Items = hasInvoices ? invoices.SelectMany(i => i.Items).ToList() : ParseItems(e.ItemsJson),
            Subtotal = hasInvoices ? null : e.Subtotal,
            DiscountAmount = hasInvoices ? null : e.DiscountAmount,
            DiscountNote = hasInvoices ? null : e.DiscountNote,
            Note = e.ReviewNote,
            Risk = string.IsNullOrWhiteSpace(e.Risk) ? "none" : e.Risk!,
            Ocr = hasInvoices ? null : OcrComparison.Parse(e.OcrData),
        };
    }

    private static WigoProject MapProject(Project p)
    {
        var recorded = p.Expenses.Where(e => e.Status == ExpenseStatus.Recorded).ToList();
        var recordedCosts = recorded.Where(e => e.Amount < 0).ToList();
        var spent = recordedCosts.Sum(e => -e.Amount);
        var income = recorded.Where(e => e.Amount > 0).Sum(e => e.Amount);
        var funding = p.FundingSources.OrderBy(f => f.Id).Select(f => new WigoFundingSource
        {
            Id = f.Id,
            Name = f.Name,
            Amount = f.Amount,
            Spent = recordedCosts.Where(e => e.FundingSourceName == f.Name).Sum(e => -e.Amount)
        }).ToList();

        return new WigoProject
        {
            Id = p.Id,
            Name = p.Name,
            Organization = string.IsNullOrWhiteSpace(p.Organization) ? "Nhóm Nắng Ấm" : p.Organization,
            StartDate = p.StartDate,
            EndDate = p.EndDate,
            CreatedDate = ToLocal(p.CreatedDate),
            Budget = p.Budget,
            Received = funding.Sum(f => f.Amount) + income,
            Spent = spent,
            Status = StatusKey(p),
            RawStatus = p.Status,
            PublicEnabled = p.PublicEnabled,
            ListedOnOrgPage = p.ListedOnOrgPage,
            PublicToken = p.PublicToken,
            PortalHiddenSections = p.PortalHiddenSections,
            SubmissionsOpen = p.SubmissionsOpen && !p.IsArchived,
            PendingCount = p.Expenses.Count(e => e.Status == ExpenseStatus.Pending),
            NeedsMoreCount = p.Expenses.Count(e => e.Status == ExpenseStatus.NeedsMore),
            RecordedCount = recorded.Count,
            ArchivedAt = p.ArchivedAt,
            Location = p.Location,
            ImpactNote = p.ImpactNote,
            Impact = (p.ImpactItems ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Split('|')).Where(x => x.Length == 3).Select(x => new WigoImpact(x[0], x[1], x[2])).ToList(),
            Categories = p.Categories.OrderBy(c => c.SortOrder).ThenBy(c => c.Id).Select(c => new WigoCategory
            {
                Id = c.Id,
                Name = c.Name,
                Total = c.Total,
                Color = c.Color,
                Spent = recordedCosts.Where(e => e.Category == c.Name).Sum(e => -e.Amount)
            }).ToList(),
            FundingSources = funding,
            ApprovalThreshold = p.ApprovalThreshold,
        };
    }

    private IQueryable<Project> ProjectsQuery() => _ctx.Projects
        .Include(p => p.Categories)
        .Include(p => p.FundingSources)
        .Include(p => p.Expenses)
        .AsSplitQuery()
        .AsNoTracking();

    /// <summary>Như <see cref="ProjectsQuery"/> nhưng nạp luôn hóa đơn và ảnh chuyển khoản của từng giao dịch (luật cảnh báo, báo cáo, chatbot cần).</summary>
    private IQueryable<Project> ProjectsQueryWithInvoices() => _ctx.Projects
        .Include(p => p.Categories)
        .Include(p => p.FundingSources)
        .Include(p => p.Expenses).ThenInclude(e => e.Invoices)
        .Include(p => p.Expenses).ThenInclude(e => e.Transfers)
        .AsSplitQuery()
        .AsNoTracking();

    // ------------------------------------------------------------------ queries

    public async Task<WigoOrganizationVm> GetOrganizationAsync(HashSet<int>? visible = null)
    {
        var projects = await ProjectsQuery().Where(p => visible == null || visible.Contains(p.Id)).OrderBy(p => p.Id).ToListAsync();
        var mapped = projects.Select(MapProject).ToList();
        var unresolved = projects.SelectMany(p => p.Expenses)
            .Where(e => e.Status == ExpenseStatus.Pending || e.Status == ExpenseStatus.NeedsMore)
            .OrderBy(e => e.CreatedDate).ToList();
        var allExpenses = projects.SelectMany(p => p.Expenses).Where(e => e.Status != ExpenseStatus.Rejected).ToList();
        var complete = allExpenses.Count(e => e.Status != ExpenseStatus.NeedsMore);

        return new WigoOrganizationVm
        {
            Projects = mapped,
            Received = mapped.Sum(p => p.Received),
            Spent = mapped.Sum(p => p.Spent),
            Pending = mapped.Sum(p => p.UnresolvedCount),
            Recorded = mapped.Sum(p => p.RecordedCount),
            NeedsMore = mapped.Sum(p => p.NeedsMoreCount),
            FundingSourceCount = mapped.SelectMany(p => p.FundingSources).Select(f => f.Name).Distinct().Count(),
            ProjectsWithPending = mapped.Count(p => p.UnresolvedCount > 0),
            OldestPendingDays = unresolved.Count == 0 ? 0 : Math.Max(0, (int)(DateTime.UtcNow - unresolved[0].CreatedDate).TotalDays),
            FirstUnresolvedExpenseId = unresolved.FirstOrDefault()?.Id,
            EvidenceCompletePercent = allExpenses.Count == 0 ? 100 : (int)Math.Round(complete * 100.0 / allExpenses.Count),
            UpdatedAt = NowLocal(),
        };
    }

    public async Task<WigoProject?> GetProjectAsync(int projectId)
    {
        var p = await ProjectsQuery().FirstOrDefaultAsync(x => x.Id == projectId);
        return p == null ? null : MapProject(p);
    }

    /// <summary>
    /// Thành viên đang bị vô hiệu hóa trong dự án (userId → lý do). 1w1 đợt D: dùng để gắn nhãn "Người nộp đã bị vô hiệu hóa" lên giao dịch;
    /// chặn duyệt ở ExpensesController.Decide (IProjectAccessService.IsSubmitterDisabledAsync — 1w30 hoàn tiền dùng lại cùng quy tắc).
    /// </summary>
    private async Task<Dictionary<string, string>> DisabledMemberReasonsAsync(int projectId) =>
        await _ctx.ProjectMembers.AsNoTracking().Where(m => m.ProjectId == projectId && m.Status == ProjectMember.StatusDisabled && m.UserId != null)
            .ToDictionaryAsync(m => m.UserId!, m => m.DisabledReason ?? WigoMemberStatus.Other);

    public async Task<WigoProjectPageVm?> GetProjectPageAsync(int projectId)
    {
        var p = await ProjectsQueryWithInvoices().FirstOrDefaultAsync(x => x.Id == projectId);
        if (p == null) return null;
        var users = await _ctx.Users.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.FullName);
        var expenses = p.Expenses.OrderByDescending(e => e.CreatedDate).Select(e =>
        {
            var row = MapExpense(e, p.Name);
            if (e.SubmitterName == null && e.CreatedByUserId != null && users.TryGetValue(e.CreatedByUserId, out var fullName) && !string.IsNullOrWhiteSpace(fullName))
                row.Submitter = fullName!;
            return row;
        }).ToList();
        var linkLabels = await SubmitLinkLabelsAsync(projectId);
        if (linkLabels.Count > 0)
            foreach (var row in expenses.Where(x => x.SubmitLinkId != null && linkLabels.ContainsKey(x.SubmitLinkId.Value)))
                row.SubmitLinkLabel = linkLabels[row.SubmitLinkId!.Value];
        var disabled = await DisabledMemberReasonsAsync(projectId);
        if (disabled.Count > 0)
            foreach (var row in expenses.Where(x => x.CreatedByUserId != null && disabled.ContainsKey(x.CreatedByUserId)))
                row.SubmitterDisabledReason = disabled[row.CreatedByUserId!];
        var project = MapProject(p);
        foreach (var (id, f) in AnomalyRules.EvaluateAll(project, expenses))
            expenses.First(x => x.Id == id).Flags = f;
        return new WigoProjectPageVm
        {
            Project = project, Expenses = expenses, UpdatedAt = NowLocal(),
            History = await GetHistoryAsync(projectId, 30), Plan = WigoPlan.Current, Branding = await GetBrandingAsync(),
        };
    }

    public async Task<WigoExpensePageVm?> GetExpenseAsync(int expenseId)
    {
        var e = await _ctx.Expenses.Include(x => x.CreatedByUser).Include(x => x.Invoices).Include(x => x.Transfers)
            .AsSplitQuery().AsNoTracking().FirstOrDefaultAsync(x => x.Id == expenseId);
        if (e == null) return null;
        var project = await GetProjectAsync(e.ProjectId);
        if (project == null) return null;
        var row = MapExpense(e, project.Name);
        if (e.SubmitterName == null && !string.IsNullOrWhiteSpace(e.CreatedByUser?.FullName)) row.Submitter = e.CreatedByUser!.FullName!;
        if (e.CreatedByUserId != null && (await DisabledMemberReasonsAsync(e.ProjectId)).TryGetValue(e.CreatedByUserId, out var disabledReason))
            row.SubmitterDisabledReason = disabledReason;
        if (e.SubmitLinkId != null) row.SubmitLinkLabel = (await SubmitLinkLabelsAsync(e.ProjectId)).GetValueOrDefault(e.SubmitLinkId.Value);
        row.TrackingToken = await _ctx.TrackingTokens.Where(t => t.ExpenseId == e.Id).OrderByDescending(t => t.Id).Select(t => t.Token).FirstOrDefaultAsync();
        var all = (await _ctx.Expenses.AsNoTracking().Include(x => x.Invoices).Include(x => x.Transfers).AsSplitQuery().Where(x => x.ProjectId == e.ProjectId).ToListAsync()).Select(x => MapExpense(x, project.Name)).ToList();
        row.Flags = AnomalyRules.Evaluate(project, row, all);
        row.Trail = await TrailAsync(e, row);
        return new WigoExpensePageVm { Project = project, Expense = row };
    }

    private async Task<Dictionary<int, string>> SubmitLinkLabelsAsync(int projectId) =>
        await _ctx.ProjectSubmitLinks.AsNoTracking().Where(l => l.ProjectId == projectId).ToDictionaryAsync(l => l.Id, l => l.Label);

    public async Task<WigoExpense?> GetExpenseByTokenAsync(string token)
    {
        var t = await _ctx.TrackingTokens.AsNoTracking().FirstOrDefaultAsync(x => x.Token == token);
        if (t?.ExpenseId == null) return null;
        return (await GetExpenseAsync(t.ExpenseId.Value))?.Expense;
    }

    public async Task<int?> DefaultProjectIdAsync() =>
        await _ctx.Projects.Where(p => !p.IsArchived && p.Status == ProjectStatus.Active).OrderBy(p => p.Id).Select(p => (int?)p.Id).FirstOrDefaultAsync()
        ?? await _ctx.Projects.OrderBy(p => p.Id).Select(p => (int?)p.Id).FirstOrDefaultAsync();

    public async Task<List<WigoSubmitProject>> GetSubmittableProjectsAsync(HashSet<int>? allowedProjectIds) =>
        await _ctx.Projects.AsNoTracking()
            .Where(p => !p.IsArchived && p.SubmissionsOpen && (allowedProjectIds == null || allowedProjectIds.Contains(p.Id)))
            .OrderBy(p => p.Id).Select(p => new WigoSubmitProject(p.Id, p.Name)).ToListAsync();

    // ------------------------------------------------------------------ project commands

    public async Task<int> CreateProjectAsync(WigoCreateProjectInput input, string? userId)
    {
        var project = new Project
        {
            Name = string.IsNullOrWhiteSpace(input.Name) ? "Dự án chưa đặt tên" : input.Name.Trim(),
            Budget = Math.Max(0, input.Budget),
            StartDate = input.StartDate,
            EndDate = input.EndDate,
            Status = ProjectStatus.Preparing,
            PublicEnabled = false,
            PublicToken = PublicTokens.New(),
            SubmissionsOpen = false,
            CreatedDate = DateTime.UtcNow,
            CreatedByUserId = userId,
        };
        _ctx.Projects.Add(project);
        await _ctx.SaveChangesAsync();
        AddLog(await CurrentActorAsync(), "project_created", project.Id, null, $"{project.Name} · ngân sách {WigoUi.Money(project.Budget)}");
        await _ctx.SaveChangesAsync();
        return project.Id;
    }

    private static DateTime? ParseDate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var formats = new[] { "dd/MM/yyyy", "d/M/yyyy", "yyyy-MM-dd" };
        return DateTime.TryParseExact(value.Trim(), formats, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d) ? d : null;
    }

    public async Task<bool> UpdateProjectAsync(WigoEditProjectInput input)
    {
        var p = await _ctx.Projects.FindAsync(input.Id);
        if (p == null) return false;
        var before = $"{p.Name} · {p.StartDate:dd/MM/yyyy}–{p.EndDate:dd/MM/yyyy} · ngưỡng {WigoUi.Money(p.ApprovalThreshold)}";
        if (!string.IsNullOrWhiteSpace(input.Name)) p.Name = input.Name.Trim();
        p.StartDate = ParseDate(input.StartDate) ?? p.StartDate;
        p.EndDate = ParseDate(input.EndDate) ?? p.EndDate;
        var threshold = ParseMoney(input.ApprovalThreshold);
        if (threshold > 0) p.ApprovalThreshold = threshold;
        var after = $"{p.Name} · {p.StartDate:dd/MM/yyyy}–{p.EndDate:dd/MM/yyyy} · ngưỡng {WigoUi.Money(p.ApprovalThreshold)}";
        if (before != after) AddLog(await CurrentActorAsync(), "project_updated", p.Id, null, $"{before} → {after}");
        return await _ctx.SaveChangesAsync() >= 0;
    }

    public async Task<bool> DeleteProjectAsync(int projectId)
    {
        var p = await _ctx.Projects.FindAsync(projectId);
        if (p == null) return false;
        var tokens = await _ctx.TrackingTokens.Where(t => t.Expense != null && t.Expense.ProjectId == projectId).ToListAsync();
        _ctx.TrackingTokens.RemoveRange(tokens);
        var redactedUrls = (await _ctx.EvidenceRedactions.AsNoTracking().Where(r => r.Expense != null && r.Expense.ProjectId == projectId && r.RedactedUrls != null).Select(r => r.RedactedUrls!).ToListAsync())
            .SelectMany(s => s.Split('|', StringSplitOptions.RemoveEmptyEntries)).ToList();
        // 1w32: file minh chứng quyền lợi + chứng từ góp vốn của nhà tài trợ.
        var sponsorUrls = (await _ctx.SponsorBenefits.AsNoTracking().Where(b => b.ProjectId == projectId && b.ProofUrls != null).Select(b => b.ProofUrls!).ToListAsync())
            .Concat(await _ctx.SponsorContributions.AsNoTracking().Where(c => c.ProjectId == projectId && c.ProofUrls != null).Select(c => c.ProofUrls!).ToListAsync())
            .SelectMany(s => s.Split('|', StringSplitOptions.RemoveEmptyEntries)).ToList();
        redactedUrls.AddRange(sponsorUrls);
        // 1w34: chứng từ hoàn tiền và ảnh QR tài khoản của các giao dịch trong dự án.
        redactedUrls.AddRange((await _ctx.ExpenseRefunds.AsNoTracking().Where(r => r.Expense.ProjectId == projectId).Select(r => r.ProofUrl).ToListAsync())
            .Where(u => !string.IsNullOrEmpty(u)));
        redactedUrls.AddRange((await _ctx.Expenses.AsNoTracking().Where(e => e.ProjectId == projectId && e.RefundQrUrl != null).Select(e => e.RefundQrUrl!).ToListAsync()));
        // C3: file chứng từ gốc của các giao dịch trong dự án; chỉ xóa file không còn hàng nào ở dự án khác dùng chung.
        var evidenceUrls = await UploadCleanup.EvidenceUrlsAsync(_ctx, e => e.ProjectId == projectId);
        // Thứ tự xóa: các bảng tham chiếu nguồn / giao dịch bằng NoAction phải biến mất trước khi nguồn và giao dịch bị cascade xóa.
        _ctx.SponsorQuestions.RemoveRange(_ctx.SponsorQuestions.Where(q => q.ProjectId == projectId));
        _ctx.SponsorBenefits.RemoveRange(_ctx.SponsorBenefits.Where(b => b.ProjectId == projectId));
        _ctx.SponsorContributions.RemoveRange(_ctx.SponsorContributions.Where(c => c.ProjectId == projectId));
        _ctx.SponsorSourceLinks.RemoveRange(_ctx.SponsorSourceLinks.Where(l => l.Member.ProjectId == projectId));
        _ctx.LeadNotifications.RemoveRange(_ctx.LeadNotifications.Where(n => n.ProjectId == projectId && n.TargetUserId != null));
        // Xóa riêng trước (cùng giao dịch): nếu để chung một SaveChanges, EF có thể xóa dự án trước và cascade đã xóa mất dòng liên kết → lỗi concurrency.
        await using var tx = await _ctx.Database.BeginTransactionAsync();
        await _ctx.SaveChangesAsync();
        _ctx.Projects.Remove(p); // categories, funding sources and expenses cascade
        var deleted = await _ctx.SaveChangesAsync() > 0;
        await tx.CommitAsync();
        if (deleted)
        {
            UploadedFiles.DeleteUrls(_env.WebRootPath, redactedUrls);
            await UploadCleanup.DeleteUnreferencedAsync(_ctx, _env.WebRootPath, evidenceUrls);
        }
        return deleted;
    }

    public async Task<bool> SetPublicAsync(int projectId, bool enabled)
    {
        var p = await _ctx.Projects.FindAsync(projectId);
        if (p == null) return false;
        p.PublicEnabled = enabled;
        if (enabled && string.IsNullOrEmpty(p.PublicToken)) p.PublicToken = PublicTokens.New();
        AddLog(await CurrentActorAsync(), enabled ? "public_on" : "public_off", p.Id, null, null);
        await _ctx.SaveChangesAsync();
        return true;
    }

    public async Task<bool> SetListedOnOrgPageAsync(int projectId, bool listed)
    {
        var p = await _ctx.Projects.FindAsync(projectId);
        if (p == null) return false;
        p.ListedOnOrgPage = listed;
        AddLog(await CurrentActorAsync(), listed ? "org_listed_on" : "org_listed_off", p.Id, null, null);
        await _ctx.SaveChangesAsync();
        return true;
    }

    public async Task<string?> RegeneratePublicTokenAsync(int projectId)
    {
        var p = await _ctx.Projects.FindAsync(projectId);
        if (p == null) return null;
        p.PublicToken = PublicTokens.New();
        AddLog(await CurrentActorAsync(), "portal_link_regenerated", p.Id, null, null);
        await _ctx.SaveChangesAsync();
        return p.PublicToken;
    }

    public async Task<bool> SetPortalSectionsAsync(int projectId, IEnumerable<string>? shownKeys)
    {
        var p = await _ctx.Projects.FindAsync(projectId);
        if (p == null) return false;
        p.PortalHiddenSections = PortalSections.FromShown(shownKeys);
        AddLog(await CurrentActorAsync(), "portal_sections", p.Id, null, p.PortalHiddenSections ?? "hiện tất cả");
        await _ctx.SaveChangesAsync();
        return true;
    }

    public async Task<int?> ProjectIdByPublicTokenAsync(string? token)
    {
        if (!PublicTokens.LooksValid(token)) return null;
        return await _ctx.Projects.AsNoTracking().Where(p => p.PublicToken == token)
            .Select(p => (int?)p.Id).FirstOrDefaultAsync();
    }

    public async Task<bool> SetExpensePublicAsync(int expenseId, bool isPublic)
    {
        var e = await _ctx.Expenses.FirstOrDefaultAsync(x => x.Id == expenseId);
        if (e == null || e.Status != ExpenseStatus.Recorded) return false;
        e.IsPublic = isPublic;
        AddLog(await CurrentActorAsync(), isPublic ? "expense_public" : "expense_hidden", e.ProjectId, e.Id, null);
        await _ctx.SaveChangesAsync();
        return true;
    }

    public async Task<bool> SetSubmissionsOpenAsync(int projectId, bool open)
    {
        var p = await _ctx.Projects.FindAsync(projectId);
        if (p == null) return false;
        p.SubmissionsOpen = open;
        AddLog(await CurrentActorAsync(), open ? "submissions_on" : "submissions_off", p.Id, null, null);
        await _ctx.SaveChangesAsync();
        return true;
    }

    public async Task<bool> AddCategoryAsync(int projectId, string name, decimal total, string? color)
    {
        if (string.IsNullOrWhiteSpace(name) || !await _ctx.Projects.AnyAsync(p => p.Id == projectId)) return false;
        var order = await _ctx.BudgetCategories.Where(c => c.ProjectId == projectId).CountAsync();
        var palette = new[] { "#5f31a8", "#f49e1b", "#8f6bc5", "#2f7d68", "#f18a73", "#315f92" };
        _ctx.BudgetCategories.Add(new BudgetCategory
        {
            ProjectId = projectId,
            Name = name.Trim(),
            Total = Math.Max(0, total),
            Color = string.IsNullOrWhiteSpace(color) ? palette[order % palette.Length] : color!,
            SortOrder = order,
        });
        AddLog(await CurrentActorAsync(), "category_added", projectId, null, $"{name.Trim()} · {WigoUi.Money(Math.Max(0, total))}");
        await _ctx.SaveChangesAsync();
        return true;
    }

    public async Task<bool> AddFundingSourceAsync(int projectId, string name, decimal amount)
    {
        if (string.IsNullOrWhiteSpace(name) || !await _ctx.Projects.AnyAsync(p => p.Id == projectId)) return false;
        if (await _ctx.FundingSources.AnyAsync(f => f.ProjectId == projectId && f.Name == name.Trim())) return false;
        _ctx.FundingSources.Add(new FundingSource { ProjectId = projectId, Name = name.Trim(), Amount = Math.Max(0, amount) });
        AddLog(await CurrentActorAsync(), "funding_added", projectId, null, $"{name.Trim()} · {WigoUi.Money(Math.Max(0, amount))}");
        await _ctx.SaveChangesAsync();
        return true;
    }

    public async Task<(bool Ok, string? Error)> RenameFundingSourceAsync(int projectId, int sourceId, string name)
    {
        name = (name ?? string.Empty).Trim();
        if (name.Length == 0) return (false, "Vui lòng nhập tên nguồn.");
        if (name.Length > 150) return (false, "Tên nguồn tối đa 150 ký tự.");
        var source = await _ctx.FundingSources.FirstOrDefaultAsync(f => f.Id == sourceId && f.ProjectId == projectId);
        if (source == null) return (false, "Không tìm thấy nguồn tài trợ.");
        var old = source.Name;
        if (old == name) return (true, null);
        if (await _ctx.FundingSources.AnyAsync(f => f.ProjectId == projectId && f.Id != sourceId && f.Name == name))
            return (false, "Dự án đã có nguồn tài trợ tên này.");
        // Khoản chi lưu TÊN nguồn (Expense.FundingSourceName), nên đổi theo trong cùng lần lưu để không mất liên kết.
        var expenses = await _ctx.Expenses.Where(e => e.ProjectId == projectId && e.FundingSourceName == old).ToListAsync();
        foreach (var e in expenses) e.FundingSourceName = name;
        source.Name = name;
        AddLog(await CurrentActorAsync(), "funding_renamed", projectId, null, $"{old} → {name} · cập nhật {expenses.Count} khoản chi");
        await _ctx.SaveChangesAsync();
        return (true, null);
    }

    // ------------------------------------------------------------------ expense commands

    public async Task<WigoExpense?> DecideAsync(int expenseId, string decision, string? note)
    {
        var e = await _ctx.Expenses.Include(x => x.Project).Include(x => x.Invoices).Include(x => x.Transfers).AsSplitQuery().FirstOrDefaultAsync(x => x.Id == expenseId);
        if (e == null) return null;
        var label = e.Amount > 0 ? "khoản thu" : "khoản chi";
        switch (decision)
        {
            case "approve":
                e.Status = ExpenseStatus.Recorded;
                e.IsPublic = true;
                e.ReviewNote = string.IsNullOrWhiteSpace(note) ? $"Người phụ trách đã kiểm tra và chấp nhận {label}." : note.Trim();
                break;
            case "more":
                e.Status = ExpenseStatus.NeedsMore;
                e.ReviewNote = string.IsNullOrWhiteSpace(note) ? "Vui lòng bổ sung ảnh rõ hơn để người phụ trách kiểm tra." : note.Trim();
                break;
            case "reject":
                e.Status = ExpenseStatus.Rejected;
                e.ReviewNote = string.IsNullOrWhiteSpace(note) ? "Giao dịch không thuộc phạm vi dự án." : note.Trim();
                break;
            default:
                return null;
        }
        var actor = await CurrentActorAsync(anonymousRole: "lead");
        e.ReviewedByName = actor.Name;
        e.ReviewedByUserId = actor.UserId;
        e.ReviewedAt = DateTime.UtcNow;
        AddLog(actor, decision switch { "approve" => "approved", "more" => "needs_more", _ => "rejected" }, e.ProjectId, e.Id, e.ReviewNote);
        await _ctx.SaveChangesAsync();
        return MapExpense(e, e.Project?.Name ?? "");
    }

    private async Task<(List<string> Urls, string? Error)> SaveFilesAsync(IEnumerable<IFormFile> files)
    {
        var saved = await SaveFilesDetailedAsync(files);
        return (saved.Select(x => x.Url).Distinct().ToList(), null);
    }

    /// <summary>Lưu file như <see cref="SaveFilesAsync"/> nhưng trả theo từng file (đúng thứ tự, bỏ file rỗng): url, SHA-256, tên gốc.</summary>
    private async Task<List<(IFormFile File, string Url, string Hash)>> SaveFilesDetailedAsync(IEnumerable<IFormFile> files)
    {
        var folder = Path.Combine(_env.WebRootPath, "uploads", "receipts");
        Directory.CreateDirectory(folder);
        var result = new List<(IFormFile, string, string)>();
        foreach (var file in files.Where(f => f.Length > 0))
        {
            await using var read = file.OpenReadStream();
            var hash = Convert.ToHexString(await SHA256.HashDataAsync(read)).ToLowerInvariant();
            // Cùng nội dung → cùng tên lưu: file đã có thì dùng lại, không ghi đè. Trùng file chỉ gây cảnh báo ở AnomalyRules.
            var stored = $"{hash}_{Path.GetFileName(file.FileName)}";
            var path = Path.Combine(folder, stored);
            if (!File.Exists(path))
            {
                read.Position = 0;
                await using var write = new FileStream(path, FileMode.Create);
                await read.CopyToAsync(write);
            }
            result.Add((file, $"/uploads/receipts/{stored}", hash));
        }
        return result;
    }

    /// <summary>
    /// Băm SHA-256 từng file chứng từ (do SERVER tính, không tin trình duyệt) rồi tra bộ đệm OCR, không gọi AI.
    /// Cùng nội dung tải hai lần chỉ tính một dòng. Lỗi tra đệm không được chặn việc nộp: coi như không có kết quả AI.
    /// </summary>
    private async Task<List<OcrFileEntry>> BuildOcrFilesAsync(IEnumerable<(IFormFile File, string Kind)> files)
    {
        var list = new List<(string Hash, string Kind, string Name)>();
        foreach (var (file, kind) in files.Where(f => f.File.Length > 0))
        {
            var hash = await CachedOcrService.Sha256HexAsync(file);
            if (list.All(x => x.Hash != hash)) list.Add((hash, kind, file.FileName));
        }
        IReadOnlyDictionary<string, OcrExtractionResult> hits = new Dictionary<string, OcrExtractionResult>();
        try { hits = await _ocrCache.LookupByHashAsync(list.Select(x => x.Hash).ToList()); }
        catch (Exception) { /* không có kết quả AI để so */ }
        IReadOnlyDictionary<string, DocumentCheckResult> checks = new Dictionary<string, DocumentCheckResult>();
        try { checks = await _docCheck.LookupByHashAsync(list.Select(x => x.Hash).ToList()); }
        catch (Exception) { }
        return list.Select(x =>
        {
            var entry = hits.TryGetValue(x.Hash, out var r)
                ? new OcrFileEntry(x.Hash, x.Kind, x.Name, r.ModelKey, true, r.TotalAmount, r.TransactionDate, r.MerchantName, r.InvoiceNumber, r.AmountConfidence, r.Subtotal, r.DiscountAmount, r.DiscountNote,
                    r.Adjustments != null ? InvoiceMath.AdjustmentsTotal(r.Adjustments) : r.DiscountAmount is > 0 ? -r.DiscountAmount : null)
                : new OcrFileEntry(x.Hash, x.Kind, x.Name, null, false);
            return checks.TryGetValue(x.Hash, out var c)
                ? entry with { DocKind = c.Kind, DocOther = Math.Round(c.POther, 3), DocEvidence = Math.Round(c.PEvidence, 3), DocSuspicious = c.Suspicious }
                : entry;
        }).ToList();
    }

    private record CardItem(string Name, int Quantity, decimal UnitPrice, List<InvoiceItemDiscount>? Discounts = null, decimal? VatRate = null, decimal? LineTotal = null);

    /// <summary>Các món của một thẻ hóa đơn (bỏ dòng không tên, số lượng tối thiểu 1, tên tối đa 200 ký tự).</summary>
    private static List<CardItem> CardItems(WigoInvoiceInput card) =>
        (card.Items ?? new()).Where(i => i != null && !string.IsNullOrWhiteSpace(i.Name))
            .Select(i =>
            {
                // Thành tiền âm = dòng trả hàng: được giữ dấu âm; đơn giá (form nhập luôn dương) đổi sang âm để số lượng × đơn giá khớp thành tiền.
                var unit = Math.Max(0, Math.Round(i.UnitPrice ?? 0));
                decimal? line = i.LineTotal is { } lt ? Math.Round(lt) : null;
                if (line < 0) unit = -unit;
                return new CardItem(Truncate(i.Name!.Trim(), 200)!, (int)Math.Clamp(Math.Round(i.Quantity ?? 1), 1, 100000), unit,
                    SanitizeItemDiscounts(i.Discounts), i.VatRate is >= 0 and <= 100 ? Math.Round(i.VatRate.Value, 2) : null, line);
            })
            .Take(200).ToList();

    /// <summary>Giảm giá riêng của món: lấy độ lớn dương, làm tròn đồng, bỏ dòng 0, tối đa 10 dòng, nhãn cắt 100 ký tự; không còn dòng nào → null.</summary>
    private static List<InvoiceItemDiscount>? SanitizeItemDiscounts(IEnumerable<InvoiceItemDiscount>? discounts)
    {
        var list = (discounts ?? Array.Empty<InvoiceItemDiscount>()).Where(d => d != null).Select(d => new InvoiceItemDiscount(Truncate(d.Label?.Trim(), 100), Math.Abs(Math.Round(d.Amount))))
            .Where(d => d.Amount > 0).Take(10).ToList();
        return list.Count == 0 ? null : list;
    }

    private static string? Truncate(string? value, int max) => value == null || value.Length <= max ? value : value[..max];

    private static decimal ParseMoney(string? value)
    {
        var digits = new string((value ?? "").Where(char.IsDigit).ToArray());
        return decimal.TryParse(digits, out var d) ? d : 0;
    }

    private static readonly JsonSerializerOptions CardJson = new(JsonSerializerDefaults.Web)
    {
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowReadingFromString,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull, // ItemsJson cũ không có trường mới thì không ghi null
    };

    private static readonly JsonSerializerOptions TransferJson = new(JsonSerializerDefaults.Web);

    /// <summary>Đọc <c>TransfersJson</c> (sha256 → thông tin người chuyển / nhận); JSON hỏng hoặc rỗng → rỗng (rơi về kết quả AI đã đệm).</summary>
    private static Dictionary<string, WigoTransferInput> ParseTransferParties(string? json)
    {
        var map = new Dictionary<string, WigoTransferInput>();
        if (string.IsNullOrWhiteSpace(json)) return map;
        try
        {
            foreach (var t in JsonSerializer.Deserialize<List<WigoTransferInput>>(json, TransferJson) ?? new())
                if (t != null && !string.IsNullOrWhiteSpace(t.Sha256)) map[t.Sha256.Trim().ToLowerInvariant()] = t;
        }
        catch (JsonException) { }
        return map;
    }

    private static string? Clip(string? value, int max)
    {
        var v = value?.Trim();
        return string.IsNullOrEmpty(v) ? null : v.Length > max ? v[..max] : v;
    }

    /// <summary>Điền người chuyển / người nhận cho ảnh chuyển khoản: giá trị người nộp gửi lên (đã có thể sửa) được ưu tiên, không có thì lấy kết quả AI đã đệm.</summary>
    private static void ApplyParties(ExpenseTransfer t, WigoTransferInput? edited, OcrExtractionResult? hit)
    {
        if (edited != null)
        {
            t.SenderName = Clip(edited.SenderName, 200); t.SenderAccount = Clip(edited.SenderAccount, 50); t.SenderBank = Clip(edited.SenderBank, 100);
            t.ReceiverName = Clip(edited.ReceiverName, 200); t.ReceiverAccount = Clip(edited.ReceiverAccount, 50); t.ReceiverBank = Clip(edited.ReceiverBank, 100);
        }
        else if (hit != null)
        {
            t.SenderName = Clip(hit.SenderName, 200); t.SenderAccount = Clip(hit.SenderAccount, 50); t.SenderBank = Clip(hit.SenderBank, 100);
            t.ReceiverName = Clip(hit.ReceiverName, 200); t.ReceiverAccount = Clip(hit.ReceiverAccount, 50); t.ReceiverBank = Clip(hit.ReceiverBank, 100);
        }
    }

    private async Task<IReadOnlyDictionary<string, OcrExtractionResult>> LookupOcrResultsAsync(IEnumerable<string> hashes)
    {
        try { return await _ocrCache.LookupByHashAsync(hashes.ToList()); }
        catch (Exception) { return new Dictionary<string, OcrExtractionResult>(); }
    }

    /// <summary>Đọc <c>InvoicesJson</c>: null khi trường trống (form cũ / nhập tay), danh sách (có thể rỗng) khi có; lỗi cú pháp trả <paramref name="error"/>.</summary>
    private static List<WigoInvoiceInput>? ParseInvoiceCards(string? json, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var list = JsonSerializer.Deserialize<List<WigoInvoiceInput>>(json, CardJson);
            if (list != null && list.All(c => c != null)) return list;
        }
        catch (JsonException) { /* rơi xuống báo lỗi */ }
        error = "Dữ liệu hóa đơn không hợp lệ, vui lòng tải lại trang và thử lại.";
        return null;
    }

    public async Task<(bool Success, string? Error, int ExpenseId)> SubmitAsync(WigoSubmitInput input, string? userId, GuestSubmitContext? guest = null)
    {
        var transfer = (input.TransferFiles ?? new()).Where(f => f.Length > 0).ToList();
        var invoice = (input.InvoiceFiles ?? new()).Where(f => f.Length > 0).ToList();
        var cards = ParseInvoiceCards(input.InvoicesJson, out var cardsError);
        if (cardsError != null) return (false, cardsError, 0);
        // Nháp trên server: ảnh đã lưu nháp được chuyển thành chứng từ y như vừa tải lên, rồi nháp bị xóa khi gửi thành công.
        using var draftUploads = input.DraftId != null && !string.IsNullOrEmpty(userId)
            ? await _drafts.OpenForSubmitAsync(input.DraftId.Value, userId, input.ProjectId) : null;
        if (draftUploads != null && !input.NoEvidence) // nhập tay không đính ảnh: bỏ ảnh còn trong nháp
        {
            // Ảnh nháp mà form không còn dùng (thẻ hóa đơn / ảnh chuyển khoản đã xóa hoặc đổi) bị bỏ; file đã gửi kèm trong form được ưu tiên.
            var wantedInvoice = cards?.Select(c => (c.Sha256 ?? "").Trim().ToLowerInvariant()).ToHashSet();
            var wantedTransfer = string.IsNullOrWhiteSpace(input.TransferHashes) ? null
                : input.TransferHashes.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(h => h.ToLowerInvariant()).ToHashSet();
            async Task AppendAsync(List<IFormFile> target, IEnumerable<IFormFile> fromDraft, HashSet<string>? wanted)
            {
                var have = new HashSet<string>();
                foreach (var f in target) have.Add(await CachedOcrService.Sha256HexAsync(f));
                foreach (var f in fromDraft)
                {
                    var h = await CachedOcrService.Sha256HexAsync(f);
                    if (wanted != null && !wanted.Contains(h)) continue;
                    if (have.Add(h)) target.Add(f);
                }
            }
            await AppendAsync(transfer, draftUploads.Transfer, wantedTransfer);
            await AppendAsync(invoice, draftUploads.Invoice, wantedInvoice);
        }
        var result = await SubmitCoreAsync(input, userId, transfer, invoice, cards, guest);
        // Đóng các file nháp đang mở TRƯỚC khi xóa thư mục nháp (Windows không xóa được file còn mở).
        draftUploads?.Dispose();
        if (result.Success && draftUploads != null)
            await _drafts.DeleteAsync(input.DraftId!.Value, userId!);
        return result;
    }

    private const int MaxFilesPerKind = 20;

    private async Task<(bool Success, string? Error, int ExpenseId)> SubmitCoreAsync(WigoSubmitInput input, string? userId,
        List<IFormFile> transfer, List<IFormFile> invoice, List<WigoInvoiceInput>? cards, GuestSubmitContext? guest = null)
    {
        var project = await _ctx.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == input.ProjectId);
        if (project == null) return (false, "Dự án không tồn tại.", 0);
        if (project.IsArchived || !project.SubmissionsOpen) return (false, "Dự án đã dừng nhận chứng từ.", 0);

        var noEvidence = input.NoEvidence && transfer.Count + invoice.Count == 0;
        if (noEvidence)
        {
            if (string.IsNullOrWhiteSpace(input.NoEvidenceReason)) return (false, "Vui lòng ghi lý do không có chứng từ.", 0);
            if (!input.Commitment) return (false, "Vui lòng xác nhận cam kết thông tin là đúng sự thật.", 0);
        }
        else if (transfer.Count + invoice.Count == 0) return (false, "Bạn cần tải ít nhất một chứng từ để tiếp tục.", 0);

        if (invoice.Count > MaxFilesPerKind || transfer.Count > MaxFilesPerKind)
            return (false, "Mỗi giao dịch tối đa 20 hóa đơn và 20 ảnh chuyển khoản.", 0);

        // 1w23: mỗi file hóa đơn là một thẻ; thứ tự thẻ (InvoicesJson) là thứ tự hóa đơn. Khớp thẻ với file theo SHA-256 do SERVER tính.
        var multi = !noEvidence && cards != null && (cards.Count > 0 || invoice.Count > 0);
        var ordered = new List<(WigoInvoiceInput Card, IFormFile File, DateTime? Date, decimal Amount)>();
        decimal amount;
        if (multi)
        {
            if (cards!.Count != invoice.Count)
                return (false, "Danh sách hóa đơn không khớp với file đã tải lên, vui lòng tải lại trang và thử lại.", 0);
            var byHash = new Dictionary<string, IFormFile>();
            foreach (var f in invoice)
                if (!byHash.TryAdd(await CachedOcrService.Sha256HexAsync(f), f))
                    return (false, "Có hai file hóa đơn giống hệt nhau, vui lòng bỏ bớt một file.", 0);
            var today = NowLocal().Date;
            var n = 0;
            foreach (var card in cards)
            {
                n++;
                if (!byHash.Remove((card.Sha256 ?? "").Trim().ToLowerInvariant(), out var file))
                    return (false, $"Hóa đơn {n} không khớp với file đã tải lên, vui lòng tải lại trang và thử lại.", 0);
                var cardAmount = Math.Round(card.Amount ?? 0);
                if (cardAmount <= 0) return (false, $"Hóa đơn {n}: số tiền phải lớn hơn 0.", 0);
                var date = ParseDate(card.InvoiceDate);
                if ((date ?? today).Date > today.AddDays(1)) return (false, $"Hóa đơn {n}: ngày hóa đơn không được ở tương lai.", 0);
                ordered.Add((card, file, date, cardAmount));
            }
            amount = ordered.Sum(o => o.Amount);
            invoice = ordered.Select(o => o.File).ToList();
        }
        else
        {
            // Kiểm tra cứng (1w9) trước khi lưu file, để lần gửi lỗi không để lại file mồ côi.
            amount = ParseMoney(input.Amount);
            if (amount <= 0) return (false, "Số tiền phải lớn hơn 0.", 0);
            if ((ParseDate(input.TransactionDate) ?? NowLocal().Date).Date > NowLocal().Date.AddDays(1))
                return (false, "Ngày giao dịch không được ở tương lai.", 0);
        }

        // 1w30: thành viên ứng trước (chỉ khoản chi) khai tài khoản nhận hoàn cho riêng giao dịch này; kiểm trước khi lưu file.
        var memberIncome = input.TransactionType.Equals("thu", StringComparison.OrdinalIgnoreCase);
        RefundAccountData? memberRefund = null;
        byte[]? memberQrBytes = null; string? memberQrExt = null;
        if (guest == null && input.NeedsRefund && !memberIncome)
        {
            var (data, refundError) = RefundAccount.Validate(input.BankBin, input.AccountNumber, input.AccountName);
            if (data == null) return (false, refundError, 0);
            var (qrBytes, qrExt, qrError) = await RefundAccount.ReadAttachedQrAsync(input.RefundQr, data.BankBin, data.AccountNumber);
            if (qrError != null) return (false, qrError, 0);
            memberRefund = data; memberQrBytes = qrBytes; memberQrExt = qrExt;
        }

        // 1w1 đợt E: người ngoài — link kiểm số tiền, hạng mục, số lần theo số điện thoại rồi giữ một lượt (nơi gọi trả lượt nếu việc nộp không thành).
        if (guest != null)
        {
            var limitError = await guest.Reserve(amount, input.Category);
            if (limitError != null) return (false, limitError, 0);
        }

        var savedFiles = await SaveFilesDetailedAsync(transfer.Concat(invoice));
        var urls = savedFiles.Select(x => x.Url).Distinct().ToList();
        var ocrFiles = await BuildOcrFilesAsync(invoice.Select(f => (f, "invoice")).Concat(transfer.Select(f => (f, "transfer"))));

        var isIncome = input.TransactionType.Equals("thu", StringComparison.OrdinalIgnoreCase);

        var kinds = new List<string>();
        if (transfer.Count > 0) kinds.Add("transfer");
        if (invoice.Count > 0) kinds.Add(invoice.All(f => f.FileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) ? "invoice_pdf" : "invoice");

        var txDate = ParseDate(input.TransactionDate) ?? NowLocal().Date;
        if (TimeSpan.TryParse(input.TransactionTime, out var time)) txDate = txDate.Date + time;
        if (multi) // ngày giao dịch = ngày muộn nhất trong các hóa đơn có ghi ngày (không hóa đơn nào có ngày thì lấy hôm nay)
            txDate = ordered.Where(o => o.Date != null).Select(o => o.Date!.Value).DefaultIfEmpty(NowLocal().Date).Max();

        var subtotal = ParseMoney(input.Subtotal);
        var discount = ParseMoney(input.DiscountAmount);
        var discountNote = string.IsNullOrWhiteSpace(input.DiscountNote) ? null : input.DiscountNote.Trim();
        if (discountNote != null && discountNote.Length > 200) discountNote = discountNote[..200];
        // 1w29: luồng một hóa đơn — dòng điều chỉnh là nguồn sự thật; chỉ có giảm giá kiểu cũ thì quy đổi thành một dòng giảm giá,
        // ngược lại cột giảm giá cũ được suy ra từ các dòng giảm giá để màn hình cũ vẫn hiện.
        var singleAdjustments = new List<InvoiceAdjustment>();
        if (!multi)
        {
            singleAdjustments = InvoiceMath.Sanitize(InvoiceMath.ParseAdjustments(input.AdjustmentsJson));
            if (singleAdjustments.Count == 0 && discount > 0) singleAdjustments = InvoiceMath.FromLegacyDiscount(discount, discountNote);
            else if (discount == 0 && InvoiceMath.LegacyDiscount(singleAdjustments) is { } legacy) { discount = legacy; discountNote = InvoiceMath.LegacyDiscountNote(singleAdjustments); }
        }
        var singleAdjTotal = singleAdjustments.Count > 0 || input.AdjustmentsJson != null ? InvoiceMath.AdjustmentsTotal(singleAdjustments) : (decimal?)null;

        // 1w23 đợt 3: có hàng hóa đơn thì số liệu hóa đơn + OcrData nằm ở ExpenseInvoices (đối chiếu theo từng hóa đơn), cột cũ trên Expense để trống.
        // Chỉ giao dịch KHÔNG có hàng hóa đơn (thu/nhập tay/chỉ ảnh chuyển khoản) còn ghi OcrData cấp giao dịch và các cột cũ để màn hình và luật dự phòng đọc.
        OcrData? ocrData = multi
            ? null
            : OcrComparison.Build(ocrFiles, amount, ParseDate(input.TransactionDate), input.Vendor, input.InvoiceNumber,
                noEvidence ? null : (input.OcrEditedFields ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), DateTime.UtcNow,
                discount > 0 ? discount : null, subtotal > 0 ? subtotal : null, singleAdjTotal ?? (discount > 0 ? -discount : 0m));

        string? bridgeVendor = input.Vendor?.Trim(), bridgeNumber = input.InvoiceNumber?.Trim(), bridgeItems = input.ItemsJson;
        if (multi)
        {
            bridgeVendor = null; bridgeNumber = null; bridgeItems = null;
            subtotal = 0; discount = 0; discountNote = null;
        }

        var expense = new Expense
        {
            OcrData = ocrData == null ? null : OcrComparison.Serialize(ocrData),
            ProjectId = project.Id,
            Amount = isIncome ? amount : -amount,
            Currency = "VNĐ",
            Description = string.IsNullOrWhiteSpace(input.Purpose) ? (isIncome ? "Khoản thu" : "Khoản chi") : input.Purpose.Trim(),
            SubmitterName = input.SubmitterName?.Trim(),
            PayerName = input.PayerName?.Trim(),
            Activity = input.Activity,
            Vendor = bridgeVendor,
            InvoiceNumber = bridgeNumber,
            Category = input.Category?.Trim(),
            FundingSourceName = input.FundingSource?.Trim(),
            ItemsJson = bridgeItems,
            Subtotal = subtotal > 0 ? subtotal : null,
            DiscountAmount = discount > 0 ? discount : null,
            DiscountNote = discount > 0 || discountNote != null ? discountNote : null,
            TransactionDate = txDate,
            EvidenceKinds = string.Join(',', kinds),
            EvidenceUrls = string.Join('|', urls),
            ReceiptUrl = urls.FirstOrDefault() ?? "",
            DocumentType = isIncome ? "Phiếu thu" : "Hóa đơn / Chứng từ",
            Risk = "none",
            Status = ExpenseStatus.Pending,
            CreatedDate = DateTime.UtcNow,
            CreatedByUserId = userId,
            NoEvidence = noEvidence,
            NoEvidenceReason = noEvidence ? input.NoEvidenceReason!.Trim() : null,
            RecipientName = string.IsNullOrWhiteSpace(input.RecipientName) ? null : input.RecipientName.Trim(),
        };
        if (guest != null)
        {
            expense.SubmitLinkId = guest.LinkId;
            expense.SubmitterPhone = guest.Phone;
            expense.RefundBankBin = guest.BankBin;
            expense.RefundBankName = guest.BankName;
            expense.RefundAccountNumber = guest.AccountNumber;
            expense.RefundAccountName = guest.AccountName;
            expense.RefundQrUrl = guest.QrUrl;
        }

        // 1w30: người ngoài luôn cần hoàn; thành viên chọn "Tôi ứng trước, cần hoàn".
        if (guest != null) expense.NeedsRefund = true;
        else if (memberRefund != null)
        {
            expense.NeedsRefund = true;
            expense.RefundBankBin = memberRefund.BankBin;
            expense.RefundBankName = memberRefund.BankName;
            expense.RefundAccountNumber = memberRefund.AccountNumber;
            expense.RefundAccountName = memberRefund.AccountName;
            if (memberQrBytes != null) expense.RefundQrUrl = await RefundAccount.SaveQrAsync(memberQrBytes, memberQrExt!, _env.WebRootPath);
        }

        // 1w23: ghi bảng hóa đơn / ảnh chuyển khoản.
        // savedFiles = [ảnh chuyển khoản..., hóa đơn...] theo thứ tự tải lên.
        var savedTransfers = savedFiles.Take(transfer.Count(f => f.Length > 0)).DistinctBy(x => x.Hash).ToList();
        var savedInvoices = savedFiles.Skip(transfer.Count(f => f.Length > 0)).ToList();
        var hasInvoiceData = !string.IsNullOrWhiteSpace(input.Vendor) || !string.IsNullOrWhiteSpace(input.InvoiceNumber)
            || !string.IsNullOrWhiteSpace(input.ItemsJson) || subtotal > 0 || discount > 0 || singleAdjustments.Count > 0;
        if (multi)
        {
            for (var i = 0; i < ordered.Count; i++)
            {
                var (card, _, date, cardAmount) = ordered[i];
                var saved = savedInvoices[i];
                var cardItems = CardItems(card);
                var cardDiscount = card.DiscountAmount > 0 ? Math.Round(card.DiscountAmount!.Value) : (decimal?)null;
                var cardNote = string.IsNullOrWhiteSpace(card.DiscountNote) ? null : Truncate(card.DiscountNote.Trim(), 200);
                // 1w29: dòng điều chỉnh là nguồn sự thật; chỉ có giảm giá kiểu cũ thì quy đổi, ngược lại suy cột giảm giá cũ từ các dòng giảm giá.
                var cardAdjustments = InvoiceMath.Sanitize(card.Adjustments);
                if (cardAdjustments.Count == 0 && cardDiscount > 0) cardAdjustments = InvoiceMath.FromLegacyDiscount(cardDiscount, cardNote);
                else if (cardDiscount == null && InvoiceMath.LegacyDiscount(cardAdjustments) is { } cardLegacy) { cardDiscount = cardLegacy; cardNote = InvoiceMath.LegacyDiscountNote(cardAdjustments); }
                var cardEditReason = string.IsNullOrWhiteSpace(card.AmountEditReason) ? null : Truncate(card.AmountEditReason.Trim(), 300);
                // OcrData dựng phía server từ bộ đệm OCR theo SHA-256 của file hóa đơn này (không tin kết quả OCR do trình duyệt gửi).
                var cardOcr = OcrComparison.Build(ocrFiles.Where(o => o.Kind == "invoice" && o.Sha256 == saved.Hash).ToList(), cardAmount, date,
                    card.Vendor, card.InvoiceNumber, card.EditedFields, DateTime.UtcNow, cardDiscount,
                    card.Subtotal > 0 ? Math.Round(card.Subtotal!.Value) : null, InvoiceMath.AdjustmentsTotal(cardAdjustments));
                expense.Invoices.Add(new ExpenseInvoice
                {
                    SortOrder = i,
                    FileUrl = saved.Url,
                    FileSha256 = saved.Hash,
                    FileName = Truncate(Path.GetFileName(saved.File.FileName), 260),
                    Vendor = Truncate(card.Vendor?.Trim(), 200),
                    TaxCode = Truncate(card.TaxCode?.Trim(), 20),
                    InvoiceSymbol = Truncate(card.InvoiceSymbol?.Trim(), 20),
                    InvoiceNumber = Truncate(card.InvoiceNumber?.Trim(), 100),
                    InvoiceDate = date,
                    ItemsJson = cardItems.Count > 0 ? JsonSerializer.Serialize(cardItems, CardJson) : null,
                    Subtotal = card.Subtotal > 0 ? Math.Round(card.Subtotal!.Value) : null,
                    AdjustmentsJson = InvoiceMath.SerializeAdjustments(cardAdjustments),
                    AmountEditReason = cardEditReason,
                    Amount = cardAmount,
                    OcrData = cardOcr == null ? null : OcrComparison.Serialize(cardOcr),
                });
            }
        }
        else if (!noEvidence && (savedInvoices.Count > 0 || (hasInvoiceData && !isIncome)))
        {
            var first = savedInvoices.FirstOrDefault();
            var invoiceOcr = OcrComparison.Build(ocrFiles.Where(o => o.Kind == "invoice").ToList(), amount, ParseDate(input.TransactionDate), input.Vendor, input.InvoiceNumber,
                (input.OcrEditedFields ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), DateTime.UtcNow,
                discount > 0 ? discount : null, subtotal > 0 ? subtotal : null, singleAdjTotal ?? (discount > 0 ? -discount : 0m));
            expense.Invoices.Add(new ExpenseInvoice
            {
                SortOrder = 0,
                FileUrl = first.Url,
                FileSha256 = first.Url == null ? null : first.Hash,
                FileName = first.File?.FileName is { } fn ? Truncate(Path.GetFileName(fn), 260) : null,
                Vendor = expense.Vendor,
                InvoiceNumber = expense.InvoiceNumber,
                InvoiceDate = txDate,
                ItemsJson = expense.ItemsJson,
                Subtotal = expense.Subtotal,
                AdjustmentsJson = InvoiceMath.SerializeAdjustments(singleAdjustments),
                AmountEditReason = string.IsNullOrWhiteSpace(input.AmountEditReason) ? null : Truncate(input.AmountEditReason.Trim(), 300),
                Amount = amount,
                OcrData = invoiceOcr == null ? null : OcrComparison.Serialize(invoiceOcr),
            });
            // Đã có hàng hóa đơn: không ghi trùng vào cột hóa đơn cũ của Expense (người đọc dùng hàng hóa đơn).
            expense.Vendor = null; expense.InvoiceNumber = null; expense.ItemsJson = null;
            expense.Subtotal = null; expense.DiscountAmount = null; expense.DiscountNote = null; expense.OcrData = null;
        }
        var order = 0;
        var transferParties = ParseTransferParties(input.TransfersJson);
        var partyHits = await LookupOcrResultsAsync(savedTransfers.Select(t => t.Hash));
        foreach (var t in savedTransfers)
        {
            var hit = ocrFiles.FirstOrDefault(o => o.Sha256 == t.Hash && o.Found);
            var entry = ocrFiles.FirstOrDefault(o => o.Sha256 == t.Hash);
            var newTransfer = new ExpenseTransfer
            {
                SortOrder = order++,
                FileUrl = t.Url,
                FileSha256 = t.Hash,
                FileName = Truncate(Path.GetFileName(t.File.FileName), 260),
                Amount = hit?.Amount,
                TransferDate = ParseDate(hit?.Date),
                OcrModelKey = hit?.ModelKey,
                DocKind = entry?.DocKind,
                DocOther = entry?.DocOther,
                DocEvidence = entry?.DocEvidence,
                DocSuspicious = entry?.DocSuspicious,
            };
            ApplyParties(newTransfer, transferParties.GetValueOrDefault(t.Hash), partyHits.GetValueOrDefault(t.Hash));
            expense.Transfers.Add(newTransfer);
        }
        var invDates = expense.Invoices.Where(i => i.InvoiceDate.HasValue).Select(i => i.InvoiceDate!.Value).ToList();
        expense.DateFrom = invDates.Count > 0 ? invDates.Min() : txDate;
        expense.DateTo = invDates.Count > 0 ? invDates.Max() : txDate;

        var actor = await CurrentActorAsync(input.SubmitterName);
        expense.SubmitterIp = actor.Ip;
        _ctx.Expenses.Add(expense);
        await _ctx.SaveChangesAsync();
        AddLog(actor, "submitted", project.Id, expense.Id,
            $"{(isIncome ? "+" : "−")}{WigoUi.Money(amount)} · {expense.Category ?? "—"} · " + (noEvidence ? $"không có chứng từ ({expense.NoEvidenceReason})" : $"{urls.Count} chứng từ")
            + (guest == null ? "" : $" · người ngoài, link \"{guest.LinkLabel}\" · tài khoản {VietQr.Mask(guest.AccountNumber)}"));
        await _ctx.SaveChangesAsync();
        await CheckAndNotifyAsync(expense.Id, "submitted");

        _ctx.TrackingTokens.Add(new TrackingToken
        {
            Token = "tk_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(guest == null ? 4 : 8)),   // người ngoài không có tài khoản: mã dài hơn vì là cách duy nhất để xem giao dịch
            ExpenseId = expense.Id,
            UserId = userId,
            ExpiresAt = DateTime.UtcNow.AddYears(1),
        });
        await _ctx.SaveChangesAsync();
        return (true, null, expense.Id);
    }

    public Task<bool> IsNeedsMoreAsync(int expenseId) => _ctx.Expenses.AnyAsync(e => e.Id == expenseId && e.Status == ExpenseStatus.NeedsMore);

    public async Task<(bool Ok, string Message)> ResubmitAsync(int expenseId, List<IFormFile>? files, List<string>? kinds = null)
    {
        var e = await _ctx.Expenses.Include(x => x.Invoices).Include(x => x.Transfers).FirstOrDefaultAsync(x => x.Id == expenseId);
        if (e == null) return (false, "Không tìm thấy giao dịch.");
        if (e.Status != ExpenseStatus.NeedsMore) return (false, "Giao dịch này không ở trạng thái cần bổ sung nên không nhận thêm ảnh.");
        var picked = (files ?? new List<IFormFile>())
            .Select((f, i) => (File: f, Kind: kinds != null && i < kinds.Count && kinds[i] == "transfer" ? "transfer" : "invoice"))
            .Where(p => p.File.Length > 0).ToList();
        if (picked.Count == 0) return (false, "Chưa chọn file.");
        // 1w40: như form nộp chính — ảnh cho cả hai loại, PDF chỉ cho hóa đơn (ảnh chuyển khoản chỉ nhận ảnh).
        foreach (var p in picked)
        {
            var ext = Path.GetExtension(p.File.FileName).ToLowerInvariant();
            var okType = ext is ".jpg" or ".jpeg" or ".png" or ".webp" or ".gif" or ".heic" or ".heif" || (ext == ".pdf" && p.Kind == "invoice");
            if (!okType) return (false, $"File \"{Truncate(Path.GetFileName(p.File.FileName), 60)}\" không đúng loại: ảnh (JPG, PNG, WebP) hoặc PDF cho hóa đơn.");
            if (p.File.Length > 20 * 1024 * 1024) return (false, $"File \"{Truncate(Path.GetFileName(p.File.FileName), 60)}\" lớn hơn 20 MB.");
        }
        var saved = await SaveFilesDetailedAsync(picked.Select(p => p.File));

        // Bỏ file đã có trong giao dịch (cùng SHA-256) và file trùng nhau trong cùng lần gửi.
        var known = e.Invoices.Select(i => i.FileSha256).Concat(e.Transfers.Select(t => t.FileSha256))
            .Concat((e.EvidenceUrls ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries).Select(UploadedFiles.HashOfUrl))
            .Where(h => !string.IsNullOrEmpty(h)).Select(h => h!.ToLowerInvariant()).ToHashSet();
        var fresh = new List<(IFormFile File, string Url, string Hash, string Kind)>();
        for (var i = 0; i < saved.Count; i++)
            if (known.Add(saved[i].Hash)) fresh.Add((saved[i].File, saved[i].Url, saved[i].Hash, picked[i].Kind));
        if (fresh.Count == 0) return (false, "File trùng với chứng từ đã nộp.");

        var ocrFiles = await BuildOcrFilesAsync(fresh.Select(f => (f.File, f.Kind)));
        var partyHits = await LookupOcrResultsAsync(fresh.Where(f => f.Kind == "transfer").Select(f => f.Hash));
        var legacyHasData = !string.IsNullOrWhiteSpace(e.Vendor) || !string.IsNullOrWhiteSpace(e.InvoiceNumber) || !string.IsNullOrWhiteSpace(e.ItemsJson) || e.Subtotal > 0 || e.DiscountAmount > 0;
        var nextInvoiceOrder = e.Invoices.Count == 0 ? 0 : e.Invoices.Max(i => i.SortOrder) + 1;
        var nextTransferOrder = e.Transfers.Count == 0 ? 0 : e.Transfers.Max(t => t.SortOrder) + 1;
        var movedLegacy = false;
        foreach (var f in fresh)
        {
            var hit = ocrFiles.FirstOrDefault(o => o.Sha256 == f.Hash);
            var fileName = Truncate(Path.GetFileName(f.File.FileName), 260);
            if (f.Kind == "transfer")
            {
                var added = new ExpenseTransfer
                {
                    SortOrder = nextTransferOrder++, FileUrl = f.Url, FileSha256 = f.Hash, FileName = fileName,
                    Amount = hit is { Found: true } ? hit.Amount : null, TransferDate = ParseDate(hit?.Date), OcrModelKey = hit?.ModelKey,
                    DocKind = hit?.DocKind, DocOther = hit?.DocOther, DocEvidence = hit?.DocEvidence, DocSuspicious = hit?.DocSuspicious,
                };
                ApplyParties(added, null, partyHits.GetValueOrDefault(f.Hash));
                e.Transfers.Add(added);
                continue;
            }
            var row = new ExpenseInvoice { SortOrder = nextInvoiceOrder++, FileUrl = f.Url, FileSha256 = f.Hash, FileName = fileName };
            if (e.Invoices.Count == 0 && legacyHasData && !movedLegacy)
            {
                // Giao dịch cũ chỉ có số liệu hóa đơn ở cột cũ: chuyển thành hàng hóa đơn đầu tiên để không bị che khi có hàng hóa đơn.
                movedLegacy = true;
                row.Vendor = e.Vendor; row.InvoiceNumber = e.InvoiceNumber; row.InvoiceDate = e.TransactionDate; row.ItemsJson = e.ItemsJson; row.Subtotal = e.Subtotal;
                row.Amount = Math.Abs(e.Amount);
                row.AdjustmentsJson = InvoiceMath.SerializeAdjustments(InvoiceMath.FromLegacyDiscount(e.DiscountAmount, e.DiscountNote));
                row.OcrData = e.OcrData;
                e.Vendor = null; e.InvoiceNumber = null; e.ItemsJson = null; e.Subtotal = null; e.DiscountAmount = null; e.DiscountNote = null; e.OcrData = null;
            }
            else
            {
                row.Vendor = Truncate(hit?.Vendor?.Trim(), 200);
                row.InvoiceNumber = Truncate(hit?.InvoiceNumber?.Trim(), 100);
                row.InvoiceDate = ParseDate(hit?.Date);
                row.Amount = hit is { Found: true } && hit.Amount is > 0 ? hit.Amount.Value : 0;
                var one = OcrComparison.Build(new List<OcrFileEntry> { hit! }, row.Amount > 0 ? row.Amount : null, row.InvoiceDate, row.Vendor, row.InvoiceNumber, null, DateTime.UtcNow);
                row.OcrData = one == null ? null : OcrComparison.Serialize(one);
            }
            e.Invoices.Add(row);
        }
        // 1w40: cập nhật EvidenceKinds như đường nộp chính (transfer; invoice_pdf khi mọi hóa đơn là PDF, ngược lại invoice).
        var kindList = EvidenceKinds(e);
        if (fresh.Any(f => f.Kind == "transfer") && !kindList.Contains("transfer")) kindList.Add("transfer");
        var newInvoices = fresh.Where(f => f.Kind != "transfer").ToList();
        if (newInvoices.Count > 0)
        {
            if (newInvoices.Any(f => !f.File.FileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)))
            {
                kindList.Remove("invoice_pdf");
                if (!kindList.Contains("invoice")) kindList.Add("invoice");
            }
            else if (!kindList.Contains("invoice") && !kindList.Contains("invoice_pdf")) kindList.Add("invoice_pdf");
        }
        e.EvidenceKinds = string.Join(',', kindList);
        e.EvidenceUrls = string.Join('|', new[] { e.EvidenceUrls }.Where(s => !string.IsNullOrEmpty(s)).Concat(fresh.Select(f => f.Url)));
        if (string.IsNullOrEmpty(e.ReceiptUrl)) e.ReceiptUrl = fresh[0].Url;
        e.Status = ExpenseStatus.Pending;
        if (e.NoEvidence) e.NoEvidence = false;
        AddLog(await CurrentActorAsync(e.SubmitterName), "resubmitted", e.ProjectId, e.Id, $"{fresh.Count} ảnh bổ sung");
        await _ctx.SaveChangesAsync();
        await CheckAndNotifyAsync(e.Id, "resubmitted");
        return (true, "");
    }

    public async Task<bool> CanResubmitAsync(int expenseId, string? userId, bool isManager, IReadOnlyCollection<string> tokens)
    {
        if (isManager) return true;
        var tokenList = tokens.ToList();
        return await _ctx.Expenses.AnyAsync(e => e.Id == expenseId && userId != null && e.CreatedByUserId == userId)
            || await _ctx.TrackingTokens.AnyAsync(t => t.ExpenseId == expenseId && tokenList.Contains(t.Token));
    }

    public async Task<WigoMemberBillsVm> GetMemberBillsAsync(string? userId, string? memberName, int? projectId, IReadOnlyCollection<string>? tokens = null)
    {
        var tokenList = (tokens ?? Array.Empty<string>()).ToList();
        var trackedIds = _ctx.TrackingTokens.Where(t => t.ExpenseId != null && tokenList.Contains(t.Token)).Select(t => t.ExpenseId!.Value);
        var mine = _ctx.Expenses.Where(e => (userId != null && e.CreatedByUserId == userId) || trackedIds.Contains(e.Id));
        var pid = projectId ?? await mine
            .OrderByDescending(e => e.CreatedDate).Select(e => (int?)e.ProjectId).FirstOrDefaultAsync()
            ?? await DefaultProjectIdAsync() ?? 0;
        var page = await GetProjectPageAsync(pid);
        var vm = new WigoMemberBillsVm { MemberName = memberName ?? "Thành viên dự án" };
        if (page == null) return vm;
        var mineIds = (await mine.Select(e => e.Id).ToListAsync()).ToHashSet();
        vm.Project = page.Project;
        vm.Expenses = page.Expenses.Where(e => mineIds.Contains(e.Id) || (!string.IsNullOrEmpty(memberName) && e.Submitter == memberName)).ToList();
        return vm;
    }

    public async Task<WigoPublicOrganizationVm> GetPublicOrganizationAsync(string? year, string? source)
    {
        var projects = (await ProjectsQuery().Where(p => p.PublicEnabled && p.ListedOnOrgPage).OrderBy(p => p.Id).ToListAsync()).Select(MapProject).ToList();
        string YearOf(WigoProject p) => (p.EndDate ?? p.CreatedDate).Year.ToString();
        var vm = new WigoPublicOrganizationVm
        {
            Year = string.IsNullOrWhiteSpace(year) ? "all" : year,
            Source = string.IsNullOrWhiteSpace(source) ? "all" : source,
            Years = projects.Select(YearOf).Distinct().OrderByDescending(y => y).ToList(),
            Sources = projects.SelectMany(p => p.FundingSources.Select(f => f.Name)).Distinct().ToList(),
            Streak = projects.Count,
        };
        vm.Projects = projects.Where(p => (vm.Year == "all" || YearOf(p) == vm.Year) && (vm.Source == "all" || p.FundingSources.Any(f => f.Name == vm.Source))).ToList();
        vm.Received = vm.Projects.Sum(vm.ReceivedFor);
        vm.Spent = vm.Projects.Sum(vm.SpentFor);
        return vm;
    }

    // ------------------------------------------------------------------ rule-based alerts → lead notifications

    /// <summary>Runs <see cref="AnomalyRules"/> on a new or resubmitted transaction and notifies the project's leads.</summary>
    public async Task CheckAndNotifyAsync(int expenseId, string kind)
    {
        var page = await GetExpenseAsync(expenseId);
        if (page == null) return;
        var e = page.Expense;
        var entity = await _ctx.Expenses.FirstAsync(x => x.Id == expenseId);
        entity.Risk = AnomalyRules.RiskCode(e.Flags);
        var alerts = e.Flags.Where(f => f.IsAlert).ToList();
        if (alerts.Count > 0)
        {
            _ctx.LeadNotifications.Add(new LeadNotification
            {
                ProjectId = e.ProjectId,
                ExpenseId = e.Id,
                Kind = "anomaly",
                Title = $"{e.Code} · {alerts[0].Title}" + (alerts.Count > 1 ? $" (+{alerts.Count - 1})" : ""),
                Message = string.Join("\n", alerts.Select(a => $"{a.Title}: {a.Reason}")),
                UploaderName = e.Submitter,
                UploadedAt = DateTime.UtcNow,
                UploaderIp = entity.SubmitterIp,
                Severity = alerts.Any(a => a.Severity == "high") ? "high" : "medium",
                CreatedAt = DateTime.UtcNow,
            });
            _ctx.AuditLogs.Add(new AuditLog
            {
                ProjectId = e.ProjectId, ExpenseId = e.Id, Action = "flagged", ActorName = "Luật cảnh báo WIGO", ActorRole = "system",
                Detail = string.Join(" · ", alerts.Select(a => a.Title)), CreatedAt = DateTime.UtcNow,
            });
        }
        await _ctx.SaveChangesAsync();
    }

    public async Task<List<WigoNotification>> GetNotificationsAsync(HashSet<int>? projectIds, int take = 20)
    {
        var q = _ctx.LeadNotifications.AsNoTracking().Where(n => n.TargetUserId == null);
        if (projectIds != null) q = q.Where(n => projectIds.Contains(n.ProjectId));
        var rows = await q.OrderByDescending(n => n.CreatedAt).Take(take).ToListAsync();
        var names = await _ctx.Projects.AsNoTracking().ToDictionaryAsync(p => p.Id, p => p.Name);
        return rows.Select(n => new WigoNotification
        {
            Id = n.Id, ProjectId = n.ProjectId, ProjectName = names.GetValueOrDefault(n.ProjectId, ""), ExpenseId = n.ExpenseId, Title = n.Title, Kind = n.Kind,
            Reasons = (n.Message ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries).ToList(),
            UploaderName = n.UploaderName, UploadedAt = ToLocal(n.UploadedAt), Severity = n.Severity, IsRead = n.ReadAt != null,
        }).ToList();
    }

    public async Task MarkNotificationsReadAsync(HashSet<int>? projectIds, long? id = null)
    {
        var q = _ctx.LeadNotifications.Where(n => n.ReadAt == null && n.TargetUserId == null);
        if (projectIds != null) q = q.Where(n => projectIds.Contains(n.ProjectId));
        if (id.HasValue) q = q.Where(n => n.Id == id.Value);
        foreach (var n in await q.ToListAsync()) n.ReadAt = DateTime.UtcNow;
        await _ctx.SaveChangesAsync();
    }

    // ------------------------------------------------------------------ branding + sponsor report

    public async Task<WigoBranding> GetBrandingAsync()
    {
        var o = await _ctx.OrganizationProfiles.AsNoTracking().OrderBy(x => x.Id).FirstOrDefaultAsync();
        var orgName = o?.Name ?? await _ctx.Projects.AsNoTracking().Select(p => p.Organization).FirstOrDefaultAsync() ?? "Nhóm Nắng Ấm";
        return new WigoBranding
        {
            Name = orgName, LogoUrl = o?.LogoUrl, StampUrl = o?.StampUrl, SignerName = o?.SignerName, SignerTitle = o?.SignerTitle,
            ReportWatermark = WigoPlan.Watermark(o?.ReportWatermark ?? false),
        };
    }

    public async Task SaveBrandingAsync(WigoBranding input, IFormFile? logo, IFormFile? stamp)
    {
        var o = await _ctx.OrganizationProfiles.OrderBy(x => x.Id).FirstOrDefaultAsync();
        if (o == null) { o = new OrganizationProfile(); _ctx.OrganizationProfiles.Add(o); }
        if (!string.IsNullOrWhiteSpace(input.Name)) o.Name = input.Name.Trim();
        o.SignerName = input.SignerName?.Trim();
        o.SignerTitle = input.SignerTitle?.Trim();
        o.ReportWatermark = input.ReportWatermark;
        o.LogoUrl = await SaveBrandFileAsync(logo, "logo") ?? o.LogoUrl;
        o.StampUrl = await SaveBrandFileAsync(stamp, "stamp") ?? o.StampUrl;
        o.UpdatedAt = DateTime.UtcNow;
        AddLog(await CurrentActorAsync(), "project_updated", null, null, "Cập nhật logo, con dấu và người ký trên báo cáo nhà tài trợ");
        await _ctx.SaveChangesAsync();
    }

    private async Task<string?> SaveBrandFileAsync(IFormFile? file, string prefix)
    {
        if (file == null || file.Length == 0 || file.Length > 5_000_000) return null;
        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (ext is not (".png" or ".jpg" or ".jpeg" or ".webp" or ".svg")) return null;
        var folder = Path.Combine(_env.WebRootPath, "uploads", "brand");
        Directory.CreateDirectory(folder);
        var name = $"{prefix}-{DateTime.UtcNow:yyyyMMddHHmmss}{ext}";
        await using var write = new FileStream(Path.Combine(folder, name), FileMode.Create);
        await file.CopyToAsync(write);
        return $"/uploads/brand/{name}";
    }

    public async Task<WigoSponsorReportVm?> GetSponsorReportAsync(int projectId, int sourceId, bool? watermark)
    {
        var page = await GetProjectPageAsync(projectId);
        var source = page?.Project.FundingSources.FirstOrDefault(f => f.Id == sourceId);
        if (page == null || source == null) return null;
        var branding = page.Branding;
        return new WigoSponsorReportVm
        {
            Project = page.Project,
            Source = source,
            Expenses = page.Expenses.Where(e => e.Status == ExpenseStatus.Recorded && !e.IsIncome && e.FundingSource == source.Name).OrderBy(e => e.TransactionDate).ToList(),
            Branding = branding,
            Watermark = WigoPlan.Watermark(watermark ?? branding.ReportWatermark),
            Plan = WigoPlan.Current,
            GeneratedAt = NowLocal(),
        };
    }
}
