using System.Collections.Concurrent;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Wigo.Data;
using Wigo.Helpers;
using Wigo.Models;
using Wigo.ViewModels;

namespace Wigo.Services;

/// <summary>
/// Link nộp chứng từ ngắn hạn cho người ngoài (1w1 đợt E) và luồng nộp của họ.
/// Người gọi (controller) kiểm quyền tạo / thu hồi (WigoRoles.CanApprove). Các hàm của người ngoài (ResolveAsync, SubmitAsync, ReadQrAsync,
/// TryTakeOcrAsync) tự kiểm token ở MỌI lần gọi: link phải còn hiệu lực và dự án còn nhận chứng từ.
/// </summary>
public interface ISubmitLinkService
{
    Task<List<WigoSubmitLink>> LinksAsync(int projectId);
    Task<WigoSubmitLink?> GetAsync(int projectId, int linkId);
    Task<(bool Ok, string Message)> CreateAsync(int projectId, string? label, DateTime? expiresOn, int? maxSubmissions, int? maxPerPhone, decimal? maxAmount, List<int>? categoryIds, ClaimsPrincipal by);
    Task<(bool Ok, string Message)> RevokeAsync(int projectId, int linkId, ClaimsPrincipal by);
    /// <summary>Trạng thái link cho trang người ngoài; chỉ link còn hiệu lực mới lộ tên dự án, nhãn, hạng mục.</summary>
    Task<WigoGuestLinkVm> ResolveAsync(string token);
    /// <summary>Kiểm tra form người ngoài, giữ một lượt của link rồi nộp qua <see cref="IWigoUiService.SubmitAsync"/>.</summary>
    Task<(bool Success, string? Error, int ExpenseId)> SubmitAsync(string token, GuestSubmitInput input);
    /// <summary>Đọc ảnh mã QR tài khoản (chỉ cho link còn hiệu lực).</summary>
    Task<(bool Ok, string? Error, VietQrAccount? Account)> ReadQrAsync(string token, IFormFile? file, CancellationToken ct);
    /// <summary>Giới hạn OCR cho người ngoài: tối đa 20 file mỗi giờ cho mỗi (link, địa chỉ IP). true = được phép đọc.</summary>
    bool TryTakeOcr(string token, string? ip, int files);
    Task<string?> RefundQrFileAsync(int expenseId);
}

public class SubmitLinkService : ISubmitLinkService
{
    public const int MaxOcrFilesPerHour = 20;

    private readonly WigoDbContext _ctx;
    private readonly IWigoUiService _ui;
    private readonly IWebHostEnvironment _env;

    public SubmitLinkService(WigoDbContext ctx, IWigoUiService ui, IWebHostEnvironment env) { _ctx = ctx; _ui = ui; _env = env; }

    /// <summary>Nộp của người ngoài chạy tuần tự trong một tiến trình: đóng cửa sổ giữa "đếm số lần theo số điện thoại" và "ghi giao dịch".</summary>
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static readonly ConcurrentDictionary<string, (DateTime WindowStart, int Count)> OcrUse = new();

    private static string? UserId(ClaimsPrincipal user) => user.FindFirstValue(ClaimTypes.NameIdentifier);

