# Nhật ký kho ghi chú

Chỉ ghi thêm ở cuối. Mỗi mục bắt đầu `## [YYYY-MM-DD] <ingest|query|lint> | <tiêu đề>` để `grep "^## \[" docs/notes/log.md | tail -5` ra 5 mục cuối. Thân mục 1–3 dòng.

## [2026-12-16] ingest | Dựng kho ghi chú và vault Obsidian
- Tạo `README.md` (mục lục, nối 6 trang tài liệu dự án), `log.md`, `obsidian.md`; cài đặt `docs/.obsidian/app.json`. Mô hình theo LLM wiki của Karpathy: https://gist.github.com/karpathy/442a6bf555914893e9891c11519de94f

## [2026-12-16] query | So sánh 10 model AI cho OCR chứng từ
- Trang mới [so-sanh-model-ocr.md](so-sanh-model-ocr.md): giá, token ảnh, chi phí mỗi chứng từ, JSON mode, chính sách dữ liệu. Phát hiện `gemini-3.7-flash` đã ngừng → mặc định đổi sang `gemini-3.8-flash`.

## [2026-12-16] query | Mở rộng so sánh model OCR lên 25 model
- Thêm 15 model (GPT-6.3 Astra/6.2 Sol, Gemini 4 Neon, Grok 4.7, Qwen4 Max, GLM-5.4, MiniMax M4, Kimi K3.1 Pro, Mistral Large 4, Llama 4 Maverick, Gemma 4, Nova 2 Lite, DeepSeek V4.1 Flash) và 2 dịch vụ OCR chuyên dụng (Mistral OCR 4.1, Document AI); đề xuất giữ nguyên.

## [2026-12-16] query | Quyền riêng tư khi gửi ảnh chứng từ cho AI (1w13)
- Trang mới [quyen-rieng-tu-ai-ocr.md](quyen-rieng-tu-ai-ocr.md): Gemini gói miễn phí cấm gửi dữ liệu cá nhân, phải dùng khóa project có billing; OpenRouter gửi `provider.data_collection: "deny"`; luật Việt Nam 2026 yêu cầu đồng ý và hồ sơ chuyển dữ liệu ra nước ngoài (chi tiết chưa kiểm chứng).

## [2026-12-19] query | Jev (TypeSafe AI) để phân loại chứng từ
- Trang mới [jev-phan-loai-chung-tu.md](jev-phan-loai-chung-tu.md): Jev có trên OpenRouter qua Decisions API, nhận ảnh JPEG/PNG, không nhận PDF, giá đầu vào khoảng $0,021/1M token; chưa thử thật, cần kiểm chính sách dữ liệu.

## [2026-12-19] query | Đối chiếu mã BIN VietQR
- Trang mới [doi-chieu-bin-vietqr.md](doi-chieu-bin-vietqr.md): so 50 BIN của `Helpers/VietQr.cs` với `api.vietqr.io/v2/banks` (78 mục): không mã nào sai; đổi tên hiển thị 970406 và 970454, thêm 7 mục.

## [2026-12-20] query | Kết quả chạy thật 51 mẫu × 4 model OCR
- Thêm mục "Kết quả chạy thật" vào [so-sanh-model-ocr.md](so-sanh-model-ocr.md): sau khi sửa đáp án / code / prompt, Claude Haiku 5.5 đúng 50/51, ba model còn lại 48/51; lỗi không trùng giữa các model → BACKLOG 1w45 (đọc chéo 2 model), 1w46 (Tesseract + OpenCV).

## [2026-12-20] ingest | Lưu dữ liệu và phân tích hai lần chạy OCR Lab
- Trang mới [ket-qua-chay-ocr-2026-12-20.md](ket-qua-chay-ocr-2026-12-20.md); CSV thô (đã bỏ id người dùng và tên file lưu) ở [raw/ocr-runs/2026-12-20/](raw/ocr-runs/2026-12-20/README.md); công cụ xuất và phân tích `tools/ocr-runs/` (`export.ps1`, `analyze.py`) dùng lại cho các lần chạy sau.
