using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Wigo.Models;
using Wigo.Services;

namespace Wigo.Controllers;

/// <summary>Quản trị danh mục và model mặc định cho luồng đọc chứng từ.</summary>
[Authorize(Roles = "Admin")]
public class OcrLabController : Controller
{
    private readonly IOcrModelCatalog _catalog;
    private readonly UserManager<User> _userManager;
    private readonly ILogger<OcrLabController> _logger;
    private readonly IConfiguration _config;

    public OcrLabController(IOcrModelCatalog catalog, UserManager<User> userManager, ILogger<OcrLabController> logger, IConfiguration config)
    {
        _catalog = catalog;
        _userManager = userManager;
        _logger = logger;
        _config = config;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var defaultKey = await _catalog.GetDefaultModelKeyAsync(cancellationToken);
        var models = _catalog.GetModels().Select(m =>
        {
            var provider = _catalog.GetProvider(m.ProviderName)!;
            return new OcrLabModelViewModel(m.Key, m.Name, m.ProviderName, m.ModelId,
                m.InputPricePerMillion, m.OutputPricePerMillion, m.ReasoningEffort,
                m.JsonMode ?? provider.JsonMode, provider.HasKey);
        }).ToList();
        var legacyModelId = OcrModelCatalog.OrDefault(_config["RouterAi:VisionModel"], OcrModelCatalog.DefaultModel);
        return View(new OcrLabIndexViewModel(models, defaultKey,
            models.Any(m => string.Equals(m.Key, defaultKey, StringComparison.OrdinalIgnoreCase)),
            legacyModelId, _catalog.GetLegacyProvider().HasKey));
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
}

/// <summary>Dữ liệu hiển thị danh mục, không chứa khóa API hoặc URL nhà cung cấp.</summary>
public sealed record OcrLabModelViewModel(string Key, string Name, string ProviderName, string ModelId,
    decimal InputPricePerMillion, decimal OutputPricePerMillion, string? ReasoningEffort,
    bool JsonMode, bool ProviderHasKey);

public sealed record OcrLabIndexViewModel(IReadOnlyList<OcrLabModelViewModel> Models,
    string? DefaultModelKey, bool IsDefaultModelValid, string LegacyModelId, bool LegacyProviderHasKey);
