using Wigo.Helpers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Wigo.Models.Enums;
using Wigo.Services;
using Wigo.ViewModels;

namespace Wigo.Controllers;

/// <summary>Tracking links sent to members after they submit (wigo.vn/track/{token}).</summary>
[AllowAnonymous]
public class PublicController : Controller
{
    private readonly IWigoUiService _ui;
    private readonly IRedactionService _redactions;

    public PublicController(IWigoUiService ui, IRedactionService redactions)
    {
        _ui = ui;
        _redactions = redactions;
    }

    [HttpGet]
    [Route("Public/Portal")]
    [Route("track/{token}")]
    public async Task<IActionResult> Portal(string? token)
    {
        if (string.IsNullOrWhiteSpace(token)) return RedirectToAction(nameof(Track));
        var expense = await _ui.GetExpenseByTokenAsync(token.Trim());
        if (expense == null)
            return View("Track", new TrackingPortalViewModel { Token = token, ErrorMessage = "Mã theo dõi không hợp lệ hoặc đã hết hạn." });
        this.RememberTracking(expense.TrackingToken);
        var vm = await _ui.GetExpenseAsync(expense.Id);
        // 1w1 đợt E: người ngoài theo dõi giao dịch của mình; số tài khoản bị che (full = false), không có số điện thoại.
        if (vm != null && vm.Expense.IsGuest) ViewData["Refund"] = await _ui.GetRefundAsync(expense.Id, false);
        // 1w31 đợt 2: chỉ trả ảnh chứng từ đã che khi dự án công khai, giao dịch đã ghi sổ và đang công khai.
        ViewData["PublicEvidence"] = vm != null && vm.Project.PublicEnabled && vm.Expense.IsPublic && vm.Expense.Status == ExpenseStatus.Recorded
            ? await PortalEvidence.BuildAsync(_redactions, Url, vm.Project.PublicToken ?? string.Empty, vm)
            : new List<PublicEvidenceItem>();
        ViewData["Token"] = vm != null && vm.Project.PublicEnabled ? vm.Project.PublicToken : null;
        Response.Headers.CacheControl = "private, no-store";
        return View("~/Views/Portal/Expense.cshtml", vm);
    }

    [HttpGet]
    public IActionResult Track() => View(new TrackingPortalViewModel());

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Track(TrackingPortalViewModel model)
    {
        if (string.IsNullOrWhiteSpace(model.Token)) return View(model);
        return RedirectToAction(nameof(Portal), new { token = model.Token });
    }
}
