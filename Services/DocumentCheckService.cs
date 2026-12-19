using System.Diagnostics;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Processing;
using Wigo.Data;
using Wigo.Models;
using Wigo.Services.Demo;

namespace Wigo.Services;

/// <summary>Kết quả kiểm tra một file; Suspicious = có thể không phải chứng từ (chỉ cảnh báo, không chặn).</summary>
public record DocumentCheckResult(string Kind, double POther, double PEvidence, bool Suspicious);

public interface IDocumentCheckService
{
    /// <summary>
    /// Kiểm tra các file (ảnh: máy chủ tự thu nhỏ; PDF: dùng ảnh xem trước trang 1 do trình duyệt gửi, cùng chỉ số).
    /// Trả mảng cùng độ dài với <paramref name="files"/>; null = không kiểm được (tắt, thiếu khóa, lỗi, PDF không có ảnh xem trước).
    /// Không bao giờ ném lỗi ra ngoài (trừ khi bị hủy hoặc tài khoản demo vượt giới hạn AI: <see cref="DemoLimitExceededException"/>).
    /// </summary>
    Task<DocumentCheckResult?[]> CheckBatchAsync(IReadOnlyList<IFormFile> files, IReadOnlyList<IFormFile?> previews, CancellationToken ct = default);

    /// <summary>Tra kết quả đã lưu theo SHA-256 (chữ thường) của file gốc, model hiện hành; không gọi AI.</summary>
    Task<IReadOnlyDictionary<string, DocumentCheckResult>> LookupByHashAsync(IReadOnlyCollection<string> sha256s, CancellationToken ct = default);
}

public class DocumentCheckService : IDocumentCheckService
{
    private const string DefaultModel = "typesafe/jev-1.16";
    private const string DefaultProvider = "openrouter";
    private const double DefaultOtherThreshold = 0.5;
    private const double DefaultEvidenceThreshold = 0.2;
    /// <summary>Jev trả 400 "Invalid image dimensions" khi cạnh dài > 1536 px (thử 19/12/2026: 1536 qua, 1584 lỗi).</summary>
    private const int MaxImageSide = 1536;
    private const int MaxImageDimension = 10000;
    private const int MaxPreviewDimension = 4000;
    private const long MaxPreviewBytes = 3 * 1024 * 1024;

    private readonly WigoDbContext _db;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IOcrModelCatalog _catalog;
    private readonly IConfiguration _configuration;
    private readonly ILogger<DocumentCheckService> _logger;
    private readonly IDemoLimitService _demo;

    public DocumentCheckService(WigoDbContext db, IHttpClientFactory httpClientFactory, IOcrModelCatalog catalog,
        IConfiguration configuration, ILogger<DocumentCheckService> logger, IDemoLimitService demo)
    {
        _demo = demo;
        _db = db;
        _httpClientFactory = httpClientFactory;
        _catalog = catalog;
        _configuration = configuration;
        _logger = logger;
    }

    private sealed record CheckSettings(bool Enabled, string Model, AiProviderSettings? Provider,
        double OtherThreshold, double EvidenceThreshold);

    private CheckSettings ReadSettings()
    {
        var enabled = _configuration.GetValue("RouterAi:DocumentCheck:Enabled", true);
        var rawModel = _configuration["RouterAi:DocumentCheck:Model"];
        var model = rawModel is null ? DefaultModel : rawModel.Trim();
        var rawProvider = _configuration["RouterAi:DocumentCheck:Provider"];
        var providerName = string.IsNullOrWhiteSpace(rawProvider) ? DefaultProvider : rawProvider.Trim();
        var provider = _catalog.GetProvider(providerName);
        var otherThreshold = _configuration.GetValue("RouterAi:DocumentCheck:OtherThreshold", DefaultOtherThreshold);
        var evidenceThreshold = _configuration.GetValue("RouterAi:DocumentCheck:EvidenceThreshold", DefaultEvidenceThreshold);
        return new CheckSettings(enabled, model, provider, otherThreshold, evidenceThreshold);
    }

    private static bool IsSuspicious(string kind, double pOther, double pEvidence, double otherThreshold, double evidenceThreshold) =>
        string.Equals(kind, "other", StringComparison.OrdinalIgnoreCase) || pOther >= otherThreshold || pEvidence < evidenceThreshold;

