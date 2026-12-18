using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Wigo.Data;
using Wigo.Models;
using Wigo.ViewModels;

namespace Wigo.Services;

public record UserAdminResult(bool Ok, string Message);

/// <summary>
/// Quản lý tài khoản của quản trị viên (trang "Người dùng"). Mọi quy tắc phân quyền nằm ở đây (không chỉ ẩn nút):
///   SuperAdmin làm được mọi việc; Admin chỉ quản lý người không phải Admin/SuperAdmin và chỉ gán FinanceLead/Member/Sponsor;
///   không ai tự hạ quyền, tự khóa hay tự đặt lại mật khẩu ở đây; luôn còn ít nhất một SuperAdmin chưa bị khóa.
/// Mỗi thay đổi ghi AuditLog (ProjectId = null, Action bắt đầu bằng "account_") và đổi SecurityStamp để phiên của người đó làm mới.
/// </summary>
public interface IUserAdminService
{
    Task<UserAdminPageVm> ListAsync(ClaimsPrincipal actor, string? q, int page);
    Task<UserAdminResult> CreateAsync(ClaimsPrincipal actor, UserCreateInput input);
    Task<UserAdminResult> SetLockedAsync(ClaimsPrincipal actor, string targetId, bool locked);
    Task<UserAdminResult> SetTemporaryPasswordAsync(ClaimsPrincipal actor, string targetId, string password);
    Task<UserAdminResult> ChangeRoleAsync(ClaimsPrincipal actor, string targetId, string role);
}

public class UserAdminService : IUserAdminService
{
    public const int PageSize = 25;
    private const int LogCount = 50;
    private const int MinPasswordLength = 6;
    private static readonly string[] RolePriority = [SystemRoles.SuperAdmin, SystemRoles.Admin, SystemRoles.FinanceLead, SystemRoles.Sponsor, SystemRoles.Member];
    private static readonly string[] PrivilegedRoles = [SystemRoles.Admin, SystemRoles.SuperAdmin];

    private readonly UserManager<User> _users;
    private readonly WigoDbContext _ctx;

    public UserAdminService(UserManager<User> users, WigoDbContext ctx)
    {
        _users = users;
        _ctx = ctx;
    }

    private static bool IsSuper(ClaimsPrincipal actor) => actor.IsInRole(SystemRoles.SuperAdmin);
    private static bool IsAdminOrSuper(ClaimsPrincipal actor) => actor.IsInRole(SystemRoles.Admin) || actor.IsInRole(SystemRoles.SuperAdmin);
    private static string? ActorId(ClaimsPrincipal actor) => actor.FindFirstValue(ClaimTypes.NameIdentifier);

    private static List<string> AssignableFor(ClaimsPrincipal actor) =>
        IsSuper(actor) ? SystemRoles.Manageable.ToList() : SystemRoles.PublicRegistration.ToList();

    private static string HighestRole(IEnumerable<string> roles) =>
        RolePriority.FirstOrDefault(r => roles.Contains(r)) ?? roles.FirstOrDefault() ?? string.Empty;

    private static bool IsLocked(User u) => u.LockoutEnd != null && u.LockoutEnd > DateTimeOffset.UtcNow;

    /// <summary>Lý do không được thao tác lên target (null = được). Dùng chung cho hiển thị nút và kiểm tra phía server.</summary>
    private static string? WhyCannotManage(ClaimsPrincipal actor, string targetId, IEnumerable<string> targetRoles)
    {
        if (!IsAdminOrSuper(actor)) return "Bạn không có quyền quản lý tài khoản.";
        if (ActorId(actor) == targetId) return "Không thể tự thao tác lên tài khoản của chính mình tại đây.";
        if (!IsSuper(actor) && targetRoles.Any(r => PrivilegedRoles.Contains(r))) return "Chỉ Siêu quản trị mới quản lý được tài khoản Quản trị viên.";
        return null;
    }

