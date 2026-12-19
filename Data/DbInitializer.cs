using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Wigo.Models;
using Wigo.Models.Enums;
using Wigo.Helpers;
using Wigo.Services.Demo;

namespace Wigo.Data;

public static class DbInitializer
{
    public static async Task SeedAsync(IServiceProvider services)
    {
        var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = services.GetRequiredService<UserManager<User>>();
        var context = services.GetRequiredService<WigoDbContext>();
        var configuration = services.GetRequiredService<IConfiguration>();
        var loggerFactory = services.GetRequiredService<ILoggerFactory>();
        var logger = loggerFactory.CreateLogger(nameof(DbInitializer));

        await context.Database.MigrateAsync();

        string[] roles = ["FinanceLead", "Member", "Admin", "Sponsor", "SuperAdmin"];
        foreach (var role in roles)
        {
            if (!await roleManager.RoleExistsAsync(role))
                await roleManager.CreateAsync(new IdentityRole(role));
        }

        const string leadEmail = "lead@wigo.vn";
        var leadUser = await userManager.FindByEmailAsync(leadEmail);
        if (leadUser == null)
        {
            var password = configuration["Seed:LeadPassword"];
            if (string.IsNullOrWhiteSpace(password))
            {
                logger.LogWarning("Default finance lead was not created because Seed:LeadPassword is not set.");
            }
            else
            {
                leadUser = new User
                {
                    UserName = leadEmail,
                    Email = leadEmail,
                    FullName = "Phụ trách Tài chính WIGO",
                    EmailConfirmed = true
                };
                var created = await userManager.CreateAsync(leadUser, password);
                if (created.Succeeded)
                    await userManager.AddToRoleAsync(leadUser, "FinanceLead");
                else
                    logger.LogError("Could not create the default finance lead: {Errors}", string.Join("; ", created.Errors.Select(e => e.Description)));
            }
        }

        await EnsureSuperAdminAsync(userManager, leadEmail, logger);

        // 1w36: lệnh reset-demo chạy từ máy local nên không ghi được file lên host; mỗi lần khởi động tự chép ảnh demo còn thiếu.
        var env = services.GetRequiredService<IWebHostEnvironment>();
        var copied = DemoAssets.InstallToUploads(env.ContentRootPath, env.WebRootPath);
        if (copied > 0) logger.LogInformation("Đã chép {Count} ảnh demo vào wwwroot/uploads/demo.", copied);

        // 1w36: dữ liệu demo chỉ nạp khi bật Seed:Demo và database chưa có dự án nào (HasData cũ đã bỏ; xem DemoSeed1w36).
        if (configuration.GetValue("Seed:Demo", false))
        {
            await RemovePristineLegacySampleAsync(context);
            if (!await context.Projects.AnyAsync())
                await services.GetRequiredService<IDemoSeeder>().SeedAsync();
            else
                logger.LogInformation("Seed:Demo bật nhưng database đã có dự án nên không nạp dữ liệu demo (dùng `dotnet run -- reset-demo` để nạp lại).");
        }
        await EnsureProjectOwnersAsync(context, leadEmail);
    }

    /// <summary>
    /// SuperAdmin luôn đồng thời là Admin (mọi [Authorize(Roles = "Admin")] vẫn đúng). Nếu chưa có SuperAdmin nào thì
    /// lead@wigo.vn là SuperAdmin đầu tiên. Chạy lại mỗi lần khởi động nên phải idempotent.
    /// </summary>
    private static async Task EnsureSuperAdminAsync(UserManager<User> userManager, string leadEmail, ILogger logger)
    {
        var supers = await userManager.GetUsersInRoleAsync("SuperAdmin");
        if (supers.Count == 0)
        {
            var lead = await userManager.FindByEmailAsync(leadEmail);
            if (lead == null)
            {
                logger.LogWarning("No SuperAdmin exists and {Email} was not found, so none was promoted.", leadEmail);
                return;
            }
            await userManager.AddToRoleAsync(lead, "SuperAdmin");
            supers = [lead];
        }
        foreach (var user in supers)
            if (!await userManager.IsInRoleAsync(user, "Admin"))
                await userManager.AddToRoleAsync(user, "Admin");
    }

    /// <summary>
    /// Mỗi dự án phải có ít nhất một Trưởng dự án (quy tắc "FinanceLead là owner của dự án chưa có thành viên" đã bỏ).
    /// Dự án chưa có dòng thành viên nào: người tạo làm owner, không có thì lead@wigo.vn, không có nữa thì bỏ qua (chỉ Admin thấy).
    /// </summary>
    private static async Task EnsureProjectOwnersAsync(WigoDbContext context, string leadEmail)
    {
        var orphans = await context.Projects.Where(p => !p.Members.Any()).Select(p => new { p.Id, p.CreatedByUserId }).ToListAsync();
        if (orphans.Count == 0) return;
        var lead = await context.Users.AsNoTracking().Where(u => u.NormalizedEmail == leadEmail.ToUpperInvariant()).Select(u => new { u.Id, u.Email, u.FullName }).FirstOrDefaultAsync();
        foreach (var project in orphans)
        {
            var owner = project.CreatedByUserId == null ? null
                : await context.Users.AsNoTracking().Where(u => u.Id == project.CreatedByUserId && u.Email != null).Select(u => new { u.Id, u.Email, u.FullName }).FirstOrDefaultAsync();
            owner ??= lead;
            if (owner?.Email == null) continue;
            context.ProjectMembers.Add(new ProjectMember
            {
                ProjectId = project.Id, UserId = owner.Id, Email = owner.Email.Trim().ToLowerInvariant(), DisplayName = owner.FullName,
                Role = "owner", CreatedAt = DateTime.UtcNow, AddedBy = "Chuyển đổi 1w1",
            });
        }
        await context.SaveChangesAsync();
    }

    /// <summary>
    /// Database mới tạo từ các migration cũ vẫn có 3 hàng mẫu (dự án 1 "ttce-2026", giao dịch 1 "Sample pending expense", mã tk_7R2K9M) do HasData cũ chèn vào.
    /// Nếu chúng còn nguyên (chưa ai sửa) thì xóa để database được coi là trống trước khi nạp demo. Hàng đã bị sửa (production) thì giữ nguyên.
    /// </summary>
    private static async Task RemovePristineLegacySampleAsync(WigoDbContext context)
    {
        var sample = await context.Projects.Include(p => p.Expenses).Where(p => p.Id == 1 && p.Name == "ttce-2026 – Trung thu cho em 2026").FirstOrDefaultAsync();
        if (sample == null || await context.Projects.CountAsync() != 1) return;
        if (sample.Expenses.Any(e => e.Description != "Sample pending expense")) return;
        context.TrackingTokens.RemoveRange(context.TrackingTokens.Where(t => t.Token == "tk_7R2K9M"));
        context.Projects.Remove(sample); // giao dịch mẫu xóa theo (cascade)
        await context.SaveChangesAsync();
    }
}
