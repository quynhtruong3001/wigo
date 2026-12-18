using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using QuestPDF.Fluent;
using Wigo.Models.Enums;
using Wigo.Helpers;
using Wigo.Services;
using Wigo.ViewModels;

namespace Wigo.Controllers;

[Authorize]
public class ProjectsController : Controller
{
    private readonly IProjectService _projectService;
    private readonly IWigoUiService _ui;
    private readonly IProjectAccessService _access;
    private readonly IReportExportService _reports;
    private readonly IProjectInviteService _invites;
    private readonly ISubmitLinkService _submitLinks;

    public ProjectsController(IProjectService projectService, IWigoUiService ui, IProjectAccessService access, IReportExportService reports, IProjectInviteService invites, ISubmitLinkService submitLinks)
    {
        _invites = invites;
        _submitLinks = submitLinks;
        _projectService = projectService;
        _ui = ui;
        _access = access;
        _reports = reports;
    }

    // ---------------------------------------------------------------- access (owner | approver | viewer), every plan

    private async Task<bool> CanManageAsync(int id) => WigoRoles.CanManage(await _access.RoleAsync(User, id));

    private IActionResult NoAccess(int? id = null)
    {
        this.Toast("Bạn không có quyền thực hiện thao tác này", "Liên hệ Trưởng dự án để được cấp quyền.", "warning");
        return id == null ? RedirectToAction(nameof(Index)) : RedirectToAction(nameof(Details), new { id });
    }

    // ---------------------------------------------------------------- tranbaoanh screens

    /// <summary>OrganizationDashboard</summary>
    [HttpGet]
    public async Task<IActionResult> Index() => View(await _ui.GetOrganizationAsync(await _access.VisibleProjectIdsAsync(User)));

    /// <summary>ProjectOverview / EmptyProject</summary>
    [HttpGet]
    public async Task<IActionResult> Details(int? id) => await ProjectPage(id, "Details");

    /// <summary>BudgetView</summary>
    [HttpGet]
    public async Task<IActionResult> Budget(int? id) => await ProjectPage(id, "Budget");

    /// <summary>ReportView</summary>
    [HttpGet]
    public async Task<IActionResult> Report(int? id) => await ProjectPage(id, "Report");

    /// <summary>ShareView</summary>
    [HttpGet]
    public async Task<IActionResult> Share(int? id) => await ProjectPage(id, "Share");

    private async Task<IActionResult> ProjectPage(int? id, string view)
    {
        id ??= Request.ActiveProjectId() ?? await _ui.DefaultProjectIdAsync();
        if (id == null) return RedirectToAction(nameof(Index));
        var role = await _access.RoleAsync(User, id.Value);
        if (!WigoRoles.CanView(role))
        {
            Response.Cookies.Delete("wigo_project");
            if (Request.Query.ContainsKey("id") || RouteData.Values.ContainsKey("id")) return NoAccess();
            return RedirectToAction(nameof(Index));
        }
        var vm = await _ui.GetProjectPageAsync(id.Value);
        if (vm == null) return NotFound();
        vm.Role = role!;
        if (view == "Share")
        {
            vm.Members = await _access.MembersAsync(id.Value);
            if (WigoRoles.CanApprove(role)) vm.SubmitLinks = await _submitLinks.LinksAsync(id.Value);
            if (WigoRoles.CanManage(role))
            {
                vm.Invites = await _invites.InvitesAsync(id.Value);
                vm.JoinRequests = await _invites.PendingRequestsAsync(id.Value);
            }
        }
        // Số yêu cầu tham gia đang chờ hiện ở tab "Chia sẻ" (chỉ Trưởng dự án).
        if (WigoRoles.CanManage(role)) ViewBag.PendingJoinRequests = await _invites.PendingCountAsync(id.Value);
        this.RememberProject(vm.Project.Id);
        return View(view, vm);
    }

