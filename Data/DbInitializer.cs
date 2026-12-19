using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Wigo.Models;
using Wigo.Models.Enums;
using Wigo.Helpers;
using Wigo.Services.Rules;

namespace Wigo.Data;

public static class DbInitializer
{
    public static async Task SeedAsync(IServiceProvider services)
    {
        var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = services.GetRequiredService<UserManager<User>>();
        var context = services.GetRequiredService<WigoDbContext>();
        var configuration = services.GetRequiredService<IConfiguration>();
        var loggerFactory = services.GetRequiredService<ILoggerFactory>();
        var logger = loggerFactory.CreateLogger(nameof(DbInitializer));

        await context.Database.MigrateAsync();

        string[] roles = ["FinanceLead", "Member", "Admin", "Sponsor", "SuperAdmin"];
        foreach (var role in roles)
        {
            if (!await roleManager.RoleExistsAsync(role))
                await roleManager.CreateAsync(new IdentityRole(role));
        }

        const string leadEmail = "lead@wigo.vn";
        var leadUser = await userManager.FindByEmailAsync(leadEmail);
        if (leadUser == null)
        {
            var password = configuration["Seed:LeadPassword"];
            if (string.IsNullOrWhiteSpace(password))
            {
                logger.LogWarning("Default finance lead was not created because Seed:LeadPassword is not set.");
            }
            else
            {
                leadUser = new User
                {
                    UserName = leadEmail,
                    Email = leadEmail,
                    FullName = "Phụ trách Tài chính WIGO",
                    EmailConfirmed = true
                };
                var created = await userManager.CreateAsync(leadUser, password);
                if (created.Succeeded)
                    await userManager.AddToRoleAsync(leadUser, "FinanceLead");
                else
                    logger.LogError("Could not create the default finance lead: {Errors}", string.Join("; ", created.Errors.Select(e => e.Description)));
            }
        }

        if (!await context.Projects.AnyAsync())
        {
            context.Projects.Add(new Project
            {
                Name = "Trung thu cho em 2026",
                Description = "Chương trình thiện nguyện Trung thu cho thiếu nhi — Nhóm Nắng Ấm",
                Budget = 50_000_000m
            });
            await context.SaveChangesAsync();
        }

        await SeedWigoDemoAsync(context);
        await EnsureSuperAdminAsync(userManager, leadEmail, logger);
        await EnsureProjectOwnersAsync(context, leadEmail);
    }

    /// <summary>
    /// SuperAdmin luôn đồng thời là Admin (mọi [Authorize(Roles = "Admin")] vẫn đúng). Nếu chưa có SuperAdmin nào thì
    /// lead@wigo.vn là SuperAdmin đầu tiên. Chạy lại mỗi lần khởi động nên phải idempotent.
    /// </summary>
    private static async Task EnsureSuperAdminAsync(UserManager<User> userManager, string leadEmail, ILogger logger)
    {
        var supers = await userManager.GetUsersInRoleAsync("SuperAdmin");
        if (supers.Count == 0)
        {
            var lead = await userManager.FindByEmailAsync(leadEmail);
            if (lead == null)
            {
                logger.LogWarning("No SuperAdmin exists and {Email} was not found, so none was promoted.", leadEmail);
                return;
            }
            await userManager.AddToRoleAsync(lead, "SuperAdmin");
            supers = [lead];
        }
        foreach (var user in supers)
            if (!await userManager.IsInRoleAsync(user, "Admin"))
                await userManager.AddToRoleAsync(user, "Admin");
    }

    /// <summary>
    /// Mỗi dự án phải có ít nhất một Trưởng dự án (quy tắc "FinanceLead là owner của dự án chưa có thành viên" đã bỏ).
    /// Dự án chưa có dòng thành viên nào: người tạo làm owner, không có thì lead@wigo.vn, không có nữa thì bỏ qua (chỉ Admin thấy).
    /// </summary>
    private static async Task EnsureProjectOwnersAsync(WigoDbContext context, string leadEmail)
    {
        var orphans = await context.Projects.Where(p => !p.Members.Any()).Select(p => new { p.Id, p.CreatedByUserId }).ToListAsync();
        if (orphans.Count == 0) return;
        var lead = await context.Users.AsNoTracking().Where(u => u.NormalizedEmail == leadEmail.ToUpperInvariant()).Select(u => new { u.Id, u.Email, u.FullName }).FirstOrDefaultAsync();
        foreach (var project in orphans)
        {
            var owner = project.CreatedByUserId == null ? null
                : await context.Users.AsNoTracking().Where(u => u.Id == project.CreatedByUserId && u.Email != null).Select(u => new { u.Id, u.Email, u.FullName }).FirstOrDefaultAsync();
            owner ??= lead;
            if (owner?.Email == null) continue;
            context.ProjectMembers.Add(new ProjectMember
            {
                ProjectId = project.Id, UserId = owner.Id, Email = owner.Email.Trim().ToLowerInvariant(), DisplayName = owner.FullName,
                Role = "owner", CreatedAt = DateTime.UtcNow, AddedBy = "Chuyển đổi 1w1",
            });
        }
        await context.SaveChangesAsync();
    }

