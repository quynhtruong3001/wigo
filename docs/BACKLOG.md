# Backlog

Việc còn mở. Đọc khi lập kế hoạch hoặc khi chạm tới mục liên quan. Số mục giữ nguyên; mục mới lấy số kế tiếp — **đang tới 1w23**. Mục xong: xóa (chi tiết ghi ở `SESSION-LOG.md`). Repo public: không ghi chi tiết khai thác lỗ hổng, thông tin host hay tài khoản (để ở `../CLAUDE.md` ngoài repo).

**Ưu tiên (người dùng chốt 16/12/2026):** làm trước nhóm "OCR chứng từ" và "Phòng thử OCR", các nhóm khác để sau. Nhóm OCR đã xong phần code (1w8, 1w9, 1w10, 1w11, 1w20, 1w21, 1w22, phần code 1w13; 16–17/12/2026). Còn 1w13 phần ngoài code. Đợt kế tiếp do người dùng chọn: 1w18 (chốt hướng) rồi 1w1, hoặc 1w14.

### Sắp làm (người dùng chốt 16/12/2026; xếp SAU nhóm OCR)
1w1. **Tài khoản quản lý do quản trị tạo:** khóa đăng ký công khai tài khoản quản lý (`AccountController.Register`, `ProjectAccessService.RoleAsync`; chi tiết ở ghi chú riêng). Thay bằng trang để Admin / Trưởng tài chính tạo tài khoản quản lý cho thành viên trong team (họ tên, email, vai trò, mật khẩu tạm; người được tạo đổi mật khẩu khi đăng nhập lần đầu). Đăng nhập thành viên bằng số điện thoại giữ nguyên.
1w2. **Khóa API Gemini:** người dùng tự tạo khóa theo hướng dẫn trong phiên 16/12/2026 (xem `SESSION-LOG.md`), thử OCR trên local trước, rồi mới đưa vào cấu hình production.

### Phòng thử OCR — so sánh model (người dùng chốt 16/12/2026)
Model cần so: `gemini-3.8-flash`, `gemini-3.5-flash-lite` (gọi thẳng Google); `qwen/qwen3.8-flash`, `anthropic/claude-haiku-5.5`, `openai/gpt-6-luna`, `deepseek/deepseek-v4.1-flash` (qua OpenRouter, id tra 16/12/2026). Trang `/OcrLab` xong ở 1w17. Giá và lý do chọn: [notes/so-sanh-model-ocr.md](notes/so-sanh-model-ocr.md).

### OCR chứng từ (thứ tự = thứ tự làm)
1w13. **Quyền riêng tư khi gửi ảnh cho AI (phần còn lại, ngoài code):** code, trang chính sách và dòng chú thích đã xong. Còn: dùng khóa Gemini của project có billing trước khi chạy dữ liệu thật; kiểm chứng model OpenRouter nào còn endpoint với `data_collection=deny`; hồ sơ chuyển dữ liệu ra nước ngoài, hỏi luật sư (xem `docs/notes/quyen-rieng-tu-ai-ocr.md`).

### Khác
1w14. **Dọn nhỏ khi chạy local:** `cau-hinh-trien-khai.md` chỉ hướng dẫn LocalDB, thêm cách chạy SQL Server bằng Docker và khóa `Seed:LeadPassword` vào mẫu `appsettings.Development.json`; sửa 3 cảnh báo nullable CS8602 (`ExpensesController.cs:39`, `Views/Public/Portal.cshtml:89`, `:165`).
1w5. **Domain riêng (nếu có):** gắn domain, SSL, cập nhật redirect URI của Google.
1w18. **Gói Free/Pro/Business theo từng chủ thể, đổi được khi đang chạy (CHƯA CHỐT, người dùng quyết sau; 16/12/2026):** hiện `Wigo:Plan` là một gói cho cả site, đọc một lần lúc khởi động (`WigoPlan.Configure`, biến static), chỉ quyết định watermark báo cáo; `OrganizationProfile` một dòng nên app đang là một tổ chức mỗi bản cài. Người dùng muốn mỗi tài khoản có gói riêng. Ba hướng: (a) **theo tài khoản FinanceLead** (cột trên `User`, dự án lấy gói của owner; vừa sức, đủ cho demo), (b) **theo dự án** (đơn giản nhưng nhóm nhiều dự án phải trả nhiều lần), (c) **theo tổ chức, đa tenant** (bảng `Organization`, user và dự án thuộc tổ chức; đúng kiểu SaaS nhưng lớn, chạm phân quyền, `OrganizationProfile`, đăng ký và 1w1). Nên chốt hướng TRƯỚC khi làm 1w1 vì 1w1 định nghĩa ai thuộc team của ai. Dù chọn hướng nào, giá trị gói lưu trong database (bảng `AppSettings` của 1w16 hoặc cột riêng), Admin đổi được không cần deploy; thiếu thì dùng `Wigo:Plan`.

### Hoãn (người dùng chọn bỏ qua tạm, 16/12/2026; không nhắc lại)
1w3. **Đăng nhập Google (OpenID Connect):** chưa có trong code (nút chỉ hiện thông báo). Cần OAuth client, `AddGoogle` + luồng callback, redirect URI theo domain.
1w4. **SMS OTP:** đăng nhập bằng số điện thoại chưa có bước OTP; code gửi SMS đã có nhưng chưa được gọi.
