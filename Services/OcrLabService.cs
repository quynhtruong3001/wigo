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

    public async Task<(OcrTestSample? Sample, string? Error)> AddSampleAsync(IFormFile? image,
        OcrTestSampleInput input, string? userId, CancellationToken ct)
    {
        var error = await ValidateImageAsync(image, ct);
        if (error != null) return (null, error);
        var validation = new List<ValidationResult>();
        if (!Validator.TryValidateObject(input, new ValidationContext(input), validation, true))
            return (null, "Nhãn bắt buộc; kiểm tra độ dài các trường của mẫu.");
        if (!OcrTestSample.Kinds.Contains(input.Kind)) return (null, "Loại chứng từ không hợp lệ.");
        if (input.ExpectedAmount == null && input.ExpectedDate == null && string.IsNullOrWhiteSpace(input.ExpectedMerchant)
            && string.IsNullOrWhiteSpace(input.ExpectedInvoiceNumber) && input.ExpectedDiscount == null) return (null, "Nhập ít nhất một đáp án đúng.");
        if (input.ExpectedAmount is decimal amount && (decimal.Round(amount, 0) != amount || Math.Abs(amount) >= 1_000_000_000_000_000_000m))
            return (null, "Số tiền phải là số nguyên có tối đa 18 chữ số.");
        if (input.ExpectedDiscount is decimal discount && (discount < 0 || decimal.Round(discount, 0) != discount || discount >= 1_000_000_000_000_000_000m))
            return (null, "Giảm giá phải là số nguyên không âm (0 = không có giảm giá), tối đa 18 chữ số.");
        var sample = new OcrTestSample
        {
            Label = input.Label.Trim(), Kind = input.Kind, ExpectedAmount = input.ExpectedAmount, ExpectedDiscount = input.ExpectedDiscount,
            ExpectedDate = input.ExpectedDate, ExpectedMerchant = input.ExpectedMerchant?.Trim(),
            ExpectedInvoiceNumber = input.ExpectedInvoiceNumber?.Trim(), Note = input.Note?.Trim(),
            StoredFileName = Guid.NewGuid().ToString("N") + Extension(image!.ContentType),
            ContentType = image.ContentType, CreatedAt = DateTime.UtcNow, CreatedByUserId = Cut(userId, 450)
        };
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
        var query = _db.OcrTestSamples.AsNoTracking();
        if (requested.Length > 0) query = query.Where(s => requested.Contains(s.Id));
        var ids = await query.OrderBy(s => s.Id).Select(s => s.Id).ToListAsync(ct);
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
        r.Subtotal, r.DiscountAmount, r.DiscountNote, r.DiscountCorrect);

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
            return new ModelLeaderboard(key, model?.Name ?? key, model != null, rows.Count,
                scored.Count(r => r.IsFallback), rows.Count - scored.Count,
                Score(r => r.AmountCorrect), Score(r => r.DateCorrect), Score(r => r.MerchantCorrect), Score(r => r.InvoiceCorrect), Score(r => r.DiscountCorrect),
                scored.Count == 0 ? 0 : scored.Average(r => r.ElapsedMs), rows.Sum(r => r.CostUsd ?? 0), rows.Any(r => r.CostUsd == null));
        }).ToList();
        return new(run, samples, results, pending, leaderboard);
    }

    public Task<List<OcrTestRun>> GetRecentRunsAsync(int take, CancellationToken ct) =>
        _db.OcrTestRuns.AsNoTracking().OrderByDescending(r => r.Id).Take(Math.Clamp(take, 1, 20)).ToListAsync(ct);
}
