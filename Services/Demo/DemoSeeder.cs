using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Wigo.Data;
using Wigo.Helpers;
using Wigo.Models;
using Wigo.Models.Enums;
using Wigo.Services.Rules;
using Wigo.ViewModels;

namespace Wigo.Services.Demo;

/// <summary>Tóm tắt một lần seed demo (in ra khi chạy reset-demo, ghi vào log khi khởi động).</summary>
public class DemoSeedSummary
{
    public int Projects { get; set; }
    public int Expenses { get; set; }
    public int Assets { get; set; }
    public List<(string Email, string Phone, string Role)> Accounts { get; } = new();
    public List<string> Links { get; } = new();
    public bool AccountsSkipped { get; set; }
}

public interface IDemoSeeder
{
    /// <summary>Nạp toàn bộ dữ liệu demo (cộng thêm vào database hiện có; nơi gọi chịu trách nhiệm kiểm tra database trống).</summary>
    Task<DemoSeedSummary> SeedAsync(CancellationToken ct = default);
}

/// <summary>
/// 1w36: nạp bộ dữ liệu demo (4 dự án, ~30 giao dịch có ảnh chứng từ tự vẽ khớp số liệu, thành viên đủ 5 vai trò, link mời / link nộp,
/// hoàn tiền, nhà tài trợ, chứng từ đã che, cổng minh bạch bật). Số liệu chứng từ đọc từ <c>DemoAssets/manifest.json</c>; ngày tháng
/// tính từ ngày mốc của manifest (khớp ngày in trên ảnh), chỉ hạn link tính từ hiện tại. Cờ cảnh báo bất thường lấy từ luật thật (<see cref="IWigoUiService.CheckAndNotifyAsync"/>).
/// Chỉ nên gọi khi database chưa có dự án nào (khởi động với Seed:Demo=true) hoặc ngay sau khi lệnh reset-demo đã xóa sạch.
/// </summary>
public class DemoSeeder : IDemoSeeder
{
    // Mã cổng minh bạch cố định (32 ký tự hex, đúng định dạng PublicTokens.LooksValid) để người dùng nhớ và dán lại được.
    public const string PortalGiangSinh = "c0ffee00c0ffee00c0ffee00c0ffee01";
    public const string PortalDongAm = "c0ffee00c0ffee00c0ffee00c0ffee02";
    public const string PortalSach = "c0ffee00c0ffee00c0ffee00c0ffee03";
    public const string PortalTrungThu = "c0ffee00c0ffee00c0ffee00c0ffee04";
    public const string InviteVolunteer = "demo-moi-tinh-nguyen";
    public const string InviteSponsor = "demo-moi-nha-tai-tro";
    public const string InviteDongAm = "demo-moi-dong-am";
    public const string GuestLinkToken = "demo-nop-ho-tro";

    private const string DemoDomain = "@demo.wigo.vn";
    private const string Vietcombank = "970436";
    private const string ProjectGiangSinh = "giang-sinh", ProjectDongAm = "dong-am", ProjectSach = "sach", ProjectTrungThu = "trung-thu";

    private static readonly JsonSerializerOptions CardJson = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private record CardItem(string Name, int Quantity, decimal UnitPrice, List<InvoiceItemDiscount>? Discounts = null, decimal? VatRate = null, decimal? LineTotal = null);

    private record DemoAccount(string Key, string? Email, string? Phone, string Name, string Role);

    private static readonly DemoAccount[] Accounts =
    [
        new("chu", "chu.du-an" + DemoDomain, null, "Phạm Thu Hà", SystemRoles.FinanceLead),
        new("duyet", "nguoi.duyet" + DemoDomain, null, "Trần Quốc Việt", SystemRoles.FinanceLead),
        new("xem", "nguoi.xem" + DemoDomain, null, "Lê Ngọc Mai", SystemRoles.FinanceLead),
        new("anh", "thanh.vien" + DemoDomain, "0901000001", "Nguyễn Minh Anh", SystemRoles.Member),
        new("vy", null, "0901000002", "Lê Thảo Vy", SystemRoles.Member),
        new("huy", null, "0901000003", "Trần Gia Huy", SystemRoles.Member),
        new("khoa", null, "0901000004", "Đặng Minh Khoa", SystemRoles.Member),
        new("taitro", "tai.tro" + DemoDomain, null, "Đại diện nhà tài trợ", SystemRoles.Sponsor),
    ];

    /// <summary>Một giao dịch cần tạo. Chứng từ tham chiếu theo khóa trong manifest.</summary>
    private class Tx
    {
        public string Project = "";
        public string Title = "";
        public string Submitter = "anh";          // khóa tài khoản demo; "" = người ngoài
        public string[] Invoices = [];
        public string[] Transfers = [];
        public decimal Amount;                    // chỉ dùng khi không có hóa đơn (khoản thu, không chứng từ)
        public bool Income;
        public string Category = "";
        public string Funding = "";
        public ExpenseStatus Status = ExpenseStatus.Pending;
        public int DaysAgo;
        public string Time = "09:00";
        public string? ReviewNote;
        public string Reviewer = "duyet";
        public bool IsPublic = true;
        public bool NeedsRefund;
        public string? NoEvidenceReason;
        public string? TrackingToken;
        public string? Recipient;
        public bool Guest;
        public int Id;                            // điền sau khi lưu
    }

    private readonly WigoDbContext _ctx;
    private readonly UserManager<User> _users;
    private readonly IWigoUiService _ui;
    private readonly IConfiguration _config;
    private readonly IWebHostEnvironment _env;
    private readonly ILogger<DemoSeeder> _log;

    public DemoSeeder(WigoDbContext ctx, UserManager<User> users, IWigoUiService ui, IConfiguration config, IWebHostEnvironment env, ILogger<DemoSeeder> log)
    {
        _ctx = ctx; _users = users; _ui = ui; _config = config; _env = env; _log = log;
    }

    /// <summary>
    /// Ngày mốc của bộ ảnh demo (manifest.Anchor, ngày in trên ảnh hóa đơn là mốc trừ DaysAgo). Mọi ngày giao dịch / hóa đơn / chuyển khoản / hoàn tiền / dự án
    /// tính từ mốc này để ngày trong database = ngày in trên ảnh, bất kể seed vào hôm nào. Chỉ hạn link (ExpiresAt) tính từ hiện tại để link luôn còn hạn.
    /// </summary>
    private static DateTime _anchor;

    private static DateTime LocalDay(int daysAgo, string? time = null)
    {
        var d = (_anchor == default ? WigoUi.NowLocal().Date : _anchor).AddDays(-daysAgo);
        return time != null && TimeSpan.TryParse(time, out var t) ? d + t : d;
    }

    private static DateTime Utc(int daysAgo, string time) => LocalDay(daysAgo, time).AddHours(-7);

