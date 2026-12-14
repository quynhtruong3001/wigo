using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace Wigo.Services.Sms;

public record SmsSendResult(bool Ok, string? Error = null);

/// <summary>Sends one SMS. Phone is a Vietnamese local number (0xxxxxxxxx).</summary>
public interface ISmsSender
{
    /// <summary>"Esms" | "Twilio" | "Log"</summary>
    string Provider { get; }
    Task<SmsSendResult> SendAsync(string phone, string message, CancellationToken ct = default);
}

/// <summary>
/// No SMS provider: the message is written to the server log. In Development (or with
/// "Sms:ShowCodeOnScreen": true) the OTP is also shown on the login page so the flow can be tested.
/// </summary>
public class LogSmsSender : ISmsSender
{
    private readonly ILogger<LogSmsSender> _log;
    public LogSmsSender(ILogger<LogSmsSender> log) => _log = log;
    public string Provider => "Log";

    public Task<SmsSendResult> SendAsync(string phone, string message, CancellationToken ct = default)
    {
        _log.LogWarning("SMS (chưa cấu hình nhà cung cấp) tới {Phone}: {Message}", phone, message);
        return Task.FromResult(new SmsSendResult(true));
    }
}

/// <summary>
/// eSMS.vn.
///   SmsType "2" (default) — tin CSKH có Brandname: needs Sms:Esms:Brandname and a registered template
///                           (otherwise eSMS answers CodeResult 146).
///   SmsType "8"           — "Cố định giá rẻ": sent from an eSMS fixed number, no Brandname; good for testing/MVP.
/// Config: Sms:Esms:ApiKey, Sms:Esms:SecretKey, Sms:Esms:SmsType, Sms:Esms:Brandname, Sms:Esms:Sandbox (0/1).
/// </summary>
public class EsmsSmsSender : ISmsSender
{
    private const string Endpoint = "https://rest.esms.vn/MainService.svc/json/SendMultipleMessage_V4_post_json/";
    private readonly HttpClient _http;
    private readonly IConfiguration _config;
    private readonly ILogger<EsmsSmsSender> _log;

    public EsmsSmsSender(HttpClient http, IConfiguration config, ILogger<EsmsSmsSender> log)
    {
        _http = http;
        _config = config;
        _log = log;
    }

    public string Provider => "Esms";

    public async Task<SmsSendResult> SendAsync(string phone, string message, CancellationToken ct = default)
    {
        var smsType = string.IsNullOrWhiteSpace(_config["Sms:Esms:SmsType"]) ? "2" : _config["Sms:Esms:SmsType"]!.Trim();
        var body = new Dictionary<string, string>
        {
            ["ApiKey"] = _config["Sms:Esms:ApiKey"] ?? "",
            ["SecretKey"] = _config["Sms:Esms:SecretKey"] ?? "",
            ["Phone"] = phone,
            ["Content"] = message,
            ["SmsType"] = smsType,
            ["IsUnicode"] = "0",
            ["Sandbox"] = _config["Sms:Esms:Sandbox"] ?? "0",
            ["RequestId"] = Guid.NewGuid().ToString(),
        };
        if (smsType == "2") body["Brandname"] = _config["Sms:Esms:Brandname"] ?? "";
        try
        {
            using var res = await _http.PostAsJsonAsync(Endpoint, body, ct);
            var text = await res.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(text);
            var code = doc.RootElement.TryGetProperty("CodeResult", out var c) ? c.GetString() : null;
            if (code == "100") return new SmsSendResult(true);
            var error = doc.RootElement.TryGetProperty("ErrorMessage", out var e) ? e.GetString() : text;
            _log.LogError("eSMS từ chối gửi OTP tới {Phone}: {Code} {Error}", phone, code, error);
            return new SmsSendResult(false, $"eSMS: {code} {error}");
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Không gọi được eSMS");
            return new SmsSendResult(false, "Không kết nối được dịch vụ SMS.");
        }
    }
}

/// <summary>
/// Twilio Programmable SMS. Config: Sms:Twilio:AccountSid, Sms:Twilio:AuthToken and either
/// Sms:Twilio:From (a Twilio number) or Sms:Twilio:MessagingServiceSid.
/// </summary>
public class TwilioSmsSender : ISmsSender
{
    private readonly HttpClient _http;
    private readonly IConfiguration _config;
    private readonly ILogger<TwilioSmsSender> _log;

    public TwilioSmsSender(HttpClient http, IConfiguration config, ILogger<TwilioSmsSender> log)
    {
        _http = http;
        _config = config;
        _log = log;
    }

    public string Provider => "Twilio";

    public async Task<SmsSendResult> SendAsync(string phone, string message, CancellationToken ct = default)
    {
        var sid = _config["Sms:Twilio:AccountSid"] ?? "";
        var token = _config["Sms:Twilio:AuthToken"] ?? "";
        var form = new Dictionary<string, string> { ["To"] = "+84" + phone.TrimStart('0'), ["Body"] = message };
        var service = _config["Sms:Twilio:MessagingServiceSid"];
        if (!string.IsNullOrWhiteSpace(service)) form["MessagingServiceSid"] = service;
        else form["From"] = _config["Sms:Twilio:From"] ?? "";

        using var req = new HttpRequestMessage(HttpMethod.Post, $"https://api.twilio.com/2010-04-01/Accounts/{sid}/Messages.json")
        {
            Content = new FormUrlEncodedContent(form),
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.ASCII.GetBytes($"{sid}:{token}")));
        try
        {
            using var res = await _http.SendAsync(req, ct);
            if (res.IsSuccessStatusCode) return new SmsSendResult(true);
            var text = await res.Content.ReadAsStringAsync(ct);
            _log.LogError("Twilio từ chối gửi OTP tới {Phone}: {Status} {Body}", phone, (int)res.StatusCode, text);
            return new SmsSendResult(false, $"Twilio: {(int)res.StatusCode}");
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Không gọi được Twilio");
            return new SmsSendResult(false, "Không kết nối được dịch vụ SMS.");
        }
    }
}
