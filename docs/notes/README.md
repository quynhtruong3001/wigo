---
tags: [index]
updated: 2026-12-20
---

# Mục lục tài liệu WIGO

**Cách dùng (AI):** câu hỏi về dự án hoặc kiến thức → đọc mục lục này **trước**, mở trang liên quan, trích dẫn trang. Quy tắc ingest / query / lưu lại: `CLAUDE.md` ở gốc repo. Nhật ký: [log.md](log.md). Xem bằng Obsidian: [obsidian.md](obsidian.md).

**Định dạng dòng:** `- [Tiêu đề](file.md) — một câu tóm tắt · cập nhật YYYY-MM-DD · nguồn: N`.

**Chuẩn trang (Obsidian vẽ graph, GitHub vẫn mở được):**
- File trong `docs/` → link markdown tương đối `[chữ](../file.md)`; không đường dẫn trong backtick, không `[[wikilink]]`.
- File ngoài `docs/` (code, `CLAUDE.md`) → giữ backtick.
- Trang mới có frontmatter `tags` (`source`, `topic`, `answer`, `index`), `updated`, `sources`. Tên file chữ thường, gạch nối, không dấu. Ảnh / nguồn đặt ở `raw/` (`raw/assets/` cho ảnh).
- Repo public: không ghi thông tin host, tài khoản, cách khai thác lỗ hổng chưa sửa.

## Tài liệu dự án
- [Kiến trúc](../kien-truc.md) — các lớp, project, thành phần chính
- [Cơ sở dữ liệu](../co-so-du-lieu.md) — bảng, quan hệ, migration, seed
- [Route](../route.md) — controller / action / quyền
- [Luồng nghiệp vụ](../luong-nghiep-vu.md) — nộp, duyệt, cảnh báo, báo cáo
- [Xác thực và phân quyền](../xac-thuc-phan-quyen.md) — hai cách đăng nhập, role, quyền theo dự án
- [Cấu hình và triển khai](../cau-hinh-trien-khai.md) — khóa cấu hình, chạy trên máy, deploy
- [Tính năng mới và kịch bản demo](../tinh-nang-va-kich-ban-demo.md) — mọi tính năng `dev` thêm so với `master` (1w1, 1w25–1w40), từng kịch bản demo và thứ tự demo 10–15 phút
- [Tiến độ](../PROGRESS.md) · [Backlog](../BACKLOG.md) · [Nhật ký phiên](../SESSION-LOG.md)

## Nguồn (tóm tắt một nguồn ngoài)
_(chưa có)_

## Chủ đề (tổng hợp nhiều nguồn)
- [Mở kho tài liệu bằng Obsidian](obsidian.md) — cài, mở `docs` làm vault, cài đặt đã commit, Web Clipper · cập nhật 2026-12-16 · nguồn: 1

## Trả lời đã lưu
- [Đối chiếu mã BIN VietQR](doi-chieu-bin-vietqr.md) — 50 BIN trong `Helpers/VietQr.cs` đều đúng so với danh sách chính thức; đổi tên DongA → Vikki, thêm 7 mục · cập nhật 2026-12-19 · nguồn: 1
- [So sánh model AI cho OCR chứng từ](so-sanh-model-ocr.md) — 25 model đắt → rẻ, chi phí mỗi chứng từ, JSON mode, dữ liệu cá nhân; đề xuất `gemini-3.8-flash` + bộ thử ; kết quả chạy thật 51 mẫu × 4 model (20/12) · cập nhật 2026-12-20 · nguồn: 19
- [Kết quả hai lần chạy phòng thử OCR 20/12/2026](ket-qua-chay-ocr-2026-12-20.md) — 51 mẫu × 4 model: lần #1 lỗi chủ yếu do đáp án / code / prompt, lần #2 Claude Haiku 5.5 50/51, ba model còn lại 48/51; dữ liệu CSV ở `raw/ocr-runs/2026-12-20/`, công cụ `tools/ocr-runs/` · cập nhật 2026-12-20 · nguồn: 3
- [Quyền riêng tư khi gửi ảnh chứng từ cho AI](quyen-rieng-tu-ai-ocr.md) — Gemini miễn phí/trả phí, OpenRouter `data_collection: deny`/ZDR, Luật 91/2025 + NĐ 356/2025; việc cần làm trước dữ liệu thật · cập nhật 2026-12-16 · nguồn: 10
- [Jev (TypeSafe AI) để phân loại chứng từ](jev-phan-loai-chung-tu.md) — model "decisions" không sinh chữ, có trên OpenRouter (`/api/v1/decisions`), nhận ảnh JPEG/PNG không nhận PDF, rất rẻ; cách dùng cho "có phải chứng từ không" · cập nhật 2026-12-19 · nguồn: 5
