using System.ComponentModel.DataAnnotations;
using Wigo.Models;

namespace Wigo.Services;

public sealed record OcrTestSampleInput
{
    [Required(ErrorMessage = "Nhập nhãn mẫu."), StringLength(100, ErrorMessage = "Nhãn tối đa 100 ký tự.")]
    public string Label { get; init; } = "";
    [Required(ErrorMessage = "Chọn loại chứng từ."), StringLength(20)] public string Kind { get; init; } = "";
    public decimal? ExpectedAmount { get; init; }
    public decimal? ExpectedDiscount { get; init; }
    public decimal? ExpectedSubtotal { get; init; }
    /// <summary>Các dòng điều chỉnh đúng (loại + số tiền có dấu); dòng bỏ trống số tiền bị bỏ qua.</summary>
    public List<OcrAdjustmentInput>? Adjustments { get; init; }
    /// <summary>Tích "Hóa đơn không có điều chỉnh": lưu danh sách rỗng (chấm là không được đọc thừa dòng nào).</summary>
    public bool NoAdjustments { get; init; }
    public DateOnly? ExpectedDate { get; init; }
    [StringLength(200, ErrorMessage = "Nơi mua tối đa 200 ký tự.")] public string? ExpectedMerchant { get; init; }
    [StringLength(100, ErrorMessage = "Số hóa đơn tối đa 100 ký tự.")] public string? ExpectedInvoiceNumber { get; init; }
    [StringLength(500, ErrorMessage = "Ghi chú tối đa 500 ký tự.")] public string? Note { get; init; }
    /// <summary>Các vùng thông tin nhạy cảm đúng (loại + x,y,w,h trong 0..1); dòng bỏ trống cả bốn số bị bỏ qua.</summary>
    public List<OcrRedactionInput>? Redactions { get; init; }
    /// <summary>Tích "Ảnh không có thông tin nhạy cảm": lưu danh sách rỗng.</summary>
    public bool NoRedactions { get; init; }
}

/// <summary>Số nhập dạng chuỗi để tự đọc theo InvariantCulture (chấp nhận dấu phẩy), không phụ thuộc văn hóa máy chủ.</summary>
public sealed record OcrRedactionInput
{
    [StringLength(30)] public string? Kind { get; init; }
    [StringLength(20)] public string? X { get; init; }
    [StringLength(20)] public string? Y { get; init; }
    [StringLength(20)] public string? W { get; init; }
    [StringLength(20)] public string? H { get; init; }
}

public sealed record OcrAdjustmentInput
{
    [StringLength(20)] public string? Kind { get; init; }
    public decimal? Amount { get; init; }
}

public sealed record ModelEstimate(OcrModelOption Model, decimal CallCostUsd, decimal TotalCostUsd);
public sealed record RunEstimate(IReadOnlyList<ModelEstimate> Models, IReadOnlyList<int> SampleIds,
    string Mode, int Calls, decimal TotalEstimateUsd, decimal CostCapUsd, bool ExceedsCap, string? Error);
public sealed record FieldScore(int Correct, int Scored);
/// <summary>Tổng số dòng qua nhiều mẫu: khớp, đáp án, thừa.</summary>
public sealed record LineScore(int Matched, int Expected, int Extra);
/// <summary>
/// Điểm tạm tính, điều chỉnh, món. <c>AdjustmentSamples</c>/<c>ItemSamples</c> = số mẫu đúng hết / số mẫu có đáp án;
/// <c>AdjustmentLines</c>/<c>ItemLines</c> = tổng dòng khớp / dòng đáp án / dòng thừa.
/// </summary>
public sealed record ModelLeaderboard(string ModelKey, string ModelName, bool InCatalog, int Done, int Fallbacks, int ApiErrors,
    FieldScore Amount, FieldScore Date, FieldScore Merchant, FieldScore Invoice, FieldScore Discount,
    double AvgElapsedMs, decimal TotalCostUsd, bool CostMissing,
    FieldScore Subtotal, FieldScore AdjustmentSamples, LineScore AdjustmentLines, FieldScore ItemSamples, LineScore ItemLines);
public sealed record PendingStep(int SampleId, string ModelKey);
public sealed record RunDetail(OcrTestRun Run, IReadOnlyList<OcrTestSample> Samples,
    IReadOnlyList<OcrTestResult> Results, IReadOnlyList<PendingStep> Pending,
    IReadOnlyList<ModelLeaderboard> Leaderboard);
