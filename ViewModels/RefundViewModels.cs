using Wigo.Helpers;

namespace Wigo.ViewModels;

/// <summary>Một lần hoàn tiền đã ghi nhận.</summary>
public class WigoRefundPayment
{
    public int Id { get; set; }
    public decimal Amount { get; set; }
    public DateTime PaidOn { get; set; }            // ngày chuyển khoản (giờ địa phương)
    public string? Note { get; set; }
    public string ByName { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }         // giờ địa phương
}

/// <summary>Một dòng của trang "Hoàn tiền" theo dự án.</summary>
public class WigoRefundQueueRow
{
    public int ExpenseId { get; set; }
    public string Code { get; set; } = string.Empty;      // UII-0012
    public string SubmitterName { get; set; } = string.Empty;
    public bool IsGuest { get; set; }
    public string? LinkLabel { get; set; }
    public string? Description { get; set; }
    public decimal Amount { get; set; }
    public decimal Refunded { get; set; }
    public decimal Remaining { get; set; }
    public string Status { get; set; } = RefundRules.None;
    public DateTime? ReviewedAt { get; set; }             // giờ địa phương
    public string BankName { get; set; } = string.Empty;
    public string AccountNumberMasked { get; set; } = string.Empty;
}

public class WigoRefundQueueVm
{
    public WigoProject Project { get; set; } = null!;
    public string Role { get; set; } = "";
    public string Filter { get; set; } = "open";
    public List<WigoRefundQueueRow> Rows { get; set; } = new();
    public Dictionary<string, int> Counts { get; set; } = new();   // theo RefundRules.*
}
