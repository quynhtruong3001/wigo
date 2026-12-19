using System.Globalization;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Wigo.Data;
using Wigo.Helpers;
using Wigo.Models;
using Wigo.Models.Enums;
using Wigo.ViewModels;

namespace Wigo.Services;

/// <summary>
/// Hoàn tiền cho người ứng trước (1w30): một giao dịch cần hoàn có thể được hoàn nhiều lần cho tới khi đủ số đã duyệt,
/// mỗi lần bắt buộc có chứng từ chuyển khoản. Người gọi (controller) kiểm quyền duyệt (WigoRoles.CanApprove);
/// service dùng IProjectAccessService.IsSubmitterDisabledAsync để tạm giữ khoản hoàn của người nộp bị vô hiệu hóa.
/// </summary>
public interface IRefundService
{
    /// <summary>null khi giao dịch không cần hoàn. full = người xem có quyền duyệt (số tài khoản đầy đủ, mã QR, ghi nhận được).</summary>
    Task<WigoRefund?> GetAsync(int expenseId, bool full);
    Task<(bool Ok, string Message)> AddAsync(int expenseId, decimal amount, string? paidOn, IFormFile? proof, string? note, ClaimsPrincipal by);
    Task<(int ExpenseId, int ProjectId)?> LocateAsync(int refundId);
    Task<(bool Ok, string Message)> DeleteAsync(int refundId, ClaimsPrincipal by);
    /// <summary>Đường dẫn file chứng từ hoàn tiền; expenseId khác null thì lần hoàn phải thuộc giao dịch đó.</summary>
    Task<string?> ProofUrlAsync(int refundId, int? expenseId = null);
    Task<(List<WigoRefundQueueRow> Rows, Dictionary<string, int> Counts)> QueueAsync(int projectId, string? filter);
    /// <summary>Số giao dịch chờ hoàn hoặc hoàn một phần (không tính tạm giữ), cho huy hiệu trên tab dự án.</summary>
    Task<int> OpenCountAsync(int projectId);
}

public class RefundService : IRefundService
{
    public const long MaxProofBytes = 10 * 1024 * 1024;
    private static readonly string[] AllowedExtensions = { ".jpg", ".jpeg", ".png", ".webp", ".pdf" };

    private readonly WigoDbContext _ctx;
    private readonly IWebHostEnvironment _env;
    private readonly IProjectAccessService _access;

    public RefundService(WigoDbContext ctx, IWebHostEnvironment env, IProjectAccessService access)
    {
        _ctx = ctx;
        _env = env;
        _access = access;
    }

    private static string? UserId(ClaimsPrincipal user) => user.FindFirstValue(ClaimTypes.NameIdentifier);

    private async Task<string> ActorNameAsync(ClaimsPrincipal by)
    {
        var id = UserId(by);
        var name = id == null ? null : await _ctx.Users.AsNoTracking().Where(u => u.Id == id).Select(u => u.FullName ?? u.Email).FirstOrDefaultAsync();
        return name ?? by.Identity?.Name ?? "Người phụ trách";
    }

    private void Log(int projectId, int expenseId, string action, string actor, string? actorId, string detail) =>
        _ctx.AuditLogs.Add(new AuditLog { ProjectId = projectId, ExpenseId = expenseId, Action = action, ActorName = actor, ActorUserId = actorId, ActorRole = "lead", Detail = detail.Length > 1000 ? detail[..1000] : detail, CreatedAt = DateTime.UtcNow });

    private static string BankName(string? bankName, string? bin) => bankName ?? (bin == null ? "Chưa có" : VietQr.BankLabel(bin));

    public static string NormalizeFilter(string? filter)
    {
        var f = (filter ?? string.Empty).Trim().ToLowerInvariant();
        return f is "open" or "hold" or "notready" or "done" or "all" ? f : "open";
    }