    /// <summary>Full-page fallback for CreateProjectDialog.</summary>
    [HttpGet]
    public IActionResult Create() => View(new WigoCreateProjectInput
    {
        Name = "Tết sẻ chia 2027",
        Budget = 30_000_000,
        StartDate = new DateTime(2027, 1, 5),
        EndDate = new DateTime(2027, 2, 15),
    });

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(WigoCreateProjectInput model)
    {
        if (string.IsNullOrWhiteSpace(model.Name) || model.StartDate == null || model.EndDate == null || model.EndDate < model.StartDate)
        {
            ModelState.AddModelError(string.Empty, "Vui lòng nhập tên dự án và thời gian hợp lệ.");
            return View(model);
        }
        var id = await _ui.CreateProjectAsync(model, User.FindFirstValue(ClaimTypes.NameIdentifier));
        await _access.AddOwnerAsync(id, User);
        this.Toast("Đã tạo dự án nháp", "Thiết lập hạng mục ngân sách để bắt đầu nhận giao dịch.");
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>Full-page fallback for EditProjectDialog.</summary>
    [HttpGet]
    public async Task<IActionResult> Edit(int? id)
    {
        if (id == null) return NotFound();
        if (!await CanManageAsync(id.Value)) return NoAccess(id);
        var project = await _ui.GetProjectAsync(id.Value);
        if (project == null) return NotFound();
        this.RememberProject(project.Id);
        return View(new WigoEditProjectInput { Id = project.Id, Name = project.Name, StartDate = project.StartDate?.ToString("dd/MM/yyyy"), EndDate = project.EndDate?.ToString("dd/MM/yyyy"), ApprovalThreshold = ((long)project.ApprovalThreshold).ToString() });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, WigoEditProjectInput model)
    {
        model.Id = id;
        if (!await CanManageAsync(id)) return NoAccess(id);
        if (!await _ui.UpdateProjectAsync(model)) return NotFound();
        this.Toast("Đã cập nhật dự án", "Thông tin dự án đã được lưu.");
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "FinanceLead,Admin")]
    public async Task<IActionResult> Delete(int id)
    {
        if (!await CanManageAsync(id)) return NoAccess(id);
        if (!await _ui.DeleteProjectAsync(id)) return NotFound();
        Response.Cookies.Delete("wigo_project");
        this.Toast("Đã xóa dự án", "Dự án và giao dịch liên quan đã được xóa.", "neutral");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddCategory(int id, string name, string total, string? color)
    {
        if (!await CanManageAsync(id)) return NoAccess(id);
        var amount = decimal.TryParse(new string((total ?? "").Where(char.IsDigit).ToArray()), out var t) ? t : 0;
        if (await _ui.AddCategoryAsync(id, name, amount, color)) this.Toast("Đã thêm hạng mục", name);
        else this.Toast("Chưa thêm được hạng mục", "Vui lòng nhập tên và ngân sách.", "warning");
        return RedirectToAction(nameof(Budget), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddFundingSource(int id, string name, string amount)
    {
        if (!await CanManageAsync(id)) return NoAccess(id);
        var value = decimal.TryParse(new string((amount ?? "").Where(char.IsDigit).ToArray()), out var a) ? a : 0;
        if (await _ui.AddFundingSourceAsync(id, name, value)) this.Toast("Đã thêm nguồn tài trợ", name);
        else this.Toast("Chưa thêm được nguồn tài trợ", "Vui lòng nhập tên và số tiền.", "warning");
        return RedirectToAction(nameof(Budget), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetPublic(int id, bool enabled)
    {
        if (!await CanManageAsync(id)) return IsAjax() ? Forbid() : NoAccess(id);
        if (!await _ui.SetPublicAsync(id, enabled)) return NotFound();
        if (IsAjax()) return Ok(new { enabled });
        this.Toast(enabled ? "Cổng minh bạch đã bật" : "Cổng minh bạch đã tắt", enabled ? "Đường dẫn công khai đang hoạt động." : "Đường dẫn công khai đã bị khóa.", enabled ? "success" : "warning");
        return RedirectToAction(nameof(Share), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetSubmissions(int id, bool open)
    {
        if (!await CanManageAsync(id)) return IsAjax() ? Forbid() : NoAccess(id);
        if (!await _ui.SetSubmissionsOpenAsync(id, open)) return NotFound();
        if (IsAjax()) return Ok(new { open });
        this.Toast(open ? "Đã mở nhận chứng từ" : "Đã dừng nhận chứng từ", open ? "Link và mã QR đang hoạt động." : "Link nộp chứng từ đã bị khóa.", open ? "success" : "warning");
        return RedirectToAction(nameof(Share), new { id });
    }

    private bool IsAjax() => Request.Headers["X-Requested-With"] == "fetch";

    // ---------------------------------------------------------------- reports: watermark by plan

    /// <summary>Báo cáo tài chính & tác động (PDF). Free: luôn có watermark. Pro/Business: tùy chọn.</summary>
    [HttpGet]
    public async Task<IActionResult> ExportPdf(int id, bool watermark = true)
    {
        if (!WigoRoles.CanView(await _access.RoleAsync(User, id))) return NoAccess();
        var vm = await _ui.GetProjectPageAsync(id);
        if (vm == null) return NotFound();
        var wm = WigoPlan.Watermark(watermark);
        var bytes = _reports.GenerateProjectReportPdf(vm, wm);
        await _ui.LogAsync(id, null, "report_exported", $"PDF · {(wm ? "có" : "không")} watermark · {WigoPlan.Label}");
        return File(bytes, "application/pdf", $"BaoCao_{Slug(vm.Project.Name)}.pdf");
    }

    [HttpGet]
    public async Task<IActionResult> ExportExcel(int id, bool watermark = true)
    {
        if (!WigoRoles.CanView(await _access.RoleAsync(User, id))) return NoAccess();
        var vm = await _ui.GetProjectPageAsync(id);
        if (vm == null) return NotFound();
        var wm = WigoPlan.Watermark(watermark);
        var bytes = _reports.GenerateProjectReportExcel(vm, wm);
        await _ui.LogAsync(id, null, "report_exported", $"Excel · {(wm ? "có" : "không")} watermark · {WigoPlan.Label}");
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"SoThuChi_{Slug(vm.Project.Name)}.xlsx");
    }

    private static string Slug(string name) => string.Concat(name.Where(c => char.IsLetterOrDigit(c) || c == ' ')).Trim().Replace(' ', '_');

    /// <summary>Báo cáo riêng cho nhà tài trợ: logo tổ chức, con dấu, chữ ký; chỉ các khoản chi từ nguồn của nhà tài trợ đó.</summary>
    [HttpGet]
    public async Task<IActionResult> SponsorReport(int id, int sourceId, bool? watermark = null)
    {
        var role = await _access.RoleAsync(User, id);
        if (!WigoRoles.CanSeeSponsorReport(role)) return NoAccess();
        var vm = await _ui.GetSponsorReportAsync(id, sourceId, watermark);
        if (vm == null) return NotFound();
        vm.CanEdit = WigoRoles.CanManage(role);
        this.RememberProject(id);
        return View(vm);
    }

    [HttpGet]
    [Route("Projects/{id:int}/Brand/{kind}")]
    public async Task<IActionResult> Brand(int id, string kind, [FromServices] IWebHostEnvironment env)
    {
        if (!WigoRoles.CanSeeSponsorReport(await _access.RoleAsync(User, id))) return NotFound();
        var branding = await _ui.GetBrandingAsync();
        var url = kind == "logo" ? branding.LogoUrl : kind == "stamp" ? branding.StampUrl : null;
        if (kind != "logo" && kind != "stamp") return NotFound();
        return this.PrivateFile(UploadedFiles.Resolve(env.WebRootPath, url));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveBranding(int id, int sourceId, WigoBranding input, IFormFile? logo, IFormFile? stamp)
    {
        if (!await CanManageAsync(id)) return NoAccess(id);
        await _ui.SaveBrandingAsync(input, logo, stamp);
        this.Toast("Đã lưu logo và con dấu", "Áp dụng cho mọi báo cáo nhà tài trợ.");
        return RedirectToAction(nameof(SponsorReport), new { id, sourceId });
    }

    // ---------------------------------------------------------------- Phân quyền truy cập (Share tab)

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddMember(int id, string identifier, string role)
    {
        if (!await CanManageAsync(id)) return NoAccess(id);
        var (ok, message) = await _access.AddMemberAsync(id, identifier, role, User);
        this.Toast(ok ? "Đã cấp quyền" : "Chưa cấp được quyền", message, ok ? "success" : "warning");
        return RedirectToAction(nameof(Share), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangeMemberRole(int id, int memberId, string role)
    {
        if (!await CanManageAsync(id)) return NoAccess(id);
        var (ok, message) = await _access.ChangeRoleAsync(id, memberId, role, User);
        this.Toast(ok ? "Đã đổi quyền" : "Chưa đổi được quyền", message, ok ? "success" : "warning");
        return RedirectToAction(nameof(Share), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoveMember(int id, int memberId)
    {
        if (!await CanManageAsync(id)) return NoAccess(id);
        var (ok, message) = await _access.RemoveMemberAsync(id, memberId, User);
        this.Toast(ok ? "Đã thu hồi quyền" : "Chưa thu hồi được quyền", message, ok ? "neutral" : "warning");
        return RedirectToAction(nameof(Share), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DisableMember(int id, int memberId, string reason, string? note)
    {
        if (!await CanManageAsync(id)) return NoAccess(id);
        var (ok, message) = await _access.DisableMemberAsync(id, memberId, reason, note, User);
        this.Toast(ok ? "Đã vô hiệu hóa thành viên" : "Chưa vô hiệu hóa được", message, ok ? "neutral" : "warning");
        return RedirectToAction(nameof(Share), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EnableMember(int id, int memberId)
    {
        if (!await CanManageAsync(id)) return NoAccess(id);
        var (ok, message) = await _access.EnableMemberAsync(id, memberId, User);
        this.Toast(ok ? "Đã mở lại thành viên" : "Chưa mở lại được", message, ok ? "success" : "warning");
        return RedirectToAction(nameof(Share), new { id });
    }

    // ---------------------------------------------------------------- Link mời tham gia + yêu cầu tham gia (1w1 đợt D)

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateInvite(int id, string role, string? label, DateTime? expiresOn, int? maxUses)
    {
        if (!await CanManageAsync(id)) return NoAccess(id);
        var (ok, message) = await _invites.CreateInviteAsync(id, role, label, expiresOn, maxUses, User);
        this.Toast(ok ? "Đã tạo link mời" : "Chưa tạo được link mời", message, ok ? "success" : "warning");
        return Redirect(Url.Action(nameof(Share), new { id }) + "#invites");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RevokeInvite(int id, int inviteId)
    {
        if (!await CanManageAsync(id)) return NoAccess(id);
        var (ok, message) = await _invites.RevokeInviteAsync(id, inviteId, User);
        this.Toast(ok ? "Đã thu hồi link mời" : "Chưa thu hồi được", message, ok ? "neutral" : "warning");
        return Redirect(Url.Action(nameof(Share), new { id }) + "#invites");
    }

    // ---------------------------------------------------------------- Link nộp ngắn hạn cho người ngoài (1w1 đợt E): Trưởng dự án hoặc Người duyệt

    private async Task<bool> CanApproveAsync(int id) => WigoRoles.CanApprove(await _access.RoleAsync(User, id));

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateSubmitLink(int id, string? label, DateTime? expiresOn, int? maxSubmissions, int? maxPerPhone, decimal? maxAmount, List<int>? categoryIds)
    {
        if (!await CanApproveAsync(id)) return NoAccess(id);
        var (ok, message) = await _submitLinks.CreateAsync(id, label, expiresOn, maxSubmissions, maxPerPhone, maxAmount, categoryIds, User);
        this.Toast(ok ? "Đã tạo link cho người ngoài" : "Chưa tạo được link", message, ok ? "success" : "warning");
        return Redirect(Url.Action(nameof(Share), new { id }) + "#guest-links");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RevokeSubmitLink(int id, int linkId)
    {
        if (!await CanApproveAsync(id)) return NoAccess(id);
        var (ok, message) = await _submitLinks.RevokeAsync(id, linkId, User);
        this.Toast(ok ? "Đã thu hồi link" : "Chưa thu hồi được", message, ok ? "neutral" : "warning");
        return Redirect(Url.Action(nameof(Share), new { id }) + "#guest-links");
    }

    /// <summary>Trang in cho một link ngắn hạn: tên dự án, nhãn, mã QR, đường dẫn, hạn dùng.</summary>
    [HttpGet]
    public async Task<IActionResult> PrintSubmitLink(int id, int linkId)
    {
        if (!await CanApproveAsync(id)) return NoAccess(id);
        var link = await _submitLinks.GetAsync(id, linkId);
        if (link == null) return NotFound();
        Response.Headers.CacheControl = "private, no-store";
        return View(link);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ApproveJoin(int id, int requestId, string role)
    {
        if (!await CanManageAsync(id)) return NoAccess(id);
        var (ok, message) = await _invites.ApproveAsync(id, requestId, role, User);
        this.Toast(ok ? "Đã duyệt yêu cầu" : "Chưa duyệt được", message, ok ? "success" : "warning");
        return Redirect(Url.Action(nameof(Share), new { id }) + "#join-requests");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RejectJoin(int id, int requestId, string? reason)
    {
        if (!await CanManageAsync(id)) return NoAccess(id);
        var (ok, message) = await _invites.RejectAsync(id, requestId, reason, User);
        this.Toast(ok ? "Đã từ chối yêu cầu" : "Chưa từ chối được", message, ok ? "neutral" : "warning");
        return Redirect(Url.Action(nameof(Share), new { id }) + "#join-requests");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "FinanceLead,Admin")]
    public async Task<IActionResult> ToggleArchive(int id, string? returnTo = null)
    {
        if (!await CanManageAsync(id)) return NoAccess(id);
        var (success, _) = await _projectService.ToggleArchiveAsync(id);
        if (!success) return NotFound();

        var project = await _ui.GetProjectAsync(id);
        await _ui.LogAsync(id, null, project?.IsArchived == true ? "project_archived" : "project_reopened", null);
        if (project?.IsArchived == true)
            this.Toast("Đã đóng sổ và lưu trữ", "Dự án ngừng nhận giao dịch mới. Báo cáo và cổng công khai vẫn hoạt động.");
        else
            this.Toast("Đã mở lại dự án", "Dự án có thể nhận giao dịch mới.");
        return returnTo == "details" ? RedirectToAction(nameof(Details), new { id }) : RedirectToAction(nameof(Index));
    }
}