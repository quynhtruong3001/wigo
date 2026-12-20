using System.Net.Http.Headers;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Wigo.Data;
using Wigo.Models;
using Wigo.Models.Enums;
using Wigo.Services.Rules;
using Wigo.ViewModels;
using static Wigo.Services.OcrModelCatalog;

namespace Wigo.Services;

public class RouterAiService : IRouterAiService
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _config;
    private readonly WigoDbContext _context;
    private readonly ILogger<RouterAiService> _logger;

    private readonly IOcrModelCatalog _catalog;

    private sealed record AiSettings(string ApiKey, string BaseUrl, string Model, bool HasKey);

    public RouterAiService(IHttpClientFactory httpClientFactory, IConfiguration config, WigoDbContext context, ILogger<RouterAiService> logger, IOcrModelCatalog catalog)
    {
        _httpClientFactory = httpClientFactory;
        _config = config;
        _context = context;
        _logger = logger;
        _catalog = catalog;
    }

    private AiSettings ReadSettings(bool vision)
    {
        var apiKey = NormalizeApiKey(_config["RouterAi:ApiKey"]);
        var baseUrl = OrDefault(_config["RouterAi:BaseUrl"], DefaultBaseUrl).TrimEnd('/');
        var model = OrDefault(_config[vision ? "RouterAi:VisionModel" : "RouterAi:ChatModel"], DefaultModel);
        var hasKey = !string.IsNullOrEmpty(apiKey) && apiKey != "YOUR_ROUTER_AI_API_KEY";
        return new AiSettings(apiKey, baseUrl, model, hasKey);
    }

    /// <summary>Gửi JSON đến API chat/completions; bên gọi giải phóng phản hồi.</summary>
    private async Task<HttpResponseMessage> PostChatAsync(string baseUrl, string apiKey, object payload, CancellationToken cancellationToken)
    {
        var client = _httpClientFactory.CreateClient("RouterAi");
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/chat/completions")
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        return await client.SendAsync(request, cancellationToken);
    }

    private static string Truncate(string? text, int max = 500) =>
        string.IsNullOrEmpty(text) ? "" : text.Length <= max ? text : text[..max];

    /// <summary>Đọc điểm tin cậy dung sai: chấp nhận số thực, chuỗi, thang 0-1 hoặc 0-100; ngoài khoảng thì kẹp về 0..100.</summary>
    /// <summary>Đọc số tiền (số hoặc chuỗi số) từ JSON; không đọc được thì null.</summary>
    private static decimal? ReadMoney(JsonElement parent, string name)
    {
        if (!parent.TryGetProperty(name, out var e)) return null;
        if (e.ValueKind == JsonValueKind.Number) return e.TryGetDecimal(out var d) ? Math.Abs(d) : null;
        if (e.ValueKind == JsonValueKind.String && decimal.TryParse(e.GetString(), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var v)) return Math.Abs(v);
        return null;
    }

    /// <summary>Đọc số có dấu (số hoặc chuỗi số) từ JSON; không đọc được thì null.</summary>
    private static decimal? ReadSigned(JsonElement parent, string name)
    {
        if (!parent.TryGetProperty(name, out var e)) return null;
        if (e.ValueKind == JsonValueKind.Number) return e.TryGetDecimal(out var d) ? d : null;
        if (e.ValueKind == JsonValueKind.String && decimal.TryParse(e.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var v)) return v;
        return null;
    }

    /// <summary>
    /// Các món model trả (name, quantity, unitPrice, discounts[], vatRate, lineTotal). Giảm giá món lấy độ lớn dương; món không tên bị bỏ.
    /// Dữ liệu cũ chỉ có name/quantity/unitPrice vẫn đọc như trước.
    /// </summary>
    internal static List<OcrLineItem> ParseItems(JsonElement root)
    {
        var items = new List<OcrLineItem>();
        if (!root.TryGetProperty("items", out var its) || its.ValueKind != JsonValueKind.Array) return items;
        foreach (var it in its.EnumerateArray())
        {
            if (it.ValueKind != JsonValueKind.Object) continue;
            var name = it.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null;
            if (string.IsNullOrWhiteSpace(name)) continue;
            var qty = it.TryGetProperty("quantity", out var q) && q.ValueKind == JsonValueKind.Number
                ? (q.TryGetInt32(out var qi) ? qi : (int)Math.Clamp(Math.Round(q.GetDouble()), 1, int.MaxValue)) : 1;
            if (qty < 1) qty = 1;
            var price = it.TryGetProperty("unitPrice", out var up) && up.ValueKind == JsonValueKind.Number ? up.GetDecimal() : 0;
            List<InvoiceItemDiscount>? discounts = null;
            if (it.TryGetProperty("discounts", out var ds) && ds.ValueKind == JsonValueKind.Array)
            {
                foreach (var d in ds.EnumerateArray())
                {
                    if (d.ValueKind != JsonValueKind.Object) continue;
                    var amt = ReadMoney(d, "amount");
                    if (amt is not > 0) continue;
                    var label = d.TryGetProperty("label", out var dl) && dl.ValueKind == JsonValueKind.String ? Truncate(dl.GetString()?.Trim(), 100) : null;
                    (discounts ??= new()).Add(new InvoiceItemDiscount(string.IsNullOrWhiteSpace(label) ? null : label, amt.Value));
                }
            }
            var vat = ReadMoney(it, "vatRate");
            if (vat is > 100) vat = null;
            var lineTotal = ReadSigned(it, "lineTotal"); // giữ dấu âm cho dòng trả hàng
            items.Add(new OcrLineItem(name!, qty, price, discounts, vat, lineTotal));
        }
        return items;
    }

    /// <summary>
    /// Mảng "adjustments" có thứ tự { kind, label, amount (có dấu), rate, included }. Model hay trả giảm giá là số dương nên dòng discount được đổi sang âm
    /// (các loại khác giữ nguyên dấu, để luật kiểm tra báo). Thuế thiếu "included" coi là true (giá đã gồm VAT).
    /// Null khi phản hồi không có trường "adjustments".
    /// </summary>
    internal static List<InvoiceAdjustment>? ParseAdjustments(JsonElement root)
    {
        if (!root.TryGetProperty("adjustments", out var arr) || arr.ValueKind != JsonValueKind.Array) return null;
        var raw = new List<InvoiceAdjustment>();
        foreach (var a in arr.EnumerateArray())
        {
            if (a.ValueKind != JsonValueKind.Object) continue;
            var kind = AdjustmentKind.Normalize(a.TryGetProperty("kind", out var k) && k.ValueKind == JsonValueKind.String ? k.GetString() : null);
            var amount = ReadSigned(a, "amount");
            if (amount == null) continue;
            if (kind == AdjustmentKind.Discount && amount > 0) amount = -amount;
            var label = a.TryGetProperty("label", out var l) && l.ValueKind == JsonValueKind.String ? l.GetString() : null;
            var rate = ReadMoney(a, "rate");
            bool? included = a.TryGetProperty("included", out var inc) && inc.ValueKind is JsonValueKind.True or JsonValueKind.False ? inc.GetBoolean() : null;
            raw.Add(new InvoiceAdjustment(kind, label, amount.Value, rate, included));
        }
        return InvoiceMath.Sanitize(raw);
    }

    private static int ReadConfidence(JsonElement root, string name, int fallback)
    {
        if (!root.TryGetProperty(name, out var element)) return fallback;
        double value;
        if (element.ValueKind == JsonValueKind.Number)
            value = element.GetDouble();
        else if (element.ValueKind == JsonValueKind.String)
        {
            var text = element.GetString()?.Trim().TrimEnd('%').Trim();
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) return fallback;
        }
        else return fallback;

        if (double.IsNaN(value) || double.IsInfinity(value)) return fallback;
        if (value > 0 && value <= 1) value *= 100;
        return (int)Math.Clamp(Math.Round(value, MidpointRounding.AwayFromZero), 0, 100);
    }

    internal static OcrExtractionResult Failed(IFormFile file, int fileIndex, string message, string errorKind,
        string? modelKey = null, string? modelId = null, long elapsedMs = 0,
        int? inputTokens = null, int? outputTokens = null, decimal? estimatedCostUsd = null) => new(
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
        Message: message, ModelKey: modelKey, ModelId: modelId, ElapsedMs: elapsedMs,
        InputTokens: inputTokens, OutputTokens: outputTokens, EstimatedCostUsd: estimatedCostUsd, ErrorKind: errorKind);

    public async Task<OcrExtractionResult> ExtractReceiptAsync(IFormFile file, int fileIndex = 0, string? modelKey = null, CancellationToken cancellationToken = default)
    {
        var model = await _catalog.ResolveAsync(modelKey, cancellationToken);
        return await ExtractWithModelAsync(file, fileIndex, modelKey, model, cancellationToken);
    }

    private async Task<OcrExtractionResult> ExtractWithModelAsync(IFormFile file, int fileIndex, string? requestedKey, ResolvedOcrModel? model, CancellationToken cancellationToken)
    {
        if (model == null)
        {
            _logger.LogWarning("Không tìm thấy model OCR {ModelKey}", requestedKey);
            return Failed(file, fileIndex, "Không tìm thấy model OCR đã chọn, chuyển sang nhập thủ công.", OcrErrorKind.Config, requestedKey);
        }
        var isImage = file.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase);
        var isPdf = string.Equals(file.ContentType, "application/pdf", StringComparison.OrdinalIgnoreCase);

        // Lý do không gọi AI (null = gọi được). PDF chỉ gửi khi model hỗ trợ, ≤ MaxPdfBytes và đúng chữ ký %PDF.
        string? skipMessage = null;
        if (!model.Provider.HasKey)
        {
            _logger.LogInformation("OCR skipped for {FileName}: provider {Provider} has no API key (model {ModelKey})", file.FileName, model.Provider.Name, model.ModelKey);
            skipMessage = "Chế độ nhập thủ công: vui lòng kiểm tra và điền thông tin chứng từ.";
        }
        else if (isPdf)
        {
            if (model.PdfMode == PdfInputMode.None)
            {
                _logger.LogInformation("OCR skipped for {FileName}: model {ModelKey} has PdfInput=none", file.FileName, model.ModelKey);
                skipMessage = "Model OCR đang chọn chưa đọc được PDF, vui lòng kiểm tra và nhập thủ công.";
            }
            else if (file.Length > MaxPdfBytes)
            {
                skipMessage = $"PDF lớn hơn {MaxPdfBytes / 1024 / 1024} MB nên không đọc tự động, vui lòng nhập thủ công.";
            }
            else if (!await HasPdfSignatureAsync(file, cancellationToken))
            {
                skipMessage = "File không phải PDF hợp lệ, vui lòng nhập thủ công.";
            }
        }
        else if (!isImage)
        {
            _logger.LogInformation("OCR skipped for {FileName}: content type {ContentType} is not an image or PDF (model {ModelKey}, provider {Provider})", file.FileName, file.ContentType, model.ModelKey, model.Provider.Name);
            skipMessage = "Chế độ nhập thủ công: vui lòng kiểm tra và điền thông tin chứng từ.";
        }

        if (skipMessage != null)
        {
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
                Message: skipMessage,
                ModelKey: model.ModelKey, ModelId: model.ModelId, ErrorKind: OcrErrorKind.Config
            );
        }

        var contentLength = 0;
        var stopwatch = new Stopwatch();
        int? inputTokens = null;
        int? outputTokens = null;
        decimal? estimatedCostUsd = null;
        OcrExtractionResult Failure(string message, string errorKind) => Failed(file, fileIndex, message, errorKind,
            model.ModelKey, model.ModelId, stopwatch.ElapsedMilliseconds, inputTokens, outputTokens, estimatedCostUsd);
        try
        {
            using var ms = new MemoryStream();
            await file.CopyToAsync(ms, cancellationToken);
            var dataUrl = $"data:{(isPdf ? "application/pdf" : file.ContentType)};base64,{Convert.ToBase64String(ms.ToArray())}";
            object filePart = !isPdf || model.PdfMode == PdfInputMode.ImageUrl
                ? new { type = "image_url", image_url = new { url = dataUrl } }
                : new { type = "file", file = new { filename = PdfFileName(file.FileName), file_data = dataUrl } };

            var systemPrompt = """
                You are a Vietnamese financial receipt & bank-transfer OCR extractor for WIGO.
                Pay close attention to handwritten bills: if handwriting is blurry or ambiguous, output a confidence score below 85.
                Return ONLY valid JSON with these exact keys:
                {
                  "merchantName": "string or null",
                  "merchantConfidence": 0-100,
                  "transactionDate": "YYYY-MM-DD or null",
                  "dateConfidence": 0-100,
                  "subtotal": number (positive integer in VND) or null,
                  "adjustments": [ { "kind": "discount" | "fee" | "tax" | "other", "label": "string, as printed", "amount": number (SIGNED integer in VND), "rate": number or null, "included": true | false | null } ],
                  "totalAmount": number (positive integer in VND) or null,
                  "amountConfidence": 0-100,
                  "suggestedDescription": "short Vietnamese summary",
                  "descriptionConfidence": 0-100,
                  "suggestedType": "chi" or "thu",
                  "invoiceNumber": "string or null",
                  "invoiceConfidence": 0-100,
                  "taxCode": "string or null",
                  "invoiceSymbol": "string or null",
                  "transactionTime": "HH:mm or null",
                  "sender": { "name": "string or null", "account": "string or null", "bank": "string or null" } or null,
                  "receiver": { "name": "string or null", "account": "string or null", "bank": "string or null" } or null,
                  "items": [ { "name": "string", "quantity": integer, "unitPrice": number, "discounts": [ { "label": "string", "amount": number (positive integer in VND) } ], "vatRate": number or null, "lineTotal": number or null } ]
                }
                "totalAmount" is the FINAL amount the customer actually paid, after all discounts, promotions and vouchers
                (the line such as "Tổng thanh toán", "Khách phải trả", "Thành tiền sau giảm"). It is NOT the pre-discount goods total.
                "subtotal" is the goods total BEFORE invoice-level adjustments ("Tiền hàng", "Tạm tính", "Cộng tiền hàng"); use null if the receipt has no such line.
                "adjustments" is the ORDERED list of every line that changes the payable total besides the goods themselves, in the order printed. Use [] when there are none.
                  - "amount" is SIGNED by its effect on the total: kind "discount" is NEGATIVE, "fee" and "tax" are POSITIVE, "other" may be either sign.
                  - kind "discount": every voucher / promotion / coupon / "Giảm giá" / "Chiết khấu" at INVOICE level, one entry per line. A Shopee/Lazada/Grab order can have several
                    (e.g. voucher của shop -30000, voucher của sàn -50000, giảm giá phí vận chuyển / freeship -15000): list each separately.
                  - kind "fee": service charge ("Phí dịch vụ 5%", rate 5), shipping ("Phí vận chuyển" +30000), packaging, platform fee, tip ("Tiền tip / boa").
                  - kind "tax": VAT ("Thuế GTGT", "VAT 8%", rate 8). Set "included": false when VAT is printed as a SEPARATE line that is ADDED to the total
                    (e.g. Tiền hàng 1.000.000 + VAT 8% 80.000 = 1.080.000). Set "included": true when the printed prices already include VAT and the line is only informational
                    (e.g. "Giá đã bao gồm VAT 8%"); then amount is the VAT part contained in the total and it is NOT added again. When you cannot tell, use true.
                  - kind "other": anything else that changes the total, e.g. rounding ("Làm tròn", usually small, either sign) or a deposit; copy the printed label.
                  - "rate" is the percentage printed on the line (5 for 5%) or null.
                  Do NOT put a line in "adjustments" if it is merely a per-item discount: those go in that item's "discounts".
                Per item: "discounts" lists discounts that apply to THAT line only (positive amounts, e.g. "Giảm 10.000"); "vatRate" is the VAT percent printed for that line (8, 10) or null;
                "lineTotal" is the amount printed for that line AFTER its own discounts ("Thành tiền") or null when the receipt prints none (NEGATIVE for a returned-goods line, e.g. "Trả hàng"). unitPrice is the price of ONE unit before discounts.
                Consistency: sum of lineTotal (or quantity x unitPrice - discounts) + sum of adjustments that are not "included" VAT = totalAmount. Re-check your numbers against this before answering.
                "taxCode" is the seller's tax code ("Mã số thuế" / MST of the seller, digits only, optionally with a branch suffix); null when absent.
                "invoiceSymbol" is the invoice series / symbol ("Ký hiệu hóa đơn" / "Ký hiệu", e.g. 1C24TAA); null when absent.
                "sender" / "receiver": ONLY for a bank-transfer screenshot or receipt: who sent the money ("Người chuyển", "Từ tài khoản", "Tài khoản nguồn") and who received it
                ("Người nhận", "Đến tài khoản", "Tên người thụ hưởng"): "name" as printed (account-holder name), "account" = account number or phone number as printed (keep any masking such as 0071***345),
                "bank" = bank name as printed. Use null for each part you cannot read, and null for the whole object when the file is not a transfer (a normal invoice or receipt).
                For a bank transfer or e-wallet payment, "merchantName" is the RECIPIENT (payee) name exactly as printed (same as receiver.name), never the bank or wallet name.
                "invoiceNumber" is the invoice number; when the document has none, use the transaction reference ("Mã giao dịch", "Mã tham chiếu", "Số tham chiếu", "Mã GD") for a bank transfer / e-wallet,
                or the order / trip code ("Mã đơn", "Mã đơn hàng", "Mã chuyến") for a delivery / ride-hailing / shopping app screenshot. Copy it exactly as printed; null when none.
                Do not include markdown code fences.
                """;

            var payload = new Dictionary<string, object?>
            {
                ["model"] = model.ModelId,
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
                            filePart
                        }
                    }
                }
            };
            if (model.JsonMode) payload["response_format"] = new { type = "json_object" };
            if (!string.IsNullOrEmpty(model.ReasoningEffort)) payload["reasoning_effort"] = model.ReasoningEffort;
            if (model.Provider.ProviderPreferences() is { } providerPrefs) payload["provider"] = providerPrefs;

            stopwatch.Start();
            using var response = await PostChatAsync(model.Provider.BaseUrl, model.Provider.ApiKey, payload, cancellationToken);
            var rawJson = await response.Content.ReadAsStringAsync(cancellationToken);

            // Một số nhà cung cấp vẫn trả usage khi HTTP lỗi.
            using var doc = TryParseResponse(rawJson);
            if (doc != null && doc.RootElement.ValueKind == JsonValueKind.Object &&
                doc.RootElement.TryGetProperty("usage", out var usage) && usage.ValueKind == JsonValueKind.Object)
            {
                inputTokens = ReadTokenCount(usage, "prompt_tokens");
                outputTokens = ReadTokenCount(usage, "completion_tokens");
                if (inputTokens.HasValue && outputTokens.HasValue &&
                    (model.InputPricePerMillion > 0 || model.OutputPricePerMillion > 0))
                    estimatedCostUsd = (inputTokens.Value * model.InputPricePerMillion +
                        outputTokens.Value * model.OutputPricePerMillion) / 1_000_000m;
            }

            if (!response.IsSuccessStatusCode)
            {
                stopwatch.Stop();
                _logger.LogWarning("OCR request for {FileName} failed: HTTP {StatusCode}, model {ModelKey} ({ModelId}), provider {Provider}, base URL {BaseUrl}, body: {Body}",
                    file.FileName, (int)response.StatusCode, model.ModelKey, model.ModelId, model.Provider.Name, model.Provider.BaseUrl, Truncate(rawJson));
                if (response.StatusCode == System.Net.HttpStatusCode.NotFound && model.Provider.EffectiveDataCollection == DataCollectionMode.Deny)
                    return Failure("Không có nhà cung cấp phù hợp với chính sách dữ liệu (data_collection=deny): model này chỉ có nhà cung cấp có thể lưu hoặc huấn luyện trên dữ liệu. Chọn model khác hoặc đặt DataCollection=allow cho nhà cung cấp (không khuyến nghị với dữ liệu thật). Chuyển sang nhập thủ công.", OcrErrorKind.Api);
                return Failure($"Không thể gọi dịch vụ AI ({(int)response.StatusCode}), chuyển sang nhập thủ công.", OcrErrorKind.Api);
            }

            if (doc == null) throw new JsonException("Phản hồi API không phải JSON hợp lệ.");
            var content = doc.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString() ?? "{}";
            content = content.Replace("```json", "").Replace("```", "").Trim();
            contentLength = content.Length;

            using var extracted = JsonDocument.Parse(content);
            var root = extracted.RootElement;

            string? merchant = root.TryGetProperty("merchantName", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString() : null;
            int mConf = ReadConfidence(root, "merchantConfidence", 70);

            string? txDate = root.TryGetProperty("transactionDate", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString() : null;
            int dConf = ReadConfidence(root, "dateConfidence", 70);

            decimal? amount = root.TryGetProperty("totalAmount", out var a) && a.ValueKind == JsonValueKind.Number ? a.GetDecimal() : null;
            int aConf = ReadConfidence(root, "amountConfidence", 70);

            string? desc = root.TryGetProperty("suggestedDescription", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString() : null;
            int sConf = ReadConfidence(root, "descriptionConfidence", 70);

            string? txType = root.TryGetProperty("suggestedType", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : "chi";

            string? invoice = root.TryGetProperty("invoiceNumber", out var inv) && inv.ValueKind == JsonValueKind.String ? inv.GetString() : null;
            int iConf = ReadConfidence(root, "invoiceConfidence", 0);
            string? taxCode = root.TryGetProperty("taxCode", out var tc) && tc.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(tc.GetString()) ? tc.GetString()!.Trim() : null;
            string? invoiceSymbol = root.TryGetProperty("invoiceSymbol", out var isy) && isy.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(isy.GetString()) ? isy.GetString()!.Trim() : null;
            string? ReadStr(JsonElement parent, string name, int max) =>
                parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var pv) && pv.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(pv.GetString())
                    ? (pv.GetString()!.Trim().Length > max ? pv.GetString()!.Trim()[..max] : pv.GetString()!.Trim()) : null;
            // Phản hồi cũ không có "sender" / "receiver": tất cả null.
            root.TryGetProperty("sender", out var senderEl);
            root.TryGetProperty("receiver", out var receiverEl);
            // Chuyển khoản: model hay để merchantName null và đặt người nhận ở receiver.name → lấy tên người nhận làm đơn vị.
            if (string.IsNullOrWhiteSpace(merchant) && ReadStr(receiverEl, "name", 200) is { } receiverName)
            {
                merchant = receiverName;
                mConf = Math.Max(mConf, 85); // model để null thì độ tin cậy thường là 0
            }
            string? txTime = root.TryGetProperty("transactionTime", out var tt) && tt.ValueKind == JsonValueKind.String ? tt.GetString() : null;
            decimal? printedSubtotal = ReadMoney(root, "subtotal");
            var items = ParseItems(root);
            var adjustments = ParseAdjustments(root);
            // Model cũ chỉ trả "discount" (tổng giảm giá): đổi thành một dòng điều chỉnh loại giảm giá.
            if ((adjustments == null || adjustments.Count == 0) && root.TryGetProperty("discount", out var disc))
            {
                decimal? legacyAmount = null;
                string? legacyNote = null;
                if (disc.ValueKind == JsonValueKind.Object)
                {
                    legacyAmount = ReadMoney(disc, "amount");
                    legacyNote = disc.TryGetProperty("description", out var dn) && dn.ValueKind == JsonValueKind.String ? dn.GetString() : null;
                }
                else if (disc.ValueKind == JsonValueKind.Number)
                {
                    legacyAmount = Math.Abs(disc.GetDecimal());
                }
                if (legacyAmount is > 0)
                    adjustments = InvoiceMath.Sanitize(InvoiceMath.FromLegacyDiscount(legacyAmount, legacyNote));
            }
            // Code cũ đọc subtotal / discount: subtotal = tạm tính in trên hóa đơn, thiếu thì tổng thành tiền các món; discount = −Σ dòng giảm giá.
            var wigoItems = items.Select(i => new WigoExpenseItem(i.Name, i.Quantity, i.UnitPrice, i.Discounts, i.VatRate, i.LineTotal)).ToList();
            decimal? subtotal = printedSubtotal;
            if (subtotal is not > 0 && wigoItems.Any(i => i.UnitPrice != 0 || i.LineTotal.HasValue))
            {
                var itemsSum = InvoiceMath.ItemsSubtotal(wigoItems);
                subtotal = itemsSum > 0 ? itemsSum : null;
            }
            decimal? discountAmount = InvoiceMath.LegacyDiscount(adjustments);
            string? discountNote = InvoiceMath.LegacyDiscountNote(adjustments);

            bool needsReview = mConf < 85 || dConf < 85 || aConf < 85 || sConf < 85 || amount == null;
            string statusMsg = needsReview
                ? "Có trường độ tin cậy < 85% (chữ viết tay/mờ) — Vui lòng kiểm tra lại trước khi gửi."
                : "Độ tin cậy ≥ 85% — Sẵn sàng xác nhận.";
            stopwatch.Stop();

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
                Items: items,
                Subtotal: subtotal,
                DiscountAmount: discountAmount,
                DiscountNote: discountNote,
                TaxCode: taxCode,
                InvoiceSymbol: invoiceSymbol,
                Adjustments: adjustments,
                SenderName: ReadStr(senderEl, "name", 200), SenderAccount: ReadStr(senderEl, "account", 50), SenderBank: ReadStr(senderEl, "bank", 100),
                ReceiverName: ReadStr(receiverEl, "name", 200), ReceiverAccount: ReadStr(receiverEl, "account", 50), ReceiverBank: ReadStr(receiverEl, "bank", 100),
                ModelKey: model.ModelKey, ModelId: model.ModelId, ElapsedMs: stopwatch.ElapsedMilliseconds,
                InputTokens: inputTokens, OutputTokens: outputTokens, EstimatedCostUsd: estimatedCostUsd
            );
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (TaskCanceledException)
        {
            stopwatch.Stop();
            _logger.LogWarning("OCR timed out for {FileName} after {Seconds}s (model {ModelKey}, provider {Provider})", file.FileName, _config.GetValue("RouterAi:TimeoutSeconds", 60), model.ModelKey, model.Provider.Name);
            return Failure("Lỗi đọc chứng từ tự động, vui lòng kiểm tra và nhập thủ công.", OcrErrorKind.Api);
        }
        catch (HttpRequestException ex)
        {
            stopwatch.Stop();
            _logger.LogError(ex, "OCR failed for {FileName} (model {ModelKey}, provider {Provider})", file.FileName, model.ModelKey, model.Provider.Name);
            return Failure("Lỗi đọc chứng từ tự động, vui lòng kiểm tra và nhập thủ công.", OcrErrorKind.Api);
        }
        catch (JsonException ex)
        {
            stopwatch.Stop();
            _logger.LogWarning("OCR response for {FileName} is not valid JSON: {Error} (content length {Length}, model {ModelKey}, provider {Provider})",
                file.FileName, ex.Message, contentLength, model.ModelKey, model.Provider.Name);
            return Failure("Lỗi đọc chứng từ tự động, vui lòng kiểm tra và nhập thủ công.", OcrErrorKind.Parse);
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            _logger.LogError(ex, "OCR failed for {FileName} (model {ModelKey}, provider {Provider})", file.FileName, model.ModelKey, model.Provider.Name);
            return Failure("Lỗi đọc chứng từ tự động, vui lòng kiểm tra và nhập thủ công.", OcrErrorKind.Parse);
        }
    }

    /// <summary>Kích thước PDF tối đa gửi cho AI (quá thì rơi về nhập tay).</summary>
    public const int MaxFilesPerBatch = 20;

    public const long MaxPdfBytes = 10 * 1024 * 1024;

    private static string PdfFileName(string name)
    {
        var baseName = Path.GetFileNameWithoutExtension(name);
        return (string.IsNullOrWhiteSpace(baseName) ? "document" : baseName) + ".pdf";
    }

    /// <summary>Kiểm tra 5 byte đầu là "%PDF-" (loại file đặt tên .pdf nhưng không phải PDF).</summary>
    public static async Task<bool> HasPdfSignatureAsync(IFormFile file, CancellationToken ct)
    {
        var head = new byte[5];
        await using var stream = file.OpenReadStream();
        var read = 0;
        while (read < head.Length)
        {
            var n = await stream.ReadAsync(head.AsMemory(read), ct);
            if (n == 0) break;
            read += n;
        }
        return read == 5 && head[0] == '%' && head[1] == 'P' && head[2] == 'D' && head[3] == 'F' && head[4] == '-';
    }

    private static JsonDocument? TryParseResponse(string json)
    {
        try { return JsonDocument.Parse(json); }
        catch (JsonException) { return null; }
    }

    private static int? ReadTokenCount(JsonElement usage, string name) =>
        usage.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var count)
            ? count : null;

    public async Task<List<OcrExtractionResult>> ExtractReceiptBatchAsync(IReadOnlyList<IFormFile> files, string? modelKey = null, CancellationToken cancellationToken = default)
    {
        // Resolve model (có truy vấn DB) một lần cho cả batch.
        var model = await _catalog.ResolveAsync(modelKey, cancellationToken);
        using var throttler = new SemaphoreSlim(5);
        var tasks = files.Take(MaxFilesPerBatch).Select(async (file, idx) =>
        {
            await throttler.WaitAsync(cancellationToken);
            try
            {
                return await ExtractWithModelAsync(file, idx, modelKey, model, cancellationToken);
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

        var payload = new Dictionary<string, object?>
        {
            ["model"] = settings.Model, ["messages"] = messages, ["temperature"] = 0.2, ["max_tokens"] = 512
        };
        if (_catalog.GetLegacyProvider().ProviderPreferences() is { } chatPrefs) payload["provider"] = chatPrefs;

        using var response = await PostChatAsync(settings.BaseUrl, settings.ApiKey, payload, cancellationToken);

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
}
