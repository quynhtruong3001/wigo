using Microsoft.EntityFrameworkCore;
using Wigo.Data;
using Wigo.Models;

namespace Wigo.Services;

/// <summary>Danh mục model OCR và lựa chọn mặc định do quản trị lưu trong cơ sở dữ liệu.</summary>
public class OcrModelCatalog : IOcrModelCatalog
{
    public const string DefaultOcrModelKey = "Ocr:DefaultModel";
    internal const string DefaultBaseUrl = "https://generativelanguage.googleapis.com/v1beta/openai";
    internal const string DefaultModel = "gemini-3.8-flash";

    private readonly OcrCatalogSettings _settingsSource;
    private readonly WigoDbContext _context;
    private readonly ILogger<OcrModelCatalog> _logger;
    // Các file trong batch dùng chung DbContext; không truy vấn EF đồng thời.
    private readonly SemaphoreSlim _dbGate = new(1, 1);

    public OcrModelCatalog(OcrCatalogSettings settings, WigoDbContext context, ILogger<OcrModelCatalog> logger)
    {
        _settingsSource = settings;
        _context = context;
        _logger = logger;
    }

    private OcrCatalogSettings.Snapshot Settings => _settingsSource.Current;

    public IReadOnlyList<OcrModelOption> GetModels() => Settings.Models;
    public AiProviderSettings? GetProvider(string name) => Settings.Providers.GetValueOrDefault(name);
    public AiProviderSettings GetLegacyProvider() => Settings.Legacy;

    public async Task<string?> GetDefaultModelKeyAsync(CancellationToken ct = default)
    {
        await _dbGate.WaitAsync(ct);
        try
        {
            return await _context.AppSettings.AsNoTracking().Where(s => s.Key == DefaultOcrModelKey)
                .Select(s => s.Value).SingleOrDefaultAsync(ct);
        }
        finally { _dbGate.Release(); }
    }

    public async Task<bool> SetDefaultModelKeyAsync(string? modelKey, string? userId, CancellationToken ct = default)
    {
        var model = string.IsNullOrEmpty(modelKey) ? null : FindModel(modelKey);
        if (!string.IsNullOrEmpty(modelKey) && model == null) return false;

        await _dbGate.WaitAsync(ct);
        try
        {
            var setting = await _context.AppSettings.SingleOrDefaultAsync(s => s.Key == DefaultOcrModelKey, ct);
            if (model == null)
            {
                if (setting != null) _context.AppSettings.Remove(setting);
            }
            else
            {
                if (setting == null)
                {
                    setting = new AppSetting { Key = DefaultOcrModelKey };
                    _context.AppSettings.Add(setting);
                }
                setting.Value = model.Key;
                setting.UpdatedAt = DateTime.UtcNow;
                setting.UpdatedByUserId = userId;
            }
            await _context.SaveChangesAsync(ct);
            return true;
        }
        finally { _dbGate.Release(); }
    }

    public async Task<ResolvedOcrModel?> ResolveAsync(string? modelKey, CancellationToken ct = default)
    {
        if (!string.IsNullOrEmpty(modelKey))
            return FindModel(modelKey) is { } explicitModel ? Resolve(explicitModel) : null;

        var defaultKey = await GetDefaultModelKeyAsync(ct);
        if (!string.IsNullOrEmpty(defaultKey))
        {
            if (FindModel(defaultKey) is { } model) return Resolve(model);
            _logger.LogWarning("Model OCR mặc định {ModelKey} không còn trong danh mục; dùng cấu hình cũ", defaultKey);
        }
        var settings = Settings;
        return new ResolvedOcrModel(null, settings.LegacyModelId, settings.LegacyModelId, settings.Legacy,
            settings.Legacy.JsonMode, null, 0, 0);
    }

    private OcrModelOption? FindModel(string key) => GetModels().FirstOrDefault(m =>
        string.Equals(m.Key, key, StringComparison.OrdinalIgnoreCase));

    private ResolvedOcrModel Resolve(OcrModelOption model)
    {
        var provider = Settings.Providers[model.ProviderName];
        return new ResolvedOcrModel(model.Key, model.Name, model.ModelId, provider,
            model.JsonMode ?? provider.JsonMode, model.ReasoningEffort, model.InputPricePerMillion, model.OutputPricePerMillion, model.PdfInput);
    }

    internal static string OrDefault(string? value, string fallback) =>
        string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();

    internal static string NormalizeApiKey(string? rawKey)
    {
        if (string.IsNullOrWhiteSpace(rawKey)) return string.Empty;
        var cleaned = rawKey.Trim().Trim('"', '\'');
        if (cleaned.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            cleaned = cleaned["Bearer ".Length..].Trim();
        return cleaned;
    }
}
