using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Wigo.Models.Enums;
using Wigo.Services;

namespace Wigo.Controllers;

[Authorize(Roles = "FinanceLead,Admin")]
public class ReportsController : Controller
{
    private readonly IReportExportService _reportService;

    public ReportsController(IReportExportService reportService)
    {
        _reportService = reportService;
    }

    [HttpGet]
    public IActionResult Index(int? projectId)
    {
        ViewData["ProjectId"] = projectId ?? 1;
        return View();
    }

    [HttpGet]
    public async Task<IActionResult> ExportExcel(int? projectId, ExpenseStatus? status, string? type)
    {
        var bytes = await _reportService.GenerateExcelReportAsync(projectId, status, type);
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"WIGO_BaoCao_{DateTime.Now:yyyyMMdd}.xlsx");
    }

    [HttpGet]
    public async Task<IActionResult> ExportPdf(int? projectId)
    {
        var bytes = await _reportService.GeneratePdfReportAsync(projectId, onlyRecorded: false);
        return File(bytes, "application/pdf", $"WIGO_SaoKe_{DateTime.Now:yyyyMMdd}.pdf");
    }
}