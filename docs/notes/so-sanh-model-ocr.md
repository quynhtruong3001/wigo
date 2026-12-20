---
tags: [topic, answer]
updated: 2026-12-20
sources:
  - https://ai.google.dev/gemini-api/docs/pricing
  - https://ai.google.dev/gemini-api/docs/deprecations
  - https://ai.google.dev/gemini-api/docs/openai
  - https://ai.google.dev/gemini-api/docs/media-resolution
  - https://ai.google.dev/gemini-api/terms
  - https://platform.claude.com/docs/en/about-claude/pricing
  - https://platform.claude.com/docs/en/build-with-claude/vision
  - https://platform.claude.com/docs/en/api/openai-sdk
  - https://privacy.claude.com/en/articles/7996868-is-my-data-used-for-model-training
  - https://developers.openai.com/api/docs/pricing
  - https://developers.openai.com/api/docs/guides/images-vision
  - https://docs.mistral.ai/models/mistral-small-4-0-26-03
  - https://www.alibabacloud.com/help/en/model-studio/model-pricing
  - https://www.alibabacloud.com/help/en/model-studio/vision
  - https://openrouter.ai/api/v1/models
  - https://mistral.ai/pricing/api
  - https://docs.mistral.ai/models/ocr-4-1
  - https://cloud.google.com/document-ai/pricing
  - https://99franklin.github.io/ocrbench_v2/
---

# So sánh model AI để đọc chứng từ (OCR)

