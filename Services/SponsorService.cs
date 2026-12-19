using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Wigo.Data;
using Wigo.Helpers;
using Wigo.Models;
using Wigo.Models.Enums;
using Wigo.ViewModels;

namespace Wigo.Services;

/// <summary>
/// Tài khoản nhà tài trợ (1w32). Người gọi (controller) đã kiểm vai trò dự án: nhà tài trợ (<c>RoleAsync == sponsor</c>) cho các hàm "sponsor",
/// Trưởng dự án / Người duyệt (<c>WigoRoles.CanApprove</c>) cho các hàm quản lý. Mọi truy vấn ở đây vẫn ràng buộc theo projectId và (với nhà tài trợ) theo nguồn được gắn.
/// </summary>
public interface ISponsorService
{
    // ---- phía nhà tài trợ
    Task<List<SponsorProjectCard>> ProjectsAsync(HashSet<int> projectIds, string userId);
    /// <summary>Các nguồn tài trợ của dự án mà thành viên (đang hoạt động, vai trò nhà tài trợ) đại diện.</summary>
    Task<List<int>> MySourceIdsAsync(int projectId, string userId);
    Task<SponsorDashboardVm?> DashboardAsync(int projectId, string userId, bool mineOnly);
    /// <summary>URL ảnh ĐÃ CHE (Redacted / NotNeeded) của một bản che thuộc dự án; null nếu không được xem.</summary>
    Task<string?> EvidenceUrlAsync(int projectId, int redactionId, int page);
    Task<string?> SponsorBenefitFileAsync(int projectId, int benefitId, int index, string userId);
    Task<string?> SponsorContributionFileAsync(int projectId, int contributionId, int index, string userId);
    Task<(bool Ok, string Message)> SubmitContributionAsync(int projectId, ClaimsPrincipal user, int sourceId, string? amount, string? transferDate, string? note, IReadOnlyList<IFormFile> files);
    Task<(bool Ok, string Message)> AskQuestionAsync(int projectId, ClaimsPrincipal user, int expenseId, string? text);

    // ---- phía quản lý
    Task<SponsorManageVm> ManageAsync(int projectId);
    Task<Dictionary<int, HashSet<int>>> LinksAsync(int projectId);
    /// <summary>Đặt danh sách nguồn mà một thành viên nhà tài trợ đại diện (thay thế toàn bộ); ghi nhật ký khi có đổi.</summary>
    Task<(bool Ok, string Message)> SetMemberSourcesAsync(int projectId, int memberId, IEnumerable<int>? sourceIds, ClaimsPrincipal by);
    /// <summary>Thành viên (vai trò nhà tài trợ) đã được gắn ít nhất một nguồn tài trợ chưa.</summary>
    Task<bool> MemberHasSourcesAsync(int projectId, int memberId);
    Task<(bool Ok, string Message)> SaveBenefitAsync(int projectId, int? benefitId, int sourceId, string? title, string? description, string? dueDate, string? status, string? proofLink, bool isPublic, IReadOnlyList<IFormFile> proofs, ClaimsPrincipal by);
    Task<(bool Ok, string Message)> RemoveBenefitProofAsync(int projectId, int benefitId, int index, ClaimsPrincipal by);
    Task<(bool Ok, string Message)> DeleteBenefitAsync(int projectId, int benefitId, ClaimsPrincipal by);
    Task<string?> ManagerBenefitFileAsync(int projectId, int benefitId, int index);
    Task<string?> ManagerContributionFileAsync(int projectId, int contributionId, int index);
    Task<(bool Ok, string Message)> ConfirmContributionAsync(int projectId, int contributionId, ClaimsPrincipal by);
    Task<(bool Ok, string Message)> RejectContributionAsync(int projectId, int contributionId, string? reason, ClaimsPrincipal by);
    Task<(bool Ok, string Message)> AnswerQuestionAsync(int projectId, int questionId, string? answer, ClaimsPrincipal by);
    /// <summary>Số khoản góp chờ xác nhận + câu hỏi chưa trả lời, cho huy hiệu trên tab dự án.</summary>
    Task<int> PendingCountAsync(int projectId);

    // ---- cổng công khai
    Task<List<PublicBenefitRow>> PublicBenefitsAsync(int projectId);
    Task<string?> PublicBenefitFileAsync(int projectId, int benefitId, int index);
}

public class SponsorService : ISponsorService
{
    private readonly WigoDbContext _ctx;
    private readonly IWebHostEnvironment _env;

    public SponsorService(WigoDbContext ctx, IWebHostEnvironment env)
    {
        _ctx = ctx;
        _env = env;
    }

    private static string? UserId(ClaimsPrincipal user) => user.FindFirstValue(ClaimTypes.NameIdentifier);

    private async Task<string> ActorNameAsync(ClaimsPrincipal by)
    {
        var id = UserId(by);
        var name = id == null ? null : await _ctx.Users.AsNoTracking().Where(u => u.Id == id).Select(u => u.FullName ?? u.Email ?? u.PhoneNumber).FirstOrDefaultAsync();
        return name ?? by.Identity?.Name ?? "Người dùng";
    }

    private void Log(int projectId, int? expenseId, string action, string actor, string? actorId, string role, string detail) =>
        _ctx.AuditLogs.Add(new AuditLog
        {
            ProjectId = projectId, ExpenseId = expenseId, Action = action, ActorName = actor, ActorUserId = actorId, ActorRole = role,
            Detail = detail.Length > 1000 ? detail[..1000] : detail, CreatedAt = DateTime.UtcNow,
        });

