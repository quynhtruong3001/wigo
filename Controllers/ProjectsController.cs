﻿﻿using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using QuestPDF.Fluent;
using SixLabors.ImageSharp;
using Wigo.Models.Enums;
using Wigo.Helpers;
using Wigo.Services;
using Wigo.Services.Demo;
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
    private readonly IRedactionService _redactions;
    private readonly IRedactionSuggestService _suggest;
    private readonly ISponsorService _sponsors;

    public ProjectsController(IProjectService projectService, IWigoUiService ui, IProjectAccessService access, IReportExportService reports, IProjectInviteService invites, ISubmitLinkService submitLinks, IRedactionService redactions, IRedactionSuggestService suggest, ISponsorService sponsors)
    {
        _sponsors = sponsors;
        _invites = invites;
        _submitLinks = submitLinks;
        _redactions = redactions;
        _suggest = suggest;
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
            vm.SponsorLinks = await _sponsors.LinksAsync(id.Value);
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
    [Authorize(Roles = "FinanceLead,Admin,SuperAdmin")]
    [DenyDemo(DemoUser.CannotCreateProject)]
    public IActionResult Create() => View(new WigoCreateProjectInput
    {
        Name = "Tết sẻ chia 2027",
        Budget = 30_000_000,
        StartDate = new DateTime(2027, 1, 5),
        EndDate = new DateTime(2027, 2, 15),
    });

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "FinanceLead,Admin,SuperAdmin")]
    [DenyDemo(DemoUser.CannotCreateProject)]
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
    [DenyDemo(DemoUser.CannotDeleteProject)]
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
        else this.Toast("Chưa thêm được nguồn tài trợ", "Vui lòng nhập tên (chưa trùng nguồn khác) và số tiền.", "warning");
        return RedirectToAction(nameof(Budget), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RenameFundingSource(int id, int sourceId, string name)
    {
        if (!await CanManageAsync(id)) return NoAccess(id);
        var (ok, error) = await _ui.RenameFundingSourceAsync(id, sourceId, name);
        if (ok) this.Toast("Đã đổi tên nguồn tài trợ", name);
        else this.Toast("Chưa đổi được tên nguồn", error ?? "Vui lòng thử lại.", "warning");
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
    public async Task<IActionResult> SetListedOnOrgPage(int id, bool listed)
    {
        if (!await CanManageAsync(id)) return IsAjax() ? Forbid() : NoAccess(id);
        if (!await _ui.SetListedOnOrgPageAsync(id, listed)) return NotFound();
        if (IsAjax()) return Ok(new { listed });
        this.Toast(listed ? "Đã hiện trên trang tổng hợp" : "Đã gỡ khỏi trang tổng hợp", listed ? "Dự án và link cổng được liệt kê công khai." : "Dự án không còn được liệt kê.", listed ? "success" : "warning");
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

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RegeneratePublicLink(int id)
    {
        if (!await CanManageAsync(id)) return NoAccess(id);
        var token = await _ui.RegeneratePublicTokenAsync(id);
        if (token == null) return NotFound();
        this.Toast("Đã tạo link mới", "Link cũ đã ngừng hoạt động.");
        return RedirectToAction(nameof(Share), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetPortalSections(int id, string[]? shown)
    {
        if (!await CanManageAsync(id)) return NoAccess(id);
        if (!await _ui.SetPortalSectionsAsync(id, shown)) return NotFound();
        this.Toast("Đã lưu mục hiển thị");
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
        // 1w32: nhà tài trợ chỉ mở báo cáo của nguồn mình đại diện.
        if (role == WigoRoles.Sponsor)
        {
            var uid = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (uid == null || !(await _sponsors.MySourceIdsAsync(id, uid)).Contains(sourceId)) return NotFound();
        }
        var vm = await _ui.GetSponsorReportAsync(id, sourceId, watermark);
        if (vm == null) return NotFound();
        vm.CanEdit = WigoRoles.CanManage(role);
        vm.IsSponsorViewer = role == WigoRoles.Sponsor;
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
        if (ok && role == WigoRoles.Sponsor)
            this.Toast("Đã cấp quyền", "Đã cấp quyền nhưng chưa gắn nguồn tài trợ nào — nhà tài trợ sẽ chưa thấy phần của mình; gắn ở trang Thành viên/Nhà tài trợ.", "warning");
        else
            this.Toast(ok ? "Đã cấp quyền" : "Chưa cấp được quyền", message, ok ? "success" : "warning");
        return RedirectToAction(nameof(Share), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangeMemberRole(int id, int memberId, string role)
    {
        if (!await CanManageAsync(id)) return NoAccess(id);
        var (ok, message) = await _access.ChangeRoleAsync(id, memberId, role, User);
        if (ok && role == WigoRoles.Sponsor && !await _sponsors.MemberHasSourcesAsync(id, memberId))
            this.Toast("Đã đổi quyền", "Đã đổi quyền nhưng chưa gắn nguồn tài trợ nào — nhà tài trợ sẽ chưa thấy phần của mình; gắn ở trang Thành viên/Nhà tài trợ.", "warning");
        else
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
    [DenyDemo(DemoUser.CannotCreateLinks)]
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
    [DenyDemo(DemoUser.CannotCreateLinks)]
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
    public async Task<IActionResult> ApproveJoin(int id, int requestId, string role, List<int>? sponsorSourceIds)
    {
        if (!await CanManageAsync(id)) return NoAccess(id);
        var (ok, message) = await _invites.ApproveAsync(id, requestId, role, User, sponsorSourceIds);
        // 1w37-a: vẫn duyệt, nhưng nhà tài trợ chưa gắn nguồn nào thì chưa thấy gì → cảnh báo người duyệt.
        if (ok && role == WigoRoles.Sponsor && (sponsorSourceIds == null || sponsorSourceIds.Count == 0))
            this.Toast("Đã duyệt yêu cầu", "Đã duyệt nhưng chưa gắn nguồn tài trợ nào — nhà tài trợ sẽ chưa thấy phần của mình; gắn ở trang Thành viên/Nhà tài trợ.", "warning");
        else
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

    // ---------------------------------------------------------------- Che thông tin chứng từ (1w31)

    private static readonly string[] RedactionFilters = { "pending", "redacted", "notneeded", "notpublic", "all" };

    private async Task<int?> NextPendingRedactionIdAsync(int projectId, int excludeRid)
    {
        var rows = await _redactions.ListAsync(projectId);
        var sponsor = await _redactions.HasActiveSponsorAsync(projectId);
        return rows.Where(r => r.EvidenceIndex >= 0 && r.Status == RedactionStatus.Pending && (r.ExpenseIsPublic || sponsor) && r.Id != excludeRid)
            .Select(r => (int?)r.Id).FirstOrDefault();
    }

    [HttpGet, Route("Projects/{id:int}/Redactions")]
    public async Task<IActionResult> Redactions(int id, string? filter)
    {
        if (!await CanApproveAsync(id)) return NoAccess(id);
        await _redactions.SyncProjectAsync(id);
        var page = await _ui.GetProjectPageAsync(id);
        if (page == null) return NotFound();
        var role = await _access.RoleAsync(User, id) ?? "";

        var all = (await _redactions.ListAsync(id)).Where(r => r.EvidenceIndex >= 0).ToList();
        var sponsor = await _redactions.HasActiveSponsorAsync(id);
        ViewBag.HasSponsor = sponsor;
        var counts = new Dictionary<RedactionStatus, int>();
        foreach (var r in all)
        {
            if (r.Status == RedactionStatus.Pending && !r.ExpenseIsPublic && !sponsor) continue;
            counts[r.Status] = counts.GetValueOrDefault(r.Status) + 1;
        }

        filter = (filter ?? "pending").Trim().ToLowerInvariant();
        if (!RedactionFilters.Contains(filter)) filter = "pending";
        var rows = filter switch
        {
            "pending" => all.Where(r => r.Status == RedactionStatus.Pending && (r.ExpenseIsPublic || sponsor)).ToList(),
            "redacted" => all.Where(r => r.Status == RedactionStatus.Redacted).ToList(),
            "notneeded" => all.Where(r => r.Status == RedactionStatus.NotNeeded).ToList(),
            "notpublic" => all.Where(r => r.Status == RedactionStatus.NotPublic).ToList(),
            _ => all,
        };

        this.RememberProject(page.Project.Id);
        return View(new WigoRedactionQueueVm
        {
            Project = page.Project,
            Role = role,
            Filter = filter,
            Rows = rows,
            Counts = counts,
        });
    }

    /// <summary>1w30: hàng chờ hoàn tiền của dự án (chờ hoàn, hoàn một phần, tạm giữ, đã hoàn); chỉ Trưởng dự án / Người duyệt.</summary>
    [HttpGet, Route("Projects/{id:int}/Refunds")]
    public async Task<IActionResult> Refunds(int id, string? filter, [FromServices] IRefundService refunds)
    {
        if (!await CanApproveAsync(id)) return NoAccess(id);
        var page = await _ui.GetProjectPageAsync(id);
        if (page == null) return NotFound();
        var role = await _access.RoleAsync(User, id) ?? "";
        filter = RefundService.NormalizeFilter(filter);
        var (rows, counts) = await refunds.QueueAsync(id, filter);
        this.RememberProject(page.Project.Id);
        return View(new WigoRefundQueueVm
        {
            Project = page.Project,
            Role = role,
            Filter = filter,
            Rows = rows,
            Counts = counts,
        });
    }

    [HttpGet, Route("Projects/Redactions/{rid:int}")]
    public async Task<IActionResult> RedactionEdit(int rid)
    {
        var redaction = await _redactions.GetAsync(rid);
        if (redaction?.Expense == null) return NotFound();
        var projectId = redaction.Expense.ProjectId;
        if (!await CanApproveAsync(projectId)) return NoAccess(projectId);
        var page = await _ui.GetProjectPageAsync(projectId);
        if (page == null) return NotFound();

        var all = (await _redactions.ListAsync(projectId)).Where(r => r.EvidenceIndex >= 0).ToList();
        var row = all.FirstOrDefault(r => r.Id == rid);
        if (row == null) return NotFound();

        var urls = (redaction.Expense.EvidenceUrls ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (urls.Count == 0 && !string.IsNullOrWhiteSpace(redaction.Expense.ReceiptUrl)) urls.Add(redaction.Expense.ReceiptUrl);
        var index = urls.IndexOf(row.SourceUrl);
        if (index < 0) return NotFound();
        var originalUrl = Url.Action("Evidence", "Expenses", new { id = row.ExpenseId, index });
        if (originalUrl == null) return NotFound();

        var sponsorOn = await _redactions.HasActiveSponsorAsync(projectId);
        var nextId = all.Where(r => r.Status == RedactionStatus.Pending && (r.ExpenseIsPublic || sponsorOn) && r.Id != rid)
            .Select(r => (int?)r.Id).FirstOrDefault();
        var redactedPageCount = redaction.RedactedUrlList.Count;
        var (aiOk, aiModel) = await _suggest.AvailabilityAsync(HttpContext.RequestAborted);
        this.RememberProject(projectId);
        return View(new WigoRedactionEditVm
        {
            Project = page.Project,
            Row = row,
            OriginalUrl = originalUrl,
            RedactedImageUrls = Enumerable.Range(0, redactedPageCount)
                .Select(i => Url.Action(nameof(RedactionImage), new { rid, page = i }) ?? "")
                .Where(u => u.Length > 0)
                .ToList(),
            NextId = nextId,
            PendingLeft = await _redactions.PendingCountAsync(projectId),
            AiAvailable = aiOk,
            AiModelName = aiModel,
            SuggestUrl = Url.Action(nameof(RedactionSuggest), new { rid }) ?? "",
        });
    }

    [HttpGet, Route("Projects/Redactions/{rid:int}/Image/{page:int}")]
    public async Task<IActionResult> RedactionImage(int rid, int page, [FromServices] IWebHostEnvironment env)
    {
        var redaction = await _redactions.GetAsync(rid);
        if (redaction?.Expense == null) return NotFound();
        if (!await CanApproveAsync(redaction.Expense.ProjectId)) return NoAccess(redaction.Expense.ProjectId);
        if (page < 0 || page >= redaction.RedactedUrlList.Count) return NotFound();
        return this.PrivateFile(UploadedFiles.Resolve(env.WebRootPath, redaction.RedactedUrlList[page]));
    }

    [HttpPost, Route("Projects/Redactions/{rid:int}/Save"), ValidateAntiForgeryToken, RequestSizeLimit(30_000_000)]
    public async Task<IActionResult> RedactionSave(int rid, string? status, List<IFormFile>? pages)
    {
        var redaction = await _redactions.GetAsync(rid);
        if (redaction?.Expense == null) return NotFound();
        var projectId = redaction.Expense.ProjectId;
        if (!await CanApproveAsync(projectId))
            return IsAjax() ? StatusCode(StatusCodes.Status403Forbidden, new { ok = false, error = "Bạn không có quyền thực hiện thao tác này." }) : NoAccess(projectId);

        RedactionStatus? parsed = status switch
        {
            "redacted" => RedactionStatus.Redacted,
            "notneeded" => RedactionStatus.NotNeeded,
            _ => null,
        };
        if (parsed == null) return BadRequest(new { ok = false, error = "Trạng thái che không hợp lệ." });

        var (ok, error) = await _redactions.SaveRedactedAsync(rid, parsed.Value, pages ?? new List<IFormFile>());
        if (!ok) return BadRequest(new { ok = false, error = error ?? "Không lưu được ảnh đã che." });

        // Còn file chờ che thì sang file kế; hết thì ở lại chính file vừa lưu để thấy ngay bản đã che.
        var nextId = await NextPendingRedactionIdAsync(projectId, rid);
        if (nextId != null)
            this.Toast("Đã lưu bản đã che", "Xem lại ở mục Đã che của hàng chờ.", "success");
        else
            this.Toast("Đã lưu bản đã che", "Bản đã che hiển thị ngay bên dưới.", "success");
        var next = nextId != null
            ? Url.Action(nameof(RedactionEdit), new { rid = nextId.Value })
            : Url.Action(nameof(RedactionEdit), new { rid });
        return Ok(new { ok = true, next = next ?? $"/Projects/Redactions/{rid}" });
    }

    /// <summary>Đánh dấu "Không cần che" hàng loạt cho các dòng đang chờ (1w35); dùng lại SaveRedactedAsync của từng dòng nên file sạch được tạo như thao tác đơn lẻ.</summary>
    [HttpPost, Route("Projects/{id:int}/Redactions/BulkNotNeeded"), ValidateAntiForgeryToken]
    public async Task<IActionResult> RedactionBulkNotNeeded(int id, List<int>? rids)
    {
        if (!await CanApproveAsync(id)) return NoAccess(id);
        var ids = (rids ?? new List<int>()).Distinct().ToList();
        if (ids.Count == 0)
        {
            this.Toast("Chưa chọn dòng nào", "Hãy tick các chứng từ cần đánh dấu \"Không cần che\".", "warning");
            return RedirectToAction(nameof(Redactions), new { id, filter = "pending" });
        }
        var pendingIds = (await _redactions.ListAsync(id))
            .Where(r => r.EvidenceIndex >= 0 && r.Status == RedactionStatus.Pending).Select(r => r.Id).ToHashSet();
        int done = 0, failed = 0, pdfs = 0;
        foreach (var rid in ids)
        {
            // Chỉ nhận dòng thuộc dự án này và đang chờ che; id lạ bị bỏ qua.
            if (!pendingIds.Contains(rid)) continue;
            var (ok, error) = await _redactions.MarkNotNeededFromOriginalAsync(rid);
            if (ok) done++;
            else if (error != null && error.StartsWith("PDF")) pdfs++;
            else failed++;
        }
        var notes = new List<string>();
        if (pdfs > 0) notes.Add($"{pdfs} PDF cần mở từng dòng để che hoặc đánh dấu");
        if (failed > 0) notes.Add($"{failed} chứng từ lỗi, hãy thử lại");
        if (notes.Count == 0) this.Toast("Đã đánh dấu Không cần che", $"{done} chứng từ.");
        else this.Toast("Đánh dấu một phần", $"{done} chứng từ xong; " + string.Join("; ", notes) + ".", "warning");
        return RedirectToAction(nameof(Redactions), new { id, filter = "pending" });
    }

    /// <summary>Gợi ý vùng che bằng AI cho một trang của chứng từ (1w31). Trình che gọi lần lượt từng trang.</summary>
    [HttpPost, Route("Projects/Redactions/{rid:int}/Suggest"), ValidateAntiForgeryToken, EnableRateLimiting("redactai"), RequestSizeLimit(6_000_000)]
    public async Task<IActionResult> RedactionSuggest(int rid, IFormFile? page, int pageIndex, int pageCount)
    {
        var redaction = await _redactions.GetAsync(rid);
        if (redaction?.Expense == null) return NotFound(new { ok = false, error = "Không tìm thấy chứng từ." });
        var projectId = redaction.Expense.ProjectId;
        if (!await CanApproveAsync(projectId))
            return StatusCode(StatusCodes.Status403Forbidden, new { ok = false, error = "Bạn không có quyền thực hiện thao tác này." });

        if (page == null || page.Length < 1 || page.Length > 4 * 1024 * 1024 ||
            !(string.Equals(page.ContentType, "image/jpeg", StringComparison.OrdinalIgnoreCase) ||
              string.Equals(page.ContentType, "image/png", StringComparison.OrdinalIgnoreCase)))
            return BadRequest(new { ok = false, error = "Ảnh trang không hợp lệ (JPEG/PNG, tối đa 4 MB)." });

        byte[] bytes;
        try
        {
            using var ms = new MemoryStream();
            await page.CopyToAsync(ms, HttpContext.RequestAborted);
            bytes = ms.ToArray();
            var info = Image.Identify(bytes);
            if (info == null) return BadRequest(new { ok = false, error = "Ảnh trang không hợp lệ (JPEG/PNG, tối đa 4 MB)." });
            if (info.Width > 4000 || info.Height > 4000)
                return BadRequest(new { ok = false, error = "Ảnh trang quá lớn." });
        }
        catch (Exception)
        {
            return BadRequest(new { ok = false, error = "Ảnh trang không hợp lệ (JPEG/PNG, tối đa 4 MB)." });
        }

        var result = await _suggest.SuggestAsync(bytes, page.ContentType.ToLowerInvariant(), HttpContext.RequestAborted);

        if (pageIndex == 0 &&
            (result.Ok || result.InputTokens != null || !(result.Error ?? "").StartsWith("Chưa cấu hình", StringComparison.Ordinal)))
        {
            await _ui.LogAsync(projectId, redaction.ExpenseId, "redaction_ai_suggest",
                $"{Path.GetFileName(redaction.SourceUrl)} · {Math.Clamp(pageCount, 1, 30)} trang · {result.ModelName ?? "AI"}");
        }

        return Ok(new
        {
            ok = result.Ok,
            error = result.Error,
            regions = result.Regions.Select(r => new { x = r.X, y = r.Y, w = r.W, h = r.H, kind = r.Kind, label = r.Label }),
            model = result.ModelName,
            inputTokens = result.InputTokens,
            outputTokens = result.OutputTokens,
            costUsd = result.EstimatedCostUsd,
        });
    }

    [HttpPost, Route("Projects/Redactions/{rid:int}/NotPublic"), ValidateAntiForgeryToken]
    public async Task<IActionResult> RedactionNotPublic(int rid, string? returnTo)
    {
        var redaction = await _redactions.GetAsync(rid);
        if (redaction?.Expense == null) return NotFound();
        var projectId = redaction.Expense.ProjectId;
        if (!await CanApproveAsync(projectId)) return NoAccess(projectId);
        if (!await _redactions.SetNotPublicAsync(rid)) return NotFound();
        this.Toast("Đã đánh dấu không công khai", null, "neutral");

        if (returnTo == "next")
        {
            var nextId = await NextPendingRedactionIdAsync(projectId, rid);
            if (nextId != null)
            {
                var nextUrl = Url.Action(nameof(RedactionEdit), new { rid = nextId.Value });
                if (nextUrl != null) return Redirect(nextUrl);
            }
        }
        return RedirectToAction(nameof(Redactions), new { id = projectId, filter = "pending" });
    }

    [HttpPost, Route("Projects/Redactions/{rid:int}/Reset"), ValidateAntiForgeryToken]
    public async Task<IActionResult> RedactionReset(int rid)
    {
        var redaction = await _redactions.GetAsync(rid);
        if (redaction?.Expense == null) return NotFound();
        var projectId = redaction.Expense.ProjectId;
        if (!await CanApproveAsync(projectId)) return NoAccess(projectId);
        if (!await _redactions.ResetAsync(rid)) return NotFound();
        this.Toast("Đã chuyển về Chờ che");
        return RedirectToAction(nameof(Redactions), new { id = projectId, filter = "pending" });
    }
}