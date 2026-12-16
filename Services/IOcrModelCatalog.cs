namespace Wigo.Services;

/// <summary>Cách gửi PDF cho model: <c>file</c> (phần "file" kiểu OpenRouter), <c>image_url</c> (data URL PDF trong phần image_url) hoặc <c>none</c> (không đọc PDF, nhập tay).</summary>
public static class PdfInputMode
{
    public const string File = "file";
    public const string ImageUrl = "image_url";
    public const string None = "none";

    /// <summary>Chuẩn hóa giá trị cấu hình; không hợp lệ hoặc trống thì null (dùng mặc định).</summary>
    public static string? Parse(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "file" => File,
        "image_url" or "imageurl" => ImageUrl,
        "none" => None,
        _ => null,
    };

    /// <summary>Mặc định theo máy chủ: OpenRouter dùng "file", Gemini (googleapis) dùng "image_url", nhà cung cấp khác "none".</summary>
    public static string DefaultFor(string baseUrl) =>
        baseUrl.Contains("openrouter.ai", StringComparison.OrdinalIgnoreCase) ? File
        : baseUrl.Contains("googleapis.com", StringComparison.OrdinalIgnoreCase) ? ImageUrl
        : None;
}

public sealed record AiProviderSettings(string Name, string BaseUrl, string ApiKey, bool JsonMode, string? PdfInput = null)
{
    /// <summary>Cách gửi PDF của nhà cung cấp (cấu hình <c>PdfInput</c>, thiếu thì theo BaseUrl).</summary>
    public string PdfMode => PdfInput ?? PdfInputMode.DefaultFor(BaseUrl);

    public bool HasKey => !string.IsNullOrEmpty(ApiKey) && ApiKey != "YOUR_ROUTER_AI_API_KEY";
}

public sealed record OcrModelOption(string Key, string Name, string ProviderName, string ModelId,
    decimal InputPricePerMillion, decimal OutputPricePerMillion, string? ReasoningEffort, bool? JsonMode, string? PdfInput = null);

/// <summary>Model đã chọn cho một lần gọi OCR; ModelKey null nghĩa là dùng RouterAi:VisionModel.</summary>
public sealed record ResolvedOcrModel(string? ModelKey, string DisplayName, string ModelId, AiProviderSettings Provider,
    bool JsonMode, string? ReasoningEffort, decimal InputPricePerMillion, decimal OutputPricePerMillion, string? PdfInput = null)
{
    /// <summary>Cách gửi PDF cho model này (model ghi đè nhà cung cấp).</summary>
    public string PdfMode => PdfInput ?? Provider.PdfMode;
}

public interface IOcrModelCatalog
{
    IReadOnlyList<OcrModelOption> GetModels();
    AiProviderSettings? GetProvider(string name);
    AiProviderSettings GetLegacyProvider();
    Task<string?> GetDefaultModelKeyAsync(CancellationToken ct = default);
    Task<bool> SetDefaultModelKeyAsync(string? modelKey, string? userId, CancellationToken ct = default);
    Task<ResolvedOcrModel?> ResolveAsync(string? modelKey, CancellationToken ct = default);
}
