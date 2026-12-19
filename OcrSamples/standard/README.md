# Bộ hóa đơn mẫu chuẩn cho /OcrLab

51 chứng từ tổng hợp (11 mẫu gốc + 40 mẫu mới, không có dữ liệu thật: tên cửa hàng, tên người, số điện thoại, số tài khoản, CCCD, ngân hàng và ví đều là bịa, không dùng thương hiệu thật). Mỗi mẫu có mô tả biến thể (`label`, `note` trong `answers.json`) để xem AI đọc có đúng không.

- `answers.json`: đáp án đúng cho **mọi trường của form "Thêm mẫu"**: `total` (số tiền), `discount` (giảm giá), `subtotal` (tạm tính), `adjustments` (điều chỉnh), `date`, `merchant`, `invoiceNumber`, `note`, cùng `items` và `sensitive`.
  - Dấu theo `Models/InvoiceAdjustment.cs`: giảm giá âm, phí và thuế cộng thêm dương, thuế `included: true` là dòng thông tin không cộng vào tổng.
  - `total` = số tiền khách thực trả cuối cùng (đúng định nghĩa `totalAmount` trong prompt của `RouterAiService`): mẫu có đặt cọc lấy số còn phải trả; mẫu chuyển khoản lấy số tiền chuyển (nếu có dòng phí: tổng thực trừ, `subtotal` = số tiền chuyển, phí là điều chỉnh `fee`); `merchant` của chuyển khoản = tên người / cửa hàng nhận, `invoiceNumber` = mã giao dịch.
  - `discount` = −Σ các dòng điều chỉnh loại `discount` ở cấp hóa đơn (số dương, 0 nếu không có); giảm giá nằm trong từng món KHÔNG tính vào đây (cùng quy ước `InvoiceMath.LegacyDiscount`, `OcrScoring.DiscountCorrect`).
  - `items`: món (số lượng, đơn giá, giảm giá món, thành tiền). Mẫu có số lượng thập phân (1,25 kg) không được chấm món vì `OcrLineItem.Quantity` là số nguyên: bước nhập sẽ để `ExpectedItemsJson` = null.
  - `sensitive`: danh sách vùng thông tin nhạy cảm `{ kind, x, y, w, h }`, chuẩn hóa 0..1 theo ảnh PNG cuối cùng (gốc trên trái; ảnh xoay thì là hộp bao trục của vùng đã xoay), lấy từ hộp chữ Pillow thực vẽ. `kind` thuộc `account_number`, `phone`, `id_number`, `address`, `email`, `qr_code`, `signature`, `person_name` (cùng bộ với `RedactionSuggestService`). `[]` = ảnh không có thông tin nhạy cảm (để đếm báo thừa); số tài khoản bị che bằng `*` vẫn tính là vùng nhạy cảm. Quy ước: thông tin của cá nhân / khách / người bên mua mới tính; số điện thoại, địa chỉ, tên cửa hàng hoặc công ty bên bán in sẵn KHÔNG tính.
- `*.png`: ảnh vẽ bằng script, đáp án và hộp nhạy cảm lấy từ chính các con số / hộp chữ dùng để vẽ.
- Nạp vào bộ thử: `/OcrLab/Samples` -> "Nhập bộ mẫu chuẩn". Mẫu chưa có (theo `key`) được thêm cùng ảnh; mẫu đã có được **cập nhật đáp án** từ `answers.json` (nhãn, loại, số tiền, giảm giá, tạm tính, điều chỉnh, món, ngày, nơi mua, số hóa đơn, ghi chú, vùng nhạy cảm) nhưng giữ nguyên ảnh đã lưu. Sửa tay một mẫu chuẩn sẽ bị đè khi nhập lại.
- Sinh lại (cần Pillow và font Windows; `qrcode` tùy chọn): `python tools/ocr-samples/make_samples.py`, rồi commit cả PNG lẫn `answers.json`. Script chạy hàng loạt `assert`: số học từng mẫu (món, tạm tính, điều chỉnh, tổng), hộp nhạy cảm nằm trong ảnh, độ dài nhãn (≤ 90) và ghi chú (≤ 480).
- Thư mục này được đưa vào output publish (`Wigo.csproj`) để nút nhập hoạt động trên production.

## Danh sách 51 mẫu

### Mẫu gốc (11)

