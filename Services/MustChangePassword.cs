using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Wigo.Models;

namespace Wigo.Services;

/// <summary>Claim đánh dấu phiên đăng nhập của tài khoản đang dùng mật khẩu tạm (<see cref="User.MustChangePassword"/>).</summary>
public static class MustChangePasswordClaim
{
    public const string Type = "wigo:must_change_password";
}

/// <summary>Claim đánh dấu phiên của thành viên đã đăng nhập từ lần thứ 2 mà vẫn chưa có email (phải bổ sung email).</summary>
public static class NeedsEmailClaim
{
    public const string Type = "wigo:needs_email";
}

/// <summary>Thêm claim <see cref="MustChangePasswordClaim.Type"/> / <see cref="NeedsEmailClaim.Type"/> khi đăng nhập / làm mới phiên (SecurityStamp, 1 phút một lần).</summary>
public class WigoClaimsPrincipalFactory : UserClaimsPrincipalFactory<User, IdentityRole>
{
    public WigoClaimsPrincipalFactory(UserManager<User> userManager, RoleManager<IdentityRole> roleManager, IOptions<IdentityOptions> options)
        : base(userManager, roleManager, options) { }

    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(User user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        if (user.MustChangePassword && !user.IsDemo) identity.AddClaim(new Claim(MustChangePasswordClaim.Type, "1"));
        // 1w36: tài khoản demo không đổi / bổ sung email, SĐT được nên không bao giờ bị ép bổ sung email; claim demo bật các giới hạn ở server.
        if (user.IsDemo) identity.AddClaim(new Claim(Wigo.Services.Demo.DemoUser.ClaimType, "1"));
        else if (user.LoginCount >= 2 && string.IsNullOrWhiteSpace(user.Email)) identity.AddClaim(new Claim(NeedsEmailClaim.Type, "1"));
        return identity;
    }
}

/// <summary>
/// Hai "cổng" sau đăng nhập: mật khẩu tạm chỉ được vào trang đổi mật khẩu; thành viên đăng nhập từ lần 2 mà chưa có email
/// chỉ được vào trang bổ sung email (và đổi mật khẩu); cả hai luôn được đăng xuất. Cổng mật khẩu tạm được xét trước.
/// </summary>
public class MustChangePasswordMiddleware
{
    public const string ChangePasswordPath = "/Account/ChangePassword";
    public const string AddEmailPath = "/Account/AddEmail";
    private readonly RequestDelegate _next;

    public MustChangePasswordMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context)
    {
        if (context.User.Identity?.IsAuthenticated == true)
        {
            var path = context.Request.Path;
            if (context.User.HasClaim(MustChangePasswordClaim.Type, "1"))
            {
                if (!IsAllowed(path, ChangePasswordPath))
                {
                    context.Response.Redirect(ChangePasswordPath);
                    return;
                }
            }
            else if (context.User.HasClaim(NeedsEmailClaim.Type, "1") && !IsAllowed(path, AddEmailPath, ChangePasswordPath))
            {
                context.Response.Redirect(AddEmailPath);
                return;
            }
        }
        await _next(context);
    }

    private static bool IsAllowed(PathString path, params string[] pages)
    {
        foreach (var page in pages)
            if (path.StartsWithSegments(page, StringComparison.OrdinalIgnoreCase)) return true;
        if (path.StartsWithSegments("/Account/Logout", StringComparison.OrdinalIgnoreCase)) return true;
        // static files (css, js, images, fonts, favicon) carry an extension
        return Path.HasExtension(path.Value);
    }
}