    public async Task<WigoRefund?> GetAsync(int expenseId, bool full)
    {
        var e = await _ctx.Expenses.AsNoTracking()
            .Where(x => x.Id == expenseId && x.NeedsRefund)
            .Select(x => new
            {
                x.Id, x.ProjectId, x.Amount, x.Status, x.CreatedByUserId, x.SubmitLinkId, x.SubmitterName, x.SubmitterPhone,
                x.RefundBankBin, x.RefundBankName, x.RefundAccountNumber, x.RefundAccountName, x.RefundQrUrl
            }).FirstOrDefaultAsync();
        if (e == null) return null;

        var history = (await _ctx.ExpenseRefunds.AsNoTracking()
            .Where(r => r.ExpenseId == expenseId)
            .OrderBy(r => r.PaidOn).ThenBy(r => r.Id)
            .Select(r => new { r.Id, r.Amount, r.PaidOn, r.Note, r.CreatedByName, r.CreatedAt })
            .ToListAsync())
            .Select(r => new WigoRefundPayment
            {
                Id = r.Id, Amount = r.Amount, PaidOn = r.PaidOn, Note = r.Note, ByName = r.CreatedByName, CreatedAt = WigoUi.ToLocal(r.CreatedAt),
            }).ToList();

        var refunded = history.Sum(p => p.Amount);
        var disabled = await _access.IsSubmitterDisabledAsync(e.ProjectId, e.CreatedByUserId);
        // Khoản chi lưu Amount âm (WigoUiService.SubmitCoreAsync); số phải hoàn là giá trị tuyệt đối.
        var approved = Math.Abs(e.Amount);
        var status = RefundRules.Status(true, e.Status, approved, refunded, disabled);
        var remaining = RefundRules.Remaining(approved, refunded);
        var isGuest = e.SubmitLinkId != null;
        var linkLabel = isGuest
            ? await _ctx.ProjectSubmitLinks.AsNoTracking().Where(l => l.Id == e.SubmitLinkId).Select(l => l.Label).FirstOrDefaultAsync()
            : null;
        var canRecord = full && RefundRules.IsOpen(status) && remaining > 0
            && !string.IsNullOrEmpty(e.RefundBankBin) && !string.IsNullOrEmpty(e.RefundAccountNumber);
        var transferNote = RefundRules.TransferNote(e.Id);

        return new WigoRefund
        {
            ExpenseId = e.Id,
            IsGuest = isGuest,
            LinkLabel = linkLabel,
            Name = e.SubmitterName ?? (isGuest ? "Người ngoài" : "Người nộp"),
            BankName = BankName(e.RefundBankName, e.RefundBankBin),
            BankBin = e.RefundBankBin,
            AccountNumberMasked = VietQr.Mask(e.RefundAccountNumber),
            AccountName = e.RefundAccountName,
            HasQr = !string.IsNullOrEmpty(e.RefundQrUrl),
            AccountNumberFull = full ? e.RefundAccountNumber : null,
            Phone = full && isGuest ? e.SubmitterPhone : null,
            Status = status,
            Amount = approved,
            Refunded = refunded,
            Remaining = remaining,
            CanRecord = canRecord,
            QrPayload = canRecord ? VietQr.BuildPayload(e.RefundBankBin, e.RefundAccountNumber, remaining, transferNote) : null,
            TransferNote = transferNote,
            History = history,
        };
    }

