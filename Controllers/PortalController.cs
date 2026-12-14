using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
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

    public PortalController(IWigoUiService ui, IReportExportService reportService)
    {
        _ui = ui;
        _reportService = reportService;
    }

    [HttpGet]
    [Route("Portal")]
    public async Task<IActionResult> Index(string? token, int? projectId = null)
    {
        if (!string.IsNullOrWhiteSpace(token))
            return RedirectToAction("Portal", "Public", new { token });
        projectId ??= await _ui.DefaultProjectIdAsync();
        return projectId == null ? RedirectToAction(nameof(Organization)) : RedirectToAction(nameof(Project), new { projectId });
    }

    [HttpGet]
    [Route("Portal/{projectId:int}")]
    [Route("p/{projectId:int}")]
    public async Task<IActionResult> Project(int projectId)
    {
        var vm = await _ui.GetProjectPageAsync(projectId);
        if (vm == null) return NotFound();
        if (!vm.Project.PublicEnabled) return View("Offline", vm.Project);
        vm.Expenses = vm.Expenses.Where(e => e.Status == Models.Enums.ExpenseStatus.Recorded).ToList();
        return View(vm);
    }

    [HttpGet]
    [Route("Portal/Expense/{id:int}")]
    public async Task<IActionResult> Expense(int id)
    {
        var vm = await _ui.GetExpenseAsync(id);
        if (vm == null || vm.Expense.Status != Models.Enums.ExpenseStatus.Recorded) return NotFound();
        if (!vm.Project.PublicEnabled) return View("Offline", vm.Project);
        return View(vm);
    }

    /// <summary>
    /// Chatbot tra cứu của Cổng minh bạch. Recorded transactions only; every answer lists the matching
    /// transactions and links to their evidence (served by <see cref="Evidence"/>).
    /// </summary>
    [HttpGet]
    [Route("Portal/{projectId:int}/Ask")]
    public async Task<IActionResult> Ask(int projectId, string? q)
    {
        var vm = await _ui.GetProjectPageAsync(projectId);
        if (vm == null || !vm.Project.PublicEnabled) return NotFound(new { text = "Dự án chưa công khai." });
        var links = new LedgerLinks(
            e => Url.Action(nameof(Expense), new { id = e.Id }) ?? $"/Portal/Expense/{e.Id}",
            (e, i) => Url.Action(nameof(Evidence), new { id = e.Id, index = i }) ?? $"/Portal/Evidence/{e.Id}/{i}");
        var answer = LedgerQuery.Ask((q ?? string.Empty).Trim()[..Math.Min((q ?? string.Empty).Trim().Length, 300)], vm.Project, vm.Expenses, links, admin: false);
        return Ok(answer);
    }

    /// <summary>Evidence file of a recorded transaction of a public project.</summary>
    [HttpGet]
    [Route("Portal/Evidence/{id:int}/{index:int}")]
    public async Task<IActionResult> Evidence(int id, int index, [FromServices] IWebHostEnvironment env)
    {
        var vm = await _ui.GetExpenseAsync(id);
        if (vm == null || vm.Expense.Status != Models.Enums.ExpenseStatus.Recorded || !vm.Project.PublicEnabled) return NotFound();
        var url = vm.Expense.EvidenceUrls.ElementAtOrDefault(index);
        if (string.IsNullOrWhiteSpace(url) || !url.StartsWith("/uploads/", StringComparison.OrdinalIgnoreCase)) return NotFound();
        var root = Path.GetFullPath(Path.Combine(env.WebRootPath, "uploads"));
        var path = Path.GetFullPath(Path.Combine(env.WebRootPath, url.TrimStart('/').Replace('/', Path.DirectorySeparatorChar)));
        if (!path.StartsWith(root, StringComparison.Ordinal) || !System.IO.File.Exists(path)) return NotFound();
        var type = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".pdf" => "application/pdf", ".png" => "image/png", ".webp" => "image/webp", ".gif" => "image/gif", _ => "image/jpeg",
        };
        Response.Headers.CacheControl = "private, max-age=600";
        return PhysicalFile(path, type);
    }

    [HttpGet]
    [Route("Portal/ExportPdf/{projectId:int}")]
    public async Task<IActionResult> ExportPdf(int projectId)
    {
        var bytes = await _reportService.GeneratePdfReportAsync(projectId, onlyRecorded: true);
        return File(bytes, "application/pdf", $"WIGO_MinhBach_DuAn_{projectId}.pdf");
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
