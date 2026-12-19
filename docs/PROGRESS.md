# Tiến độ

## Bàn giao (đọc đầu tiên — cập nhật cuối MỖI phiên, tối đa khoảng 25 dòng)

**Cập nhật lần cuối:** 19/12/2026 (xong 1w32 tài khoản nhà tài trợ).

**Đang ở đâu**
- Mã nguồn ở repo `quynhtruong3001/wigo` (nhánh `master`), push `master` tự deploy. Nhánh `dev` đã merge vào `master` và deploy production ngày 18/12 (commit 9775671); từ đây merge = deploy, phải hỏi người dùng.
- Chạy local: SQL Server trong Docker (container `wigo-sql`, database `WigoDev`), cấu hình ở `appsettings.Development.json` (gitignored). Migration `AddDraftsAndOcrCache`, `AddExpenseDiscount`, `AddExpenseInvoices` đã áp vào `WigoDev` (17/12).
- 1w23 xong (17/12, 3 đợt, đã deploy 18/12): mỗi file hóa đơn là một thẻ trên form (`wwwroot/js/wigo-submit.js`), mỗi file một `ExpenseInvoice`; luật cảnh báo chạy theo từng hóa đơn, luật Σ chuyển khoản = tổng; Excel dự án có sheet "Hóa đơn", PDF dự án có mục hóa đơn; cổng công khai và chatbot ở cấp hóa đơn. Cột hóa đơn cũ trên `Expenses` ngừng dùng khi có hóa đơn, xóa sau (1w24). Việc lẻ còn lại và các trường hợp chưa thử trên trình duyệt: 1w25. Giới hạn chờ người dùng quyết: 1w26 (bảng món gộp lặp ở trang duyệt), 1w27 (nhập đơn giá trên form), 1w28 (khuyến mãi từng món).
- Đã thử trên trình duyệt 17/12 (chi tiết ở [SESSION-LOG.md](SESSION-LOG.md)): ảnh lớn được thu nhỏ và khớp bộ đệm OCR; giảm giá + danh sách món; bảng "Đối chiếu với AI" và cờ `ocr_mismatch`, `items_mismatch`; nháp bị xóa sau khi gửi; chặn số tiền 0 và ngày tương lai ở server; PDF đọc được bằng GPT-6 Luna (OpenRouter, `file`) và Gemini 3.8 Flash (`image_url`).
- Model mặc định local hiện là `gpt-6-luna` (OpenRouter). Trang `/OcrLab` (chỉ Admin) so model, nhận cả PDF.
- Tài liệu dự án: `docs/*.md`, mục lục ở [notes/README.md](notes/README.md); ghi chú quyền riêng tư AI ở [notes/quyen-rieng-tu-ai-ocr.md](notes/quyen-rieng-tu-ai-ocr.md).

