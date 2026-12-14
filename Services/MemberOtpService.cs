using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Caching.Memory;
using Wigo.Services.Sms;

namespace Wigo.Services;

public record OtpRequestResult(bool Ok, string? Error, int ResendInSeconds, string? DevCode = null);
public record OtpVerifyResult(bool Ok, string? Error);

/// <summary>
/// Phone-number sign-in for project members: 6-digit OTP by SMS.
///   • code valid 5 minutes, stored only as a hash, max 5 wrong tries
///   • resend after 60 s, max 5 SMS per phone and 15 per IP address per hour
/// State lives in IMemoryCache (single server). Use a distributed cache if you run several instances.
/// </summary>
public interface IMemberOtpService
{
    /// <summary>Normalises "+84 768 738 714", "84768738714", "768738714" → "0768738714"; null if not a Vietnamese mobile number.</summary>
    string? NormalizePhone(string? input);
    string Mask(string phone);
    Task<OtpRequestResult> RequestAsync(string phone, string? ip);
    OtpVerifyResult Verify(string phone, string code);
    /// <summary>Seconds until the code for this phone can be resent (0 = now).</summary>
    int ResendIn(string phone);
}

public class MemberOtpService : IMemberOtpService
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan Cooldown = TimeSpan.FromSeconds(60);
    private const int MaxAttempts = 5;
    private const int MaxSendsPerPhonePerHour = 5;
    private const int MaxSendsPerIpPerHour = 15;

    private readonly IMemoryCache _cache;
    private readonly ISmsSender _sms;
    private readonly IConfiguration _config;
    private readonly IWebHostEnvironment _env;

    public MemberOtpService(IMemoryCache cache, ISmsSender sms, IConfiguration config, IWebHostEnvironment env)
    {
        _cache = cache;
        _sms = sms;
        _config = config;
        _env = env;
    }

    private sealed class Entry
    {
        public string Hash = string.Empty;
        public DateTime ExpiresAt;
        public DateTime SentAt;
        public int Attempts;
    }

    public string? NormalizePhone(string? input)
    {
        var digits = Regex.Replace(input ?? string.Empty, @"\D", "");
        if (digits.StartsWith("84") && digits.Length == 11) digits = "0" + digits[2..];
        else if (digits.Length == 9) digits = "0" + digits;
        return Regex.IsMatch(digits, @"^0(3|5|7|8|9)\d{8}$") ? digits : null;
    }

    public string Mask(string phone) => phone.Length < 7 ? phone : $"{phone[..4]} ••• {phone[^3..]}";

    private static string Hash(string phone, string code) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"wigo-otp:{phone}:{code}")));

    private bool Throttled(string key, int max)
    {
        var count = _cache.GetOrCreate(key, e => { e.AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(1); return new int[1]; })!;
        if (count[0] >= max) return true;
        count[0]++;
        return false;
    }

    public int ResendIn(string phone) =>
        _cache.TryGetValue<Entry>("otp:" + phone, out var e) && e != null
            ? Math.Max(0, (int)Math.Ceiling((e.SentAt + Cooldown - DateTime.UtcNow).TotalSeconds))
            : 0;

    public async Task<OtpRequestResult> RequestAsync(string phone, string? ip)
    {
        var wait = ResendIn(phone);
        if (wait > 0) return new OtpRequestResult(false, $"Vui lòng chờ {wait} giây trước khi gửi lại mã.", wait);
        if (Throttled("otp-phone:" + phone, MaxSendsPerPhonePerHour) || (ip != null && Throttled("otp-ip:" + ip, MaxSendsPerIpPerHour)))
            return new OtpRequestResult(false, "Bạn đã yêu cầu quá nhiều mã. Vui lòng thử lại sau 1 giờ.", 0);

        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        var message = (_config["Sms:OtpTemplate"] ?? "Ma xac thuc WIGO cua ban la {code}. Ma co hieu luc trong 5 phut. Khong chia se ma nay cho bat ky ai.")
            .Replace("{code}", code);
        var sent = await _sms.SendAsync(phone, message);
        if (!sent.Ok) return new OtpRequestResult(false, "Chưa gửi được mã OTP. Vui lòng thử lại sau ít phút.", 0);

        var now = DateTime.UtcNow;
        _cache.Set("otp:" + phone, new Entry { Hash = Hash(phone, code), ExpiresAt = now + Lifetime, SentAt = now }, Lifetime);

        var showCode = _sms.Provider == "Log" && (_env.IsDevelopment() || _config.GetValue<bool>("Sms:ShowCodeOnScreen"));
        return new OtpRequestResult(true, null, (int)Cooldown.TotalSeconds, showCode ? code : null);
    }

    public OtpVerifyResult Verify(string phone, string code)
    {
        code = Regex.Replace(code ?? string.Empty, @"\D", "");
        if (!_cache.TryGetValue<Entry>("otp:" + phone, out var entry) || entry == null || entry.ExpiresAt < DateTime.UtcNow)
            return new OtpVerifyResult(false, "Mã OTP đã hết hạn. Vui lòng gửi lại mã mới.");
        if (entry.Attempts >= MaxAttempts)
        {
            _cache.Remove("otp:" + phone);
            return new OtpVerifyResult(false, "Bạn đã nhập sai quá nhiều lần. Vui lòng gửi lại mã mới.");
        }
        var ok = code.Length == 6 && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(entry.Hash), Encoding.ASCII.GetBytes(Hash(phone, code)));
        if (!ok)
        {
            entry.Attempts++;
            var left = MaxAttempts - entry.Attempts;
            return new OtpVerifyResult(false, left > 0 ? $"Mã OTP không đúng. Bạn còn {left} lần thử." : "Bạn đã nhập sai quá nhiều lần. Vui lòng gửi lại mã mới.");
        }
        _cache.Remove("otp:" + phone);
        return new OtpVerifyResult(true, null);
    }
}