    public async Task<DemoSeedSummary> SeedAsync(CancellationToken ct = default)
    {
        var summary = new DemoSeedSummary();
        var manifest = DemoAssets.Load(_env.ContentRootPath)
            ?? throw new InvalidOperationException("Không tìm thấy DemoAssets/manifest.json. Chạy python tools/demo-seed/make_demo_assets.py.");
        _anchor = DateTime.TryParseExact(manifest.Anchor, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var anchorDay)
            ? anchorDay.Date : WigoUi.NowLocal().Date;
        DemoAssets.InstallToUploads(_env.ContentRootPath, _env.WebRootPath);
        summary.Assets = manifest.Assets.Count;

        var accounts = await EnsureAccountsAsync(summary);
        string? Id(string key) => accounts.GetValueOrDefault(key)?.Id;
        string Name(string key) => Accounts.First(a => a.Key == key).Name;
        var lead = await _users.FindByEmailAsync("lead@wigo.vn");

        // ---------------------------------------------------------------- dự án
        var projects = new Dictionary<string, Project>
        {
            [ProjectGiangSinh] = new()
            {
                Name = "Giáng sinh ấm áp 2026", Organization = "Nhóm Nắng Ấm", Description = "Quà học tập và đêm hội Giáng sinh cho 3 điểm trường",
                StartDate = LocalDay(55), EndDate = LocalDay(-10), Budget = 50_000_000m, Status = ProjectStatus.Active, SubmissionsOpen = true,
                PublicEnabled = true, ListedOnOrgPage = true, PublicToken = PortalGiangSinh, Location = "TP.HCM và Lâm Đồng",
                ImpactNote = "120 phần quà học tập · 1 đêm hội · 3 điểm trường thụ hưởng", ImpactItems = "gift|120|Phần quà;users|1|Đêm hội;graduation-cap|3|Điểm trường",
                CreatedDate = Utc(56, "09:00"),
            },
            [ProjectDongAm] = new()
            {
                Name = "Đông ấm vùng cao", Organization = "Nhóm Nắng Ấm", Description = "Áo ấm, chăn và lương thực cho 60 hộ gia đình ở Hà Giang",
                StartDate = LocalDay(100), EndDate = LocalDay(-25), Budget = 72_000_000m, Status = ProjectStatus.Active, SubmissionsOpen = true,
                PublicEnabled = true, ListedOnOrgPage = true, PublicToken = PortalDongAm, PortalHiddenSections = PortalSections.FromShown(PortalSections.All.Select(s => s.Key)),
                Location = "Hà Giang", ImpactNote = "60 hộ gia đình · 100 áo ấm · 60 chăn len", ImpactItems = "home|60|Hộ gia đình;gift|100|Áo ấm;heart|60|Chăn len",
                CreatedDate = Utc(101, "09:00"),
            },
            [ProjectSach] = new()
            {
                Name = "Sách cho em — đợt 3", Organization = "Nhóm Nắng Ấm", Description = "Tủ sách cho thư viện trường tiểu học (đang chuẩn bị)",
                StartDate = LocalDay(-10), EndDate = LocalDay(-60), Budget = 15_000_000m, Status = ProjectStatus.Preparing, SubmissionsOpen = false,
                PublicEnabled = false, PublicToken = PortalSach, CreatedDate = Utc(30, "09:00"),
            },
            [ProjectTrungThu] = new()
            {
                Name = "Trung thu cho em 2026", Organization = "Nhóm Nắng Ấm", Description = "Quà và đêm hội trung thu (đã kết thúc)",
                StartDate = LocalDay(120), EndDate = LocalDay(50), Budget = 45_000_000m, Status = ProjectStatus.Closed, IsArchived = true, ArchivedAt = LocalDay(48),
                SubmissionsOpen = false, PublicEnabled = true, PublicToken = PortalTrungThu, Location = "Đắk Lắk", ImpactNote = "300 phần quà · 1 đêm hội",
                ImpactItems = "gift|300|Phần quà;users|1|Đêm hội", CreatedDate = Utc(125, "09:00"),
            },
        };
        foreach (var p in projects.Values) p.CreatedByUserId = Id("chu");
        _ctx.Projects.AddRange(projects.Values);
        await _ctx.SaveChangesAsync(ct);
        summary.Projects = projects.Count;

        int PID(string key) => projects[key].Id;
        var funding = new Dictionary<(string, string), FundingSource>();
        void Fund(string project, string name, decimal amount) { var f = new FundingSource { ProjectId = PID(project), Name = name, Amount = amount }; funding[(project, name)] = f; _ctx.FundingSources.Add(f); }
        Fund(ProjectGiangSinh, "Quỹ Vì Trẻ Em", 30_000_000m); Fund(ProjectGiangSinh, "Quỹ vận hành", 20_000_000m);
        Fund(ProjectDongAm, "Công ty ABC", 50_000_000m); Fund(ProjectDongAm, "Quỹ Vì Trẻ Em", 22_000_000m);
        Fund(ProjectSach, "Công ty ABC", 15_000_000m);
        Fund(ProjectTrungThu, "Công ty ABC", 25_000_000m); Fund(ProjectTrungThu, "Quỹ Vì Trẻ Em", 20_000_000m);

        void Cat(string project, int order, string name, decimal total, string color) => _ctx.BudgetCategories.Add(new BudgetCategory { ProjectId = PID(project), Name = name, Total = total, Color = color, SortOrder = order });
        Cat(ProjectGiangSinh, 0, "Quà tặng trẻ em", 18_000_000m, "#5f31a8"); Cat(ProjectGiangSinh, 1, "Vận chuyển & hậu cần", 10_000_000m, "#f49e1b");
        Cat(ProjectGiangSinh, 2, "Truyền thông", 7_000_000m, "#8f6bc5"); Cat(ProjectGiangSinh, 3, "Hoạt động & địa điểm", 15_000_000m, "#2f7d68");
        Cat(ProjectDongAm, 0, "Áo ấm & chăn", 35_000_000m, "#5f31a8"); Cat(ProjectDongAm, 1, "Vận chuyển", 12_000_000m, "#f49e1b");
        Cat(ProjectDongAm, 2, "Lương thực", 15_000_000m, "#2f7d68"); Cat(ProjectDongAm, 3, "Truyền thông", 10_000_000m, "#8f6bc5");
        Cat(ProjectSach, 0, "Sách giáo khoa", 12_000_000m, "#5f31a8"); Cat(ProjectSach, 1, "Vận chuyển", 3_000_000m, "#f49e1b");
        Cat(ProjectTrungThu, 0, "Quà tặng trẻ em", 20_000_000m, "#5f31a8"); Cat(ProjectTrungThu, 1, "Hoạt động & địa điểm", 15_000_000m, "#2f7d68");
        Cat(ProjectTrungThu, 2, "Vận chuyển & hậu cần", 10_000_000m, "#f49e1b");
        await _ctx.SaveChangesAsync(ct);

        // ---------------------------------------------------------------- thành viên dự án (5 vai trò + một người bị vô hiệu hóa)
        var members = new Dictionary<(string, string), ProjectMember>();
        ProjectMember Member(string project, string accountKey, string role, bool disabled = false)
        {
            var acc = Accounts.First(a => a.Key == accountKey);
            var user = accounts.GetValueOrDefault(accountKey);
            var m = new ProjectMember
            {
                ProjectId = PID(project), UserId = user?.Id, Email = acc.Email?.ToLowerInvariant(), DisplayName = acc.Name, Role = role,
                CreatedAt = Utc(60, "09:30"), AddedBy = Name("chu"),
            };
            if (disabled)
            {
                m.Status = ProjectMember.StatusDisabled; m.DisabledReason = "left"; m.DisabledAt = Utc(5, "10:00"); m.DisabledByName = Name("chu");
                m.DisabledNote = "Đã rời nhóm từ giữa tháng; giao dịch còn chờ duyệt của bạn này được giữ lại.";
            }
            members[(project, accountKey)] = m;
            _ctx.ProjectMembers.Add(m);
            return m;
        }
        if (accounts.Count > 0)
        {
            foreach (var p in new[] { ProjectGiangSinh, ProjectDongAm, ProjectSach, ProjectTrungThu }) Member(p, "chu", WigoRoles.Owner);
            foreach (var p in new[] { ProjectGiangSinh, ProjectDongAm }) { Member(p, "duyet", WigoRoles.Approver); Member(p, "xem", WigoRoles.Viewer); Member(p, "taitro", WigoRoles.Sponsor); Member(p, "anh", WigoRoles.Submitter); }
            Member(ProjectGiangSinh, "vy", WigoRoles.Submitter);
            Member(ProjectGiangSinh, "huy", WigoRoles.Submitter, disabled: true);
            Member(ProjectTrungThu, "anh", WigoRoles.Submitter); Member(ProjectTrungThu, "vy", WigoRoles.Submitter);
        }
        if (lead != null)
            foreach (var p in projects.Keys)
                _ctx.ProjectMembers.Add(new ProjectMember { ProjectId = PID(p), UserId = lead.Id, Email = lead.Email?.ToLowerInvariant(), DisplayName = lead.FullName, Role = WigoRoles.Owner, CreatedAt = Utc(60, "09:30"), AddedBy = Name("chu") });
        await _ctx.SaveChangesAsync(ct);

        // ---------------------------------------------------------------- link mời + yêu cầu tham gia, link nộp cho người ngoài
        var invVolunteer = new ProjectInvite { ProjectId = PID(ProjectGiangSinh), Token = InviteVolunteer, Role = WigoRoles.Submitter, Label = "Link mời tình nguyện viên", CreatedAt = Utc(40, "09:00"), CreatedByName = Name("chu"), UseCount = accounts.ContainsKey("khoa") ? 1 : 0 };
        _ctx.ProjectInvites.AddRange(invVolunteer,
            new ProjectInvite { ProjectId = PID(ProjectGiangSinh), Token = InviteSponsor, Role = WigoRoles.Sponsor, Label = "Link mời nhà tài trợ", ExpiresAt = DateTime.UtcNow.AddDays(30), MaxUses = 3, CreatedAt = Utc(20, "09:00"), CreatedByName = Name("chu") },
            new ProjectInvite { ProjectId = PID(ProjectDongAm), Token = InviteDongAm, Role = WigoRoles.Submitter, Label = "Link mời thành viên Đông ấm", CreatedAt = Utc(60, "09:00"), CreatedByName = Name("chu") });
        var guestLink = new ProjectSubmitLink
        {
            ProjectId = PID(ProjectDongAm), Token = GuestLinkToken, Label = "Hỗ trợ vận chuyển (người dân địa phương)", ExpiresAt = DateTime.UtcNow.AddDays(25),
            MaxSubmissions = 10, MaxPerPhone = 3, MaxAmount = 1_000_000m, UseCount = 1, CreatedAt = Utc(3, "09:00"), CreatedByName = Name("chu"),
        };
        _ctx.ProjectSubmitLinks.Add(guestLink);
        await _ctx.SaveChangesAsync(ct);
        if (accounts.TryGetValue("khoa", out var khoa))
            _ctx.ProjectJoinRequests.Add(new ProjectJoinRequest
            {
                ProjectId = PID(ProjectGiangSinh), UserId = khoa.Id, InviteId = invVolunteer.Id, RequestedRole = WigoRoles.Submitter,
                Message = "Mình là sinh viên tình nguyện, xin được tham gia nộp chứng từ cho chương trình.", CreatedAt = Utc(1, "20:15"),
            });

        // ---------------------------------------------------------------- giao dịch
        var txs = new List<Tx>
        {
            // Giáng sinh ấm áp
            new() { Project = ProjectGiangSinh, Title = "Tập vẽ và bút màu", Invoices = ["nha-sach-fahasa"], Transfers = ["ck-nha-sach"], Category = "Quà tặng trẻ em", Funding = "Quỹ Vì Trẻ Em", DaysAgo = 4, Time = "18:55", TrackingToken = "tk_DEMO0001" },
            new() { Project = ProjectGiangSinh, Title = "Thuê xe chở quà", Invoices = ["xe-minh-tam"], Transfers = ["ck-xe-minh-tam"], Category = "Vận chuyển & hậu cần", Funding = "Quỹ vận hành", Status = ExpenseStatus.Recorded, DaysAgo = 22, Time = "10:20" },
            new() { Project = ProjectGiangSinh, Title = "Thuê xe chở quà (gửi lại)", Submitter = "vy", Invoices = ["xe-minh-tam-chup-lai"], Category = "Vận chuyển & hậu cần", Funding = "Quỹ vận hành", DaysAgo = 2, Time = "09:30", NeedsRefund = false },
            new() { Project = ProjectGiangSinh, Title = "Bánh kem cho đêm hội", Invoices = ["banh-kem-hy-lam-mon"], Transfers = ["ck-banh-kem"], Category = "Quà tặng trẻ em", Funding = "Quỹ Vì Trẻ Em", DaysAgo = 5, Time = "09:15" },
            new() { Project = ProjectGiangSinh, Title = "Thuê loa và âm thanh", Invoices = ["loa-am-thanh-mo"], Category = "Hoạt động & địa điểm", Funding = "Quỹ vận hành", Status = ExpenseStatus.NeedsMore, DaysAgo = 10, Time = "20:34", ReviewNote = "Phần tổng tiền bị mờ. Vui lòng chụp lại ảnh rõ hơn. — Người phụ trách" },
            new() { Project = ProjectGiangSinh, Title = "In poster sự kiện", Invoices = ["in-poster"], Category = "Truyền thông", Funding = "Quỹ vận hành", Status = ExpenseStatus.Recorded, DaysAgo = 14, Time = "14:40", NeedsRefund = true },
            new() { Project = ProjectGiangSinh, Title = "Doanh thu bán áo gây quỹ", Submitter = "vy", Transfers = ["ck-ban-ao"], Amount = 3_600_000m, Income = true, Category = "Bán hàng gây quỹ", Funding = "Quỹ vận hành", Status = ExpenseStatus.Recorded, DaysAgo = 18, Time = "21:40", Recipient = "Quỹ dự án" },
            new() { Project = ProjectGiangSinh, Title = "Đèn lồng và bóng bay trang trí", Submitter = "vy", Invoices = ["shopee-den-long"], Category = "Hoạt động & địa điểm", Funding = "Quỹ vận hành", DaysAgo = 6, Time = "20:05" },
            new() { Project = ProjectGiangSinh, Title = "Liên hoan ban tổ chức", Submitter = "vy", Invoices = ["lien-hoan-sen-vang"], Transfers = ["ck-lien-hoan"], Category = "Hoạt động & địa điểm", Funding = "Quỹ vận hành", Status = ExpenseStatus.Rejected, DaysAgo = 12, Time = "21:50", ReviewNote = "Chi liên hoan không thuộc phạm vi ngân sách dự án." },
            new() { Project = ProjectGiangSinh, Title = "Nhu yếu phẩm và nồi cơm điện tặng điểm trường", Invoices = ["qua-diem-truong-gtgt"], Transfers = ["ck-gtgt"], Category = "Quà tặng trẻ em", Funding = "Quỹ Vì Trẻ Em", Status = ExpenseStatus.Recorded, DaysAgo = 16, Time = "11:35", NeedsRefund = true },
            new() { Project = ProjectGiangSinh, Title = "Nguyên liệu bữa trưa tình nguyện viên", Invoices = ["sieu-thi-coop-smart"], Category = "Hoạt động & địa điểm", Funding = "Quỹ vận hành", Status = ExpenseStatus.Recorded, DaysAgo = 9, Time = "18:45", NeedsRefund = true, IsPublic = false },
            new() { Project = ProjectGiangSinh, Title = "Nước và bánh mì cho tình nguyện viên", Submitter = "vy", Invoices = ["nuoc-banh-viet-tay"], Category = "Hoạt động & địa điểm", Funding = "Quỹ vận hành", DaysAgo = 1, Time = "17:30" },
            new() { Project = ProjectGiangSinh, Title = "Thuê sân khấu và bàn ghế", Invoices = ["san-khau-anh-sang"], Transfers = ["ck-san-khau"], Category = "Hoạt động & địa điểm", Funding = "Quỹ vận hành", DaysAgo = 8, Time = "16:15" },
            new() { Project = ProjectGiangSinh, Title = "Chạy quảng cáo fanpage", Invoices = ["quang-cao-fanpage"], Transfers = ["ck-quang-cao"], Category = "Truyền thông", Funding = "Quỹ vận hành", Status = ExpenseStatus.Recorded, DaysAgo = 20, Time = "14:50" },
            new() { Project = ProjectGiangSinh, Title = "In banner sân khấu và backdrop", Invoices = ["in-banner-san-khau"], Category = "Truyền thông", Funding = "Quỹ vận hành", DaysAgo = 3, Time = "10:50" },
            new() { Project = ProjectGiangSinh, Title = "Gửi xe và phí cầu đường", Amount = 180_000m, Category = "Vận chuyển & hậu cần", Funding = "Quỹ vận hành", DaysAgo = 2, Time = "19:10", NoEvidenceReason = "Bãi gửi xe không xuất vé, đã nhờ bảo vệ xác nhận bằng lời." },
            new() { Project = ProjectGiangSinh, Title = "Dây buộc và băng keo", Submitter = "huy", Amount = 95_000m, Category = "Hoạt động & địa điểm", Funding = "Quỹ vận hành", DaysAgo = 6, Time = "16:00", NoEvidenceReason = "Mua ở chợ, người bán không có hóa đơn." },
            // Đông ấm vùng cao
            new() { Project = ProjectDongAm, Title = "Mua 100 áo khoác ấm trẻ em", Invoices = ["ao-am-tre-em"], Transfers = ["ck-ao-am"], Category = "Áo ấm & chăn", Funding = "Công ty ABC", Status = ExpenseStatus.Recorded, DaysAgo = 35, Time = "10:30" },
            new() { Project = ProjectDongAm, Title = "Mua 60 chăn len", Invoices = ["chan-len"], Transfers = ["ck-chan-len"], Category = "Áo ấm & chăn", Funding = "Công ty ABC", Status = ExpenseStatus.Recorded, DaysAgo = 33, Time = "10:50" },
            new() { Project = ProjectDongAm, Title = "Thuê xe tải Hà Nội - Hà Giang", Invoices = ["xe-tai-hoang-phat"], Transfers = ["ck-xe-tai"], Category = "Vận chuyển", Funding = "Quỹ Vì Trẻ Em", Status = ExpenseStatus.Recorded, DaysAgo = 28, Time = "13:20" },
            new() { Project = ProjectDongAm, Title = "Gạo và mì gói cho 60 hộ", Invoices = ["gao-mi-phu-gia"], Transfers = ["ck-gao-mi"], Category = "Lương thực", Funding = "Công ty ABC", DaysAgo = 3, Time = "15:45" },
            new() { Project = ProjectDongAm, Title = "Cơm trưa đoàn công tác (đặt qua ứng dụng)", Invoices = ["com-ga-hai-nam"], Category = "Lương thực", Funding = "Quỹ Vì Trẻ Em", DaysAgo = 2, Time = "12:30" },
            new() { Project = ProjectDongAm, Title = "Ủng hộ từ buổi gây quỹ trực tuyến", Submitter = "anh", Transfers = ["ck-gay-quy"], Amount = 2_500_000m, Income = true, Category = "Ủng hộ trực tuyến", Funding = "Quỹ Vì Trẻ Em", Status = ExpenseStatus.Recorded, DaysAgo = 20, Time = "20:20", Recipient = "Quỹ dự án" },
            new() { Project = ProjectDongAm, Title = "In banner và tờ rơi", Invoices = ["in-banner-to-roi"], Transfers = ["ck-to-roi"], Category = "Truyền thông", Funding = "Quỹ Vì Trẻ Em", Status = ExpenseStatus.Recorded, DaysAgo = 26, Time = "10:00" },
            new() { Project = ProjectDongAm, Title = "Xe ôm chở hàng lên điểm trường", Submitter = "", Invoices = ["xe-om-anh-tu"], Category = "Vận chuyển", Funding = "Quỹ Vì Trẻ Em", DaysAgo = 1, Time = "18:05", NeedsRefund = true, Guest = true, TrackingToken = "tk_DEMOGUEST0001" },
            // Sách cho em — đợt 3
            new() { Project = ProjectSach, Title = "Đặt cọc đơn sách đợt 3", Submitter = "chu", Invoices = ["nha-sach-phuong-nam"], Transfers = ["ck-dat-coc"], Category = "Sách giáo khoa", Funding = "Công ty ABC", Status = ExpenseStatus.Recorded, DaysAgo = 12, Time = "10:40", Reviewer = "chu" },
            // Trung thu cho em 2026 (đã đóng)
            new() { Project = ProjectTrungThu, Title = "Bánh trung thu", Submitter = "vy", Invoices = ["banh-nha-may"], Transfers = ["ck-banh-nha-may"], Category = "Quà tặng trẻ em", Funding = "Công ty ABC", Status = ExpenseStatus.Recorded, DaysAgo = 62, Time = "11:45", Reviewer = "chu" },
            new() { Project = ProjectTrungThu, Title = "Đèn lồng kéo quân", Submitter = "vy", Invoices = ["den-long-lac-viet"], Category = "Hoạt động & địa điểm", Funding = "Quỹ Vì Trẻ Em", Status = ExpenseStatus.Recorded, DaysAgo = 58, Time = "21:30", Reviewer = "chu" },
            new() { Project = ProjectTrungThu, Title = "Thuê xe 29 chỗ đêm hội", Submitter = "anh", Invoices = ["thue-xe-trung-thu"], Transfers = ["ck-thue-xe-tt"], Category = "Vận chuyển & hậu cần", Funding = "Công ty ABC", Status = ExpenseStatus.Recorded, DaysAgo = 64, Time = "10:15", Reviewer = "chu" },
        };
        // Theo thứ tự thời gian nộp để luật cảnh báo (trùng lặp, vượt ngân sách...) thấy đúng những gì có trước đó.
        txs = txs.OrderByDescending(t => t.DaysAgo).ThenBy(t => t.Time).ToList();

        var expenses = new List<(Tx Tx, Expense E)>();
        foreach (var tx in txs)
        {
            var expense = BuildExpense(tx, manifest, projects[tx.Project], accounts, guestLink);
            _ctx.Expenses.Add(expense);
            await _ctx.SaveChangesAsync(ct);
            tx.Id = expense.Id;
            expenses.Add((tx, expense));
            await _ui.CheckAndNotifyAsync(expense.Id, "submitted");
        }
        summary.Expenses = expenses.Count;

        // ---------------------------------------------------------------- nhật ký, thông báo, mã theo dõi
        var flagged = await _ctx.LeadNotifications.Where(n => n.Kind == "anomaly").ToListAsync(ct);
        var flaggedLogs = await _ctx.AuditLogs.Where(a => a.Action == "flagged").ToListAsync(ct);
        foreach (var (tx, e) in expenses)
        {
            var submittedAt = e.CreatedDate;
            var submitterName = e.SubmitterName ?? "Thành viên";
            _ctx.AuditLogs.Add(new AuditLog
            {
                ProjectId = e.ProjectId, ExpenseId = e.Id, Action = "submitted", ActorName = submitterName, ActorUserId = e.CreatedByUserId, ActorRole = "member", IpAddress = e.SubmitterIp,
                CreatedAt = submittedAt,
                Detail = $"{(tx.Income ? "+" : "−")}{WigoUi.Money(Math.Abs(e.Amount))} · {e.Category} · " + (e.NoEvidence ? $"không có chứng từ ({e.NoEvidenceReason})" : $"{(e.EvidenceUrls ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries).Length} chứng từ"),
            });
            foreach (var n in flagged.Where(n => n.ExpenseId == e.Id))
            {
                n.CreatedAt = n.UploadedAt = submittedAt.AddMinutes(1);
                if (e.Status != ExpenseStatus.Pending) n.ReadAt = e.ReviewedAt;
            }
            foreach (var l in flaggedLogs.Where(l => l.ExpenseId == e.Id)) l.CreatedAt = submittedAt.AddMinutes(1);
            if (e.ReviewedAt != null)
                _ctx.AuditLogs.Add(new AuditLog
                {
                    ProjectId = e.ProjectId, ExpenseId = e.Id, ActorName = e.ReviewedByName, ActorUserId = e.ReviewedByUserId, ActorRole = "lead", CreatedAt = e.ReviewedAt.Value, Detail = e.ReviewNote,
                    Action = e.Status switch { ExpenseStatus.Recorded => "approved", ExpenseStatus.Rejected => "rejected", _ => "needs_more" },
                });
            _ctx.TrackingTokens.Add(new TrackingToken
            {
                Token = tx.TrackingToken ?? "tk_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(tx.Guest ? 8 : 4)),
                ExpenseId = e.Id, UserId = e.CreatedByUserId, ExpiresAt = DateTime.UtcNow.AddYears(1),
            });
        }
        foreach (var p in projects)
        {
            _ctx.AuditLogs.Add(new AuditLog { ProjectId = p.Value.Id, Action = "project_created", ActorName = Name("chu"), ActorUserId = Id("chu"), ActorRole = "lead", CreatedAt = p.Value.CreatedDate, Detail = $"{p.Value.Name} · ngân sách {WigoUi.Money(p.Value.Budget)}" });
            if (p.Value.PublicEnabled)
                _ctx.AuditLogs.Add(new AuditLog { ProjectId = p.Value.Id, Action = "public_on", ActorName = Name("chu"), ActorUserId = Id("chu"), ActorRole = "lead", CreatedAt = p.Value.CreatedDate.AddDays(2) });
        }
        await _ctx.SaveChangesAsync(ct);

        // ---------------------------------------------------------------- hoàn tiền
        await SeedRefundsAsync(expenses, manifest, ct);

        // ---------------------------------------------------------------- chứng từ đã che (cổng minh bạch)
        await SeedRedactionsAsync(expenses, manifest, projects, ct);

        // ---------------------------------------------------------------- nhà tài trợ
        if (accounts.ContainsKey("taitro")) await SeedSponsorsAsync(manifest, projects, funding, members, expenses, accounts, ct);

        summary.Links.Add($"Cổng minh bạch: /p/{PortalGiangSinh} (Giáng sinh ấm áp), /p/{PortalDongAm} (Đông ấm vùng cao, có quyền lợi nhà tài trợ), /p/{PortalTrungThu} (Trung thu cho em, đã kết thúc)");
        summary.Links.Add($"Link mời: /Join/{InviteVolunteer} (thành viên, Giáng sinh ấm áp), /Join/{InviteSponsor} (nhà tài trợ), /Join/{InviteDongAm}");
        summary.Links.Add($"Link nộp cho người ngoài: /g/{GuestLinkToken} (Đông ấm vùng cao)");
        summary.Links.Add("Theo dõi giao dịch không cần đăng nhập: /Expenses/Submitted?token=tk_DEMO0001");
        _log.LogInformation("Demo seed: {Projects} dự án, {Expenses} giao dịch, {Accounts} tài khoản demo.", summary.Projects, summary.Expenses, summary.Accounts.Count);
        return summary;
    }

