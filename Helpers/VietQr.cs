using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Wigo.Helpers;

/// <summary>Một ngân hàng trong danh sách VietQR tĩnh: mã BIN 6 số, tên ngắn, tên đầy đủ.</summary>
public record VietQrBank(string Bin, string ShortName, string FullName);

/// <summary>Kết quả đọc một mã QR VietQR / NAPAS 247 chuyển tới tài khoản.</summary>
public record VietQrAccount(string Bin, string AccountNumber, string? AccountName, bool CrcValid);

/// <summary>
/// 1w1 đợt E: danh sách ngân hàng VietQR (tĩnh, không gọi dịch vụ ngoài), đọc mã QR EMVCo/VietQR và chuẩn hóa dữ liệu nhận hoàn tiền.
/// Danh sách BIN đối chiếu ngày 19/12/2026 với danh sách chính thức https://api.vietqr.io/v2/banks (78 mục): 50 BIN cũ đều đúng,
/// đổi tên hiển thị của 970406 (DongA Bank → Vikki) và 970454 (BVBank → Viet Capital Bank), thêm 7 mục (KBank, MoMo, ZaloPay, TNEX, HSBC, Kookmin x2).
/// Cần rà lại định kỳ (ngân hàng đổi tên, sáp nhập). Kết quả: docs/notes/doi-chieu-bin-vietqr.md.
/// </summary>
public static class VietQr
{
    public static readonly IReadOnlyList<VietQrBank> Banks = new VietQrBank[]
    {
        new("970436", "Vietcombank", "Ngân hàng TMCP Ngoại thương Việt Nam"),
        new("970415", "VietinBank", "Ngân hàng TMCP Công thương Việt Nam"),
        new("970418", "BIDV", "Ngân hàng TMCP Đầu tư và Phát triển Việt Nam"),
        new("970405", "Agribank", "Ngân hàng Nông nghiệp và Phát triển Nông thôn Việt Nam"),
        new("970422", "MB Bank", "Ngân hàng TMCP Quân đội"),
        new("970407", "Techcombank", "Ngân hàng TMCP Kỹ thương Việt Nam"),
        new("970416", "ACB", "Ngân hàng TMCP Á Châu"),
        new("970432", "VPBank", "Ngân hàng TMCP Việt Nam Thịnh Vượng"),
        new("970423", "TPBank", "Ngân hàng TMCP Tiên Phong"),
        new("970403", "Sacombank", "Ngân hàng TMCP Sài Gòn Thương Tín"),
        new("970437", "HDBank", "Ngân hàng TMCP Phát triển Thành phố Hồ Chí Minh"),
        new("970441", "VIB", "Ngân hàng TMCP Quốc tế Việt Nam"),
        new("970443", "SHB", "Ngân hàng TMCP Sài Gòn - Hà Nội"),
        new("970431", "Eximbank", "Ngân hàng TMCP Xuất Nhập khẩu Việt Nam"),
        new("970426", "MSB", "Ngân hàng TMCP Hàng Hải Việt Nam"),
        new("970448", "OCB", "Ngân hàng TMCP Phương Đông"),
        new("970429", "SCB", "Ngân hàng TMCP Sài Gòn"),
        new("970440", "SeABank", "Ngân hàng TMCP Đông Nam Á"),
        new("970449", "LPBank", "Ngân hàng TMCP Lộc Phát Việt Nam (LienVietPostBank)"),
        new("970412", "PVcomBank", "Ngân hàng TMCP Đại chúng Việt Nam"),
        new("970425", "ABBANK", "Ngân hàng TMCP An Bình"),
        new("970428", "Nam A Bank", "Ngân hàng TMCP Nam Á"),
        new("970438", "BaoViet Bank", "Ngân hàng TMCP Bảo Việt"),
        new("970433", "VietBank", "Ngân hàng TMCP Việt Nam Thương Tín"),
        new("970452", "KienLongBank", "Ngân hàng TMCP Kiên Long"),
        new("970419", "NCB", "Ngân hàng TMCP Quốc Dân"),
        new("970427", "VietABank", "Ngân hàng TMCP Việt Á"),
        new("970409", "BacABank", "Ngân hàng TMCP Bắc Á"),
        new("970406", "Vikki Bank", "Ngân hàng TNHH MTV số Vikki (trước đây là Ngân hàng TMCP Đông Á)"),
        new("970430", "PGBank", "Ngân hàng TMCP Thịnh vượng và Phát triển"),
        new("970454", "Viet Capital Bank", "Ngân hàng TMCP Bản Việt (BVBank)"),
        new("970400", "SaigonBank", "Ngân hàng TMCP Sài Gòn Công Thương"),
        new("970408", "GPBank", "Ngân hàng Thương mại TNHH MTV Dầu Khí Toàn Cầu"),
        new("970444", "CBBank", "Ngân hàng Thương mại TNHH MTV Xây dựng Việt Nam"),
        new("970414", "MBV", "Ngân hàng TNHH MTV Việt Nam Hiện Đại (Oceanbank)"),
        new("970446", "Co-opBank", "Ngân hàng Hợp tác xã Việt Nam"),
        new("970439", "Public Bank", "Ngân hàng TNHH MTV Public Việt Nam"),
        new("970434", "Indovina", "Ngân hàng TNHH Indovina"),
        new("970421", "VRB", "Ngân hàng Liên doanh Việt - Nga"),
        new("970457", "Woori Bank", "Ngân hàng TNHH MTV Woori Việt Nam"),
        new("970458", "UOB", "Ngân hàng TNHH MTV United Overseas Bank Việt Nam"),
        new("970424", "Shinhan Bank", "Ngân hàng TNHH MTV Shinhan Việt Nam"),
        new("970442", "Hong Leong", "Ngân hàng TNHH MTV Hong Leong Việt Nam"),
        new("422589", "CIMB", "Ngân hàng TNHH MTV CIMB Việt Nam"),
        new("970410", "Standard Chartered", "Ngân hàng TNHH MTV Standard Chartered Việt Nam"),
        new("546034", "CAKE", "Ngân hàng số CAKE by VPBank"),
        new("546035", "Ubank", "Ngân hàng số Ubank by VPBank"),
        new("963388", "Timo", "Ngân hàng số Timo (Bản Việt)"),
        new("971005", "Viettel Money", "Tổng Công ty Dịch vụ số Viettel (Viettel Money)"),
        new("971011", "VNPT Money", "Công ty VNPT Epay (VNPT Money)"),
        new("668888", "KBank", "Ngân hàng Đại chúng TNHH Kasikornbank"),
        new("971025", "MoMo", "CTCP Dịch Vụ Di Động Trực Tuyến (ví MoMo)"),
        new("971101", "ZaloPay", "Ví điện tử ZaloPay"),
        new("963326", "TNEX", "TNEX by MSB"),
        new("458761", "HSBC", "Ngân hàng TNHH MTV HSBC (Việt Nam)"),
        new("970462", "Kookmin Hà Nội", "Ngân hàng Kookmin - Chi nhánh Hà Nội"),
        new("970463", "Kookmin TP.HCM", "Ngân hàng Kookmin - Chi nhánh Thành phố Hồ Chí Minh"),
    };

