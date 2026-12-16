using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Wigo.Data;
using Wigo.Models.Enums;

namespace Wigo.Services;

public class RouterAiService : IRouterAiService
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _config;
    private readonly WigoDbContext _context;
    private readonly ILogger<RouterAiService> _logger;

    private const string DefaultBaseUrl = "https://generativelanguage.googleapis.com/v1beta/openai";
    private const string DefaultModel = "gemini-3.8-flash";

    private sealed record AiSettings(string ApiKey, string BaseUrl, string Model, bool HasKey);

    public RouterAiService(IHttpClientFactory httpClientFactory, IConfiguration config, WigoDbContext context, ILogger<RouterAiService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _config = config;
        _context = context;
        _logger = logger;
    }

    private AiSettings ReadSettings(bool vision)
    {
        var apiKey = NormalizeApiKey(_config["RouterAi:ApiKey"]);
        var baseUrl = OrDefault(_config["RouterAi:BaseUrl"], DefaultBaseUrl).TrimEnd('/');
        var model = OrDefault(_config[vision ? "RouterAi:VisionModel" : "RouterAi:ChatModel"], DefaultModel);
        var hasKey = !string.IsNullOrEmpty(apiKey) && apiKey != "YOUR_ROUTER_AI_API_KEY";
        return new AiSettings(apiKey, baseUrl, model, hasKey);
    }

    private static string OrDefault(string? value, string fallback) =>
        string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();

    /// <summary>POST {BaseUrl}/chat/completions with a JSON payload. The caller disposes the response.</summary>
    private async Task<HttpResponseMessage> PostChatAsync(AiSettings settings, object payload, CancellationToken cancellationToken)
    {
        var client = _httpClientFactory.CreateClient("RouterAi");
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{settings.BaseUrl}/chat/completions")
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.ApiKey);
        return await client.SendAsync(request, cancellationToken);
    }

    private static string Truncate(string? text, int max = 500) =>
        string.IsNullOrEmpty(text) ? "" : text.Length <= max ? text : text[..max];

    private static OcrExtractionResult Failed(IFormFile file, int fileIndex, string message) => new(
        FileIndex: fileIndex,
        FileName: file.FileName,
        Success: true,
        IsFallback: true,
        MerchantName: null,
        MerchantConfidence: 0,
        TransactionDate: null,
        DateConfidence: 0,
        TotalAmount: null,
        AmountConfidence: 0,
        SuggestedDescription: null,
        DescriptionConfidence: 0,
        SuggestedType: "chi",
        NeedsReview: true,
        Message: message);

    public async Task<OcrExtractionResult> ExtractReceiptAsync(IFormFile file, int fileIndex = 0, CancellationToken cancellationToken = default)
    {
        var settings = ReadSettings(vision: true);
        var isImage = file.ContentType.StartsWith("image/");

        if (!settings.HasKey || !isImage)
        {
            if (!settings.HasKey)
                _logger.LogInformation("OCR skipped for {FileName}: RouterAi:ApiKey is not configured", file.FileName);
            else
                _logger.LogInformation("OCR skipped for {FileName}: content type {ContentType} is not an image", file.FileName, file.ContentType);

            return new OcrExtractionResult(
                FileIndex: fileIndex,
                FileName: file.FileName,
                Success: true,
                IsFallback: true,
                MerchantName: null,
                MerchantConfidence: 0,
                TransactionDate: DateTime.Now.ToString("yyyy-MM-dd"),
                DateConfidence: 100,
                TotalAmount: null,
                AmountConfidence: 0,
                SuggestedDescription: Path.GetFileNameWithoutExtension(file.FileName),
                DescriptionConfidence: 50,
                SuggestedType: "chi",
                NeedsReview: true,
                Message: "Chế độ nhập thủ công: vui lòng kiểm tra và điền thông tin chứng từ."
            );
        }

        var contentLength = 0;
        try
        {
            using var ms = new MemoryStream();
            await file.CopyToAsync(ms, cancellationToken);
            var dataUrl = $"data:{file.ContentType};base64,{Convert.ToBase64String(ms.ToArray())}";

            var systemPrompt = """
                You are a Vietnamese financial receipt & bank-transfer OCR extractor for WIGO.
                Pay close attention to handwritten bills: if handwriting is blurry or ambiguous, output a confidence score below 85.
                Return ONLY valid JSON with these exact keys:
                {
                  "merchantName": "string or null",
                  "merchantConfidence": 0-100,
                  "transactionDate": "YYYY-MM-DD or null",
                  "dateConfidence": 0-100,
                  "totalAmount": number (positive integer in VND) or null,
                  "amountConfidence": 0-100,
                  "suggestedDescription": "short Vietnamese summary",
                  "descriptionConfidence": 0-100,
                  "suggestedType": "chi" or "thu",
                  "invoiceNumber": "string or null",
                  "invoiceConfidence": 0-100,
                  "transactionTime": "HH:mm or null",
                  "items": [ { "name": "string", "quantity": integer, "unitPrice": number } ]
                }
                Do not include markdown code fences.
                """;

            var jsonMode = _config.GetValue("RouterAi:JsonMode", true);
            var payload = new Dictionary<string, object?>
            {
                ["model"] = settings.Model,
                ["temperature"] = 0.1,
                ["messages"] = new object[]
                {
                    new { role = "system", content = systemPrompt },
                    new
                    {
                        role = "user",
                        content = new object[]
                        {
                            new { type = "text", text = "Trích xuất thông tin hóa đơn / biên lai chuyển khoản này sang JSON." },
                            new { type = "image_url", image_url = new { url = dataUrl } }
                        }
                    }
                }
            };
            if (jsonMode) payload["response_format"] = new { type = "json_object" };

            using var response = await PostChatAsync(settings, payload, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(cancellationToken);
                _logger.LogWarning("OCR request for {FileName} failed: HTTP {StatusCode}, model {Model}, base URL {BaseUrl}, body: {Body}",
                    file.FileName, (int)response.StatusCode, settings.Model, settings.BaseUrl, Truncate(body));
                return Failed(file, fileIndex, $"Không thể gọi dịch vụ AI ({(int)response.StatusCode}), chuyển sang nhập thủ công.");
            }

            var rawJson = await response.Content.ReadAsStringAsync(cancellationToken);
            using var doc = JsonDocument.Parse(rawJson);
            var content = doc.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString() ?? "{}";
            content = content.Replace("```json", "").Replace("```", "").Trim();
            contentLength = content.Length;

            using var extracted = JsonDocument.Parse(content);
            var root = extracted.RootElement;

            string? merchant = root.TryGetProperty("merchantName", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString() : null;
            int mConf = root.TryGetProperty("merchantConfidence", out var mc) && mc.ValueKind == JsonValueKind.Number ? mc.GetInt32() : 70;

            string? txDate = root.TryGetProperty("transactionDate", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString() : null;
            int dConf = root.TryGetProperty("dateConfidence", out var dc) && dc.ValueKind == JsonValueKind.Number ? dc.GetInt32() : 70;

            decimal? amount = root.TryGetProperty("totalAmount", out var a) && a.ValueKind == JsonValueKind.Number ? a.GetDecimal() : null;
            int aConf = root.TryGetProperty("amountConfidence", out var ac) && ac.ValueKind == JsonValueKind.Number ? ac.GetInt32() : 70;

            string? desc = root.TryGetProperty("suggestedDescription", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString() : null;
            int sConf = root.TryGetProperty("descriptionConfidence", out var sc) && sc.ValueKind == JsonValueKind.Number ? sc.GetInt32() : 70;

            string? txType = root.TryGetProperty("suggestedType", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : "chi";

            string? invoice = root.TryGetProperty("invoiceNumber", out var inv) && inv.ValueKind == JsonValueKind.String ? inv.GetString() : null;
            int iConf = root.TryGetProperty("invoiceConfidence", out var ic) && ic.ValueKind == JsonValueKind.Number ? ic.GetInt32() : 0;
            string? txTime = root.TryGetProperty("transactionTime", out var tt) && tt.ValueKind == JsonValueKind.String ? tt.GetString() : null;
            var items = new List<OcrLineItem>();
            if (root.TryGetProperty("items", out var its) && its.ValueKind == JsonValueKind.Array)
            {
                foreach (var it in its.EnumerateArray())
                {
                    var name = it.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null;
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    var qty = it.TryGetProperty("quantity", out var q) && q.ValueKind == JsonValueKind.Number && q.TryGetInt32(out var qi) ? qi : 1;
                    var price = it.TryGetProperty("unitPrice", out var up) && up.ValueKind == JsonValueKind.Number ? up.GetDecimal() : 0;
                    items.Add(new OcrLineItem(name!, qty, price));
                }
            }

            bool needsReview = mConf < 85 || dConf < 85 || aConf < 85 || sConf < 85 || amount == null;
            string statusMsg = needsReview
                ? "Có trường độ tin cậy < 85% (chữ viết tay/mờ) — Vui lòng kiểm tra lại trước khi gửi."
                : "Độ tin cậy ≥ 85% — Sẵn sàng xác nhận.";

            return new OcrExtractionResult(
                FileIndex: fileIndex,
                FileName: file.FileName,
                Success: true,
                IsFallback: false,
                MerchantName: merchant,
                MerchantConfidence: mConf,
                TransactionDate: txDate,
                DateConfidence: dConf,
                TotalAmount: amount,
                AmountConfidence: aConf,
                SuggestedDescription: desc,
                DescriptionConfidence: sConf,
                SuggestedType: txType,
                NeedsReview: needsReview,
                Message: statusMsg,
                InvoiceNumber: invoice,
                InvoiceConfidence: iConf,
                TransactionTime: txTime,
                Items: items
            );
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (TaskCanceledException)
        {
            _logger.LogWarning("OCR timed out for {FileName} after {Seconds}s", file.FileName, _config.GetValue("RouterAi:TimeoutSeconds", 60));
            return Failed(file, fileIndex, "Lỗi đọc chứng từ tự động, vui lòng kiểm tra và nhập thủ công.");
        }
        catch (JsonException ex)
        {
            _logger.LogWarning("OCR response for {FileName} is not valid JSON: {Error} (content length {Length})",
                file.FileName, ex.Message, contentLength);
            return Failed(file, fileIndex, "Lỗi đọc chứng từ tự động, vui lòng kiểm tra và nhập thủ công.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "OCR failed for {FileName}", file.FileName);
            return Failed(file, fileIndex, "Lỗi đọc chứng từ tự động, vui lòng kiểm tra và nhập thủ công.");
        }
    }

    public async Task<List<OcrExtractionResult>> ExtractReceiptBatchAsync(IReadOnlyList<IFormFile> files, CancellationToken cancellationToken = default)
    {
        using var throttler = new SemaphoreSlim(5);
        var tasks = files.Take(20).Select(async (file, idx) =>
        {
            await throttler.WaitAsync(cancellationToken);
            try
            {
                return await ExtractReceiptAsync(file, idx, cancellationToken);
            }
            finally
            {
                throttler.Release();
            }
        });

        var results = await Task.WhenAll(tasks);
        return results.OrderBy(r => r.FileIndex).ToList();
    }
    public async Task<string> AskWigoAsync(string userMessage, string? imageBase64 = null, int? projectId = null, CancellationToken cancellationToken = default)
    {
        var project = projectId.HasValue
            ? await _context.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == projectId.Value, cancellationToken)
            : await _context.Projects.AsNoTracking().FirstOrDefaultAsync(cancellationToken);

        var query = _context.Expenses.AsNoTracking().AsQueryable();
        if (project != null)
            query = query.Where(e => e.ProjectId == project.Id);

        var expenses = await query.OrderByDescending(e => e.CreatedDate).Take(30).ToListAsync(cancellationToken);
        var recorded = expenses.Where(e => e.Status == ExpenseStatus.Recorded).ToList();

        var totalIncome = recorded.Where(e => e.Amount > 0).Sum(e => e.Amount);
        var totalExpense = recorded.Where(e => e.Amount < 0).Sum(e => Math.Abs(e.Amount));
        var balance = totalIncome - totalExpense;
        var pendingCount = expenses.Count(e => e.Status == ExpenseStatus.Pending);

        var recentLines = string.Join("\n", expenses.Take(10).Select(e =>
            $"- [UII-{e.Id:D4}] {e.CreatedDate:dd/MM}: {e.Description} | {(e.Amount >= 0 ? "+" : "-")}{Math.Abs(e.Amount):N0}đ | Trạng thái: {e.Status}"));

        var contextSummary = $"""
            Dự án: {project?.Name ?? "WIGO"} (Ngân sách mục tiêu: {project?.Budget ?? 0:N0} VNĐ)
            - Tổng thu đã ghi nhận: {totalIncome:N0} VNĐ
            - Tổng chi đã ghi nhận: {totalExpense:N0} VNĐ
            - Tồn quỹ thực tế: {balance:N0} VNĐ
            - Giao dịch đang chờ duyệt: {pendingCount}
            10 giao dịch gần nhất:
            {(string.IsNullOrEmpty(recentLines) ? "Chưa có giao dịch nào." : recentLines)}
            """;

        var settings = ReadSettings(vision: !string.IsNullOrEmpty(imageBase64));

        if (!settings.HasKey)
        {
            return $"Số liệu thực tế từ sổ quỹ:\n• Tổng thu: {totalIncome:N0} ₫\n• Tổng chi: {totalExpense:N0} ₫\n• Tồn quỹ: {balance:N0} ₫\n• Chờ duyệt: {pendingCount} giao dịch.\n\n(Thêm RouterAi:ApiKey vào appsettings.json để bật phân tích AI hội thoại).";
        }

        var systemPrompt = $"Bạn là Trợ lý WIGO, chuyên viên quản lý tài chính dự án minh bạch. Dựa vào số liệu sau đây để trả lời câu hỏi ngắn gọn, chính xác bằng tiếng Việt.\n\n[SỐ LIỆU HỆ THỐNG]:\n{contextSummary}";

        object[] messages = !string.IsNullOrEmpty(imageBase64)
            ? [
                new { role = "system", content = systemPrompt },
                new
                {
                    role = "user",
                    content = new object[]
                    {
                        new { type = "text", text = string.IsNullOrWhiteSpace(userMessage) ? "Hãy phân tích và trích xuất thông tin tài chính từ hình ảnh chứng từ này." : userMessage },
                        new { type = "image_url", image_url = new { url = imageBase64 } }
                    }
                }
              ]
            : [
                new { role = "system", content = systemPrompt },
                new { role = "user", content = userMessage }
              ];

        var payload = new { model = settings.Model, messages, temperature = 0.2, max_tokens = 512 };

        using var response = await PostChatAsync(settings, payload, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var err = await response.Content.ReadAsStringAsync(cancellationToken);
            _logger.LogWarning("AI chat request failed: HTTP {StatusCode}, model {Model}, base URL {BaseUrl}, body: {Body}",
                (int)response.StatusCode, settings.Model, settings.BaseUrl, Truncate(err));
            throw new InvalidOperationException($"AI service returned {(int)response.StatusCode}");
        }

        var responseJson = await response.Content.ReadAsStringAsync(cancellationToken);
        using var doc = JsonDocument.Parse(responseJson);
        return doc.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString() ?? "Không có phản hồi.";
    }
    private static string NormalizeApiKey(string? rawKey)
    {
        if (string.IsNullOrWhiteSpace(rawKey)) return string.Empty;
        var cleaned = rawKey.Trim().Trim('"', '\'');
        if (cleaned.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            cleaned = cleaned["Bearer ".Length..].Trim();
        return cleaned;
    }
}