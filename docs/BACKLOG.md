# Backlog

Việc còn mở. Đọc khi lập kế hoạch hoặc khi chạm tới mục liên quan. Số mục giữ nguyên; mục mới lấy số kế tiếp — **đang tới 1w20**. Mục xong: xóa (chi tiết ghi ở `SESSION-LOG.md`). Repo public: không ghi chi tiết khai thác lỗ hổng, thông tin host hay tài khoản (để ở `../CLAUDE.md` ngoài repo).

### Sắp làm (người dùng chốt 16/12/2026)
1w1. **Tài khoản quản lý do quản trị tạo:** khóa đăng ký công khai tài khoản quản lý (`AccountController.Register`, `ProjectAccessService.RoleAsync`; chi tiết ở ghi chú riêng). Thay bằng trang để Admin / Trưởng tài chính tạo tài khoản quản lý cho thành viên trong team (họ tên, email, vai trò, mật khẩu tạm; người được tạo đổi mật khẩu khi đăng nhập lần đầu). Đăng nhập thành viên bằng số điện thoại giữ nguyên.
1w2. **Khóa API Gemini:** người dùng tự tạo khóa theo hướng dẫn trong phiên 16/12/2026 (xem `SESSION-LOG.md`), thử OCR trên local trước, rồi mới đưa vào cấu hình production.

### Phòng thử OCR — so sánh model (người dùng chốt 16/12/2026; làm TRƯỚC 1w8)
Model cần so: `gemini-3.8-flash`, `gemini-3.5-flash-lite` (gọi thẳng Google); `qwen/qwen3.8-flash`, `anthropic/claude-haiku-5.5`, `openai/gpt-6-luna`, `deepseek/deepseek-v4.1-flash` (qua OpenRouter, id tra 16/12/2026). Trang `/OcrLab` xong ở 1w17. Giá và lý do chọn: [notes/so-sanh-model-ocr.md](notes/so-sanh-model-ocr.md).
1w19. **Hoàn thiện phòng thử OCR (sau 1w17, không chặn):** (a) bảng xếp hạng tách "lỗi gọi API" (HTTP 503, hết thời gian chờ) khỏi "đọc sai"; hiện các lỗi này đang tính là sai (Gemini 3.8 Flash trả 503 "high demand" ngày 16/12/2026); cân nhắc nút chạy lại các bước lỗi. (b) Lần chạy có mẫu bị xóa giữa chừng không bao giờ chuyển sang `completed`. (c) `SampleImage` tải mọi mẫu để tìm một mẫu; khóa điều phối tĩnh theo lần chạy không được dọn.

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
1w18. **Gói Free/Pro/Business theo từng chủ thể, đổi được khi đang chạy (CHƯA CHỐT, người dùng quyết sau; 16/12/2026):** hiện `Wigo:Plan` là một gói cho cả site, đọc một lần lúc khởi động (`WigoPlan.Configure`, biến static), chỉ quyết định watermark báo cáo; `OrganizationProfile` một dòng nên app đang là một tổ chức mỗi bản cài. Người dùng muốn mỗi tài khoản có gói riêng. Ba hướng: (a) **theo tài khoản FinanceLead** (cột trên `User`, dự án lấy gói của owner; vừa sức, đủ cho demo), (b) **theo dự án** (đơn giản nhưng nhóm nhiều dự án phải trả nhiều lần), (c) **theo tổ chức, đa tenant** (bảng `Organization`, user và dự án thuộc tổ chức; đúng kiểu SaaS nhưng lớn, chạm phân quyền, `OrganizationProfile`, đăng ký và 1w1). Nên chốt hướng TRƯỚC khi làm 1w1 vì 1w1 định nghĩa ai thuộc team của ai. Dù chọn hướng nào, giá trị gói lưu trong database (bảng `AppSettings` của 1w16 hoặc cột riêng), Admin đổi được không cần deploy; thiếu thì dùng `Wigo:Plan`.

### Hoãn (người dùng chọn bỏ qua tạm, 16/12/2026; không nhắc lại)
1w3. **Đăng nhập Google (OpenID Connect):** chưa có trong code (nút chỉ hiện thông báo). Cần OAuth client, `AddGoogle` + luồng callback, redirect URI theo domain.
1w4. **SMS OTP:** đăng nhập bằng số điện thoại chưa có bước OTP; code gửi SMS đã có nhưng chưa được gọi.
