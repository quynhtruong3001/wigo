using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Wigo.Data;
using Wigo.Models;
using Wigo.Services.Rules;

namespace Wigo.Services;

public sealed class OcrLabService : IOcrLabService
{
    private readonly WigoDbContext _db;
    private readonly IOcrModelCatalog _catalog;
    private readonly IRouterAiService _ai;
    private readonly IConfiguration _config;
    private readonly ILogger<OcrLabService> _logger;
    private readonly string _folder;
    private readonly string _standardFolder;
    // Khóa ngắn bảo vệ đặt chỗ chi phí; các cuộc gọi AI vẫn chạy song song.
    private sealed class RunGate
    {
        public SemaphoreSlim Mutex { get; } = new(1, 1);
        public Dictionary<(int Sample, string Model), decimal> Pending { get; } = [];
    }
    private static readonly ConcurrentDictionary<int, RunGate> Gates = new();

    // Gọi khi đang giữ Mutex. Request đang giữ gate cũ chỉ thấy lần chạy không còn "running" và trả về;
    // chỉ mục duy nhất (RunId, SampleId, ModelKey) vẫn chặn kết quả trùng.
    private static void ReleaseGateIfIdle(int runId, RunGate gate, string status)
    {
        if (status != "running" && gate.Pending.Count == 0)
            Gates.TryRemove(new KeyValuePair<int, RunGate>(runId, gate));
    }

    public OcrLabService(WigoDbContext db, IOcrModelCatalog catalog, IRouterAiService ai,
        IWebHostEnvironment env, IConfiguration config, ILogger<OcrLabService> logger)
    {
        _db = db; _catalog = catalog; _ai = ai; _config = config; _logger = logger;
        _folder = Path.GetFullPath(Path.Combine(env.ContentRootPath, "App_Data", "ocr-lab"));
        Directory.CreateDirectory(_folder);
        _standardFolder = Path.GetFullPath(Path.Combine(env.ContentRootPath, "OcrSamples", "standard"));
    }

    public decimal CostCapUsd => Math.Max(0, _config.GetValue("OcrLab:MaxCostPerRunUsd", 0.50m));
    public int MaxParallel => Math.Max(1, _config.GetValue("OcrLab:MaxParallel", 4));
    public decimal EstimateCallCost(OcrModelOption m) =>
        (Math.Max(0, _config.GetValue("OcrLab:EstimatedInputTokensPerImage", 1500)) * m.InputPricePerMillion
        + Math.Max(0, _config.GetValue("OcrLab:EstimatedOutputTokensPerCall", 500)) * m.OutputPricePerMillion) / 1_000_000m;

    public IReadOnlyList<OcrModelOption> UsableModels(IEnumerable<string>? keys, out string? error)
    {
        error = null;
        var selected = (keys ?? []).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (selected.Count == 0) { error = "Chọn ít nhất một model."; return []; }
        var models = new List<OcrModelOption>();
        foreach (var key in selected)
        {
            var model = _catalog.GetModels().FirstOrDefault(m => string.Equals(m.Key, key, StringComparison.OrdinalIgnoreCase));
            if (model == null || _catalog.GetProvider(model.ProviderName)?.HasKey != true)
            { error = $"Model {key} không có trong danh mục hoặc chưa có khóa API."; return []; }
            models.Add(model);
        }
        return models;
    }

    private static string? Extension(string? type) => type switch
    { "image/jpeg" => ".jpg", "image/png" => ".png", "image/webp" => ".webp", "application/pdf" => ".pdf", _ => null };
    private static bool IsPdf(string? type) => string.Equals(type, "application/pdf", StringComparison.OrdinalIgnoreCase);
    // Ảnh hoặc PDF, tối đa 10 MB (giống đường nộp giao dịch); PDF phải có chữ ký %PDF-.
    private static async Task<string?> ValidateImageAsync(IFormFile? image, CancellationToken ct)
    {
        if (image == null || image.Length == 0) return "Chọn một ảnh hoặc PDF chứng từ.";
        if (Extension(image.ContentType) == null) return "Chỉ nhận ảnh JPEG, PNG, WebP hoặc PDF.";
        if (image.Length > 10 * 1024 * 1024) return "File tối đa 10 MB.";
        if (IsPdf(image.ContentType) && !await RouterAiService.HasPdfSignatureAsync(image, ct)) return "File không phải PDF hợp lệ.";
        return null;
    }
    private static string? Cut(string? value, int length) => value == null ? null : value[..Math.Min(value.Length, length)];

    public Task<List<OcrTestSample>> GetSamplesAsync(CancellationToken ct) =>
        _db.OcrTestSamples.AsNoTracking().OrderByDescending(s => s.Id).ToListAsync(ct);

    private sealed record ExpectedJson(string? Adjustments, string? Redactions);

