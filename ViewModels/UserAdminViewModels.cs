namespace Wigo.ViewModels;

/// <summary>Vai trò hệ thống mà trang "Người dùng" quản lý. SuperAdmin luôn kèm Admin.</summary>
public static class SystemRoles
{
    public const string FinanceLead = "FinanceLead";
    public const string Member = "Member";
    public const string Sponsor = "Sponsor";
    public const string Admin = "Admin";
    public const string SuperAdmin = "SuperAdmin";

    /// <summary>Vai trò người dùng được tự chọn khi đăng ký công khai (allow-list).</summary>
    public static readonly string[] PublicRegistration = [FinanceLead, Member, Sponsor];

    /// <summary>Tất cả vai trò quản lý được trên trang Người dùng (thứ tự hiển thị).</summary>
    public static readonly string[] Manageable = [FinanceLead, Member, Sponsor, Admin, SuperAdmin];

    public static string Label(string? role) => role switch
    {
        FinanceLead => "Trưởng tài chính",
        Member => "Thành viên",
        Sponsor => "Nhà tài trợ",
        Admin => "Quản trị viên",
        SuperAdmin => "Siêu quản trị",
        _ => role ?? "—",
    };

    /// <summary>Vai trò quản lý: đăng nhập bằng email + mật khẩu, không dùng đăng nhập bằng số điện thoại.</summary>
    public static bool IsManager(IEnumerable<string> roles) => roles.Any(r => r is FinanceLead or Admin or SuperAdmin);
}

public class UserAdminRow
{
    public string Id { get; set; } = string.Empty;
    public string? FullName { get; set; }
    public string? Email { get; set; }
    public string? PhoneNumber { get; set; }
    public List<string> Roles { get; set; } = new();
    public bool IsLocked { get; set; }
    public bool MustChangePassword { get; set; }
    public bool HasPassword { get; set; } = true;
    public bool HasEmail { get; set; } = true;
    public bool IsSelf { get; set; }
    /// <summary>Người đang xem được phép thao tác lên tài khoản này (khóa, mật khẩu tạm, đổi vai trò).</summary>
    public bool CanManage { get; set; }
    /// <summary>Vai trò hệ thống hiện tại (một giá trị: cao nhất trong các vai trò).</summary>
    public string CurrentRole { get; set; } = string.Empty;
    public string RolesLabel => string.Join(", ", Roles.Select(SystemRoles.Label));
}

public class UserAdminLogRow
{
    public DateTime At { get; set; }
    public string Actor { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public string Detail { get; set; } = string.Empty;
}

public class UserAdminPageVm
{
    public string? Q { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 25;
    public int Total { get; set; }
    public int TotalPages => Math.Max(1, (int)Math.Ceiling(Total / (double)PageSize));
    public bool ViewerIsSuperAdmin { get; set; }
    /// <summary>Vai trò người xem được phép gán / tạo.</summary>
    public List<string> AssignableRoles { get; set; } = new();
    public List<UserAdminRow> Users { get; set; } = new();
    public List<UserAdminLogRow> Logs { get; set; } = new();
}

public class UserCreateInput
{
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Role { get; set; } = SystemRoles.FinanceLead;
    public string Password { get; set; } = string.Empty;
}
