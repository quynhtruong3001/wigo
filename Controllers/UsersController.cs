using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Wigo.Helpers;
using Wigo.Services;
using Wigo.ViewModels;

namespace Wigo.Controllers;

/// <summary>"Người dùng": quản trị viên tạo tài khoản, khóa / mở khóa, đặt mật khẩu tạm, đổi vai trò. Quy tắc nằm ở <see cref="IUserAdminService"/>.</summary>
[Authorize(Roles = "Admin,SuperAdmin")]
public class UsersController : Controller
{
    private readonly IUserAdminService _users;

    public UsersController(IUserAdminService users) => _users = users;

    [HttpGet]
    public async Task<IActionResult> Index(string? q, int page = 1) => View(await _users.ListAsync(User, q, page));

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
