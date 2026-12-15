# Nhật ký phiên

Mỗi phiên một mục ở cuối file, không sửa mục cũ. Mẫu: ngày — việc; kết quả; model; nhánh / commit; lệnh đã chạy và kết quả; việc dở; lưu ý cho phiên sau. Lịch sử trước 16/12/2026 ở `git log` và ghi chú riêng `../CLAUDE.md`.

## 16/12/2026 — Dựng quy trình bàn giao, kho ghi chú, vault Obsidian
- **Kết quả:** xong. Thêm `CLAUDE.md` (repo), `docs/PROGRESS.md`, `docs/BACKLOG.md`, `docs/SESSION-LOG.md`, `docs/notes/` (mục lục, log, hướng dẫn Obsidian), `docs/.obsidian/app.json`, skill `.claude/skills/wiki-lint`; commit luôn `README.md` và 6 trang `docs/` có sẵn; `deploy.yml` bỏ qua commit chỉ sửa tài liệu.
- **Model:** Opus 5.5 làm trực tiếp (chỉ tài liệu + một dòng workflow).
- **Lệnh:** quét `README.md`, `docs/*.md` tìm secret trước khi commit lên repo public: không thấy giá trị thật.
- **Lưu ý cho phiên sau:** việc liên quan host / tài khoản / hạn trial vẫn ở `../CLAUDE.md` (ngoài repo).
