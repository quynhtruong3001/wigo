# Nhật ký phiên

Mỗi phiên một mục ở cuối file, không sửa mục cũ. Mẫu: ngày — việc; kết quả; model; nhánh / commit; lệnh đã chạy và kết quả; việc dở; lưu ý cho phiên sau. Lịch sử trước 16/12/2026 ở `git log` và ghi chú riêng `../CLAUDE.md`.

## 16/12/2026 — Dựng quy trình bàn giao, kho ghi chú, vault Obsidian
- **Kết quả:** xong. Thêm `CLAUDE.md` (repo), `docs/PROGRESS.md`, `docs/BACKLOG.md`, `docs/SESSION-LOG.md`, `docs/notes/` (mục lục, log, hướng dẫn Obsidian), `docs/.obsidian/app.json`, skill `.claude/skills/wiki-lint`; commit luôn `README.md` và 6 trang `docs/` có sẵn; `deploy.yml` bỏ qua commit chỉ sửa tài liệu.
- **Model:** Opus 5.5 làm trực tiếp (chỉ tài liệu + một dòng workflow).
- **Lệnh:** quét `README.md`, `docs/*.md` tìm secret trước khi commit lên repo public: không thấy giá trị thật.
- **Lưu ý cho phiên sau:** việc liên quan host / tài khoản / hạn trial vẫn ở `../CLAUDE.md` (ngoài repo).

## 16/12/2026 — OCR đợt 1: phân tích, chạy local, 1w6 + 1w7 + 1w12
- **Kết quả:** xong. Phân tích tính năng OCR → thêm 1w6–1w14 vào BACKLOG (sau đó thêm 1w15). Làm 1w6 (ghi log mọi lỗi OCR qua `ILogger`, không log khóa API hay nội dung ảnh), 1w7 (`ExtractOcr`/`ExtractOcrBatch` trả 401 JSON khi chưa đăng nhập; giới hạn tần suất policy `ocr`, mặc định 10 lần/phút, vượt trả 429; giao diện hiện toast), 1w12 (`ReadSettings` + `PostChatAsync` dùng chung, một BaseUrl mặc định là endpoint Gemini, HttpClient tên `RouterAi` có timeout, `CancellationToken`, `response_format: json_object` qua `RouterAi:JsonMode`, bỏ chữ "router.AI", `ChatController` không trả `ex.Message` ra trình duyệt). Sửa `cau-hinh-trien-khai.md`, `kien-truc.md`, `route.md`. Thêm phần lệnh và kiến trúc vào `CLAUDE.md` (commit `d64a938`).
- **Model:** Opus 5.5 phân tích, viết đặc tả, review; Sonnet 5.5 viết code. Review 1 vòng, không có lỗi Critical/High.
- **Chạy local:** SQL Server 2022 trong Docker: `docker run -d --name wigo-sql -e ACCEPT_EULA=Y -e MSSQL_SA_PASSWORD=<mật khẩu> -p 1433:1433 -v wigo-sql-data:/var/opt/mssql --restart unless-stopped mcr.microsoft.com/mssql/server:2022-latest`; `appsettings.Development.json` có chuỗi kết nối `Server=localhost,1433;Database=WigoDev;User Id=sa;...;TrustServerCertificate=True` và `Seed:LeadPassword`; `dotnet run --launch-profile https`. Chứng chỉ dev chưa được tin cậy (`dotnet dev-certs https --trust` nếu cần).
- **Lệnh kiểm tra:** `dotnet build`: 0 lỗi, 0 cảnh báo. Gọi `ExtractOcrBatch` khi chưa đăng nhập: 10 lần 401 rồi 429 với JSON thông báo. Đăng nhập thành viên thử (số `0901234567`, chỉ trong DB local) rồi gọi: 200, kết quả nhập tay, log ghi "OCR skipped … ApiKey is not configured". Chưa thử với khóa API thật (chưa có khóa).
- **Lưu ý cho phiên sau:** cookie của app có cờ Secure, thử bằng curl phải dùng `https://localhost:7050` với `-k`. `response_format` chưa được thử với Gemini.
- **Sau commit `e7cbd04`:** người dùng chốt backlog (làm 1w1 kiểu "quản trị tạo tài khoản quản lý", 1w8 + so sánh dữ liệu nộp với AI, 1w15, 1w9–1w11; hoãn 1w3, 1w4). Tra giá 10 model OCR → [notes/so-sanh-model-ocr.md](notes/so-sanh-model-ocr.md); `gemini-3.7-flash` đã ngừng nên model mặc định đổi sang `gemini-3.8-flash` (code + tài liệu). MyASP.NET: trial và Basic chỉ 1 site; site dev cần gói Pro (người dùng chưa quyết).
