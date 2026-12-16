using Microsoft.Extensions.Primitives;

namespace Wigo.Services;

/// <summary>
/// Cấu hình danh mục OCR (RouterAi:Providers, RouterAi:OcrModels và cấu hình cũ), singleton.
/// Phân tích một lần và chỉ phân tích lại khi cấu hình được nạp lại, nên cảnh báo "Bỏ qua model OCR" chỉ ghi log một lần.
/// </summary>
public sealed class OcrCatalogSettings
{
    private readonly IConfiguration _config;
    private readonly ILogger<OcrCatalogSettings> _logger;
    private volatile Snapshot _current;

    public sealed record Snapshot(Dictionary<string, AiProviderSettings> Providers,
        IReadOnlyList<OcrModelOption> Models, AiProviderSettings Legacy, string LegacyModelId);

    public OcrCatalogSettings(IConfiguration config, ILogger<OcrCatalogSettings> logger)
    {
        _config = config;
        _logger = logger;
        _current = Read();
        ChangeToken.OnChange(config.GetReloadToken, () => _current = Read());
    }

    public Snapshot Current => _current;

    private Snapshot Read()
    {
        var providers = new Dictionary<string, AiProviderSettings>(StringComparer.OrdinalIgnoreCase);
        foreach (var section in _config.GetSection("RouterAi:Providers").GetChildren())
        {
            var baseUrl = section["BaseUrl"]?.Trim().TrimEnd('/');
            if (string.IsNullOrEmpty(baseUrl)) continue;
            providers[section.Key] = new AiProviderSettings(section.Key, baseUrl,
                OcrModelCatalog.NormalizeApiKey(section["ApiKey"]), section.GetValue("JsonMode", true), PdfInputMode.Parse(section["PdfInput"]),
                DataCollectionMode.Parse(section["DataCollection"]), section.GetValue("Zdr", false));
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
            models.Add(new OcrModelOption(key, OcrModelCatalog.OrDefault(section["Name"], key), providers[provider].Name, modelId!,
                section.GetValue("InputPricePerMillion", 0m), section.GetValue("OutputPricePerMillion", 0m),
                string.IsNullOrWhiteSpace(section["ReasoningEffort"]) ? null : section["ReasoningEffort"]!.Trim(),
                section.GetValue<bool?>("JsonMode"), PdfInputMode.Parse(section["PdfInput"])));
        }

        var legacy = new AiProviderSettings("legacy",
            OcrModelCatalog.OrDefault(_config["RouterAi:BaseUrl"], OcrModelCatalog.DefaultBaseUrl).TrimEnd('/'),
            OcrModelCatalog.NormalizeApiKey(_config["RouterAi:ApiKey"]), _config.GetValue("RouterAi:JsonMode", true), PdfInputMode.Parse(_config["RouterAi:PdfInput"]),
            DataCollectionMode.Parse(_config["RouterAi:DataCollection"]), _config.GetValue("RouterAi:Zdr", false));
        return new Snapshot(providers, models.AsReadOnly(), legacy,
            OcrModelCatalog.OrDefault(_config["RouterAi:VisionModel"], OcrModelCatalog.DefaultModel));
    }
}