    public async Task<DocumentCheckResult?[]> CheckBatchAsync(IReadOnlyList<IFormFile> files, IReadOnlyList<IFormFile?> previews, CancellationToken ct = default)
    {
        var results = new DocumentCheckResult?[files.Count];
        var settings = ReadSettings();
        if (!settings.Enabled || settings.Provider == null || !settings.Provider.HasKey || string.IsNullOrWhiteSpace(settings.Model))
            return results;

        try
        {
            // 1. Băm file gốc và chuẩn bị ảnh gửi đi (tuần tự: DbContext không an toàn đa luồng).
            var hashes = new string?[files.Count];
            var payloads = new byte[]?[files.Count];
            var mimes = new string?[files.Count];
            for (var i = 0; i < files.Count; i++)
            {
                var file = files[i];
                if (file == null || file.Length == 0) continue;
                var hash = await Sha256HexAsync(file, ct);
                hashes[i] = hash;
                var preview = i < previews.Count ? previews[i] : null;
                var (bytes, mime) = await PrepareImageAsync(file, preview, ct);
                payloads[i] = bytes;
                mimes[i] = mime;
            }

            // 2. Tra đệm theo SHA-256 của file gốc và model hiện hành, một truy vấn.
            var wanted = hashes.Where(h => h != null).Select(h => h!).Distinct().ToList();
            var cached = new Dictionary<string, DocumentCheck>();
            if (wanted.Count > 0)
            {
                try
                {
                    var rows = await _db.DocumentChecks.AsNoTracking()
                        .Where(c => c.ModelId == settings.Model && wanted.Contains(c.FileSha256))
                        .ToListAsync(ct);
                    foreach (var row in rows) cached[row.FileSha256] = row;
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch (Exception ex) { _logger.LogWarning(ex, "Document check cache lookup failed"); }
            }

            var misses = new List<int>();
            for (var i = 0; i < files.Count; i++)
            {
                if (hashes[i] == null) continue;
                if (cached.TryGetValue(hashes[i]!, out var row))
                {
                    results[i] = new DocumentCheckResult(row.Kind, row.POther, row.PEvidence,
                        IsSuspicious(row.Kind, row.POther, row.PEvidence, settings.OtherThreshold, settings.EvidenceThreshold));
                }
                else if (payloads[i] != null)
                {
                    misses.Add(i);
                }
            }

            // 3. Gọi API song song cho các file chưa có trong đệm; chỉ HTTP chạy song song, không dùng DbContext ở đây.
            if (misses.Count > 0)
            {
                await _demo.RequireAsync(DemoMetric.Ai, misses.Count); // 1w36: tuần tự, trước phần chạy song song (DbContext không an toàn đa luồng)
                var tasks = misses.Select(i => CallApiAsync(settings, payloads[i]!, mimes[i] ?? "image/jpeg", ct)).ToArray();
                var outcomes = await Task.WhenAll(tasks);
                // 4. Ghi đệm tuần tự, mỗi bản ghi một lần lưu; trùng khóa duy nhất thì bỏ qua.
                for (var k = 0; k < misses.Count; k++)
                {
                    var i = misses[k];
                    var outcome = outcomes[k];
                    if (outcome == null) continue;
                    results[i] = outcome;
                    await TryStoreAsync(hashes[i]!, settings.Model, outcome, ct);
                }
            }

            return results;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (DemoLimitExceededException) { throw; }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Document check batch failed: model {Model}", settings.Model);
            return results;
        }
    }

    public async Task<IReadOnlyDictionary<string, DocumentCheckResult>> LookupByHashAsync(IReadOnlyCollection<string> sha256s, CancellationToken ct = default)
    {
        var found = new Dictionary<string, DocumentCheckResult>(StringComparer.OrdinalIgnoreCase);
        var settings = ReadSettings();
        if (string.IsNullOrWhiteSpace(settings.Model)) return found;
        var wanted = sha256s.Where(h => !string.IsNullOrWhiteSpace(h)).Select(h => h.Trim().ToLowerInvariant()).Distinct().ToList();
        if (wanted.Count == 0) return found;

        try
        {
            var rows = await _db.DocumentChecks.AsNoTracking()
                .Where(c => c.ModelId == settings.Model && wanted.Contains(c.FileSha256))
                .ToListAsync(ct);
            foreach (var row in rows)
                found[row.FileSha256] = new DocumentCheckResult(row.Kind, row.POther, row.PEvidence,
                    IsSuspicious(row.Kind, row.POther, row.PEvidence, settings.OtherThreshold, settings.EvidenceThreshold));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Document check lookup failed");
        }
        return found;
    }

    /// <summary>SHA-256 chữ thường của nội dung file (cùng cách băm với khóa đệm).</summary>
    private static async Task<string> Sha256HexAsync(IFormFile file, CancellationToken ct)
    {
        await using var stream = file.OpenReadStream();
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, ct)).ToLowerInvariant();
    }

    private async Task<(byte[]? Bytes, string? Mime)> PrepareImageAsync(IFormFile file, IFormFile? preview, CancellationToken ct)
    {
        var contentType = file.ContentType ?? "";
        if (contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                await using (var probe = file.OpenReadStream())
                {
                    var info = await Image.IdentifyAsync(probe, ct);
                    if (info == null || info.Width > MaxImageDimension || info.Height > MaxImageDimension)
                        return (null, null);
                }
                return (await ToJpegAsync(file, ct), "image/jpeg");
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception) { return (null, null); }
        }

        if (string.Equals(contentType, "application/pdf", StringComparison.OrdinalIgnoreCase))
        {
            if (preview == null || preview.Length <= 0 || preview.Length > MaxPreviewBytes) return (null, null);
            if (!string.Equals(preview.ContentType, "image/jpeg", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(preview.ContentType, "image/png", StringComparison.OrdinalIgnoreCase))
                return (null, null);

            try
            {
                await using (var probe = preview.OpenReadStream())
                {
                    var info = await Image.IdentifyAsync(probe, ct);
                    if (info == null || info.Width > MaxPreviewDimension || info.Height > MaxPreviewDimension)
                        return (null, null);
                }
                // Ảnh xem trước do trình duyệt gửi: máy chủ vẫn giải mã, thu nhỏ và mã hóa lại (không tin kích thước phía khách).
                return (await ToJpegAsync(preview, ct), "image/jpeg");
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception) { return (null, null); }
        }

        return (null, null);
    }

    /// <summary>Giải mã ảnh, xoay theo EXIF, thu nhỏ để cạnh dài ≤ <see cref="MaxImageSide"/> (không phóng to), trả JPEG chất lượng 80.</summary>
    private static async Task<byte[]> ToJpegAsync(IFormFile file, CancellationToken ct)
    {
        await using var stream = file.OpenReadStream();
        using var image = await Image.LoadAsync(stream, ct);
        image.Mutate(x => x.AutoOrient());
        if (image.Width > MaxImageSide || image.Height > MaxImageSide)
        {
            var scale = MaxImageSide / (double)Math.Max(image.Width, image.Height);
            var width = Math.Max(1, (int)Math.Round(image.Width * scale));
            var height = Math.Max(1, (int)Math.Round(image.Height * scale));
            image.Mutate(x => x.Resize(width, height));
        }
        using var output = new MemoryStream();
        await image.SaveAsJpegAsync(output, new JpegEncoder { Quality = 80 }, ct);
        return output.ToArray();
    }

    private async Task<DocumentCheckResult?> CallApiAsync(CheckSettings settings, byte[] image, string mime, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        var model = settings.Model;
        var provider = settings.Provider!;
        try
        {
            var dataUrl = $"data:{mime};base64,{Convert.ToBase64String(image)}";
            var payload = BuildPayload(model, dataUrl);
            var url = $"{provider.BaseUrl.TrimEnd('/')}/decisions";
            var client = _httpClientFactory.CreateClient("RouterAi");
            using var request = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", provider.ApiKey);
            using var response = await client.SendAsync(request, ct);
            var rawJson = await response.Content.ReadAsStringAsync(ct);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Document check failed: HTTP {StatusCode}, model {Model}, body: {Body}",
                    (int)response.StatusCode, model, Truncate(rawJson, 200));
                return null;
            }

            using var doc = TryParseResponse(rawJson);
            if (doc == null || doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                _logger.LogWarning("Document check response is not valid JSON: model {Model}", model);
                return null;
            }
            var root = doc.RootElement;
            if (!root.TryGetProperty("answers", out var answers) || answers.ValueKind != JsonValueKind.Object)
            {
                _logger.LogWarning("Document check response missing answers: model {Model}", model);
                return null;
            }
            if (IsRefusal(answers, "kind") || IsRefusal(answers, "is_evidence"))
            {
                _logger.LogWarning("Document check refused the image: model {Model}", model);
                return null;
            }

            if (!answers.TryGetProperty("kind", out var kindAnswer) || kindAnswer.ValueKind != JsonValueKind.Object ||
                !answers.TryGetProperty("is_evidence", out var evidenceAnswer) || evidenceAnswer.ValueKind != JsonValueKind.Object)
            {
                _logger.LogWarning("Document check response missing answer fields: model {Model}", model);
                return null;
            }

            var choice = kindAnswer.TryGetProperty("choice", out var choiceElement) && choiceElement.ValueKind == JsonValueKind.String
                ? (choiceElement.GetString() ?? "").Trim().ToLowerInvariant() : "";
            var kind = choice is "receipt" or "bank_transfer" or "other" ? choice : "other";

            double pOther;
            if (kindAnswer.TryGetProperty("probabilities", out var probs) && probs.ValueKind == JsonValueKind.Object &&
                probs.TryGetProperty("other", out var otherElement) && TryGetFiniteDouble(otherElement, out var otherValue))
                pOther = otherValue;
            else
                pOther = kind == "other" ? 1 : 0;

            if (!evidenceAnswer.TryGetProperty("noul", out var noulElement) || !TryGetFiniteDouble(noulElement, out var pEvidence))
            {
                _logger.LogWarning("Document check response missing noul score: model {Model}", model);
                return null;
            }

            double? cost = null;
            if (root.TryGetProperty("usage", out var usage) && usage.ValueKind == JsonValueKind.Object &&
                usage.TryGetProperty("cost", out var costElement) && TryGetFiniteDouble(costElement, out var costValue))
                cost = costValue;

            var suspicious = IsSuspicious(kind, pOther, pEvidence, settings.OtherThreshold, settings.EvidenceThreshold);
            _logger.LogInformation("Document check: model {Model}, kind {Kind}, pOther {POther}, pEvidence {PEvidence}, cost {Cost}, {Ms}ms",
                model, kind, pOther, pEvidence, cost, sw.ElapsedMilliseconds);
            return new DocumentCheckResult(kind, pOther, pEvidence, suspicious);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (TaskCanceledException)
        {
            _logger.LogWarning("Document check timed out: model {Model}", model);
            return null;
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "Document check request failed: model {Model}", model);
            return null;
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "Document check response could not be parsed: model {Model}", model);
            return null;
        }
        catch (Exception ex) when (ex is KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException)
        {
            _logger.LogWarning(ex, "Document check response could not be read: model {Model}", model);
            return null;
        }
    }

    private static bool IsRefusal(JsonElement answers, string name) =>
        answers.TryGetProperty(name, out var answer) && answer.ValueKind == JsonValueKind.Object &&
        answer.TryGetProperty("type", out var type) && type.ValueKind == JsonValueKind.String &&
        string.Equals(type.GetString(), "refusal", StringComparison.OrdinalIgnoreCase);

    private static bool TryGetFiniteDouble(JsonElement element, out double value)
    {
        if (element.ValueKind == JsonValueKind.Number && element.TryGetDouble(out value) && !double.IsNaN(value) && !double.IsInfinity(value))
            return true;
        value = 0;
        return false;
    }

    private static Dictionary<string, object?> BuildPayload(string model, string dataUrl) => new()
    {
        ["model"] = model,
        ["state"] = new object[]
        {
            "Uploaded file for an expense record.",
            new Dictionary<string, object?>
            {
                ["type"] = "image_url",
                ["image_url"] = new Dictionary<string, object?> { ["url"] = dataUrl }
            }
        },
        ["questions"] = new Dictionary<string, object?>
        {
            ["kind"] = new Dictionary<string, object?>
            {
                ["type"] = "choice",
                ["instructions"] = "What kind of image is this, for an expense-tracking app that only accepts payment evidence?",
                ["criteria"] = new Dictionary<string, string>
                {
                    ["receipt"] = "A shop receipt, bill or invoice listing items/amounts that were paid (printed, handwritten or e-invoice).",
                    ["bank_transfer"] = "A bank or e-wallet transfer confirmation screenshot showing a completed payment.",
                    ["other"] = "Anything else: photos, chats, menus or price lists, shopping lists, greeting cards, blank pages, product pictures."
                }
            },
            ["is_evidence"] = new Dictionary<string, object?>
            {
                ["type"] = "noul",
                ["instructions"] = "Is this image proof that a specific payment was made?",
                ["criteria"] = new Dictionary<string, string>
                {
                    ["true"] = "It documents a completed payment (receipt, invoice, transfer confirmation).",
                    ["false"] = "It does not document a completed payment."
                }
            }
        },
        ["provider"] = new Dictionary<string, object?> { ["zdr"] = true, ["data_collection"] = "deny" }
    };

    private static string Truncate(string? text, int max) =>
        string.IsNullOrEmpty(text) ? "" : text.Length <= max ? text : text[..max];

    private static JsonDocument? TryParseResponse(string json)
    {
        try { return JsonDocument.Parse(json); }
        catch (JsonException) { return null; }
    }

    /// <summary>Ghi đệm; nếu hai request cùng ghi một khóa thì request sau gặp lỗi chỉ mục duy nhất và bỏ qua.</summary>
    private async Task TryStoreAsync(string hash, string model, DocumentCheckResult result, CancellationToken ct)
    {
        var entry = new DocumentCheck
        {
            FileSha256 = hash,
            ModelId = model,
            Kind = result.Kind,
            POther = result.POther,
            PEvidence = result.PEvidence,
            Suspicious = result.Suspicious,
            CreatedAt = DateTime.UtcNow
        };
        _db.DocumentChecks.Add(entry);
        try { await _db.SaveChangesAsync(ct); }
        catch (DbUpdateException)
        {
            _db.Entry(entry).State = EntityState.Detached; // đã có bản ghi cùng khóa: bỏ qua
        }
    }
}
