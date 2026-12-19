using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Wigo.Data;
using Wigo.Helpers;
using Wigo.Models;
using Wigo.ViewModels;

namespace Wigo.Services;

/// <summary>
/// Link mời tham gia dự án và yêu cầu tham gia (1w1 đợt D). Mọi yêu cầu, ở mọi vai trò, chờ Trưởng dự án duyệt.
/// Người gọi (controller) kiểm quyền: tạo / thu hồi link và duyệt / từ chối yêu cầu cần WigoRoles.CanManage; gửi yêu cầu cần đăng nhập.
/// <see cref="RequestJoinAsync"/> nhận inviteId có thể null để đợt E (link nộp chứng từ dài hạn) tạo yêu cầu "submitter" không qua link mời.
/// </summary>
public interface IProjectInviteService
{
    Task<List<WigoInvite>> InvitesAsync(int projectId);
    Task<List<WigoJoinRequest>> PendingRequestsAsync(int projectId);
    Task<int> PendingCountAsync(int projectId);
    Task<(bool Ok, string Message)> CreateInviteAsync(int projectId, string role, string? label, DateTime? expiresOn, int? maxUses, ClaimsPrincipal by);
    Task<(bool Ok, string Message)> RevokeInviteAsync(int projectId, int inviteId, ClaimsPrincipal by);
    /// <summary>Dữ liệu cho trang /Join/{token}; userId null = chưa đăng nhập. Không lộ dữ liệu dự án ngoài tên khi link còn hiệu lực.</summary>
    Task<WigoJoinPageVm> JoinPageAsync(string token, string? userId);
    /// <summary>Tạo yêu cầu tham gia (inviteId null = không qua link mời). Chặn: bị vô hiệu hóa, đã là thành viên, đã có yêu cầu chờ, link hết hiệu lực.</summary>
    Task<(bool Ok, string Message)> RequestJoinAsync(int projectId, string userId, string role, int? inviteId, string? message);
    Task<(bool Ok, string Message)> RequestJoinByTokenAsync(string token, string userId, string? message);
    /// <summary>1w1 đợt E: trạng thái của người đã đăng nhập mở link nộp dài hạn (/Expenses/Create?projectId=) mà chưa thuộc dự án: ready | pending | blocked | closed | invalid.</summary>
    Task<WigoSubmitJoinVm> SubmitJoinPageAsync(int projectId, string userId);
    /// <summary>Gửi yêu cầu tham gia với vai trò Thành viên nộp (không qua link mời) từ link nộp dài hạn; Trưởng dự án vẫn duyệt và chọn lại vai trò.</summary>
    Task<(bool Ok, string Message)> RequestSubmitterJoinAsync(int projectId, string userId, string? message);
    Task<(bool Ok, string Message)> ApproveAsync(int projectId, int requestId, string role, ClaimsPrincipal by, IEnumerable<int>? sponsorSourceIds = null);
    Task<(bool Ok, string Message)> RejectAsync(int projectId, int requestId, string? reason, ClaimsPrincipal by);
}

public class ProjectInviteService : IProjectInviteService
{
    private readonly WigoDbContext _ctx;
    private readonly IProjectAccessService _access;
    private readonly ISponsorService _sponsors;

    public ProjectInviteService(WigoDbContext ctx, IProjectAccessService access, ISponsorService sponsors) { _ctx = ctx; _access = access; _sponsors = sponsors; }

    private static string? UserId(ClaimsPrincipal user) => user.FindFirstValue(ClaimTypes.NameIdentifier);

    private async Task<string> ActorNameAsync(ClaimsPrincipal by)
    {
        var id = UserId(by);
        var name = id == null ? null : await _ctx.Users.AsNoTracking().Where(u => u.Id == id).Select(u => u.FullName ?? u.Email).FirstOrDefaultAsync();
        return name ?? by.Identity?.Name ?? "Người phụ trách";
    }

