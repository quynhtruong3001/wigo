using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Wigo.Helpers;
using Wigo.Models;
using Wigo.Services;
using Wigo.Services.Rules;

namespace Wigo.Controllers;

/// <summary>Quản trị danh mục và model mặc định cho luồng đọc chứng từ.</summary>
[Authorize(Roles = "Admin")]
public class OcrLabController : Controller
{
    private readonly IOcrModelCatalog _catalog;
    private readonly UserManager<User> _userManager;
    private readonly ILogger<OcrLabController> _logger;
    private readonly IConfiguration _config;
    private readonly IOcrLabService _lab;

    public OcrLabController(IOcrModelCatalog catalog, UserManager<User> userManager, ILogger<OcrLabController> logger, IConfiguration config, IOcrLabService lab)
    {
        _catalog = catalog;
        _userManager = userManager;
        _logger = logger;
        _config = config;
        _lab = lab;
    }

    private List<OcrLabModelViewModel> Models() => _catalog.GetModels().Select(m =>
    {
        var provider = _catalog.GetProvider(m.ProviderName);
        return new OcrLabModelViewModel(m.Key, m.Name, m.ProviderName, m.ModelId,
            m.InputPricePerMillion, m.OutputPricePerMillion, m.ReasoningEffort,
            m.JsonMode ?? provider?.JsonMode ?? false, provider?.HasKey == true,
            _lab.EstimateCallCost(m), m.InputPricePerMillion != 0 || m.OutputPricePerMillion != 0);
    }).ToList();

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var defaultKey = await _catalog.GetDefaultModelKeyAsync(cancellationToken);
        var models = Models();
        var legacyModelId = OcrModelCatalog.OrDefault(_config["RouterAi:VisionModel"], OcrModelCatalog.DefaultModel);
        return View(new OcrLabIndexViewModel(models, defaultKey,
            models.Any(m => string.Equals(m.Key, defaultKey, StringComparison.OrdinalIgnoreCase)),
            legacyModelId, _catalog.GetLegacyProvider().HasKey, _lab.CostCapUsd));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetDefault(string? modelKey, CancellationToken cancellationToken)
    {
        var userId = _userManager.GetUserId(User);
        if (!await _catalog.SetDefaultModelKeyAsync(modelKey, userId, cancellationToken))
            TempData["Error"] = "Model không có trong danh mục.";
        else
        {
            TempData["Success"] = string.IsNullOrEmpty(modelKey)
                ? "Đã quay về model trong cấu hình (RouterAi:VisionModel)."
                : "Đã cập nhật model OCR mặc định.";
            _logger.LogInformation("Người dùng {UserId} đổi model OCR mặc định thành {ModelKey}", userId, modelKey);
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken, EnableRateLimiting("ocrlab"), RequestSizeLimit(11 * 1024 * 1024)]
    public async Task<IActionResult> QuickTest(IFormFile? image, List<string>? modelKeys, CancellationToken ct)
    {
        var (results, error) = await _lab.QuickTestAsync(image, modelKeys, ct);
        if (error != null) return BadRequest(new { success = false, message = error, results = Array.Empty<object>() });
        return Json(new
        {
            success = true, message = "Đã thử xong.",
            results = results.Select(r => new
            {
                r.ModelKey, modelName = _catalog.GetModels().FirstOrDefault(m => m.Key == r.ModelKey)?.Name ?? r.ModelKey,
                r.IsFallback, r.Message, r.MerchantName, r.TransactionDate, r.TotalAmount, r.InvoiceNumber,
                r.MerchantConfidence, r.DateConfidence, r.AmountConfidence, r.InvoiceConfidence,
                r.Subtotal, r.DiscountAmount, r.DiscountNote, r.Items, r.Adjustments,
                r.ElapsedMs, r.InputTokens, r.OutputTokens, r.EstimatedCostUsd
            })
        });
    }

    [HttpGet]
    public async Task<IActionResult> Samples(CancellationToken ct) => View(new OcrLabSamplesViewModel(
        await _lab.GetSamplesAsync(ct), Models(), await _lab.GetRecentRunsAsync(20, ct), _lab.CostCapUsd));

    [HttpPost, ValidateAntiForgeryToken, RequestSizeLimit(11 * 1024 * 1024)]
    public async Task<IActionResult> AddSample(IFormFile? image, OcrTestSampleInput input, CancellationToken ct)
    {
        if (!ModelState.IsValid) TempData["Error"] = "Dữ liệu mẫu không hợp lệ. Kiểm tra các trường và độ dài.";
        else
        {
            var (_, error) = await _lab.AddSampleAsync(image, input, _userManager.GetUserId(User), ct);
            TempData[error == null ? "Success" : "Error"] = error ?? "Đã thêm mẫu thử.";
        }
        return RedirectToAction(nameof(Samples));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ImportStandardSet(CancellationToken ct)
    {
        var (added, updated, error) = await _lab.ImportStandardSetAsync(_userManager.GetUserId(User), ct);
        if (error != null) TempData["Error"] = error;
        else TempData["Success"] = $"Đã thêm {added} mẫu, cập nhật đáp án {updated} mẫu.";
        return RedirectToAction(nameof(Samples));
    }

    [HttpGet]
    public async Task<IActionResult> EditSample(int id, CancellationToken ct)
    {
        var sample = await _lab.GetSampleAsync(id, ct);
        if (sample == null)
        {
            TempData["Error"] = "Không tìm thấy mẫu.";
            return RedirectToAction(nameof(Samples));
        }
        return View(new OcrLabEditSampleViewModel(sample, OcrSampleFormModel.From(sample)));
    }

    [HttpPost, ValidateAntiForgeryToken, RequestSizeLimit(11 * 1024 * 1024)]
    public async Task<IActionResult> EditSample(int id, IFormFile? image, OcrTestSampleInput input, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Dữ liệu mẫu không hợp lệ. Kiểm tra các trường và độ dài.";
            return RedirectToAction(nameof(EditSample), new { id });
        }
        var (_, error) = await _lab.UpdateSampleAsync(id, image, input, ct);
        if (error != null)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(EditSample), new { id });
        }
        TempData["Success"] = "Đã cập nhật mẫu thử (kết quả các lần chạy cũ giữ nguyên).";
        return RedirectToAction(nameof(Samples));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteSample(int id, CancellationToken ct)
    {
        var deleted = await _lab.DeleteSampleAsync(id, ct);
        TempData[deleted ? "Success" : "Error"] = deleted ? "Đã xóa mẫu và kết quả liên quan." : "Không tìm thấy mẫu.";
        return RedirectToAction(nameof(Samples));
    }

