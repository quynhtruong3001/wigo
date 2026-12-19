namespace Wigo.ViewModels;

using Wigo.Models;

/// <summary>Một dự án trong danh sách của nhà tài trợ (trang /Sponsor).</summary>
public class SponsorProjectCard
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Period { get; set; } = string.Empty;
    public List<string> SourceNames { get; set; } = new();
}

/// <summary>Nguồn tài trợ của nhà tài trợ: Đã góp = FundingSource.Amount, Đã chi = chi đã ghi sổ từ nguồn đó.</summary>
public class SponsorSourceRow
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public decimal Contributed { get; set; }
    public decimal Spent { get; set; }
    public decimal Remaining => Contributed - Spent;
}

/// <summary>Một dòng dòng tiền của dự án; không chứa tên người nộp, chứng từ gốc hay thông tin hoàn tiền.</summary>
public class SponsorFlowRow
{
    public int ExpenseId { get; set; }
    public string Code { get; set; } = string.Empty;
    public DateTime Date { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string? Vendor { get; set; }
    public decimal Amount { get; set; }
    public bool IsIncome { get; set; }
    public string FundingSource { get; set; } = string.Empty;
    public bool IsMine { get; set; }
    /// <summary>Chứng từ đã che: (id bản che, số trang).</summary>
    public List<(int RedactionId, int Pages)> Evidence { get; set; } = new();
    public bool EvidencePending { get; set; }
}

public class SponsorBenefitRow
{
    public int Id { get; set; }
    public int SourceId { get; set; }
    public string SourceName { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public DateTime? DueDate { get; set; }
    public string Status { get; set; } = SponsorBenefit.Planned;
    public bool IsDone => Status == SponsorBenefit.Done;
    public List<string> ProofFiles { get; set; } = new();
    public int ProofCount => ProofFiles.Count;
    public List<bool> ProofIsPdf { get; set; } = new();
    public string? ProofLink { get; set; }
    public bool IsPublic { get; set; }
}

public class SponsorContributionRow
{
    public int Id { get; set; }
    public int SourceId { get; set; }
    public string SourceName { get; set; } = string.Empty;
    public string SubmittedByName { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public DateTime TransferDate { get; set; }
    public int ProofCount { get; set; }
    public List<bool> ProofIsPdf { get; set; } = new();
    public string? Note { get; set; }
    public string Status { get; set; } = SponsorContribution.Pending;
    public string? ReviewedByName { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public string? RejectReason { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class SponsorQuestionRow
{
    public int Id { get; set; }
    public int ExpenseId { get; set; }
    public string ExpenseCode { get; set; } = string.Empty;
    public string ExpenseTitle { get; set; } = string.Empty;
    public decimal ExpenseAmount { get; set; }
    public string AskerName { get; set; } = string.Empty;
    public string Question { get; set; } = string.Empty;
    public string? Answer { get; set; }
    public string? AnsweredByName { get; set; }
    public DateTime AskedAt { get; set; }
    public DateTime? AnsweredAt { get; set; }
}

public class SponsorNoticeRow
{
    public string Title { get; set; } = string.Empty;
    public string? Message { get; set; }
    public DateTime At { get; set; }
    public bool IsRead { get; set; }
}

/// <summary>Trang tổng hợp của nhà tài trợ cho một dự án.</summary>
public class SponsorDashboardVm
{
    public int ProjectId { get; set; }
    public string ProjectName { get; set; } = string.Empty;
    public string Organization { get; set; } = string.Empty;
    public string Period { get; set; } = string.Empty;
    public bool PublicEnabled { get; set; }
    public string? PublicToken { get; set; }
    // Tổng toàn dự án (cùng công thức với WigoUiService.MapProject).
    public decimal Received { get; set; }
    public decimal Spent { get; set; }
    public decimal Balance => Received - Spent;
    public List<SponsorSourceRow> MySources { get; set; } = new();
    public decimal MyContributed => MySources.Sum(s => s.Contributed);
    public decimal MySpent => MySources.Sum(s => s.Spent);
    public bool MineOnly { get; set; }
    public List<SponsorFlowRow> Flow { get; set; } = new();
    public int FlowTotal { get; set; }
    public const int FlowCap = 200;
    public List<SponsorBenefitRow> Benefits { get; set; } = new();
    public List<SponsorContributionRow> Contributions { get; set; } = new();
    public List<SponsorQuestionRow> Questions { get; set; } = new();
    public List<SponsorNoticeRow> Notices { get; set; } = new();
}

/// <summary>Thành viên nhà tài trợ và các nguồn họ đại diện (trang quản lý).</summary>
public class SponsorMemberRow
{
    public int MemberId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Contact { get; set; } = string.Empty;
    public bool IsDisabled { get; set; }
    public HashSet<int> SourceIds { get; set; } = new();
}

/// <summary>Trang quản lý "Nhà tài trợ" của dự án (Trưởng dự án / Người duyệt).</summary>
public class SponsorManageVm
{
    public WigoProject Project { get; set; } = new();
    public string Role { get; set; } = WigoRoles.Approver;
    public List<SponsorMemberRow> Members { get; set; } = new();
    public List<SponsorBenefitRow> Benefits { get; set; } = new();
    public List<SponsorContributionRow> Contributions { get; set; } = new();
    public List<SponsorQuestionRow> Questions { get; set; } = new();
    public int PendingContributions => Contributions.Count(c => c.Status == SponsorContribution.Pending);
    public int UnansweredQuestions => Questions.Count(q => q.Answer == null);
    public bool PortalBenefitsOn { get; set; }
}

/// <summary>Quyền lợi công khai trên cổng minh bạch.</summary>
public class PublicBenefitRow
{
    public int Id { get; set; }
    public string SourceName { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool IsDone { get; set; }
    public DateTime? DueDate { get; set; }
    public List<bool> ProofIsPdf { get; set; } = new();
    public string? ProofLink { get; set; }
}
