# Tiến độ

## Bàn giao (đọc đầu tiên — cập nhật cuối MỖI phiên, tối đa khoảng 25 dòng)

**Cập nhật lần cuối:** 17/12/2026 (xong code nhóm OCR + kiểm tra trên app local; ô tải file dùng chung; rút gọn tên file dài; thiết kế xong 1w23).

**Đang ở đâu**
- Mã nguồn ở repo `quynhtruong3001/wigo` (nhánh `master`), push `master` tự deploy. Toàn bộ OCR nằm trên nhánh `dev`, CHƯA merge `master` (merge = deploy, phải hỏi người dùng).
- Chạy local: SQL Server trong Docker (container `wigo-sql`, database `WigoDev`), cấu hình ở `appsettings.Development.json` (gitignored). Migration `AddDraftsAndOcrCache`, `AddExpenseDiscount` đã áp vào `WigoDev` (17/12).
- Đã thử trên trình duyệt 17/12 (chi tiết ở [SESSION-LOG.md](SESSION-LOG.md)): ảnh lớn được thu nhỏ và khớp bộ đệm OCR; giảm giá + danh sách món; bảng "Đối chiếu với AI" và cờ `ocr_mismatch`, `items_mismatch`; nháp bị xóa sau khi gửi; chặn số tiền 0 và ngày tương lai ở server; PDF đọc được bằng GPT-6 Luna (OpenRouter, `file`) và Gemini 3.8 Flash (`image_url`).
- Model mặc định local hiện là `gpt-6-luna` (OpenRouter). Trang `/OcrLab` (chỉ Admin) so model, nhận cả PDF.
- Tài liệu dự án: `docs/*.md`, mục lục ở [notes/README.md](notes/README.md); ghi chú quyền riêng tư AI ở [notes/quyen-rieng-tu-ai-ocr.md](notes/quyen-rieng-tu-ai-ocr.md).

**Việc kế tiếp**
- **Người dùng:** thử thêm chứng từ thật trên local (`dotnet run --launch-profile https`), chọn model mặc định, rồi quyết định merge `dev` → `master`.
- Trước khi merge: điền `RouterAi:*` vào `appsettings.Production.json` (khóa Gemini của project CÓ billing nếu dùng dữ liệu thật) và cập nhật secret `APPSETTINGS_PRODUCTION`; production sẽ tự áp 2 migration mới khi khởi động.
- **Đợt code kế tiếp: 1w23 "Giao dịch chứa nhiều hóa đơn"** (thiết kế đã chốt hết trong [BACKLOG.md](BACKLOG.md), 3 đợt: database + trang duyệt → form nộp + thẻ hóa đơn → luật, báo cáo, cổng công khai). Chỉ cần hỏi executor. Sau đó: 1w18 (chốt hướng) rồi 1w1, 1w14.
- Lưu ý khi thiết kế 1w23 đợt 2: ô "cam kết" (`Commitment`) chỉ thuộc chế độ nhập tay; ô tải dùng chung `wwwroot/js/wigo-filedrop.js` (thuộc tính `data-wigo-file`, `data-compact`); rút gọn tên file `wigoShortName` (JS) / `FileNames.ShortName` (C#).
- Nhập bằng giọng nói đang tạm ẩn; cách bật lại ở [kien-truc.md](kien-truc.md#wigo-voicejs).

**Việc chặn trước một mốc**
- Trước khi dùng dữ liệu thật: 1w1 (đăng ký tài khoản quản lý) và phần còn lại của 1w13 (khóa Gemini có billing, kiểm endpoint OpenRouter với `data_collection=deny`, hồ sơ chuyển dữ liệu ra nước ngoài).
- Host trial hết hạn khoảng 12/02/2027: chi tiết ở ghi chú riêng ngoài repo (`../CLAUDE.md`).

**Cách ghi tiếp:** việc xong → xóa khỏi khối này (chi tiết ở [SESSION-LOG.md](SESSION-LOG.md)); việc phát sinh → [BACKLOG.md](BACKLOG.md).