    // ------------------------------------------------------------------ tài khoản demo

    private async Task<Dictionary<string, User>> EnsureAccountsAsync(DemoSeedSummary summary)
    {
        var result = new Dictionary<string, User>();
        var password = _config["Seed:DemoPassword"];
        if (string.IsNullOrWhiteSpace(password))
        {
            _log.LogWarning("Không tạo tài khoản demo vì Seed:DemoPassword chưa được cấu hình; dữ liệu demo vẫn được nạp, lead@wigo.vn là chủ các dự án.");
            summary.AccountsSkipped = true;
            return result;
        }
        foreach (var acc in Accounts)
        {
            var user = acc.Email != null ? await _users.FindByEmailAsync(acc.Email) : await _users.FindByNameAsync(acc.Phone!);
            if (user == null)
            {
                user = new User { UserName = acc.Email ?? acc.Phone, FullName = acc.Name, EmailConfirmed = true, IsDemo = true, LockoutEnabled = true, PhoneNumber = acc.Phone };
                if (acc.Email != null) user.Email = acc.Email;
                var created = await _users.CreateAsync(user, password);
                if (!created.Succeeded)
                    throw new InvalidOperationException($"Không tạo được tài khoản demo {acc.Email ?? acc.Phone}: {string.Join("; ", created.Errors.Select(e => e.Description))}");
            }
            else
            {
                // Đặt lại mật khẩu về Seed:DemoPassword, bỏ ép đổi mật khẩu, mở khóa đăng nhập.
                var token = await _users.GeneratePasswordResetTokenAsync(user);
                var reset = await _users.ResetPasswordAsync(user, token, password);
                if (!reset.Succeeded)
                    throw new InvalidOperationException($"Không đặt lại được mật khẩu tài khoản demo {acc.Email ?? acc.Phone}: {string.Join("; ", reset.Errors.Select(e => e.Description))}");
                user.IsDemo = true; user.MustChangePassword = false; user.FullName = acc.Name; user.LockoutEnabled = true;
                user.TourSeenAt = null;   // 1w39: mỗi lần reset demo, tour chào mừng hiện lại ở lần đăng nhập đầu
                await _users.UpdateAsync(user);
            }
            await _users.SetLockoutEndDateAsync(user, null);
            await _users.ResetAccessFailedCountAsync(user);
            var roles = await _users.GetRolesAsync(user);
            if (!roles.Contains(acc.Role)) await _users.AddToRoleAsync(user, acc.Role);
            result[acc.Key] = user;
            summary.Accounts.Add((acc.Email ?? "", acc.Phone ?? "", SystemRoles.Label(acc.Role)));
        }
        return result;
    }

