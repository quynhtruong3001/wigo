# Nhật ký kho ghi chú

Chỉ ghi thêm ở cuối. Mỗi mục bắt đầu `## [YYYY-MM-DD] <ingest|query|lint> | <tiêu đề>` để `grep "^## \[" docs/notes/log.md | tail -5` ra 5 mục cuối. Thân mục 1–3 dòng.

## [2026-12-16] ingest | Dựng kho ghi chú và vault Obsidian
- Tạo `README.md` (mục lục, nối 6 trang tài liệu dự án), `log.md`, `obsidian.md`; cài đặt `docs/.obsidian/app.json`. Mô hình theo LLM wiki của Karpathy: https://gist.github.com/karpathy/442a6bf555914893e9891c11519de94f

## [2026-12-16] query | So sánh 10 model AI cho OCR chứng từ
- Trang mới [so-sanh-model-ocr.md](so-sanh-model-ocr.md): giá, token ảnh, chi phí mỗi chứng từ, JSON mode, chính sách dữ liệu. Phát hiện `gemini-3.7-flash` đã ngừng → mặc định đổi sang `gemini-3.8-flash`.
