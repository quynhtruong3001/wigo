using System.Text.Json;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;
using Wigo.Data;
using Wigo.Helpers;
using Wigo.Models;

namespace Wigo.Services;

/// <summary>File ảnh của một nháp. <see cref="Name"/> là tên lưu trên đĩa (GUID + đuôi), <see cref="OriginalName"/> là tên người dùng chọn.</summary>
public record DraftFile(string Name, string OriginalName, long Size, string ContentType, string Slot);

public record DraftSummary(Guid Id, int ProjectId, string ProjectName, DateTime UpdatedAtLocal, string? Amount, string? Description, int ImageCount);

/// <summary>File của nháp mở để nộp: tên/loại như người dùng tải lên. Giải phóng sau khi lưu chứng từ.</summary>
public sealed class DraftUploads : IDisposable
{
    private readonly List<IDisposable> _streams = new();
    public List<IFormFile> Transfer { get; } = new();
    public List<IFormFile> Invoice { get; } = new();
    internal void Add(IFormFile file, Stream stream, string slot)
    {
        _streams.Add(stream);
        (slot == "transfer" ? Transfer : Invoice).Add(file);
    }
    public void Dispose() { foreach (var s in _streams) s.Dispose(); }
}

public interface IExpenseDraftService
{
    /// <summary>
    /// Tạo hoặc cập nhật nháp (theo id + chủ nháp) và thêm file mới; trả lỗi tiếng Việt khi vượt giới hạn.
    /// <paramref name="keepNames"/> khác null: file nháp cũ có tên không nằm trong danh sách bị xóa khỏi nháp và khỏi đĩa (thẻ hóa đơn / ảnh chuyển khoản đã xóa hoặc đổi); null = giữ hết.
    /// </summary>
    Task<(ExpenseDraft? Draft, List<DraftFile> Added, string? Error)> SaveAsync(Guid? id, int projectId, string userId, string formJson,
        IReadOnlyList<(IFormFile File, string Slot)> newFiles, IReadOnlyCollection<string>? keepNames = null, CancellationToken ct = default);
    Task<ExpenseDraft?> GetAsync(Guid id, string userId);
    Task<List<DraftSummary>> ListMineAsync(string userId, int? projectId = null);
    Task<bool> DeleteAsync(Guid id, string userId);
    /// <summary>Mở file nháp để chuyển thành chứng từ khi nộp; null nếu nháp không tồn tại, không phải của người dùng hoặc khác dự án.</summary>
    Task<DraftUploads?> OpenForSubmitAsync(Guid id, string userId, int projectId);
    (string Path, string ContentType)? ResolveFile(ExpenseDraft draft, string name);
    /// <summary>Xóa nháp quá hạn và thư mục mồ côi; chạy tối đa một lần mỗi giờ trừ khi <paramref name="force"/>.</summary>
    Task CleanupAsync(bool force = false);
}

public class ExpenseDraftService : IExpenseDraftService
{
    /// <summary>Xóa nháp sau chừng này ngày kể từ lần cập nhật cuối.</summary>
    public const int DraftRetentionDays = 60;
    public const int MaxDraftsPerUser = 10;
    public const long MaxDraftBytes = 60L * 1024 * 1024;
    /// <summary>Thông báo khi id nháp từ trang không còn (đã nộp, bị xóa hoặc quá hạn); controller trả 404 cho trường hợp này.</summary>
    public const string DraftGone = "Bản nháp không còn tồn tại (đã gửi, bị xóa hoặc quá hạn).";
    private const int MaxFormJsonChars = 400_000;
    private static readonly TimeSpan CleanupInterval = TimeSpan.FromHours(1);
    private static readonly string[] AllowedExtensions = { ".jpg", ".jpeg", ".png", ".webp", ".gif", ".heic", ".heif", ".pdf" };
    private static readonly SemaphoreSlim CleanupLock = new(1, 1);
    private static DateTime _lastCleanupUtc = DateTime.MinValue;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly WigoDbContext _db;
    private readonly IWebHostEnvironment _env;
    private readonly ILogger<ExpenseDraftService> _logger;

    public ExpenseDraftService(WigoDbContext db, IWebHostEnvironment env, ILogger<ExpenseDraftService> logger)
    {
        _db = db;
        _env = env;
        _logger = logger;
    }

    private string Root => Path.Combine(_env.ContentRootPath, "App_Data", "drafts");
    private string FolderOf(Guid id) => Path.Combine(Root, id.ToString("N"));

    public static List<DraftFile> ParseFiles(ExpenseDraft draft)
    {
        try { return JsonSerializer.Deserialize<List<DraftFile>>(draft.FilesJson, Json) ?? new(); }
        catch (JsonException) { return new(); }
    }

