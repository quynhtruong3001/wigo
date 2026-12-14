using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;

namespace Wigo.ViewModels;

public class ExpenseCreateViewModel
{
    public int ProjectId { get; set; } = 1;

    public string TransactionType { get; set; } = "chi"; // "chi" or "thu"

    public string? SenderName { get; set; }

    public string? PayerName { get; set; }

    public string? Activity { get; set; }

    public string? MerchantName { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập nội dung giao dịch.")]
    public string Description { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập số tiền.")]
    [Range(1, double.MaxValue, ErrorMessage = "Số tiền phải lớn hơn 0.")]
    public decimal Amount { get; set; }

    public string Currency { get; set; } = "VNĐ";

    public List<IFormFile>? ReceiptFile { get; set; }
}