    // ------------------------------------------------------------------ giao dịch

    private Expense BuildExpense(Tx tx, DemoManifest manifest, Project project, Dictionary<string, User> accounts, ProjectSubmitLink guestLink)
    {
        var invoiceAssets = tx.Invoices.Select(manifest.Get).ToList();
        var transferAssets = tx.Transfers.Select(manifest.Get).ToList();
        var amount = invoiceAssets.Count > 0 ? invoiceAssets.Sum(a => a.Total) : tx.Amount;
        var noEvidence = tx.NoEvidenceReason != null;
        var user = tx.Submitter == "" ? null : accounts.GetValueOrDefault(tx.Submitter);
        var submitterName = tx.Guest ? "Bùi Văn Tư" : Accounts.First(a => a.Key == tx.Submitter).Name;

        var urls = transferAssets.Select(a => a.Url).Concat(invoiceAssets.Select(a => a.Url)).ToList();
        var kinds = new List<string>();
        if (transferAssets.Count > 0) kinds.Add("transfer");
        if (invoiceAssets.Count > 0) kinds.Add("invoice");

        var e = new Expense
        {
            ProjectId = project.Id,
            Amount = tx.Income ? amount : -amount,
            Currency = "VNĐ",
            Description = tx.Title,
            SubmitterName = submitterName,
            PayerName = tx.Income ? "Người mua / nhà hảo tâm" : submitterName,
            Category = tx.Category,
            FundingSourceName = tx.Funding,
            Status = tx.Status,
            IsPublic = tx.Status == ExpenseStatus.Recorded && tx.IsPublic,
            CreatedDate = Utc(tx.DaysAgo, tx.Time),
            CreatedByUserId = user?.Id,
            EvidenceKinds = noEvidence ? null : string.Join(',', kinds),
            EvidenceUrls = noEvidence ? null : string.Join('|', urls),
            ReceiptUrl = urls.FirstOrDefault() ?? "",
            DocumentType = tx.Income ? "Phiếu thu" : "Hóa đơn / Chứng từ",
            Risk = "none",
            NoEvidence = noEvidence,
            NoEvidenceReason = tx.NoEvidenceReason,
            RecipientName = tx.Recipient ?? (tx.Income ? null : invoiceAssets.FirstOrDefault()?.Vendor),
            SubmitterIp = tx.Guest ? "203.0.113.45" : "203.0.113.10",
            ReviewNote = tx.ReviewNote,
        };

        // Hóa đơn (+ món, + dòng điều chỉnh): dữ liệu lấy nguyên từ manifest.
        var order = 0;
        foreach (var a in invoiceAssets)
        {
            var items = a.Items.Select(i => new CardItem(i.Name, i.Quantity, i.UnitPrice,
                i.Discounts.Count == 0 ? null : i.Discounts.Select(d => new InvoiceItemDiscount(d.Label, d.Amount)).ToList(), i.VatRate, i.LineTotal)).ToList();
            var adjustments = a.Adjustments.Select(x => new InvoiceAdjustment(x.Kind, x.Label, x.Amount, x.Rate, x.Included)).ToList();
            e.Invoices.Add(new ExpenseInvoice
            {
                SortOrder = order++, FileUrl = a.Url, FileSha256 = a.Sha256, FileName = a.FileName, Vendor = a.Vendor, TaxCode = a.TaxCode, InvoiceSymbol = a.Symbol,
                InvoiceNumber = a.InvoiceNumber, InvoiceDate = LocalDay(a.DaysAgo, a.Time),
                ItemsJson = items.Count > 0 ? JsonSerializer.Serialize(items, CardJson) : null,
                Subtotal = a.Subtotal, AdjustmentsJson = InvoiceMath.SerializeAdjustments(adjustments), Amount = a.Total,
            });
        }
        order = 0;
        foreach (var a in transferAssets)
            e.Transfers.Add(new ExpenseTransfer
            {
                SortOrder = order++, FileUrl = a.Url, FileSha256 = a.Sha256, FileName = a.FileName, Amount = a.Amount, TransferDate = LocalDay(a.DaysAgo, a.Time),
                DocKind = "bank_transfer", DocOther = 0.02, DocEvidence = 0.97, DocSuspicious = false,
                // 1w25: người chuyển / người nhận đúng chữ in trên ảnh (ảnh không in số tài khoản người chuyển).
                SenderName = a.From, SenderBank = a.FromBank, ReceiverName = a.To, ReceiverAccount = a.ToAccount, ReceiverBank = a.Bank,
            });
        var dates = e.Invoices.Where(i => i.InvoiceDate.HasValue).Select(i => i.InvoiceDate!.Value).ToList();
        var txDate = LocalDay(tx.DaysAgo, tx.Time);
        e.DateFrom = dates.Count > 0 ? dates.Min() : txDate;
        e.DateTo = dates.Count > 0 ? dates.Max() : txDate;
        e.TransactionDate = e.DateTo;

        // Thông tin hoàn tiền của người ứng trước.
        if (tx.NeedsRefund)
        {
            e.NeedsRefund = true;
            e.RefundBankBin = Vietcombank;
            e.RefundBankName = VietQr.BankLabel(Vietcombank);
            if (tx.Guest) { e.RefundBankBin = "970407"; e.RefundBankName = VietQr.BankLabel("970407"); e.RefundAccountNumber = "1903111555777"; e.RefundAccountName = "BUI VAN TU"; }
            else { e.RefundAccountNumber = "0071000812345"; e.RefundAccountName = "NGUYEN MINH ANH"; }
        }
        if (tx.Guest)
        {
            e.SubmitLinkId = guestLink.Id; e.SubmitterPhone = "0912345678"; e.CreatedByUserId = null;
        }

        // Người duyệt đã xử lý.
        if (tx.Status != ExpenseStatus.Pending)
        {
            var reviewer = Accounts.First(a => a.Key == tx.Reviewer);
            e.ReviewedByName = reviewer.Name;
            e.ReviewedByUserId = accounts.GetValueOrDefault(tx.Reviewer)?.Id;
            e.ReviewedAt = e.CreatedDate.AddHours(tx.Status == ExpenseStatus.Recorded ? 20 : 6);
            e.ReviewNote ??= tx.Status == ExpenseStatus.Recorded ? $"Người phụ trách đã kiểm tra và chấp nhận {(tx.Income ? "khoản thu" : "khoản chi")}." : null;
        }
        return e;
    }