    private void Log(int projectId, string action, string actor, string? actorId, string role, string detail) =>
        _ctx.AuditLogs.Add(new AuditLog { ProjectId = projectId, Action = action, ActorName = actor, ActorUserId = actorId, ActorRole = role, Detail = detail.Length > 1000 ? detail[..1000] : detail, CreatedAt = DateTime.UtcNow });

    private static string NewToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(24)).Replace('+', '-').Replace('/', '_').TrimEnd('=');   // 32 ký tự an toàn cho URL

    public async Task<List<WigoInvite>> InvitesAsync(int projectId)
    {
        var now = DateTime.UtcNow;
        var rows = await _ctx.ProjectInvites.AsNoTracking().Where(i => i.ProjectId == projectId).OrderByDescending(i => i.CreatedAt).ToListAsync();
        return rows.Select(i => new WigoInvite
        {
            Id = i.Id, Token = i.Token, Role = i.Role, Label = i.Label, ExpiresAt = i.ExpiresAt == null ? null : WigoUi.ToLocal(i.ExpiresAt.Value), MaxUses = i.MaxUses, UseCount = i.UseCount,
            RevokedAt = i.RevokedAt, CreatedAt = i.CreatedAt, CreatedByName = i.CreatedByName, State = i.StateAt(now),
        }).ToList();
    }

    public async Task<List<WigoJoinRequest>> PendingRequestsAsync(int projectId)
    {
        var rows = await _ctx.ProjectJoinRequests.AsNoTracking().Where(r => r.ProjectId == projectId && r.Status == ProjectJoinRequest.Pending)
            .OrderBy(r => r.CreatedAt).Select(r => new { r.Id, r.UserId, r.RequestedRole, r.Message, r.CreatedAt, InviteLabel = r.Invite == null ? null : r.Invite.Label,
                Name = r.User.FullName, r.User.Email, r.User.PhoneNumber }).ToListAsync();
        var list = new List<WigoJoinRequest>();
        foreach (var r in rows)
            list.Add(new WigoJoinRequest
            {
                Id = r.Id, UserId = r.UserId, DisplayName = r.Name, Email = r.Email, Phone = r.PhoneNumber, RequestedRole = r.RequestedRole, Message = r.Message,
                CreatedAt = WigoUi.ToLocal(r.CreatedAt), InviteLabel = r.InviteLabel, AllowedRoles = (await _access.AllowedRolesForAsync(r.UserId)).ToList(),
            });
        return list;
    }

    public Task<int> PendingCountAsync(int projectId) =>
        _ctx.ProjectJoinRequests.CountAsync(r => r.ProjectId == projectId && r.Status == ProjectJoinRequest.Pending);

    public async Task<(bool Ok, string Message)> CreateInviteAsync(int projectId, string role, string? label, DateTime? expiresOn, int? maxUses, ClaimsPrincipal by)
    {
        if (!WigoRoles.All.Contains(role)) return (false, "Vai trò không hợp lệ.");
        if (!await _ctx.Projects.AnyAsync(p => p.Id == projectId)) return (false, "Dự án không tồn tại.");
        if (maxUses is < 1 or > 10000) return (false, "Số yêu cầu tối đa phải từ 1 đến 10000 (để trống nếu không giới hạn).");
        DateTime? expiresUtc = null;
        if (expiresOn != null)
        {
            // Hết hạn vào cuối ngày đã chọn (giờ Việt Nam).
            var offset = TimeSpan.FromHours(Math.Round((WigoUi.NowLocal() - DateTime.UtcNow).TotalHours));
            expiresUtc = DateTime.SpecifyKind(expiresOn.Value.Date.AddDays(1).AddSeconds(-1) - offset, DateTimeKind.Utc);
            if (expiresUtc <= DateTime.UtcNow) return (false, "Ngày hết hạn phải từ hôm nay trở đi.");
        }
        label = string.IsNullOrWhiteSpace(label) ? null : label.Trim();
        if (label is { Length: > 100 }) label = label[..100];
        var actor = await ActorNameAsync(by);
        _ctx.ProjectInvites.Add(new ProjectInvite
        {
            ProjectId = projectId, Token = NewToken(), Role = role, Label = label, ExpiresAt = expiresUtc, MaxUses = maxUses, CreatedAt = DateTime.UtcNow, CreatedByName = actor,
        });
        Log(projectId, "invite_created", actor, UserId(by), "lead", $"{WigoRoles.Label(role)}{(label == null ? "" : " · " + label)}{(expiresOn == null ? "" : " · hết hạn " + expiresOn.Value.ToString("dd/MM/yyyy"))}{(maxUses == null ? "" : $" · tối đa {maxUses} yêu cầu")}");
        await _ctx.SaveChangesAsync();
        return (true, $"Đã tạo link mời vai trò {WigoRoles.Label(role)}.");
    }

    public async Task<(bool Ok, string Message)> RevokeInviteAsync(int projectId, int inviteId, ClaimsPrincipal by)
    {
        var i = await _ctx.ProjectInvites.FirstOrDefaultAsync(x => x.Id == inviteId && x.ProjectId == projectId);
        if (i == null) return (false, "Không tìm thấy link mời.");
        if (i.RevokedAt != null) return (false, "Link mời này đã được thu hồi.");
        i.RevokedAt = DateTime.UtcNow;
        Log(projectId, "invite_revoked", await ActorNameAsync(by), UserId(by), "lead", $"{WigoRoles.Label(i.Role)}{(i.Label == null ? "" : " · " + i.Label)}");
        await _ctx.SaveChangesAsync();
        return (true, "Đã thu hồi link mời. Các yêu cầu đang chờ vẫn giữ nguyên.");
    }

    public async Task<WigoJoinPageVm> JoinPageAsync(string token, string? userId)
    {
        var vm = new WigoJoinPageVm { Token = token };
        var invite = string.IsNullOrWhiteSpace(token) || token.Length > 64 ? null
            : await _ctx.ProjectInvites.AsNoTracking().Include(i => i.Project).FirstOrDefaultAsync(i => i.Token == token);
        if (invite == null || invite.RevokedAt != null) return vm;   // State = invalid, không lộ gì

        vm.Role = invite.Role;
        var linkState = invite.StateAt(DateTime.UtcNow);   // active | expired | exhausted (revoked đã loại)
        vm.ProjectId = invite.ProjectId; vm.ProjectName = invite.Project.Name;

        if (userId != null)
        {
            var row = await _ctx.ProjectMembers.AsNoTracking().FirstOrDefaultAsync(m => m.ProjectId == invite.ProjectId && m.UserId == userId);
            if (row is { IsDisabled: true }) { vm.State = "blocked"; vm.ProjectName = null; vm.ProjectId = null; return vm; }
            if (row != null) { vm.State = "member"; vm.MemberRole = row.Role; return vm; }
            if (await _ctx.ProjectJoinRequests.AnyAsync(r => r.ProjectId == invite.ProjectId && r.UserId == userId && r.Status == ProjectJoinRequest.Pending)) { vm.State = "pending"; return vm; }
        }
        if (linkState != "active") { vm.State = linkState; vm.ProjectName = null; vm.ProjectId = null; return vm; }
        vm.State = userId == null ? "login" : "ready";
        return vm;
    }

    public async Task<(bool Ok, string Message)> RequestJoinByTokenAsync(string token, string userId, string? message)
    {
        var invite = string.IsNullOrWhiteSpace(token) || token.Length > 64 ? null : await _ctx.ProjectInvites.AsNoTracking().FirstOrDefaultAsync(i => i.Token == token);
        if (invite == null) return (false, "Link mời không hợp lệ hoặc đã bị thu hồi.");
        return await RequestJoinAsync(invite.ProjectId, userId, invite.Role, invite.Id, message);
    }

    public async Task<WigoSubmitJoinVm> SubmitJoinPageAsync(int projectId, string userId)
    {
        var vm = new WigoSubmitJoinVm { ProjectId = projectId };
        var project = await _ctx.Projects.AsNoTracking().Where(p => p.Id == projectId).Select(p => new { p.Name, p.IsArchived, p.SubmissionsOpen }).FirstOrDefaultAsync();
        if (project == null) return vm;   // invalid
        var row = await _ctx.ProjectMembers.AsNoTracking().FirstOrDefaultAsync(m => m.ProjectId == projectId && m.UserId == userId);
        if (row is { IsDisabled: true }) { vm.State = "blocked"; return vm; }   // không lộ tên dự án
        vm.ProjectId = projectId;
        if (project.IsArchived || !project.SubmissionsOpen) { vm.State = "closed"; return vm; }
        vm.ProjectName = project.Name;
        vm.State = await _ctx.ProjectJoinRequests.AnyAsync(r => r.ProjectId == projectId && r.UserId == userId && r.Status == ProjectJoinRequest.Pending) ? "pending" : "ready";
        return vm;
    }

    public async Task<(bool Ok, string Message)> RequestSubmitterJoinAsync(int projectId, string userId, string? message)
    {
        var state = await SubmitJoinPageAsync(projectId, userId);
        if (state.State == "closed") return (false, "Dự án đã dừng nhận chứng từ.");
        if (state.State == "invalid") return (false, "Dự án không tồn tại.");
        return await RequestJoinAsync(projectId, userId, WigoRoles.Submitter, null, message);
    }

    public async Task<(bool Ok, string Message)> RequestJoinAsync(int projectId, string userId, string role, int? inviteId, string? message)
    {
        if (!WigoRoles.All.Contains(role)) return (false, "Vai trò không hợp lệ.");
        var project = await _ctx.Projects.AsNoTracking().Where(p => p.Id == projectId).Select(p => new { p.Name }).FirstOrDefaultAsync();
        if (project == null) return (false, "Dự án không tồn tại.");
        var user = await _ctx.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => new { u.FullName, u.Email, u.PhoneNumber }).FirstOrDefaultAsync();
        if (user == null) return (false, "Không tìm thấy tài khoản.");

        var row = await _ctx.ProjectMembers.AsNoTracking().FirstOrDefaultAsync(m => m.ProjectId == projectId && m.UserId == userId);
        if (row is { IsDisabled: true }) return (false, "Bạn không thể gửi yêu cầu vào dự án này.");
        if (row != null) return (false, "Bạn đã là thành viên của dự án này.");
        if (await _ctx.ProjectJoinRequests.AnyAsync(r => r.ProjectId == projectId && r.UserId == userId && r.Status == ProjectJoinRequest.Pending))
            return (false, "Yêu cầu của bạn đang chờ Trưởng dự án duyệt.");

        message = string.IsNullOrWhiteSpace(message) ? null : message.Trim();
        if (message is { Length: > 300 }) message = message[..300];

        await using var tx = await _ctx.Database.BeginTransactionAsync();
        string? inviteLabel = null;
        if (inviteId != null)
        {
            // Tăng lượt dùng nguyên tử và chỉ khi link còn hiệu lực (chống hai người cùng lấy lượt cuối).
            var now = DateTime.UtcNow;
            var changed = await _ctx.ProjectInvites.Where(i => i.Id == inviteId && i.ProjectId == projectId && i.RevokedAt == null
                    && (i.ExpiresAt == null || i.ExpiresAt > now) && (i.MaxUses == null || i.UseCount < i.MaxUses))
                .ExecuteUpdateAsync(x => x.SetProperty(i => i.UseCount, i => i.UseCount + 1));
            if (changed == 0) return (false, "Link mời đã hết hạn, hết lượt hoặc bị thu hồi.");
            inviteLabel = await _ctx.ProjectInvites.AsNoTracking().Where(i => i.Id == inviteId).Select(i => i.Label).FirstOrDefaultAsync();
        }
        _ctx.ProjectJoinRequests.Add(new ProjectJoinRequest
        {
            ProjectId = projectId, UserId = userId, InviteId = inviteId, RequestedRole = role, Message = message, Status = ProjectJoinRequest.Pending, CreatedAt = DateTime.UtcNow,
        });
        var name = user.FullName ?? user.Email ?? user.PhoneNumber ?? "Thành viên";
        Log(projectId, "join_requested", name, userId, "member", $"{name} ({user.Email ?? user.PhoneNumber}) xin vào với vai trò {WigoRoles.Label(role)}{(inviteLabel == null ? "" : " · link " + inviteLabel)}");
        try { await _ctx.SaveChangesAsync(); }
        catch (DbUpdateException) { return (false, "Yêu cầu của bạn đang chờ Trưởng dự án duyệt."); }   // chỉ mục duy nhất (ProjectId, UserId) khi đang chờ
        await tx.CommitAsync();
        return (true, "Đã gửi yêu cầu. Trưởng dự án sẽ xem và duyệt; bạn quay lại link này để kiểm tra.");
    }

    public async Task<(bool Ok, string Message)> ApproveAsync(int projectId, int requestId, string role, ClaimsPrincipal by, IEnumerable<int>? sponsorSourceIds = null)
    {
        var r = await _ctx.ProjectJoinRequests.Include(x => x.User).FirstOrDefaultAsync(x => x.Id == requestId && x.ProjectId == projectId);
        if (r == null) return (false, "Không tìm thấy yêu cầu.");
        if (r.Status != ProjectJoinRequest.Pending) return (false, "Yêu cầu này đã được xử lý.");
        if (!WigoRoles.All.Contains(role)) return (false, "Vai trò không hợp lệ.");
        var actor = await ActorNameAsync(by);
        var (ok, message) = await _access.GrantMembershipAsync(projectId, r.UserId, role, actor);
        if (!ok) return (false, message);
        r.Status = ProjectJoinRequest.Approved; r.DecidedAt = DateTime.UtcNow; r.DecidedByName = actor;
        var name = r.User.FullName ?? r.User.Email ?? r.User.PhoneNumber ?? "thành viên";
        Log(projectId, "join_approved", actor, UserId(by), "lead", $"{name} · {WigoRoles.Label(role)}{(role == r.RequestedRole ? "" : $" (xin {WigoRoles.Label(r.RequestedRole)})")}");
        await _ctx.SaveChangesAsync();
        // 1w32: duyệt vào vai trò Nhà tài trợ có thể gắn luôn các nguồn tài trợ (tùy chọn).
        var sourceNote = string.Empty;
        if (role == WigoRoles.Sponsor && sponsorSourceIds != null && sponsorSourceIds.Any())
        {
            var memberId = await _ctx.ProjectMembers.AsNoTracking().Where(m => m.ProjectId == projectId && m.UserId == r.UserId).Select(m => (int?)m.Id).FirstOrDefaultAsync();
            if (memberId != null) { var linked = await _sponsors.SetMemberSourcesAsync(projectId, memberId.Value, sponsorSourceIds, by); sourceNote = " " + linked.Message; }
        }
        return (true, $"Đã duyệt {name} với vai trò {WigoRoles.Label(role)}.{sourceNote}");
    }

    public async Task<(bool Ok, string Message)> RejectAsync(int projectId, int requestId, string? reason, ClaimsPrincipal by)
    {
        var r = await _ctx.ProjectJoinRequests.Include(x => x.User).FirstOrDefaultAsync(x => x.Id == requestId && x.ProjectId == projectId);
        if (r == null) return (false, "Không tìm thấy yêu cầu.");
        if (r.Status != ProjectJoinRequest.Pending) return (false, "Yêu cầu này đã được xử lý.");
        reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (reason is { Length: > 300 }) reason = reason[..300];
        var actor = await ActorNameAsync(by);
        r.Status = ProjectJoinRequest.Rejected; r.DecidedAt = DateTime.UtcNow; r.DecidedByName = actor; r.DecisionNote = reason;
        var name = r.User.FullName ?? r.User.Email ?? r.User.PhoneNumber ?? "thành viên";
        Log(projectId, "join_rejected", actor, UserId(by), "lead", $"{name}{(reason == null ? "" : " · " + reason)}");
        await _ctx.SaveChangesAsync();
        return (true, $"Đã từ chối yêu cầu của {name}.");
    }
}
