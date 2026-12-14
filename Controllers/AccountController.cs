using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Wigo.Helpers;
using Wigo.Models;
using Wigo.Services;
using Wigo.ViewModels;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;

namespace Wigo.Controllers;

public class AccountController : Controller
{
    private readonly UserManager<User> _userManager;
    private readonly SignInManager<User> _signInManager;
    private readonly RoleManager<IdentityRole> _roleManager;

    public AccountController(UserManager<User> userManager, SignInManager<User> signInManager, RoleManager<IdentityRole> roleManager)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _roleManager = roleManager;
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult Login(string returnUrl = "/")
    {
        if (User.Identity?.IsAuthenticated == true && (User.IsInRole("FinanceLead") || User.IsInRole("Admin")))
            return RedirectToAction("Index", "Projects");
        ViewData["ReturnUrl"] = returnUrl;
        return View(new LoginViewModel { ReturnUrl = returnUrl });
    }

    [HttpPost]
    public async Task<IActionResult> Login(LoginViewModel model, string returnUrl = "/")
    {
        if (!ModelState.IsValid)
        {
            ViewData["ReturnUrl"] = returnUrl;
            return View(model);
        }

        var result = await _signInManager.PasswordSignInAsync(model.Email, model.Password, model.RememberMe, lockoutOnFailure: false);

        if (result.Succeeded)
        {
            var signedIn = await _userManager.FindByEmailAsync(model.Email);
            this.Toast("Đăng nhập thành công", $"Chào mừng {(string.IsNullOrWhiteSpace(signedIn?.FullName) ? model.Email : signedIn!.FullName)} quay lại Nhóm Nắng Ấm.");
            if (!string.IsNullOrEmpty(model.ReturnUrl) && model.ReturnUrl != "/" && Url.IsLocalUrl(model.ReturnUrl))
                return Redirect(model.ReturnUrl);
            return RedirectToAction("Index", "Projects");
        }

        if (result.IsNotAllowed)
        {
            ModelState.AddModelError(string.Empty, "Tài khoản chưa được kích hoạt hoặc chưa được phép đăng nhập.");
        }
        else if (result.IsLockedOut)
        {
            ModelState.AddModelError(string.Empty, "Tài khoản của bạn tạm thời bị khóa.");
        }
        else
        {
            ModelState.AddModelError(string.Empty, "Email hoặc mật khẩu không chính xác.");
        }

        ViewData["ReturnUrl"] = returnUrl;
        return View(model);
    }

