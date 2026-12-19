using Wigo.Models;
using Wigo.Models.Enums;

namespace Wigo.Services;

/// <summary>Một file chứng từ cần che của dự án, dùng cho hàng chờ che.</summary>
public record RedactionRow(
    int Id,
    int ExpenseId,
    string ExpenseCode,
    string ExpenseTitle,
    decimal Amount,
    bool IsIncome,
    bool ExpenseIsPublic,
    int EvidenceIndex,
    string SourceUrl,
    bool IsPdf,
    RedactionStatus Status,
    int PageCount,
    string? UpdatedByName,
    DateTime? UpdatedAt,
    int RedactedPageCount = 0);

/// <summary>Tình trạng che của một file chứng từ trong một khoản (trang chi tiết khoản).</summary>
public record RedactionFileInfo(int Id, string SourceUrl, RedactionStatus Status, int RedactedPageCount);

/// <summary>
/// Che thông tin chứng từ trước khi lên cổng minh bạch (1w31): đồng bộ hàng chờ, lưu ảnh đã che sạch metadata,
/// ẩn file và chỉ trả ảnh đã che cho cổng. Việc kiểm quyền do controller làm trước khi gọi.
/// </summary>
public interface IRedactionService
{
    /// <summary>Tạo hàng chờ cho mọi chứng từ của khoản đã ghi sổ, đang công khai, có minh chứng; trả số dòng thêm mới.</summary>
    Task<int> SyncProjectAsync(int projectId);

    /// <summary>Danh sách chứng từ cần che của dự án, khoản mới nhất trước.</summary>
    Task<List<RedactionRow>> ListAsync(int projectId);

    /// <summary>Tình trạng che của từng file chứng từ trong một khoản (chỉ đọc, không đồng bộ hàng chờ).</summary>
    Task<List<RedactionFileInfo>> ForExpenseAsync(int expenseId);

    /// <summary>Một bản che kèm khoản của nó (để controller kiểm tra dự án).</summary>
    Task<EvidenceRedaction?> GetAsync(int redactionId);

    /// <summary>Lưu các ảnh đã che (1–30 trang, mỗi file ≤ 8 MB) cho một chứng từ.</summary>
    /// <summary>"Không cần che" hàng loạt (1w35): server tự đọc file gốc (ảnh) rồi chạy cùng luồng <see cref="SaveRedactedAsync"/> (giải mã lại, xóa metadata, lưu JPEG sạch). PDF phải mở từng dòng vì chỉ trình duyệt tách được trang.</summary>
    Task<(bool Ok, string? Error)> MarkNotNeededFromOriginalAsync(int redactionId);
    Task<(bool Ok, string? Error)> SaveRedactedAsync(int redactionId, RedactionStatus status, IReadOnlyList<IFormFile> pages);

    /// <summary>Không công khai file này (xóa ảnh đã che nếu có).</summary>
    Task<bool> SetNotPublicAsync(int redactionId);

    /// <summary>Đưa file về trạng thái chờ che (xóa ảnh đã che nếu có).</summary>
    Task<bool> ResetAsync(int redactionId);

    /// <summary>Ảnh đã che được phép hiển thị trên cổng của một khoản, theo thứ tự file chứng từ.</summary>
    Task<List<EvidenceRedaction>> PublicImagesAsync(int expenseId);

    /// <summary>Số chứng từ đang chờ che của các khoản đã ghi sổ và đang công khai trong dự án.</summary>
    Task<int> PendingCountAsync(int projectId);
    /// <summary>1w32: dự án có thành viên nhà tài trợ đang hoạt động (khi đó mọi khoản đã ghi sổ vào hàng chờ che).</summary>
    Task<bool> HasActiveSponsorAsync(int projectId);
}
