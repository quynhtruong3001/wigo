using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Wigo.Data;
using Wigo.Models;

namespace Wigo.Services;

/// <summary>
/// OCR chứng từ cho form nộp giao dịch, có bộ nhớ đệm theo (SHA-256 ảnh, model mặc định hiện hành): quét lại cùng ảnh
/// không tốn thêm lần gọi AI. Chỉ lưu kết quả đọc thành công (không phải <c>IsFallback</c>, không có <c>ErrorKind</c>).
/// Phòng thử OCR gọi thẳng <see cref="IRouterAiService"/> nên KHÔNG dùng lớp này.
/// </summary>
public interface ICachedOcrService
{
    Task<OcrExtractionResult> ExtractAsync(IFormFile file, CancellationToken cancellationToken = default);
    Task<List<OcrExtractionResult>> ExtractBatchAsync(IReadOnlyList<IFormFile> files, CancellationToken cancellationToken = default);

    /// <summary>
    /// Tra đệm theo SHA-256 (chữ thường), lấy bản ghi MỚI NHẤT bất kể model (model mặc định có thể đổi giữa lúc quét và lúc nộp).
    /// Không bao giờ gọi AI. <c>ModelKey</c> của kết quả trả về là model đã đọc ảnh.
    /// </summary>
    Task<IReadOnlyDictionary<string, OcrExtractionResult>> LookupByHashAsync(IReadOnlyCollection<string> sha256s, CancellationToken cancellationToken = default);
}

public class CachedOcrService : ICachedOcrService
{
    private const int MaxBatch = RouterAiService.MaxFilesPerBatch;

    private readonly WigoDbContext _db;
    private readonly IRouterAiService _ai;
    private readonly IOcrModelCatalog _catalog;
    private readonly ILogger<CachedOcrService> _logger;
    private readonly Wigo.Services.Demo.IDemoLimitService _demo;

    public CachedOcrService(WigoDbContext db, IRouterAiService ai, IOcrModelCatalog catalog, ILogger<CachedOcrService> logger, Wigo.Services.Demo.IDemoLimitService demo)
    {
        _demo = demo;
        _db = db;
        _ai = ai;
        _catalog = catalog;
        _logger = logger;
    }

    public async Task<OcrExtractionResult> ExtractAsync(IFormFile file, CancellationToken cancellationToken = default)
    {
        var list = await ExtractBatchAsync(new[] { file }, cancellationToken);
        return list[0];
    }

