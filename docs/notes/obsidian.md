---
tags: [topic]
updated: 2026-12-16
sources:
  - https://gist.github.com/karpathy/442a6bf555914893e9891c11519de94f
  - https://obsidian.md
---

# Mở kho tài liệu bằng Obsidian

Obsidian chỉ dùng để **xem** và đưa nguồn vào; AI vẫn sửa file trực tiếp, Obsidian tự thấy thay đổi. Không bắt buộc.

## Cài và mở (một lần)
1. Tải Obsidian cho Windows ở https://obsidian.md (miễn phí cho dùng cá nhân), cài như ứng dụng thường.
2. **Open folder as vault** → chọn `C:\Users\khoan\Desktop\wigo\Wigo-backend\docs` (đúng thư mục `docs`, không chọn gốc repo — có `bin`, `obj`, `wwwroot` làm Obsidian chậm).
3. Hỏi "Trust author and enable plugins?" → **Trust** (vault chỉ có cài đặt, không có plugin).
4. Mở [notes/README.md](README.md) làm trang bắt đầu.

## Cài đặt đã commit (`docs/.obsidian/app.json`)
- Link mới là **link markdown tương đối** (không `[[wikilink]]`) để GitHub vẫn mở được; đổi tên file thì Obsidian tự sửa link.
- File mới mặc định vào `notes/`; ảnh dán vào lưu ở `notes/raw/assets/`.
- Cài đặt riêng máy (bố cục, plugin, theme) không commit — `.gitignore` chỉ cho `app.json` đi qua.

## Dùng hằng ngày
- `Ctrl+G` graph view · `Ctrl+O` mở file theo tên · `Ctrl+Shift+F` tìm trong mọi file · bảng Backlinks bên phải.

## Đưa nguồn vào (ingest) bằng Web Clipper
1. Cài tiện ích **Obsidian Web Clipper** cho Chrome (https://obsidian.md/clipper); chọn vault `docs`, thư mục lưu `notes/raw`.
2. Mở bài viết → bấm Clipper → bài lưu thành markdown trong `notes/raw/`.
3. Bảo Claude: "ingest `notes/raw/<file>.md`".

**Repo public:** mọi thứ trong `notes/raw/` lên GitHub công khai — không clip trang có dữ liệu cá nhân, tài liệu nội bộ hay nội dung không được phép đăng lại.