| Khóa | Loại | Biến thể cần thử | Vùng nhạy cảm |
|---|---|---|---|
| `shopee-nhieu-voucher` | in | Shopee: voucher shop + voucher Shopee + freeship | không có |
| `nha-hang-phi-vat` | in | Nhà hàng: phí dịch vụ 5% + VAT 8% | không có |
| `gtgt-nhieu-thue-suat` | in | Hóa đơn GTGT: VAT 8% và 10% tách hai dòng | không có |
| `giam-tung-mon` | in | Giảm giá từng món (không giảm toàn đơn) | không có |
| `giam-mon-va-giam-tong` | in | Giảm giá từng món + giảm giá toàn đơn | không có |
| `sieu-thi-lam-tron` | in | Siêu thị: VAT đã gồm trong giá + làm tròn | không có |
| `bill-viet-tay` | viet-tay | Bill viết tay, không điều chỉnh | không có |
| `giao-do-an-phi` | in | Giao đồ ăn: phí giao, phí đóng gói, mã giảm giá | không có |
| `cafe-tip` | in | Quán cà phê: có dòng tiền tip | không có |
| `khong-mon-chi-tong` | in | Chỉ có tạm tính, giảm giá và tổng (không liệt kê món) | không có |
| `tap-hoa-mo` | in | Ảnh chụp mờ, độ tương phản thấp | không có |

### Bố cục dài, nhiều món, chữ nhỏ, hai cột, số lượng lớn / thập phân

| Khóa | Loại | Biến thể cần thử | Vùng nhạy cảm |
|---|---|---|---|
| `sieu-thi-18-mon` | in | Siêu thị: 18 món, VAT đã gồm trong giá, ảnh chụp xoay 3° | tên, SĐT |
| `hoa-don-dai-cuon` | in | Phiếu dài: 44 món trên cuộn giấy hẹp (ảnh rất cao) | không có |
| `trai-cay-so-luong-thap-phan` | in | Trái cây: số lượng thập phân (1,25 kg), chữ rất nhỏ | không có |
| `vat-tu-hai-cot-vnd` | in | Vật tư: hai cột món bên cạnh nhau, giá 'VNĐ' ở món và '₫' ở tổng | không có |
| `phan-phoi-thung-hop-so-luong-lon` | in | Phân phối: số lượng lớn (150 thùng, 1.200 hộp), VAT 8% | tên, địa chỉ, SĐT |

### Thuế, phí, giảm giá, đặt cọc, trả hàng

| Khóa | Loại | Biến thể cần thử | Vùng nhạy cảm |
|---|---|---|---|
| `gtgt-mst-dia-chi` | in | GTGT: MST người mua, địa chỉ + điện thoại người bán, VAT 10% cộng thêm | tên, địa chỉ, SĐT, chữ ký |
| `vat-da-gom-trong-gia` | in | Bách hóa: VAT 8% đã gồm trong giá (dòng 'đã gồm' nằm trước tổng) | không có |
| `vat-cong-them-10` | in | In ấn: VAT 10% cộng thêm, email nhận hóa đơn | email |
| `phi-phuc-vu-vat-xoay` | in | Quán nhậu: phí phục vụ 10% + VAT 8% tính chồng, ảnh xoay 7° | tên |
| `nhieu-voucher-xien` | in | Siêu thị: 3 voucher/coupon/điểm thưởng, ảnh chụp xiên phối cảnh | tên, SĐT |
| `giam-mon-giam-don-ship` | in | Cửa hàng mỹ phẩm: giảm từng món + giảm 10% đơn + phí ship | tên, SĐT, địa chỉ |
| `giam-phan-tram-va-co-dinh` | in | Giày dép: giảm 15% và voucher cố định cùng lúc; mép trên bị xé mất nửa tên | không có |
| `lam-tron-cong-mo` | in | Quán ăn: làm tròn +400, ảnh mờ và tương phản thấp | SĐT |
| `may-ao-dai-da-coc` | in | Phiếu thu may đo: đã cọc 600.000, số còn phải trả mới là tổng | tên, SĐT |
| `thoi-trang-tra-hang` | in | Thời trang: có dòng trả hàng (món số âm) trừ vào tiền | tên, SĐT |
| `cafe-mon-tang-0d` | in | Quán cà phê: có món tặng 0 đồng ('Tặng') giữa các món | không có |
| `hai-san-chia-bill` | in | Nhà hàng hải sản: tổng bàn 1.043.280, cuối phiếu có dòng chia 4 người | tên, SĐT |

### Định dạng giá, ngày và ngôn ngữ

