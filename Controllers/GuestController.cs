using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Wigo.Helpers;
using Wigo.Models;
using Wigo.Models.Enums;
using Wigo.Services;
using Wigo.ViewModels;

namespace Wigo.Controllers;

/// <summary>
/// /g/{token}: nộp chứng từ cho NGƯỜI NGOÀI qua link ngắn hạn (1w1 đợt E), không cần tài khoản. Mọi action ở đây đều [AllowAnonymous] và
/// kiểm lại token ở MỖI request (xem trang, nộp, đọc OCR, đọc QR): link phải còn hiệu lực và dự án còn nhận chứng từ.
/// Chỉ lộ tên dự án, nhãn và các hạng mục được phép cho link còn hiệu lực. Số tài khoản và số điện thoại không bao giờ nằm trong URL.
/// </summary>
[AllowAnonymous]
public class GuestController : Controller
{
    private readonly ISubmitLinkService _links;
    private readonly IWigoUiService _ui;
    private readonly ICachedOcrService _ocr;
    private readonly IOcrModelCatalog _ocrCatalog;
    private readonly IDocumentCheckService _docCheck;

    public GuestController(ISubmitLinkService links, IWigoUiService ui, ICachedOcrService ocr, IOcrModelCatalog ocrCatalog, IDocumentCheckService docCheck)
    {
        _links = links; _ui = ui; _ocr = ocr; _ocrCatalog = ocrCatalog; _docCheck = docCheck;
    }

    [HttpGet("g/{token}")]
    public async Task<IActionResult> Index(string token)
    {
        var link = await _links.ResolveAsync(token);
        if (link.State != "active") return View("Closed", link);
        var project = await _ui.GetProjectAsync(link.ProjectId);
        if (project == null) return View("Closed", new WigoGuestLinkVm { Token = token });
        // Hạng mục: chỉ cho chọn trong tập link cho phép (server vẫn kiểm lại khi nộp).
        if (link.AllowedCategories.Count > 0)
            project.Categories = project.Categories.Where(c => link.AllowedCategories.Contains(c.Name, StringComparer.OrdinalIgnoreCase)).ToList();
        ViewData["Guest"] = link;
        ViewData["SubmitProjects"] = new List<WigoSubmitProject>();
        ViewData["MemberName"] = "";
        ViewData["PdfOcr"] = (await _ocrCatalog.ResolveAsync(null, HttpContext.RequestAborted)) is { } m && m.PdfMode != PdfInputMode.None;
        Response.Headers.CacheControl = "private, no-store";
        return View("~/Views/Expenses/Create.cshtml", project);
    }

    [HttpPost("g/{token}")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("guest")]
    [RequestSizeLimit(60_000_000)]
    public async Task<IActionResult> Submit(string token, GuestSubmitInput input)
    {
        var (success, error, expenseId) = await _links.SubmitAsync(token, input);
        if (!success)
        {
            this.Toast("Chưa gửi được giao dịch", error, "warning");
            return RedirectToAction(nameof(Index), new { token });
        }
        var created = await _ui.GetExpenseAsync(expenseId);
        this.RememberTracking(created?.Expense.TrackingToken);
        return RedirectToAction(nameof(Done), new { trackingToken = created?.Expense.TrackingToken });
    }

    /// <summary>Trang thành công: chỉ dùng được với mã theo dõi của giao dịch người ngoài; hiển thị đường dẫn theo dõi.</summary>
    [HttpGet("g/done/{trackingToken}")]
    public async Task<IActionResult> Done(string trackingToken)
    {
        var expense = string.IsNullOrWhiteSpace(trackingToken) ? null : await _ui.GetExpenseByTokenAsync(trackingToken.Trim());
        if (expense == null || !expense.IsGuest) return NotFound();
        Response.Headers.CacheControl = "private, no-store";
        return View(expense);
    }

    /// <summary>OCR cho người ngoài: chỉ với link còn hiệu lực; "ocr" giới hạn theo phút, thêm trần theo (link, IP) mỗi giờ vì mỗi lần đọc tốn tiền AI.</summary>
    [HttpPost("g/{token}/ocr")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("ocr")]
    [RequestSizeLimit(ExpensesController.MaxOcrRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = ExpensesController.MaxOcrRequestBytes)]
    [OcrRequestTooLarge(ExpensesController.MaxOcrRequestBytes)]
    public async Task<IActionResult> ExtractOcrBatch(string token, List<IFormFile>? files)
    {
        var link = await _links.ResolveAsync(token);
        if (link.State != "active") return StatusCode(403, new { success = false, message = "Link không còn hiệu lực." });
        if (files == null || files.Count == 0) return BadRequest(new { success = false, message = "Vui lòng chọn ít nhất một chứng từ." });

        var dropped = Math.Max(0, files.Count - RouterAiService.MaxFilesPerBatch);
        var batch = files.Take(RouterAiService.MaxFilesPerBatch).ToList();
        if (!_links.TryTakeOcr(token, HttpContext.Connection.RemoteIpAddress?.ToString(), batch.Count))
            return StatusCode(429, new { success = false, message = $"Mỗi link chỉ cho đọc tự động tối đa {SubmitLinkService.MaxOcrFilesPerHour} file mỗi giờ. Bạn vẫn nộp được bằng cách nhập tay." });

        var results = new OcrExtractionResult?[batch.Count];
        var okIndexes = new List<int>();
        for (var i = 0; i < batch.Count; i++)
        {
            if (batch[i].Length > ExpensesController.MaxOcrFileBytes)
                results[i] = RouterAiService.Failed(batch[i], i, $"File \"{batch[i].FileName}\" lớn hơn {ExpensesController.MaxOcrFileBytes / 1024 / 1024} MB nên không đọc tự động, vui lòng nhập thủ công.", OcrErrorKind.Config);
            else okIndexes.Add(i);
        }
        if (okIndexes.Count > 0)
        {
            var read = await _ocr.ExtractBatchAsync(okIndexes.Select(i => batch[i]).ToList(), HttpContext.RequestAborted);
            for (var k = 0; k < okIndexes.Count; k++) results[okIndexes[k]] = read[k] with { FileIndex = okIndexes[k] };
        }
        var previews = batch.Select((_, i) => Request.Form.Files.GetFile($"preview_{i}")).ToList();
        var checks = await _docCheck.CheckBatchAsync(batch, previews, HttpContext.RequestAborted);
        return Ok(new { success = true, items = results, dropped, checks = checks.Select(c => c == null ? null : new { kind = c.Kind, pOther = c.POther, pEvidence = c.PEvidence, suspicious = c.Suspicious }) });
    }

    /// <summary>Đọc ảnh mã QR tài khoản ngân hàng (VietQR) để điền sẵn ngân hàng, số tài khoản, tên chủ tài khoản.</summary>
    [HttpPost("g/{token}/qr")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("guest")]
    [RequestSizeLimit(10_000_000)]
    public async Task<IActionResult> ReadQr(string token, IFormFile? file)
    {
        var (ok, message, account) = await _links.ReadQrAsync(token, file, HttpContext.RequestAborted);
        if (account == null) return Ok(new { success = false, message });
        var bank = VietQr.FindBank(account.Bin);
        return Ok(new { success = true, bin = account.Bin, bankKnown = bank != null, bankName = VietQr.BankLabel(account.Bin), accountNumber = account.AccountNumber, accountName = account.AccountName, warning = ok ? message : null });
    }
}
