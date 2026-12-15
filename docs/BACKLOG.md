# Backlog

Việc còn mở. Đọc khi lập kế hoạch hoặc khi chạm tới mục liên quan. Số mục giữ nguyên; mục mới lấy số kế tiếp — **đang tới 1w6**. Mục xong: xóa (chi tiết ghi ở `SESSION-LOG.md`). Repo public: không ghi chi tiết khai thác lỗ hổng, thông tin host hay tài khoản (để ở `../CLAUDE.md` ngoài repo).

1w1. **Trước khi dùng dữ liệu thật:** siết đăng ký tài khoản quản lý (`AccountController.Register`, `ProjectAccessService.RoleAsync`). Chi tiết ở ghi chú riêng. Người dùng chấp nhận tạm khi demo (15/12/2026).
1w2. **Khóa API OCR:** cấu hình `RouterAi:*` đang trống nên OCR chỉ chạy chế độ nhập thủ công; người dùng tự tạo khóa (xem [cau-hinh-trien-khai.md](cau-hinh-trien-khai.md)).
1w3. **Đăng nhập Google (OpenID Connect):** chưa có trong code (nút chỉ hiện thông báo). Cần OAuth client, `AddGoogle` + luồng callback, redirect URI theo domain.
1w4. **SMS OTP (tùy chọn):** đăng nhập bằng số điện thoại chưa có bước OTP; code gửi SMS đã có nhưng chưa được gọi.
1w5. **Domain riêng (nếu có):** gắn domain, SSL, cập nhật redirect URI của Google.
