using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Wigo.Helpers;
using Wigo.Models;
using Wigo.Models.Enums;
using Wigo.Services;
using Wigo.Services.Demo;
using Wigo.ViewModels;

namespace Wigo.Controllers;

[Authorize]
public class ExpensesController : Controller
{
    private readonly IExpenseService _expenseService;
    private readonly ICachedOcrService _ocr;
    private readonly IExpenseDraftService _drafts;
    private readonly IWigoUiService _ui;
    private readonly UserManager<User> _userManager;
    private readonly IProjectAccessService _access;
    private readonly IOcrModelCatalog _ocrCatalog;
    private readonly IProjectInviteService _invites;
    private readonly IDocumentCheckService _docCheck;
    private readonly IDemoLimitService _demoLimits;

    /// <summary>Giới hạn request quét OCR (tổng) và từng file; ảnh đã được trình duyệt thu nhỏ nên thường chỉ vài trăm KB mỗi ảnh.</summary>
    public const int MaxOcrRequestBytes = 40_000_000;
    public const long MaxOcrFileBytes = 10 * 1024 * 1024;

    public ExpensesController(IExpenseService expenseService, ICachedOcrService ocr, IExpenseDraftService drafts, IWigoUiService ui, UserManager<User> userManager, IProjectAccessService access, IOcrModelCatalog ocrCatalog, IProjectInviteService invites, IDocumentCheckService docCheck, IDemoLimitService demoLimits)
    {
        _demoLimits = demoLimits;
        _docCheck = docCheck;
        _invites = invites;
        _ocrCatalog = ocrCatalog;
        _expenseService = expenseService;
        _ocr = ocr;
        _drafts = drafts;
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

    /// <summary>Old-generation endpoints (Edit / Delete / Review) must still respect the per-project role of the expense's project.</summary>
    private async Task<string?> ExpenseProjectRoleAsync(int expenseId)
    {
        var page = await _ui.GetExpenseAsync(expenseId);
        return page == null ? null : await _access.RoleAsync(User, page.Project.Id);
    }

    // ---------------------------------------------------------------- admin: ExpensesList / ExpenseReview

    [HttpGet]
    [Authorize(Roles = "FinanceLead,Admin")]
    public async Task<IActionResult> Index(int? projectId)
    {
        projectId ??= Request.ActiveProjectId() ?? await _ui.DefaultProjectIdAsync();
        if (projectId == null) return RedirectToAction("Index", "Projects");
        var role = await _access.RoleAsync(User, projectId.Value);
        if (!WigoRoles.CanView(role)) { Response.Cookies.Delete("wigo_project"); return NoAccess(); }
        var vm = await _ui.GetProjectPageAsync(projectId.Value);
        if (vm == null) return NotFound();
        vm.Role = role!;
        this.RememberProject(vm.Project.Id);
        return View(vm);
    }

    [HttpGet]
    [Authorize(Roles = "FinanceLead,Admin")]
    public async Task<IActionResult> Details(int? id, [FromServices] IRefundService refunds, [FromServices] IRedactionService redactions)
    {
        if (id == null) return NotFound();
        var vm = await _ui.GetExpenseAsync(id.Value);
        if (vm == null) return NotFound();
        var role = await _access.RoleAsync(User, vm.Project.Id);
        if (!WigoRoles.CanView(role)) return NoAccess();
        vm.Role = role!;
        // Bản đã che chỉ cho người có quyền duyệt xem (ảnh phục vụ qua Projects/Redactions/{rid}/Image/{page}).
        if (WigoRoles.CanApprove(role)) vm.Redactions = await redactions.ForExpenseAsync(vm.Expense.Id);
        // 1w30: giao dịch cần hoàn (người ngoài hoặc thành viên ứng trước) kèm thông tin nhận và lịch sử hoàn; số đầy đủ, mã QR và form hoàn chỉ cho người có quyền duyệt.
        ViewData["Refund"] = await refunds.GetAsync(vm.Expense.Id, WigoRoles.CanApprove(role));
        this.RememberProject(vm.Project.Id);
        return View(vm);
    }

    /// <summary>Ảnh mã QR tài khoản của người ngoài: chỉ Trưởng dự án / Người duyệt của dự án chứa giao dịch.</summary>
    [HttpGet]
    [Authorize(Roles = "FinanceLead,Admin")]
    [Route("Expenses/RefundQr/{id:int}")]
    public async Task<IActionResult> RefundQr(int id, [FromServices] IWebHostEnvironment env, [FromServices] ISubmitLinkService links)
    {
        var vm = await _ui.GetExpenseAsync(id);
        if (vm == null || !WigoRoles.CanApprove(await _access.RoleAsync(User, vm.Project.Id))) return NotFound();
        return this.PrivateFile(UploadedFiles.Resolve(env.WebRootPath, await links.RefundQrFileAsync(id)));
    }

    /// <summary>1w30: ghi nhận một lần hoàn tiền (kèm chứng từ chuyển khoản bắt buộc) cho giao dịch cần hoàn.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "FinanceLead,Admin")]
    [Route("Expenses/{id:int}/Refunds")]
    [RequestSizeLimit(12_000_000)]
    public async Task<IActionResult> AddRefund(int id, decimal amount, string? paidOn, IFormFile? proof, string? note, [FromServices] IRefundService refunds)
    {
        var vm = await _ui.GetExpenseAsync(id);
        if (vm == null || !WigoRoles.CanApprove(await _access.RoleAsync(User, vm.Project.Id))) return NotFound();
        var (ok, message) = await refunds.AddAsync(id, amount, paidOn, proof, note, User);
        this.Toast(ok ? "Đã ghi nhận hoàn tiền" : "Chưa ghi nhận được", message, ok ? "success" : "warning");
        return Redirect(Url.Action(nameof(Details), new { id })! + "#refund");
    }

    /// <summary>1w30: xóa một lần hoàn tiền đã ghi nhận (kéo theo xóa file chứng từ).</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "FinanceLead,Admin")]
    [Route("Expenses/Refunds/{rid:int}/Delete")]
    public async Task<IActionResult> DeleteRefund(int rid, [FromServices] IRefundService refunds)
    {
        var loc = await refunds.LocateAsync(rid);
        if (loc == null || !WigoRoles.CanApprove(await _access.RoleAsync(User, loc.Value.ProjectId))) return NotFound();
        var (ok, message) = await refunds.DeleteAsync(rid, User);
        this.Toast(ok ? "Đã xóa" : "Chưa xóa được", message, ok ? "success" : "warning");
        return Redirect(Url.Action(nameof(Details), new { id = loc.Value.ExpenseId })! + "#refund");
    }

    /// <summary>1w30: chứng từ chuyển khoản hoàn tiền; chỉ Trưởng dự án / Người duyệt của dự án chứa giao dịch.</summary>
    [HttpGet]
    [Authorize(Roles = "FinanceLead,Admin")]
    [Route("Expenses/Refunds/{rid:int}/Proof")]
    public async Task<IActionResult> RefundProof(int rid, [FromServices] IWebHostEnvironment env, [FromServices] IRefundService refunds)
    {
        var loc = await refunds.LocateAsync(rid);
        if (loc == null || !WigoRoles.CanApprove(await _access.RoleAsync(User, loc.Value.ProjectId))) return NotFound();
        return this.PrivateFile(UploadedFiles.Resolve(env.WebRootPath, await refunds.ProofUrlAsync(rid)));
    }

    [HttpGet]
    [Authorize(Roles = "FinanceLead,Admin")]
    [Route("Expenses/Evidence/{id:int}/{index:int}")]
    public async Task<IActionResult> Evidence(int id, int index, [FromServices] IWebHostEnvironment env)
    {
        var vm = await _ui.GetExpenseAsync(id);
        if (vm == null) return NotFound();
        if (!WigoRoles.CanView(await _access.RoleAsync(User, vm.Project.Id))) return NotFound();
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
        // 1w1 đợt D: giao dịch của người nộp đang bị vô hiệu hóa bị giữ lại: không duyệt được (từ chối / yêu cầu bổ sung vẫn được) cho tới khi mở lại.
        // 1w30 (hoàn tiền) dùng lại IProjectAccessService.IsSubmitterDisabledAsync để giữ khoản hoàn của người nộp này.
        if (decision == "approve" && await _access.IsSubmitterDisabledAsync(current.Project.Id, current.Expense.CreatedByUserId))
        {
            this.Toast("Giao dịch đang bị giữ", "Người nộp đã bị vô hiệu hóa trong dự án. Hãy mở lại người này, hoặc từ chối / yêu cầu bổ sung.", "warning");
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

    /// <summary>Bật/tắt công khai khoản đã ghi nhận trên Cổng minh bạch.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "FinanceLead,Admin")]
    public async Task<IActionResult> SetPublic(int id, bool isPublic)
    {
        var current = await _ui.GetExpenseAsync(id);
        if (current == null) return NotFound();
        if (!WigoRoles.CanApprove(await _access.RoleAsync(User, current.Project.Id)))
        {
            this.Toast("Bạn chỉ có quyền xem", "Chỉ Trưởng dự án hoặc Người duyệt mới xử lý được giao dịch.", "warning");
            return RedirectToAction(nameof(Details), new { id });
        }
        if (current.Expense.Status != ExpenseStatus.Recorded)
        {
            this.Toast("Chưa đổi được công khai", "Chỉ khoản đã ghi nhận mới đặt được công khai trên cổng.", "warning");
            return RedirectToAction(nameof(Details), new { id });
        }
        if (!await _ui.SetExpensePublicAsync(id, isPublic)) return NotFound();
        this.Toast(isPublic ? "Đã công khai khoản này" : "Đã ẩn khoản này khỏi cổng");
        return RedirectToAction(nameof(Details), new { id });
    }

    // ---------------------------------------------------------------- member: MemberSubmit → MemberReview → MemberSuccess

    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> Create(int? projectId, Guid? draftId, string? type, string? activity, string? purpose, string? payer, string? fundingSource)
    {
        if (RequireMember() is { } login) return login;
        // 1w1 đợt C: chỉ nộp được vào dự án mà mình có vai trò từ Thành viên nộp trở lên.
        var allowed = await _access.SubmittableProjectIdsAsync(User);
        var choices = await _ui.GetSubmittableProjectsAsync(allowed);
        // 1w1 đợt E: link nộp dài hạn (/Expenses/Create?projectId=N) mở bởi người chưa thuộc dự án N: mời gửi yêu cầu tham gia (vai trò Thành viên nộp) thay vì đổi sang dự án khác.
        // Link này không cấp quyền gì: chỉ thành viên đã được duyệt (và không bị vô hiệu hóa) mới nộp được, kiểm lại ở POST Create.
        if (projectId != null && allowed != null && !allowed.Contains(projectId.Value) && UserId() is { } uid)
            return View("JoinOffer", await _invites.SubmitJoinPageAsync(projectId.Value, uid));
        // Đúng dự án được yêu cầu nếu được phép (kể cả đã dừng nhận: trang báo "đã dừng nhận chứng từ"); nếu không thì dự án đầu tiên đang nhận.
        var requested = projectId != null && (allowed == null || allowed.Contains(projectId.Value)) ? projectId : null;
        var chosen = requested ?? choices.FirstOrDefault()?.Id;
        if (chosen == null) return View("NoProject");
        var project = await _ui.GetProjectAsync(chosen.Value);
        if (project == null) return View("NoProject");
        ViewData["SubmitProjects"] = choices;
        if (draftId != null)
        {
            var draft = await _drafts.GetAsync(draftId.Value, UserId() ?? "");
            if (draft == null || draft.ProjectId != project.Id)
                this.Toast("Không tìm thấy bản nháp", "Bản nháp đã được gửi, xóa hoặc quá hạn lưu. Bạn có thể nhập giao dịch mới.", "warning");
            else
                ViewData["DraftId"] = draft.Id;
        }
        // "Nộp giao dịch tiếp theo": điền sẵn từ giao dịch trước; giá trị lạ bị bỏ (loại phải là chi/thu, nguồn phải thuộc dự án), chữ tự do cắt 200 ký tự.
        if (draftId == null)
        {
            string? Clean(string? v) => string.IsNullOrWhiteSpace(v) ? null : (v.Trim().Length > 200 ? v.Trim()[..200] : v.Trim());
            ViewData["Prefill"] = new
            {
                type = type is "chi" or "thu" ? type : null,
                activity = Clean(activity),
                purpose = Clean(purpose),
                payer = Clean(payer),
                fundingSource = project.FundingSources.Any(f => f.Name == fundingSource) ? fundingSource : null,
            };
        }
        ViewData["MemberName"] = await CurrentMemberNameAsync();
        // Model OCR mặc định có đọc được PDF không (PdfInput=none thì PDF phải nhập tay): form hiển thị gợi ý.
        ViewData["PdfOcr"] = (await _ocrCatalog.ResolveAsync(null, HttpContext.RequestAborted)) is { } ocrModel && ocrModel.PdfMode != PdfInputMode.None;
        return View(project);
    }

    /// <summary>Gửi yêu cầu tham gia (Thành viên nộp) từ link nộp dài hạn; Trưởng dự án duyệt ở Projects/Share.</summary>
    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RequestJoin(int projectId, string? message)
    {
        if (RequireMember() is { } login) return login;
        var (ok, text) = await _invites.RequestSubmitterJoinAsync(projectId, UserId()!, message);
        this.Toast(ok ? "Đã gửi yêu cầu" : "Chưa gửi được yêu cầu", text, ok ? "success" : "warning");
        return RedirectToAction(nameof(Create), new { projectId });
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(60_000_000)]
    public async Task<IActionResult> Create(WigoSubmitInput input)
    {
        if (RequireMember() is { } login) return login;
        if (!await CanSubmitToAsync(input.ProjectId))
        {
            this.Toast("Bạn chưa thuộc dự án này", "Liên hệ Trưởng dự án để được thêm vào dự án trước khi nộp chứng từ.", "warning");
            return RedirectToAction(nameof(Create));
        }
        await _demoLimits.RequireAsync(DemoMetric.Submission); // 1w36: tài khoản demo nộp tối đa Demo:Limits:SubmissionsPerDay giao dịch mỗi ngày (vượt mức: HTTP 429)
        var (success, error, expenseId) = await _ui.SubmitAsync(input, UserId());
        if (!success)
        {
            this.Toast("Chưa gửi được giao dịch", error, "warning");
            return RedirectToAction(nameof(Create), new { projectId = input.ProjectId, draftId = input.DraftId });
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
        var userId = UserId();
        var vm = await _ui.GetMemberBillsAsync(userId, await CurrentMemberNameAsync(), projectId, Request.TrackedTokens());
        if (userId != null) vm.Drafts = await _drafts.ListMineAsync(userId);
        return View(vm);
    }

    private string? UserId() => User.FindFirstValue(ClaimTypes.NameIdentifier);

    /// <summary>Server kiểm lại ProjectId nhận từ form: vai trò dự án phải từ Thành viên nộp trở lên (nhà tài trợ và người ngoài dự án thì không).</summary>
    private async Task<bool> CanSubmitToAsync(int projectId) => WigoRoles.CanSubmit(await _access.RoleAsync(User, projectId));

    // ---------------------------------------------------------------- nháp giao dịch trên server (ảnh ở App_Data/drafts, chỉ chủ nháp xem được)

    /// <summary>Endpoint JSON của nháp chỉ dành cho thành viên đã đăng nhập (như trang Create); null khi được phép.</summary>
    private IActionResult? DraftAuthGuard() =>
        User.Identity?.IsAuthenticated == true && User.IsInRole("Member") && UserId() != null
            ? null
            : Unauthorized(new { success = false, message = "Vui lòng đăng nhập để lưu nháp." });

    /// <summary>Tạo/cập nhật nháp. Form: draftId?, projectId, formJson, files[] kèm slots[] cùng thứ tự (transfer | invoice); pruneFiles=true + keep[] (tên file nháp còn dùng) thì file nháp cũ không nằm trong keep bị xóa.</summary>
    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(60_000_000)]
    public async Task<IActionResult> SaveDraft(Guid? draftId, int projectId, string? formJson, List<IFormFile>? files, List<string>? slots, List<string>? keep, bool pruneFiles = false)
    {
        if (DraftAuthGuard() is { } denied) return denied;
        var project = await _ui.GetProjectAsync(projectId);
        if (project == null) return NotFound(new { success = false, message = "Dự án không tồn tại." });
        if (!await CanSubmitToAsync(projectId)) return StatusCode(403, new { success = false, message = "Bạn chưa thuộc dự án này." });
        if (!project.SubmissionsOpen) return Conflict(new { success = false, message = "Dự án đã dừng nhận chứng từ." });
        var uploads = (files ?? new()).Select((f, i) => (File: f, Slot: slots?.ElementAtOrDefault(i) ?? "invoice")).ToList();
        var (draft, added, error) = await _drafts.SaveAsync(draftId, projectId, UserId()!, string.IsNullOrWhiteSpace(formJson) ? "{}" : formJson, uploads,
            pruneFiles ? (keep ?? new()) : null, HttpContext.RequestAborted);
        if (draft == null)
            return error == ExpenseDraftService.DraftGone ? NotFound(new { success = false, gone = true, message = error }) : BadRequest(new { success = false, message = error });
        return Ok(new
        {
            success = true,
            draftId = draft.Id,
            updatedAt = WigoUi.ToLocal(draft.UpdatedAt).ToString("HH:mm"),
            added = added.Select(f => DraftFileJson(draft.Id, f)),
        });
    }

    private object DraftFileJson(Guid draftId, DraftFile f) => new
    {
        name = f.Name, originalName = f.OriginalName, size = f.Size, contentType = f.ContentType, slot = f.Slot,
        url = Url.Action(nameof(DraftFile), "Expenses", new { draftId, name = f.Name }),
    };

    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> GetDraft(Guid id)
    {
        if (DraftAuthGuard() is { } denied) return denied;
        var draft = await _drafts.GetAsync(id, UserId()!);
        if (draft == null) return NotFound(new { success = false, message = "Không tìm thấy bản nháp." });
        Response.Headers.CacheControl = "private, no-store";
        return Ok(new
        {
            success = true,
            draftId = draft.Id,
            projectId = draft.ProjectId,
            form = System.Text.Json.JsonDocument.Parse(draft.FormJson).RootElement,
            files = ExpenseDraftService.ParseFiles(draft).Select(f => DraftFileJson(draft.Id, f)),
        });
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteDraft(Guid id)
    {
        if (RequireMember() is { } login) return login;
        if (await _drafts.DeleteAsync(id, UserId() ?? ""))
            this.Toast("Đã xóa bản nháp", "Ảnh lưu trong bản nháp cũng đã được xóa.", "neutral");
        else
            this.Toast("Không tìm thấy bản nháp", "Bản nháp có thể đã được xóa hoặc đã gửi.", "warning");
        return RedirectToAction(nameof(MyExpenses));
    }

    /// <summary>Ảnh của nháp: chỉ chủ nháp xem được (khác với Evidence, file nằm ngoài wwwroot).</summary>
    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> DraftFile(Guid draftId, string name)
    {
        if (DraftAuthGuard() != null) return NotFound();
        var draft = await _drafts.GetAsync(draftId, UserId()!);
        return draft == null ? NotFound() : this.PrivateFile(_drafts.ResolveFile(draft, name));
    }

    /// <summary>Quản lý chỉ được bổ sung hộ khi có quyền duyệt (CanApprove) trên dự án của giao dịch hoặc là Admin; người nộp và người có mã theo dõi giữ quyền.</summary>
    private async Task<bool> CanResubmitAsync(int id)
    {
        var role = await ExpenseProjectRoleAsync(id);
        return await _ui.CanResubmitAsync(id, User.FindFirstValue(ClaimTypes.NameIdentifier), WigoRoles.CanApprove(role), Request.TrackedTokens());
    }

    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> Resubmit(int id)
    {
        if (RequireMember() is { } login) return login;
        if (!await CanResubmitAsync(id)) return NotFound();
        if (!await _ui.IsNeedsMoreAsync(id))
        {
            this.Toast("Không cần bổ sung", "Giao dịch này không ở trạng thái cần bổ sung chứng từ.", "warning");
            return RedirectToAction(nameof(MyExpenses));
        }
        var vm = await _ui.GetExpenseAsync(id);
        if (vm == null) return NotFound();
        ViewData["PostUrl"] = Url.Action(nameof(Resubmit), new { id });
        ViewData["CancelUrl"] = Url.Action(nameof(MyExpenses));
        return View(vm);
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(60_000_000)]
    public async Task<IActionResult> Resubmit(int id, List<IFormFile>? files, List<string>? kinds)
    {
        if (RequireMember() is { } login) return login;
        if (!await CanResubmitAsync(id)) return NotFound();
        var (ok, message) = await _ui.ResubmitAsync(id, files, kinds);
        if (ok)
            this.Toast("Đã bổ sung ảnh mới", "Ảnh cũ vẫn được giữ trong lịch sử để người phụ trách đối chiếu.");
        else
            this.Toast("Chưa gửi được ảnh", message, "warning");
        return RedirectToAction(nameof(MyExpenses));
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("ocr")]
    [RequestSizeLimit(MaxOcrRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxOcrRequestBytes)]
    [OcrRequestTooLarge(MaxOcrRequestBytes)]
    public async Task<IActionResult> ExtractOcr(IFormFile? file)
    {
        if (User.Identity?.IsAuthenticated != true)
            return Unauthorized(new { success = false, message = "Vui lòng đăng nhập để đọc chứng từ." });

        if (file == null || file.Length == 0)
            return BadRequest(new { success = false, message = "Vui lòng chọn ít nhất một chứng từ." });

        var result = await _ocr.ExtractAsync(file, HttpContext.RequestAborted);
        return Ok(result);
    }

    /// <summary>1w30: đọc ảnh mã QR tài khoản ngân hàng của thành viên ứng trước để điền sẵn form (không lưu ảnh).</summary>
    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("ocr")]
    [RequestSizeLimit(9_000_000)]
    [Route("Expenses/ReadRefundQr")]
    public async Task<IActionResult> ReadRefundQr(IFormFile? file)
    {
        if (User.Identity?.IsAuthenticated != true)
            return Unauthorized(new { success = false, message = "Vui lòng đăng nhập để đọc chứng từ." });

        var (ok, message, account) = await RefundAccount.DecodeAsync(file, HttpContext.RequestAborted);
        if (account == null) return Ok(new { success = false, message });
        var bank = VietQr.FindBank(account.Bin);
        return Ok(new { success = true, bin = account.Bin, bankKnown = bank != null, bankName = VietQr.BankLabel(account.Bin), accountNumber = account.AccountNumber, accountName = account.AccountName, warning = ok ? message : null });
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
        if (id == null) return NotFound();
        if (!WigoRoles.CanApprove(await ExpenseProjectRoleAsync(id.Value))) return NoAccess();
        var result = await _expenseService.GetExpenseForEditAsync(id, await _access.ApprovableProjectIdsAsync(User));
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
        // both the current project and the project it is being moved to
        if (!WigoRoles.CanApprove(await ExpenseProjectRoleAsync(id)) || !WigoRoles.CanApprove(await _access.RoleAsync(User, model.ProjectId))) return NoAccess();
        if (!ModelState.IsValid)
        {
            ViewData["Projects"] = await _expenseService.GetProjectsForDropdownAsync(await _access.ApprovableProjectIdsAsync(User));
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
        if (!WigoRoles.CanManage(await ExpenseProjectRoleAsync(id))) return NoAccess();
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
        if (!WigoRoles.CanApprove(await ExpenseProjectRoleAsync(id))) return NoAccess();
        if (!ModelState.IsValid) return View(model);
        // 1w1 đợt D: đường duyệt cũ cũng phải tôn trọng việc giữ giao dịch của người nộp bị vô hiệu hóa.
        if (model.NewStatus == ExpenseStatus.Recorded && await _ui.GetExpenseAsync(id) is { } held
            && await _access.IsSubmitterDisabledAsync(held.Project.Id, held.Expense.CreatedByUserId))
        {
            this.Toast("Giao dịch đang bị giữ", "Người nộp đã bị vô hiệu hóa trong dự án. Hãy mở lại người này, hoặc từ chối / yêu cầu bổ sung.", "warning");
            return RedirectToAction(nameof(Details), new { id });
        }
        if (await _expenseService.UpdateExpenseStatusAsync(id, model)) return RedirectToAction(nameof(Index));
        return View(model);
    }
    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("ocr")]
    [RequestSizeLimit(MaxOcrRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxOcrRequestBytes)]
    [OcrRequestTooLarge(MaxOcrRequestBytes)]
    public async Task<IActionResult> ExtractOcrBatch(List<IFormFile>? files)
    {
        if (User.Identity?.IsAuthenticated != true)
            return Unauthorized(new { success = false, message = "Vui lòng đăng nhập để đọc chứng từ." });

        if (files == null || files.Count == 0)
            return BadRequest(new { success = false, message = "Vui lòng chọn ít nhất một chứng từ." });

        // Tối đa MaxFilesPerBatch file (như giới hạn của form); file thừa bỏ và báo lại qua "dropped".
        var dropped = Math.Max(0, files.Count - RouterAiService.MaxFilesPerBatch);
        var batch = files.Take(RouterAiService.MaxFilesPerBatch).ToList();

        // File quá lớn không gửi cho AI: trả kết quả "nhập thủ công" kèm lý do cho đúng file đó.
        var results = new OcrExtractionResult?[batch.Count];
        var okIndexes = new List<int>();
        for (var i = 0; i < batch.Count; i++)
        {
            if (batch[i].Length > MaxOcrFileBytes)
                results[i] = RouterAiService.Failed(batch[i], i, $"File \"{batch[i].FileName}\" lớn hơn {MaxOcrFileBytes / 1024 / 1024} MB nên không đọc tự động, vui lòng nhập thủ công.", OcrErrorKind.Config);
            else okIndexes.Add(i);
        }
        if (okIndexes.Count > 0)
        {
            var read = await _ocr.ExtractBatchAsync(okIndexes.Select(i => batch[i]).ToList(), HttpContext.RequestAborted);
            for (var k = 0; k < okIndexes.Count; k++) results[okIndexes[k]] = read[k] with { FileIndex = okIndexes[k] };
        }
        var previews = batch.Select((_, i) => Request.Form.Files.GetFile($"preview_{i}")).ToList();
        var checks = await _docCheck.CheckBatchAsync(batch, previews, HttpContext.RequestAborted);
        return Ok(new { success = true, items = results, dropped, checks = checks.Select(c => c == null ? null : new { kind = c.Kind, pOther = c.POther, pEvidence = c.PEvidence, suspicious = c.Suspicious }) });
    }
}
