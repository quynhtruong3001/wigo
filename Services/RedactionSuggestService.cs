using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Wigo.Services;

/// <summary>
/// Gợi ý vùng cần che trên ảnh một trang chứng từ bằng model vision mặc định (1w31).
/// Chỉ gợi ý tọa độ; người duyệt vẫn tự xem, sửa và xác nhận. Không lưu dữ liệu, không ghi log ảnh hay nội dung model trả.
/// </summary>
public class RedactionSuggestService : IRedactionSuggestService
{
    private const int MaxRegions = 40;
    private const double Pad = 0.006;
    private const double MinSize = 0.002;

    private static readonly HashSet<string> ValidKinds = new(StringComparer.OrdinalIgnoreCase)
    {
        "account_number", "phone", "id_number", "address", "email", "qr_code", "signature", "person_name",
    };

    private static string KindLabel(string kind) => kind switch
    {
        "account_number" => "Số tài khoản / thẻ",
        "phone" => "Số điện thoại",
        "id_number" => "Số CCCD / giấy tờ",
        "address" => "Địa chỉ",
        "email" => "Email",
        "qr_code" => "Mã QR / mã vạch",
        "signature" => "Chữ ký",
        "person_name" => "Tên cá nhân",
        _ => "Thông tin nhạy cảm",
    };

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IOcrModelCatalog _catalog;
    private readonly ILogger<RedactionSuggestService> _logger;
    private readonly Wigo.Services.Demo.IDemoLimitService _demo;

    public RedactionSuggestService(IHttpClientFactory httpClientFactory, IOcrModelCatalog catalog, ILogger<RedactionSuggestService> logger, Wigo.Services.Demo.IDemoLimitService demo)
    {
        _demo = demo;
        _httpClientFactory = httpClientFactory;
        _catalog = catalog;
        _logger = logger;
    }

    public async Task<(bool Available, string? ModelName)> AvailabilityAsync(CancellationToken ct = default)
    {
        var model = await _catalog.ResolveAsync(null, ct);
        return (model != null && model.Provider.HasKey, model?.DisplayName);
    }

