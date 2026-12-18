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

/// <summary>Thêm claim <see cref="MustChangePasswordClaim.Type"/> khi đăng nhập / làm mới phiên (SecurityStamp, 1 phút một lần).</summary>
public class WigoClaimsPrincipalFactory : UserClaimsPrincipalFactory<User, IdentityRole>
{
    public WigoClaimsPrincipalFactory(UserManager<User> userManager, RoleManager<IdentityRole> roleManager, IOptions<IdentityOptions> options)
        : base(userManager, roleManager, options) { }

    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(User user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        if (user.MustChangePassword) identity.AddClaim(new Claim(MustChangePasswordClaim.Type, "1"));
        return identity;
    }
}

/// <summary>
/// Người đã đăng nhập bằng mật khẩu tạm chỉ được vào trang đổi mật khẩu (và đăng xuất) cho tới khi đổi xong.
/// </summary>
public class MustChangePasswordMiddleware
{
    public const string ChangePasswordPath = "/Account/ChangePassword";
    private readonly RequestDelegate _next;

    public MustChangePasswordMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context)
    {
        if (context.User.Identity?.IsAuthenticated == true && context.User.HasClaim(MustChangePasswordClaim.Type, "1") && !IsAllowed(context.Request.Path))
        {
            context.Response.Redirect(ChangePasswordPath);
            return;
        }
        await _next(context);
    }

    private static bool IsAllowed(PathString path)
    {
        if (path.StartsWithSegments(ChangePasswordPath, StringComparison.OrdinalIgnoreCase)) return true;
        if (path.StartsWithSegments("/Account/Logout", StringComparison.OrdinalIgnoreCase)) return true;
        // static files (css, js, images, fonts, favicon) carry an extension
        return Path.HasExtension(path.Value);
    }
}
