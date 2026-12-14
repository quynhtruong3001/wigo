using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Wigo.Services;

namespace Wigo.Controllers;

/// <summary>Bell in the dashboard header: rule-based alerts sent to the project's leads.</summary>
[Authorize(Roles = "FinanceLead,Admin")]
public class NotificationsController : Controller
{
    private readonly IWigoUiService _ui;
    private readonly IProjectAccessService _access;

    public NotificationsController(IWigoUiService ui, IProjectAccessService access)
    {
        _ui = ui;
        _access = access;
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Read(long? id)
    {
        await _ui.MarkNotificationsReadAsync(await _access.VisibleProjectIdsAsync(User), id);
        return Ok(new { ok = true });
    }
}
