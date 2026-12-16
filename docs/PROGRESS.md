# Tiến độ

## Bàn giao (đọc đầu tiên — cập nhật cuối MỖI phiên, tối đa khoảng 25 dòng)

**Cập nhật lần cuối:** 16/12/2026 (1w17: phòng thử OCR, thử nhanh nhiều model, bộ thử có chấm điểm, bảng xếp hạng).

**Đang ở đâu**
- Mã nguồn đã chuyển sang repo `quynhtruong3001/wigo` (nhánh `master`), push `master` tự deploy (từ 15/12/2026).
- Ảnh tải lên đi qua action có kiểm tra quyền (commit `60bfd30`); mật khẩu seed bỏ khỏi code (cần `Seed:LeadPassword` cho database mới).
- Tài liệu dự án: 6 trang trong `docs/`, mục lục ở [notes/README.md](notes/README.md).
- Chạy local được: SQL Server trong Docker (container `wigo-sql`), cấu hình ở `appsettings.Development.json` (gitignored). Cách dựng: [SESSION-LOG.md](SESSION-LOG.md) mục 16/12/2026 "OCR đợt 1".
- Loạt OCR (1w6–1w15 trong [BACKLOG.md](BACKLOG.md)): xong 1w6, 1w7, 1w12, 1w16, 1w17. Trang `/OcrLab` (chỉ Admin): thử nhanh nhiều model, bộ thử `/OcrLab/Samples`, lần chạy có trần chi phí, bảng xếp hạng.
- Local đã có 2 khóa (Google, OpenRouter) và 6 model trong `RouterAi:OcrModels`. Thử thật 16/12: 3 model OpenRouter đọc đúng 4/4 trường trên ảnh tổng hợp (~$0,0002–0,0006/lần); Gemini 3.8 Flash trả 503 "high demand".

**Việc kế tiếp**
- Toàn bộ OCR nằm trên nhánh `dev`, CHƯA merge `master`: người dùng muốn test kỹ trên local trước. Merge = deploy, phải hỏi.
- **Người dùng:** thêm vài ảnh chứng từ thật vào bộ thử (`/OcrLab/Samples`, chạy `dotnet run --launch-profile https`), chạy so sánh, chọn model mặc định. Thử lại Gemini khi hết quá tải.
- Đợt code kế tiếp: 1w8 (theo thứ tự người dùng chốt: 1w1, 1w8, 1w15, 1w9, 1w10, 1w11; hoãn 1w3, 1w4). Hỏi executor trước khi làm.
- Trước 1w1: người dùng chốt hướng gói theo chủ thể (1w18).
- Còn nhỏ (không chặn): 1w19 (phòng thử); từ 1w16: cảnh báo danh mục sai ghi mỗi request, batch phân giải model cho từng file.
- Production chưa có khóa: khi đưa lên, điền `RouterAi:*` vào `appsettings.Production.json` và cập nhật secret `APPSETTINGS_PRODUCTION`.

**Việc chặn trước một mốc**
- Trước khi dùng dữ liệu thật: 1w1 (đăng ký tài khoản quản lý).
- Host trial hết hạn khoảng 12/02/2027: chi tiết và nhắc nhở ở ghi chú riêng ngoài repo (`../CLAUDE.md`).

**Cách ghi tiếp:** việc xong → xóa khỏi khối này (chi tiết ở [SESSION-LOG.md](SESSION-LOG.md)); việc phát sinh → [BACKLOG.md](BACKLOG.md).
