using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Wigo.Helpers;
using Wigo.Services;

namespace Wigo.Controllers;

/// <summary>
/// /Join/{token}: trang link mời tham gia dự án (1w1 đợt D). Xem trang không cần đăng nhập (chỉ lộ tên dự án + vai trò được mời của link còn hiệu lực);
/// gửi yêu cầu cần đăng nhập. Mọi yêu cầu chờ Trưởng dự án duyệt ở Projects/Share.
/// </summary>
public class JoinController : Controller
{
    private readonly IProjectInviteService _invites;

    public JoinController(IProjectInviteService invites) => _invites = invites;

    [HttpGet("Join/{token}")]
    [AllowAnonymous]
    public async Task<IActionResult> Index(string token)
    {
        var userId = User.Identity?.IsAuthenticated == true ? User.FindFirstValue(ClaimTypes.NameIdentifier) : null;
        return View(await _invites.JoinPageAsync(token, userId));
    }

    [HttpPost("Join/{token}")]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Submit(string token, string? message)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId == null) return Forbid();
        var (ok, text) = await _invites.RequestJoinByTokenAsync(token, userId, message);
        this.Toast(ok ? "Đã gửi yêu cầu" : "Chưa gửi được yêu cầu", text, ok ? "success" : "warning");
        return RedirectToAction(nameof(Index), new { token });
    }
}