    // ------------------------------------------------------------------ hoàn tiền

    private async Task SeedRefundsAsync(List<(Tx Tx, Expense E)> expenses, DemoManifest manifest, CancellationToken ct)
    {
        Expense Find(string title) => expenses.First(x => x.Tx.Title == title).E;
        void Refund(Expense e, string assetKey, decimal amount, string note)
        {
            var asset = manifest.Get(assetKey);
            var paid = LocalDay(asset.DaysAgo).Date;
            _ctx.ExpenseRefunds.Add(new ExpenseRefund
            {
                ExpenseId = e.Id, Amount = amount, PaidOn = paid, ProofUrl = asset.Url, Note = note,
                CreatedByUserId = e.ReviewedByUserId, CreatedByName = e.ReviewedByName ?? "Người phụ trách", CreatedAt = LocalDay(asset.DaysAgo, asset.Time).AddHours(-7),
            });
            _ctx.AuditLogs.Add(new AuditLog { ProjectId = e.ProjectId, ExpenseId = e.Id, Action = "refund_added", ActorName = e.ReviewedByName, ActorUserId = e.ReviewedByUserId, ActorRole = "lead", CreatedAt = LocalDay(asset.DaysAgo, asset.Time).AddHours(-7), Detail = $"Hoàn {WigoUi.Money(amount)} · {note}" });
        }
        Refund(Find("Nguyên liệu bữa trưa tình nguyện viên"), "hoan-sieu-thi", 152_000m, "Hoàn đủ số đã ứng.");
        Refund(Find("Nhu yếu phẩm và nồi cơm điện tặng điểm trường"), "hoan-gtgt", 1_000_000m, "Hoàn đợt 1, phần còn lại hoàn sau khi quyết toán quỹ.");
        await _ctx.SaveChangesAsync(ct);
    }

