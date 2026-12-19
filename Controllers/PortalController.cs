using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Wigo.Helpers;
using Wigo.Models.Enums;
using Wigo.Services;
using Wigo.Services.Rules;
using Wigo.ViewModels;

namespace Wigo.Controllers;

/// <summary>Public screens of the tranbaoanh app: PublicPortal, PublicOrganization, PublicExpense, PublicOffline.</summary>
[AllowAnonymous]
public class PortalController : Controller
{
    private readonly IWigoUiService _ui;
    private readonly IReportExportService _reportService;
    private readonly IRedactionService _redactions;
    private readonly IProjectAccessService _access;
    private readonly ISponsorService _sponsors;

    public PortalController(IWigoUiService ui, IReportExportService reportService, IRedactionService redactions, IProjectAccessService access, ISponsorService sponsors)
    {
        _sponsors = sponsors;
        _ui = ui;
        _reportService = reportService;
        _redactions = redactions;
        _access = access;
    }

    [HttpGet]
    [Route("Portal")]
    public IActionResult Index(string? token)
    {
        if (!string.IsNullOrWhiteSpace(token))
            return RedirectToAction("Portal", "Public", new { token });
        return RedirectToAction(nameof(Organization));
    }

    /// <summary>
    /// Nạp dữ liệu dự án theo mã công khai và lọc khoản công khai (1w31 đợt 2): chỉ khoản đã ghi sổ và IsPublic
    /// được giữ lại trong <see cref="WigoProjectPageVm.Expenses"/>; các khoản đã ghi sổ nhưng ẩn được đếm/tổng ở
    /// HiddenCount / HiddenSpent / HiddenReceived.
    /// </summary>
    private async Task<(WigoProjectPageVm? Vm, IActionResult? Fail)> LoadAsync(string token)
    {
        var id = await _ui.ProjectIdByPublicTokenAsync(token);
        if (id == null) return (null, NotFound());
        var vm = await _ui.GetProjectPageAsync(id.Value);
        if (vm == null) return (null, NotFound());
        if (!vm.Project.PublicEnabled)
        {
            if (User.Identity?.IsAuthenticated == true && WigoRoles.CanView(await _access.RoleAsync(User, vm.Project.Id)))
                ViewData["Preview"] = true;
            else
                return (null, View("Offline", vm.Project));
        }
        var recorded = vm.Expenses.Where(e => e.Status == ExpenseStatus.Recorded).ToList();
        var hidden = recorded.Where(e => !e.IsPublic).ToList();
        vm.HiddenCount = hidden.Count;
        vm.HiddenSpent = hidden.Where(e => !e.IsIncome).Sum(e => e.Amount);
        vm.HiddenReceived = hidden.Where(e => e.IsIncome).Sum(e => e.Amount);
        vm.Expenses = recorded.Where(e => e.IsPublic).ToList();
        return (vm, null);
    }

    [HttpGet]
    [Route("p/{token}")]
    public async Task<IActionResult> Project(string token)
    {
        var (vm, fail) = await LoadAsync(token);
        if (fail != null) return fail;
        ViewData["Token"] = token;
        // 1w32: quyền lợi nhà tài trợ chỉ hiện khi mục "benefits" được bật; chỉ lấy các quyền lợi đã đánh dấu công khai.
        ViewData["Benefits"] = vm!.Project.IsSectionShown(PortalSections.Benefits) ? await _sponsors.PublicBenefitsAsync(vm.Project.Id) : new List<PublicBenefitRow>();
        Response.Headers.CacheControl = "private, no-store";
        return View(vm);
    }

    /// <summary>File minh chứng của một quyền lợi công khai (cổng bật + mục "benefits" bật + quyền lợi đánh dấu công khai).</summary>
    [HttpGet]
    [Route("p/{token}/b/{benefitId:int}/{index:int}")]
    public async Task<IActionResult> BenefitFile(string token, int benefitId, int index, [FromServices] IWebHostEnvironment env)
    {
        var (vm, fail) = await LoadAsync(token);
        if (fail != null) return fail;
        if (!vm!.Project.IsSectionShown(PortalSections.Benefits)) return NotFound();
        var url = await _sponsors.PublicBenefitFileAsync(vm.Project.Id, benefitId, index);
        return this.PrivateFile(UploadedFiles.Resolve(env.WebRootPath, url));
    }