Câu hỏi: nên dùng model nào để đọc hóa đơn, biên nhận viết tay và ảnh chuyển khoản tiếng Việt trong luồng nộp giao dịch ([kien-truc.md](../kien-truc.md#tích-hợp-ai))? Giá đọc ngày 16/12/2026 từ trang giá chính thức (nguồn ở frontmatter). Giá thay đổi thường xuyên: kiểm tra lại trước khi quyết định.

## Kết luận

- **Model đang cấu hình `gemini-3.7-flash` đã ngừng**; yêu cầu tự chuyển sang `gemini-3.8-flash`. Cấu hình mặc định đã đổi sang `gemini-3.8-flash` (16/12/2026).
- **Giá `gemini-3.8-flash` tăng gấp đôi từ 01/01/2027** ($0.75/$3.75 → $1.50/$7.50 mỗi 1 triệu token vào/ra).
- **Mọi model ngôn ngữ-thị giác đều dưới 4 cent một chứng từ** (rẻ nhất 0.03 cent, đắt nhất `gpt-6.3-astra` 3.6 cent): với vài nghìn chứng từ mỗi tháng, chênh lệch chỉ vài chục đô. **Chọn theo độ chính xác, không theo giá.**
- **Không có số liệu công khai về OCR tiếng Việt hay chữ viết tay** cho model nào. Cách quyết định đúng: một bộ thử 30–50 chứng từ thật (có viết tay, ảnh mờ, ảnh chuyển khoản), chạy qua 3–4 ứng viên, đếm số trường đọc đúng.
- **Đề xuất:** dùng `gemini-3.8-flash` ngay (không cần sửa code), rồi so bằng bộ thử với `gemini-3.5-flash-lite` (rẻ hơn, ổn định), `claude-haiku-5-5` (rẻ, không dùng dữ liệu để huấn luyện) và một model Qwen (họ Qwen có điểm OCRBench v2 cao).
- **Model OCR chuyên dụng không đổi đề xuất:** Mistral OCR 4.1 ($4/1.000 trang) rẻ nhưng chỉ trả Markdown, phải thêm một lần gọi LLM để lấy trường và phải viết code API riêng; Document AI Expense parser ($100/1.000 trang) đắt gấp 3–340 lần model LLM. Cả hai không kiểu OpenAI và chưa có số liệu tiếng Việt, nên không đáng đổi so với một model Gemini/Qwen/Claude Haiku.
- **Dữ liệu cá nhân:** gói miễn phí của Gemini (và chế độ miễn phí của Mistral) có thể dùng dữ liệu gửi lên để cải thiện sản phẩm; gói trả phí thì không. API thương mại của Anthropic mặc định không dùng để huấn luyện. Dùng gói trả phí trước khi chạy chứng từ thật (backlog 1w13).

## Bảng 25 model (đắt → rẻ, tính theo một chứng từ)

Giả định: ảnh điện thoại khoảng 1200×1600 px, prompt khoảng 450 token, kết quả khoảng 350 token. Chi phí = ((450 + token ảnh) × giá vào + 350 × giá ra) / 1.000.000, nhân 1.000. Model không công bố cách đếm token ảnh dùng ước tính chung ~2.000 token (cùng cỡ Qwen/Mistral/GPT trong bảng; sai số nhỏ so với chênh lệch giá). Giá "qua OpenRouter" lấy từ `openrouter.ai/api/v1/models` ngày 16/12/2026 và có thể khác giá trực tiếp của hãng. Hai dòng **không kiểu OpenAI** (Document AI, Mistral OCR) tính theo trang, không dùng được qua `RouterAi:BaseUrl` mà phải viết thêm code gọi API riêng.

| # | Model (API id) | Nhà cung cấp / truy cập | Vào $/1M | Ra $/1M | Token ảnh | $/1.000 chứng từ | `json_object` qua API kiểu OpenAI |
|---|---|---|---|---|---|---|---|
| 1 | `docai-expense-parser` (Google Document AI Expense parser) | Google Cloud, **không kiểu OpenAI** (API riêng, tính theo trang) | 0.10 $/trang | — | — (tính theo trang) | 100.00 | Không áp dụng (trả JSON trường có sẵn: ngày, tổng tiền, nhà bán...) |
| 2 | `gpt-6.3-astra` | OpenAI, trực tiếp | 8.00 | 40.00 | ~2.280 (ước tính) | 35.84 | Có (như #11) |
| 3 | `claude-opus-5-5` | Anthropic | 4.00 | 20.00 | 2.494 | 18.78 | Không (chỉ `json_schema` strict, cần sửa code) |
| 4 | `gemini-4-neon` | Google, trực tiếp | 3.00 | 15.00 | 1.120 (như #9, ước tính) | 9.96 | Như #9 |
| 5 | `claude-sonnet-5-5` | Anthropic | 2.00 | 10.00 | 2.494 | 9.39 | Không (như trên) |
| 6 | `gpt-6.2-sol` | OpenAI, trực tiếp | 2.00 | 10.00 | ~2.280 (ước tính) | 8.96 | Có (như #11) |
| 7 | `grok-4.7` | xAI, qua OpenRouter (giá OpenRouter) | 2.00 | 6.00 | ~2.000 (ước tính chung) | 7.00 | Có (OpenRouter liệt kê `response_format`) |
| 8 | `qwen4-max` | Alibaba, qua OpenRouter (giá OpenRouter) | 1.425 | 4.275 | ~2.000 (ước tính chung) | 4.99 | Có (như trên) |
| 9 | `gemini-4-hydrogen` | Google, trực tiếp | 1.50 | 7.50 | 1.120 | 4.98 | Có cấu trúc output; `json_object` chưa kiểm chứng |
| 10 | `glm-5.4` | Z.ai, qua OpenRouter; Mistral cũng bán cùng giá | 1.40 | 4.40 | ~2.000 (ước tính chung) | 4.97 | Có (như trên) |
| 11 | `gpt-6.1-terra` | OpenAI, trực tiếp | 1.00 | 5.00 | ~2.280 (ước tính) | 4.48 | Có (tài liệu chưa nêu tên gpt-6.x) |
| 12 | `mistral-ocr-4-1` (Mistral OCR 4.1) | Mistral, **không kiểu OpenAI** (endpoint OCR riêng) | 4.00 $/1.000 trang (5.00 nếu trích xuất có cấu trúc) | — | — (tính theo trang) | 4.00 | Không áp dụng (trả Markdown, cần thêm một lần gọi LLM để lấy trường) |
| 13 | `kimi-k3.1-pro` | Moonshot, qua OpenRouter (giá OpenRouter) | 0.21 | 8.10 | ~2.000 (ước tính chung) | 3.35 | Có (như #7) |
| 14 | `minimax-m4` | MiniMax, qua OpenRouter (giá OpenRouter) | 0.80 | 3.10 | ~2.000 (ước tính chung) | 3.05 | Có (`response_format`; không liệt kê structured outputs) |
| 15 | `mistral-large-4-0` (Mistral Large 4) | Mistral, trực tiếp / OpenRouter | 0.70 | 2.10 | ~2.269 (như #21, chưa kiểm chứng) | 2.64 | Có (như #21) |
| 16 | `gemini-3.8-flash` | Google, trực tiếp | 0.75 → 1.50 từ 2027 | 3.75 → 7.50 | 1.120 | 2.49 → 4.98 | Như #9 |
| 17 | `nova-2-lite` | Amazon, qua OpenRouter (giá OpenRouter) | 0.33 | 2.75 | ~2.000 (ước tính chung) | 1.77 | Không (OpenRouter không liệt kê `response_format`) |
| 18 | `gemini-3.5-flash-lite` | Google, trực tiếp | 0.30 | 2.50 | 1.120 | 1.35 | Như #9 |
| 19 | `llama-4-maverick` | Meta, qua OpenRouter (giá OpenRouter) | 0.35 | 1.00 | ~2.000 (ước tính chung) | 1.21 | Có (như #7) |
| 20 | `gemma-4-31b-it` | Google (mở trọng số), qua OpenRouter (giá OpenRouter) | 0.20 | 0.40 | ~2.000 (ước tính chung) | 0.63 | Có (như #7) |
| 21 | `mistral-small-2603` (Mistral Small 4) | Mistral, trực tiếp / OpenRouter | 0.15 | 0.60 | ~2.269 (chưa kiểm chứng) | 0.62 | Có |
| 22 | `qwen3.8-flash` | Alibaba Model Studio / OpenRouter | 0.15 | 0.47 | ~1.902 | 0.52 | Có |
| 23 | `claude-haiku-5-5` | Anthropic | 0.10 | 0.50 | 2.494 | 0.47 | Không (như #3) |
| 24 | `gpt-6-luna` | OpenAI, trực tiếp | 0.10 | 0.50 | ~2.280 (ước tính) | 0.45 | Có (như #11) |
| 25 | `deepseek-v4.1-flash` | DeepSeek, qua OpenRouter (giá OpenRouter, đổi theo nhà cung cấp) | 0.05 | 0.48 | ~2.000 (ước tính chung) | 0.29 | Có (như #7) |

Ghi chú về bảng:
- **Token suy luận:** giá ra của Gemini 3.8/4, Qwen3.8 Flash, Mistral Small 4 gồm cả token "thinking". Nếu không hạ mức suy luận (`reasoning_effort`), kết quả có thể dài hơn 350 token nhiều lần và chi phí thực cao hơn bảng.
- **Token ảnh:** Gemini tính cố định 1.120 token mỗi ảnh ở mức mặc định, bất kể kích thước; Claude tính theo ô 28×28 px nên ảnh lớn tốn hơn (thu nhỏ ảnh còn khoảng 1000×1500 giảm còn ~1.944 token, xem backlog 1w10).
- **Đổi nhà cung cấp** chỉ cần sửa `RouterAi:BaseUrl`, `RouterAi:ApiKey`, `RouterAi:VisionModel` ([cau-hinh-trien-khai.md](../cau-hinh-trien-khai.md)). Riêng Claude phải đặt `RouterAi:JsonMode=false` hoặc sửa code gửi `json_schema`. Endpoint kiểu OpenAI của Anthropic: `https://api.anthropic.com/v1/`.
- Batch API (giảm 50%) của các hãng không hợp với luồng nộp chứng từ vì người dùng chờ kết quả ngay.

## Bằng chứng chất lượng OCR

- OCRBench v2 (tiếng Anh/Trung, bảng 2026.03): Gemini 3 Pro Preview 63.4; Qwen3.6-27B 68.3 và Qwen3.8-27B 63.5 (bản mở trọng số, không phải Qwen3.8 Flash); GPT-5 55.5; Claude Opus 4.6 48.4–59.8. Đây là thế hệ trước hoặc model họ hàng, không phải đúng 25 model trên. Mistral OCR 4.1 được Mistral quảng cáo là tốt nhất về trích xuất tài liệu, chưa có số liệu độc lập đã kiểm chứng.
- Không có dữ liệu cho tiếng Việt hay chữ viết tay.

## Chưa kiểm chứng

Gói miễn phí và chính sách huấn luyện của OpenAI, Alibaba, xAI, Z.ai, Moonshot, MiniMax, Meta, Amazon, DeepSeek, Cohere và Mistral (trả phí); giá Azure AI Document Intelligence (Receipt) và AWS Textract AnalyzeExpense (trang giá hiển thị bằng JavaScript, không đọc được); Document AI tính "1 count" có phải đúng 1 trang không; token ảnh của 12 model dùng ước tính ~2.000; hỗ trợ ảnh và `json_object` thực tế của các model qua OpenRouter phụ thuộc nhà cung cấp upstream (bảng chỉ dựa trên danh sách `supported_parameters`); `gpt-6.2-astra` có trên OpenRouter nhưng trang giá OpenAI chỉ liệt kê `gpt-6.3-astra`, nên bảng dùng `gpt-6.3-astra`; `json_object` trên endpoint kiểu OpenAI của Gemini với model mới; cách đếm token ảnh của GPT-6.x và Mistral Small 4; Mistral API trực tiếp có nhận đúng dạng `image_url` của OpenAI không.

## Kết quả chạy thật trên 51 mẫu chuẩn (20/12/2026)

Chạy `/OcrLab` trên production, 51 mẫu × 4 model OpenRouter, chế độ song song (4 lời gọi cùng lúc), mỗi lần ~7 phút, ~0,14 USD. Phân tích chi tiết từng lần chạy, bảng và dữ liệu thô: [ket-qua-chay-ocr-2026-12-20.md](ket-qua-chay-ocr-2026-12-20.md).

- **Lần #1** điểm thấp ở người bán và số HĐ, nhưng phần lớn không phải lỗi model: đáp án #13, #29 ghi tên không có trên ảnh; đáp án #9 trái prompt (tip là `fee`); code bỏ dấu âm món trả hàng (#34); prompt không hỏi người nhận chuyển khoản và mã giao dịch (#42–49). Đã sửa ở commit `0b0d333`.
- **Lần #2** (sau khi sửa), số mẫu đúng toàn bộ: Claude Haiku 5.5 **50/51**, GPT-6 Luna 48/51, DeepSeek V4.1 Flash 48/51, Qwen3.8 Flash 48/51. Số tiền và ngày gần như đúng hết ở cả 4 model.
- Thời gian p50: DeepSeek 3,0 s, Claude 4,0 s, GPT-6 Luna 4,0 s, Qwen 14,7 s (Qwen quá thời gian chờ 60 s ở 2 mẫu, lần #1 trả JSON hỏng 1 mẫu).
- Chi phí 51 mẫu: GPT-6 Luna ~0,028 USD, DeepSeek ~0,028, Claude ~0,043, Qwen ~0,044.
- Lỗi còn lại lẻ tẻ và **không trùng nhau giữa các model** (không có trường nào hai model sai cùng giá trị) → cơ sở cho đọc chéo 2 model (BACKLOG 1w45) và kiểm chéo bằng Tesseract (1w46).
- Model cho kết quả hơi khác nhau giữa các lần chạy; một lần chạy chưa đủ để tách lỗi do prompt và lỗi ngẫu nhiên.

