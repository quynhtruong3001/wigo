using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Wigo.Helpers;
using Wigo.Services;
using Wigo.Services.Demo;
using Wigo.ViewModels;

namespace Wigo.Controllers;

/// <summary>"Người dùng": quản trị viên tạo tài khoản, khóa / mở khóa, đặt mật khẩu tạm, đổi vai trò. Quy tắc nằm ở <see cref="IUserAdminService"/>.</summary>
[Authorize(Roles = "Admin,SuperAdmin")]
[DenyDemo(DemoUser.CannotManageUsers)]
public class UsersController : Controller
{
    private readonly IUserAdminService _users;
    private readonly IDemoAdminService _demo;

    public UsersController(IUserAdminService users, IDemoAdminService demo) { _users = users; _demo = demo; }

    [HttpGet]
    public async Task<IActionResult> Index(string? q, int page = 1)
    {
        // 1w36: bảng "Tài khoản demo" (mật khẩu chung, trạng thái khóa, mức dùng hôm nay) chỉ dành cho SuperAdmin.
        if (User.IsInRole("SuperAdmin")) ViewData["DemoPanel"] = await _demo.PanelAsync();
        return View(await _users.ListAsync(User, q, page));
    }

    /// <summary>Gỡ khóa đăng nhập của một tài khoản demo (id) hoặc của tất cả (id rỗng). Chỉ SuperAdmin.</summary>
    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "SuperAdmin")]
    public async Task<IActionResult> DemoUnlock(string? id)
    {
        var n = await _demo.UnlockAsync(User, string.IsNullOrWhiteSpace(id) ? null : id);
        this.Toast("Đã gỡ khóa", $"{n} tài khoản demo đã được gỡ khóa và xóa số lần đăng nhập sai.", "success");
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Xóa bộ đếm dùng hôm nay (AI, giao dịch, file, dung lượng) và bộ đếm theo phút của một / tất cả tài khoản demo. Chỉ SuperAdmin.</summary>
    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "SuperAdmin")]
    public async Task<IActionResult> DemoResetLimits(string? id)
    {
        var n = await _demo.ResetLimitsAsync(User, string.IsNullOrWhiteSpace(id) ? null : id);
        this.Toast("Đã đặt lại giới hạn", $"Bộ đếm hôm nay của {n} tài khoản demo đã được xóa.", "success");
        return RedirectToAction(nameof(Index));
    }

    private IActionResult Done(UserAdminResult result, string okTitle, string failTitle)
    {
        this.Toast(result.Ok ? okTitle : failTitle, result.Message, result.Ok ? "success" : "warning");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(UserCreateInput input) =>
        Done(await _users.CreateAsync(User, input), "Đã tạo tài khoản", "Chưa tạo được tài khoản");

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SetLocked(string id, bool locked) =>
        Done(await _users.SetLockedAsync(User, id, locked), locked ? "Đã khóa tài khoản" : "Đã mở khóa tài khoản", "Chưa thực hiện được");

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SetPassword(string id, string password) =>
        Done(await _users.SetTemporaryPasswordAsync(User, id, password), "Đã đặt mật khẩu tạm", "Chưa đặt được mật khẩu");

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangeRole(string id, string role) =>
        Done(await _users.ChangeRoleAsync(User, id, role), "Đã đổi vai trò", "Chưa đổi được vai trò");
}
