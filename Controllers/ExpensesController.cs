using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Wigo.Helpers;
using Wigo.Models;
using Wigo.Models.Enums;
using Wigo.Services;
using Wigo.ViewModels;

namespace Wigo.Controllers;

[Authorize]
public class ExpensesController : Controller
{
    private readonly IExpenseService _expenseService;
    private readonly IRouterAiService _routerAiService;
    private readonly IWigoUiService _ui;
    private readonly UserManager<User> _userManager;
    private readonly IProjectAccessService _access;

    public ExpensesController(IExpenseService expenseService, IRouterAiService routerAiService, IWigoUiService ui, UserManager<User> userManager, IProjectAccessService access)
    {
        _expenseService = expenseService;
        _routerAiService = routerAiService;
        _ui = ui;
        _userManager = userManager;
        _access = access;
    }

    /// <summary>
    /// Member pages need a phone sign-in (Account/MemberLogin, Member role). Returns the redirect, or null when signed in.
    /// (The class is FinanceLead-only, so these actions are [AllowAnonymous] and check here instead.)
    /// </summary>
    private IActionResult? RequireMember()
    {
        if (User.Identity?.IsAuthenticated == true && User.IsInRole("Member")) return null;
        var back = Request.Method == HttpMethods.Get ? Request.Path + Request.QueryString : Url.Action(nameof(Create));
        return RedirectToAction("MemberLogin", "Account", new { returnUrl = back.ToString() });
    }

    private IActionResult NoAccess(int? projectId = null)
    {
        this.Toast("Bạn không có quyền với dự án này", "Liên hệ Trưởng dự án để được cấp quyền.", "warning");
        return projectId == null ? RedirectToAction("Index", "Projects") : RedirectToAction("Details", "Projects", new { id = projectId });
    }

    // ---------------------------------------------------------------- admin: ExpensesList / ExpenseReview

    [HttpGet]
    [Authorize(Roles = "FinanceLead,Admin")]
    public async Task<IActionResult> Index(int? projectId)
    {
        projectId ??= Request.ActiveProjectId() ?? await _ui.DefaultProjectIdAsync();
        if (projectId == null) return RedirectToAction("Index", "Projects");
        var role = await _access.RoleAsync(User, projectId.Value);
        if (role == null) { Response.Cookies.Delete("wigo_project"); return NoAccess(); }
        var vm = await _ui.GetProjectPageAsync(projectId.Value);
        if (vm == null) return NotFound();
        vm.Role = role;
        this.RememberProject(vm.Project.Id);
        return View(vm);
    }

    [HttpGet]
    [Authorize(Roles = "FinanceLead,Admin")]
    public async Task<IActionResult> Details(int? id)
    {
        if (id == null) return NotFound();
        var vm = await _ui.GetExpenseAsync(id.Value);
        if (vm == null) return NotFound();
        var role = await _access.RoleAsync(User, vm.Project.Id);
        if (role == null) return NoAccess();
        vm.Role = role;
        this.RememberProject(vm.Project.Id);
        return View(vm);
    }

    [HttpGet]
    [Authorize(Roles = "FinanceLead,Admin")]
    [Route("Expenses/Evidence/{id:int}/{index:int}")]
    public async Task<IActionResult> Evidence(int id, int index, [FromServices] IWebHostEnvironment env)
    {
        var vm = await _ui.GetExpenseAsync(id);
        if (vm == null) return NotFound();
        if (await _access.RoleAsync(User, vm.Project.Id) == null) return NotFound();
        var file = UploadedFiles.Resolve(env.WebRootPath, vm.Expense.EvidenceUrls.ElementAtOrDefault(index));
        return this.PrivateFile(file);
    }

    /// <summary>Decision from the approval panel: approve | more | reject.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "FinanceLead,Admin")]
    public async Task<IActionResult> Decide(int id, string decision, string? note)
    {
        var current = await _ui.GetExpenseAsync(id);
        if (current == null) return NotFound();
        if (!WigoRoles.CanApprove(await _access.RoleAsync(User, current.Project.Id)))
        {
            this.Toast("Bạn chỉ có quyền xem", "Chỉ Trưởng dự án hoặc Người duyệt mới xử lý được giao dịch.", "warning");
            return RedirectToAction(nameof(Details), new { id });
        }
        var expense = await _ui.DecideAsync(id, decision, note);
        if (expense == null) return NotFound();
        switch (decision)
        {
            case "approve":
                this.Toast($"{expense.Code} đã được ghi nhận", "Ngân sách, báo cáo và Cổng minh bạch đã cập nhật.");
                return RedirectToAction("Details", "Projects", new { id = expense.ProjectId });
            case "more":
                this.Toast("Đã yêu cầu bổ sung", "Người gửi sẽ thấy ghi chú trong trang theo dõi giao dịch.", "warning");
                break;
            default:
                this.Toast($"Đã từ chối {expense.TypeLabel}", "Giao dịch này không được tính vào sổ và báo cáo.", "neutral");
                break;
        }
        return RedirectToAction(nameof(Index), new { projectId = expense.ProjectId });
    }

