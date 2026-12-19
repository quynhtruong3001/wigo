using System.Collections.Concurrent;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Wigo.Data;
using Wigo.Helpers;
using Wigo.Models;

namespace Wigo.Services.Demo;

/// <summary>Claim đánh dấu phiên của tài khoản demo (<see cref="User.IsDemo"/>); thêm trong <see cref="WigoClaimsPrincipalFactory"/>.</summary>
public static class DemoUser
{
    public const string ClaimType = "wigo:demo";

    public static bool Is(ClaimsPrincipal? user) => user?.Identity?.IsAuthenticated == true && user.HasClaim(ClaimType, "1");

    public const string CannotChangeCredentials = "Tài khoản demo không được đổi mật khẩu, email hoặc số điện thoại.";
    public const string CannotCreateProject = "Tài khoản demo không được tạo dự án mới.";
    public const string CannotDeleteProject = "Tài khoản demo không được xóa dự án.";
    public const string CannotCreateLinks = "Tài khoản demo không được tạo link mời hoặc link nộp mới; hãy dùng các link có sẵn của dự án.";
    public const string CannotManageUsers = "Tài khoản demo không được vào trang quản lý người dùng.";
}

/// <summary>Cấu hình giới hạn của tài khoản demo: <c>Demo:Limits:*</c> và <c>Demo:LockoutMinutes</c> (mặc định ở đây khi thiếu cấu hình).</summary>
public record DemoLimitSettings(int AiPerDay, int SubmissionsPerDay, int FilesPerDay, int UploadMbPerDay, int PostsPerMinute, int LockoutMinutes)
{
    public long UploadBytesPerDay => UploadMbPerDay * 1024L * 1024L;

    public static DemoLimitSettings From(IConfiguration config) => new(
        config.GetValue("Demo:Limits:AiPerDay", 20),
        config.GetValue("Demo:Limits:SubmissionsPerDay", 20),
        config.GetValue("Demo:Limits:FilesPerDay", 30),
        config.GetValue("Demo:Limits:UploadMbPerDay", 50),
        config.GetValue("Demo:Limits:PostsPerMinute", 60),
        Math.Clamp(config.GetValue("Demo:LockoutMinutes", 5), 1, 5));
}

public enum DemoMetric { Ai, Submission, File }

/// <summary>Ném khi tài khoản demo vượt mức; <c>DemoLimitMiddleware</c> đổi thành HTTP 429 kèm thông báo tiếng Việt.</summary>
public class DemoLimitExceededException : Exception
{
    public DemoLimitExceededException(string message) : base(message) { }
}

/// <summary>Mức đã dùng hôm nay của một tài khoản demo.</summary>
public record DemoUsage(int AiCalls, int Submissions, int Files, long Bytes);

/// <summary>
/// "Thế hệ" của bộ đếm theo phút (RateLimiter đặt trong bộ nhớ, không xóa trực tiếp được): khóa phân vùng chứa thế hệ,
/// nút "Đặt lại giới hạn" tăng thế hệ nên tài khoản sang phân vùng mới, bộ đếm phút bắt đầu lại từ 0.
/// </summary>
public class DemoLimitState
{
    private readonly ConcurrentDictionary<string, int> _generations = new();
    private int _all;

    public string Key(string userId) => $"{_all}.{_generations.GetValueOrDefault(userId)}";

    public void Bump(string userId) => _generations.AddOrUpdate(userId, 1, (_, g) => g + 1);

    public void BumpAll() => Interlocked.Increment(ref _all);
}

public interface IDemoLimitService
{
    /// <summary>
    /// Ghi nhận một lượt dùng của tài khoản demo trong HttpContext hiện tại (không phải tài khoản demo thì không làm gì).
    /// Vượt mức thì ghi AuditLogs và ném <see cref="DemoLimitExceededException"/>. File: <paramref name="count"/> file, <paramref name="bytes"/> byte.
    /// </summary>
    Task RequireAsync(DemoMetric metric, int count = 1, long bytes = 0);
    Task<DemoUsage> UsageAsync(string userId);
    /// <summary>Xóa bộ đếm HÔM NAY (và bộ đếm theo phút) của một tài khoản; userId = null: tất cả tài khoản demo.</summary>
    Task ResetAsync(string? userId);
    DemoLimitSettings Limits { get; }
}

public class DemoLimitService : IDemoLimitService
{
    private readonly WigoDbContext _ctx;
    private readonly IHttpContextAccessor _http;
    private readonly DemoLimitState _state;
    private readonly IConfiguration _config;

    public DemoLimitService(WigoDbContext ctx, IHttpContextAccessor http, DemoLimitState state, IConfiguration config)
    {
        _ctx = ctx; _http = http; _state = state; _config = config;
    }

    public DemoLimitSettings Limits => DemoLimitSettings.From(_config);

    private static DateTime Today => WigoUi.NowLocal().Date;

