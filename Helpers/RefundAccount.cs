using Microsoft.AspNetCore.Http;
using Wigo.Services;

namespace Wigo.Helpers;

/// <summary>Tài khoản nhận hoàn tiền đã kiểm tra (1w30; dùng chung cho thành viên ứng trước và người ngoài).</summary>
public sealed record RefundAccountData(string BankBin, string BankName, string AccountNumber, string AccountName);

/// <summary>Kiểm tra thông tin nhận hoàn tiền và ảnh mã QR tài khoản. Không ghi gì vào DB.</summary>
public static class RefundAccount
{
    /// <summary>Ngân hàng, số tài khoản, chủ tài khoản: bắt buộc cả ba.</summary>
    public static (RefundAccountData? Data, string? Error) Validate(string? bankBin, string? accountNumber, string? accountName)
    {
        var bank = VietQr.FindBank(bankBin?.Trim());
        if (bank == null) return (null, "Vui lòng chọn ngân hàng nhận hoàn tiền.");
        var number = VietQr.NormalizeAccountNumber(accountNumber);
        if (number == null) return (null, "Số tài khoản chỉ gồm chữ số, từ 6 đến 19 chữ số.");
        var holder = VietQr.NormalizeAccountName(accountName);
        if (holder == null) return (null, "Tên chủ tài khoản chỉ gồm chữ cái và khoảng trắng (viết hoa không dấu, ví dụ NGUYEN VAN A).");
        return (new RefundAccountData(bank.Bin, bank.ShortName, number, holder), null);
    }

    /// <summary>Đọc ảnh mã QR tài khoản (để điền sẵn form). Ok=false kèm lỗi khi không phải ảnh / không đọc được.</summary>
    public static async Task<(bool Ok, string? Error, VietQrAccount? Account)> DecodeAsync(IFormFile? file, CancellationToken ct = default)
    {
        if (file == null || file.Length == 0) return (false, "Vui lòng chọn ảnh mã QR.", null);
        if (file.Length > QrImageReader.MaxBytes) return (false, "Ảnh lớn hơn 8 MB, hãy chọn ảnh nhỏ hơn.", null);
        await using var s = file.OpenReadStream();
        using var ms = new MemoryStream();
        await s.CopyToAsync(ms, ct);
        ms.Position = 0;
        var (status, text, _) = await QrImageReader.ReadAsync(ms, ct);
        if (status == QrImageReader.Status.NotImage) return (false, "File không phải ảnh hợp lệ. Hãy chọn ảnh PNG hoặc JPG.", null);
        var account = status == QrImageReader.Status.Ok ? VietQr.Parse(text) : null;
        if (account == null) return (false, "Không đọc được mã QR, hãy nhập số tài khoản.", null);
        return (true, account.CrcValid ? null : "Mã QR có thể bị lỗi, hãy kiểm tra lại số tài khoản.", account);
    }

    /// <summary>Ảnh QR gửi kèm khi nộp (không bắt buộc): phải là ảnh thật; đọc được thì phải khớp ngân hàng + số tài khoản đã khai.
    /// Trả Bytes = null khi không có file. Chưa ghi ra đĩa.</summary>
    public static async Task<(byte[]? Bytes, string? Ext, string? Error)> ReadAttachedQrAsync(IFormFile? qr, string bankBin, string accountNumber, CancellationToken ct = default)
    {
        if (qr is not { Length: > 0 }) return (null, null, null);
        if (qr.Length > QrImageReader.MaxBytes) return (null, null, "Ảnh QR lớn hơn 8 MB.");
        await using var s = qr.OpenReadStream();
        using var ms = new MemoryStream();
        await s.CopyToAsync(ms, ct);
        ms.Position = 0;
        var (status, text, ext) = await QrImageReader.ReadAsync(ms, ct);
        if (status == QrImageReader.Status.NotImage) return (null, null, "Ảnh QR tài khoản không phải ảnh hợp lệ.");
        if (status == QrImageReader.Status.Ok && VietQr.Parse(text) is { } parsed
            && (parsed.Bin != bankBin || parsed.AccountNumber != accountNumber))
            return (null, null, "Ngân hàng hoặc số tài khoản không khớp mã QR đã tải lên. Hãy sửa lại cho khớp hoặc bỏ ảnh QR.");
        return (ms.ToArray(), ext, null);
    }

    /// <summary>Ghi ảnh QR vào /uploads/refund-qr/ với tên ngẫu nhiên; trả URL dạng /uploads/refund-qr/xxx.png.</summary>
    public static async Task<string> SaveQrAsync(byte[] bytes, string ext, string webRootPath)
    {
        // Tên ngẫu nhiên (không theo nội dung): ảnh QR chứa số tài khoản, không để đoán được tên file từ chính ảnh.
        var folder = Path.Combine(webRootPath, "uploads", "refund-qr");
        Directory.CreateDirectory(folder);
        var stored = Guid.NewGuid().ToString("N") + ext;
        await File.WriteAllBytesAsync(Path.Combine(folder, stored), bytes);
        return $"/uploads/refund-qr/{stored}";
    }
}
