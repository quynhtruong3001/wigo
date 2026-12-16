# Tiến độ

## Bàn giao (đọc đầu tiên — cập nhật cuối MỖI phiên, tối đa khoảng 25 dòng)

**Cập nhật lần cuối:** 16/12/2026 (xong 1w8: lưu kết quả AI vào `Expense.OcrData`, đối chiếu với số liệu người nộp ở trang duyệt).

**Đang ở đâu**
- Mã nguồn đã chuyển sang repo `quynhtruong3001/wigo` (nhánh `master`), push `master` tự deploy (từ 15/12/2026).
- Ảnh tải lên đi qua action có kiểm tra quyền (commit `60bfd30`); mật khẩu seed bỏ khỏi code (cần `Seed:LeadPassword` cho database mới).
- Tài liệu dự án: 6 trang trong `docs/`, mục lục ở [notes/README.md](notes/README.md).
- Chạy local được: SQL Server trong Docker (container `wigo-sql`), cấu hình ở `appsettings.Development.json` (gitignored). Cách dựng: [SESSION-LOG.md](SESSION-LOG.md) mục 16/12/2026 "OCR đợt 1".
- Loạt OCR (1w6–1w15 trong [BACKLOG.md](BACKLOG.md)): xong 1w6, 1w7, 1w8, 1w12, 1w15, 1w16, 1w17, 1w19, 1w22. Trang `/OcrLab` (chỉ Admin): thử nhanh nhiều model, bộ thử `/OcrLab/Samples`, lần chạy có trần chi phí, bảng xếp hạng.
- Local đã có 2 khóa (Google, OpenRouter) và 6 model trong `RouterAi:OcrModels`. Thử thật 16/12: 3 model OpenRouter đọc đúng 4/4 trường trên ảnh tổng hợp (~$0,0002–0,0006/lần); Gemini 3.8 Flash trả 503 "high demand".

**Việc kế tiếp**
- Toàn bộ OCR nằm trên nhánh `dev`, CHƯA merge `master`: người dùng muốn test kỹ trên local trước. Merge = deploy, phải hỏi.
- **Người dùng:** thêm vài ảnh chứng từ thật vào bộ thử (`/OcrLab/Samples`, chạy `dotnet run --launch-profile https`), chạy so sánh, chọn model mặc định. Thử lại Gemini khi hết quá tải.
- **Ưu tiên (người dùng chốt 16/12):** OCR chứng từ + phòng thử OCR trước, việc khác (1w1, 1w18, 1w14, 1w5) để sau.
- **Đợt code kế tiếp: 1w21** (OCR đọc giảm giá + danh sách món trong phòng thử), rồi 1w9, 1w10, 1w11, 1w13; 1w20 (2 lỗi nhỏ từ review) lúc nào tiện. Hỏi executor trước khi làm. 1w21 nên ghi thêm `subtotal`/`discount` vào JSON `OcrData` (phiên bản 2) và bảng đối chiếu của 1w8.
- **1w8 chưa thử trên trình duyệt:** quét ảnh → nộp với số tiền sửa khác → trang duyệt phải có bảng "Đối chiếu với AI" tô dòng số tiền, cờ "Số tiền khác AI đọc", ghi chú "người nộp đã sửa"; giao dịch nhập tay hoặc giao dịch cũ chỉ hiện một dòng ghi chú.
- **1w22 chưa thử trên trình duyệt:** migration `AddDraftsAndOcrCache` tự chạy khi khởi động app local. Cần thử: quét ảnh → tắt trang → "Giao dịch của tôi" > "Đang nhập dở" > Tiếp tục (ảnh, trường, kết quả OCR phải về đủ) → Gửi (nháp biến mất, chứng từ có ảnh); quét lại cùng ảnh không tốn lần gọi AI; nộp lại cùng ảnh thì trang duyệt có cờ "Chứng từ trùng file".
- Nhập bằng giọng nói đang tạm ẩn (người dùng quyết định 16/12); cách bật lại ở [kien-truc.md](kien-truc.md#wigo-voicejs).
- Production chưa có khóa: khi đưa lên, điền `RouterAi:*` vào `appsettings.Production.json` và cập nhật secret `APPSETTINGS_PRODUCTION`.

**Việc chặn trước một mốc**
- Trước khi dùng dữ liệu thật: 1w1 (đăng ký tài khoản quản lý).
- Host trial hết hạn khoảng 12/02/2027: chi tiết và nhắc nhở ở ghi chú riêng ngoài repo (`../CLAUDE.md`).

**Cách ghi tiếp:** việc xong → xóa khỏi khối này (chi tiết ở [SESSION-LOG.md](SESSION-LOG.md)); việc phát sinh → [BACKLOG.md](BACKLOG.md).
