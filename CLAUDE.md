# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

# WIGO backend — quy tắc làm việc cho AI

Repo **public**, dự án demo (dùng để đăng ký dự thi). Ghi chú riêng tư (host, tài khoản, mật khẩu, lỗ hổng chưa sửa) nằm **ngoài repo** ở `../CLAUDE.md`; không chép nội dung đó vào repo. Không commit secret, `appsettings*.json` thật, dữ liệu cá nhân.

## Bắt đầu và kết thúc phiên
- **Dev mới hoặc AI mới vào dự án:** đọc [docs/HANDOFF.md](docs/HANDOFF.md) trước (sản phẩm, hiện trạng, hosting, AI, demo, rủi ro).
- **Bắt đầu:** đọc **chỉ** mục "Bàn giao" của [docs/PROGRESS.md](docs/PROGRESS.md) và 2–3 mục cuối của [docs/SESSION-LOG.md](docs/SESSION-LOG.md). Đọc [docs/BACKLOG.md](docs/BACKLOG.md) khi lập kế hoạch hoặc chạm tới mục liên quan.
- **Kết thúc (bắt buộc, kể cả khi chưa xong):** sửa mục "Bàn giao" (đang ở đâu, việc kế tiếp, việc chặn; **tối đa khoảng 25 dòng, mỗi dòng 1–2 câu, việc xong thì xóa khỏi khối**), thêm một mục cuối `SESSION-LOG.md` (ngày, việc, lệnh đã chạy và kết quả, việc dở, lưu ý), việc phát sinh ghi vào `BACKLOG.md` (số kế tiếp ở đầu file; mục xong thì xóa, chi tiết đã ở SESSION-LOG).
- Tài liệu dự án (kiến trúc, cơ sở dữ liệu, route, luồng nghiệp vụ, xác thực, cấu hình triển khai) ở `docs/*.md`, mục lục ở [docs/notes/README.md](docs/notes/README.md). Đổi code làm sai tài liệu → sửa tài liệu trong cùng commit.

## Lệnh
Một project duy nhất `Wigo.csproj` (ASP.NET Core MVC, `net9.0`), chạy lệnh ở thư mục gốc repo.
- Build: `dotnet build`. **Chưa có test tự động** và chưa có linter; kiểm tra thay đổi bằng build + chạy app.
- Chạy: `dotnet run --launch-profile https` → `https://localhost:7050` (profile `http`: `http://localhost:5294`). Cần `appsettings.Development.json` (gitignored) có `ConnectionStrings:DefaultConnection`, mẫu ở [docs/cau-hinh-trien-khai.md](docs/cau-hinh-trien-khai.md).
- **Mỗi lần khởi động đều migrate + seed** (`DbInitializer.SeedAsync` trong `Program.cs`) vào database của chuỗi kết nối đang có hiệu lực: kiểm tra chuỗi kết nối trước khi chạy app hoặc `dotnet ef database update`.
- Migration: `dotnet ef migrations add <Ten>` (cần `dotnet tool install --global dotnet-ef`, repo không có tool manifest). Không cần chạy `database update` tay; production cũng migrate lúc khởi động.

