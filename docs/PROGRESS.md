# Tiến độ

## Bàn giao (đọc đầu tiên — cập nhật cuối MỖI phiên, tối đa khoảng 25 dòng)

**Cập nhật lần cuối:** 18/12/2026 (xong 1w29 đợt 2: form nộp hóa đơn tổng quát).

**Đang ở đâu**
- Mã nguồn ở repo `quynhtruong3001/wigo` (nhánh `master`), push `master` tự deploy. Nhánh `dev` đã merge vào `master` và deploy production ngày 18/12 (commit 9775671); từ đây merge = deploy, phải hỏi người dùng.
- Chạy local: SQL Server trong Docker (container `wigo-sql`, database `WigoDev`), cấu hình ở `appsettings.Development.json` (gitignored). Migration `AddDraftsAndOcrCache`, `AddExpenseDiscount`, `AddExpenseInvoices` đã áp vào `WigoDev` (17/12).
- 1w23 xong (17/12, 3 đợt, đã deploy 18/12): mỗi file hóa đơn là một thẻ trên form (`wwwroot/js/wigo-submit.js`), mỗi file một `ExpenseInvoice`; luật cảnh báo chạy theo từng hóa đơn, luật Σ chuyển khoản = tổng; Excel dự án có sheet "Hóa đơn", PDF dự án có mục hóa đơn; cổng công khai và chatbot ở cấp hóa đơn. Cột hóa đơn cũ trên `Expenses` ngừng dùng khi có hóa đơn, xóa sau (1w24). Việc lẻ còn lại và các trường hợp chưa thử trên trình duyệt: 1w25. Giới hạn chờ người dùng quyết: 1w26 (bảng món gộp lặp ở trang duyệt), 1w27 (nhập đơn giá trên form), 1w28 (khuyến mãi từng món).
- Đã thử trên trình duyệt 17/12 (chi tiết ở [SESSION-LOG.md](SESSION-LOG.md)): ảnh lớn được thu nhỏ và khớp bộ đệm OCR; giảm giá + danh sách món; bảng "Đối chiếu với AI" và cờ `ocr_mismatch`, `items_mismatch`; nháp bị xóa sau khi gửi; chặn số tiền 0 và ngày tương lai ở server; PDF đọc được bằng GPT-6 Luna (OpenRouter, `file`) và Gemini 3.8 Flash (`image_url`).
- Model mặc định local hiện là `gpt-6-luna` (OpenRouter). Trang `/OcrLab` (chỉ Admin) so model, nhận cả PDF.
- Tài liệu dự án: `docs/*.md`, mục lục ở [notes/README.md](notes/README.md); ghi chú quyền riêng tư AI ở [notes/quyen-rieng-tu-ai-ocr.md](notes/quyen-rieng-tu-ai-ocr.md).

**Việc kế tiếp**
- 1w29 (hóa đơn tổng quát) đang làm trên `dev`, CHỈ LOCAL, người dùng dặn KHÔNG merge `master` tới khi họ bảo. Đợt 1 (server) và đợt 2 (form nộp: bảng món đủ cột, danh sách điều chỉnh, tóm tắt phép tính, dòng vàng "Khác số đọc từ ảnh" + "Dùng lại", ô lý do sửa CHỈ cảnh báo) xong 18/12. Đợt kế: (3) trang duyệt, Excel/PDF, cổng, chatbot hiện điều chỉnh, rồi xóa cột `Subtotal`/`DiscountAmount`/`DiscountNote` trên `ExpenseInvoices`; (4) bộ ảnh mẫu tự tạo + chấm điểm trong `/OcrLab`. Người làm: Sonnet 5.5.
- Thứ tự sau 1w29 (đã chốt hết, xem BACKLOG): 1w1 tài khoản + thành viên dự án + 2 loại link nộp → 1w31 cổng minh bạch + quy trình che → 1w30 hoàn tiền VietQR → 1w32 nhà tài trợ.
- **Người dùng:** thử trên site thật: giao dịch cũ hiển thị đúng, nộp giao dịch nhiều hóa đơn, `/OcrLab`; chọn model OCR mặc định.
- Production chưa có khóa AI (OCR chạy chế độ nhập tay): điền `RouterAi:*` vào `appsettings.Production.json` (khóa Gemini của project CÓ billing nếu dùng dữ liệu thật), cập nhật secret `APPSETTINGS_PRODUCTION`, chạy lại workflow deploy.
- **Đợt code kế tiếp do người dùng chọn:** 1w18 (chốt hướng gói) rồi 1w1, hoặc 1w14; 1w25 khi cần. Xem [BACKLOG.md](BACKLOG.md).
- Dữ liệu thử trong `WigoDev`: giao dịch 10–13 (13 = 2 hóa đơn + 1 chuyển khoản, 300.000, đã duyệt); UII-1013 (1w29 đợt 2: 2 món, giảm món, voucher, phí, VAT riêng, làm tròn, có lý do sửa, chờ duyệt). Thành viên thử local: SĐT `0901234567`.
- Nhập bằng giọng nói đang tạm ẩn; cách bật lại ở [kien-truc.md](kien-truc.md#wigo-voicejs).

**Việc chặn trước một mốc**
- Trước khi dùng dữ liệu thật: 1w1 (đăng ký tài khoản quản lý) và phần còn lại của 1w13 (khóa Gemini có billing, kiểm endpoint OpenRouter với `data_collection=deny`, hồ sơ chuyển dữ liệu ra nước ngoài).
- Host trial hết hạn khoảng 12/02/2027: chi tiết ở ghi chú riêng ngoài repo (`../CLAUDE.md`).

**Cách ghi tiếp:** việc xong → xóa khỏi khối này (chi tiết ở [SESSION-LOG.md](SESSION-LOG.md)); việc phát sinh → [BACKLOG.md](BACKLOG.md).
