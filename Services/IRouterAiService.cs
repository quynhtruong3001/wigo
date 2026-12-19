namespace Wigo.Services;

public record OcrExtractionResult(
    int FileIndex,
    string FileName,
    bool Success,
    bool IsFallback,
    string? MerchantName,
    int MerchantConfidence,
    string? TransactionDate,
    int DateConfidence,
    decimal? TotalAmount,
    int AmountConfidence,
    string? SuggestedDescription,
    int DescriptionConfidence,
    string? SuggestedType,
    bool NeedsReview,
    string? Message,
    // Extra fields used by the "Kiểm tra thông tin" step (MemberReview)
    string? InvoiceNumber = null,
    int InvoiceConfidence = 0,
    string? TransactionTime = null,
    IReadOnlyList<OcrLineItem>? Items = null,
    decimal? Subtotal = null,
    decimal? DiscountAmount = null,
    string? DiscountNote = null,
    string? ModelKey = null,
    string? ModelId = null,
    long ElapsedMs = 0,
    int? InputTokens = null,
    int? OutputTokens = null,
    decimal? EstimatedCostUsd = null,
    string? ErrorKind = null,
    string? TaxCode = null,
    string? InvoiceSymbol = null,
    // 1w29: các dòng điều chỉnh có dấu (voucher, phí, thuế cộng thêm...). null = model/bản cũ không trả; rỗng = hóa đơn không có.
    // Subtotal = tạm tính in trên hóa đơn (thiếu thì tổng thành tiền các món); DiscountAmount/DiscountNote vẫn điền (= −Σ dòng giảm giá) cho code cũ.
    IReadOnlyList<Wigo.Models.InvoiceAdjustment>? Adjustments = null,
    // 1w25: người chuyển / người nhận in trên ảnh chuyển khoản (null với hóa đơn hoặc phản hồi cũ không có trường này).
    string? SenderName = null,
    string? SenderAccount = null,
    string? SenderBank = null,
    string? ReceiverName = null,
    string? ReceiverAccount = null,
    string? ReceiverBank = null
);

/// <summary>Phân loại lỗi OCR: api (gọi dịch vụ thất bại), parse (không đọc được phản hồi), config (thiếu cấu hình / không phải ảnh).</summary>
public static class OcrErrorKind
{
    public const string Api = "api";
    public const string Parse = "parse";
    public const string Config = "config";
}

/// <summary>Một món OCR đọc được. 1w29: giảm giá riêng của món (số dương), % VAT và thành tiền in trên hóa đơn (tùy chọn).</summary>
public record OcrLineItem(string Name, int Quantity, decimal UnitPrice,
    IReadOnlyList<Wigo.Models.InvoiceItemDiscount>? Discounts = null, decimal? VatRate = null, decimal? LineTotal = null);

public interface IRouterAiService
{
    Task<OcrExtractionResult> ExtractReceiptAsync(IFormFile file, int fileIndex = 0, string? modelKey = null, CancellationToken cancellationToken = default);
    Task<List<OcrExtractionResult>> ExtractReceiptBatchAsync(IReadOnlyList<IFormFile> files, string? modelKey = null, CancellationToken cancellationToken = default);
    Task<string> AskWigoAsync(string userMessage, string? imageBase64 = null, int? projectId = null, CancellationToken cancellationToken = default);
}