## Kiến trúc (tóm tắt; chi tiết ở [docs/kien-truc.md](docs/kien-truc.md))
- Controller → service (DI, đăng ký trong `Program.cs`) → `WigoDbContext` (`IdentityDbContext<User>`, chung DB với Identity). Controller không chạm `DbContext` trực tiếp.
- `IWigoUiService` / `WigoUiService` là service chính của mọi màn hình đang dùng (dựng view model, nộp/duyệt giao dịch, hạng mục, tài trợ, thông báo, nhật ký, lưu file). View model nằm ở `ViewModels/WigoViewModels.cs`.
- **Hai thế hệ code song song:** nhóm `Wigo*` là code đang dùng (port từ app React `tranbaoanh`); `ExpenseService`, `ProjectService`, `PublicPortalService`, `MemberOtpService`, các `Expense*`/`Project*ViewModel` là code cũ, phần lớn không còn caller. Sửa tính năng thì sửa nhóm `Wigo*`; kiểm tra caller trước khi đụng code cũ.
- **Phân quyền hai tầng:** vai trò hệ thống bằng `[Authorize(Roles = ...)]`, vai trò theo dự án (`owner`/`approver`/`viewer`/`admin`) bằng `IProjectAccessService.RoleAsync` + `WigoRoles.CanApprove` trong từng action. Action mới phải kiểm cả hai tầng. Xem [docs/xac-thuc-phan-quyen.md](docs/xac-thuc-phan-quyen.md).
- Luật thuần, static, không DB: `Services/Rules/AnomalyRules` (cảnh báo bất thường, không dùng AI) và `LedgerQuery` (chatbot tra cứu sổ trả lời bằng luật). Gói Free/Pro/Business ở `Helpers/WigoPlan`.
- File tải lên trả qua action có kiểm quyền (`Helpers/UploadedFiles.cs`, `Expenses/Evidence`, `Projects/{id}/Brand/{kind}`, `Portal/Evidence`); **không thêm `UseStaticFiles()`** để phục vụ `wwwroot/uploads`.
- AI: `RouterAiService` gọi API kiểu OpenAI `chat/completions` (OCR chứng từ, hỏi đáp có ảnh), cấu hình `RouterAi:*`; key trống thì OCR rơi về nhập tay.
- Giao diện: Razor thuần, **không có bước build front end**. Tailwind v4 bản chạy trong trình duyệt, design token trong `Views/Shared/_WigoHead.cshtml`; layout `_Layout` (công khai), `_DashboardLayout` (quản lý), `_AuthLayout`. Báo cáo: QuestPDF (PDF), EPPlus (Excel) trong `ReportExportService`.
- Text giao diện, comment và tài liệu viết bằng tiếng Việt.

## Kho ghi chú (LLM wiki): `docs/notes/`
Kiến thức lâu dài không thuộc tài liệu dự án: tóm tắt nguồn ngoài, so sánh công cụ, câu trả lời nghiên cứu. Mục lục `docs/notes/README.md`, nhật ký `docs/notes/log.md` (mục dạng `## [YYYY-MM-DD] ingest|query|lint | tiêu đề`, chỉ ghi thêm).
- **Query:** câu hỏi kiến thức → đọc mục lục trước, mở trang liên quan, trả lời kèm trang đã dùng; không có trang phù hợp mới tìm nguồn ngoài.
- **Lưu lại:** câu trả lời dùng nguồn ngoài hoặc tổng hợp nhiều trang, còn giá trị về sau → trang `docs/notes/<chu-de>.md` (ý chính, kết luận, URL nguồn, ngày đọc) + một dòng mục lục + một mục log `query`. Câu trả lời dùng một lần thì không lưu. Memory chỉ giữ con trỏ ngắn.
- **Ingest:** người dùng đưa nguồn (URL, hoặc file ở `docs/notes/raw/`, không sửa file nguồn) → tóm tắt thành trang, sửa trang liên quan, cập nhật mục lục, ghi log `ingest`.
- **Chuẩn trang:** frontmatter `tags` / `updated` / `sources`; file trong `docs/` nối bằng link markdown tương đối, không `[[wikilink]]`; file ngoài `docs/` giữ trong backtick. Chi tiết đầu `docs/notes/README.md`.
- **Lần chạy OCR Lab:** sau mỗi lần chạy lớn trên `/OcrLab`, lưu CSV vào `docs/notes/raw/ocr-runs/<ngày>/` bằng `tools/ocr-runs/export.ps1` rồi sinh báo cáo bằng `tools/ocr-runs/analyze.py` (hướng dẫn `tools/ocr-runs/README.md`; kết quả mẫu: [docs/notes/ket-qua-chay-ocr-2026-12-20.md](docs/notes/ket-qua-chay-ocr-2026-12-20.md)). Chỉ mẫu chuẩn, không lưu chứng từ thật.
- **Repo public:** trang ghi chú không chứa thông tin host, tài khoản, cách khai thác lỗ hổng chưa sửa.
- `docs/` mở được bằng Obsidian ([docs/notes/obsidian.md](docs/notes/obsidian.md)); chỉ `docs/.obsidian/app.json` được commit.
- Rà kho: skill `/wiki-lint` (khi người dùng gọi).

## Commit và deploy
- Push lên `master` **tự deploy lên site thật** (`.github/workflows/deploy.yml`). Commit chỉ sửa `docs/**`, `*.md`, `.claude/**`, `tools/**` không kích hoạt deploy (`paths-ignore`).
- Thay đổi code: build được (`dotnet build`) trước khi push; hỏi người dùng trước khi push code lên `master`.