    private async Task<int> OtherActiveSuperAdminsAsync(string exceptUserId)
    {
        var supers = await _users.GetUsersInRoleAsync(SystemRoles.SuperAdmin);
        return supers.Count(u => u.Id != exceptUserId && !IsLocked(u));
    }

    private async Task<string> ActorNameAsync(ClaimsPrincipal actor)
    {
        var id = ActorId(actor);
        var name = id == null ? null : await _ctx.Users.AsNoTracking().Where(u => u.Id == id).Select(u => u.FullName ?? u.Email).FirstOrDefaultAsync();
        return name ?? actor.Identity?.Name ?? "Quản trị viên";
    }

    private async Task LogAsync(ClaimsPrincipal actor, string action, string detail)
    {
        _ctx.AuditLogs.Add(new AuditLog
        {
            ProjectId = null, Action = action, ActorName = await ActorNameAsync(actor), ActorUserId = ActorId(actor),
            ActorRole = "admin", Detail = detail.Length > 1000 ? detail[..1000] : detail, CreatedAt = DateTime.UtcNow,
        });
        await _ctx.SaveChangesAsync();
    }

    private static string Who(User u) => string.IsNullOrWhiteSpace(u.FullName) ? (u.Email ?? u.UserName ?? u.Id) : $"{u.FullName} <{u.Email}>";