    private static string NewToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(24)).Replace('+', '-').Replace('/', '_').TrimEnd('=');   // 32 ký tự an toàn cho URL

    private async Task<string> ActorNameAsync(ClaimsPrincipal by)
    {
        var id = UserId(by);
        var name = id == null ? null : await _ctx.Users.AsNoTracking().Where(u => u.Id == id).Select(u => u.FullName ?? u.Email).FirstOrDefaultAsync();
        return name ?? by.Identity?.Name ?? "Người phụ trách";
    }

    private void Log(int projectId, string action, string actor, string? actorId, string detail) =>
        _ctx.AuditLogs.Add(new AuditLog { ProjectId = projectId, Action = action, ActorName = actor, ActorUserId = actorId, ActorRole = "lead", Detail = detail.Length > 1000 ? detail[..1000] : detail, CreatedAt = DateTime.UtcNow });

    private static List<int> CategoryIds(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new();
        try { return JsonSerializer.Deserialize<List<int>>(json) ?? new(); } catch (JsonException) { return new(); }
    }

    private static WigoSubmitLink ToVm(ProjectSubmitLink l, string projectName, Dictionary<int, string> categoryNames) =>
        new WigoSubmitLink
        {
            Id = l.Id, ProjectId = l.ProjectId, ProjectName = projectName, Token = l.Token, Label = l.Label, ExpiresAt = WigoUi.ToLocal(l.ExpiresAt),
            MaxSubmissions = l.MaxSubmissions, MaxPerPhone = l.MaxPerPhone, MaxAmount = l.MaxAmount,
            AllowedCategories = CategoryIds(l.AllowedCategoryIdsJson).Where(categoryNames.ContainsKey).Select(i => categoryNames[i]).ToList(),
            UseCount = l.UseCount, RevokedAt = l.RevokedAt, CreatedAt = l.CreatedAt, CreatedByName = l.CreatedByName, State = l.StateAt(DateTime.UtcNow),
        };

    public async Task<List<WigoSubmitLink>> LinksAsync(int projectId)
    {
        var project = await _ctx.Projects.AsNoTracking().Where(p => p.Id == projectId).Select(p => p.Name).FirstOrDefaultAsync();
        if (project == null) return new();
        var names = await _ctx.BudgetCategories.AsNoTracking().Where(c => c.ProjectId == projectId).ToDictionaryAsync(c => c.Id, c => c.Name);
        var rows = await _ctx.ProjectSubmitLinks.AsNoTracking().Where(l => l.ProjectId == projectId).OrderByDescending(l => l.CreatedAt).ToListAsync();
        return rows.Select(r => ToVm(r, project, names)).ToList();
    }

    public async Task<WigoSubmitLink?> GetAsync(int projectId, int linkId)
    {
        var l = await _ctx.ProjectSubmitLinks.AsNoTracking().Include(x => x.Project).FirstOrDefaultAsync(x => x.Id == linkId && x.ProjectId == projectId);
        if (l == null) return null;
        var names = await _ctx.BudgetCategories.AsNoTracking().Where(c => c.ProjectId == projectId).ToDictionaryAsync(c => c.Id, c => c.Name);
        return ToVm(l, l.Project.Name, names);
    }

    public async Task<(bool Ok, string Message)> CreateAsync(int projectId, string? label, DateTime? expiresOn, int? maxSubmissions, int? maxPerPhone, decimal? maxAmount, List<int>? categoryIds, ClaimsPrincipal by)
    {
        if (!await _ctx.Projects.AnyAsync(p => p.Id == projectId)) return (false, "Dự án không tồn tại.");
        label = string.IsNullOrWhiteSpace(label) ? null : label.Trim();
        if (label == null) return (false, "Vui lòng nhập nhãn cho link (ví dụ: Khách mời đêm hội).");
        if (label.Length > 100) return (false, "Nhãn tối đa 100 ký tự.");
        if (expiresOn == null) return (false, "Vui lòng chọn ngày hết hạn.");
        var today = WigoUi.NowLocal().Date;
        var day = expiresOn.Value.Date;
        if (day < today) return (false, "Ngày hết hạn phải từ hôm nay trở đi.");
        if (day > today.AddDays(ProjectSubmitLink.MaxDays)) return (false, $"Link ngắn hạn tối đa {ProjectSubmitLink.MaxDays} ngày kể từ hôm nay.");
        if (maxSubmissions is < 1 or > 10000) return (false, "Tổng số lần nộp tối đa phải từ 1 đến 10000 (để trống nếu không giới hạn).");
        if (maxPerPhone is < 1 or > 1000) return (false, "Số lần nộp tối đa mỗi số điện thoại phải từ 1 đến 1000 (để trống nếu không giới hạn).");
        if (maxAmount is { } m && (m < 1000 || m > 100_000_000_000m)) return (false, "Số tiền tối đa mỗi giao dịch phải từ 1.000₫ đến 100 tỷ₫ (để trống nếu không giới hạn).");
        string? idsJson = null;
        var chosen = (categoryIds ?? new()).Distinct().ToList();
        if (chosen.Count > 0)
        {
            var valid = await _ctx.BudgetCategories.AsNoTracking().Where(c => c.ProjectId == projectId && chosen.Contains(c.Id)).Select(c => c.Id).ToListAsync();
            if (valid.Count != chosen.Count) return (false, "Có hạng mục không thuộc dự án này.");
            idsJson = JsonSerializer.Serialize(valid);
        }
        // Hết hạn vào cuối ngày đã chọn (giờ Việt Nam).
        var offset = TimeSpan.FromHours(Math.Round((WigoUi.NowLocal() - DateTime.UtcNow).TotalHours));
        var expiresUtc = DateTime.SpecifyKind(day.AddDays(1).AddSeconds(-1) - offset, DateTimeKind.Utc);
        var actor = await ActorNameAsync(by);
        _ctx.ProjectSubmitLinks.Add(new ProjectSubmitLink
        {
            ProjectId = projectId, Token = NewToken(), Label = label, ExpiresAt = expiresUtc, MaxSubmissions = maxSubmissions, MaxPerPhone = maxPerPhone,
            MaxAmount = maxAmount, AllowedCategoryIdsJson = idsJson, CreatedAt = DateTime.UtcNow, CreatedByName = actor,
        });
        var limits = new List<string>();
        if (maxSubmissions != null) limits.Add($"tối đa {maxSubmissions} lần");
        if (maxPerPhone != null) limits.Add($"{maxPerPhone} lần/số");
        if (maxAmount != null) limits.Add($"≤ {WigoUi.Money(maxAmount.Value)}");
        if (idsJson != null) limits.Add($"{chosen.Count} hạng mục");
        Log(projectId, "submit_link_created", actor, UserId(by), $"{label} · hết hạn {day:dd/MM/yyyy}{(limits.Count == 0 ? "" : " · " + string.Join(", ", limits))}");
        await _ctx.SaveChangesAsync();
        return (true, $"Đã tạo link nộp cho người ngoài \"{label}\".");
    }

    public async Task<(bool Ok, string Message)> RevokeAsync(int projectId, int linkId, ClaimsPrincipal by)
    {
        var l = await _ctx.ProjectSubmitLinks.FirstOrDefaultAsync(x => x.Id == linkId && x.ProjectId == projectId);
        if (l == null) return (false, "Không tìm thấy link.");
        if (l.RevokedAt != null) return (false, "Link này đã được thu hồi.");
        l.RevokedAt = DateTime.UtcNow;
        Log(projectId, "submit_link_revoked", await ActorNameAsync(by), UserId(by), l.Label);
        await _ctx.SaveChangesAsync();
        return (true, "Đã thu hồi link. Giao dịch đã nộp qua link này vẫn giữ nguyên.");
    }

    // ---------------------------------------------------------------- người ngoài

    public async Task<WigoGuestLinkVm> ResolveAsync(string token)
    {
        var vm = new WigoGuestLinkVm { Token = token ?? string.Empty };
        var l = string.IsNullOrWhiteSpace(token) || token.Length > 64 ? null
            : await _ctx.ProjectSubmitLinks.AsNoTracking().Include(x => x.Project).FirstOrDefaultAsync(x => x.Token == token);
        if (l == null || l.RevokedAt != null) return vm;   // invalid, không lộ gì
        var state = l.StateAt(DateTime.UtcNow);
        if (state != "active") { vm.State = state; return vm; }
        if (l.Project.IsArchived || !l.Project.SubmissionsOpen) { vm.State = "closed"; return vm; }
        var ids = CategoryIds(l.AllowedCategoryIdsJson);
        vm.State = "active";
        vm.LinkId = l.Id; vm.ProjectId = l.ProjectId; vm.ProjectName = l.Project.Name; vm.Label = l.Label; vm.ExpiresAt = WigoUi.ToLocal(l.ExpiresAt); vm.MaxAmount = l.MaxAmount;
        if (ids.Count > 0)
            vm.AllowedCategories = await _ctx.BudgetCategories.AsNoTracking().Where(c => c.ProjectId == l.ProjectId && ids.Contains(c.Id)).OrderBy(c => c.SortOrder).Select(c => c.Name).ToListAsync();
        return vm;
    }

    public bool TryTakeOcr(string token, string? ip, int files)
    {
        var key = $"{token}|{ip ?? "?"}";
        var now = DateTime.UtcNow;
        if (OcrUse.Count > 5000) foreach (var k in OcrUse.Where(x => now - x.Value.WindowStart > TimeSpan.FromHours(1)).Select(x => x.Key).ToList()) OcrUse.TryRemove(k, out _);
        var allowed = false;
        OcrUse.AddOrUpdate(key, _ => { allowed = files <= MaxOcrFilesPerHour; return (now, allowed ? files : 0); },
            (_, cur) =>
            {
                if (now - cur.WindowStart > TimeSpan.FromHours(1)) { allowed = files <= MaxOcrFilesPerHour; return (now, allowed ? files : 0); }
                allowed = cur.Count + files <= MaxOcrFilesPerHour;
                return allowed ? (cur.WindowStart, cur.Count + files) : cur;
            });
        return allowed;
    }

    public async Task<(bool Ok, string? Error, VietQrAccount? Account)> ReadQrAsync(string token, IFormFile? file, CancellationToken ct)
    {
        var link = await ResolveAsync(token);
        if (link.State != "active") return (false, "Link không còn hiệu lực.", null);
        if (file == null || file.Length == 0) return (false, "Vui lòng chọn ảnh mã QR.", null);
        if (file.Length > QrImageReader.MaxBytes) return (false, "Ảnh lớn hơn 8 MB, hãy chọn ảnh nhỏ hơn.", null);
        await using var s = file.OpenReadStream();
        using var ms = new MemoryStream();
        await s.CopyToAsync(ms, ct);
        ms.Position = 0;
        var (status, text, _) = await QrImageReader.ReadAsync(ms, ct);
        if (status == QrImageReader.Status.NotImage) return (false, "File không phải ảnh hợp lệ. Hãy chọn ảnh PNG hoặc JPG.", null);
        var account = status == QrImageReader.Status.Ok ? VietQr.Parse(text) : null;
        if (account == null) return (false, "Không đọc được mã QR, hãy nhập số tài khoản.", null);
        return (true, account.CrcValid ? null : "Mã QR có thể bị lỗi, hãy kiểm tra lại số tài khoản.", account);
    }

    public async Task<(bool Success, string? Error, int ExpenseId)> SubmitAsync(string token, GuestSubmitInput input)
    {
        var link = await ResolveAsync(token);
        if (link.State != "active") return (false, link.State == "closed" ? "Dự án đã dừng nhận chứng từ." : "Link không còn hiệu lực.", 0);

        // ---- thông tin người nộp và nơi nhận hoàn tiền (bắt buộc)
        var name = string.IsNullOrWhiteSpace(input.GuestName) ? null : System.Text.RegularExpressions.Regex.Replace(input.GuestName.Trim(), @"\s+", " ");
        if (name == null || name.Length < 2) return (false, "Vui lòng nhập họ tên.", 0);
        if (name.Length > 100) return (false, "Họ tên tối đa 100 ký tự.", 0);
        var phone = ProjectAccessService.NormalizePhone(input.GuestPhone);
        if (phone == null) return (false, "Số điện thoại không hợp lệ (cần số di động Việt Nam, ví dụ 0901234567).", 0);
        var bank = VietQr.FindBank(input.BankBin?.Trim());
        if (bank == null) return (false, "Vui lòng chọn ngân hàng nhận hoàn tiền.", 0);
        var number = VietQr.NormalizeAccountNumber(input.AccountNumber);
        if (number == null) return (false, "Số tài khoản chỉ gồm chữ số, từ 6 đến 19 chữ số.", 0);
        var holder = VietQr.NormalizeAccountName(input.AccountName);
        if (holder == null) return (false, "Tên chủ tài khoản chỉ gồm chữ cái và khoảng trắng (viết hoa không dấu, ví dụ NGUYEN VAN A).", 0);

        // ---- ảnh QR tài khoản (không bắt buộc): phải là ảnh thật; đọc được thì phải khớp thông tin đã khai
        string? qrUrl = null;
        if (input.RefundQr is { Length: > 0 } qr)
        {
            if (qr.Length > QrImageReader.MaxBytes) return (false, "Ảnh QR lớn hơn 8 MB.", 0);
            await using var s = qr.OpenReadStream();
            using var ms = new MemoryStream();
            await s.CopyToAsync(ms);
            ms.Position = 0;
            var (status, text, ext) = await QrImageReader.ReadAsync(ms);
            if (status == QrImageReader.Status.NotImage) return (false, "Ảnh QR tài khoản không phải ảnh hợp lệ.", 0);
            if (status == QrImageReader.Status.Ok && VietQr.Parse(text) is { } parsed
                && (parsed.Bin != bank.Bin || parsed.AccountNumber != number))
                return (false, "Ngân hàng hoặc số tài khoản không khớp mã QR đã tải lên. Hãy sửa lại cho khớp hoặc bỏ ảnh QR.", 0);
            // Tên ngẫu nhiên (không theo nội dung): ảnh QR chứa số tài khoản, không để đoán được tên file từ chính ảnh.
            var folder = Path.Combine(_env.WebRootPath, "uploads", "refund-qr");
            Directory.CreateDirectory(folder);
            var stored = Guid.NewGuid().ToString("N") + ext;
            await File.WriteAllBytesAsync(Path.Combine(folder, stored), ms.ToArray());
            qrUrl = $"/uploads/refund-qr/{stored}";
        }

        // Người ngoài chỉ nộp khoản chi (đề nghị hoàn tiền); ProjectId và tên người nộp do server đặt, không tin form.
        input.ProjectId = link.ProjectId;
        input.TransactionType = "chi";
        input.SubmitterName = name;
        input.PayerName = name;
        input.DraftId = null;
        var ctx = new GuestSubmitContext
        {
            LinkId = link.LinkId, LinkLabel = link.Label ?? string.Empty, Name = name, Phone = phone,
            BankBin = bank.Bin, BankName = bank.ShortName, AccountNumber = number, AccountName = holder, QrUrl = qrUrl,
        };
        ctx.Reserve = async (amount, category) =>
        {
            var error = await ReserveAsync(link.LinkId, phone, amount, category);
            if (error == null) ctx.Reserved = true;
            return error;
        };

        await Gate.WaitAsync();
        try
        {
            (bool Success, string? Error, int ExpenseId) result;
            try { result = await _ui.SubmitAsync(input, null, ctx); }
            catch { if (ctx.Reserved) await ReleaseAsync(link.LinkId); throw; }
            if (!result.Success && ctx.Reserved) await ReleaseAsync(link.LinkId);
            return result;
        }
        finally { Gate.Release(); }
    }

    /// <summary>Kiểm tra giới hạn của link rồi giữ một lượt. Tăng UseCount bằng một câu UPDATE có điều kiện nên hai lần nộp đồng thời không vượt tổng số cho phép.</summary>
    private async Task<string?> ReserveAsync(int linkId, string phone, decimal amount, string? category)
    {
        var link = await _ctx.ProjectSubmitLinks.AsNoTracking().FirstOrDefaultAsync(l => l.Id == linkId);
        if (link == null || link.StateAt(DateTime.UtcNow) != "active") return "Link không còn hiệu lực (hết hạn, hết lượt hoặc đã bị thu hồi).";
        if (link.MaxAmount is { } max && amount > max) return $"Link này chỉ nhận giao dịch tối đa {WigoUi.Money(max)}.";
        var ids = CategoryIds(link.AllowedCategoryIdsJson);
        if (ids.Count > 0)
        {
            var names = await _ctx.BudgetCategories.AsNoTracking().Where(c => c.ProjectId == link.ProjectId && ids.Contains(c.Id)).Select(c => c.Name).ToListAsync();
            if (string.IsNullOrWhiteSpace(category) || !names.Contains(category.Trim(), StringComparer.OrdinalIgnoreCase))
                return "Hạng mục không nằm trong danh sách link này cho phép: " + string.Join(", ", names) + ".";
        }
        if (link.MaxPerPhone is { } perPhone && await _ctx.Expenses.CountAsync(e => e.SubmitLinkId == linkId && e.SubmitterPhone == phone) >= perPhone)
            return $"Số điện thoại này đã nộp đủ {perPhone} lần qua link này.";
        var now = DateTime.UtcNow;
        var changed = await _ctx.ProjectSubmitLinks.Where(l => l.Id == linkId && l.RevokedAt == null && l.ExpiresAt > now && (l.MaxSubmissions == null || l.UseCount < l.MaxSubmissions))
            .ExecuteUpdateAsync(x => x.SetProperty(l => l.UseCount, l => l.UseCount + 1));
        return changed == 0 ? "Link không còn hiệu lực (hết hạn, hết lượt hoặc đã bị thu hồi)." : null;
    }

    private Task ReleaseAsync(int linkId) =>
        _ctx.ProjectSubmitLinks.Where(l => l.Id == linkId && l.UseCount > 0).ExecuteUpdateAsync(x => x.SetProperty(l => l.UseCount, l => l.UseCount - 1));

    public Task<string?> RefundQrFileAsync(int expenseId) =>
        _ctx.Expenses.AsNoTracking().Where(e => e.Id == expenseId).Select(e => e.RefundQrUrl).FirstOrDefaultAsync();
}