    // Kiểm tra dùng chung cho thêm và sửa mẫu (không gồm ảnh): độ dài, loại, số nguyên, điều chỉnh, vùng nhạy cảm.
    private static (ExpectedJson? Fields, string? Error) ValidateInput(OcrTestSampleInput input)
    {
        var validation = new List<ValidationResult>();
        if (!Validator.TryValidateObject(input, new ValidationContext(input), validation, true))
            return (null, "Nhãn bắt buộc; kiểm tra độ dài các trường của mẫu.");
        if (!OcrTestSample.Kinds.Contains(input.Kind)) return (null, "Loại chứng từ không hợp lệ.");
        if (input.ExpectedAmount is decimal amount && (decimal.Round(amount, 0) != amount || Math.Abs(amount) >= 1_000_000_000_000_000_000m))
            return (null, "Số tiền phải là số nguyên có tối đa 18 chữ số.");
        if (input.ExpectedDiscount is decimal discount && (discount < 0 || decimal.Round(discount, 0) != discount || discount >= 1_000_000_000_000_000_000m))
            return (null, "Giảm giá phải là số nguyên không âm (0 = không có giảm giá), tối đa 18 chữ số.");
        if (input.ExpectedSubtotal is decimal subtotal && (subtotal < 0 || decimal.Round(subtotal, 0) != subtotal || subtotal >= 1_000_000_000_000_000_000m))
            return (null, "Tạm tính phải là số nguyên không âm, tối đa 18 chữ số.");
        var (adjustmentsJson, adjustmentsError) = BuildExpectedAdjustments(input);
        if (adjustmentsError != null) return (null, adjustmentsError);
        var (redactionsJson, redactionsError) = BuildExpectedRedactions(input);
        if (redactionsError != null) return (null, redactionsError);
        if (input.ExpectedAmount == null && input.ExpectedDate == null && string.IsNullOrWhiteSpace(input.ExpectedMerchant)
            && string.IsNullOrWhiteSpace(input.ExpectedInvoiceNumber) && input.ExpectedDiscount == null
            && input.ExpectedSubtotal == null && adjustmentsJson == null && redactionsJson == null)
            return (null, "Nhập ít nhất một đáp án đúng.");
        return (new ExpectedJson(adjustmentsJson, redactionsJson), null);
    }

    private static void ApplyInput(OcrTestSample sample, OcrTestSampleInput input, ExpectedJson fields)
    {
        sample.Label = input.Label.Trim(); sample.Kind = input.Kind;
        sample.ExpectedAmount = input.ExpectedAmount; sample.ExpectedDiscount = input.ExpectedDiscount;
        sample.ExpectedSubtotal = input.ExpectedSubtotal; sample.ExpectedAdjustmentsJson = fields.Adjustments;
        sample.ExpectedRedactionsJson = fields.Redactions;
        sample.ExpectedDate = input.ExpectedDate; sample.ExpectedMerchant = input.ExpectedMerchant?.Trim();
        sample.ExpectedInvoiceNumber = input.ExpectedInvoiceNumber?.Trim(); sample.Note = input.Note?.Trim();
    }

    public async Task<(OcrTestSample? Sample, string? Error)> AddSampleAsync(IFormFile? image,
        OcrTestSampleInput input, string? userId, CancellationToken ct)
    {
        var error = await ValidateImageAsync(image, ct);
        if (error != null) return (null, error);
        var (fields, inputError) = ValidateInput(input);
        if (fields == null) return (null, inputError);
        var sample = new OcrTestSample
        {
            StoredFileName = Guid.NewGuid().ToString("N") + Extension(image!.ContentType),
            ContentType = image.ContentType, CreatedAt = DateTime.UtcNow, CreatedByUserId = Cut(userId, 450)
        };
        ApplyInput(sample, input, fields);
        var path = Path.Combine(_folder, sample.StoredFileName);
        try
        {
            await using (var stream = File.Create(path)) await image.CopyToAsync(stream, ct);
            _db.OcrTestSamples.Add(sample);
            await _db.SaveChangesAsync(ct);
            return (sample, null);
        }
        catch
        {
            if (File.Exists(path)) File.Delete(path);
            throw;
        }
    }

    public async Task<(OcrTestSample? Sample, string? Error)> UpdateSampleAsync(int id, IFormFile? image,
        OcrTestSampleInput input, CancellationToken ct)
    {
        var sample = await _db.OcrTestSamples.FindAsync([id], ct);
        if (sample == null) return (null, "Không tìm thấy mẫu.");
        var replace = image is { Length: > 0 };
        if (replace)
        {
            var imageError = await ValidateImageAsync(image, ct);
            if (imageError != null) return (null, imageError);
        }
        var (fields, inputError) = ValidateInput(input);
        if (fields == null) return (null, inputError);
        ApplyInput(sample, input, fields);
        string? newPath = null;
        string? oldPath = null;
        try
        {
            if (replace)
            {
                oldPath = SampleImagePath(sample);
                sample.StoredFileName = Guid.NewGuid().ToString("N") + Extension(image!.ContentType);
                sample.ContentType = image.ContentType;
                newPath = Path.Combine(_folder, sample.StoredFileName);
                await using (var stream = File.Create(newPath)) await image.CopyToAsync(stream, ct);
            }
            await _db.SaveChangesAsync(ct);
        }
        catch
        {
            if (newPath != null && File.Exists(newPath)) File.Delete(newPath);
            throw;
        }
        if (oldPath != null && File.Exists(oldPath)) File.Delete(oldPath);
        return (sample, null);
    }

    private static readonly System.Text.Json.JsonSerializerOptions Json = System.Text.Json.JsonSerializerOptions.Web;

