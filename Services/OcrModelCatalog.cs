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

    private readonly IConfiguration _config;
    private readonly WigoDbContext _context;
    private readonly ILogger<OcrModelCatalog> _logger;
    private readonly Lazy<CatalogSettings> _settings;
    // Các file trong batch dùng chung DbContext; không truy vấn EF đồng thời.
    private readonly SemaphoreSlim _dbGate = new(1, 1);

    private sealed record CatalogSettings(Dictionary<string, AiProviderSettings> Providers,
        IReadOnlyList<OcrModelOption> Models, AiProviderSettings Legacy, string LegacyModelId);

    public OcrModelCatalog(IConfiguration config, WigoDbContext context, ILogger<OcrModelCatalog> logger)
    {
        _config = config;
        _context = context;
        _logger = logger;
        _settings = new Lazy<CatalogSettings>(ReadSettings);
    }

    private CatalogSettings ReadSettings()
    {
        var providers = new Dictionary<string, AiProviderSettings>(StringComparer.OrdinalIgnoreCase);
        foreach (var section in _config.GetSection("RouterAi:Providers").GetChildren())
        {
            var baseUrl = section["BaseUrl"]?.Trim().TrimEnd('/');
            if (string.IsNullOrEmpty(baseUrl)) continue;
            providers[section.Key] = new AiProviderSettings(section.Key, baseUrl,
                NormalizeApiKey(section["ApiKey"]), section.GetValue("JsonMode", true));
        }

        var models = new List<OcrModelOption>();
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var section in _config.GetSection("RouterAi:OcrModels").GetChildren())
        {
            var key = section["Key"]?.Trim() ?? "";
            var modelId = section["ModelId"]?.Trim();
            var provider = section["Provider"]?.Trim() ?? "";
            string? reason = string.IsNullOrEmpty(key) ? "thiếu Key"
                : string.IsNullOrEmpty(modelId) ? "thiếu ModelId"
                : !providers.ContainsKey(provider) ? "nhà cung cấp chưa được cấu hình BaseUrl"
                : keys.Contains(key) ? "trùng Key" : null;
            if (reason != null)
            {
                _logger.LogWarning("Bỏ qua model OCR {ModelKey}: {Reason}", key, reason);
                continue;
            }

            keys.Add(key);
            models.Add(new OcrModelOption(key, OrDefault(section["Name"], key), providers[provider].Name, modelId!,
                section.GetValue("InputPricePerMillion", 0m), section.GetValue("OutputPricePerMillion", 0m),
                string.IsNullOrWhiteSpace(section["ReasoningEffort"]) ? null : section["ReasoningEffort"]!.Trim(),
                section.GetValue<bool?>("JsonMode")));
        }

        var legacy = new AiProviderSettings("legacy", OrDefault(_config["RouterAi:BaseUrl"], DefaultBaseUrl).TrimEnd('/'),
            NormalizeApiKey(_config["RouterAi:ApiKey"]), _config.GetValue("RouterAi:JsonMode", true));
        return new CatalogSettings(providers, models.AsReadOnly(), legacy,
            OrDefault(_config["RouterAi:VisionModel"], DefaultModel));
    }

    public IReadOnlyList<OcrModelOption> GetModels() => _settings.Value.Models;
    public AiProviderSettings? GetProvider(string name) => _settings.Value.Providers.GetValueOrDefault(name);
    public AiProviderSettings GetLegacyProvider() => _settings.Value.Legacy;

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
        var settings = _settings.Value;
        return new ResolvedOcrModel(null, settings.LegacyModelId, settings.LegacyModelId, settings.Legacy,
            settings.Legacy.JsonMode, null, 0, 0);
    }

    private OcrModelOption? FindModel(string key) => GetModels().FirstOrDefault(m =>
        string.Equals(m.Key, key, StringComparison.OrdinalIgnoreCase));

    private ResolvedOcrModel Resolve(OcrModelOption model)
    {
        var provider = _settings.Value.Providers[model.ProviderName];
        return new ResolvedOcrModel(model.Key, model.Name, model.ModelId, provider,
            model.JsonMode ?? provider.JsonMode, model.ReasoningEffort, model.InputPricePerMillion, model.OutputPricePerMillion);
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