    public async Task<(bool Ok, string Message)> AddAsync(int expenseId, decimal amount, string? paidOn, IFormFile? proof, string? note, ClaimsPrincipal by)
    {
        var e = await _ctx.Expenses.FirstOrDefaultAsync(x => x.Id == expenseId);
        if (e == null || !e.NeedsRefund) return (false, "Giao dịch này không cần hoàn tiền.");
        if (e.Status != ExpenseStatus.Recorded) return (false, "Chỉ hoàn tiền sau khi giao dịch đã được duyệt.");
        if (await _access.IsSubmitterDisabledAsync(e.ProjectId, e.CreatedByUserId))
            return (false, "Người nộp đang bị vô hiệu hóa trong dự án nên khoản hoàn tiền bị tạm giữ. Mở lại thành viên trước khi hoàn.");

        amount = decimal.Round(amount, 0);
        if (amount <= 0) return (false, "Số tiền hoàn phải lớn hơn 0.");
        var refunded = await _ctx.ExpenseRefunds.Where(r => r.ExpenseId == expenseId).SumAsync(r => (decimal?)r.Amount) ?? 0;
        var remaining = RefundRules.Remaining(Math.Abs(e.Amount), refunded);
        if (amount > remaining) return (false, $"Số tiền hoàn vượt số còn phải hoàn ({WigoUi.Money(remaining)}).");

        var today = WigoUi.NowLocal().Date;
        var date = DateTime.TryParseExact(paidOn, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed) ? parsed.Date : today;
        if (date > today) return (false, "Ngày chuyển khoản không được ở tương lai.");

        if (proof == null || proof.Length == 0) return (false, "Vui lòng đính ảnh hoặc PDF chuyển khoản (bắt buộc).");
        if (proof.Length > MaxProofBytes) return (false, "File chuyển khoản lớn hơn 10 MB.");
        var ext = Path.GetExtension(proof.FileName).ToLowerInvariant();
        if (!AllowedExtensions.Contains(ext)) return (false, "Chỉ nhận ảnh JPG, PNG, WEBP hoặc PDF.");
        if (!await MatchesSignatureAsync(proof, ext)) return (false, "File không đúng định dạng ảnh hoặc PDF.");

        var folder = Path.Combine(_env.WebRootPath, "uploads", "refunds");
        Directory.CreateDirectory(folder);
        var stored = Guid.NewGuid().ToString("N") + ext;
        await using (var input = proof.OpenReadStream())
        await using (var output = File.Create(Path.Combine(folder, stored)))
            await input.CopyToAsync(output);
        var url = $"/uploads/refunds/{stored}";

        note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (note is { Length: > 300 }) note = note[..300];

        var actor = await ActorNameAsync(by);
        var actorId = UserId(by);
        // Chống vượt số còn lại khi hai người duyệt ghi nhận cùng lúc: khóa dòng giao dịch (UPDLOCK) trong một giao dịch,
        // đọc lại tổng đã hoàn rồi mới ghi; người đến sau chờ khóa và thấy số còn lại đã giảm.
        try
        {
            await using var tx = await _ctx.Database.BeginTransactionAsync();
            await _ctx.Database.ExecuteSqlInterpolatedAsync($"SELECT Id FROM Expenses WITH (UPDLOCK, ROWLOCK) WHERE Id = {expenseId}");
            refunded = await _ctx.ExpenseRefunds.Where(r => r.ExpenseId == expenseId).SumAsync(r => (decimal?)r.Amount) ?? 0;
            remaining = RefundRules.Remaining(Math.Abs(e.Amount), refunded);
            if (amount > remaining)
            {
                await tx.RollbackAsync();
                UploadedFiles.DeleteUrls(_env.WebRootPath, new[] { url });
                return (false, $"Số tiền hoàn vượt số còn phải hoàn ({WigoUi.Money(remaining)}). Có thể người duyệt khác vừa ghi nhận một lần hoàn; hãy tải lại trang.");
            }
            _ctx.ExpenseRefunds.Add(new ExpenseRefund
            {
                ExpenseId = e.Id, Amount = amount, PaidOn = date, ProofUrl = url, Note = note,
                CreatedByUserId = actorId, CreatedByName = actor, CreatedAt = DateTime.UtcNow,
            });
            Log(e.ProjectId, e.Id, "refund_recorded", actor, actorId,
                $"{WigoUi.Code(e.Id)} · hoàn {WigoUi.Money(amount)} ngày {date:dd/MM/yyyy} · còn {WigoUi.Money(remaining - amount)}");
            await _ctx.SaveChangesAsync();
            await tx.CommitAsync();
        }
        catch
        {
            UploadedFiles.DeleteUrls(_env.WebRootPath, new[] { url });
            throw;
        }
        return (true, remaining - amount == 0 ? "Đã hoàn đủ số tiền đã duyệt." : $"Đã ghi nhận, còn {WigoUi.Money(remaining - amount)} phải hoàn.");
    }

    private static async Task<bool> MatchesSignatureAsync(IFormFile file, string ext)
    {
        var header = new byte[12];
        await using var s = file.OpenReadStream();
        var read = await s.ReadAsync(header.AsMemory(0, header.Length));
        return ext switch
        {
            ".jpg" or ".jpeg" => read >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF,
            ".png" => read >= 4 && header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47,
            ".webp" => read >= 12 && header[0] == (byte)'R' && header[1] == (byte)'I' && header[2] == (byte)'F' && header[3] == (byte)'F'
                && header[8] == (byte)'W' && header[9] == (byte)'E' && header[10] == (byte)'B' && header[11] == (byte)'P',
            ".pdf" => read >= 4 && header[0] == (byte)'%' && header[1] == (byte)'P' && header[2] == (byte)'D' && header[3] == (byte)'F',
            _ => false,
        };
    }

    public async Task<(int ExpenseId, int ProjectId)?> LocateAsync(int refundId)
    {
        var row = await _ctx.ExpenseRefunds.AsNoTracking().Where(r => r.Id == refundId)
            .Select(r => new { r.ExpenseId, r.Expense.ProjectId }).FirstOrDefaultAsync();
        if (row == null) return null;
        return (row.ExpenseId, row.ProjectId);
    }