    // Dòng điều chỉnh đúng nhập tay: bỏ dòng trống số tiền; tích "không có điều chỉnh" lưu []; không nhập gì thì null (không chấm).
    private static (string? Json, string? Error) BuildExpectedAdjustments(OcrTestSampleInput input)
    {
        var rows = (input.Adjustments ?? []).Where(r => r != null && r.Amount != null).ToList();
        if (rows.Count > InvoiceMath.MaxAdjustments) return (null, $"Tối đa {InvoiceMath.MaxAdjustments} dòng điều chỉnh.");
        if (input.NoAdjustments)
            return rows.Count > 0 ? (null, "Đã tích “không có điều chỉnh” nhưng vẫn có dòng điều chỉnh; bỏ tích hoặc xóa các dòng.") : ("[]", null);
        if (rows.Count == 0) return (null, null);
        var list = new List<object>();
        foreach (var row in rows)
        {
            var kind = row.Kind?.Trim().ToLowerInvariant();
            if (!AdjustmentKind.IsValid(kind)) return (null, "Loại dòng điều chỉnh không hợp lệ.");
            var amount = row.Amount!.Value;
            if (amount == 0 || decimal.Round(amount, 0) != amount || Math.Abs(amount) >= 1_000_000_000_000_000_000m)
                return (null, "Số tiền điều chỉnh phải là số nguyên khác 0 (giảm giá nhập số âm), tối đa 18 chữ số.");
            list.Add(new { kind, amount });
        }
        return (System.Text.Json.JsonSerializer.Serialize(list, Json), null);
    }

    private const int MaxRedactions = 60;

    private static bool TryParseUnit(string? text, out double value) =>
        double.TryParse(text?.Trim().Replace(',', '.'), System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out value) && double.IsFinite(value);

    // Vùng nhạy cảm đúng: bỏ dòng trống cả bốn số; tích "không có thông tin nhạy cảm" lưu []; không nhập gì thì null (không chấm).
    private static (string? Json, string? Error) BuildExpectedRedactions(OcrTestSampleInput input)
    {
        var rows = (input.Redactions ?? []).Where(r => r != null && !(string.IsNullOrWhiteSpace(r.X) && string.IsNullOrWhiteSpace(r.Y)
            && string.IsNullOrWhiteSpace(r.W) && string.IsNullOrWhiteSpace(r.H))).ToList();
        if (rows.Count > MaxRedactions) return (null, $"Tối đa {MaxRedactions} vùng nhạy cảm.");
        if (input.NoRedactions)
            return rows.Count > 0 ? (null, "Đã tích “ảnh không có thông tin nhạy cảm” nhưng vẫn có vùng; bỏ tích hoặc xóa các vùng.") : ("[]", null);
        if (rows.Count == 0) return (null, null);
        var list = new List<object>();
        foreach (var row in rows)
        {
            var kind = row.Kind?.Trim().ToLowerInvariant();
            if (kind == null || !OcrTestSample.RedactionKinds.Contains(kind)) return (null, "Loại vùng nhạy cảm không hợp lệ.");
            if (!TryParseUnit(row.X, out var x) || !TryParseUnit(row.Y, out var y) || !TryParseUnit(row.W, out var w) || !TryParseUnit(row.H, out var h))
                return (null, "Mỗi vùng nhạy cảm cần đủ bốn số x, y, rộng, cao.");
            if (!IsValidRegion(x, y, w, h))
                return (null, "Vùng nhạy cảm phải nằm trong ảnh: x, y từ 0, rộng và cao lớn hơn 0, x + rộng và y + cao không quá 1.");
            list.Add(new { kind, x = Math.Round(x, 4), y = Math.Round(y, 4), w = Math.Round(w, 4), h = Math.Round(h, 4) });
        }
        return (System.Text.Json.JsonSerializer.Serialize(list, Json), null);
    }

    private static bool IsValidRegion(double x, double y, double w, double h) =>
        x >= 0 && y >= 0 && w > 0 && h > 0 && x + w <= 1.0001 && y + h <= 1.0001;

    private sealed record StandardAdjustment(string? Kind, string? Label, decimal Amount);
    private sealed record StandardItem(string? Name, decimal Quantity, decimal UnitPrice, decimal LineTotal);
    private sealed record StandardRedaction(string? Kind, double X, double Y, double W, double H);
    private sealed record StandardEntry(string? Key, string? File, string? Label, string? Kind, string? Merchant, string? Date,
        string? InvoiceNumber, decimal? Total, decimal? Subtotal, decimal? Discount, List<StandardItem>? Items,
        List<StandardAdjustment>? Adjustments, string? Note, List<StandardRedaction>? Sensitive);

