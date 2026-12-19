---
tags: [answer]
updated: 2026-12-19
sources: [https://api.vietqr.io/v2/banks]
---

# Đối chiếu mã BIN ngân hàng với danh sách VietQR

Ngày đối chiếu: 19/12/2026. Nguồn: `GET https://api.vietqr.io/v2/banks` (công khai, không gửi dữ liệu gì; trả 78 mục gồm mã BIN, tên ngắn, tên đầy đủ, cờ `transferSupported` / `lookupSupported`). Danh sách trong code: `Helpers/VietQr.cs`.

## Kết quả
- 50 mã BIN trong danh sách cũ của WIGO đều có trong danh sách chính thức và **không có mã nào sai**.
- Hai mục đổi tên hiển thị theo danh sách chính thức: `970406` DongA Bank → **Vikki Bank** (Ngân hàng số Vikki, tên đầy đủ ghi rõ trước đây là Đông Á); `970454` BVBank → **Viet Capital Bank** (Bản Việt; tên đầy đủ giữ "BVBank").
- Thêm 7 mục còn thiếu có thể nhận chuyển khoản: KBank `668888`, MoMo `971025`, ZaloPay `971101`, TNEX `963326`, HSBC `458761`, Kookmin Hà Nội `970462`, Kookmin TP.HCM `970463`.
- Không thêm: chi nhánh ngân hàng nước ngoài không nhận chuyển khoản (`transferSupported = false`: KEB Hana, IBK, Cathay, DBS, Citibank, BNP...), ví doanh nghiệp (Bảo Kim, Casso, MVAS), PVcomBank Pay (trùng ngân hàng mẹ).
- Timo `963388` vẫn có trong danh sách chính thức (Timo by Bản Việt, `lookupSupported = 0`): giữ.
- Tên đầy đủ của Sacombank trong danh sách VietQR ghi "Sài Gòn Tài Lộc" (khác tên pháp lý "Sài Gòn Thương Tín"): giữ tên pháp lý trong code, BIN `970403` đúng.

## Lưu ý
- Danh sách thay đổi theo thời gian (đổi tên, sáp nhập): rà lại định kỳ bằng cùng lệnh gọi trên.
- Cờ `transferSupported = false` của một số ngân hàng nội địa nhỏ (GPBank, CBBank...) chỉ nghĩa là dịch vụ tra cứu của VietQR không hỗ trợ; BIN vẫn đúng nên giữ để đọc mã QR.
