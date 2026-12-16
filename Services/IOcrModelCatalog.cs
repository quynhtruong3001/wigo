namespace Wigo.Services;

public sealed record AiProviderSettings(string Name, string BaseUrl, string ApiKey, bool JsonMode)
{
    public bool HasKey => !string.IsNullOrEmpty(ApiKey) && ApiKey != "YOUR_ROUTER_AI_API_KEY";
}

public sealed record OcrModelOption(string Key, string Name, string ProviderName, string ModelId,
    decimal InputPricePerMillion, decimal OutputPricePerMillion, string? ReasoningEffort, bool? JsonMode);

/// <summary>Model đã chọn cho một lần gọi OCR; ModelKey null nghĩa là dùng RouterAi:VisionModel.</summary>
public sealed record ResolvedOcrModel(string? ModelKey, string DisplayName, string ModelId, AiProviderSettings Provider,
    bool JsonMode, string? ReasoningEffort, decimal InputPricePerMillion, decimal OutputPricePerMillion);

public interface IOcrModelCatalog
{
    IReadOnlyList<OcrModelOption> GetModels();
    AiProviderSettings? GetProvider(string name);
    AiProviderSettings GetLegacyProvider();
    Task<string?> GetDefaultModelKeyAsync(CancellationToken ct = default);
    Task<bool> SetDefaultModelKeyAsync(string? modelKey, string? userId, CancellationToken ct = default);
    Task<ResolvedOcrModel?> ResolveAsync(string? modelKey, CancellationToken ct = default);
}