public enum StepKind { Ok, NotFound, BadRequest, Conflict }
public sealed record StepResult(int Id, int SampleId, string ModelKey, string? ModelId, bool IsFallback,
    string? Message, string? Merchant, string? TransactionDate, decimal? Amount, string? InvoiceNumber,
    int AmountConfidence, int DateConfidence, int MerchantConfidence, int InvoiceConfidence,
    bool? AmountCorrect, bool? DateCorrect, bool? MerchantCorrect, bool? InvoiceCorrect,
    long ElapsedMs, int? InputTokens, int? OutputTokens, decimal? CostUsd, string? ErrorKind,
    decimal? Subtotal = null, decimal? DiscountAmount = null, string? DiscountNote = null, bool? DiscountCorrect = null,
    string? AdjustmentsJson = null, bool? SubtotalCorrect = null, int? AdjustmentsMatched = null, int? AdjustmentsExpected = null,
    int? AdjustmentsExtra = null, bool? AdjustmentsCorrect = null, int? ItemsMatched = null, int? ItemsExpected = null,
    int? ItemsExtra = null, bool? ItemsCorrect = null);
public sealed record StepOutcome(StepKind Kind, string? Message = null, bool Stop = false,
    string? RunStatus = null, StepResult? Result = null);

public interface IOcrLabService
{
    decimal CostCapUsd { get; }
    int MaxParallel { get; }
    decimal EstimateCallCost(OcrModelOption m);
    IReadOnlyList<OcrModelOption> UsableModels(IEnumerable<string>? keys, out string? error);
    Task<List<OcrTestSample>> GetSamplesAsync(CancellationToken ct);
    Task<(OcrTestSample? Sample, string? Error)> AddSampleAsync(IFormFile? image, OcrTestSampleInput input, string? userId, CancellationToken ct);
    /// <summary>
    /// Sửa nhãn, loại, đáp án đúng và vùng nhạy cảm của một mẫu; ảnh mới (tùy chọn) thay ảnh cũ. Kết quả các lần chạy cũ là bản chụp nên không đổi.
    /// Lỗi (không thấy mẫu, dữ liệu không hợp lệ) thì trả thông báo tiếng Việt.
    /// </summary>
    Task<(OcrTestSample? Sample, string? Error)> UpdateSampleAsync(int id, IFormFile? image, OcrTestSampleInput input, CancellationToken ct);
    /// <summary>
    /// Nhập bộ mẫu chuẩn từ OcrSamples/standard: mẫu mới được thêm cùng ảnh; mẫu đã có (theo StandardKey) được cập nhật đáp án
    /// từ answers.json và giữ nguyên ảnh (nếu file ảnh đã mất thì chép lại từ bộ mẫu chuẩn). Lỗi thì trả thông báo tiếng Việt (không nhập gì).
    /// </summary>
    Task<(int Added, int Updated, string? Error)> ImportStandardSetAsync(string? userId, CancellationToken ct);
    Task<bool> DeleteSampleAsync(int id, CancellationToken ct);
    Task<OcrTestSample?> GetSampleAsync(int id, CancellationToken ct);
    string? SampleImagePath(OcrTestSample s);
    Task<(List<OcrExtractionResult> Results, string? Error)> QuickTestAsync(IFormFile? image, IEnumerable<string>? modelKeys, CancellationToken ct);
    Task<RunEstimate> EstimateRunAsync(IEnumerable<string>? modelKeys, IEnumerable<int>? sampleIds, string? mode, CancellationToken ct);
    Task<(OcrTestRun? Run, string? Error)> CreateRunAsync(IEnumerable<string>? modelKeys, IEnumerable<int>? sampleIds, string? mode, string? userId, CancellationToken ct);
    Task<StepOutcome> RunStepAsync(int runId, int sampleId, string modelKey, CancellationToken ct);
    Task<bool> SetRunStatusAsync(int runId, string status, CancellationToken ct);
    Task<(bool Success, string? Error, int Removed)> RetryApiErrorsAsync(int runId, CancellationToken ct);
    Task<RunDetail?> GetRunAsync(int runId, CancellationToken ct);
    Task<List<OcrTestRun>> GetRecentRunsAsync(int take, CancellationToken ct);
}