| Khóa | Loại | Biến thể cần thử | Vùng nhạy cảm |
|---|---|---|---|
| `gia-dau-phay-ngay-iso` | in | Cửa hàng máy tính: giá dùng dấu phẩy (1,250,000), ngày 2026-12-03 14:27, ảnh nhiễu | email |
| `tra-sua-gia-k-ngay-chu` | in | Trà sữa: giá viết kiểu 45k, ngày 'Ngày 05 tháng 12 năm 2026' | không có |
| `nha-sach-gia-hau-to-d` | in | Nhà sách: mọi giá có hậu tố 'đ' dính liền, ngày dd-MM-yy | SĐT |
| `coffee-shop-english` | in | English receipt: service charge 5% + VAT 8%, date 'Dec 07, 2026' | tên, email |
| `burger-anh-viet-xen-ke` | in | Quán burger: tên món tiếng Anh, nhãn tiếng Việt xen kẽ | không có |
| `dien-may-khong-dau` | in | Điện máy: tiếng Việt KHÔNG DẤU, ảnh có bóng đổ chéo | địa chỉ, SĐT |

### Viết tay

| Khóa | Loại | Biến thể cần thử | Vùng nhạy cảm |
|---|---|---|---|
| `tap-hoa-viet-tay-gach-xoa` | viet-tay | Viết tay: gạch đơn giá cũ, ghi lại giá mới | tên, SĐT, chữ ký |
| `phieu-tay-chi-tong` | viet-tay | Viết tay: chỉ có tổng tiền (phiếu thu sửa xe), không liệt kê món | tên, SĐT, chữ ký |

### Ảnh chụp màn hình và hóa đơn dịch vụ

| Khóa | Loại | Biến thể cần thử | Vùng nhạy cảm |
|---|---|---|---|
| `giao-do-an-man-hinh` | in | Ảnh chụp màn hình app giao đồ ăn: 2 phí + mã giảm giá, thông tin giao hàng | tên×2, SĐT, địa chỉ |
| `san-tmdt-chi-tiet-don` | in | Ảnh chụp màn hình đơn sàn thương mại điện tử: voucher shop + sàn, freeship | tên, SĐT, địa chỉ |
| `hoa-don-tien-dien-bac-thang` | in | Hóa đơn tiền điện: 4 bậc giá lũy tiến + VAT 8% | tên, địa chỉ, SĐT |
| `taxi-chuyen-di-hoan-thanh` | in | Màn hình chuyến taxi: cước + phí cầu đường + phí sân bay - khuyến mãi | địa chỉ, tên, SĐT |
| `khach-san-3-dem` | in | Khách sạn: 3 đêm + ăn sáng, phí phục vụ 5% + VAT 10%, CCCD khách | tên, CCCD, SĐT, email, chữ ký |

### Chuyển khoản / ví điện tử (ngân hàng và ví hư cấu)

| Khóa | Loại | Biến thể cần thử | Vùng nhạy cảm |
|---|---|---|---|
| `ck-sao-mai-day-du` | chuyen-khoan | Chuyển khoản: Ngân hàng Sao Mai, đủ tên + số tài khoản hai bên | tên×2, TK×2 |
| `ck-so-tai-khoan-che-sao` | chuyen-khoan | Chuyển khoản: số tài khoản đã che một phần (0071***345, ****4821) | tên×2, TK×2 |
| `ck-co-phi-giao-dich` | chuyen-khoan | Chuyển khoản có phí: số tiền 2.000.000 + phí 1.100, tổng trừ 2.001.100 | tên, TK×2 |
| `ck-che-do-toi` | chuyen-khoan | Chuyển khoản: giao diện chế độ tối (chữ sáng trên nền đen) | tên×2, TK×2 |
| `ck-cat-man-hinh` | chuyen-khoan | Chuyển khoản: ảnh bị cắt, mất thanh trạng thái, tên ngân hàng và hai nút cuối | tên×2, TK×2 |
| `ck-so-tien-bang-chu` | chuyen-khoan | Chuyển khoản: có dòng số tiền bằng chữ (2.400.000 = 'Hai triệu bốn trăm nghìn đồng') | tên×2, TK×2 |
| `vi-hoa-cau-chuyen-so-dien-thoai` | chuyen-khoan | Ví điện tử Hoa Cau: chuyển tới SỐ ĐIỆN THOẠI người nhận | tên×2, SĐT |
| `vi-sen-hong-thanh-toan-qr` | chuyen-khoan | Ví Sen Hồng: thanh toán QR cho cửa hàng, ảnh có mã QR | QR, tên, TK |

### Ca khó

| Khóa | Loại | Biến thể cần thử | Vùng nhạy cảm |
|---|---|---|---|
| `hai-hoa-don-mot-anh` | in | Hai phiếu chồng lên nhau trong một ảnh: tờ phía trước (xoay 5°) là đáp án | SĐT |
| `phieu-tren-khan-ban-caro` | in | Phiếu đặt trên khăn bàn caro đỏ trắng, xoay 5° có bóng đổ | tên, địa chỉ |
