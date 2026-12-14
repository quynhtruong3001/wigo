using Microsoft.AspNetCore.Mvc;
using Wigo.Services;

namespace Wigo.ViewComponents;

/// <summary>Notification bell (Views/Shared/Components/Notifications/Default.cshtml).</summary>
public class NotificationsViewComponent : ViewComponent
{
    private readonly IWigoUiService _ui;
    private readonly IProjectAccessService _access;

    public NotificationsViewComponent(IWigoUiService ui, IProjectAccessService access)
    {
        _ui = ui;
        _access = access;
    }

    public async Task<IViewComponentResult> InvokeAsync()
    {
        if (User.Identity?.IsAuthenticated != true) return Content(string.Empty);
        var visible = await _access.VisibleProjectIdsAsync(HttpContext.User);
        return View(await _ui.GetNotificationsAsync(visible));
    }
}
