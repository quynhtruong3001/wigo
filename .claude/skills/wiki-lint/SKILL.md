---
name: wiki-lint
description: Dùng khi người dùng yêu cầu rà kho kiến thức của WIGO (auto-memory, ghi chú riêng ../CLAUDE.md, tài liệu docs/): tìm mâu thuẫn, thông tin lỗi thời, link hỏng, trang thiếu trong mục lục, mục backlog đã xong, rồi ghi báo cáo để người dùng duyệt từng mục trước khi sửa.
---

# Rà soát kho kiến thức WIGO (wiki lint)

Mục đích: kiến thức của dự án nằm ở nhiều chỗ và dễ lệch nhau. Rà định kỳ để phiên AI sau không đọc phải thông tin sai.

## Nguồn được rà
- Memory: thư mục `~/.claude/projects/` có tên chứa `wigo` (vd `C--Users-khoan-desktop-wigo`), file `memory/MEMORY.md` và các file memory.
- Ghi chú riêng ngoài repo: `../CLAUDE.md` (thư mục `C:\Users\khoan\Desktop\wigo`).
- Repo: `CLAUDE.md`, `README.md`, `docs/*.md` (tài liệu dự án), `docs/PROGRESS.md` (mục "Bàn giao"), `docs/BACKLOG.md`, `docs/SESSION-LOG.md`, `docs/notes/` (mục lục `README.md`, `log.md`, các trang).

## Nguyên tắc
- Chỉ đọc. Đầu ra là file báo cáo và một mục `lint` trong `docs/notes/log.md`.
- Mỗi phát hiện ghi vị trí (`file:dòng` hoặc tên memory) và trích ngắn.
- Không đoán; chưa chắc thì ghi "cần người dùng xác nhận". Nguồn có ngày mới hơn thường đúng hơn, nói rõ nguồn nào thắng.
- Không đưa mật khẩu, khóa API, thông tin host, dữ liệu cá nhân vào báo cáo.
- Quét nhiều file → giao Agent `model: "haiku"`; phiên chính chỉ phán đoán.

## Các bước
1. **Kiểm tra cơ học** (script ngắn trong scratchpad, chỉ in phát hiện):
   - Link markdown tương đối trong `docs/**` và `CLAUDE.md` trỏ tới file có thật.
   - Mỗi trang trong `docs/notes/` (trừ `README.md`, `log.md`, `raw/`) và mỗi trang `docs/*.md` có dòng trong mục lục `docs/notes/README.md`, và ngược lại.
   - Mục `log.md` đúng dạng `## [YYYY-MM-DD] ingest|query|lint | …`.
   - Khối "Bàn giao" của `PROGRESS.md` dài hơn khoảng 25 dòng.
   - `MEMORY.md` trỏ tới file có thật; file memory có dòng trong `MEMORY.md`.
2. **Kiểm tra ngữ nghĩa:**
   - Tài liệu `docs/*.md` mô tả hành vi mà code đã đổi (đối chiếu `SESSION-LOG.md`, `git log`).
   - Mục `BACKLOG.md` mà `SESSION-LOG.md` / `git log` cho thấy đã xong; mục "Bàn giao" đã cũ.
   - Mâu thuẫn giữa `../CLAUDE.md`, memory và tài liệu repo (ngày, trạng thái, cấu hình).
   - Thông tin riêng tư (host, tài khoản, cách khai thác lỗ hổng chưa sửa) lọt vào repo public → mức **Cao**.
3. **Ghi báo cáo** vào `../wiki-lint/<YYMMDD>-report.md` (ngoài repo, vì có thể nhắc lỗ hổng). Mỗi loại một bảng: `| # | Mức | Vị trí | Trích dẫn | Đề xuất sửa |`. Mức: Cao = sai đang được dùng hoặc lộ thông tin; Trung bình = lỗi thời; Thấp = trình bày.
4. **Trả lời người dùng:** số phát hiện theo loại + đường dẫn báo cáo; hỏi áp dụng mục nào. Chỉ sửa sau khi được duyệt.

## Không làm
- Không tự sửa / xóa nguồn nào khi chưa được duyệt; không đọc mã nguồn ngoài mức cần để xác nhận một phát hiện; không commit / push trong lúc rà.