    [HttpGet]
    public async Task<IActionResult> SampleImage(int id, CancellationToken ct)
    {
        var sample = await _lab.GetSampleAsync(id, ct);
        var path = sample == null ? null : _lab.SampleImagePath(sample);
        return this.PrivateFile(path == null ? null : (path, sample!.ContentType));
    }

    [HttpGet]
    public async Task<IActionResult> ConfirmRun(List<string>? modelKeys, List<int>? sampleIds, string? mode, CancellationToken ct) =>
        View(await _lab.EstimateRunAsync(modelKeys, sampleIds, mode, ct));

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateRun(List<string>? modelKeys, List<int>? sampleIds, string? mode, CancellationToken ct)
    {
        var (run, error) = await _lab.CreateRunAsync(modelKeys, sampleIds, mode, _userManager.GetUserId(User), ct);
        if (run != null) return RedirectToAction(nameof(Run), new { id = run.Id });
        TempData["Error"] = error;
        return RedirectToAction(nameof(Samples));
    }

    [HttpGet]
    public async Task<IActionResult> Run(int id, CancellationToken ct)
    {
        var detail = await _lab.GetRunAsync(id, ct);
        return detail == null ? NotFound() : View(new OcrLabRunViewModel(detail, _lab.MaxParallel));
    }