    [Route("Account/Logout")]
    public async Task<IActionResult> Logout()
    {
        await _signInManager.SignOutAsync();
        return RedirectToAction("Index", "Home");
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult Register()
    {
        return View(new RegisterViewModel());
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(RegisterViewModel model)
    {
        if (!ModelState.IsValid)
            return View(model);

        var user = new User
        {
            UserName = model.Email,
            Email = model.Email,
            FullName = model.Name,
            EmailConfirmed = true
        };

        var result = await _userManager.CreateAsync(user, model.Password);
        if (result.Succeeded)
        {
            if (!await _roleManager.RoleExistsAsync(model.Role))
            {
                await _roleManager.CreateAsync(new IdentityRole(model.Role));
            }

            await _userManager.AddToRoleAsync(user, model.Role);
            await _signInManager.SignInAsync(user, isPersistent: false);
            this.Toast("Đăng ký thành công", "Tổ chức của bạn đã được tạo.");
            return model.Role == "Member" ? RedirectToAction("Create", "Expenses") : RedirectToAction("Index", "Projects");
        }

        foreach (var error in result.Errors)
            ModelState.AddModelError(string.Empty, error.Description);

        return View(model);
    }

    // ---------------------------------------------------------------- member sign-in: phone number → name (first time) → submit page
    // No SMS / OTP for now (see Services/MemberOtpService.cs to add it back later).

    private string SafeReturn(string? returnUrl) =>
        !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? returnUrl : Url.Action("Create", "Expenses")!;

    /// <summary>"0768 738 714", "+84 768-738-714", "768738714" → "0768738714"; null if not a Vietnamese mobile number.</summary>
    private static string? NormalizePhone(string? input)
    {
        var digits = System.Text.RegularExpressions.Regex.Replace(input ?? string.Empty, @"\D", "");
        if (digits.StartsWith("84") && digits.Length == 11) digits = "0" + digits[2..];
        else if (digits.Length == 9) digits = "0" + digits;
        return System.Text.RegularExpressions.Regex.IsMatch(digits, @"^0(3|5|7|8|9)\d{8}$") ? digits : null;
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult MemberLogin(string? returnUrl = null)
    {
        // Only a member who already signed in by phone skips this page; a manager session still sees the phone login.
        if (User.Identity?.IsAuthenticated == true && User.IsInRole("Member")) return LocalRedirect(SafeReturn(returnUrl));
        return View(new MemberLoginViewModel { ReturnUrl = returnUrl });
    }

    [AllowAnonymous]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MemberLogin(MemberLoginViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        var phone = NormalizePhone(model.PhoneNumber);
        if (phone == null)
        {
            ModelState.AddModelError(nameof(model.PhoneNumber), "Số điện thoại di động không hợp lệ (ví dụ 0768 738 714).");
            model.IsNewUser = false;
            return View(model);
        }
        model.PhoneNumber = phone;

        var user = await FindByPhoneAsync(phone);
        if (user != null)
        {
            if (string.IsNullOrWhiteSpace(user.FullName) && !string.IsNullOrWhiteSpace(model.FullName))
            {
                user.FullName = model.FullName.Trim();
                await _userManager.UpdateAsync(user);
            }
            return await SignInMemberAsync(user, model.ReturnUrl);
        }

        // First time with this number: show the name field, then create the account.
        if (!model.IsNewUser)
        {
            ModelState.Clear();
            model.IsNewUser = true;
            return View(model);
        }
        var name = (model.FullName ?? string.Empty).Trim();
        if (name.Length < 2)
        {
            ModelState.AddModelError(nameof(model.FullName), "Vui lòng cho WIGO biết tên của bạn để tiếp tục.");
            return View(model);
        }

        user = new User { UserName = phone, PhoneNumber = phone, FullName = name, EmailConfirmed = true };
        var created = await _userManager.CreateAsync(user);
        if (!created.Succeeded)
        {
            foreach (var error in created.Errors) ModelState.AddModelError(string.Empty, error.Description);
            return View(model);
        }
        return await SignInMemberAsync(user, model.ReturnUrl);
    }

    private async Task<User?> FindByPhoneAsync(string phone)
    {
        var exact = await _userManager.Users.FirstOrDefaultAsync(u => u.PhoneNumber == phone || u.UserName == phone);
        if (exact != null) return exact;
        // accounts created earlier may store "0768 738 714" or "+84…"
        var candidates = await _userManager.Users.Where(u => u.PhoneNumber != null).Select(u => new { u.Id, u.PhoneNumber }).ToListAsync();
        var match = candidates.FirstOrDefault(c => NormalizePhone(c.PhoneNumber) == phone);
        return match == null ? null : await _userManager.FindByIdAsync(match.Id);
    }

    private async Task<IActionResult> SignInMemberAsync(User user, string? returnUrl)
    {
        // Every phone sign-in carries the Member role (a manager who logs in with a phone number keeps their own roles too).
        if (!await _userManager.IsInRoleAsync(user, "Member"))
            await _userManager.AddToRoleAsync(user, "Member");
        await _signInManager.SignOutAsync();          // replaces any manager session in this browser
        await _signInManager.SignInAsync(user, isPersistent: true);
        this.Toast("Đăng nhập thành công", $"Xin chào {user.FullName ?? user.PhoneNumber}!");
        return LocalRedirect(SafeReturn(returnUrl));
    }
}