    /// <summary>
    /// Demo content from the tranbaoanh app (lib/demo-data.ts) so every screen has the same data
    /// the React version shows. Runs once: only when no budget category exists yet.
    /// </summary>
    private static async Task SeedWigoDemoAsync(WigoDbContext context)
    {
        if (await context.BudgetCategories.AnyAsync()) return;

        static DateTime Utc(int y, int mo, int d, int h, int mi) => new DateTime(y, mo, d, h, mi, 0, DateTimeKind.Utc).AddHours(-7);

        var ttce = await context.Projects.OrderBy(p => p.Id).FirstOrDefaultAsync();
        if (ttce == null)
        {
            ttce = new Project();
            context.Projects.Add(ttce);
        }
        ttce.Name = "Trung thu cho em 2026";
        ttce.Organization = "Nhóm Nắng Ấm";
        ttce.Description = "Quà học tập và đêm hội trung thu cho 3 điểm trường";
        ttce.StartDate = new DateTime(2026, 8, 12);
        ttce.EndDate = new DateTime(2026, 9, 30);
        ttce.Budget = 50_000_000m;
        ttce.Status = ProjectStatus.Active;
        ttce.IsArchived = false;
        ttce.PublicEnabled = true;
        if (string.IsNullOrEmpty(ttce.PublicToken)) ttce.PublicToken = PublicTokens.New();
        ttce.SubmissionsOpen = true;
        ttce.Location = "TP.HCM và Lâm Đồng";
        ttce.ImpactNote = "120 phần quà học tập · 1 đêm hội trung thu · 3 điểm trường thụ hưởng";
        ttce.ImpactItems = "gift|120|Phần quà;users|1|Đêm hội;graduation-cap|3|Điểm trường";
        if (ttce.CreatedDate == default) ttce.CreatedDate = Utc(2026, 8, 1, 9, 0);

        var others = new[]
        {
            new Project { Name = "Đông ấm vùng cao", StartDate = new DateTime(2026, 9, 1), EndDate = new DateTime(2026, 12, 20), Budget = 72_000_000m, Status = ProjectStatus.Active, CreatedDate = Utc(2026, 8, 20, 9, 0), PublicToken = PublicTokens.New() },
            new Project { Name = "Sách cho em — đợt 3", StartDate = new DateTime(2026, 8, 15), EndDate = new DateTime(2026, 10, 15), Budget = 15_000_000m, Status = ProjectStatus.Preparing, PublicEnabled = false, PublicToken = PublicTokens.New(), SubmissionsOpen = false, CreatedDate = Utc(2026, 8, 10, 9, 0) },
            new Project { Name = "Tết yêu thương 2025", StartDate = new DateTime(2025, 1, 5), EndDate = new DateTime(2025, 2, 28), Budget = 38_000_000m, Status = ProjectStatus.Closed, IsArchived = true, ArchivedAt = new DateTime(2025, 3, 1), PublicToken = PublicTokens.New(), SubmissionsOpen = false, CreatedDate = Utc(2024, 12, 20, 9, 0) },
            new Project { Name = "Hè xanh — Đắk Lắk", StartDate = new DateTime(2026, 6, 10), EndDate = new DateTime(2026, 8, 5), Budget = 45_000_000m, Status = ProjectStatus.Closed, IsArchived = true, ArchivedAt = new DateTime(2026, 8, 6), PublicToken = PublicTokens.New(), SubmissionsOpen = false, CreatedDate = Utc(2026, 5, 20, 9, 0) },
        };
        foreach (var p in others)
        {
            if (!await context.Projects.AnyAsync(x => x.Name == p.Name)) context.Projects.Add(p);
        }
        await context.SaveChangesAsync();

        async Task<Project?> Find(string name) => await context.Projects.FirstOrDefaultAsync(x => x.Name == name);
        var dongAm = await Find("Đông ấm vùng cao");
        var sach = await Find("Sách cho em — đợt 3");
        var tet = await Find("Tết yêu thương 2025");
        var heXanh = await Find("Hè xanh — Đắk Lắk");

        void Fund(Project? p, string name, decimal amount) { if (p != null) context.FundingSources.Add(new FundingSource { ProjectId = p.Id, Name = name, Amount = amount }); }
        Fund(ttce, "Quỹ Vì Trẻ Em", 30_000_000m);
        Fund(ttce, "Quỹ vận hành", 20_000_000m);
        Fund(dongAm, "Công ty ABC", 50_000_000m);
        Fund(dongAm, "Quỹ Vì Trẻ Em", 22_000_000m);
        Fund(sach, "Công ty ABC", 15_000_000m);
        Fund(tet, "Công ty ABC", 38_000_000m);
        Fund(heXanh, "Công ty ABC", 25_000_000m);
        Fund(heXanh, "Quỹ Vì Trẻ Em", 20_000_000m);

        var order = 0;
        foreach (var (name, total, color) in new[]
        {
            ("Quà tặng trẻ em", 18_000_000m, "#5f31a8"),
            ("Vận chuyển & hậu cần", 10_000_000m, "#f49e1b"),
            ("Truyền thông", 7_000_000m, "#8f6bc5"),
            ("Hoạt động & địa điểm", 15_000_000m, "#2f7d68"),
        })
        {
            context.BudgetCategories.Add(new BudgetCategory { ProjectId = ttce.Id, Name = name, Total = total, Color = color, SortOrder = order++ });
        }

        // 1w23: mỗi giao dịch demo có một hóa đơn (cùng số liệu), giống dữ liệu đã chuyển bởi migration AddExpenseInvoices.
        ExpenseInvoice InvoiceOf(Expense e) => new()
        {
            SortOrder = 0, Vendor = e.Vendor, InvoiceNumber = e.InvoiceNumber, InvoiceDate = e.TransactionDate, ItemsJson = e.ItemsJson,
            Subtotal = e.Subtotal, Amount = Math.Abs(e.Amount), OcrData = e.OcrData,
            AdjustmentsJson = InvoiceMath.SerializeAdjustments(InvoiceMath.FromLegacyDiscount(e.DiscountAmount, e.DiscountNote)),
        };
        Expense Tx(string title, string submitter, string payer, decimal amount, DateTime txDate, string category, string funding,
            string vendor, string invoice, ExpenseStatus status, DateTime submitted, string evidence, string items, string risk, string? note = null)
        {
            var e = TxCore(title, submitter, payer, amount, txDate, category, funding, vendor, invoice, status, submitted, evidence, items, risk, note);
            e.DateFrom = e.DateTo = txDate;
            e.Invoices.Add(InvoiceOf(e));
            return e;
        }
        Expense TxCore(string title, string submitter, string payer, decimal amount, DateTime txDate, string category, string funding,
            string vendor, string invoice, ExpenseStatus status, DateTime submitted, string evidence, string items, string risk, string? note = null) => new()
        {
            ProjectId = ttce.Id,
            Description = title,
            SubmitterName = submitter,
            PayerName = payer,
            Amount = amount,
            Currency = "VNĐ",
            TransactionDate = txDate,
            Category = category,
            FundingSourceName = funding,
            Vendor = vendor,
            InvoiceNumber = invoice,
            Status = status,
            IsPublic = status == ExpenseStatus.Recorded,
            CreatedDate = submitted,
            EvidenceKinds = evidence,
            ItemsJson = items,
            Risk = risk,
            ReviewNote = note,
            DocumentType = amount > 0 ? "Phiếu thu" : "Hóa đơn / Chứng từ",
        };

        var demo = new List<Expense>
        {
            Tx("Tập vẽ và bút màu", "Nguyễn Minh Anh", "Nguyễn Minh Anh", -1_250_000m, new DateTime(2026, 8, 28, 18, 42, 0), "Quà tặng trẻ em", "Quỹ Vì Trẻ Em", "Nhà sách FAHASA", "HD-028491", ExpenseStatus.Pending, Utc(2026, 8, 29, 9, 38), "transfer,invoice",
                "[{\"name\":\"Tập vẽ A4\",\"quantity\":40,\"unitPrice\":18000},{\"name\":\"Bút màu 12 cây\",\"quantity\":20,\"unitPrice\":26500}]", "budget"),
            Tx("Thuê xe vận chuyển", "Trần Gia Huy", "Trần Gia Huy", -2_800_000m, new DateTime(2026, 8, 28, 15, 10, 0), "Vận chuyển & hậu cần", "Quỹ vận hành", "Nhà xe Minh Tâm", "PX-8821", ExpenseStatus.Pending, Utc(2026, 8, 28, 16, 2), "transfer", "[]", "duplicate"),
            Tx("Bánh trung thu", "Lê Thảo Vy", "Lê Thảo Vy", -860_000m, new DateTime(2026, 8, 27, 10, 16, 0), "Quà tặng trẻ em", "Quỹ Vì Trẻ Em", "Bếp Nhà Mây", "BNM-1086", ExpenseStatus.Recorded, Utc(2026, 8, 27, 11, 3), "transfer,invoice",
                "[{\"name\":\"Bánh trung thu\",\"quantity\":20,\"unitPrice\":43000}]", "none"),
            Tx("Bánh trung thu cho đêm hội", "Nguyễn Minh Anh", "Nguyễn Minh Anh", -4_680_000m, new DateTime(2026, 8, 28, 8, 45, 0), "Quà tặng trẻ em", "Quỹ Vì Trẻ Em", "Hỷ Lâm Môn", "HLM-2408", ExpenseStatus.Pending, Utc(2026, 8, 28, 9, 12), "transfer,invoice",
                "[{\"name\":\"Bánh trung thu thiếu nhi\",\"quantity\":120,\"unitPrice\":39000}]", "category"),
            Tx("Thuê loa và âm thanh", "Nguyễn Minh Anh", "Nguyễn Minh Anh", -800_000m, new DateTime(2026, 8, 26, 20, 5, 0), "Hoạt động & địa điểm", "Quỹ vận hành", "Âm thanh Thành Công", "—", ExpenseStatus.NeedsMore, Utc(2026, 8, 26, 20, 34), "transfer", "[]", "missing",
                "Phần tổng tiền bị mờ. Vui lòng chụp lại ảnh rõ hơn. — Người phụ trách, 27/08"),
            Tx("In poster sự kiện", "Nguyễn Minh Anh", "Nguyễn Minh Anh", -450_000m, new DateTime(2026, 8, 22, 14, 21, 0), "Truyền thông", "Quỹ vận hành", "In Nhanh 24h", "IN-220826", ExpenseStatus.Recorded, Utc(2026, 8, 22, 14, 40), "invoice",
                "[{\"name\":\"Poster A2\",\"quantity\":30,\"unitPrice\":15000}]", "none"),
            Tx("Doanh thu bán áo gây quỹ", "Lê Thảo Vy", "Người mua tại sự kiện", 3_600_000m, new DateTime(2026, 8, 20, 21, 10, 0), "Bán hàng gây quỹ", "Quỹ vận hành", "Gian hàng gây quỹ", "THU-200826", ExpenseStatus.Recorded, Utc(2026, 8, 20, 21, 20), "transfer",
                "[{\"name\":\"Áo gây quỹ\",\"quantity\":12,\"unitPrice\":300000}]", "none"),
        };

        // The original sample row (seeded by the first migration) becomes the first demo transaction.
        var sample = await context.Expenses.FirstOrDefaultAsync(e => e.Description == "Sample pending expense");
        if (sample != null)
        {
            var first = demo[0];
            demo.RemoveAt(0);
            sample.ProjectId = first.ProjectId; sample.Description = first.Description; sample.SubmitterName = first.SubmitterName;
            sample.PayerName = first.PayerName; sample.Amount = first.Amount; sample.TransactionDate = first.TransactionDate;
            sample.Category = first.Category; sample.FundingSourceName = first.FundingSourceName; sample.Vendor = first.Vendor;
            sample.InvoiceNumber = first.InvoiceNumber; sample.Status = first.Status; sample.CreatedDate = first.CreatedDate;
            sample.EvidenceKinds = first.EvidenceKinds; sample.ItemsJson = first.ItemsJson; sample.Risk = first.Risk; sample.DocumentType = first.DocumentType;
            sample.DateFrom = first.DateFrom; sample.DateTo = first.DateTo;
            // Migration có thể đã tạo hóa đơn từ dữ liệu mẫu cũ: thay bằng hóa đơn khớp số liệu mới.
            context.ExpenseInvoices.RemoveRange(context.ExpenseInvoices.Where(i => i.ExpenseId == sample.Id));
            sample.Invoices.Add(InvoiceOf(sample));
        }
        context.Expenses.AddRange(demo);
        await context.SaveChangesAsync();
    }
}