    private static bool IsPlainFileName(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name == Path.GetFileName(name) && !name.Contains("..")
        && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && name.EndsWith(".png", StringComparison.OrdinalIgnoreCase);

    // Chép đáp án từ answers.json vào mẫu (mẫu mới hoặc mẫu chuẩn đã có); không đụng tới ảnh.
    private static void ApplyStandardEntry(OcrTestSample sample, StandardEntry e)
    {
        sample.Label = Cut("[Chuẩn] " + e.Label!.Trim(), 100)!;
        sample.Kind = e.Kind!;
        sample.ExpectedAmount = e.Total;
        sample.ExpectedSubtotal = e.Subtotal;
        sample.ExpectedDiscount = e.Discount;
        sample.ExpectedDate = DateOnly.TryParseExact(e.Date, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None, out var d) ? d : null;
        sample.ExpectedMerchant = Cut(e.Merchant, 200);
        sample.ExpectedInvoiceNumber = Cut(e.InvoiceNumber, 100);
        sample.ExpectedAdjustmentsJson = System.Text.Json.JsonSerializer.Serialize(
            (e.Adjustments ?? []).Select(a => new { kind = AdjustmentKind.Normalize(a.Kind), amount = a.Amount }), Json);
        // Hóa đơn không liệt kê món: để null (không chấm món) vì model có thể hợp lý khi tự gộp một dòng.
        // Số lượng thập phân (1,25 kg) cũng không chấm được vì OcrLineItem.Quantity là số nguyên.
        sample.ExpectedItemsJson = e.Items is { Count: > 0 } && e.Items.All(i => i.Quantity == decimal.Truncate(i.Quantity))
            ? System.Text.Json.JsonSerializer.Serialize(e.Items.Select(i => new { quantity = (int)i.Quantity, lineTotal = i.LineTotal }), Json) : null;
        sample.ExpectedRedactionsJson = e.Sensitive == null ? null : System.Text.Json.JsonSerializer.Serialize(
            e.Sensitive.Select(b => new { kind = b.Kind, x = b.X, y = b.Y, w = b.W, h = b.H }), Json);
        sample.Note = Cut(e.Note, 500);
        sample.StandardKey = e.Key;
    }

    public async Task<(int Added, int Updated, string? Error)> ImportStandardSetAsync(string? userId, CancellationToken ct)
    {
        var answersPath = Path.Combine(_standardFolder, "answers.json");
        if (!File.Exists(answersPath)) return (0, 0, "Không tìm thấy bộ mẫu chuẩn (OcrSamples/standard/answers.json) trên máy chủ.");
        List<StandardEntry>? entries;
        try { entries = System.Text.Json.JsonSerializer.Deserialize<List<StandardEntry>>(await File.ReadAllTextAsync(answersPath, ct), Json); }
        catch (System.Text.Json.JsonException) { return (0, 0, "File answers.json của bộ mẫu chuẩn không đọc được."); }
        if (entries == null || entries.Count == 0) return (0, 0, "Bộ mẫu chuẩn không có mẫu nào.");

        // Kiểm tra toàn bộ trước khi sao chép để không nhập dở dang.
        foreach (var e in entries)
        {
            if (string.IsNullOrWhiteSpace(e.Key) || e.Key.Length > 100 || !IsPlainFileName(e.File) || string.IsNullOrWhiteSpace(e.Label)
                || !OcrTestSample.Kinds.Contains(e.Kind ?? "") || e.Discount < 0)
                return (0, 0, "answers.json của bộ mẫu chuẩn có mục không hợp lệ.");
            if ((e.Sensitive ?? []).Any(b => b == null || !OcrTestSample.RedactionKinds.Contains(b.Kind ?? "")
                    || !IsValidRegion(b.X, b.Y, b.W, b.H) || b.X > 1 || b.Y > 1 || b.W > 1 || b.H > 1))
                return (0, 0, $"answers.json của bộ mẫu chuẩn có vùng nhạy cảm không hợp lệ ở mẫu {e.Key}.");
            if (!File.Exists(Path.Combine(_standardFolder, e.File!)))
                return (0, 0, $"Thiếu ảnh {e.File} của bộ mẫu chuẩn trên máy chủ.");
        }

        var existing = new Dictionary<string, OcrTestSample>();
        foreach (var sample in await _db.OcrTestSamples.Where(x => x.StandardKey != null).ToListAsync(ct))
            existing.TryAdd(sample.StandardKey!, sample);
        var created = new List<(OcrTestSample Sample, string Path)>();
        var restored = new List<string>();
        var updated = 0;
        try
        {
            foreach (var e in entries)
            {
                if (existing.TryGetValue(e.Key!, out var current))
                {
                    ApplyStandardEntry(current, e);
                    // Giữ nguyên ảnh đã lưu; nếu file ảnh đã mất (vd. host mới) thì chép lại từ bộ mẫu chuẩn.
                    if (SampleImagePath(current) == null)
                    {
                        var restoredName = Guid.NewGuid().ToString("N") + ".png";
                        var restoredPath = Path.Combine(_folder, restoredName);
                        File.Copy(Path.Combine(_standardFolder, e.File!), restoredPath, false);
                        restored.Add(restoredPath);
                        current.StoredFileName = restoredName;
                        current.ContentType = "image/png";
                    }
                    updated++;
                    continue;
                }
                var stored = Guid.NewGuid().ToString("N") + ".png";
                var path = Path.Combine(_folder, stored);
                File.Copy(Path.Combine(_standardFolder, e.File!), path, false);
                var sample = new OcrTestSample
                {
                    StoredFileName = stored, ContentType = "image/png", CreatedAt = DateTime.UtcNow, CreatedByUserId = Cut(userId, 450)
                };
                ApplyStandardEntry(sample, e);
                existing[e.Key!] = sample;
                created.Add((sample, path));
                _db.OcrTestSamples.Add(sample);
            }
            await _db.SaveChangesAsync(ct);
        }
        catch
        {
            foreach (var (sample, path) in created)
            {
                _db.Entry(sample).State = EntityState.Detached;
                if (File.Exists(path)) File.Delete(path);
            }
            foreach (var path in restored)
                if (File.Exists(path)) File.Delete(path);
            throw;
        }
        return (created.Count, updated, null);
    }

    public async Task<bool> DeleteSampleAsync(int id, CancellationToken ct)
    {
        var sample = await _db.OcrTestSamples.FindAsync([id], ct);
        if (sample == null) return false;
        var path = SampleImagePath(sample);
        _db.OcrTestSamples.Remove(sample);
        await _db.SaveChangesAsync(ct);
        if (path != null) File.Delete(path);

        // Lần chạy đang chạy mà thiếu mẫu vừa xóa có thể đã hết bước còn lại: đóng lại thành completed.
        var running = await _db.OcrTestRuns.Where(r => r.Status == "running").ToListAsync(ct);
        foreach (var run in running.Where(r => r.SampleIds.Split(',').Contains(id.ToString())))
        {
            var gate = Gates.GetOrAdd(run.Id, _ => new());
            await gate.Mutex.WaitAsync(ct);
            try
            {
                await _db.Entry(run).ReloadAsync(ct);
                await TryCompleteAsync(run, ct);
                ReleaseGateIfIdle(run.Id, gate, run.Status);
            }
            finally { gate.Mutex.Release(); }
        }
        return true;
    }

    public Task<OcrTestSample?> GetSampleAsync(int id, CancellationToken ct) =>
        _db.OcrTestSamples.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct);

