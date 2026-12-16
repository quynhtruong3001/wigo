# Tiến độ

## Bàn giao (đọc đầu tiên — cập nhật cuối MỖI phiên, tối đa khoảng 25 dòng)

**Cập nhật lần cuối:** 16/12/2026 (OCR: ghi log lỗi, khóa endpoint, thống nhất cấu hình AI).

**Đang ở đâu**
- Mã nguồn đã chuyển sang repo `quynhtruong3001/wigo` (nhánh `master`), push `master` tự deploy (từ 15/12/2026).
- Ảnh tải lên đi qua action có kiểm tra quyền (commit `60bfd30`); mật khẩu seed bỏ khỏi code (cần `Seed:LeadPassword` cho database mới).
- Tài liệu dự án: 6 trang trong `docs/`, mục lục ở [notes/README.md](notes/README.md).
- Chạy local được: SQL Server trong Docker (container `wigo-sql`), cấu hình ở `appsettings.Development.json` (gitignored). Cách dựng: [SESSION-LOG.md](SESSION-LOG.md) mục 16/12/2026 "OCR đợt 1".
- Đang làm loạt OCR (1w6–1w15 trong [BACKLOG.md](BACKLOG.md)); đợt 1 xong: 1w6, 1w7, 1w12.

**Việc kế tiếp**
- OCR đợt 2: 1w8 (lưu kết quả AI vào `OcrData` + luật cảnh báo lệch số tiền), rồi 1w15, 1w9, 1w10. Hỏi người dùng chọn executor trước khi làm.
- Khi có khóa Gemini (1w2): thử OCR thật trên local, xem log nếu rơi về nhập tay; nếu lỗi 400 vì `response_format` thì đặt `RouterAi:JsonMode=false`.

**Việc chặn trước một mốc**
- Trước khi dùng dữ liệu thật: 1w1 (đăng ký tài khoản quản lý).
- Host trial hết hạn khoảng 12/02/2027: chi tiết và nhắc nhở ở ghi chú riêng ngoài repo (`../CLAUDE.md`).

**Cách ghi tiếp:** việc xong → xóa khỏi khối này (chi tiết ở [SESSION-LOG.md](SESSION-LOG.md)); việc phát sinh → [BACKLOG.md](BACKLOG.md).
