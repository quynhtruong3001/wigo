namespace Wigo.Data;

using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Wigo.Models;
using Wigo.Models.Enums;

public class WigoDbContext : IdentityDbContext<User>
{
    public WigoDbContext(DbContextOptions<WigoDbContext> options)
        : base(options)
    {
    }

    public DbSet<Project> Projects { get; set; } = null!;
    public DbSet<Expense> Expenses { get; set; } = null!;
    public DbSet<TrackingToken> TrackingTokens { get; set; } = null!;
    public DbSet<Report> Reports { get; set; } = null!;
    public DbSet<BudgetCategory> BudgetCategories { get; set; } = null!;
    public DbSet<FundingSource> FundingSources { get; set; } = null!;
    public DbSet<AuditLog> AuditLogs { get; set; } = null!;
    public DbSet<LeadNotification> LeadNotifications { get; set; } = null!;
    public DbSet<ProjectMember> ProjectMembers { get; set; } = null!;
    public DbSet<ProjectInvite> ProjectInvites { get; set; } = null!;
    public DbSet<ProjectJoinRequest> ProjectJoinRequests { get; set; } = null!;
    public DbSet<ProjectSubmitLink> ProjectSubmitLinks { get; set; } = null!;
    public DbSet<OrganizationProfile> OrganizationProfiles { get; set; } = null!;
    public DbSet<AppSetting> AppSettings { get; set; } = null!;
    public DbSet<OcrTestSample> OcrTestSamples { get; set; } = null!;
    public DbSet<OcrTestRun> OcrTestRuns { get; set; } = null!;
    public DbSet<OcrTestResult> OcrTestResults { get; set; } = null!;

