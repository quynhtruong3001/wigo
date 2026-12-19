using Microsoft.EntityFrameworkCore;
using Wigo.Data;

namespace Wigo.Services.Demo;

/// <summary>
/// Lệnh <c>dotnet run -- reset-demo</c> (1w36): xóa MỌI dữ liệu nghiệp vụ rồi nạp lại bộ demo.
/// Chạy với cấu hình của môi trường hiện hành (ASPNETCORE_ENVIRONMENT), nên có thể trỏ vào database production: vì vậy
/// phải gõ lại đúng tên database; sai tên thì không làm gì. Giữ nguyên: bảng Identity (tài khoản, vai trò), AppSettings,
/// OrganizationProfiles, OcrTest*, đệm OCR / kiểm file. KHÔNG xóa file trên đĩa (file mồ côi ở wwwroot/uploads giữ nguyên).
/// </summary>
public static class DemoReset
{
    public static async Task<int> RunAsync(IServiceProvider services, TextReader input, TextWriter output)
    {
        var db = services.GetRequiredService<WigoDbContext>();
        var env = services.GetRequiredService<IHostEnvironment>();
        var conn = db.Database.GetDbConnection();
        var dbName = conn.Database;

        output.WriteLine("=== reset-demo: XÓA SẠCH dữ liệu nghiệp vụ rồi nạp lại bộ demo ===");
        output.WriteLine($"Môi trường : {env.EnvironmentName}");
        output.WriteLine($"Máy chủ DB : {conn.DataSource}");
        output.WriteLine($"Database   : {dbName}");

        if (!await db.Database.CanConnectAsync())
        {
            output.WriteLine("Không kết nối được database. Dừng, chưa xóa gì.");
            return 2;
        }
        var pending = (await db.Database.GetPendingMigrationsAsync()).ToList();
        if (pending.Count > 0)
        {
            output.WriteLine($"Database còn {pending.Count} migration chưa áp dụng ({string.Join(", ", pending)}). Hãy chạy app một lần (hoặc dotnet ef database update) trước. Dừng, chưa xóa gì.");
            return 3;
        }

        output.Write($"Gõ đúng tên database ({dbName}) để xác nhận: ");
        var typed = input.ReadLine()?.Trim();
        if (!string.Equals(typed, dbName, StringComparison.Ordinal))
        {
            output.WriteLine("Tên không khớp. Dừng, chưa xóa gì.");
            return 1;
        }

        // Xóa + nạp lại trong CÙNG một giao dịch: nạp lỗi thì rollback, dữ liệu cũ còn nguyên (kể cả tài khoản demo mới tạo dở).
        // DemoSeeder và UserManager dùng chung DbContext của scope này nên tự tham gia giao dịch; không có luồng nào trong seed tự mở giao dịch.
        var deleted = new List<(string Table, int Rows)>();
        DemoSeedSummary summary;
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            // Thứ tự theo khóa ngoại: bảng con (NoAction) trước, bảng cha sau.
            async Task Wipe<T>(string name, IQueryable<T> set) where T : class => deleted.Add((name, await set.ExecuteDeleteAsync()));
            await Wipe("SponsorQuestions", db.SponsorQuestions);
            await Wipe("SponsorBenefits", db.SponsorBenefits);
            await Wipe("SponsorContributions", db.SponsorContributions);
            await Wipe("SponsorSourceLinks", db.SponsorSourceLinks);
            await Wipe("EvidenceRedactions", db.EvidenceRedactions);
            await Wipe("ExpenseRefunds", db.ExpenseRefunds);
            await Wipe("ExpenseInvoices", db.ExpenseInvoices);
            await Wipe("ExpenseTransfers", db.ExpenseTransfers);
            await Wipe("TrackingTokens", db.TrackingTokens);
            await Wipe("LeadNotifications", db.LeadNotifications);
            await Wipe("AuditLogs", db.AuditLogs);
            await Wipe("ExpenseDrafts", db.ExpenseDrafts);
            await Wipe("ProjectJoinRequests", db.ProjectJoinRequests);
            await Wipe("ProjectInvites", db.ProjectInvites);
            await Wipe("Expenses", db.Expenses);
            await Wipe("ProjectSubmitLinks", db.ProjectSubmitLinks);
            await Wipe("ProjectMembers", db.ProjectMembers);
            await Wipe("BudgetCategories", db.BudgetCategories);
            await Wipe("FundingSources", db.FundingSources);
            await Wipe("Reports", db.Reports);
            await Wipe("Projects", db.Projects);
            await Wipe("DemoUsageCounters", db.DemoUsageCounters);
            // 1w39: tour chào mừng hiện lại ở lần đăng nhập đầu của mỗi tài khoản demo (kể cả khi seed bỏ qua tài khoản vì thiếu Seed:DemoPassword).
            deleted.Add(("Users.TourSeenAt (đặt lại)", await db.Users.Where(u => u.IsDemo).ExecuteUpdateAsync(s => s.SetProperty(u => u.TourSeenAt, (DateTime?)null))));
            db.ChangeTracker.Clear();

            summary = await services.GetRequiredService<IDemoSeeder>().SeedAsync();
            await tx.CommitAsync();
        }
        catch (Exception ex)
        {
            output.WriteLine();
            output.WriteLine($"LỖI khi xóa hoặc nạp lại bộ demo: {ex.GetType().Name}: {ex.Message}");
            if (ex.InnerException != null) output.WriteLine($"  Chi tiết: {ex.InnerException.Message}");
            output.WriteLine("Đã hoàn tác toàn bộ (rollback): dữ liệu cũ còn nguyên, chưa xóa gì. Sửa lỗi rồi chạy lại reset-demo.");
            return 4;
        }

        output.WriteLine("Đã xóa:");
        foreach (var (table, rows) in deleted) output.WriteLine($"  {table,-22} {rows}");
        output.WriteLine("Lưu ý: file trong wwwroot/uploads không bị xóa (file mồ côi, chỉ tốn chỗ); ảnh demo được chép lại vào wwwroot/uploads/demo.");
        output.WriteLine();
        output.WriteLine($"Đã nạp: {summary.Projects} dự án, {summary.Expenses} giao dịch, {summary.Assets} ảnh chứng từ.");
        if (summary.AccountsSkipped) output.WriteLine("Tài khoản demo: KHÔNG tạo (thiếu cấu hình Seed:DemoPassword).");
        else
        {
            output.WriteLine("Tài khoản demo (mật khẩu chung = Seed:DemoPassword):");
            foreach (var (email, phone, role) in summary.Accounts)
                output.WriteLine($"  {(string.IsNullOrEmpty(email) ? "-" : email),-34} {(string.IsNullOrEmpty(phone) ? "-" : phone),-12} {role}");
        }
        foreach (var l in summary.Links) output.WriteLine(l);
        output.WriteLine("Xong. Thoát mà không khởi động web.");
        return 0;
    }
}