    [HttpGet]
    [Route("p/{token}/e/{id:int}")]
    public async Task<IActionResult> Expense(string token, int id)
    {
        var (vm, fail) = await LoadAsync(token);
        if (fail != null) return fail;
        if (vm!.Expenses.All(e => e.Id != id)) return NotFound();
        var detail = await _ui.GetExpenseAsync(id);
        if (detail == null) return NotFound();
        ViewData["PublicEvidence"] = await BuildEvidenceAsync(token, detail);
        ViewData["Token"] = token;
        Response.Headers.CacheControl = "private, no-store";
        return View(detail);
    }

    private Task<List<PublicEvidenceItem>> BuildEvidenceAsync(string token, WigoExpensePageVm detail) =>
        PortalEvidence.BuildAsync(_redactions, Url, token, detail);

    [HttpGet]
    [Route("p/{token}/e/{id:int}/img/{rid:int}/{page:int}")]
    public async Task<IActionResult> EvidenceImage(string token, int id, int rid, int page, [FromServices] IWebHostEnvironment env)
    {
        var (vm, fail) = await LoadAsync(token);
        if (fail != null) return fail;
        if (vm!.Expenses.All(e => e.Id != id)) return NotFound();
        var row = await _redactions.GetAsync(rid);
        if (row == null || row.ExpenseId != id || !row.IsShownOnPortal || page < 0 || page >= row.RedactedUrlList.Count) return NotFound();
        var file = UploadedFiles.Resolve(env.WebRootPath, row.RedactedUrlList[page]);
        if (file == null) return NotFound();
        Response.Headers.CacheControl = "private, max-age=600";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return PhysicalFile(file.Value.Path, "image/jpeg");
    }

    /// <summary>
    /// Chatbot tra cứu của Cổng minh bạch. Chỉ khoản đã ghi sổ và công khai; mọi câu trả lời liệt kê giao dịch và
    /// trỏ về trang giao dịch (ảnh đã che).
    /// </summary>
    [HttpGet]
    [Route("p/{token}/ask")]
    public async Task<IActionResult> Ask(string token, string? q)
    {
        var (vm, fail) = await LoadAsync(token);
        if (fail != null) return NotFound(new { text = "Dự án chưa công khai." });
        if (!vm!.Project.IsSectionShown(PortalSections.Chat)) return NotFound(new { text = "Dự án chưa công khai." });
        var links = new LedgerLinks(
            e => Url.Action(nameof(Expense), new { token, id = e.Id }) ?? $"/p/{token}/e/{e.Id}",
            (e, i) => Url.Action(nameof(Expense), new { token, id = e.Id }) ?? $"/p/{token}/e/{e.Id}");
        var question = (q ?? string.Empty).Trim();
        var answer = LedgerQuery.Ask(question[..Math.Min(question.Length, 300)], vm.Project, vm.Expenses, links, admin: false);
        return Ok(answer);
    }

    [HttpGet]
    [Route("p/{token}/pdf")]
    public async Task<IActionResult> ExportPdf(string token)
    {
        var (vm, fail) = await LoadAsync(token);
        if (fail != null) return fail;
        if (!vm!.Project.IsSectionShown(PortalSections.Pdf)) return NotFound();
        var bytes = await _reportService.GeneratePdfReportAsync(vm.Project.Id, onlyRecorded: true, onlyPublic: true);
        return File(bytes, "application/pdf", $"WIGO_MinhBach_{vm.Project.Id}.pdf");
    }

    [HttpGet]
    [Route("org/{slug?}")]
    [Route("Portal/Org/{slug?}")]
    public async Task<IActionResult> Organization(string slug = "nhomnangam", string? year = null, string? sponsor = null)
    {
        var vm = await _ui.GetPublicOrganizationAsync(year, sponsor);
        vm.Slug = slug;
        return View(vm);
    }
}
