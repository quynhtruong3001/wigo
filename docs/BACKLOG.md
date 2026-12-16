# Backlog

Việc còn mở. Đọc khi lập kế hoạch hoặc khi chạm tới mục liên quan. Số mục giữ nguyên; mục mới lấy số kế tiếp — **đang tới 1w16**. Mục xong: xóa (chi tiết ghi ở `SESSION-LOG.md`). Repo public: không ghi chi tiết khai thác lỗ hổng, thông tin host hay tài khoản (để ở `../CLAUDE.md` ngoài repo).

1w1. **Trước khi dùng dữ liệu thật:** siết đăng ký tài khoản quản lý (`AccountController.Register`, `ProjectAccessService.RoleAsync`). Chi tiết ở ghi chú riêng. Người dùng chấp nhận tạm khi demo (15/12/2026).
1w2. **Khóa API OCR:** cấu hình `RouterAi:*` đang trống nên OCR chỉ chạy chế độ nhập thủ công; người dùng tự tạo khóa (xem [cau-hinh-trien-khai.md](cau-hinh-trien-khai.md)).
1w3. **Đăng nhập Google (OpenID Connect):** chưa có trong code (nút chỉ hiện thông báo). Cần OAuth client, `AddGoogle` + luồng callback, redirect URI theo domain.
1w4. **SMS OTP (tùy chọn):** đăng nhập bằng số điện thoại chưa có bước OTP; code gửi SMS đã có nhưng chưa được gọi.
1w5. **Domain riêng (nếu có):** gắn domain, SSL, cập nhật redirect URI của Google.

### OCR chứng từ (phân tích 16/12/2026; thứ tự = thứ tự đề xuất làm)
1w8. **Lưu kết quả AI vào `Expense.OcrData`:** cột đã có nhưng luồng `WigoUiService.SubmitAsync` không ghi. Lưu JSON kết quả OCR (giá trị + độ tin cậy, trường nào người dùng tự xác nhận); hiển thị cho người duyệt; thêm luật `AnomalyRules` "số tiền nộp khác số AI đọc từ chứng từ".
1w9. **Đối chiếu giữa các chứng từ và kiểm tra cứng:** trình duyệt đang lấy mỗi trường từ file đầu tiên có giá trị, nên ảnh chuyển khoản và hóa đơn lệch số tiền không bị phát hiện. Thêm: so số tiền giữa các file, tổng `items` so với `totalAmount`, ngày ở tương lai, số tiền ≤ 0. Độ tin cậy do AI tự chấm, mặc định 70 khi thiếu.
1w10. **Ảnh lớn và nhiều file:** thu nhỏ ảnh ở trình duyệt (canvas, cạnh dài ~1600px) trước khi gửi OCR; giới hạn kích thước request cho endpoint OCR; báo người dùng khi vượt 20 file (hiện `Take(20)` bỏ im lặng).
1w11. **OCR cho PDF:** file không phải `image/*` luôn rơi về nhập tay, dù giao diện có nhãn "Hóa đơn điện tử PDF". Thử gửi PDF cho Gemini (hoặc chuyển trang đầu thành ảnh).
1w13. **Quyền riêng tư khi gửi ảnh cho AI:** ảnh chuyển khoản có tên, số tài khoản của người khác. Kiểm tra điều khoản dữ liệu của gói Gemini API đang dùng (gói miễn phí có thể được dùng để cải thiện sản phẩm), ghi vào chính sách hoặc dùng gói trả phí trước khi chạy dữ liệu thật.

1w15. **Độ tin cậy không phải số nguyên làm hỏng cả kết quả OCR:** `RouterAiService` đọc các trường `*Confidence` bằng `GetInt32()`; nếu model trả `92.5` hoặc `0.92` thì exception và cả chứng từ rơi về nhập tay. Đọc bằng `GetDouble()`, quy về 0–100 (giá trị ≤ 1 thì nhân 100), làm tròn.

### Khác
1w14. **Dọn nhỏ khi chạy local:** `cau-hinh-trien-khai.md` chỉ hướng dẫn LocalDB, thêm cách chạy SQL Server bằng Docker và khóa `Seed:LeadPassword` vào mẫu `appsettings.Development.json`; sửa 3 cảnh báo nullable CS8602 (`ExpensesController.cs:39`, `Views/Public/Portal.cshtml:89`, `:165`).