    // ------------------------------------------------------------------ che chứng từ cho cổng minh bạch

    private async Task SeedRedactionsAsync(List<(Tx Tx, Expense E)> expenses, DemoManifest manifest, Dictionary<string, Project> projects, CancellationToken ct)
    {
        // Hai chứng từ để ở "Chờ che" cho thấy hàng đợi che của chủ dự án; chứng từ đó chưa lên cổng.
        var keepPending = new HashSet<string> { "qua-diem-truong-gtgt", "sieu-thi-coop-smart" };
        var withSponsor = new HashSet<string> { ProjectGiangSinh, ProjectDongAm };
        var byId = projects.ToDictionary(p => p.Value.Id, p => p.Key);
        foreach (var (tx, e) in expenses)
        {
            if (e.Status != ExpenseStatus.Recorded || e.NoEvidence) continue;
            var key = byId[e.ProjectId];
            if (!(projects[key].PublicEnabled || withSponsor.Contains(key)) || !(e.IsPublic || withSponsor.Contains(key))) continue;
            foreach (var assetKey in tx.Transfers.Concat(tx.Invoices))
            {
                var asset = manifest.Get(assetKey);
                var row = new EvidenceRedaction
                {
                    ExpenseId = e.Id, SourceUrl = asset.Url, CreatedAt = e.ReviewedAt ?? e.CreatedDate,
                    UpdatedByName = "Phạm Thu Hà", UpdatedAt = (e.ReviewedAt ?? e.CreatedDate).AddHours(2),
                };
                if (keepPending.Contains(assetKey)) { row.Status = RedactionStatus.Pending; row.UpdatedAt = null; row.UpdatedByName = null; }
                else if (asset.RedactedUrl != null) { row.Status = RedactionStatus.Redacted; row.RedactedUrls = asset.RedactedUrl; row.PageCount = 1; }
                else { row.Status = RedactionStatus.NotNeeded; row.RedactedUrls = asset.Url; row.PageCount = 1; }
                _ctx.EvidenceRedactions.Add(row);
            }
        }
        await _ctx.SaveChangesAsync(ct);
    }