    public string? SampleImagePath(OcrTestSample s)
    {
        try
        {
            var path = Path.GetFullPath(Path.Combine(_folder, s.StoredFileName));
            return path.StartsWith(_folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                && File.Exists(path) ? path : null;
        }
        catch (ArgumentException) { return null; }
        catch (NotSupportedException) { return null; }
    }

    private static FormFile ImageFile(MemoryStream stream, string name, string type) =>
        new(stream, 0, stream.Length, "file", name) { Headers = new HeaderDictionary(), ContentType = type };

    public async Task<(List<OcrExtractionResult> Results, string? Error)> QuickTestAsync(IFormFile? image,
        IEnumerable<string>? modelKeys, CancellationToken ct)
    {
        var error = await ValidateImageAsync(image, ct);
        if (error != null) return ([], error);
        var models = UsableModels(modelKeys, out error);
        if (error != null) return ([], error);
        var cost = models.Sum(EstimateCallCost);
        if (cost > CostCapUsd) return ([], $"Chi phí ước tính ${cost:0.######} vượt trần ${CostCapUsd:0.######}.");
        using var buffer = new MemoryStream();
        await image!.CopyToAsync(buffer, ct);
        var bytes = buffer.ToArray();
        var results = await Task.WhenAll(models.Select(async (m, i) =>
        {
            using var stream = new MemoryStream(bytes, false);
            return await _ai.ExtractReceiptAsync(ImageFile(stream, "quick-test" + Extension(image.ContentType), image.ContentType), i, m.Key, ct);
        }));
        return (results.ToList(), null);
    }

    public async Task<RunEstimate> EstimateRunAsync(IEnumerable<string>? modelKeys, IEnumerable<int>? sampleIds, string? mode, CancellationToken ct)
    {
        var models = UsableModels(modelKeys, out var error);
        var requested = (sampleIds ?? []).Distinct().ToArray();
        // Không chọn mẫu nào thì KHÔNG chạy (không tự dùng toàn bộ mẫu, tránh tốn tiền ngoài ý muốn).
        if (requested.Length == 0) error ??= "Chọn ít nhất một mẫu.";
        var ids = requested.Length == 0
            ? []
            : await _db.OcrTestSamples.AsNoTracking().Where(s => requested.Contains(s.Id)).OrderBy(s => s.Id).Select(s => s.Id).ToListAsync(ct);
        if (ids.Count == 0) error ??= "Bộ thử chưa có mẫu hợp lệ.";
        if (mode is not ("parallel" or "sequential")) error ??= "Chọn chế độ chạy song song hoặc lần lượt.";
        if (string.Join(',', models.Select(m => m.Key)).Length > 1000 || string.Join(',', ids).Length > 4000
            || (long)models.Count * ids.Count > int.MaxValue) error ??= "Lần chạy có quá nhiều model hoặc mẫu.";
        var estimates = models.Select(m => new ModelEstimate(m, EstimateCallCost(m), EstimateCallCost(m) * ids.Count)).ToList();
        var total = estimates.Sum(m => m.TotalCostUsd);
        return new(estimates, ids, mode ?? "", error == null ? models.Count * ids.Count : 0, total, CostCapUsd, total > CostCapUsd, error);
    }

    public async Task<(OcrTestRun? Run, string? Error)> CreateRunAsync(IEnumerable<string>? modelKeys,
        IEnumerable<int>? sampleIds, string? mode, string? userId, CancellationToken ct)
    {
        var estimate = await EstimateRunAsync(modelKeys, sampleIds, mode, ct);
        if (estimate.Error != null) return (null, estimate.Error);
        if (estimate.ExceedsCap) return (null, $"Chi phí ước tính ${estimate.TotalEstimateUsd:0.######} vượt trần ${estimate.CostCapUsd:0.######}.");
        var run = new OcrTestRun
        {
            Mode = estimate.Mode, ModelKeys = string.Join(',', estimate.Models.Select(m => m.Model.Key)),
            SampleIds = string.Join(',', estimate.SampleIds), TotalCalls = estimate.Calls,
            EstimatedCostUsd = estimate.TotalEstimateUsd, CostCapUsd = estimate.CostCapUsd,
            CreatedAt = DateTime.UtcNow, CreatedByUserId = Cut(userId, 450)
        };
        _db.OcrTestRuns.Add(run);
        await _db.SaveChangesAsync(ct);
        _logger.LogInformation("Tạo lần chạy OCR {RunId}, người dùng {UserId}, model {ModelKeys}, {SampleCount} mẫu, {Calls} lần gọi",
            run.Id, userId, run.ModelKeys, estimate.SampleIds.Count, run.TotalCalls);
        return (run, null);
    }

    private static StepResult ToDto(OcrTestResult r) => new(r.Id, r.SampleId, r.ModelKey, r.ModelId,
        r.IsFallback, r.Message, r.Merchant, r.TransactionDate, r.Amount, r.InvoiceNumber,
        r.AmountConfidence, r.DateConfidence, r.MerchantConfidence, r.InvoiceConfidence,
        r.AmountCorrect, r.DateCorrect, r.MerchantCorrect, r.InvoiceCorrect,
        r.ElapsedMs, r.InputTokens, r.OutputTokens, r.CostUsd, r.ErrorKind,
        r.Subtotal, r.DiscountAmount, r.DiscountNote, r.DiscountCorrect,
        r.AdjustmentsJson, r.SubtotalCorrect, r.AdjustmentsMatched, r.AdjustmentsExpected, r.AdjustmentsExtra, r.AdjustmentsCorrect,
        r.ItemsMatched, r.ItemsExpected, r.ItemsExtra, r.ItemsCorrect);

    public async Task<StepOutcome> RunStepAsync(int runId, int sampleId, string modelKey, CancellationToken ct)
    {
        var gate = Gates.GetOrAdd(runId, _ => new());
        var pair = (sampleId, modelKey.ToUpperInvariant());
        OcrTestRun run = null!;
        OcrTestSample sample;
        OcrModelOption model;
        byte[] bytes;
        // Mọi lối thoát sớm (đã dừng, mẫu bị xóa, chạm trần...) đều thả khóa nếu lần chạy không còn chạy
        // và không còn bước nào đang giữ chỗ; bước đang chạy của request khác giữ Pending nên khóa không bị thả.
        string? seenStatus = null;
        var reserved = false;
        await gate.Mutex.WaitAsync(ct);
        try
        {
            var found = await _db.OcrTestRuns.FindAsync([runId], ct);
            if (found == null) return new(StepKind.NotFound, "Không tìm thấy lần chạy.");
            run = found;
            seenStatus = run.Status;
            if (run.Status != "running") return new(StepKind.Conflict, "Lần chạy đã dừng.", true, run.Status);
            var key = run.ModelKeys.Split(',').FirstOrDefault(k => string.Equals(k, modelKey, StringComparison.OrdinalIgnoreCase));
            if (key == null || !run.SampleIds.Split(',').Contains(sampleId.ToString()))
                return new(StepKind.BadRequest, "Mẫu hoặc model không thuộc lần chạy.", false, run.Status);
            var foundSample = await _db.OcrTestSamples.FindAsync([sampleId], ct);
            if (foundSample == null) return new(StepKind.BadRequest, "Mẫu đã bị xóa.", false, run.Status);
            sample = foundSample;
            var existing = await _db.OcrTestResults.AsNoTracking().FirstOrDefaultAsync(r => r.RunId == runId && r.SampleId == sampleId && r.ModelKey == key, ct);
            if (existing != null) return new(StepKind.Ok, RunStatus: run.Status, Result: ToDto(existing));
            if (gate.Pending.ContainsKey(pair)) return new(StepKind.Conflict, "Bước này đang chạy; tải lại sau khi hoàn tất.", true, run.Status);
            var models = UsableModels([key], out var error);
            if (error != null) return new(StepKind.BadRequest, error, false, run.Status);
            model = models[0];
            var costs = await _db.OcrTestResults.AsNoTracking().Where(r => r.RunId == runId).Select(r => new { r.ModelKey, r.CostUsd }).ToListAsync(ct);
            decimal EstimateKey(string k) => _catalog.GetModels().FirstOrDefault(m => m.Key == k) is { } m ? EstimateCallCost(m) : run.CostCapUsd;
            var spent = costs.Sum(r => r.CostUsd ?? EstimateKey(r.ModelKey));
            if (spent + gate.Pending.Values.Sum() + EstimateCallCost(model) > run.CostCapUsd)
            {
                run.Status = "cap-reached"; run.FinishedAt = DateTime.UtcNow;
                await _db.SaveChangesAsync(ct);
                _logger.LogInformation("Lần chạy OCR {RunId} chạm trần, người dùng {UserId}, model {ModelKeys}, {Done}/{Calls} kết quả",
                    run.Id, run.CreatedByUserId, run.ModelKeys, costs.Count, run.TotalCalls);
                return new(StepKind.Conflict, $"Đã chạm trần chi phí ${run.CostCapUsd:0.######}.", true, run.Status);
            }
            var path = SampleImagePath(sample);
            if (path == null) return new(StepKind.BadRequest, "Không tìm thấy ảnh mẫu.", false, run.Status);
            bytes = await File.ReadAllBytesAsync(path, ct);
            gate.Pending.Add(pair, EstimateCallCost(model));
            reserved = true;
        }
        finally
        {
            if (!reserved)
            {
                // Lần chạy không tồn tại thì coi như đã dừng; chạm trần cập nhật run.Status nên seenStatus phải đọc lại.
                var status = seenStatus == null ? "missing" : run.Status;
                ReleaseGateIfIdle(runId, gate, status);
            }
            gate.Mutex.Release();
        }

        try
        {
            using var stream = new MemoryStream(bytes, false);
            var extraction = await _ai.ExtractReceiptAsync(ImageFile(stream, $"sample-{sample.Id}{Extension(sample.ContentType)}", sample.ContentType), 0, model.Key, ct);
            var adjustmentScore = OcrScoring.ScoreAdjustments(OcrScoring.ParseExpectedAdjustments(sample.ExpectedAdjustmentsJson), extraction.Adjustments);
            var itemScore = OcrScoring.ScoreItems(OcrScoring.ParseExpectedItems(sample.ExpectedItemsJson), extraction.Items);
            var result = new OcrTestResult
            {
                RunId = runId, SampleId = sampleId, ModelKey = Cut(model.Key, 100)!, ModelId = Cut(extraction.ModelId, 200),
                IsFallback = extraction.IsFallback, Message = Cut(extraction.Message, 500),
                Merchant = Cut(extraction.MerchantName, 200), TransactionDate = Cut(extraction.TransactionDate, 20),
                Amount = extraction.TotalAmount, InvoiceNumber = Cut(extraction.InvoiceNumber, 100),
                AmountConfidence = extraction.AmountConfidence, DateConfidence = extraction.DateConfidence,
                MerchantConfidence = extraction.MerchantConfidence, InvoiceConfidence = extraction.InvoiceConfidence,
                AmountCorrect = OcrScoring.AmountCorrect(sample.ExpectedAmount, extraction.TotalAmount),
                DateCorrect = OcrScoring.DateCorrect(sample.ExpectedDate, extraction.TransactionDate),
                MerchantCorrect = OcrScoring.MerchantCorrect(sample.ExpectedMerchant, extraction.MerchantName),
                InvoiceCorrect = OcrScoring.InvoiceCorrect(sample.ExpectedInvoiceNumber, extraction.InvoiceNumber),
                Subtotal = extraction.Subtotal, DiscountAmount = extraction.DiscountAmount, DiscountNote = Cut(extraction.DiscountNote, 200),
                ItemsJson = extraction.Items is { Count: > 0 } ? System.Text.Json.JsonSerializer.Serialize(extraction.Items, System.Text.Json.JsonSerializerOptions.Web) : null,
                DiscountCorrect = OcrScoring.DiscountCorrect(sample.ExpectedDiscount, extraction.DiscountAmount),
                AdjustmentsJson = extraction.Adjustments is { } adjustments ? System.Text.Json.JsonSerializer.Serialize(adjustments, System.Text.Json.JsonSerializerOptions.Web) : null,
                SubtotalCorrect = OcrScoring.SubtotalCorrect(sample.ExpectedSubtotal, extraction.Subtotal),
                AdjustmentsMatched = adjustmentScore?.Matched, AdjustmentsExpected = adjustmentScore?.Expected,
                AdjustmentsExtra = adjustmentScore?.Extra, AdjustmentsCorrect = adjustmentScore?.AllCorrect,
                ItemsMatched = itemScore?.Matched, ItemsExpected = itemScore?.Expected,
                ItemsExtra = itemScore?.Extra, ItemsCorrect = itemScore?.AllCorrect,
                ElapsedMs = extraction.ElapsedMs, InputTokens = extraction.InputTokens,
                OutputTokens = extraction.OutputTokens, CostUsd = extraction.EstimatedCostUsd, ErrorKind = Cut(extraction.ErrorKind, 20),
                CreatedAt = DateTime.UtcNow
            };
            await gate.Mutex.WaitAsync(ct);
            try
            {
                await _db.Entry(run).ReloadAsync(ct);
                if (!await _db.OcrTestSamples.AnyAsync(s => s.Id == sampleId, ct))
                    return new(StepKind.BadRequest, "Mẫu đã bị xóa trong khi chạy.", false, run.Status);
                _db.OcrTestResults.Add(result);
                try { await _db.SaveChangesAsync(ct); }
                catch (DbUpdateException)
                {
                    _db.Entry(result).State = EntityState.Detached;
                    var existing = await _db.OcrTestResults.AsNoTracking().FirstOrDefaultAsync(r => r.RunId == runId && r.SampleId == sampleId && r.ModelKey == model.Key, ct);
                    if (existing == null) throw;
                    result = existing;
                }
                await TryCompleteAsync(run, ct);
                gate.Pending.Remove(pair);
                return new(StepKind.Ok, RunStatus: run.Status, Result: ToDto(result));
            }
            finally { gate.Mutex.Release(); }
        }
        finally
        {
            await gate.Mutex.WaitAsync(CancellationToken.None);
            try
            {
                gate.Pending.Remove(pair);
                ReleaseGateIfIdle(runId, gate, run.Status);
            }
            finally { gate.Mutex.Release(); }
        }
    }

    /// <summary>Gọi khi đang giữ Mutex của lần chạy: đóng lần chạy khi mọi cặp (mẫu còn tồn tại, model) đã có kết quả.</summary>
    private async Task<bool> TryCompleteAsync(OcrTestRun run, CancellationToken ct)
    {
        if (run.Status != "running") return false;
        var sampleIds = run.SampleIds.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();
        var keys = run.ModelKeys.Split(',', StringSplitOptions.RemoveEmptyEntries);
        var existing = await _db.OcrTestSamples.AsNoTracking().Where(s => sampleIds.Contains(s.Id)).Select(s => s.Id).ToListAsync(ct);
        var results = await _db.OcrTestResults.AsNoTracking()
            .Where(r => r.RunId == run.Id && existing.Contains(r.SampleId)).Select(r => new { r.SampleId, r.ModelKey }).ToListAsync(ct);
        var done = results.Where(r => keys.Contains(r.ModelKey)).Select(r => (r.SampleId, r.ModelKey)).Distinct().Count();
        if (existing.Count * keys.Length - done > 0) return false;
        run.Status = "completed"; run.FinishedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<(bool Success, string? Error, int Removed)> RetryApiErrorsAsync(int runId, CancellationToken ct)
    {
        var gate = Gates.GetOrAdd(runId, _ => new());
        await gate.Mutex.WaitAsync(ct);
        try
        {
            var run = await _db.OcrTestRuns.FindAsync([runId], ct);
            if (run == null) return (false, "Không tìm thấy lần chạy.", 0);
            if (run.Status == "cap-reached") return (false, "Lần chạy đã chạm trần chi phí.", 0);
            if (run.Status is not ("completed" or "stopped" or "running")) return (false, "Trạng thái lần chạy không cho phép chạy lại.", 0);
            var failed = await _db.OcrTestResults
                .Where(r => r.RunId == runId && r.ErrorKind == OcrErrorKind.Api && _db.OcrTestSamples.Any(s => s.Id == r.SampleId))
                .ToListAsync(ct);
            if (failed.Count == 0) return (false, "Không có bước lỗi gọi API để chạy lại.", 0);
            _db.OcrTestResults.RemoveRange(failed);
            run.Status = "stopped"; run.FinishedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);
            _logger.LogInformation("Chạy lại {Count} bước lỗi gọi API của lần chạy OCR {RunId}, người dùng {UserId}",
                failed.Count, runId, run.CreatedByUserId);
            ReleaseGateIfIdle(runId, gate, run.Status);
            return (true, null, failed.Count);
        }
        finally { gate.Mutex.Release(); }
    }

    public async Task<bool> SetRunStatusAsync(int runId, string status, CancellationToken ct)
    {
        var gate = Gates.GetOrAdd(runId, _ => new());
        await gate.Mutex.WaitAsync(ct);
        try
        {
            var run = await _db.OcrTestRuns.FindAsync([runId], ct);
            if (run == null || !(run.Status == "running" && status == "stopped" || run.Status == "stopped" && status == "running")) return false;
            run.Status = status; run.FinishedAt = status == "stopped" ? DateTime.UtcNow : null;
            await _db.SaveChangesAsync(ct);
            _logger.LogInformation("Đổi trạng thái lần chạy OCR {RunId}: {Status}, người dùng {UserId}, model {ModelKeys}, {Calls} lần gọi",
                run.Id, status, run.CreatedByUserId, run.ModelKeys, run.TotalCalls);
            ReleaseGateIfIdle(runId, gate, run.Status);
            return true;
        }
        finally { gate.Mutex.Release(); }
    }

    public async Task<RunDetail?> GetRunAsync(int runId, CancellationToken ct)
    {
        var run = await _db.OcrTestRuns.AsNoTracking().FirstOrDefaultAsync(r => r.Id == runId, ct);
        if (run == null) return null;
        var ids = run.SampleIds.Split(',').Select(int.Parse).ToArray();
        var samples = await _db.OcrTestSamples.AsNoTracking().Where(s => ids.Contains(s.Id)).OrderBy(s => s.Id).ToListAsync(ct);
        var results = await _db.OcrTestResults.AsNoTracking().Where(r => r.RunId == runId).ToListAsync(ct);
        var keys = run.ModelKeys.Split(',');
        var done = results.Select(r => (r.SampleId, r.ModelKey)).ToHashSet();
        var pending = samples.SelectMany(s => keys.Where(k => !done.Contains((s.Id, k))).Select(k => new PendingStep(s.Id, k))).ToList();
        var leaderboard = keys.Select(key =>
        {
            var model = _catalog.GetModels().FirstOrDefault(m => m.Key == key);
            var rows = results.Where(r => r.ModelKey == key).ToList();
            // Lỗi gọi API không tính đúng/sai và không tính vào thời gian trung bình.
            var scored = rows.Where(r => r.ErrorKind != OcrErrorKind.Api).ToList();
            FieldScore Score(Func<OcrTestResult, bool?> select) => new(scored.Count(r => select(r) == true), scored.Count(r => select(r) != null));
            LineScore Lines(Func<OcrTestResult, int?> matched, Func<OcrTestResult, int?> expected, Func<OcrTestResult, int?> extra) =>
                new(scored.Sum(r => matched(r) ?? 0), scored.Sum(r => expected(r) ?? 0), scored.Sum(r => extra(r) ?? 0));
            return new ModelLeaderboard(key, model?.Name ?? key, model != null, rows.Count,
                scored.Count(r => r.IsFallback), rows.Count - scored.Count,
                Score(r => r.AmountCorrect), Score(r => r.DateCorrect), Score(r => r.MerchantCorrect), Score(r => r.InvoiceCorrect), Score(r => r.DiscountCorrect),
                scored.Count == 0 ? 0 : scored.Average(r => r.ElapsedMs), rows.Sum(r => r.CostUsd ?? 0), rows.Any(r => r.CostUsd == null),
                Score(r => r.SubtotalCorrect), Score(r => r.AdjustmentsCorrect), Lines(r => r.AdjustmentsMatched, r => r.AdjustmentsExpected, r => r.AdjustmentsExtra),
                Score(r => r.ItemsCorrect), Lines(r => r.ItemsMatched, r => r.ItemsExpected, r => r.ItemsExtra));
        }).ToList();
        return new(run, samples, results, pending, leaderboard);
    }

    public Task<List<OcrTestRun>> GetRecentRunsAsync(int take, CancellationToken ct) =>
        _db.OcrTestRuns.AsNoTracking().OrderByDescending(r => r.Id).Take(Math.Clamp(take, 1, 20)).ToListAsync(ct);
}