    public async Task RequireAsync(DemoMetric metric, int count = 1, long bytes = 0)
    {
        var user = _http.HttpContext?.User;
        if (!DemoUser.Is(user)) return;
        var userId = user!.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId == null || count <= 0) return;
        var limits = Limits;
        var date = Today;
        var rows = _ctx.DemoUsageCounters.Where(c => c.UserId == userId && c.Date == date);

        for (var attempt = 0; attempt < 3; attempt++)
        {
            // Một câu UPDATE có điều kiện: chỉ tăng khi còn trong mức, nên hai request song song không cùng vượt mức.
            var updated = metric switch
            {
                DemoMetric.Ai => await rows.Where(c => c.AiCalls + count <= limits.AiPerDay)
                    .ExecuteUpdateAsync(s => s.SetProperty(c => c.AiCalls, c => c.AiCalls + count)),
                DemoMetric.Submission => await rows.Where(c => c.Submissions + count <= limits.SubmissionsPerDay)
                    .ExecuteUpdateAsync(s => s.SetProperty(c => c.Submissions, c => c.Submissions + count)),
                _ => await rows.Where(c => c.Files + count <= limits.FilesPerDay && c.Bytes + bytes <= limits.UploadBytesPerDay)
                    .ExecuteUpdateAsync(s => s.SetProperty(c => c.Files, c => c.Files + count).SetProperty(c => c.Bytes, c => c.Bytes + bytes)),
            };
            if (updated > 0) return;

            if (await rows.AnyAsync()) { await DenyAsync(userId, metric, limits); return; }

            // Chưa có dòng của hôm nay: tạo dòng mới (nếu chính lượt đầu đã vượt mức thì từ chối luôn).
            var fresh = new DemoUsageCounter { UserId = userId, Date = date };
            switch (metric)
            {
                case DemoMetric.Ai: if (count > limits.AiPerDay) { await DenyAsync(userId, metric, limits); return; } fresh.AiCalls = count; break;
                case DemoMetric.Submission: if (count > limits.SubmissionsPerDay) { await DenyAsync(userId, metric, limits); return; } fresh.Submissions = count; break;
                default:
                    if (count > limits.FilesPerDay || bytes > limits.UploadBytesPerDay) { await DenyAsync(userId, metric, limits); return; }
                    fresh.Files = count; fresh.Bytes = bytes; break;
            }
            try
            {
                _ctx.DemoUsageCounters.Add(fresh);
                await _ctx.SaveChangesAsync();
                return;
            }
            catch (DbUpdateException)
            {
                // Request song song vừa tạo dòng của hôm nay: bỏ dòng thử thêm rồi thử lại bằng UPDATE.
                _ctx.Entry(fresh).State = EntityState.Detached;
            }
        }
        await DenyAsync(userId, metric, limits);
    }

    private async Task DenyAsync(string userId, DemoMetric metric, DemoLimitSettings l)
    {
        var message = metric switch
        {
            DemoMetric.Ai => $"Tài khoản demo chỉ được gọi AI (đọc chứng từ, gợi ý che, kiểm file) tối đa {l.AiPerDay} lượt mỗi ngày và hôm nay đã dùng hết. Hãy thử lại vào ngày mai, hoặc nhập thông tin thủ công.",
            DemoMetric.Submission => $"Tài khoản demo chỉ được nộp tối đa {l.SubmissionsPerDay} giao dịch mỗi ngày và hôm nay đã dùng hết. Hãy thử lại vào ngày mai.",
            _ => $"Tài khoản demo chỉ được tải lên tối đa {l.FilesPerDay} file hoặc {l.UploadMbPerDay} MB mỗi ngày và hôm nay đã dùng hết. Hãy thử lại vào ngày mai.",
        };
        var name = _http.HttpContext?.User.Identity?.Name;
        _ctx.AuditLogs.Add(new AuditLog
        {
            Action = "demo_limit", ActorName = name, ActorUserId = userId, ActorRole = "demo", CreatedAt = DateTime.UtcNow,
            IpAddress = _http.HttpContext?.Connection.RemoteIpAddress?.ToString(), Detail = $"Vượt giới hạn ngày: {metric} ({_http.HttpContext?.Request.Method} {_http.HttpContext?.Request.Path})",
        });
        await _ctx.SaveChangesAsync();
        throw new DemoLimitExceededException(message);
    }

    public async Task<DemoUsage> UsageAsync(string userId)
    {
        var date = Today;
        var row = await _ctx.DemoUsageCounters.AsNoTracking().FirstOrDefaultAsync(c => c.UserId == userId && c.Date == date);
        return row == null ? new DemoUsage(0, 0, 0, 0) : new DemoUsage(row.AiCalls, row.Submissions, row.Files, row.Bytes);
    }

    public async Task ResetAsync(string? userId)
    {
        var date = Today;
        if (userId == null)
        {
            await _ctx.DemoUsageCounters.Where(c => c.Date == date).ExecuteDeleteAsync();
            _state.BumpAll();
        }
        else
        {
            await _ctx.DemoUsageCounters.Where(c => c.UserId == userId && c.Date == date).ExecuteDeleteAsync();
            _state.Bump(userId);
        }
    }
}
