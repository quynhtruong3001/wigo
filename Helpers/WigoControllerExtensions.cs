using Microsoft.AspNetCore.Mvc;

namespace Wigo.Helpers;

/// <summary>Small helpers shared by the controllers behind the ported WIGO screens.</summary>
public static class WigoControllerExtensions
{
    private const string ActiveProjectCookie = "wigo_project";

    /// <summary>Show a toast on the next page (rendered by Views/Shared/_Toast.cshtml). tone: success | warning | neutral</summary>
    public static void Toast(this Controller controller, string title, string? detail = null, string tone = "success")
    {
        controller.TempData["ToastTitle"] = title;
        controller.TempData["ToastDetail"] = detail;
        controller.TempData["ToastTone"] = tone;
    }

    /// <summary>The project the admin is working in (the React app's activeProject), used by the sidebar links.</summary>
    public static void RememberProject(this Controller controller, int projectId) =>
        controller.Response.Cookies.Append(ActiveProjectCookie, projectId.ToString(), new CookieOptions { HttpOnly = true, IsEssential = true, SameSite = SameSiteMode.Lax, Expires = DateTimeOffset.UtcNow.AddDays(30) });

    private const string TrackingCookie = "wigo_tracks";

    /// <summary>
    /// Remembers the private tracking tokens of what this browser submitted, so "Giao dịch của tôi" works
    /// without an account (the React app's "Không cần tài khoản" flow).
    /// </summary>
    public static void RememberTracking(this Controller controller, string? token)
    {
        if (string.IsNullOrWhiteSpace(token)) return;
        var tokens = controller.Request.TrackedTokens().Where(t => t != token).Prepend(token).Take(50);
        controller.Response.Cookies.Append(TrackingCookie, string.Join('.', tokens), new CookieOptions { HttpOnly = true, IsEssential = true, SameSite = SameSiteMode.Lax, Expires = DateTimeOffset.UtcNow.AddDays(365) });
    }

    public static List<string> TrackedTokens(this HttpRequest request) =>
        (request.Cookies[TrackingCookie] ?? string.Empty).Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(t => t.StartsWith("tk_") && t.Length <= 40).Distinct().ToList();

    public static int? ActiveProjectId(this HttpRequest request) =>
        int.TryParse(request.Cookies[ActiveProjectCookie], out var id) ? id : null;
}