    public static VietQrBank? FindBank(string? bin) => bin == null ? null : Banks.FirstOrDefault(b => b.Bin == bin);

    /// <summary>Tên hiển thị của ngân hàng; BIN lạ vẫn trả về một nhãn để người duyệt đối chiếu.</summary>
    public static string BankLabel(string? bin) => FindBank(bin)?.ShortName ?? (string.IsNullOrEmpty(bin) ? "Ngân hàng" : $"Ngân hàng (BIN {bin})");

    // ---------------------------------------------------------------- chuẩn hóa dữ liệu người nhập

    /// <summary>Số tài khoản chỉ gồm chữ số, 6 đến 19 ký tự (bỏ khoảng trắng và dấu gạch); null nếu sai định dạng.</summary>
    public static string? NormalizeAccountNumber(string? input)
    {
        var digits = Regex.Replace(input ?? string.Empty, @"[\s\-.]", "");
        return Regex.IsMatch(digits, @"^\d{6,19}$") ? digits : null;
    }

    /// <summary>Tên chủ tài khoản: bỏ dấu, viết hoa, chỉ chữ cái và khoảng trắng (2 đến 50 ký tự); null nếu không hợp lệ.</summary>
    public static string? NormalizeAccountName(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var sb = new StringBuilder();
        foreach (var ch in input.Trim().Replace('đ', 'd').Replace('Đ', 'D').Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(ch);
        }
        var name = Regex.Replace(sb.ToString().Normalize(NormalizationForm.FormC).ToUpperInvariant(), @"\s+", " ").Trim();
        return Regex.IsMatch(name, @"^[A-Z ]{2,50}$") && name.Replace(" ", "").Length >= 2 ? name : null;
    }

    /// <summary>Che số tài khoản (hoặc số điện thoại), chỉ giữ 4 số cuối: "••••1234".</summary>
    public static string Mask(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "—";
        return value.Length <= 4 ? new string('•', 4) : "••••" + value[^4..];
    }

    // ---------------------------------------------------------------- đọc mã QR VietQR (EMVCo)

    /// <summary>CRC-16/CCITT-FALSE (đa thức 0x1021, khởi tạo 0xFFFF) của chuỗi ASCII.</summary>
    public static ushort Crc16(string text)
    {
        ushort crc = 0xFFFF;
        foreach (var b in Encoding.UTF8.GetBytes(text))
        {
            crc ^= (ushort)(b << 8);
            for (var i = 0; i < 8; i++) crc = (crc & 0x8000) != 0 ? (ushort)((crc << 1) ^ 0x1021) : (ushort)(crc << 1);
        }
        return crc;
    }

