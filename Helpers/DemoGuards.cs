using System.Net;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Wigo.Services.Demo;

namespace Wigo.Helpers;

/// <summary>Phản hồi lỗi của giới hạn tài khoản demo: JSON cho fetch / AJAX, trang HTML ngắn cho điều hướng trình duyệt.</summary>
public static class DemoResponses
{
    private static bool WantsHtml(HttpRequest request) =>
        request.Headers.Accept.ToString().Contains("text/html", StringComparison.OrdinalIgnoreCase)
        && !string.Equals(request.Headers["X-Requested-With"], "XMLHttpRequest", StringComparison.OrdinalIgnoreCase);

    public static async Task WriteAsync(HttpContext context, int status, string message)
    {
        context.Response.StatusCode = status;
        if (!WantsHtml(context.Request))
        {
            await context.Response.WriteAsJsonAsync(new { success = false, message });
            return;
        }
        context.Response.ContentType = "text/html; charset=utf-8";
        var title = status == StatusCodes.Status429TooManyRequests ? "Đã vượt giới hạn của tài khoản demo" : "Tài khoản demo không được thực hiện thao tác này";
        await context.Response.WriteAsync(
            "<!DOCTYPE html><html lang=\"vi\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">" +
            $"<title>{WebUtility.HtmlEncode(title)}</title></head>" +
            "<body style=\"font-family:system-ui,sans-serif;max-width:560px;margin:15vh auto;padding:0 20px;color:#2a1a4a\">" +
            $"<h1 style=\"font-size:22px\">{WebUtility.HtmlEncode(title)}</h1><p style=\"line-height:1.6\">{WebUtility.HtmlEncode(message)}</p>" +
            "<p><a href=\"javascript:history.back()\">Quay lại</a> · <a href=\"/\">Trang chủ</a></p></body></html>");
    }
}

/// <summary>Đổi <see cref="DemoLimitExceededException"/> (ném từ <see cref="IDemoLimitService"/>) thành HTTP 429 kèm thông báo tiếng Việt.</summary>
public class DemoLimitMiddleware
{
    private readonly RequestDelegate _next;

    public DemoLimitMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context)
    {
        try { await _next(context); }
        catch (DemoLimitExceededException ex) when (!context.Response.HasStarted)
        {
            context.Response.Clear();
            await DemoResponses.WriteAsync(context, StatusCodes.Status429TooManyRequests, ex.Message);
        }
    }
}

/// <summary>
/// Chặn tài khoản demo ở server (không chỉ ẩn nút): đổi mật khẩu / email / SĐT, tạo / xóa dự án, tạo link mời / link nộp, trang Người dùng.
/// Trả HTTP 403 kèm lý do tiếng Việt. Tài khoản thường không bị ảnh hưởng.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public class DenyDemoAttribute : ActionFilterAttribute
{
    private readonly string _message;

    public DenyDemoAttribute(string message = DemoUser.CannotChangeCredentials) => _message = message;

    public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (DemoUser.Is(context.HttpContext.User))
        {
            await DemoResponses.WriteAsync(context.HttpContext, StatusCodes.Status403Forbidden, _message);
            context.Result = new EmptyResult();
            return;
        }
        await next();
    }
}

/// <summary>
/// Bộ lọc toàn cục: mỗi request tải file lên của tài khoản demo tính vào giới hạn file / dung lượng trong ngày.
/// Bỏ qua các endpoint chỉ đọc ảnh để lấy kết quả (OCR, đọc mã QR): OCR tính ở giới hạn AI. File tải lên khi lưu nháp (SaveDraft) CÓ tính vào giới hạn file / MB.
/// </summary>
public class DemoUploadFilter : IAsyncActionFilter
{
    private static readonly HashSet<string> Skipped = new(StringComparer.OrdinalIgnoreCase) { "ExtractOcr", "ExtractOcrBatch", "ReadRefundQr", "RedactionSuggest" };
    private readonly IDemoLimitService _limits;

    public DemoUploadFilter(IDemoLimitService limits) => _limits = limits;

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var http = context.HttpContext;
        if (DemoUser.Is(http.User) && HttpMethods.IsPost(http.Request.Method) && http.Request.HasFormContentType
            && !Skipped.Contains(context.RouteData.Values["action"]?.ToString() ?? ""))
        {
            var files = http.Request.Form.Files.Where(f => f.Length > 0).ToList();
            if (files.Count > 0) await _limits.RequireAsync(DemoMetric.File, files.Count, files.Sum(f => f.Length));
        }
        await next();
    }
}
