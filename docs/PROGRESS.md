# Tiến độ

## Bàn giao (đọc đầu tiên — cập nhật cuối MỖI phiên, tối đa khoảng 25 dòng)

**Cập nhật lần cuối:** 16/12/2026 (1w16: nhiều nhà cung cấp AI, danh mục model OCR, model mặc định trong DB, trang `/OcrLab`).

**Đang ở đâu**
- Mã nguồn đã chuyển sang repo `quynhtruong3001/wigo` (nhánh `master`), push `master` tự deploy (từ 15/12/2026).
- Ảnh tải lên đi qua action có kiểm tra quyền (commit `60bfd30`); mật khẩu seed bỏ khỏi code (cần `Seed:LeadPassword` cho database mới).
- Tài liệu dự án: 6 trang trong `docs/`, mục lục ở [notes/README.md](notes/README.md).
- Chạy local được: SQL Server trong Docker (container `wigo-sql`), cấu hình ở `appsettings.Development.json` (gitignored). Cách dựng: [SESSION-LOG.md](SESSION-LOG.md) mục 16/12/2026 "OCR đợt 1".
- Đang làm loạt OCR (1w6–1w15 trong [BACKLOG.md](BACKLOG.md)); đợt 1 xong: 1w6, 1w7, 1w12; 1w16 xong (trang `/OcrLab` chỉ Admin, bảng `AppSettings`).

**Việc kế tiếp**
- Đợt 1 nằm trên nhánh `dev` (commit `e7cbd04`), CHƯA merge `master`: người dùng muốn test kỹ trên local trước. Merge = deploy, phải hỏi.
- Người dùng chốt backlog 16/12: làm 1w1, 1w8, 1w15, 1w9, 1w10, 1w11; hoãn 1w3, 1w4.
- **Đợt kế tiếp: 1w17 (chạy thử nhiều model + bộ thử chấm điểm trên trang `/OcrLab` có sẵn)**, trên nhánh `dev`, trước 1w8. Đặc tả đã chốt trong [BACKLOG.md](BACKLOG.md). Hỏi người dùng chọn executor trước khi làm. Cần tra id model trên OpenRouter (Qwen3.8 Flash, Claude Haiku 5.5, GPT-6 Luna, DeepSeek V4.1 Flash) rồi thêm vào `RouterAi:OcrModels`.
- Còn nhỏ từ 1w16 (không chặn): cảnh báo mục danh mục sai bị ghi mỗi request thay vì một lần; batch phân giải model mặc định cho từng file thay vì một lần.
- Trước 1w1: người dùng chốt hướng gói theo chủ thể (1w18).
- Người dùng cần tạo 2 key: Google AI Studio (Gemini) và OpenRouter (bật chế độ không lưu dữ liệu). Điền vào `appsettings.Development.json`, không dán vào chat.
- Khi có khóa Gemini (1w2): thử OCR thật trên local, xem log nếu rơi về nhập tay; nếu lỗi 400 vì `response_format` thì đặt `RouterAi:JsonMode=false`.

**Việc chặn trước một mốc**
- Trước khi dùng dữ liệu thật: 1w1 (đăng ký tài khoản quản lý).
- Host trial hết hạn khoảng 12/02/2027: chi tiết và nhắc nhở ở ghi chú riêng ngoài repo (`../CLAUDE.md`).

**Cách ghi tiếp:** việc xong → xóa khỏi khối này (chi tiết ở [SESSION-LOG.md](SESSION-LOG.md)); việc phát sinh → [BACKLOG.md](BACKLOG.md).