**Việc kế tiếp**
- 1w29 (hóa đơn tổng quát) xong cả 4 đợt trên `dev`, CHỈ LOCAL, người dùng dặn KHÔNG merge `master` tới khi họ bảo (merge sẽ chạy 3 migration mới trên production). Đợt 4: `/OcrLab/Samples` có nút "Nhập bộ mẫu chuẩn" (11 ảnh ở `OcrSamples/standard`, tạo lại bằng `python tools/ocr-samples/make_samples.py`), chấm tạm tính, từng dòng điều chỉnh, món. Việc nhỏ còn lại ở mục 1w29 của BACKLOG.
- 1w1 chia 5 đợt (A–E, chi tiết ở BACKLOG), cũng CHỈ LOCAL trên `dev`. A (SuperAdmin `lead@wigo.vn`, trang `/Users`, đăng ký chỉ nhận FinanceLead/Member/Sponsor, bỏ owner ngầm, chặn xuất báo cáo và sửa/xóa giao dịch khác dự án) và B (thành viên SĐT/email + mật khẩu, `/Account/AddEmail` từ lần đăng nhập thứ 2) xong 18/12. C (5 vai trò dự án gồm `submitter`/`sponsor`, thêm bằng email hoặc SĐT, chỉ thành viên dự án mới nộp được, `ProjectMembers.UserId`) xong 19/12. D (link mời `/Join/{token}` có hạn/lượt tùy chọn, mọi yêu cầu chờ owner duyệt, bỏ cấp trước theo email, vô hiệu hóa thành viên có lý do + giữ giao dịch chờ duyệt) xong 19/12. E (link nộp dài hạn `Expenses/Create?projectId=N` chỉ cho thành viên, người ngoài được mời gửi yêu cầu; link ngắn hạn `/g/{token}` cho người ngoài không cần tài khoản, có STK/QR VietQR) xong 19/12 — **1w1 xong cả 5 đợt, CHỈ LOCAL trên `dev`**. Người làm: Sonnet 5.5. Khi merge lên production: thành viên cũ chỉ có SĐT sẽ phải đặt mật khẩu ở lần đăng nhập kế tiếp.
- 1w31 xong 3 đợt 19/12, CHỈ LOCAL trên `dev` (commit `de4042f` cho A + B): cổng mặc định tắt, link `/p/{token}`, cờ công khai từng khoản, bật/tắt mục, hàng chờ + trình che ảnh/PDF (`/Projects/{id}/Redactions`). Đợt C: nút "Gợi ý bằng AI" gửi từng trang cho model OCR mặc định, thêm ô che viền vàng để người duyệt sửa rồi xác nhận, hiện chi phí ước tính (thử với GPT-6 Luna: khoảng $0,0002/trang). Việc còn lại khi merge: mục 1w31 của BACKLOG.
- 1w33 xong 19/12, CHỈ LOCAL trên `dev`: khi đọc OCR ở form nộp (thành viên + link người ngoài), máy chủ hỏi `typesafe/jev-1.16` (OpenRouter Decisions API, ZDR) file có phải hóa đơn / chuyển khoản không; PDF gửi ảnh trang 1 do pdf.js render. Nghi ngờ → cảnh báo vàng trên thẻ file + cờ `not_document` cho người duyệt; không chặn nộp. Migration mới `DocumentChecks1w33`.
- 1w30 xong 19/12, CHỈ LOCAL trên `dev`: thành viên chọn "Chi bằng tiền quỹ" / "Tôi ứng trước, cần hoàn" khi nộp; người duyệt hoàn bằng VietQR, ghi nhận nhiều lần, ảnh chuyển khoản bắt buộc; trang `/Projects/{id}/Refunds` + tab "Hoàn tiền"; người nộp xem ở `track/{token}`. Migration mới `Refunds1w30`. Việc còn lại: BACKLOG 1w34 (thử form thành viên trên trình duyệt).
- 1w32 xong 19/12, CHỈ LOCAL trên `dev`: nhà tài trợ gắn với 1+ nguồn tài trợ (chủ dự án tick ở trang Thành viên / khi duyệt), trang `/Sponsor/{id}` (đã góp / đã chi / còn lại, dòng tiền cả dự án + lọc nguồn mình, chứng từ ĐÃ CHE kể cả khi cổng tắt), quyền lợi truyền thông + minh chứng (mục cổng `benefits`, mặc định tắt), xác nhận khoản góp (cộng vào `FundingSource.Amount`, không tạo khoản thu), hỏi đáp về một khoản chi; quản lý ở tab "Nhà tài trợ" `/Projects/{id}/Sponsors`. Migration mới `Sponsors1w32`. Dự án có nhà tài trợ: MỌI khoản đã ghi sổ vào hàng chờ che. Việc còn lại: BACKLOG 1w35.
- Thứ tự kế tiếp: đợt thử trên trình duyệt (1w34 + 1w35), rồi người dùng quyết merge `dev` → `master`.
- **Người dùng:** thử trên site thật: giao dịch cũ hiển thị đúng, nộp giao dịch nhiều hóa đơn, `/OcrLab`; chọn model OCR mặc định.
- Production chưa có khóa AI (OCR chạy chế độ nhập tay): điền `RouterAi:*` vào `appsettings.Production.json` (khóa Gemini của project CÓ billing nếu dùng dữ liệu thật), cập nhật secret `APPSETTINGS_PRODUCTION`, chạy lại workflow deploy.
- **Đợt code kế tiếp do người dùng chọn:** 1w18 (chốt hướng gói) rồi 1w1, hoặc 1w14; 1w25 khi cần. Xem [BACKLOG.md](BACKLOG.md).
- Dữ liệu thử trong `WigoDev`: giao dịch 10–13 (13 = 2 hóa đơn + 1 chuyển khoản, 300.000, đã duyệt); UII-1013 (1w29 đợt 2: 2 món, giảm món, voucher, phí, VAT riêng, làm tròn, có lý do sửa, chờ duyệt). Thành viên thử local: SĐT `0901234567`.
- Nhập bằng giọng nói đang tạm ẩn; cách bật lại ở [kien-truc.md](kien-truc.md#wigo-voicejs).

**Việc chặn trước một mốc**
- Trước khi dùng dữ liệu thật: 1w1 (đăng ký tài khoản quản lý) và phần còn lại của 1w13 (khóa Gemini có billing, kiểm endpoint OpenRouter với `data_collection=deny`, hồ sơ chuyển dữ liệu ra nước ngoài).
- Host trial hết hạn khoảng 12/02/2027: chi tiết ở ghi chú riêng ngoài repo (`../CLAUDE.md`).

**Cách ghi tiếp:** việc xong → xóa khỏi khối này (chi tiết ở [SESSION-LOG.md](SESSION-LOG.md)); việc phát sinh → [BACKLOG.md](BACKLOG.md).
