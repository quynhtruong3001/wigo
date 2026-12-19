namespace Wigo.Services;

/// <summary>Một vùng nhạy cảm AI gợi ý, tọa độ chuẩn hóa 0..1 theo ảnh trang (gốc trên-trái).</summary>
public record SuggestedRegion(double X, double Y, double W, double H, string Kind, string Label);

/// <summary>Kết quả gợi ý cho một trang. Ok=false thì Error là thông báo tiếng Việt cho người dùng.</summary>
public record RedactionSuggestResult(bool Ok, string? Error, List<SuggestedRegion> Regions,
    string? ModelName, int? InputTokens, int? OutputTokens, decimal? EstimatedCostUsd);

public interface IRedactionSuggestService
{
    /// <summary>Model mặc định có khóa AI để gợi ý không; trả tên hiển thị của model (null nếu không dùng được).</summary>
    Task<(bool Available, string? ModelName)> AvailabilityAsync(CancellationToken ct = default);

    /// <summary>Gửi ảnh một trang (JPEG/PNG) cho model mặc định, trả các vùng cần che.</summary>
    Task<RedactionSuggestResult> SuggestAsync(byte[] image, string contentType, CancellationToken ct = default);
}