    // ---------------------------------------------------------------- member: MemberSubmit → MemberReview → MemberSuccess

    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> Create(int? projectId)
    {
        if (RequireMember() is { } login) return login;
        projectId ??= await _ui.DefaultProjectIdAsync();
        var project = projectId == null ? null : await _ui.GetProjectAsync(projectId.Value);
        if (project == null) return NotFound();
        ViewData["MemberName"] = await CurrentMemberNameAsync();
        return View(project);
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(60_000_000)]
    public async Task<IActionResult> Create(WigoSubmitInput input)
    {
        if (RequireMember() is { } login) return login;
        var (success, error, expenseId) = await _ui.SubmitAsync(input, User.FindFirstValue(ClaimTypes.NameIdentifier));
        if (!success)
        {
            this.Toast("Chưa gửi được giao dịch", error, "warning");
            return RedirectToAction(nameof(Create), new { projectId = input.ProjectId });
        }
        this.Toast($"UII-{expenseId:D4} đã được gửi", "Đường dẫn theo dõi riêng đã sẵn sàng.");
        var created = await _ui.GetExpenseAsync(expenseId);
        this.RememberTracking(created?.Expense.TrackingToken);
        return RedirectToAction(nameof(Submitted), new { token = created?.Expense.TrackingToken });
    }

    /// <summary>MemberSuccess — addressed by the private tracking token, not by id.</summary>
    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> Submitted(string token)
    {
        var expense = string.IsNullOrWhiteSpace(token) ? null : await _ui.GetExpenseByTokenAsync(token);
        if (expense == null) return NotFound();
        var vm = await _ui.GetExpenseAsync(expense.Id);
        return View(vm);
    }

    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> MyExpenses(int? projectId)
    {
        if (RequireMember() is { } login) return login;
        var vm = await _ui.GetMemberBillsAsync(User.FindFirstValue(ClaimTypes.NameIdentifier), await CurrentMemberNameAsync(), projectId, Request.TrackedTokens());
        return View(vm);
    }

    private Task<bool> CanResubmitAsync(int id) =>
        _ui.CanResubmitAsync(id, User.FindFirstValue(ClaimTypes.NameIdentifier), User.IsInRole("FinanceLead") || User.IsInRole("Admin"), Request.TrackedTokens());

    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> Resubmit(int id)
    {
        if (RequireMember() is { } login) return login;
        if (!await CanResubmitAsync(id)) return NotFound();
        var vm = await _ui.GetExpenseAsync(id);
        if (vm == null) return NotFound();
        return View(vm);
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Resubmit(int id, List<IFormFile>? files)
    {
        if (RequireMember() is { } login) return login;
        if (!await CanResubmitAsync(id)) return NotFound();
        if (await _ui.ResubmitAsync(id, files))
            this.Toast("Đã bổ sung ảnh mới", "Ảnh cũ vẫn được giữ trong lịch sử để người phụ trách đối chiếu.");
        else
            this.Toast("Chưa gửi được ảnh", "File trùng với chứng từ đã nộp hoặc chưa chọn file.", "warning");
        return RedirectToAction(nameof(MyExpenses));
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("ocr")]
    public async Task<IActionResult> ExtractOcr(IFormFile? file)
    {
        if (User.Identity?.IsAuthenticated != true)
            return Unauthorized(new { success = false, message = "Vui lòng đăng nhập để đọc chứng từ." });

        if (file == null || file.Length == 0)
            return BadRequest(new { success = false, message = "Vui lòng chọn ít nhất một chứng từ." });

        var result = await _routerAiService.ExtractReceiptAsync(file, 0, cancellationToken: HttpContext.RequestAborted);
        return Ok(result);
    }

    private async Task<string?> CurrentMemberNameAsync()
    {
        var user = await _userManager.GetUserAsync(User);
        return string.IsNullOrWhiteSpace(user?.FullName) ? User.Identity?.Name : user!.FullName;
    }

    [HttpGet]
    [Authorize(Roles = "FinanceLead,Admin")]
    public async Task<IActionResult> Edit(int? id)
    {
        var result = await _expenseService.GetExpenseForEditAsync(id);
        if (result == null) return NotFound();
        (ExpenseEditViewModel vm, List<object> projects)? tuple = result;
        if (tuple.HasValue)
        {
            ViewData["Projects"] = tuple.Value.projects;
            return View(tuple.Value.vm);
        }
        return NotFound();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "FinanceLead,Admin")]
    public async Task<IActionResult> Edit(int id, ExpenseEditViewModel model)
    {
        if (id != model.Id) return NotFound();
        if (!ModelState.IsValid)
        {
            ViewData["Projects"] = await _expenseService.GetProjectsForDropdownAsync();
            return View(model);
        }
        if (await _expenseService.UpdateExpenseAsync(id, model)) return RedirectToAction(nameof(Index));
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "FinanceLead,Admin")]
    public async Task<IActionResult> Delete(int id)
    {
        if (await _expenseService.DeleteExpenseAsync(id)) return RedirectToAction(nameof(Index));
        return NotFound();
    }

    [HttpGet]
    [Authorize(Roles = "FinanceLead,Admin")]
    public IActionResult Review(int? id) => RedirectToAction(nameof(Details), new { id });
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "FinanceLead,Admin")]
    public async Task<IActionResult> Review(int id, ExpenseReviewViewModel model)
    {
        if (id != model.Id) return NotFound();
        if (!ModelState.IsValid) return View(model);
        if (await _expenseService.UpdateExpenseStatusAsync(id, model)) return RedirectToAction(nameof(Index));
        return View(model);
    }
    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("ocr")]
    public async Task<IActionResult> ExtractOcrBatch(List<IFormFile>? files)
    {
        if (User.Identity?.IsAuthenticated != true)
            return Unauthorized(new { success = false, message = "Vui lòng đăng nhập để đọc chứng từ." });

        if (files == null || files.Count == 0)
            return BadRequest(new { success = false, message = "Vui lòng chọn ít nhất một chứng từ." });

        var results = await _routerAiService.ExtractReceiptBatchAsync(files, cancellationToken: HttpContext.RequestAborted);
        return Ok(new { success = true, items = results });
    }
}
