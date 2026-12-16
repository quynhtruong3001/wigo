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

/// <summary>Chính sách dữ liệu gửi kèm yêu cầu OpenRouter (<c>provider.data_collection</c>): deny = chỉ nhà cung cấp không lưu/huấn luyện trên dữ liệu.</summary>
public static class DataCollectionMode
{
    public const string Deny = "deny";
    public const string Allow = "allow";

    /// <summary>Chuẩn hóa giá trị cấu hình; không hợp lệ hoặc trống thì null (dùng mặc định).</summary>
    public static string? Parse(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "deny" => Deny,
        "allow" => Allow,
        _ => null,
    };
}

public sealed record AiProviderSettings(string Name, string BaseUrl, string ApiKey, bool JsonMode, string? PdfInput = null,
    string? DataCollection = null, bool Zdr = false)
{
    /// <summary>Máy chủ là OpenRouter (cùng cách nhận diện với <see cref="PdfInputMode.DefaultFor"/>).</summary>
    public bool IsOpenRouter => BaseUrl.Contains("openrouter.ai", StringComparison.OrdinalIgnoreCase);

    /// <summary>Giá trị <c>data_collection</c> thực sự gửi đi: chỉ OpenRouter, mặc định deny; Google và nhà cung cấp khác không gửi (null).</summary>
    public string? EffectiveDataCollection => IsOpenRouter ? DataCollection ?? DataCollectionMode.Deny : null;

    /// <summary>Đối tượng <c>provider</c> thêm vào body chat/completions; null nếu không có gì để gửi.</summary>
    public Dictionary<string, object>? ProviderPreferences()
    {
        if (!IsOpenRouter) return null;
        var prefs = new Dictionary<string, object>();
        if (EffectiveDataCollection is { } dc) prefs["data_collection"] = dc;
        if (Zdr) prefs["zdr"] = true;
        return prefs.Count == 0 ? null : prefs;
    }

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