    [HttpPost, ValidateAntiForgeryToken, EnableRateLimiting("ocrlab")]
    public async Task<IActionResult> RunStep(int runId, int sampleId, string modelKey, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(modelKey)) return BadRequest(new { success = false, message = "Chọn model hợp lệ.", stop = false, runStatus = (string?)null });
        var outcome = await _lab.RunStepAsync(runId, sampleId, modelKey, ct);
        var code = outcome.Kind switch { StepKind.NotFound => 404, StepKind.BadRequest => 400, StepKind.Conflict => 409, _ => 200 };
        return StatusCode(code, new { success = outcome.Kind == StepKind.Ok, outcome.Message, outcome.Stop, outcome.RunStatus, outcome.Result });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> StopRun(int id, CancellationToken ct)
    {
        var success = await _lab.SetRunStatusAsync(id, "stopped", ct);
        return StatusCode(success ? 200 : 409, new { success, runStatus = success ? "stopped" : null });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RetryApiErrors(int id, CancellationToken ct)
    {
        var (success, error, removed) = await _lab.RetryApiErrorsAsync(id, ct);
        TempData[success ? "Success" : "Error"] = success
            ? $"Đã xóa {removed} bước lỗi gọi API; bấm \"Tiếp tục\" để chạy lại."
            : error;
        return RedirectToAction(nameof(Run), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ResumeRun(int id, CancellationToken ct)
    {
        var success = await _lab.SetRunStatusAsync(id, "running", ct);
        return StatusCode(success ? 200 : 409, new { success, runStatus = success ? "running" : null });
    }
}

/// <summary>Dữ liệu hiển thị danh mục, không chứa khóa API hoặc URL nhà cung cấp.</summary>
public sealed record OcrLabModelViewModel(string Key, string Name, string ProviderName, string ModelId,
    decimal InputPricePerMillion, decimal OutputPricePerMillion, string? ReasoningEffort,
    bool JsonMode, bool ProviderHasKey, decimal EstimatedCallCostUsd, bool HasPrice);

public sealed record OcrLabIndexViewModel(IReadOnlyList<OcrLabModelViewModel> Models,
    string? DefaultModelKey, bool IsDefaultModelValid, string LegacyModelId, bool LegacyProviderHasKey, decimal CostCapUsd);

public sealed record OcrLabSamplesViewModel(IReadOnlyList<OcrTestSample> Samples,
    IReadOnlyList<OcrLabModelViewModel> Models, IReadOnlyList<OcrTestRun> RecentRuns, decimal CostCapUsd);
public sealed record OcrLabRunViewModel(RunDetail Detail, int MaxParallel);

/// <summary>Giá trị điền sẵn cho các trường dùng chung của form thêm và sửa mẫu (<c>_SampleFields</c>).</summary>
public sealed record OcrSampleFormModel(string Label, string Kind, decimal? Amount, decimal? Discount, decimal? Subtotal,
    IReadOnlyList<(string Kind, decimal Amount)> Adjustments, bool NoAdjustments, DateOnly? Date, string? Merchant,
    string? InvoiceNumber, string? Note, IReadOnlyList<OcrScoring.RedactionBox> Redactions, bool NoRedactions)
{
    public static OcrSampleFormModel Empty { get; } = new("", OcrTestSample.Kinds[0], null, null, null, [], false, null, null, null, null, [], false);

    public static OcrSampleFormModel From(OcrTestSample s)
    {
        var adjustments = OcrScoring.ParseExpectedAdjustments(s.ExpectedAdjustmentsJson);
        var redactions = OcrScoring.ParseExpectedRedactions(s.ExpectedRedactionsJson);
        return new(s.Label, s.Kind, s.ExpectedAmount, s.ExpectedDiscount, s.ExpectedSubtotal,
            adjustments ?? [], adjustments is { Count: 0 }, s.ExpectedDate, s.ExpectedMerchant, s.ExpectedInvoiceNumber, s.Note,
            redactions ?? [], redactions is { Count: 0 });
    }
}

public sealed record OcrLabEditSampleViewModel(OcrTestSample Sample, OcrSampleFormModel Form);