    public async Task<List<OcrExtractionResult>> ExtractBatchAsync(IReadOnlyList<IFormFile> files, CancellationToken cancellationToken = default)
    {
        var batch = files.Take(MaxBatch).ToList();
        var modelKey = (await _catalog.ResolveAsync(null, cancellationToken))?.ModelKey;
        if (string.IsNullOrEmpty(modelKey))
        {
            await _demo.RequireAsync(Wigo.Services.Demo.DemoMetric.Ai, batch.Count); // 1w36: tài khoản demo có giới hạn lượt gọi AI mỗi ngày
            return await _ai.ExtractReceiptBatchAsync(batch, null, cancellationToken);
        }

        // 1. Băm từng ảnh (tuần tự: DbContext không an toàn đa luồng) rồi tra đệm một lượt.
        var hashes = new string?[batch.Count];
        for (var i = 0; i < batch.Count; i++)
        {
            if (batch[i].Length == 0 || !(batch[i].ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase) || string.Equals(batch[i].ContentType, "application/pdf", StringComparison.OrdinalIgnoreCase))) continue;
            await using var stream = batch[i].OpenReadStream();
            hashes[i] = Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken)).ToLowerInvariant();
        }
        var wanted = hashes.Where(h => h != null).Select(h => h!).Distinct().ToList();
        var cached = wanted.Count == 0
            ? new Dictionary<string, string>()
            : await _db.OcrCacheEntries.AsNoTracking()
                .Where(c => c.ModelKey == modelKey && wanted.Contains(c.ImageSha256))
                .ToDictionaryAsync(c => c.ImageSha256, c => c.ResultJson, cancellationToken);

        var results = new OcrExtractionResult?[batch.Count];
        var missIndexes = new List<int>();
        for (var i = 0; i < batch.Count; i++)
        {
            var hit = hashes[i] != null && cached.TryGetValue(hashes[i]!, out var json) ? Deserialize(json) : null;
            if (hit != null) results[i] = hit with { FileIndex = i, FileName = batch[i].FileName };
            else missIndexes.Add(i);
        }

        // 2. Chỉ gọi AI cho ảnh chưa có trong đệm.
        if (missIndexes.Count > 0)
        {
            await _demo.RequireAsync(Wigo.Services.Demo.DemoMetric.Ai, missIndexes.Count); // chỉ tính ảnh thật sự gọi model (đệm không tính)
            var fresh = await _ai.ExtractReceiptBatchAsync(missIndexes.Select(i => batch[i]).ToList(), null, cancellationToken);
            var stored = new HashSet<string>();
            for (var k = 0; k < missIndexes.Count; k++)
            {
                var i = missIndexes[k];
                var r = fresh[k] with { FileIndex = i };
                results[i] = r;
                if (hashes[i] != null && IsCacheable(r) && stored.Add(hashes[i]!))
                    await TryStoreAsync(hashes[i]!, modelKey, r, cancellationToken);
            }
        }
        return results.Select(r => r!).ToList();
    }

    /// <summary>SHA-256 chữ thường của nội dung file (cùng cách băm với khóa đệm và tên file lưu).</summary>
    public static async Task<string> Sha256HexAsync(IFormFile file, CancellationToken cancellationToken = default)
    {
        await using var stream = file.OpenReadStream();
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken)).ToLowerInvariant();
    }

    public async Task<IReadOnlyDictionary<string, OcrExtractionResult>> LookupByHashAsync(IReadOnlyCollection<string> sha256s, CancellationToken cancellationToken = default)
    {
        var wanted = sha256s.Where(h => !string.IsNullOrEmpty(h)).Select(h => h.ToLowerInvariant()).Distinct().ToList();
        var found = new Dictionary<string, OcrExtractionResult>();
        if (wanted.Count == 0) return found;
        var rows = await _db.OcrCacheEntries.AsNoTracking()
            .Where(c => wanted.Contains(c.ImageSha256))
            .OrderByDescending(c => c.CreatedAt)
            .Select(c => new { c.ImageSha256, c.ModelKey, c.ResultJson })
            .ToListAsync(cancellationToken);
        foreach (var row in rows)
        {
            if (found.ContainsKey(row.ImageSha256)) continue; // đã lấy bản mới nhất
            var r = Deserialize(row.ResultJson);
            if (r != null) found[row.ImageSha256] = r with { ModelKey = row.ModelKey };
        }
        return found;
    }

    private static bool IsCacheable(OcrExtractionResult r) => r.Success && !r.IsFallback && string.IsNullOrEmpty(r.ErrorKind);

    private OcrExtractionResult? Deserialize(string json)
    {
        try { return JsonSerializer.Deserialize<OcrExtractionResult>(json); }
        catch (JsonException ex) { _logger.LogWarning(ex, "Bản ghi đệm OCR hỏng, gọi lại AI"); return null; }
    }

    /// <summary>Ghi đệm; nếu hai request cùng ghi một khóa thì request sau gặp lỗi chỉ mục duy nhất và bỏ qua.</summary>
    private async Task TryStoreAsync(string hash, string modelKey, OcrExtractionResult result, CancellationToken ct)
    {
        var entry = new OcrCacheEntry { ImageSha256 = hash, ModelKey = modelKey, ResultJson = JsonSerializer.Serialize(result), CreatedAt = DateTime.UtcNow };
        _db.OcrCacheEntries.Add(entry);
        try { await _db.SaveChangesAsync(ct); }
        catch (DbUpdateException)
        {
            _db.Entry(entry).State = EntityState.Detached; // đã có bản ghi cùng khóa: bỏ qua
        }
    }
}
