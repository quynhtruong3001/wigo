# Bộ hóa đơn mẫu chuẩn cho /OcrLab

Mười một hóa đơn tổng hợp (không có dữ liệu cá nhân) phủ các trường hợp của hóa đơn tổng quát: nhiều voucher, phí dịch vụ + VAT cộng thêm, hóa đơn GTGT nhiều thuế suất, giảm giá từng món và toàn đơn, VAT đã gồm trong giá + làm tròn, bill viết tay, phí giao hàng, tip, hóa đơn chỉ có tổng, ảnh chụp mờ.

- `answers.json`: đáp án đúng (tổng, tạm tính, món, dòng điều chỉnh, ngày, nơi mua, số hóa đơn). Dấu theo `Models/InvoiceAdjustment.cs`: giảm giá âm, phí và thuế cộng thêm dương, thuế `included: true` là dòng thông tin không cộng vào tổng.
- `*.png`: ảnh vẽ bằng script, đáp án lấy từ chính các con số dùng để vẽ.
- Nạp vào bộ thử: `/OcrLab/Samples` -> "Nhập bộ mẫu chuẩn" (chạy lại không thêm trùng, khóa theo `key`).
- Sinh lại (cần Pillow và font Windows): `python tools/ocr-samples/make_samples.py`, rồi commit cả PNG lẫn `answers.json`.
- Thư mục này được đưa vào output publish (`Wigo.csproj`) để nút nhập hoạt động trên production.