    private void NotifyManagers(int projectId, int? expenseId, string kind, string title, string? message, string sponsorName) =>
        _ctx.LeadNotifications.Add(new LeadNotification
        {
            ProjectId = projectId, ExpenseId = expenseId, Kind = kind, Title = title.Length > 200 ? title[..200] : title,
            Message = message is { Length: > 2000 } ? message[..2000] : message, UploaderName = sponsorName, UploadedAt = DateTime.UtcNow, Severity = "info", CreatedAt = DateTime.UtcNow,
        });

    private void NotifySponsor(int projectId, string userId, string kind, string title, string? message) =>
        _ctx.LeadNotifications.Add(new LeadNotification
        {
            ProjectId = projectId, TargetUserId = userId, Kind = kind, Title = title.Length > 200 ? title[..200] : title,
            Message = message is { Length: > 2000 } ? message[..2000] : message, UploadedAt = DateTime.UtcNow, Severity = "info", CreatedAt = DateTime.UtcNow,
        });

    private static decimal ParseMoney(string? value) =>
        decimal.TryParse(new string((value ?? "").Where(char.IsDigit).ToArray()), out var v) ? v : 0;

    private static bool IsPdf(string url) => url.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase);

    // ================================================================== phía nhà tài trợ

    public async Task<List<int>> MySourceIdsAsync(int projectId, string userId) =>
        await _ctx.SponsorSourceLinks.AsNoTracking()
            .Where(l => l.Member.ProjectId == projectId && l.Member.UserId == userId && l.Member.Role == WigoRoles.Sponsor
                        && l.Member.Status == ProjectMember.StatusActive && l.Source.ProjectId == projectId)
            .Select(l => l.FundingSourceId).Distinct().ToListAsync();

    public async Task<List<SponsorProjectCard>> ProjectsAsync(HashSet<int> projectIds, string userId)
    {
        var projects = await _ctx.Projects.AsNoTracking().Where(p => projectIds.Contains(p.Id)).OrderBy(p => p.Id)
            .Select(p => new { p.Id, p.Name, p.StartDate, p.EndDate, p.CreatedDate }).ToListAsync();
        var links = await _ctx.SponsorSourceLinks.AsNoTracking()
            .Where(l => projectIds.Contains(l.Member.ProjectId) && l.Member.UserId == userId && l.Member.Role == WigoRoles.Sponsor && l.Member.Status == ProjectMember.StatusActive)
            .Select(l => new { l.Member.ProjectId, l.Source.Name }).ToListAsync();
        return projects.Select(p => new SponsorProjectCard
        {
            Id = p.Id, Name = p.Name,
            Period = $"{(p.StartDate ?? WigoUi.ToLocal(p.CreatedDate)):dd/MM/yyyy} — {(p.EndDate == null ? "—" : p.EndDate.Value.ToString("dd/MM/yyyy"))}",
            SourceNames = links.Where(l => l.ProjectId == p.Id).Select(l => l.Name).ToList(),
        }).ToList();
    }

    public async Task<SponsorDashboardVm?> DashboardAsync(int projectId, string userId, bool mineOnly)
    {
        var project = await _ctx.Projects.AsNoTracking().Where(p => p.Id == projectId)
            .Select(p => new { p.Id, p.Name, p.Organization, p.StartDate, p.EndDate, p.CreatedDate, p.PublicEnabled, p.PublicToken }).FirstOrDefaultAsync();
        if (project == null) return null;

        var sources = await _ctx.FundingSources.AsNoTracking().Where(f => f.ProjectId == projectId).OrderBy(f => f.Id).ToListAsync();
        var myIds = (await MySourceIdsAsync(projectId, userId)).ToHashSet();
        var recorded = await _ctx.Expenses.AsNoTracking().Where(e => e.ProjectId == projectId && e.Status == ExpenseStatus.Recorded)
            .Select(e => new
            {
                e.Id, e.Amount, e.Description, e.Category, e.Vendor, e.FundingSourceName, e.CreatedDate, e.TransactionDate, e.DateTo,
            }).ToListAsync();

        var costs = recorded.Where(e => e.Amount < 0).ToList();
        var income = recorded.Where(e => e.Amount > 0).Sum(e => e.Amount);
        var vm = new SponsorDashboardVm
        {
            ProjectId = project.Id, ProjectName = project.Name,
            Organization = string.IsNullOrWhiteSpace(project.Organization) ? "Nhóm Nắng Ấm" : project.Organization,
            Period = $"{(project.StartDate ?? WigoUi.ToLocal(project.CreatedDate)):dd/MM/yyyy} — {(project.EndDate == null ? "—" : project.EndDate.Value.ToString("dd/MM/yyyy"))}",
            PublicEnabled = project.PublicEnabled, PublicToken = project.PublicToken,
            Received = sources.Sum(s => s.Amount) + income,
            Spent = costs.Sum(e => -e.Amount),
            MineOnly = mineOnly,
        };
        vm.MySources = sources.Where(s => myIds.Contains(s.Id)).Select(s => new SponsorSourceRow
        {
            Id = s.Id, Name = s.Name, Contributed = s.Amount, Spent = costs.Where(e => e.FundingSourceName == s.Name).Sum(e => -e.Amount),
        }).ToList();
        var myNames = vm.MySources.Select(s => s.Name).ToHashSet();

        // ---- dòng tiền (mới nhất trước), có bộ lọc "chỉ nguồn của tôi"
        var rows = recorded
            .Select(e => new { E = e, Date = e.DateTo ?? e.TransactionDate ?? WigoUi.ToLocal(e.CreatedDate), Mine = e.FundingSourceName != null && myNames.Contains(e.FundingSourceName) })
            .Where(x => !mineOnly || x.Mine)
            .OrderByDescending(x => x.Date).ThenByDescending(x => x.E.Id).ToList();
        vm.FlowTotal = rows.Count;
        var shown = rows.Take(SponsorDashboardVm.FlowCap).ToList();
        var shownIds = shown.Select(x => x.E.Id).ToHashSet();

        var invoiceVendors = (await _ctx.ExpenseInvoices.AsNoTracking()
                .Where(i => i.Expense.ProjectId == projectId && i.Vendor != null)
                .Select(i => new { i.ExpenseId, i.Vendor }).ToListAsync())
            .Where(x => shownIds.Contains(x.ExpenseId)).GroupBy(x => x.ExpenseId)
            .ToDictionary(g => g.Key, g => string.Join(", ", g.Select(x => x.Vendor!.Trim()).Where(v => v.Length > 0).Distinct()));
        // Chỉ lấy bản ĐÃ CHE và trạng thái; không bao giờ chọn SourceUrl (file gốc).
        var redactions = (await _ctx.EvidenceRedactions.AsNoTracking()
                .Where(r => r.Expense!.ProjectId == projectId && r.Expense.Status == ExpenseStatus.Recorded)
                .Select(r => new { r.Id, r.ExpenseId, r.Status, r.RedactedUrls }).ToListAsync())
            .Where(r => shownIds.Contains(r.ExpenseId)).ToList();

        vm.Flow = shown.Select(x =>
        {
            var e = x.E;
            var mine = redactions.Where(r => r.ExpenseId == e.Id).ToList();
            var visible = mine.Where(r => r.Status is RedactionStatus.Redacted or RedactionStatus.NotNeeded)
                .Select(r => (r.Id, Pages: (r.RedactedUrls ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries).Length)).Where(r => r.Pages > 0).ToList();
            var vendor = invoiceVendors.GetValueOrDefault(e.Id);
            if (string.IsNullOrWhiteSpace(vendor)) vendor = e.Vendor;
            return new SponsorFlowRow
            {
                ExpenseId = e.Id, Code = WigoExpense.ExpenseCode(e.Id), Date = x.Date,
                Title = string.IsNullOrWhiteSpace(e.Description) ? "Giao dịch" : e.Description!,
                Category = e.Category ?? (e.Amount > 0 ? "Khoản thu" : "Chưa phân hạng mục"),
                Vendor = string.IsNullOrWhiteSpace(vendor) ? null : vendor,
                Amount = Math.Abs(e.Amount), IsIncome = e.Amount > 0, FundingSource = e.FundingSourceName ?? "—", IsMine = x.Mine,
                Evidence = visible,
                EvidencePending = mine.Any(r => r.Status == RedactionStatus.Pending),
            };
        }).ToList();

        // ---- quyền lợi của các nguồn được gắn
        var benefits = await _ctx.SponsorBenefits.AsNoTracking().Where(b => b.ProjectId == projectId && myIds.Contains(b.FundingSourceId))
            .OrderBy(b => b.Status == SponsorBenefit.Done).ThenBy(b => b.DueDate ?? DateTime.MaxValue).ThenBy(b => b.Id).ToListAsync();
        vm.Benefits = benefits.Select(b => MapBenefit(b, sources.FirstOrDefault(s => s.Id == b.FundingSourceId)?.Name ?? "—")).ToList();

        // ---- khoản góp của chính tôi
        var contributions = await _ctx.SponsorContributions.AsNoTracking().Where(c => c.ProjectId == projectId && c.SubmittedByUserId == userId)
            .OrderByDescending(c => c.CreatedAt).Take(50).ToListAsync();
        vm.Contributions = contributions.Select(c => MapContribution(c, sources.FirstOrDefault(s => s.Id == c.FundingSourceId)?.Name ?? "—")).ToList();

        // ---- câu hỏi của chính tôi
        var questions = await _ctx.SponsorQuestions.AsNoTracking().Where(q => q.ProjectId == projectId && q.AskerUserId == userId)
            .OrderByDescending(q => q.AskedAt).Take(50).ToListAsync();
        vm.Questions = await MapQuestionsAsync(questions);

        // ---- thông báo riêng (đánh dấu đã đọc sau khi lấy)
        var notices = await _ctx.LeadNotifications.Where(n => n.ProjectId == projectId && n.TargetUserId == userId)
            .OrderByDescending(n => n.CreatedAt).Take(10).ToListAsync();
        vm.Notices = notices.Select(n => new SponsorNoticeRow { Title = n.Title, Message = n.Message, At = WigoUi.ToLocal(n.CreatedAt), IsRead = n.ReadAt != null }).ToList();
        if (notices.Any(n => n.ReadAt == null))
        {
            foreach (var n in notices.Where(n => n.ReadAt == null)) n.ReadAt = DateTime.UtcNow;
            await _ctx.SaveChangesAsync();
        }
        return vm;
    }

    private static SponsorBenefitRow MapBenefit(SponsorBenefit b, string sourceName) => new()
    {
        Id = b.Id, SourceId = b.FundingSourceId, SourceName = sourceName, Title = b.Title, Description = b.Description, DueDate = b.DueDate, Status = b.Status,
        ProofFiles = b.ProofUrlList, ProofIsPdf = b.ProofUrlList.Select(IsPdf).ToList(), ProofLink = b.ProofLink, IsPublic = b.IsPublic,
    };

    private static SponsorContributionRow MapContribution(SponsorContribution c, string sourceName) => new()
    {
        Id = c.Id, SourceId = c.FundingSourceId, SourceName = sourceName, SubmittedByName = c.SubmittedByName ?? "—", Amount = c.Amount, TransferDate = c.TransferDate,
        ProofCount = c.ProofUrlList.Count, ProofIsPdf = c.ProofUrlList.Select(IsPdf).ToList(), Note = c.Note, Status = c.Status,
        ReviewedByName = c.ReviewedByName, ReviewedAt = c.ReviewedAt == null ? null : WigoUi.ToLocal(c.ReviewedAt.Value), RejectReason = c.RejectReason, CreatedAt = WigoUi.ToLocal(c.CreatedAt),
    };

    private async Task<List<SponsorQuestionRow>> MapQuestionsAsync(List<SponsorQuestion> questions)
    {
        var ids = questions.Select(q => q.ExpenseId).Distinct().ToList();
        var exps = await _ctx.Expenses.AsNoTracking().Where(e => ids.Contains(e.Id)).Select(e => new { e.Id, e.Description, e.Amount }).ToListAsync();
        return questions.Select(q =>
        {
            var e = exps.FirstOrDefault(x => x.Id == q.ExpenseId);
            return new SponsorQuestionRow
            {
                Id = q.Id, ExpenseId = q.ExpenseId, ExpenseCode = WigoExpense.ExpenseCode(q.ExpenseId),
                ExpenseTitle = string.IsNullOrWhiteSpace(e?.Description) ? "Giao dịch" : e!.Description!, ExpenseAmount = Math.Abs(e?.Amount ?? 0),
                AskerName = q.AskerName ?? "—", Question = q.Question, Answer = q.Answer, AnsweredByName = q.AnsweredByName,
                AskedAt = WigoUi.ToLocal(q.AskedAt), AnsweredAt = q.AnsweredAt == null ? null : WigoUi.ToLocal(q.AnsweredAt.Value),
            };
        }).ToList();
    }

    public async Task<string?> EvidenceUrlAsync(int projectId, int redactionId, int page)
    {
        if (page < 0) return null;
        var urls = await _ctx.EvidenceRedactions.AsNoTracking()
            .Where(r => r.Id == redactionId && r.Expense!.ProjectId == projectId && r.Expense.Status == ExpenseStatus.Recorded
                        && (r.Status == RedactionStatus.Redacted || r.Status == RedactionStatus.NotNeeded))
            .Select(r => r.RedactedUrls).FirstOrDefaultAsync();
        var list = (urls ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries);
        return page < list.Length ? list[page] : null;
    }

    public async Task<string?> SponsorBenefitFileAsync(int projectId, int benefitId, int index, string userId)
    {
        var mine = await MySourceIdsAsync(projectId, userId);
        var b = await _ctx.SponsorBenefits.AsNoTracking().FirstOrDefaultAsync(x => x.Id == benefitId && x.ProjectId == projectId && mine.Contains(x.FundingSourceId));
        return PickUrl(b?.ProofUrlList, index);
    }

    public async Task<string?> SponsorContributionFileAsync(int projectId, int contributionId, int index, string userId)
    {
        var c = await _ctx.SponsorContributions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == contributionId && x.ProjectId == projectId && x.SubmittedByUserId == userId);
        return PickUrl(c?.ProofUrlList, index);
    }

    private static string? PickUrl(List<string>? list, int index) => list != null && index >= 0 && index < list.Count ? list[index] : null;

    public async Task<(bool Ok, string Message)> SubmitContributionAsync(int projectId, ClaimsPrincipal user, int sourceId, string? amount, string? transferDate, string? note, IReadOnlyList<IFormFile> files)
    {
        var userId = UserId(user);
        if (userId == null) return (false, "Bạn cần đăng nhập.");
        var mine = await MySourceIdsAsync(projectId, userId);
        if (!mine.Contains(sourceId)) return (false, "Bạn chỉ báo được khoản góp cho nguồn tài trợ mình đại diện.");
        var value = decimal.Round(ParseMoney(amount), 0);
        if (value <= 0) return (false, "Số tiền phải lớn hơn 0.");
        if (value > 100_000_000_000m) return (false, "Số tiền quá lớn.");
        if (!DateTime.TryParseExact(transferDate, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var date))
            return (false, "Vui lòng chọn ngày chuyển khoản.");
        if (date.Date > WigoUi.NowLocal().Date) return (false, "Ngày chuyển khoản không được ở tương lai.");
        if (files.Count == 0) return (false, "Vui lòng đính ảnh hoặc PDF chuyển khoản (bắt buộc).");
        var error = await SponsorFiles.ValidateAsync(files);
        if (error != null) return (false, error);
        if (await _ctx.SponsorContributions.CountAsync(c => c.ProjectId == projectId && c.SubmittedByUserId == userId && c.Status == SponsorContribution.Pending) >= 20)
            return (false, "Bạn đang có quá nhiều khoản chờ xác nhận. Vui lòng đợi người phụ trách xử lý.");
        note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (note is { Length: > 1000 }) note = note[..1000];

        var urls = await SponsorFiles.SaveAsync(_env.WebRootPath, SponsorFiles.ContributionFolder, files);
        var name = await ActorNameAsync(user);
        var sourceName = await _ctx.FundingSources.AsNoTracking().Where(f => f.Id == sourceId).Select(f => f.Name).FirstAsync();
        _ctx.SponsorContributions.Add(new SponsorContribution
        {
            ProjectId = projectId, FundingSourceId = sourceId, SubmittedByUserId = userId, SubmittedByName = name, Amount = value, TransferDate = date.Date,
            ProofUrls = string.Join('|', urls), Note = note, Status = SponsorContribution.Pending, CreatedAt = DateTime.UtcNow,
        });
        Log(projectId, null, "sponsor_contribution_submitted", name, userId, "sponsor", $"{name} · {sourceName} · {WigoUi.Money(value)} ngày {date:dd/MM/yyyy}");
        NotifyManagers(projectId, null, "sponsor_contribution", $"{name} báo đã chuyển {WigoUi.Money(value)}", $"Nguồn: {sourceName}. Mở tab Nhà tài trợ để xác nhận.", name);
        try { await _ctx.SaveChangesAsync(); }
        catch { UploadedFiles.DeleteUrls(_env.WebRootPath, urls); throw; }
        return (true, "Đã gửi. Người phụ trách sẽ xác nhận sau khi đối chiếu sao kê.");
    }

    public async Task<(bool Ok, string Message)> AskQuestionAsync(int projectId, ClaimsPrincipal user, int expenseId, string? text)
    {
        var userId = UserId(user);
        if (userId == null) return (false, "Bạn cần đăng nhập.");
        text = text?.Trim();
        if (string.IsNullOrEmpty(text)) return (false, "Vui lòng nhập câu hỏi.");
        if (text.Length > 1000) return (false, "Câu hỏi tối đa 1000 ký tự.");
        var expense = await _ctx.Expenses.AsNoTracking().Where(e => e.Id == expenseId && e.ProjectId == projectId && e.Status == ExpenseStatus.Recorded)
            .Select(e => new { e.Id, e.Description }).FirstOrDefaultAsync();
        if (expense == null) return (false, "Chỉ hỏi được về khoản đã ghi sổ của dự án.");
        if (await _ctx.SponsorQuestions.CountAsync(q => q.ProjectId == projectId && q.AskerUserId == userId && q.AnsweredAt == null) >= 20)
            return (false, "Bạn đang có quá nhiều câu hỏi chưa được trả lời.");
        var name = await ActorNameAsync(user);
        _ctx.SponsorQuestions.Add(new SponsorQuestion
        {
            ProjectId = projectId, ExpenseId = expenseId, AskerUserId = userId, AskerName = name, Question = text, AskedAt = DateTime.UtcNow,
        });
        var code = WigoExpense.ExpenseCode(expenseId);
        Log(projectId, expenseId, "sponsor_question_asked", name, userId, "sponsor", $"{code}: {text}");
        NotifyManagers(projectId, expenseId, "sponsor_question", $"{name} hỏi về {code}", text, name);
        await _ctx.SaveChangesAsync();
        return (true, "Đã gửi câu hỏi. Bạn sẽ nhận thông báo khi có trả lời.");
    }

    // ================================================================== phía quản lý

    public async Task<Dictionary<int, HashSet<int>>> LinksAsync(int projectId) =>
        (await _ctx.SponsorSourceLinks.AsNoTracking().Where(l => l.Member.ProjectId == projectId)
            .Select(l => new { l.ProjectMemberId, l.FundingSourceId }).ToListAsync())
        .GroupBy(l => l.ProjectMemberId).ToDictionary(g => g.Key, g => g.Select(x => x.FundingSourceId).ToHashSet());

    public async Task<SponsorManageVm> ManageAsync(int projectId)
    {
        var sources = await _ctx.FundingSources.AsNoTracking().Where(f => f.ProjectId == projectId).ToDictionaryAsync(f => f.Id, f => f.Name);
        var links = await LinksAsync(projectId);
        var members = await _ctx.ProjectMembers.AsNoTracking().Where(m => m.ProjectId == projectId && m.Role == WigoRoles.Sponsor && m.UserId != null)
            .Select(m => new { m.Id, m.DisplayName, m.Email, m.Status, UserName = m.User!.FullName, Phone = m.User.PhoneNumber }).ToListAsync();
        var vm = new SponsorManageVm
        {
            Members = members.Select(m => new SponsorMemberRow
            {
                MemberId = m.Id, Name = m.DisplayName ?? m.UserName ?? m.Email ?? m.Phone ?? "Nhà tài trợ", Contact = m.Email ?? m.Phone ?? "—",
                IsDisabled = m.Status == ProjectMember.StatusDisabled, SourceIds = links.GetValueOrDefault(m.Id) ?? new(),
            }).OrderBy(m => m.IsDisabled).ThenBy(m => m.Name).ToList(),
        };
        vm.Benefits = (await _ctx.SponsorBenefits.AsNoTracking().Where(b => b.ProjectId == projectId).OrderBy(b => b.FundingSourceId).ThenBy(b => b.Id).ToListAsync())
            .Select(b => MapBenefit(b, sources.GetValueOrDefault(b.FundingSourceId, "—"))).ToList();
        vm.Contributions = (await _ctx.SponsorContributions.AsNoTracking().Where(c => c.ProjectId == projectId).ToListAsync())
            .OrderBy(c => c.Status == SponsorContribution.Pending ? 0 : 1).ThenByDescending(c => c.CreatedAt)
            .Select(c => MapContribution(c, sources.GetValueOrDefault(c.FundingSourceId, "—"))).ToList();
        var questions = (await _ctx.SponsorQuestions.AsNoTracking().Where(q => q.ProjectId == projectId).ToListAsync())
            .OrderBy(q => q.AnsweredAt == null ? 0 : 1).ThenByDescending(q => q.AskedAt).ToList();
        vm.Questions = await MapQuestionsAsync(questions);
        return vm;
    }

    public async Task<int> PendingCountAsync(int projectId) =>
        await _ctx.SponsorContributions.CountAsync(c => c.ProjectId == projectId && c.Status == SponsorContribution.Pending)
        + await _ctx.SponsorQuestions.CountAsync(q => q.ProjectId == projectId && q.AnsweredAt == null);

    public Task<bool> MemberHasSourcesAsync(int projectId, int memberId) =>
        _ctx.SponsorSourceLinks.AnyAsync(l => l.ProjectMemberId == memberId && l.Member.ProjectId == projectId);

    public async Task<(bool Ok, string Message)> SetMemberSourcesAsync(int projectId, int memberId, IEnumerable<int>? sourceIds, ClaimsPrincipal by)
    {
        var member = await _ctx.ProjectMembers.FirstOrDefaultAsync(m => m.Id == memberId && m.ProjectId == projectId);
        if (member == null) return (false, "Không tìm thấy thành viên.");
        if (member.Role != WigoRoles.Sponsor) return (false, "Chỉ gắn nguồn tài trợ cho thành viên có vai trò Nhà tài trợ.");
        var projectSources = await _ctx.FundingSources.AsNoTracking().Where(f => f.ProjectId == projectId).ToDictionaryAsync(f => f.Id, f => f.Name);
        var wanted = (sourceIds ?? Array.Empty<int>()).Where(projectSources.ContainsKey).ToHashSet();
        var existing = await _ctx.SponsorSourceLinks.Where(l => l.ProjectMemberId == memberId).ToListAsync();
        var toRemove = existing.Where(l => !wanted.Contains(l.FundingSourceId)).ToList();
        var toAdd = wanted.Where(id => existing.All(l => l.FundingSourceId != id)).ToList();
        if (toRemove.Count == 0 && toAdd.Count == 0) return (true, "Không có thay đổi.");
        _ctx.SponsorSourceLinks.RemoveRange(toRemove);
        foreach (var id in toAdd) _ctx.SponsorSourceLinks.Add(new SponsorSourceLink { ProjectMemberId = memberId, FundingSourceId = id, CreatedAt = DateTime.UtcNow });
        var name = member.DisplayName ?? member.Email ?? "nhà tài trợ";
        var list = wanted.Count == 0 ? "(không nguồn nào)" : string.Join(", ", wanted.Select(id => projectSources[id]));
        Log(projectId, null, "sponsor_sources", await ActorNameAsync(by), UserId(by), "lead", $"{name} → {list}");
        await _ctx.SaveChangesAsync();
        return (true, wanted.Count == 0 ? $"{name} chưa đại diện nguồn nào." : $"{name} đại diện: {list}.");
    }

    public async Task<(bool Ok, string Message)> SaveBenefitAsync(int projectId, int? benefitId, int sourceId, string? title, string? description, string? dueDate, string? status, string? proofLink, bool isPublic, IReadOnlyList<IFormFile> proofs, ClaimsPrincipal by)
    {
        title = title?.Trim();
        if (string.IsNullOrEmpty(title)) return (false, "Vui lòng nhập tên quyền lợi.");
        if (title.Length > 200) return (false, "Tên quyền lợi tối đa 200 ký tự.");
        description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        if (description is { Length: > 2000 }) return (false, "Mô tả tối đa 2000 ký tự.");
        if (!await _ctx.FundingSources.AnyAsync(f => f.Id == sourceId && f.ProjectId == projectId)) return (false, "Nguồn tài trợ không thuộc dự án này.");
        DateTime? due = null;
        if (!string.IsNullOrWhiteSpace(dueDate))
        {
            if (!DateTime.TryParseExact(dueDate, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d)) return (false, "Hạn thực hiện không hợp lệ.");
            due = d.Date;
        }
        status = status == SponsorBenefit.Done ? SponsorBenefit.Done : SponsorBenefit.Planned;
        proofLink = string.IsNullOrWhiteSpace(proofLink) ? null : proofLink.Trim();
        if (proofLink != null && (proofLink.Length > 500 || !Uri.TryCreate(proofLink, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)))
            return (false, "Link minh chứng phải bắt đầu bằng http:// hoặc https://.");

        SponsorBenefit? b = null;
        if (benefitId != null)
        {
            b = await _ctx.SponsorBenefits.FirstOrDefaultAsync(x => x.Id == benefitId && x.ProjectId == projectId);
            if (b == null) return (false, "Không tìm thấy quyền lợi.");
        }
        var currentCount = b?.ProofUrlList.Count ?? 0;
        if (currentCount + proofs.Count > SponsorBenefit.MaxProofs) return (false, $"Mỗi quyền lợi tối đa {SponsorBenefit.MaxProofs} file minh chứng.");
        var error = await SponsorFiles.ValidateAsync(proofs);
        if (error != null) return (false, error);

        var urls = proofs.Count == 0 ? new List<string>() : await SponsorFiles.SaveAsync(_env.WebRootPath, SponsorFiles.BenefitFolder, proofs);
        var actor = await ActorNameAsync(by);
        if (b == null)
        {
            b = new SponsorBenefit { ProjectId = projectId, CreatedAt = DateTime.UtcNow, CreatedByName = actor };
            _ctx.SponsorBenefits.Add(b);
        }
        else b.UpdatedAt = DateTime.UtcNow;
        b.FundingSourceId = sourceId; b.Title = title; b.Description = description; b.DueDate = due; b.Status = status; b.ProofLink = proofLink; b.IsPublic = isPublic;
        if (urls.Count > 0) b.ProofUrls = string.Join('|', b.ProofUrlList.Concat(urls));
        Log(projectId, null, "sponsor_benefit_saved", actor, UserId(by), "lead", $"{title} · {(status == SponsorBenefit.Done ? "đã thực hiện" : "dự kiến")}{(isPublic ? " · công khai" : "")}");
        try { await _ctx.SaveChangesAsync(); }
        catch { UploadedFiles.DeleteUrls(_env.WebRootPath, urls); throw; }
        return (true, benefitId == null ? "Đã thêm quyền lợi." : "Đã lưu quyền lợi.");
    }

    public async Task<(bool Ok, string Message)> RemoveBenefitProofAsync(int projectId, int benefitId, int index, ClaimsPrincipal by)
    {
        var b = await _ctx.SponsorBenefits.FirstOrDefaultAsync(x => x.Id == benefitId && x.ProjectId == projectId);
        if (b == null) return (false, "Không tìm thấy quyền lợi.");
        var list = b.ProofUrlList;
        if (index < 0 || index >= list.Count) return (false, "Không tìm thấy file minh chứng.");
        var url = list[index];
        list.RemoveAt(index);
        b.ProofUrls = list.Count == 0 ? null : string.Join('|', list);
        b.UpdatedAt = DateTime.UtcNow;
        await _ctx.SaveChangesAsync();
        UploadedFiles.DeleteUrls(_env.WebRootPath, new[] { url });
        return (true, "Đã xóa file minh chứng.");
    }

    public async Task<(bool Ok, string Message)> DeleteBenefitAsync(int projectId, int benefitId, ClaimsPrincipal by)
    {
        var b = await _ctx.SponsorBenefits.FirstOrDefaultAsync(x => x.Id == benefitId && x.ProjectId == projectId);
        if (b == null) return (false, "Không tìm thấy quyền lợi.");
        var urls = b.ProofUrlList;
        _ctx.SponsorBenefits.Remove(b);
        Log(projectId, null, "sponsor_benefit_deleted", await ActorNameAsync(by), UserId(by), "lead", b.Title);
        await _ctx.SaveChangesAsync();
        UploadedFiles.DeleteUrls(_env.WebRootPath, urls);
        return (true, "Đã xóa quyền lợi.");
    }

    public async Task<string?> ManagerBenefitFileAsync(int projectId, int benefitId, int index)
    {
        var b = await _ctx.SponsorBenefits.AsNoTracking().FirstOrDefaultAsync(x => x.Id == benefitId && x.ProjectId == projectId);
        return PickUrl(b?.ProofUrlList, index);
    }

    public async Task<string?> ManagerContributionFileAsync(int projectId, int contributionId, int index)
    {
        var c = await _ctx.SponsorContributions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == contributionId && x.ProjectId == projectId);
        return PickUrl(c?.ProofUrlList, index);
    }

    public async Task<(bool Ok, string Message)> ConfirmContributionAsync(int projectId, int contributionId, ClaimsPrincipal by)
    {
        var c = await _ctx.SponsorContributions.AsNoTracking().Include(x => x.Source).FirstOrDefaultAsync(x => x.Id == contributionId && x.ProjectId == projectId);
        if (c == null) return (false, "Không tìm thấy khoản góp.");
        if (c.Status != SponsorContribution.Pending) return (false, "Khoản góp này đã được xử lý.");
        var actor = await ActorNameAsync(by);
        var actorId = UserId(by);
        var now = DateTime.UtcNow;
        await using var tx = await _ctx.Database.BeginTransactionAsync();
        // Chặn xác nhận hai lần: chỉ dòng đang "pending" mới chuyển được sang "confirmed" (kiểm ngay trong câu UPDATE).
        var changed = await _ctx.SponsorContributions.Where(x => x.Id == contributionId && x.ProjectId == projectId && x.Status == SponsorContribution.Pending)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, SponsorContribution.Confirmed).SetProperty(x => x.ReviewedByUserId, actorId)
                .SetProperty(x => x.ReviewedByName, actor).SetProperty(x => x.ReviewedAt, now).SetProperty(x => x.RejectReason, (string?)null));
        if (changed == 0) return (false, "Khoản góp này đã được xử lý.");
        var amount = c.Amount;
        await _ctx.FundingSources.Where(f => f.Id == c.FundingSourceId && f.ProjectId == projectId)
            .ExecuteUpdateAsync(s => s.SetProperty(f => f.Amount, f => f.Amount + amount));
        Log(projectId, null, "sponsor_contribution_confirmed", actor, actorId, "lead", $"{c.SubmittedByName} · {c.Source.Name} · +{WigoUi.Money(amount)}");
        NotifySponsor(projectId, c.SubmittedByUserId, "sponsor_contribution_confirmed", $"Đã xác nhận khoản góp {WigoUi.Money(amount)}", $"Nguồn {c.Source.Name} đã được cộng thêm. Cảm ơn bạn!");
        await _ctx.SaveChangesAsync();
        await tx.CommitAsync();
        return (true, $"Đã xác nhận và cộng {WigoUi.Money(amount)} vào nguồn {c.Source.Name}.");
    }

    public async Task<(bool Ok, string Message)> RejectContributionAsync(int projectId, int contributionId, string? reason, ClaimsPrincipal by)
    {
        reason = reason?.Trim();
        if (string.IsNullOrEmpty(reason)) return (false, "Vui lòng ghi lý do từ chối.");
        if (reason.Length > 500) reason = reason[..500];
        var c = await _ctx.SponsorContributions.AsNoTracking().Include(x => x.Source).FirstOrDefaultAsync(x => x.Id == contributionId && x.ProjectId == projectId);
        if (c == null) return (false, "Không tìm thấy khoản góp.");
        if (c.Status != SponsorContribution.Pending) return (false, "Khoản góp này đã được xử lý.");
        var actor = await ActorNameAsync(by);
        var actorId = UserId(by);
        var now = DateTime.UtcNow;
        var changed = await _ctx.SponsorContributions.Where(x => x.Id == contributionId && x.ProjectId == projectId && x.Status == SponsorContribution.Pending)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, SponsorContribution.Rejected).SetProperty(x => x.ReviewedByUserId, actorId)
                .SetProperty(x => x.ReviewedByName, actor).SetProperty(x => x.ReviewedAt, now).SetProperty(x => x.RejectReason, reason));
        if (changed == 0) return (false, "Khoản góp này đã được xử lý.");
        Log(projectId, null, "sponsor_contribution_rejected", actor, actorId, "lead", $"{c.SubmittedByName} · {c.Source.Name} · {WigoUi.Money(c.Amount)} · {reason}");
        NotifySponsor(projectId, c.SubmittedByUserId, "sponsor_contribution_rejected", $"Khoản góp {WigoUi.Money(c.Amount)} chưa được xác nhận", $"Lý do: {reason}");
        await _ctx.SaveChangesAsync();
        return (true, "Đã từ chối khoản góp.");
    }

    public async Task<(bool Ok, string Message)> AnswerQuestionAsync(int projectId, int questionId, string? answer, ClaimsPrincipal by)
    {
        answer = answer?.Trim();
        if (string.IsNullOrEmpty(answer)) return (false, "Vui lòng nhập câu trả lời.");
        if (answer.Length > 2000) return (false, "Câu trả lời tối đa 2000 ký tự.");
        var q = await _ctx.SponsorQuestions.FirstOrDefaultAsync(x => x.Id == questionId && x.ProjectId == projectId);
        if (q == null) return (false, "Không tìm thấy câu hỏi.");
        if (q.AnsweredAt != null) return (false, "Câu hỏi này đã được trả lời.");
        var actor = await ActorNameAsync(by);
        q.Answer = answer; q.AnsweredAt = DateTime.UtcNow; q.AnsweredByName = actor; q.AnsweredByUserId = UserId(by);
        var code = WigoExpense.ExpenseCode(q.ExpenseId);
        Log(projectId, q.ExpenseId, "sponsor_question_answered", actor, UserId(by), "lead", $"{code}: {answer}");
        NotifySponsor(projectId, q.AskerUserId, "sponsor_question_answered", $"Đã có trả lời cho câu hỏi về {code}", answer);
        try { await _ctx.SaveChangesAsync(); }
        catch (DbUpdateConcurrencyException) { return (false, "Câu hỏi này đã được trả lời."); }
        return (true, "Đã gửi câu trả lời.");
    }

    // ================================================================== cổng công khai

    public async Task<List<PublicBenefitRow>> PublicBenefitsAsync(int projectId) =>
        (await _ctx.SponsorBenefits.AsNoTracking().Where(b => b.ProjectId == projectId && b.IsPublic).Include(b => b.Source)
            .OrderBy(b => b.FundingSourceId).ThenBy(b => b.Id).ToListAsync())
        .Select(b => new PublicBenefitRow
        {
            Id = b.Id, SourceName = b.Source.Name, Title = b.Title, Description = b.Description, IsDone = b.Status == SponsorBenefit.Done, DueDate = b.DueDate,
            ProofIsPdf = b.ProofUrlList.Select(IsPdf).ToList(), ProofLink = b.ProofLink,
        }).ToList();

    public async Task<string?> PublicBenefitFileAsync(int projectId, int benefitId, int index)
    {
        var b = await _ctx.SponsorBenefits.AsNoTracking().FirstOrDefaultAsync(x => x.Id == benefitId && x.ProjectId == projectId && x.IsPublic);
        return PickUrl(b?.ProofUrlList, index);
    }
}