    public DbSet<ExpenseInvoice> ExpenseInvoices { get; set; } = null!;
    public DbSet<ExpenseTransfer> ExpenseTransfers { get; set; } = null!;
    public DbSet<ExpenseDraft> ExpenseDrafts { get; set; } = null!;
    public DbSet<OcrCacheEntry> OcrCacheEntries { get; set; } = null!;
    public DbSet<DocumentCheck> DocumentChecks { get; set; } = null!;
    public DbSet<EvidenceRedaction> EvidenceRedactions { get; set; } = null!;
    public DbSet<ExpenseRefund> ExpenseRefunds { get; set; } = null!;
    public DbSet<SponsorSourceLink> SponsorSourceLinks { get; set; } = null!;
    public DbSet<SponsorBenefit> SponsorBenefits { get; set; } = null!;
    public DbSet<SponsorContribution> SponsorContributions { get; set; } = null!;
    public DbSet<SponsorQuestion> SponsorQuestions { get; set; } = null!;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<AppSetting>().ToTable("AppSettings");
        modelBuilder.Entity<OcrCacheEntry>().HasIndex(c => new { c.ImageSha256, c.ModelKey }).IsUnique();
        modelBuilder.Entity<DocumentCheck>().HasIndex(c => new { c.FileSha256, c.ModelId }).IsUnique();
        modelBuilder.Entity<ExpenseDraft>().HasIndex(d => new { d.UserId, d.UpdatedAt });
        modelBuilder.Entity<ExpenseDraft>().HasOne(d => d.Project).WithMany()
            .HasForeignKey(d => d.ProjectId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<OcrTestResult>().HasIndex(r => new { r.RunId, r.SampleId, r.ModelKey }).IsUnique();
        modelBuilder.Entity<OcrTestResult>().HasOne(r => r.Run).WithMany(r => r.Results)
            .HasForeignKey(r => r.RunId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<OcrTestResult>().HasOne(r => r.Sample).WithMany()
            .HasForeignKey(r => r.SampleId).OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<Expense>().Property(e => e.Amount).HasPrecision(18, 2);
        modelBuilder.Entity<Expense>().HasIndex(e => new { e.ProjectId, e.DateTo });
        modelBuilder.Entity<ExpenseInvoice>().HasOne(i => i.Expense).WithMany(e => e.Invoices)
            .HasForeignKey(i => i.ExpenseId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<ExpenseInvoice>().HasIndex(i => new { i.ExpenseId, i.SortOrder });
        modelBuilder.Entity<ExpenseTransfer>().HasOne(t => t.Expense).WithMany(e => e.Transfers)
            .HasForeignKey(t => t.ExpenseId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<ExpenseTransfer>().HasIndex(t => new { t.ExpenseId, t.SortOrder });
        modelBuilder.Entity<Project>().Property(p => p.Budget).HasPrecision(18, 2);

        modelBuilder.Entity<TrackingToken>().HasIndex(t => t.Token).IsUnique();

        modelBuilder.Entity<Project>()
            .HasOne(p => p.CreatedByUser)
            .WithMany()
            .HasForeignKey(p => p.CreatedByUserId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<Expense>()
            .HasOne(e => e.Project)
            .WithMany(p => p.Expenses)
            .HasForeignKey(e => e.ProjectId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<Expense>()
            .HasOne(e => e.CreatedByUser)
            .WithMany()
            .HasForeignKey(e => e.CreatedByUserId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<TrackingToken>()
            .HasOne(t => t.User)
            .WithMany()
            .HasForeignKey(t => t.UserId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<TrackingToken>()
            .HasOne(t => t.Expense)
            .WithMany()
            .HasForeignKey(t => t.ExpenseId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<Report>()
            .HasOne(r => r.GeneratedByUser)
            .WithMany()
            .HasForeignKey(r => r.GeneratedByUserId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<Report>()
            .Property(r => r.Parameters)
            .HasColumnType("nvarchar(MAX)");

        modelBuilder.Entity<BudgetCategory>()
            .HasOne(c => c.Project)
            .WithMany(p => p.Categories)
            .HasForeignKey(c => c.ProjectId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<FundingSource>()
            .HasOne(f => f.Project)
            .WithMany(p => p.FundingSources)
            .HasForeignKey(f => f.ProjectId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<Project>().Property(p => p.Organization).HasDefaultValue("Nhóm Nắng Ấm");

        modelBuilder.Entity<ProjectMember>()
            .HasOne(m => m.Project)
            .WithMany(p => p.Members)
            .HasForeignKey(m => m.ProjectId)
            .OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<ProjectMember>()
            .HasOne(m => m.User)
            .WithMany()
            .HasForeignKey(m => m.UserId)
            .OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<ProjectMember>().HasIndex(m => new { m.ProjectId, m.Email }).IsUnique().HasFilter("[Email] IS NOT NULL");
        modelBuilder.Entity<ProjectMember>().HasIndex(m => new { m.ProjectId, m.UserId }).IsUnique().HasFilter("[UserId] IS NOT NULL");
        modelBuilder.Entity<ProjectMember>().HasIndex(m => m.UserId);
        modelBuilder.Entity<ProjectMember>().Property(m => m.Status).HasDefaultValue(ProjectMember.StatusActive);

        // 1w1 đợt D: link mời + yêu cầu tham gia.
        modelBuilder.Entity<ProjectInvite>()
            .HasOne(i => i.Project).WithMany().HasForeignKey(i => i.ProjectId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<ProjectInvite>().HasIndex(i => i.Token).IsUnique();
        modelBuilder.Entity<ProjectInvite>().HasIndex(i => i.ProjectId);
        modelBuilder.Entity<ProjectJoinRequest>()
            .HasOne(r => r.Project).WithMany().HasForeignKey(r => r.ProjectId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<ProjectJoinRequest>()
            .HasOne(r => r.User).WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
        // NoAction (không SetNull): Project → Invite → Request và Project → Request cùng cascade sẽ bị SQL Server từ chối ("multiple cascade paths").
        modelBuilder.Entity<ProjectJoinRequest>()
            .HasOne(r => r.Invite).WithMany().HasForeignKey(r => r.InviteId).OnDelete(DeleteBehavior.NoAction);
        modelBuilder.Entity<ProjectJoinRequest>().HasIndex(r => new { r.ProjectId, r.Status });
        modelBuilder.Entity<ProjectJoinRequest>().HasIndex(r => new { r.ProjectId, r.UserId }).IsUnique().HasFilter("[Status] = 'pending'");
        // 1w1 đợt E: link nộp chứng từ ngắn hạn cho người ngoài. Expense → link dùng NoAction (không SetNull): Project → Expense và Project → Link cùng cascade,
        // SQL Server từ chối nhiều đường cascade; link chỉ bị xóa khi cả dự án (và các giao dịch của nó) bị xóa nên không mất ngữ nghĩa.
        modelBuilder.Entity<ProjectSubmitLink>()
            .HasOne(l => l.Project).WithMany().HasForeignKey(l => l.ProjectId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<ProjectSubmitLink>().HasIndex(l => l.Token).IsUnique();
        modelBuilder.Entity<ProjectSubmitLink>().HasIndex(l => l.ProjectId);
        modelBuilder.Entity<Expense>()
            .HasOne<ProjectSubmitLink>().WithMany().HasForeignKey(e => e.SubmitLinkId).OnDelete(DeleteBehavior.NoAction);
        modelBuilder.Entity<Expense>().HasIndex(e => new { e.SubmitLinkId, e.SubmitterPhone });
        modelBuilder.Entity<AuditLog>().HasIndex(a => new { a.ProjectId, a.CreatedAt });
        modelBuilder.Entity<AuditLog>().HasIndex(a => a.ExpenseId);
        modelBuilder.Entity<LeadNotification>().HasIndex(n => new { n.ProjectId, n.ReadAt });
        modelBuilder.Entity<Project>().Property(p => p.ApprovalThreshold).HasDefaultValue(5_000_000m);

        // 1w31: che thông tin chứng từ trước khi lên cổng minh bạch + link cổng theo mã ngẫu nhiên.
        modelBuilder.Entity<EvidenceRedaction>()
            .HasOne(r => r.Expense).WithMany(e => e.Redactions)
            .HasForeignKey(r => r.ExpenseId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<EvidenceRedaction>().HasIndex(r => new { r.ExpenseId, r.SourceUrl }).IsUnique();
        modelBuilder.Entity<EvidenceRedaction>().HasIndex(r => r.Status);
        modelBuilder.Entity<Project>().HasIndex(p => p.PublicToken).IsUnique().HasFilter("[PublicToken] IS NOT NULL");

        // 1w30: các lần hoàn tiền của một giao dịch; xóa giao dịch thì xóa theo (file chứng từ hoàn tiền do service dọn).
        modelBuilder.Entity<ExpenseRefund>().HasOne(r => r.Expense).WithMany(e => e.Refunds)
            .HasForeignKey(r => r.ExpenseId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<ExpenseRefund>().HasIndex(r => r.ExpenseId);

        // 1w32: tài khoản nhà tài trợ. Liên kết → thành viên cascade; mọi khóa ngoại tới nguồn / giao dịch dùng NoAction vì Project đã cascade tới chúng (tránh "multiple cascade paths").
        modelBuilder.Entity<SponsorSourceLink>().HasOne(l => l.Member).WithMany().HasForeignKey(l => l.ProjectMemberId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<SponsorSourceLink>().HasOne(l => l.Source).WithMany().HasForeignKey(l => l.FundingSourceId).OnDelete(DeleteBehavior.NoAction);
        modelBuilder.Entity<SponsorSourceLink>().HasIndex(l => new { l.ProjectMemberId, l.FundingSourceId }).IsUnique();
        modelBuilder.Entity<SponsorSourceLink>().HasIndex(l => l.FundingSourceId);
        modelBuilder.Entity<SponsorBenefit>().HasOne(b => b.Project).WithMany().HasForeignKey(b => b.ProjectId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<SponsorBenefit>().HasOne(b => b.Source).WithMany().HasForeignKey(b => b.FundingSourceId).OnDelete(DeleteBehavior.NoAction);
        modelBuilder.Entity<SponsorBenefit>().HasIndex(b => new { b.ProjectId, b.FundingSourceId });
        modelBuilder.Entity<SponsorContribution>().HasOne(c => c.Project).WithMany().HasForeignKey(c => c.ProjectId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<SponsorContribution>().HasOne(c => c.Source).WithMany().HasForeignKey(c => c.FundingSourceId).OnDelete(DeleteBehavior.NoAction);
        modelBuilder.Entity<SponsorContribution>().HasIndex(c => new { c.ProjectId, c.Status });
        modelBuilder.Entity<SponsorQuestion>().HasOne(q => q.Project).WithMany().HasForeignKey(q => q.ProjectId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<SponsorQuestion>().HasOne(q => q.Expense).WithMany().HasForeignKey(q => q.ExpenseId).OnDelete(DeleteBehavior.NoAction);
        modelBuilder.Entity<SponsorQuestion>().HasIndex(q => new { q.ProjectId, q.AnsweredAt });
        modelBuilder.Entity<LeadNotification>().HasIndex(n => n.TargetUserId);

        SeedData(modelBuilder);
    }

    private void SeedData(ModelBuilder modelBuilder)
    {
        var now = new DateTime(2026, 11, 4, 12, 0, 0, DateTimeKind.Utc);

        modelBuilder.Entity<Project>().HasData(new Project
        {
            Id = 1,
            Name = "ttce-2026 – Trung thu cho em 2026",
            Budget = 50000000,
            Status = ProjectStatus.Active,
            CreatedDate = now,
            CreatedByUserId = null
        });

        modelBuilder.Entity<Expense>().HasData(new Expense
        {
            Id = 1,
            ProjectId = 1,
            Amount = 125000,
            Currency = "VNĐ",
            Description = "Sample pending expense",
            Status = ExpenseStatus.Pending,
            CreatedDate = now,
            CreatedByUserId = null
        });

        modelBuilder.Entity<TrackingToken>().HasData(new TrackingToken
        {
            Id = 1,
            Token = "tk_7R2K9M",
            UserId = null,
            ExpenseId = 1,
            ExpiresAt = now.AddDays(1),
            UsedAt = null
        });
    }
}
