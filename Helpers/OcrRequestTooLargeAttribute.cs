using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Wigo.Helpers;

/// <summary>
/// Chặn sớm request quét OCR có Content-Length vượt giới hạn và trả JSON thân thiện (HTTP 413) thay vì trang lỗi 413 thô.
/// Chạy trước bộ lọc chống giả mạo (Order thấp) vì bộ lọc đó đọc form và sẽ làm Kestrel ném lỗi 413.
/// Request không khai báo Content-Length (chunked) vẫn bị <c>[RequestSizeLimit]</c> chặn như cũ.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class OcrRequestTooLargeAttribute : Attribute, IAuthorizationFilter, IOrderedFilter
{
    private readonly long _maxBytes;

    public OcrRequestTooLargeAttribute(long maxBytes) => _maxBytes = maxBytes;

    public int Order => int.MinValue;

    public void OnAuthorization(AuthorizationFilterContext context)
    {
        var length = context.HttpContext.Request.ContentLength;
        if (length is null || length <= _maxBytes) return;
        context.Result = new ObjectResult(new
        {
            success = false,
            message = $"Các file chọn nặng khoảng {length.Value / 1024 / 1024} MB, vượt giới hạn {_maxBytes / 1_000_000} MB cho mỗi lần đọc. Hãy chọn ít file hơn hoặc ảnh nhỏ hơn rồi thử lại."
        })
        { StatusCode = StatusCodes.Status413PayloadTooLarge };
    }
}