    public async Task<(bool Ok, string Message)> DeleteAsync(int refundId, ClaimsPrincipal by)
    {
        var r = await _ctx.ExpenseRefunds.Include(x => x.Expense).FirstOrDefaultAsync(x => x.Id == refundId);
        if (r == null) return (false, "Không tìm thấy lần hoàn tiền.");
        var projectId = r.Expense.ProjectId;
        var expenseId = r.ExpenseId;
        var amount = r.Amount;
        var paidOn = r.PaidOn;
        var url = r.ProofUrl;
        _ctx.ExpenseRefunds.Remove(r);
        Log(projectId, expenseId, "refund_deleted", await ActorNameAsync(by), UserId(by),
            $"{WigoUi.Code(expenseId)} · xóa lần hoàn {WigoUi.Money(amount)} ngày {paidOn:dd/MM/yyyy}");
        await _ctx.SaveChangesAsync();
        UploadedFiles.DeleteUrls(_env.WebRootPath, new[] { url });
        return (true, "Đã xóa lần hoàn tiền.");
    }

    public async Task<string?> ProofUrlAsync(int refundId, int? expenseId = null)
    {
        var q = _ctx.ExpenseRefunds.AsNoTracking().Where(r => r.Id == refundId);
        if (expenseId != null) q = q.Where(r => r.ExpenseId == expenseId.Value);
        return await q.Select(r => r.ProofUrl).FirstOrDefaultAsync();
    }

    public async Task<(List<WigoRefundQueueRow> Rows, Dictionary<string, int> Counts)> QueueAsync(int projectId, string? filter)
    {
        var expenses = await _ctx.Expenses.AsNoTracking()
            .Where(e => e.ProjectId == projectId && e.NeedsRefund)
            .Select(e => new
            {
                e.Id, e.Amount, e.Status, e.CreatedByUserId, e.SubmitLinkId, e.SubmitterName, e.Description, e.ReviewedAt,
                e.RefundBankName, e.RefundBankBin, e.RefundAccountNumber,
                Refunded = e.Refunds.Sum(r => (decimal?)r.Amount) ?? 0
            }).ToListAsync();

        var disabledIds = (await _ctx.ProjectMembers.AsNoTracking()
            .Where(m => m.ProjectId == projectId && m.Status == ProjectMember.StatusDisabled && m.UserId != null)
            .Select(m => m.UserId!).ToListAsync()).ToHashSet();
        var linkLabels = await _ctx.ProjectSubmitLinks.AsNoTracking()
            .Where(l => l.ProjectId == projectId).ToDictionaryAsync(l => l.Id, l => l.Label);

        var rows = expenses.Select(e =>
        {
            var isGuest = e.SubmitLinkId != null;
            var disabled = e.CreatedByUserId is { } uid && disabledIds.Contains(uid);
            var approved = Math.Abs(e.Amount);
            var status = RefundRules.Status(true, e.Status, approved, e.Refunded, disabled);
            return new WigoRefundQueueRow
            {
                ExpenseId = e.Id,
                Code = WigoUi.Code(e.Id),
                SubmitterName = e.SubmitterName ?? (isGuest ? "Người ngoài" : "Người nộp"),
                IsGuest = isGuest,
                LinkLabel = isGuest && e.SubmitLinkId is { } linkId ? linkLabels.GetValueOrDefault(linkId) : null,
                Description = e.Description,
                Amount = approved,
                Refunded = e.Refunded,
                Remaining = RefundRules.Remaining(approved, e.Refunded),
                Status = status,
                ReviewedAt = e.ReviewedAt == null ? null : WigoUi.ToLocal(e.ReviewedAt.Value),
                BankName = BankName(e.RefundBankName, e.RefundBankBin),
                AccountNumberMasked = VietQr.Mask(e.RefundAccountNumber),
            };
        }).ToList();

        var counts = rows.GroupBy(r => r.Status).ToDictionary(g => g.Key, g => g.Count());

        var normalized = NormalizeFilter(filter);
        var filtered = normalized switch
        {
            "hold" => rows.Where(r => r.Status == RefundRules.OnHold).ToList(),
            "notready" => rows.Where(r => r.Status == RefundRules.NotReady).ToList(),
            "done" => rows.Where(r => r.Status == RefundRules.Done).ToList(),
            "all" => rows,
            _ => rows.Where(r => RefundRules.IsOpen(r.Status)).ToList(),
        };
        var sorted = normalized == "open"
            ? filtered.OrderBy(r => r.ReviewedAt ?? DateTime.MaxValue).ThenBy(r => r.ExpenseId).ToList()
            : filtered.OrderByDescending(r => r.ExpenseId).ToList();
        return (sorted, counts);
    }

    public async Task<int> OpenCountAsync(int projectId)
    {
        var (_, counts) = await QueueAsync(projectId, "open");
        return counts.GetValueOrDefault(RefundRules.Waiting) + counts.GetValueOrDefault(RefundRules.Partial);
    }
}