    public async Task<RedactionSuggestResult> SuggestAsync(byte[] image, string contentType, CancellationToken ct = default)
    {
        var model = await _catalog.ResolveAsync(null, ct);
        RedactionSuggestResult Fail(string message) =>
            new(false, message, new(), model?.DisplayName, null, null, null);
        if (model == null) return Fail("Chưa cấu hình model AI.");
        if (!model.Provider.HasKey) return Fail("Chưa cấu hình khóa AI nên không gợi ý được.");

        await _demo.RequireAsync(Wigo.Services.Demo.DemoMetric.Ai); // 1w36: giới hạn lượt gọi AI của tài khoản demo

        int? inputTokens = null;
        int? outputTokens = null;
        decimal? estimatedCostUsd = null;

        var dataUrl = $"data:{contentType};base64,{Convert.ToBase64String(image)}";
        var systemPrompt = """
            You find personal or sensitive information on a Vietnamese receipt, invoice or bank-transfer screenshot that must be
            hidden before the document is published on a public transparency page.
            Mark ONLY these kinds:
            - "account_number": bank account numbers, card numbers, e-wallet IDs (full or partial)
            - "phone": phone numbers
            - "id_number": citizen ID / CCCD / CMND / passport numbers
            - "address": addresses of private persons (not of shops or companies)
            - "email": email addresses of private persons
            - "qr_code": QR codes and barcodes
            - "signature": handwritten signatures
            - "person_name": names of private individuals (e.g. sender or receiver of a bank transfer); NOT names of shops,
              companies, organizations or products
            Do NOT mark amounts, dates, item lines, shop or company names, tax codes, invoice numbers or transaction reference codes.
            Return ONLY valid JSON: {"regions": [ {"kind": "<one of the kinds above>", "box_2d": [ymin, xmin, ymax, xmax]} ]}
            Coordinates are integers 0-1000 relative to the image height (y) and width (x), origin top-left.
            Each box must cover the whole sensitive text or object, include a small margin. Use one box per line of text.
            Return {"regions": []} when nothing must be hidden. Never repeat the sensitive text itself. No markdown code fences.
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
                        new { type = "text", text = "Tìm các vùng cần che trên ảnh này và trả JSON." },
                        new { type = "image_url", image_url = new { url = dataUrl } }
                    }
                }
            }
        };
        if (model.JsonMode) payload["response_format"] = new { type = "json_object" };
        if (!string.IsNullOrEmpty(model.ReasoningEffort)) payload["reasoning_effort"] = model.ReasoningEffort;
        if (model.Provider.ProviderPreferences() is { } providerPrefs) payload["provider"] = providerPrefs;

        var baseUrl = model.Provider.BaseUrl.TrimEnd('/');

        try
        {
            var client = _httpClientFactory.CreateClient("RouterAi");
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/chat/completions")
            {
                Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", model.Provider.ApiKey);
            using var response = await client.SendAsync(request, ct);
            var rawJson = await response.Content.ReadAsStringAsync(ct);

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
                _logger.LogWarning("Redaction suggest failed: HTTP {StatusCode}, model {ModelId}, provider {Provider}, body: {Body}",
                    (int)response.StatusCode, model.ModelId, model.Provider.Name, Truncate(rawJson, 300));
                var error = response.StatusCode == System.Net.HttpStatusCode.NotFound &&
                    model.Provider.EffectiveDataCollection == DataCollectionMode.Deny
                    ? "Không có nhà cung cấp AI phù hợp chính sách dữ liệu (data_collection=deny). Hãy che tay."
                    : $"Dịch vụ AI báo lỗi ({(int)response.StatusCode}), vui lòng thử lại hoặc che tay.";
                return new RedactionSuggestResult(false, error, new(), model.DisplayName, inputTokens, outputTokens, estimatedCostUsd);
            }

            if (doc == null) throw new JsonException("Phản hồi API không phải JSON hợp lệ.");
            var content = doc.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString() ?? "{}";
            content = content.Replace("```json", "").Replace("```", "").Trim();

            var regions = new List<SuggestedRegion>();
            using var parsed = JsonDocument.Parse(content);
            var root = parsed.RootElement;
            if (root.ValueKind == JsonValueKind.Object &&
                root.TryGetProperty("regions", out var arr) && arr.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in arr.EnumerateArray())
                {
                    if (regions.Count >= MaxRegions) break;
                    if (item.ValueKind != JsonValueKind.Object) continue;
                    if (!item.TryGetProperty("box_2d", out var box) ||
                        box.ValueKind != JsonValueKind.Array || box.GetArrayLength() != 4) continue;

                    var nums = new double[4];
                    var numbersOk = true;
                    var index = 0;
                    foreach (var v in box.EnumerateArray())
                    {
                        if (v.ValueKind != JsonValueKind.Number || !v.TryGetDouble(out var d) ||
                            double.IsNaN(d) || double.IsInfinity(d))
                        {
                            numbersOk = false;
                            break;
                        }
                        nums[index++] = d;
                    }
                    if (!numbersOk) continue;

                    var kind = item.TryGetProperty("kind", out var k) && k.ValueKind == JsonValueKind.String
                        ? (k.GetString() ?? "").Trim().ToLowerInvariant() : "";
                    if (!ValidKinds.Contains(kind)) kind = "other";

                    // Giá trị ≤ 1.0 nghĩa là đã ở thang 0..1; còn lại là thang 0..1000.
                    if (nums.Any(n => n > 1.0))
                        for (var i = 0; i < 4; i++) nums[i] /= 1000.0;

                    var ymin = Math.Min(nums[0], nums[2]);
                    var ymax = Math.Max(nums[0], nums[2]);
                    var xmin = Math.Min(nums[1], nums[3]);
                    var xmax = Math.Max(nums[1], nums[3]);

                    var x1 = Math.Clamp(xmin - Pad, 0, 1);
                    var y1 = Math.Clamp(ymin - Pad, 0, 1);
                    var x2 = Math.Clamp(xmax + Pad, 0, 1);
                    var y2 = Math.Clamp(ymax + Pad, 0, 1);
                    var w = x2 - x1;
                    var h = y2 - y1;
                    if (w < MinSize || h < MinSize) continue;

                    regions.Add(new SuggestedRegion(
                        Math.Round(x1, 4), Math.Round(y1, 4), Math.Round(w, 4), Math.Round(h, 4),
                        kind, KindLabel(kind)));
                }
            }

            _logger.LogInformation("Redaction suggest: model {ModelId}, {Count} regions, tokens {InputTokens}/{OutputTokens}, cost {Cost}",
                model.ModelId, regions.Count, inputTokens, outputTokens, estimatedCostUsd);
            return new RedactionSuggestResult(true, null, regions, model.DisplayName, inputTokens, outputTokens, estimatedCostUsd);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (TaskCanceledException)
        {
            _logger.LogWarning("Redaction suggest timed out (model {ModelId}, provider {Provider})", model.ModelId, model.Provider.Name);
            return new RedactionSuggestResult(false, "Không kết nối được dịch vụ AI, vui lòng thử lại.", new(), model.DisplayName, inputTokens, outputTokens, estimatedCostUsd);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "Redaction suggest request failed (model {ModelId}, provider {Provider})", model.ModelId, model.Provider.Name);
            return new RedactionSuggestResult(false, "Không kết nối được dịch vụ AI, vui lòng thử lại.", new(), model.DisplayName, inputTokens, outputTokens, estimatedCostUsd);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException)
        {
            _logger.LogWarning("Redaction suggest response could not be parsed: {Error} (model {ModelId}, provider {Provider})",
                ex.Message, model.ModelId, model.Provider.Name);
            return new RedactionSuggestResult(false, "AI trả kết quả không đọc được, vui lòng thử lại hoặc che tay.", new(), model.DisplayName, inputTokens, outputTokens, estimatedCostUsd);
        }
    }

    private static string Truncate(string? text, int max) =>
        string.IsNullOrEmpty(text) ? "" : text.Length <= max ? text : text[..max];

    private static JsonDocument? TryParseResponse(string json)
    {
        try { return JsonDocument.Parse(json); }
        catch (JsonException) { return null; }
    }

    private static int? ReadTokenCount(JsonElement usage, string name) =>
        usage.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var count)
            ? count : null;
}