    public async Task<(ExpenseDraft? Draft, List<DraftFile> Added, string? Error)> SaveAsync(Guid? id, int projectId, string userId,
        string formJson, IReadOnlyList<(IFormFile File, string Slot)> newFiles, IReadOnlyCollection<string>? keepNames = null, CancellationToken ct = default)
    {
        var added = new List<DraftFile>();
        if (string.IsNullOrEmpty(userId)) return (null, added, "Cần đăng nhập để lưu nháp.");
        if (formJson.Length > MaxFormJsonChars) return (null, added, "Dữ liệu nháp quá lớn.");
        try { using var _ = JsonDocument.Parse(formJson); }
        catch (JsonException) { return (null, added, "Dữ liệu nháp không hợp lệ."); }

        await CleanupAsync();

        ExpenseDraft? draft = null;
        if (id != null)
        {
            draft = await _db.ExpenseDrafts.FirstOrDefaultAsync(d => d.Id == id.Value, ct);
            // Id lạ hoặc của người khác: không tạo lại nháp mới theo id đó (tránh nháp "sống lại" sau khi đã nộp/xóa); trang tự xin nháp mới.
            if (draft == null || draft.UserId != userId) return (null, added, DraftGone);
            if (draft.ProjectId != projectId) return (null, added, "Bản nháp thuộc dự án khác.");
        }
        var isNew = draft == null;
        if (draft == null)
        {
            if (await _db.ExpenseDrafts.CountAsync(d => d.UserId == userId, ct) >= MaxDraftsPerUser)
                return (null, added, $"Bạn đã có {MaxDraftsPerUser} bản nháp. Vui lòng xóa bớt một bản nháp cũ ở mục “Đang nhập dở” trong Giao dịch của tôi rồi thử lại.");
            // id do server cấp, không nhận id từ client nên không ai chọn trước được tên thư mục.
            draft = new ExpenseDraft { Id = Guid.NewGuid(), ProjectId = projectId, UserId = userId, CreatedAt = DateTime.UtcNow };
        }

        var files = ParseFiles(draft);
        var dropped = keepNames == null ? new List<DraftFile>() : files.Where(f => !keepNames.Contains(f.Name)).ToList();
        if (dropped.Count > 0) files.RemoveAll(f => dropped.Contains(f));
        var total = files.Sum(f => f.Size);
        foreach (var (file, slot) in newFiles)
        {
            if (file.Length <= 0) continue;
            var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (!AllowedExtensions.Contains(ext)) return (null, added, $"File “{Path.GetFileName(file.FileName)}” không phải ảnh hoặc PDF nên không lưu nháp được.");
            total += file.Length;
        }
        if (total > MaxDraftBytes)
            return (null, added, $"Ảnh trong nháp vượt giới hạn {MaxDraftBytes / (1024 * 1024)} MB. Hãy bỏ bớt ảnh hoặc chọn ảnh nhỏ hơn.");

        var folder = FolderOf(draft.Id);
        try
        {
            if (newFiles.Count > 0) Directory.CreateDirectory(folder);
            foreach (var (file, slot) in newFiles)
            {
                if (file.Length <= 0) continue;
                var name = Guid.NewGuid().ToString("N") + Path.GetExtension(file.FileName).ToLowerInvariant();
                await using (var write = new FileStream(Path.Combine(folder, name), FileMode.CreateNew))
                    await file.CopyToAsync(write, ct);
                var entry = new DraftFile(name, Path.GetFileName(file.FileName), file.Length, UploadedFiles.ContentTypeOf(name), slot == "transfer" ? "transfer" : "invoice");
                files.Add(entry);
                added.Add(entry);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "Không ghi được file nháp {DraftId}", draft.Id);
            foreach (var a in added) TryDelete(Path.Combine(folder, a.Name));
            return (null, new List<DraftFile>(), "Không lưu được ảnh nháp trên máy chủ, vui lòng thử lại.");
        }

        draft.FormJson = formJson;
        draft.FilesJson = JsonSerializer.Serialize(files, Json);
        draft.UpdatedAt = DateTime.UtcNow;
        if (isNew) _db.ExpenseDrafts.Add(draft);
        await _db.SaveChangesAsync(ct);
        // Xóa file đĩa của ảnh đã bỏ khỏi nháp chỉ SAU khi bản ghi đã lưu, để lỗi giữa chừng không làm nháp trỏ vào file đã mất.
        foreach (var d in dropped) TryDelete(Path.Combine(folder, d.Name));
        return (draft, added, null);
    }

