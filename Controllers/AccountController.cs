using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Wigo.Helpers;
using Wigo.Models;
using Wigo.Services.Demo;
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
        if (User.Identity?.IsAuthenticated == true && (User.IsInRole("FinanceLead") || User.IsInRole("Admin") || User.IsInRole("SuperAdmin")))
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

        // Sign in by the Email field, not by UserName: members registered by phone have the phone as UserName and may add an email later.
        var account = await _userManager.FindByEmailAsync(model.Email.Trim());
        var result = account == null
            ? Microsoft.AspNetCore.Identity.SignInResult.Failed
            : await _signInManager.PasswordSignInAsync(account, model.Password, model.RememberMe, lockoutOnFailure: account.IsDemo); // 1w36: chỉ tài khoản demo bị khóa khi sai mật khẩu

        if (result.Succeeded)
        {
            var signedIn = account!;
            await RecordLoginAsync(signedIn);
            if (signedIn.MustChangePassword)
            {
                this.Toast("Hãy đổi mật khẩu", "Bạn đang dùng mật khẩu tạm do quản trị viên đặt; đổi mật khẩu để tiếp tục.", "warning");
                return RedirectToAction(nameof(ChangePassword));
            }
            this.Toast("Đăng nhập thành công", $"Chào mừng {(string.IsNullOrWhiteSpace(signedIn.FullName) ? model.Email : signedIn.FullName)} quay lại Nhóm Nắng Ấm.");
            if (!string.IsNullOrEmpty(model.ReturnUrl) && model.ReturnUrl != "/" && Url.IsLocalUrl(model.ReturnUrl))
                return Redirect(model.ReturnUrl);
            return await HomeAfterSignInAsync(signedIn);
        }

        if (result.IsNotAllowed)
        {
            ModelState.AddModelError(string.Empty, "Tài khoản chưa được kích hoạt hoặc chưa được phép đăng nhập.");
        }
        else if (result.IsLockedOut)
        {
            if (account != null) await ShortenDemoLockoutAsync(account);
            ModelState.AddModelError(string.Empty, "Tài khoản của bạn đã bị khóa. Vui lòng liên hệ quản trị viên để được mở khóa.");
        }
        else
        {
            ModelState.AddModelError(string.Empty, "Email hoặc mật khẩu không chính xác.");
        }

        ViewData["ReturnUrl"] = returnUrl;
        return View(model);
    }

    /// <summary>1w36: tài khoản demo chỉ bị khóa ngắn (tối đa Demo:LockoutMinutes, mặc định 5 phút) thay vì thời gian khóa mặc định. Không kéo dài khóa đang có.</summary>
    private async Task ShortenDemoLockoutAsync(User user)
    {
        if (!user.IsDemo) return;
        var limit = DateTimeOffset.UtcNow.AddMinutes(DemoLimitSettings.From(HttpContext.RequestServices.GetRequiredService<IConfiguration>()).LockoutMinutes);
        if (user.LockoutEnd.HasValue && user.LockoutEnd.Value > limit) await _userManager.SetLockoutEndDateAsync(user, limit);
    }

    [Route("Account/Logout")]
    public async Task<IActionResult> Logout()
    {
        await _signInManager.SignOutAsync();
        return RedirectToAction("Index", "Home");
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult Register(string? returnUrl = null)
    {
        return View(new RegisterViewModel { ReturnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl : null });
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(RegisterViewModel model)
    {
        // Allow-list: the public form may only create these roles; never trust (or create) a role from the request body.
        if (!SystemRoles.PublicRegistration.Contains(model.Role))
            ModelState.AddModelError(nameof(model.Role), "Vui lòng chọn một trong các vai trò: Trưởng tài chính, Thành viên hoặc Nhà tài trợ.");
        if (ModelState.IsValid && await EmailTakenAsync(model.Email, null))
            ModelState.AddModelError(nameof(model.Email), "Email này đã được dùng bởi một tài khoản khác.");
        if (!ModelState.IsValid)
            return View(model);

        var user = new User
        {
            UserName = model.Email,
            Email = model.Email,
            FullName = model.Name,
            EmailConfirmed = true,
            LoginCount = 1   // registering counts as the first sign-in
        };

        var result = await _userManager.CreateAsync(user, model.Password);
        if (result.Succeeded)
        {
            // The three roles are seeded by DbInitializer; a missing role is a configuration error, not something to create from input.
            var roleResult = await _userManager.AddToRoleAsync(user, model.Role);
            if (!roleResult.Succeeded)
            {
                await _userManager.DeleteAsync(user);
                foreach (var error in roleResult.Errors)
                    ModelState.AddModelError(string.Empty, error.Description);
                return View(model);
            }
            await _signInManager.SignInAsync(user, isPersistent: false);
            this.Toast("Đăng ký thành công", "Tài khoản của bạn đã được tạo.");
            if (!string.IsNullOrEmpty(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl)) return LocalRedirect(model.ReturnUrl);
            return await HomeAfterSignInAsync(user);
        }

        foreach (var error in result.Errors)
            ModelState.AddModelError(string.Empty, error.Description);

        return View(model);
    }

    /// <summary>Where a freshly signed-in user lands: managers → projects, members → submit page, sponsors → welcome page.</summary>
    private async Task<IActionResult> HomeAfterSignInAsync(User? user)
    {
        var roles = user == null ? new List<string>() : (await _userManager.GetRolesAsync(user)).ToList();
        if (SystemRoles.IsManager(roles)) return RedirectToAction("Index", "Projects");
        if (roles.Contains(SystemRoles.Member)) return RedirectToAction("Create", "Expenses");
        if (roles.Contains(SystemRoles.Sponsor)) return RedirectToAction("Index", "Sponsor");
        return RedirectToAction("Index", "Projects");
    }

    /// <summary>Giữ đường dẫn cũ: trang chào nhà tài trợ đã thành khu vực /Sponsor (1w32).</summary>
    [HttpGet]
    [Authorize]
    public IActionResult SponsorWelcome() => RedirectToAction("Index", "Sponsor");

    [HttpGet]
    [Authorize]
    [DenyDemo]
    public IActionResult ChangePassword() => View(new ChangePasswordViewModel());

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    [DenyDemo]
    public async Task<IActionResult> ChangePassword(ChangePasswordViewModel model)
    {
        if (!ModelState.IsValid) return View(model);
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToAction(nameof(Login));

        var result = await _userManager.ChangePasswordAsync(user, model.CurrentPassword, model.NewPassword);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
                ModelState.AddModelError(string.Empty, error.Code == "PasswordMismatch" ? "Mật khẩu hiện tại không đúng." : error.Description);
            return View(model);
        }

        if (user.MustChangePassword)
        {
            user.MustChangePassword = false;
            await _userManager.UpdateAsync(user);
        }
        await _signInManager.RefreshSignInAsync(user);   // new cookie without the "must change password" claim
        this.Toast("Đã đổi mật khẩu", "Mật khẩu mới đã được lưu.");
        return await HomeAfterSignInAsync(user);
    }

    // ---------------------------------------------------------------- member sign-in: phone or email + password → submit page
    // Phone + name + password registers a member. Members created before 1w1 batch B have no password: their next phone sign-in goes
    // through a "set password" step. That step has NO OTP (same exposure as the old password-less login: whoever knows the number can claim an
    // unclaimed account); SMS OTP is a postponed backlog item (Services/MemberOtpService.cs is not wired in). Once a password exists the
    // phone-only path is closed. Phone + password is rate-limited by Identity lockout (5 wrong attempts → 5 minutes).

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
        // Only a member who already signed in skips this page; a manager session still sees the member login.
        if (User.Identity?.IsAuthenticated == true && User.IsInRole("Member")) return LocalRedirect(SafeReturn(returnUrl));
        return View(new MemberLoginViewModel { ReturnUrl = returnUrl });
    }

    private IActionResult MemberStep(MemberLoginViewModel model, string step, bool clearErrors = false)
    {
        if (clearErrors) ModelState.Clear();
        model.Step = step;
        model.Password = model.ConfirmPassword = null;
        return View("MemberLogin", model);
    }

    [AllowAnonymous]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MemberLogin(MemberLoginViewModel model)
    {
        model.Identifier = (model.Identifier ?? string.Empty).Trim();
        if (model.Identifier.Length == 0)
        {
            ModelState.AddModelError(nameof(model.Identifier), "Vui lòng nhập số điện thoại hoặc email.");
            return MemberStep(model, MemberLoginViewModel.StepIdentify);
        }

        var isEmail = model.Identifier.Contains('@');
        string? phone = null;
        if (isEmail)
        {
            if (!new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(model.Identifier))
            {
                ModelState.AddModelError(nameof(model.Identifier), "Email không hợp lệ.");
                return MemberStep(model, MemberLoginViewModel.StepIdentify);
            }
        }
        else
        {
            phone = NormalizePhone(model.Identifier);
            if (phone == null)
            {
                ModelState.AddModelError(nameof(model.Identifier), "Nhập số điện thoại di động (ví dụ 0768 738 714) hoặc email.");
                return MemberStep(model, MemberLoginViewModel.StepIdentify);
            }
            model.Identifier = phone;
        }

        var user = isEmail ? await _userManager.FindByEmailAsync(model.Identifier) : await FindByPhoneAsync(phone!);
        var step = model.Step;

        if (user != null)
        {
            // Management rights never come with a phone number: managers sign in with email + password on /Account/Login.
            if (SystemRoles.IsManager(await _userManager.GetRolesAsync(user)))
            {
                if (isEmail)
                {
                    this.Toast("Tài khoản quản lý", "Hãy đăng nhập bằng email và mật khẩu ở trang này.", "warning");
                    return RedirectToAction(nameof(Login));
                }
                ModelState.AddModelError(string.Empty, "Tài khoản quản lý đăng nhập bằng email và mật khẩu.");
                ViewData["ManagerLogin"] = true;
                return MemberStep(model, MemberLoginViewModel.StepIdentify);
            }
            if (await _userManager.IsLockedOutAsync(user))
            {
                ModelState.AddModelError(string.Empty, "Tài khoản này đã bị khóa hoặc tạm khóa do nhập sai mật khẩu nhiều lần. Vui lòng thử lại sau hoặc liên hệ quản trị viên.");
                return MemberStep(model, MemberLoginViewModel.StepIdentify);
            }

            if (!await _userManager.HasPasswordAsync(user))
            {
                if (isEmail)
                {
                    ModelState.AddModelError(string.Empty, "Tài khoản này chưa có mật khẩu. Hãy đăng nhập bằng số điện thoại để đặt mật khẩu.");
                    return MemberStep(model, MemberLoginViewModel.StepIdentify);
                }
                if (step != MemberLoginViewModel.StepSetPassword)
                    return MemberStep(model, MemberLoginViewModel.StepSetPassword, clearErrors: true);

                if (!PasswordPairOk(model)) return MemberStep(model, MemberLoginViewModel.StepSetPassword);
                var added = await _userManager.AddPasswordAsync(user, model.Password!);
                if (!added.Succeeded)
                {
                    foreach (var error in added.Errors) ModelState.AddModelError(nameof(model.Password), error.Description);
                    return MemberStep(model, MemberLoginViewModel.StepSetPassword);
                }
                return await CompleteMemberSignInAsync(user, phone != null, model.ReturnUrl);
            }

            // The account has a password: the set-password / register steps are never honoured here (cannot overwrite a password).
            if (step != MemberLoginViewModel.StepLogin)
                return MemberStep(model, MemberLoginViewModel.StepLogin, clearErrors: true);
            if (string.IsNullOrEmpty(model.Password))
            {
                ModelState.AddModelError(nameof(model.Password), "Vui lòng nhập mật khẩu.");
                return MemberStep(model, MemberLoginViewModel.StepLogin);
            }
            var check = await _signInManager.CheckPasswordSignInAsync(user, model.Password, lockoutOnFailure: true);
            if (check.Succeeded) return await CompleteMemberSignInAsync(user, phone != null, model.ReturnUrl);
            if (check.IsLockedOut) await ShortenDemoLockoutAsync(user);
            ModelState.AddModelError(string.Empty, check.IsLockedOut
                ? $"Bạn đã nhập sai mật khẩu quá nhiều lần, tài khoản tạm khóa {(user.IsDemo ? DemoLimitSettings.From(HttpContext.RequestServices.GetRequiredService<IConfiguration>()).LockoutMinutes : 5)} phút."
                : "Mật khẩu không chính xác.");
            return MemberStep(model, MemberLoginViewModel.StepLogin);
        }

        // No account with this identifier.
        if (isEmail)
        {
            ModelState.AddModelError(string.Empty, "Chưa có tài khoản với email này. Hãy đăng ký, hoặc đăng nhập bằng số điện thoại.");
            ViewData["RegisterLink"] = true;
            return MemberStep(model, MemberLoginViewModel.StepIdentify);
        }

        // First time with this number: ask for name + password, then create the account (role Member only).
        if (step != MemberLoginViewModel.StepRegister)
            return MemberStep(model, MemberLoginViewModel.StepRegister, clearErrors: true);
        var name = (model.FullName ?? string.Empty).Trim();
        if (name.Length < 2)
        {
            ModelState.AddModelError(nameof(model.FullName), "Vui lòng cho WIGO biết tên của bạn để tiếp tục.");
            return MemberStep(model, MemberLoginViewModel.StepRegister);
        }
        if (!PasswordPairOk(model)) return MemberStep(model, MemberLoginViewModel.StepRegister);

        user = new User { UserName = phone, PhoneNumber = phone, FullName = name, EmailConfirmed = true };
        var created = await _userManager.CreateAsync(user, model.Password!);
        if (!created.Succeeded)
        {
            foreach (var error in created.Errors) ModelState.AddModelError(nameof(model.Password), error.Description);
            return MemberStep(model, MemberLoginViewModel.StepRegister);
        }
        return await CompleteMemberSignInAsync(user, true, model.ReturnUrl);
    }

    private bool PasswordPairOk(MemberLoginViewModel model)
    {
        if (string.IsNullOrEmpty(model.Password))
            ModelState.AddModelError(nameof(model.Password), "Vui lòng nhập mật khẩu.");
        else if (model.Password != model.ConfirmPassword)
            ModelState.AddModelError(nameof(model.ConfirmPassword), "Mật khẩu và xác nhận không khớp.");
        return ModelState.ErrorCount == 0;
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

    /// <summary>Counts a successful sign-in (LoginCount) and re-issues the cookie so its claims reflect the new count.</summary>
    private async Task RecordLoginAsync(User user)
    {
        user.LoginCount++;
        await _userManager.UpdateAsync(user);
        await _signInManager.RefreshSignInAsync(user);
    }

    /// <summary>True when another account already uses this email (as Email or UserName, case-insensitive).</summary>
    private async Task<bool> EmailTakenAsync(string email, string? exceptUserId)
    {
        var byEmail = await _userManager.FindByEmailAsync(email);
        if (byEmail != null && byEmail.Id != exceptUserId) return true;
        var byName = await _userManager.FindByNameAsync(email);
        return byName != null && byName.Id != exceptUserId;
    }

    /// <summary>Member sign-in after the credentials were verified. Only the Member role is ever granted here.</summary>
    private async Task<IActionResult> CompleteMemberSignInAsync(User user, bool byPhone, string? returnUrl)
    {
        var roles = await _userManager.GetRolesAsync(user);
        if (!roles.Contains(SystemRoles.Member) && (byPhone || roles.Count == 0))
            await _userManager.AddToRoleAsync(user, SystemRoles.Member);

        user.LoginCount++;
        await _userManager.UpdateAsync(user);
        await _signInManager.SignOutAsync();          // replaces any manager session in this browser
        await _signInManager.SignInAsync(user, isPersistent: true);   // claims are built after LoginCount was incremented

        // Tài khoản demo không bổ sung email được ([DenyDemo]) nên không bị chuyển tới /Account/AddEmail (khớp WigoClaimsPrincipalFactory).
        var noEmail = string.IsNullOrWhiteSpace(user.Email) && !user.IsDemo;
        if (user.MustChangePassword)
        {
            this.Toast("Hãy đổi mật khẩu", "Bạn đang dùng mật khẩu tạm do quản trị viên đặt; đổi mật khẩu để tiếp tục.", "warning");
            return RedirectToAction(nameof(ChangePassword));
        }
        if (noEmail && user.LoginCount >= 2)
        {
            this.Toast("Bổ sung email", "Hãy thêm email để tiếp tục sử dụng WIGO.", "warning");
            return RedirectToAction(nameof(AddEmail));
        }
        if (noEmail)
            this.Toast("Đăng nhập thành công", $"Xin chào {user.FullName ?? user.PhoneNumber}! Lần đăng nhập sau bạn cần có email: hãy bổ sung ngay tại /Account/AddEmail.", "warning");
        else
            this.Toast("Đăng nhập thành công", $"Xin chào {user.FullName ?? user.PhoneNumber}!");

        // Có đường dẫn quay lại nội bộ (ví dụ /Join/{token}) thì luôn quay lại đó, mọi vai trò.
        if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)) return LocalRedirect(returnUrl);
        return roles.Contains(SystemRoles.Member) || byPhone || roles.Count == 0 ? LocalRedirect(SafeReturn(returnUrl)) : await HomeAfterSignInAsync(user);
    }

    [HttpGet]
    [Authorize]
    [DenyDemo]
    public async Task<IActionResult> AddEmail()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToAction(nameof(Login));
        if (!string.IsNullOrWhiteSpace(user.Email)) return await HomeAfterSignInAsync(user);
        return View(new AddEmailViewModel());
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    [DenyDemo]
    public async Task<IActionResult> AddEmail(AddEmailViewModel model)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToAction(nameof(Login));
        if (!string.IsNullOrWhiteSpace(user.Email)) return await HomeAfterSignInAsync(user);
        model.Email = (model.Email ?? string.Empty).Trim();
        if (ModelState.IsValid && await EmailTakenAsync(model.Email, user.Id))
            ModelState.AddModelError(nameof(model.Email), "Email này đã được dùng bởi một tài khoản khác.");
        if (!ModelState.IsValid) return View(model);

        // Not SetEmailAsync: it would reset EmailConfirmed and rotate the security stamp. No confirmation mail is sent (no mail provider).
        user.Email = model.Email;
        await _userManager.UpdateNormalizedEmailAsync(user);
        var result = await _userManager.UpdateAsync(user);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors) ModelState.AddModelError(nameof(model.Email), error.Description);
            return View(model);
        }
        await _signInManager.RefreshSignInAsync(user);   // new cookie without the "needs email" claim
        this.Toast("Đã lưu email", "Từ giờ bạn có thể đăng nhập bằng email hoặc số điện thoại.");
        return await HomeAfterSignInAsync(user);
    }
}