    public async Task<UserAdminPageVm> ListAsync(ClaimsPrincipal actor, string? q, int page)
    {
        var vm = new UserAdminPageVm { Q = q?.Trim(), PageSize = PageSize, ViewerIsSuperAdmin = IsSuper(actor), AssignableRoles = AssignableFor(actor) };
        var query = _ctx.Users.AsNoTracking().AsQueryable();
        if (!string.IsNullOrEmpty(vm.Q))
        {
            var term = vm.Q;
            query = query.Where(u => (u.FullName != null && u.FullName.Contains(term)) || (u.Email != null && u.Email.Contains(term)) || (u.PhoneNumber != null && u.PhoneNumber.Contains(term)));
        }
        vm.Total = await query.CountAsync();
        vm.Page = Math.Clamp(page, 1, vm.TotalPages);
        var rows = await query.OrderBy(u => u.FullName ?? u.Email).ThenBy(u => u.Id).Skip((vm.Page - 1) * PageSize).Take(PageSize).ToListAsync();

        var ids = rows.Select(u => u.Id).ToList();
        var roleRows = await (from ur in _ctx.UserRoles join r in _ctx.Roles on ur.RoleId equals r.Id where ids.Contains(ur.UserId) select new { ur.UserId, r.Name }).ToListAsync();
        var rolesByUser = roleRows.GroupBy(x => x.UserId).ToDictionary(g => g.Key, g => g.Select(x => x.Name!).ToList());

        var self = ActorId(actor);
        foreach (var u in rows)
        {
            var roles = rolesByUser.GetValueOrDefault(u.Id) ?? new List<string>();
            vm.Users.Add(new UserAdminRow
            {
                Id = u.Id, FullName = u.FullName, Email = u.Email, PhoneNumber = u.PhoneNumber,
                Roles = RolePriority.Where(roles.Contains).Concat(roles.Except(RolePriority)).ToList(),
                IsLocked = IsLocked(u), MustChangePassword = u.MustChangePassword, HasPassword = !string.IsNullOrEmpty(u.PasswordHash), HasEmail = !string.IsNullOrWhiteSpace(u.Email), IsSelf = u.Id == self,
                CanManage = WhyCannotManage(actor, u.Id, roles) == null, CurrentRole = HighestRole(roles),
            });
        }

        vm.Logs = (await _ctx.AuditLogs.AsNoTracking().Where(a => a.ProjectId == null && a.Action.StartsWith("account_"))
                .OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.Id).Take(LogCount).ToListAsync())
            .Select(a => new UserAdminLogRow { At = a.CreatedAt, Actor = a.ActorName ?? "—", Action = ActionLabel(a.Action), Detail = a.Detail ?? string.Empty })
            .ToList();
        return vm;
    }

    private static string ActionLabel(string action) => action switch
    {
        "account_created" => "Tạo tài khoản",
        "account_locked" => "Khóa tài khoản",
        "account_unlocked" => "Mở khóa",
        "account_password_reset" => "Đặt mật khẩu tạm",
        "account_role_changed" => "Đổi vai trò",
        _ => action,
    };

    private static string? PasswordProblem(string? password) =>
        string.IsNullOrEmpty(password) ? "Vui lòng nhập mật khẩu tạm."
        : password.Length < MinPasswordLength ? $"Mật khẩu tạm phải có ít nhất {MinPasswordLength} ký tự."
        : null;

    public async Task<UserAdminResult> CreateAsync(ClaimsPrincipal actor, UserCreateInput input)
    {
        if (!IsAdminOrSuper(actor)) return new(false, "Bạn không có quyền tạo tài khoản.");
        var name = (input.FullName ?? string.Empty).Trim();
        var email = (input.Email ?? string.Empty).Trim();
        if (name.Length < 2) return new(false, "Vui lòng nhập họ tên.");
        if (!System.Net.Mail.MailAddress.TryCreate(email, out _)) return new(false, "Email không hợp lệ.");
        if (!AssignableFor(actor).Contains(input.Role)) return new(false, "Bạn không được tạo tài khoản với vai trò này.");
        if (PasswordProblem(input.Password) is { } problem) return new(false, problem);
        if (await _users.FindByEmailAsync(email) != null || await _users.FindByNameAsync(email) != null) return new(false, "Email này đã có tài khoản.");

        var user = new User { UserName = email, Email = email, FullName = name, EmailConfirmed = true, MustChangePassword = true, LockoutEnabled = true };
        var created = await _users.CreateAsync(user, input.Password);
        if (!created.Succeeded) return new(false, string.Join(" ", created.Errors.Select(e => e.Description)));
        var roles = input.Role == SystemRoles.SuperAdmin ? new[] { SystemRoles.SuperAdmin, SystemRoles.Admin } : new[] { input.Role };
        var added = await _users.AddToRolesAsync(user, roles);
        if (!added.Succeeded)
        {
            await _users.DeleteAsync(user);
            return new(false, string.Join(" ", added.Errors.Select(e => e.Description)));
        }
        await LogAsync(actor, "account_created", $"{Who(user)}: tạo mới · {SystemRoles.Label(input.Role)} · phải đổi mật khẩu lần đầu");
        return new(true, $"Đã tạo tài khoản {email}. Hãy gửi mật khẩu tạm cho người đó; họ sẽ phải đổi mật khẩu khi đăng nhập.");
    }

    public async Task<UserAdminResult> SetLockedAsync(ClaimsPrincipal actor, string targetId, bool locked)
    {
        var target = await _users.FindByIdAsync(targetId);
        if (target == null) return new(false, "Không tìm thấy tài khoản.");
        var roles = await _users.GetRolesAsync(target);
        if (WhyCannotManage(actor, targetId, roles) is { } why) return new(false, why);
        if (locked && roles.Contains(SystemRoles.SuperAdmin) && await OtherActiveSuperAdminsAsync(targetId) == 0)
            return new(false, "Phải còn ít nhất một Siêu quản trị chưa bị khóa.");

        await _users.SetLockoutEnabledAsync(target, true);
        var result = await _users.SetLockoutEndDateAsync(target, locked ? DateTimeOffset.MaxValue : null);
        if (!result.Succeeded) return new(false, string.Join(" ", result.Errors.Select(e => e.Description)));
        if (!locked) await _users.ResetAccessFailedCountAsync(target);
        await _users.UpdateSecurityStampAsync(target);
        await LogAsync(actor, locked ? "account_locked" : "account_unlocked", $"{Who(target)}: {(locked ? "mở → khóa" : "khóa → mở")}");
        return new(true, locked ? $"Đã khóa {target.Email ?? target.UserName}; phiên đăng nhập của họ sẽ hết hiệu lực trong vòng một phút." : $"Đã mở khóa {target.Email ?? target.UserName}.");
    }

    public async Task<UserAdminResult> SetTemporaryPasswordAsync(ClaimsPrincipal actor, string targetId, string password)
    {
        var target = await _users.FindByIdAsync(targetId);
        if (target == null) return new(false, "Không tìm thấy tài khoản.");
        var roles = await _users.GetRolesAsync(target);
        if (WhyCannotManage(actor, targetId, roles) is { } why) return new(false, why);
        if (PasswordProblem(password) is { } problem) return new(false, problem);

        var token = await _users.GeneratePasswordResetTokenAsync(target);
        var reset = await _users.ResetPasswordAsync(target, token, password);
        if (!reset.Succeeded) return new(false, string.Join(" ", reset.Errors.Select(e => e.Description)));
        target.MustChangePassword = true;
        var updated = await _users.UpdateAsync(target);
        if (!updated.Succeeded) return new(false, string.Join(" ", updated.Errors.Select(e => e.Description)));
        await _users.UpdateSecurityStampAsync(target);
        await LogAsync(actor, "account_password_reset", $"{Who(target)}: đặt mật khẩu tạm · phải đổi mật khẩu khi đăng nhập");
        return new(true, $"Đã đặt mật khẩu tạm cho {target.Email ?? target.UserName}. Họ sẽ phải đổi mật khẩu ở lần đăng nhập kế tiếp.");
    }

    public async Task<UserAdminResult> ChangeRoleAsync(ClaimsPrincipal actor, string targetId, string role)
    {
        var target = await _users.FindByIdAsync(targetId);
        if (target == null) return new(false, "Không tìm thấy tài khoản.");
        var roles = await _users.GetRolesAsync(target);
        if (WhyCannotManage(actor, targetId, roles) is { } why) return new(false, why);
        if (!AssignableFor(actor).Contains(role)) return new(false, "Bạn không được gán vai trò này.");
        if (roles.Contains(SystemRoles.SuperAdmin) && role != SystemRoles.SuperAdmin && await OtherActiveSuperAdminsAsync(targetId) == 0)
            return new(false, "Phải còn ít nhất một Siêu quản trị chưa bị khóa.");

        var wanted = role == SystemRoles.SuperAdmin ? new[] { SystemRoles.SuperAdmin, SystemRoles.Admin } : new[] { role };
        var oldLabel = SystemRoles.Label(HighestRole(roles));
        var remove = roles.Where(r => SystemRoles.Manageable.Contains(r) && !wanted.Contains(r)).ToList();
        var add = wanted.Where(r => !roles.Contains(r)).ToList();
        if (remove.Count == 0 && add.Count == 0) return new(false, "Tài khoản đã có vai trò này.");
        if (add.Count > 0)
        {
            var added = await _users.AddToRolesAsync(target, add);
            if (!added.Succeeded) return new(false, string.Join(" ", added.Errors.Select(e => e.Description)));
        }
        if (remove.Count > 0)
        {
            var removed = await _users.RemoveFromRolesAsync(target, remove);
            if (!removed.Succeeded) return new(false, string.Join(" ", removed.Errors.Select(e => e.Description)));
        }
        await _users.UpdateSecurityStampAsync(target);
        await LogAsync(actor, "account_role_changed", $"{Who(target)}: {oldLabel} → {SystemRoles.Label(role)}");
        return new(true, $"{target.Email ?? target.UserName} giờ là {SystemRoles.Label(role)}; vai trò mới áp dụng trong vòng một phút.");
    }
}
