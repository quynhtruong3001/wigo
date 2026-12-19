using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Wigo.Data;
using Wigo.Models;
using Wigo.ViewModels;

namespace Wigo.Services.Demo;

/// <summary>Một dòng của bảng "Tài khoản demo" ở trang Người dùng.</summary>
public class DemoAccountRow
{
    public string Id { get; set; } = "";
    public string? FullName { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string Role { get; set; } = "";
    /// <summary>Khóa đến thời điểm này (giờ Việt Nam); null = không khóa.</summary>
    public DateTime? LockedUntilLocal { get; set; }
    public int FailedCount { get; set; }
    public DemoUsage Usage { get; set; } = new(0, 0, 0, 0);
}

public class DemoPanelVm
{
    /// <summary>Mật khẩu chung hiện tại (Seed:DemoPassword); null = chưa cấu hình.</summary>
    public string? Password { get; set; }
    public DemoLimitSettings Limits { get; set; } = null!;
    public List<DemoAccountRow> Accounts { get; set; } = new();
}

public interface IDemoAdminService
{
    Task<DemoPanelVm> PanelAsync();
    /// <summary>Gỡ khóa đăng nhập + xóa số lần sai; userId = null: mọi tài khoản demo. Ghi nhật ký.</summary>
    Task<int> UnlockAsync(ClaimsPrincipal actor, string? userId);
    /// <summary>Xóa bộ đếm hôm nay và bộ đếm theo phút; userId = null: mọi tài khoản demo. Ghi nhật ký.</summary>
    Task<int> ResetLimitsAsync(ClaimsPrincipal actor, string? userId);
}

public class DemoAdminService : IDemoAdminService
{
    private readonly WigoDbContext _ctx;
    private readonly UserManager<User> _users;
    private readonly IDemoLimitService _limits;
    private readonly IConfiguration _config;

    public DemoAdminService(WigoDbContext ctx, UserManager<User> users, IDemoLimitService limits, IConfiguration config)
    {
        _ctx = ctx; _users = users; _limits = limits; _config = config;
    }

    public async Task<DemoPanelVm> PanelAsync()
    {
        var password = _config["Seed:DemoPassword"];
        var vm = new DemoPanelVm { Password = string.IsNullOrWhiteSpace(password) ? null : password, Limits = _limits.Limits };
        var accounts = await _users.Users.AsNoTracking().Where(u => u.IsDemo).OrderBy(u => u.Email ?? u.PhoneNumber).ToListAsync();
        foreach (var u in accounts)
        {
            var roles = await _users.GetRolesAsync(u);
            vm.Accounts.Add(new DemoAccountRow
            {
                Id = u.Id, FullName = u.FullName, Email = u.Email, Phone = u.PhoneNumber,
                Role = string.Join(", ", roles.Select(SystemRoles.Label)),
                LockedUntilLocal = u.LockoutEnd.HasValue && u.LockoutEnd.Value > DateTimeOffset.UtcNow ? u.LockoutEnd.Value.UtcDateTime.AddHours(7) : null,
                FailedCount = u.AccessFailedCount,
                Usage = await _limits.UsageAsync(u.Id),
            });
        }
        return vm;
    }

    private async Task<List<User>> TargetsAsync(string? userId) =>
        await _users.Users.Where(u => u.IsDemo && (userId == null || u.Id == userId)).ToListAsync();

    private void Log(ClaimsPrincipal actor, string action, string detail) =>
        _ctx.AuditLogs.Add(new AuditLog
        {
            Action = action, ActorName = actor.Identity?.Name, ActorUserId = actor.FindFirstValue(ClaimTypes.NameIdentifier), ActorRole = "lead",
            Detail = detail, CreatedAt = DateTime.UtcNow,
        });

    public async Task<int> UnlockAsync(ClaimsPrincipal actor, string? userId)
    {
        var targets = await TargetsAsync(userId);
        foreach (var u in targets)
        {
            await _users.SetLockoutEndDateAsync(u, null);
            await _users.ResetAccessFailedCountAsync(u);
        }
        Log(actor, "demo_unlock", userId == null ? $"Gỡ khóa mọi tài khoản demo ({targets.Count})" : "Gỡ khóa " + (targets.FirstOrDefault()?.Email ?? targets.FirstOrDefault()?.PhoneNumber));
        await _ctx.SaveChangesAsync();
        return targets.Count;
    }

    public async Task<int> ResetLimitsAsync(ClaimsPrincipal actor, string? userId)
    {
        var targets = await TargetsAsync(userId);
        if (userId == null) await _limits.ResetAsync(null);
        else foreach (var u in targets) await _limits.ResetAsync(u.Id);
        Log(actor, "demo_reset_limits", userId == null ? $"Đặt lại giới hạn mọi tài khoản demo ({targets.Count})" : "Đặt lại giới hạn " + (targets.FirstOrDefault()?.Email ?? targets.FirstOrDefault()?.PhoneNumber));
        await _ctx.SaveChangesAsync();
        return targets.Count;
    }
}