    /// <summary>Tách chuỗi TLV của EMVCo (tag 2 ký tự + độ dài 2 chữ số + giá trị); null khi cấu trúc sai.</summary>
    private static Dictionary<string, string>? Tlv(string data)
    {
        var map = new Dictionary<string, string>();
        var i = 0;
        while (i < data.Length)
        {
            if (i + 4 > data.Length) return null;
            var tag = data.Substring(i, 2);
            if (!int.TryParse(data.AsSpan(i + 2, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var len)) return null;
            if (i + 4 + len > data.Length) return null;
            map[tag] = data.Substring(i + 4, len);
            i += 4 + len;
        }
        return map;
    }

    /// <summary>
    /// Đọc payload VietQR: tag 38 (Merchant Account Information NAPAS) → tag 01 (bên thụ hưởng) → 00 = BIN ngân hàng, 01 = số tài khoản;
    /// tag 59 = tên (nếu có). Kiểm CRC (tag 63). null khi không phải mã chuyển khoản NAPAS 247 tới tài khoản (ví dụ QR thẻ, QR không phải VietQR).
    /// Sai CRC không bị từ chối ở đây: <see cref="VietQrAccount.CrcValid"/> = false để nơi gọi quyết định (đợt E chỉ cảnh báo).
    /// </summary>
    public static VietQrAccount? Parse(string? payload)
    {
        if (string.IsNullOrWhiteSpace(payload)) return null;
        payload = payload.Trim();
        var root = Tlv(payload);
        if (root == null || !root.TryGetValue("38", out var t38)) return null;
        var crcValid = false;
        var crcAt = payload.LastIndexOf("6304", StringComparison.Ordinal);
        if (crcAt >= 0 && payload.Length == crcAt + 8)
            crcValid = string.Equals(Crc16(payload[..(crcAt + 4)]).ToString("X4"), payload[(crcAt + 4)..], StringComparison.OrdinalIgnoreCase);
        var merchant = Tlv(t38);
        if (merchant == null || !merchant.TryGetValue("01", out var t01)) return null;
        var party = Tlv(t01);
        if (party == null || !party.TryGetValue("00", out var bin) || !party.TryGetValue("01", out var account)) return null;
        if (merchant.TryGetValue("02", out var service) && service != "QRIBFTTA") return null;   // QRIBFTTC = số thẻ, không dùng để hoàn tiền
        if (!Regex.IsMatch(bin, @"^\d{6}$") || NormalizeAccountNumber(account) is not { } number) return null;
        string? name = null;
        if (root.TryGetValue("59", out var holder)) name = NormalizeAccountName(holder);
        return new VietQrAccount(bin, number, name, crcValid);
    }

    // ---- tạo mã QR VietQR (EMVCo) để chuyển khoản hoàn tiền

    /// <summary>
    /// Payload VietQR (NAPAS 247, chuyển tới số tài khoản) để app ngân hàng quét: số tiền và nội dung điền sẵn.
    /// addInfo chỉ nên là chữ ASCII không dấu, tối đa 25 ký tự (ví dụ "WIGO HOAN GD-12"). Trả null khi BIN/số tài khoản sai.
    /// </summary>
    public static string? BuildPayload(string? bin, string? accountNumber, decimal? amount, string? addInfo)
    {
        if (bin == null || !Regex.IsMatch(bin, @"^\d{6}$")) return null;
        if (NormalizeAccountNumber(accountNumber) is not { } number) return null;

        static string F(string tag, string value) => tag + value.Length.ToString("D2", CultureInfo.InvariantCulture) + value;

        var beneficiary = F("00", bin) + F("01", number);
        var merchant = F("00", "A000000727") + F("01", beneficiary) + F("02", "QRIBFTTA");
        var payload = F("00", "01") + F("01", amount > 0 ? "12" : "11") + F("38", merchant) + F("53", "704")
            + (amount > 0 ? F("54", decimal.Round(amount.Value, 0).ToString("0", CultureInfo.InvariantCulture)) : "")
            + F("58", "VN");

        if (!string.IsNullOrWhiteSpace(addInfo))
        {
            var sb = new StringBuilder();
            foreach (var ch in addInfo.Trim().Replace('đ', 'd').Replace('Đ', 'D').Normalize(NormalizationForm.FormD))
            {
                if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
                sb.Append(ch);
            }
            var info = Regex.Replace(sb.ToString(), @"[^A-Za-z0-9\- ]", "").Trim().ToUpperInvariant();
            info = Regex.Replace(info, @"\s+", " ");
            if (info.Length > 25) info = info[..25].Trim();
            if (info.Length > 0) payload += F("62", F("08", info));
        }

        payload += "6304";
        payload += Crc16(payload).ToString("X4");
        return payload;
    }
}