    public Task<ExpenseDraft?> GetAsync(Guid id, string userId) =>
        _db.ExpenseDrafts.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id && d.UserId == userId);

    public async Task<List<DraftSummary>> ListMineAsync(string userId, int? projectId = null)
    {
        await CleanupAsync();
        var query = _db.ExpenseDrafts.AsNoTracking().Include(d => d.Project).Where(d => d.UserId == userId);
        if (projectId != null) query = query.Where(d => d.ProjectId == projectId);
        var drafts = await query.OrderByDescending(d => d.UpdatedAt).ToListAsync();
        return drafts.Select(d =>
        {
            string? amount = null, description = null;
            try
            {
                using var doc = JsonDocument.Parse(d.FormJson);
                if (doc.RootElement.TryGetProperty("fields", out var f) && f.ValueKind == JsonValueKind.Object)
                {
                    amount = Text(f, "Amount");
                    description = Text(f, "Purpose");
                }
            }
            catch (JsonException) { /* nháp hỏng vẫn liệt kê để người dùng xóa được */ }
            return new DraftSummary(d.Id, d.ProjectId, d.Project?.Name ?? "", WigoUiService.ToLocal(d.UpdatedAt), amount, description, ParseFiles(d).Count);
        }).ToList();
    }

    private static string? Text(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(v.GetString()) ? v.GetString() : null;

    public async Task<bool> DeleteAsync(Guid id, string userId)
    {
        var draft = await _db.ExpenseDrafts.FirstOrDefaultAsync(d => d.Id == id && d.UserId == userId);
        if (draft == null) return false;
        _db.ExpenseDrafts.Remove(draft);
        await _db.SaveChangesAsync();
        TryDeleteFolder(FolderOf(id));
        return true;
    }

    public async Task<DraftUploads?> OpenForSubmitAsync(Guid id, string userId, int projectId)
    {
        var draft = await GetAsync(id, userId);
        if (draft == null || draft.ProjectId != projectId) return null;
        var uploads = new DraftUploads();
        try
        {
            foreach (var f in ParseFiles(draft))
            {
                var path = Safe(FolderOf(id), f.Name);
                if (path == null || !File.Exists(path)) continue;
                var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                var form = new FormFile(stream, 0, stream.Length, "files", f.OriginalName)
                {
                    Headers = new HeaderDictionary(),
                    ContentType = f.ContentType,
                };
                uploads.Add(form, stream, f.Slot);
            }
        }
        catch
        {
            uploads.Dispose();
            throw;
        }
        return uploads;
    }

    public (string Path, string ContentType)? ResolveFile(ExpenseDraft draft, string name)
    {
        var file = ParseFiles(draft).FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.Ordinal));
        if (file == null) return null;
        var path = Safe(FolderOf(draft.Id), file.Name);
        return path != null && File.Exists(path) ? (path, UploadedFiles.ContentTypeOf(path)) : null;
    }

    /// <summary>Đường dẫn đầy đủ nếu <paramref name="name"/> là tên đơn giản nằm trong <paramref name="folder"/>; ngược lại null (chống đi ra ngoài thư mục).</summary>
    private static string? Safe(string folder, string name)
    {
        if (string.IsNullOrEmpty(name) || name != Path.GetFileName(name)) return null;
        var root = Path.GetFullPath(folder) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine(folder, name));
        return full.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? full : null;
    }

    public async Task CleanupAsync(bool force = false)
    {
        if (!force && DateTime.UtcNow - _lastCleanupUtc < CleanupInterval) return;
        if (!await CleanupLock.WaitAsync(0)) return;
        try
        {
            if (!force && DateTime.UtcNow - _lastCleanupUtc < CleanupInterval) return;
            _lastCleanupUtc = DateTime.UtcNow;
            var cutoff = DateTime.UtcNow.AddDays(-DraftRetentionDays);
            var old = await _db.ExpenseDrafts.Where(d => d.UpdatedAt < cutoff).ToListAsync();
            if (old.Count > 0)
            {
                _db.ExpenseDrafts.RemoveRange(old);
                await _db.SaveChangesAsync();
                foreach (var d in old) TryDeleteFolder(FolderOf(d.Id));
            }
            // Thư mục mồ côi (nháp bị xóa theo dự án, hoặc ghi dở): chỉ xóa khi đã cũ hơn một ngày để không đụng nháp đang tạo.
            if (Directory.Exists(Root))
            {
                var ids = (await _db.ExpenseDrafts.Select(d => d.Id).ToListAsync()).Select(i => i.ToString("N")).ToHashSet();
                foreach (var dir in Directory.EnumerateDirectories(Root))
                    if (!ids.Contains(Path.GetFileName(dir)) && Directory.GetLastWriteTimeUtc(dir) < DateTime.UtcNow.AddDays(-1))
                        TryDeleteFolder(dir);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Dọn nháp giao dịch thất bại");
        }
        finally { CleanupLock.Release(); }
    }

    private void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _logger.LogWarning(ex, "Không xóa được {Path}", path); }
    }

    private void TryDeleteFolder(string folder)
    {
        try { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _logger.LogWarning(ex, "Không xóa được thư mục {Folder}", folder); }
    }
}
