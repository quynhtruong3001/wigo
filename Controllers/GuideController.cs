using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Wigo.Services;

namespace Wigo.Controllers;

/// <summary>
/// 1w39: trang "Hướng dẫn" (danh sách tour theo vai trò) và cờ "đã xem tour chào mừng".
/// Mọi tài khoản đã đăng nhập đều vào được; tour nào chạy được hay không do wigo-tour.js quyết định theo ngữ cảnh người dùng,
/// còn mỗi trang mà tour mở vẫn tự kiểm quyền như bình thường.
/// </summary>
[Authorize]
public class GuideController : Controller
{
    private readonly IGuideService _guide;

    public GuideController(IGuideService guide) => _guide = guide;

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        return View(await _guide.BuildAsync(User));
    }

    /// <summary>Ngữ cảnh người dùng (JSON) để wigo-tour.js chọn dự án và id mẫu khi tour bắt đầu ở trang khác (ví dụ tự mở ở lần đăng nhập đầu).</summary>
    [HttpGet]
    public async Task<IActionResult> Context() => Json(await _guide.BuildAsync(User));

    /// <summary>Đánh dấu đã xem (hoặc bỏ qua) tour chào mừng. Gọi bằng fetch kèm token chống giả mạo.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Seen()
    {
        await _guide.MarkSeenAsync(User);
        return Json(new { ok = true });
    }
}
