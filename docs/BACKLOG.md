# Backlog

Việc còn mở. Đọc khi lập kế hoạch hoặc khi chạm tới mục liên quan. Số mục giữ nguyên; mục mới lấy số kế tiếp — **đang tới 1w16**. Mục xong: xóa (chi tiết ghi ở `SESSION-LOG.md`). Repo public: không ghi chi tiết khai thác lỗ hổng, thông tin host hay tài khoản (để ở `../CLAUDE.md` ngoài repo).

### Sắp làm (người dùng chốt 16/12/2026)
1w1. **Tài khoản quản lý do quản trị tạo:** khóa đăng ký công khai tài khoản quản lý (`AccountController.Register`, `ProjectAccessService.RoleAsync`; chi tiết ở ghi chú riêng). Thay bằng trang để Admin / Trưởng tài chính tạo tài khoản quản lý cho thành viên trong team (họ tên, email, vai trò, mật khẩu tạm; người được tạo đổi mật khẩu khi đăng nhập lần đầu). Đăng nhập thành viên bằng số điện thoại giữ nguyên.
1w2. **Khóa API Gemini:** người dùng tự tạo khóa theo hướng dẫn trong phiên 16/12/2026 (xem `SESSION-LOG.md`), thử OCR trên local trước, rồi mới đưa vào cấu hình production.

### OCR chứng từ (thứ tự = thứ tự làm)
1w8. **Lưu kết quả AI và so với dữ liệu người dùng gửi:** cột `Expense.OcrData` đã có nhưng `WigoUiService.SubmitAsync` không ghi. Gửi kèm kết quả OCR khi nộp, lưu JSON (giá trị AI đọc + độ tin cậy + trường người dùng tự xác nhận). Khi nộp, so từng trường người dùng gửi (số tiền, ngày, nơi mua, số hóa đơn) với giá trị AI; trang duyệt hiện bảng "AI đọc / người nộp ghi" và tô các trường lệch; thêm luật `AnomalyRules` cảnh báo khi số tiền lệch. Không tin dữ liệu OCR do trình duyệt gửi lên như nguồn chuẩn: cân nhắc lưu kết quả OCR phía server (theo phiên / mã băm file) để người nộp không sửa được.
1w15. **Độ tin cậy không phải số nguyên làm hỏng cả kết quả OCR:** `RouterAiService` đọc các trường `*Confidence` bằng `GetInt32()`; nếu model trả `92.5` hoặc `0.92` thì exception và cả chứng từ rơi về nhập tay. Đọc bằng `GetDouble()`, quy về 0–100 (giá trị ≤ 1 thì nhân 100), làm tròn.
1w9. **Đối chiếu giữa các chứng từ và kiểm tra cứng:** trình duyệt đang lấy mỗi trường từ file đầu tiên có giá trị, nên ảnh chuyển khoản và hóa đơn lệch số tiền không bị phát hiện. Thêm: so số tiền giữa các file, tổng `items` so với `totalAmount`, ngày ở tương lai, số tiền ≤ 0. Độ tin cậy do AI tự chấm, mặc định 70 khi thiếu.
1w10. **Ảnh lớn và nhiều file:** thu nhỏ ảnh ở trình duyệt (canvas, cạnh dài ~1600px) trước khi gửi OCR; giới hạn kích thước request cho endpoint OCR; báo người dùng khi vượt 20 file (hiện `Take(20)` bỏ im lặng).
1w11. **OCR cho PDF:** file không phải `image/*` luôn rơi về nhập tay, dù giao diện có nhãn "Hóa đơn điện tử PDF". Thử gửi PDF cho Gemini (hoặc chuyển trang đầu thành ảnh).
1w13. **Quyền riêng tư khi gửi ảnh cho AI:** ảnh chuyển khoản có tên, số tài khoản của người khác. Kiểm tra điều khoản dữ liệu của gói Gemini API đang dùng (gói miễn phí có thể được dùng để cải thiện sản phẩm), ghi vào chính sách hoặc dùng gói trả phí trước khi chạy dữ liệu thật.

### Khác
1w14. **Dọn nhỏ khi chạy local:** `cau-hinh-trien-khai.md` chỉ hướng dẫn LocalDB, thêm cách chạy SQL Server bằng Docker và khóa `Seed:LeadPassword` vào mẫu `appsettings.Development.json`; sửa 3 cảnh báo nullable CS8602 (`ExpensesController.cs:39`, `Views/Public/Portal.cshtml:89`, `:165`).
1w5. **Domain riêng (nếu có):** gắn domain, SSL, cập nhật redirect URI của Google.

### Hoãn (người dùng chọn bỏ qua tạm, 16/12/2026; không nhắc lại)
1w3. **Đăng nhập Google (OpenID Connect):** chưa có trong code (nút chỉ hiện thông báo). Cần OAuth client, `AddGoogle` + luồng callback, redirect URI theo domain.
1w4. **SMS OTP:** đăng nhập bằng số điện thoại chưa có bước OTP; code gửi SMS đã có nhưng chưa được gọi.