    // ------------------------------------------------------------------ nhà tài trợ

    private async Task SeedSponsorsAsync(DemoManifest manifest, Dictionary<string, Project> projects, Dictionary<(string, string), FundingSource> funding,
        Dictionary<(string, string), ProjectMember> members, List<(Tx Tx, Expense E)> expenses, Dictionary<string, User> accounts, CancellationToken ct)
    {
        var sponsor = accounts["taitro"];
        const string sponsorName = "Đại diện nhà tài trợ";
        var gs = projects[ProjectGiangSinh]; var da = projects[ProjectDongAm];
        // Liên kết: ở Giáng sinh ấm áp đại diện Quỹ Vì Trẻ Em; ở Đông ấm đại diện Công ty ABC và Quỹ Vì Trẻ Em.
        _ctx.SponsorSourceLinks.Add(new SponsorSourceLink { ProjectMemberId = members[(ProjectGiangSinh, "taitro")].Id, FundingSourceId = funding[(ProjectGiangSinh, "Quỹ Vì Trẻ Em")].Id, CreatedAt = DateTime.UtcNow });
        _ctx.SponsorSourceLinks.Add(new SponsorSourceLink { ProjectMemberId = members[(ProjectDongAm, "taitro")].Id, FundingSourceId = funding[(ProjectDongAm, "Công ty ABC")].Id, CreatedAt = DateTime.UtcNow });
        _ctx.SponsorSourceLinks.Add(new SponsorSourceLink { ProjectMemberId = members[(ProjectDongAm, "taitro")].Id, FundingSourceId = funding[(ProjectDongAm, "Quỹ Vì Trẻ Em")].Id, CreatedAt = DateTime.UtcNow });

        // Khoản góp: một đã xác nhận (đã cộng vào nguồn: 25 triệu + 5 triệu = 30 triệu), một đang chờ xác nhận.
        var qvte = manifest.Get("gop-qvte"); var abc = manifest.Get("gop-abc");
        funding[(ProjectGiangSinh, "Quỹ Vì Trẻ Em")].Amount = 30_000_000m;
        _ctx.SponsorContributions.Add(new SponsorContribution
        {
            ProjectId = gs.Id, FundingSourceId = funding[(ProjectGiangSinh, "Quỹ Vì Trẻ Em")].Id, SubmittedByUserId = sponsor.Id, SubmittedByName = sponsorName,
            Amount = qvte.Amount, TransferDate = LocalDay(qvte.DaysAgo).Date, ProofUrls = qvte.Url, Note = "Góp đợt 2 cho chương trình Giáng sinh.",
            Status = SponsorContribution.Confirmed, ReviewedByUserId = Id(accounts, "chu"), ReviewedByName = "Phạm Thu Hà", ReviewedAt = LocalDay(qvte.DaysAgo - 1, "10:00").AddHours(-7),
            CreatedAt = LocalDay(qvte.DaysAgo, "09:30").AddHours(-7),
        });
        _ctx.SponsorContributions.Add(new SponsorContribution
        {
            ProjectId = da.Id, FundingSourceId = funding[(ProjectDongAm, "Công ty ABC")].Id, SubmittedByUserId = sponsor.Id, SubmittedByName = sponsorName,
            Amount = abc.Amount, TransferDate = LocalDay(abc.DaysAgo).Date, ProofUrls = abc.Url, Note = "Góp thêm cho phần lương thực.",
            Status = SponsorContribution.Pending, CreatedAt = LocalDay(abc.DaysAgo, "17:00").AddHours(-7),
        });

        // Quyền lợi truyền thông có minh chứng.
        void Benefit(Project p, string source, string title, string? desc, string status, string? proofKey, string? link, bool isPublic, int? dueInDays = null) =>
            _ctx.SponsorBenefits.Add(new SponsorBenefit
            {
                ProjectId = p.Id, FundingSourceId = funding[(p.Id == gs.Id ? ProjectGiangSinh : ProjectDongAm, source)].Id, Title = title, Description = desc, Status = status,
                ProofUrls = proofKey == null ? null : manifest.Get(proofKey).Url, ProofLink = link, IsPublic = isPublic, DueDate = dueInDays == null ? null : LocalDay(-dueInDays.Value).Date,
                CreatedByName = "Phạm Thu Hà", CreatedAt = DateTime.UtcNow.AddDays(-12), UpdatedAt = status == SponsorBenefit.Done ? DateTime.UtcNow.AddDays(-6) : null,
            });
        Benefit(gs, "Quỹ Vì Trẻ Em", "Logo trên backdrop sân khấu", "Logo Quỹ Vì Trẻ Em ở vị trí nhà tài trợ chính trên backdrop đêm hội.", SponsorBenefit.Done, "qd-backdrop-giang-sinh", null, true);
        Benefit(da, "Công ty ABC", "Logo trên banner sự kiện", "Logo Công ty ABC trên banner chính của chương trình.", SponsorBenefit.Done, "qd-banner-su-kien", null, true);
        Benefit(da, "Công ty ABC", "Bài đăng cảm ơn trên fanpage", "Một bài đăng cảm ơn kèm ảnh trao quà trên fanpage Nhóm Nắng Ấm.", SponsorBenefit.Done, "qd-bai-dang-fanpage", "https://example.com/fanpage-bai-cam-on", true);
        Benefit(da, "Công ty ABC", "Nhắc tên trong lễ trao quà", "MC nhắc tên Công ty ABC khi trao quà cho các hộ gia đình.", SponsorBenefit.Planned, null, null, false, dueInDays: 20);

        // Câu hỏi về khoản chi: một đã trả lời, một chưa.
        var ao = expenses.First(x => x.Tx.Title == "Mua 100 áo khoác ấm trẻ em").E;
        var tonRoi = expenses.First(x => x.Tx.Title == "In banner và tờ rơi").E;
        _ctx.SponsorQuestions.Add(new SponsorQuestion
        {
            ProjectId = da.Id, ExpenseId = ao.Id, AskerUserId = sponsor.Id, AskerName = sponsorName, Question = "Áo khoác mua theo đơn giá nào và có đủ 100 chiếc không?",
            AskedAt = DateTime.UtcNow.AddDays(-10), Answer = "Đơn giá 180.000đ/chiếc, đủ 100 chiếc theo hóa đơn số 0001207; thuế GTGT 8% tách riêng.",
            AnsweredByUserId = Id(accounts, "chu"), AnsweredByName = "Phạm Thu Hà", AnsweredAt = DateTime.UtcNow.AddDays(-9),
        });
        _ctx.SponsorQuestions.Add(new SponsorQuestion
        {
            ProjectId = da.Id, ExpenseId = tonRoi.Id, AskerUserId = sponsor.Id, AskerName = sponsorName, Question = "Tờ rơi in 300 tờ có đủ phát cho 60 hộ không, có phát thêm cho xã bên cạnh không?",
            AskedAt = DateTime.UtcNow.AddHours(-20),
        });

        // Thông báo riêng cho nhà tài trợ + nhật ký.
        _ctx.LeadNotifications.Add(new LeadNotification
        {
            ProjectId = gs.Id, TargetUserId = sponsor.Id, Kind = "sponsor_contribution_confirmed", Title = $"Đã xác nhận khoản góp {WigoUi.Money(qvte.Amount)}",
            Message = "Nguồn Quỹ Vì Trẻ Em đã được cộng thêm. Cảm ơn bạn!", UploadedAt = DateTime.UtcNow.AddDays(-14), Severity = "info", CreatedAt = DateTime.UtcNow.AddDays(-14), ReadAt = DateTime.UtcNow.AddDays(-13),
        });
        _ctx.LeadNotifications.Add(new LeadNotification
        {
            ProjectId = da.Id, TargetUserId = sponsor.Id, ExpenseId = ao.Id, Kind = "sponsor_answer", Title = $"{WigoExpense.ExpenseCode(ao.Id)} đã được trả lời",
            Message = "Người duyệt đã trả lời câu hỏi của bạn.", UploadedAt = DateTime.UtcNow.AddDays(-9), Severity = "info", CreatedAt = DateTime.UtcNow.AddDays(-9),
        });
        _ctx.LeadNotifications.Add(new LeadNotification
        {
            ProjectId = da.Id, Kind = "sponsor_question", ExpenseId = tonRoi.Id, Title = $"{sponsorName} hỏi về {WigoExpense.ExpenseCode(tonRoi.Id)}",
            Message = "Tờ rơi in 300 tờ có đủ phát cho 60 hộ không, có phát thêm cho xã bên cạnh không?", UploaderName = sponsorName, UploadedAt = DateTime.UtcNow.AddHours(-20), Severity = "info", CreatedAt = DateTime.UtcNow.AddHours(-20),
        });
        _ctx.LeadNotifications.Add(new LeadNotification
        {
            ProjectId = da.Id, Kind = "sponsor_contribution", Title = $"{sponsorName} báo đã chuyển {WigoUi.Money(abc.Amount)}",
            Message = "Nguồn: Công ty ABC. Mở tab Nhà tài trợ để xác nhận.", UploaderName = sponsorName, UploadedAt = DateTime.UtcNow.AddDays(-2), Severity = "info", CreatedAt = DateTime.UtcNow.AddDays(-2),
        });
        _ctx.AuditLogs.Add(new AuditLog { ProjectId = gs.Id, Action = "sponsor_contribution_confirmed", ActorName = "Phạm Thu Hà", ActorUserId = Id(accounts, "chu"), ActorRole = "lead", CreatedAt = DateTime.UtcNow.AddDays(-14), Detail = $"{sponsorName} · Quỹ Vì Trẻ Em · +{WigoUi.Money(qvte.Amount)}" });
        _ctx.AuditLogs.Add(new AuditLog { ProjectId = da.Id, ExpenseId = ao.Id, Action = "sponsor_question_asked", ActorName = sponsorName, ActorUserId = sponsor.Id, ActorRole = "sponsor", CreatedAt = DateTime.UtcNow.AddDays(-10), Detail = $"{WigoExpense.ExpenseCode(ao.Id)}: Áo khoác mua theo đơn giá nào và có đủ 100 chiếc không?" });
        await _ctx.SaveChangesAsync(ct);
    }

    private static string? Id(Dictionary<string, User> accounts, string key) => accounts.GetValueOrDefault(key)?.Id;
}
