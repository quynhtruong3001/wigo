using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Wigo.Helpers;
using Wigo.Models.Enums;
using Wigo.Services;
using Wigo.ViewModels;

namespace Wigo.Controllers;

[Authorize(Roles = "FinanceLead,Admin")]
public class ReportsController : Controller
{
    private readonly IReportExportService _reportService;
    private readonly IProjectAccessService _access;

    public ReportsController(IReportExportService reportService, IProjectAccessService access)
    {
        _reportService = reportService;
        _access = access;
    }

    /// <summary>Báo cáo luôn thuộc một dự án mà người dùng có quyền; không còn xuất "tất cả dự án" cho người không phải Admin.</summary>
    private async Task<IActionResult?> DenyAsync(int? projectId)
    {
        if (projectId == null)
        {
            if (User.IsInRole("Admin") || User.IsInRole("SuperAdmin")) return null;
            this.Toast("Hãy chọn một dự án", "Mở báo cáo từ trang dự án để xuất đúng dự án bạn có quyền.", "warning");
            return RedirectToAction("Index", "Projects");
        }
        if (WigoRoles.CanView(await _access.RoleAsync(User, projectId.Value))) return null;
        this.Toast("Bạn không có quyền với dự án này", "Liên hệ Trưởng dự án để được cấp quyền.", "warning");
        return RedirectToAction("Index", "Projects");
    }

    [HttpGet]
    public async Task<IActionResult> Index(int? projectId)
    {
        projectId ??= Request.ActiveProjectId();
        if (projectId == null) return RedirectToAction("Index", "Projects");
        if (await DenyAsync(projectId) is { } denied) return denied;
        ViewData["ProjectId"] = projectId.Value;
        return View();
    }

    [HttpGet]
    public async Task<IActionResult> ExportExcel(int? projectId, ExpenseStatus? status, string? type)
    {
        if (await DenyAsync(projectId) is { } denied) return denied;
        var bytes = await _reportService.GenerateExcelReportAsync(projectId, status, type);
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"WIGO_BaoCao_{DateTime.Now:yyyyMMdd}.xlsx");
    }

    [HttpGet]
    public async Task<IActionResult> ExportPdf(int? projectId)
    {
        if (await DenyAsync(projectId) is { } denied) return denied;
        var bytes = await _reportService.GeneratePdfReportAsync(projectId, onlyRecorded: false);
        return File(bytes, "application/pdf", $"WIGO_SaoKe_{DateTime.Now:yyyyMMdd}.pdf");
    }
}
