namespace Wigo.ViewModels;

/// <summary>1w39: ngữ cảnh của người dùng cho trang Hướng dẫn và tour (xuất ra JSON cho wigo-tour.js).</summary>
public class GuidePageVm
{
    /// <summary>Vai trò hệ thống: SuperAdmin, Admin, FinanceLead, Member, Sponsor.</summary>
    public List<string> SystemRoles { get; set; } = new();
    /// <summary>welcome-manager | welcome-member | welcome-sponsor.</summary>
    public string WelcomeTour { get; set; } = "welcome-member";
    public List<GuideProjectVm> Projects { get; set; } = new();
}

public class GuideProjectVm
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    /// <summary>Vai trò hiệu lực ở dự án (owner | approver | viewer | submitter | sponsor | admin).</summary>
    public string Role { get; set; } = string.Empty;
    /// <summary>Giao dịch mẫu để mở trang chi tiết (ưu tiên khoản đang chờ), null khi dự án chưa có giao dịch.</summary>
    public int? ExpenseId { get; set; }
    /// <summary>Giao dịch cần hoàn tiền mẫu, null khi chưa có.</summary>
    public int? RefundExpenseId { get; set; }
    /// <summary>Mã của một link nộp cho người ngoài còn hiệu lực (chỉ với người từ Người duyệt trở lên), null khi chưa có.</summary>
    public string? GuestToken { get; set; }
}
