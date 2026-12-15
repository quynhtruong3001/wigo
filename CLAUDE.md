# WIGO backend — quy tắc làm việc cho AI

Repo **public**, dự án demo (dùng để đăng ký dự thi). Ghi chú riêng tư (host, tài khoản, mật khẩu, lỗ hổng chưa sửa) nằm **ngoài repo** ở `../CLAUDE.md`; không chép nội dung đó vào repo. Không commit secret, `appsettings*.json` thật, dữ liệu cá nhân.

## Bắt đầu và kết thúc phiên
- **Bắt đầu:** đọc **chỉ** mục "Bàn giao" của [docs/PROGRESS.md](docs/PROGRESS.md) và 2–3 mục cuối của [docs/SESSION-LOG.md](docs/SESSION-LOG.md). Đọc [docs/BACKLOG.md](docs/BACKLOG.md) khi lập kế hoạch hoặc chạm tới mục liên quan.
- **Kết thúc (bắt buộc, kể cả khi chưa xong):** sửa mục "Bàn giao" (đang ở đâu, việc kế tiếp, việc chặn; **tối đa khoảng 25 dòng, mỗi dòng 1–2 câu, việc xong thì xóa khỏi khối**), thêm một mục cuối `SESSION-LOG.md` (ngày, việc, lệnh đã chạy và kết quả, việc dở, lưu ý), việc phát sinh ghi vào `BACKLOG.md` (số kế tiếp ở đầu file; mục xong thì xóa, chi tiết đã ở SESSION-LOG).
- Tài liệu dự án (kiến trúc, cơ sở dữ liệu, route, luồng nghiệp vụ, xác thực, cấu hình triển khai) ở `docs/*.md`, mục lục ở [docs/notes/README.md](docs/notes/README.md). Đổi code làm sai tài liệu → sửa tài liệu trong cùng commit.

## Kho ghi chú (LLM wiki): `docs/notes/`
Kiến thức lâu dài không thuộc tài liệu dự án: tóm tắt nguồn ngoài, so sánh công cụ, câu trả lời nghiên cứu. Mục lục `docs/notes/README.md`, nhật ký `docs/notes/log.md` (mục dạng `## [YYYY-MM-DD] ingest|query|lint | tiêu đề`, chỉ ghi thêm).
- **Query:** câu hỏi kiến thức → đọc mục lục trước, mở trang liên quan, trả lời kèm trang đã dùng; không có trang phù hợp mới tìm nguồn ngoài.
- **Lưu lại:** câu trả lời dùng nguồn ngoài hoặc tổng hợp nhiều trang, còn giá trị về sau → trang `docs/notes/<chu-de>.md` (ý chính, kết luận, URL nguồn, ngày đọc) + một dòng mục lục + một mục log `query`. Câu trả lời dùng một lần thì không lưu. Memory chỉ giữ con trỏ ngắn.
- **Ingest:** người dùng đưa nguồn (URL, hoặc file ở `docs/notes/raw/`, không sửa file nguồn) → tóm tắt thành trang, sửa trang liên quan, cập nhật mục lục, ghi log `ingest`.
- **Chuẩn trang:** frontmatter `tags` / `updated` / `sources`; file trong `docs/` nối bằng link markdown tương đối, không `[[wikilink]]`; file ngoài `docs/` giữ trong backtick. Chi tiết đầu `docs/notes/README.md`.
- **Repo public:** trang ghi chú không chứa thông tin host, tài khoản, cách khai thác lỗ hổng chưa sửa.
- `docs/` mở được bằng Obsidian ([docs/notes/obsidian.md](docs/notes/obsidian.md)); chỉ `docs/.obsidian/app.json` được commit.
- Rà kho: skill `/wiki-lint` (khi người dùng gọi).

## Commit và deploy
- Push lên `master` **tự deploy lên site thật** (`.github/workflows/deploy.yml`). Commit chỉ sửa `docs/**`, `*.md`, `.claude/**` không kích hoạt deploy (`paths-ignore`).
- Thay đổi code: build được (`dotnet build`) trước khi push; hỏi người dùng trước khi push code lên `master`.
