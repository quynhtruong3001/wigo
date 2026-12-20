# Tiến độ

## Bàn giao (đọc đầu tiên — cập nhật cuối MỖI phiên, tối đa khoảng 25 dòng)

**Cập nhật lần cuối:** 20/12/2026 (production = `master` = `dev` = `0a3eb8c`; site MyASP đã xóa và tạo lại cùng tên, demo đã reset).

**Đang ở đâu**
- Mã nguồn ở repo `quynhtruong3001/wigo` (nhánh `master`), push `master` tự deploy (docs-only thì không). `dev` = `master`; từ đây merge = deploy, phải hỏi người dùng.
- 19/12 đã merge `dev` → `master`, xóa sạch database production rồi app tự migrate + nạp demo (1w1 cả 5 đợt, 1w29–1w42 đều đã lên production, gồm sửa lỗ đăng ký mở quyền quản lý).
- 20/12 người dùng xóa site MyASP và tạo lại cùng tên (URL không đổi; database giữ nguyên). Mất `wwwroot/uploads` và `App_Data/ocr-lab`, chưa có sao lưu (1w44). Đã redeploy `master`, chạy `dotnet run -- reset-demo` trên production (4 dự án, 29 giao dịch, 49 ảnh hóa đơn).
- Commit `0a3eb8c`: "Nhập bộ mẫu chuẩn" tự chép lại ảnh mẫu bị mất; đã deploy.
- Tài liệu bàn giao cho dev mới và AI: [HANDOFF.md](HANDOFF.md) (tài liệu riêng tư nằm ngoài repo). Tài liệu tính năng + kịch bản demo: [tinh-nang-va-kich-ban-demo.md](tinh-nang-va-kich-ban-demo.md); mục lục tài liệu ở [notes/README.md](notes/README.md).
- Chạy local: SQL Server trong Docker (container `wigo-sql`, database `WigoDev`), cấu hình ở `appsettings.Development.json` (gitignored).
- AI production: GPT-6 Luna qua OpenRouter cho mọi lời gọi chung; model OCR mặc định lưu trong database nên phải chọn lại sau mỗi lần xóa database.
- Đã chạy 51 mẫu × 4 model hai lần (20/12): kết quả, dữ liệu và công cụ lưu lần chạy ở [notes/ket-qua-chay-ocr-2026-12-20.md](notes/ket-qua-chay-ocr-2026-12-20.md) và `tools/ocr-runs/`; sau mỗi lần chạy lớn xuất + phân tích lại.
- Nhập bằng giọng nói đang tạm ẩn; cách bật lại ở [kien-truc.md](kien-truc.md#wigo-voicejs).

**Việc kế tiếp**
- **Người dùng (tay):** đăng nhập Admin, vào `/OcrLab/Samples` bấm "Nhập bộ mẫu chuẩn" (chép lại ảnh 51 mẫu), chọn lại `gpt-6-luna` làm model OCR mặc định; chạy 51 mẫu × 4 model khi muốn (ước tính 0,17–0,47 USD, chia 2 lần chạy vì trần 0,50 USD).
- Bàn giao cho dev mới: cách chuyển tài khoản (host, repo, khóa AI) chưa quyết.
- Đợt code kế tiếp do người dùng/dev mới chọn: 1w43 (chấm "Gợi ý che" trong phòng thử OCR), 1w44 (sao lưu file tải lên), 1w18 (chốt hướng gói), 1w14. Xem [BACKLOG.md](BACKLOG.md).

**Việc chặn trước một mốc**
- Trước khi dùng dữ liệu thật: 1w1 (đăng ký tài khoản quản lý) và phần còn lại của 1w13 (khóa Gemini có billing, kiểm endpoint OpenRouter với `data_collection=deny`, hồ sơ chuyển dữ liệu ra nước ngoài).
- Host trial hết hạn khoảng 12/02/2027: chi tiết ở ghi chú riêng ngoài repo (`../CLAUDE.md`).

**Cách ghi tiếp:** việc xong → xóa khỏi khối này (chi tiết ở [SESSION-LOG.md](SESSION-LOG.md)); việc phát sinh → [BACKLOG.md](BACKLOG.md).
