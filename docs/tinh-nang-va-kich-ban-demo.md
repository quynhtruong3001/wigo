# Tính năng mới và kịch bản demo

Tài liệu này mô tả mọi tính năng đã nằm trên nhánh `dev` nhưng chưa có trên `master` trước đợt deploy ngày 19/12/2026 (so sánh `52a7a72..a302fdf`: 31 commit, 278 file, 15 migration), kèm kịch bản demo từng bước cho mỗi tính năng. Mã tính năng `1wNN` là số mục trong [BACKLOG.md](BACKLOG.md) / [SESSION-LOG.md](SESSION-LOG.md). Nhìn chung đợt này biến WIGO từ "sổ Thu · Chi có AI đọc hóa đơn" thành một quy trình đủ vòng: người trong và ngoài nhóm nộp chứng từ, người duyệt kiểm tra có cảnh báo, hoàn tiền cho người ứng trước bằng VietQR, che thông tin cá nhân rồi công khai cổng minh bạch, nhà tài trợ có tài khoản riêng để theo dõi dòng tiền, và quyền hạn đi theo từng dự án thay vì theo vai trò hệ thống.

## Mục lục

| Mã | Tính năng | Vai trò chính | Màn hình / route |
|---|---|---|---|
| 1w29 | Hóa đơn tổng quát: món, giảm giá, voucher, phí, thuế, làm tròn | Người nộp, người duyệt, Admin | `Expenses/Create`, `Expenses/Details`, `/p/{mã}/e/{id}`, `/OcrLab/Samples` |
| 1w1 | Tài khoản do Admin tạo, đăng nhập thành viên bằng mật khẩu, thành viên dự án 5 vai trò, link mời có duyệt, vô hiệu hóa, link nộp dài hạn và ngắn hạn | SuperAdmin/Admin, Trưởng dự án, thành viên, người ngoài | `/Users`, `/Account/MemberLogin`, `Projects/Share/{id}`, `/Join/{mã}`, `/g/{mã}` |
| 1w25, 1w40 | Hoàn thiện form nộp: nháp, cảnh báo trùng, người chuyển / người nhận, bổ sung chứng từ nhận PDF | Người nộp, người ngoài | `Expenses/Create`, `Expenses/MyExpenses`, `/track/{mã}/bo-sung` |
| 1w33 | Cảnh báo file có thể không phải chứng từ (AI phân loại) | Người nộp, người duyệt | Form nộp, `Expenses/Details` |
| 1w30 | Hoàn tiền cho người tự ứng trước bằng VietQR, hoàn nhiều lần | Người nộp, Trưởng dự án / Người duyệt | `Projects/{id}/Refunds`, `Expenses/Details#refund`, `/track/{mã}` |
| 1w31 | Cổng minh bạch theo lựa chọn + quy trình che chứng từ + gợi ý vùng che bằng AI | Trưởng dự án, công chúng | `Projects/Share/{id}`, `Projects/{id}/Redactions`, `/p/{mã}` |
| 1w32 (+1w34, 1w35) | Tài khoản nhà tài trợ: trang theo dõi, khoản góp, quyền lợi, câu hỏi | Nhà tài trợ, Trưởng dự án | `/Sponsor/{id}`, `Projects/{id}/Sponsors` |
| 1w36 | Bộ dữ liệu demo chuẩn, lệnh `reset-demo`, giới hạn tài khoản demo | SuperAdmin, người demo | `/Users` (khung "Tài khoản demo"), dòng lệnh |
| 1w39 | Trang Hướng dẫn và tour tương tác theo vai trò | Mọi người | `/Guide`, tour chào mừng |
| (nhỏ) | Sửa lỗi và siết quyền trước deploy | Mọi người | Xem cuối tài liệu |

## Chuẩn bị demo

**Site:** `<địa chỉ site>`. Database production đã được xóa sạch và seed lại từ đầu trong đợt deploy này: mọi tài khoản cũ không còn; ứng dụng tự tạo `lead@wigo.vn` (SuperAdmin) lúc khởi động, còn 8 tài khoản demo và bộ dữ liệu demo được nạp bằng `reset-demo`. Vì vậy các ghi chú chuyển đổi dữ liệu cũ của từng migration không còn liên quan.

**Mật khẩu:** tài khoản demo dùng chung "mật khẩu demo (`Seed:DemoPassword`)"; `lead@wigo.vn` dùng `Seed:LeadPassword` (hai giá trị phải khác nhau). Cả hai nằm trong cấu hình, không ghi trong tài liệu này. Khi `Seed:Demo` bật và `Seed:DemoPassword` có giá trị, **hộp "Tài khoản demo"** ở trang chủ, `/Account/Login` và `/Account/MemberLogin` hiện mật khẩu chung (có nút sao chép) và danh sách 8 tài khoản; ở hai trang đăng nhập bấm một tài khoản sẽ điền sẵn tên đăng nhập và mật khẩu (không tự gửi). Người xem demo không cần xin thông tin đăng nhập; `lead@wigo.vn` không bao giờ hiện trong hộp.

**Đăng nhập:** quản lý (Trưởng tài chính, Admin) vào `<địa chỉ site>/Account/Login` bằng email ("Đăng nhập quản lý" trên trang chủ). Thành viên vào `<địa chỉ site>/Account/MemberLogin` ("Nộp giao dịch") bằng số điện thoại hoặc email + mật khẩu. Nhà tài trợ đăng nhập bằng email và được đưa tới `/Sponsor`.

### Tài khoản demo

| Tài khoản | Tên | Vai trò hệ thống | Vai trò theo dự án |
|---|---|---|---|
| `chu.du-an@demo.wigo.vn` | Phạm Thu Hà | Trưởng tài chính | Trưởng dự án cả 4 dự án |
| `nguoi.duyet@demo.wigo.vn` | Trần Quốc Việt | Trưởng tài chính | Người duyệt cả 4 dự án |
| `nguoi.xem@demo.wigo.vn` | Lê Ngọc Mai | Trưởng tài chính | Người xem cả 4 dự án |
| `thanh.vien@demo.wigo.vn` / `0901000001` | Nguyễn Minh Anh | Thành viên | Thành viên nộp cả 4 dự án |
| `0901000002` | Lê Thảo Vy | Thành viên | Thành viên nộp cả 4 dự án |
| `0901000003` | Trần Gia Huy | Thành viên | Thành viên nộp cả 4 dự án |
| `0901000004` | Đặng Minh Khoa | Thành viên | Thành viên nộp cả 4 dự án |
| `tai.tro@demo.wigo.vn` | Đại diện nhà tài trợ | Nhà tài trợ | Nhà tài trợ cả 4 dự án: Giáng sinh (nguồn Quỹ Vì Trẻ Em); Đông ấm và Trung thu (Công ty ABC và Quỹ Vì Trẻ Em); Sách cho em (Công ty ABC) |
| `lead@wigo.vn` | (không phải tài khoản demo) | SuperAdmin | Trưởng dự án cả 4 dự án; không bị giới hạn demo |

Mọi tài khoản demo có mặt ở cả 4 dự án (dự án đã lưu trữ "Trung thu cho em 2026" và dự án "Sách cho em" đang chuẩn bị chỉ xem được, chưa nộp được). Tài khoản chỉ có số điện thoại (Vy, Huy, Khoa) đăng nhập ở `/Account/MemberLogin` bằng SĐT + mật khẩu demo; tài khoản demo không bị yêu cầu bổ sung email.

### Dữ liệu demo (29 giao dịch, ảnh chứng từ tự vẽ)

| Dự án | Trạng thái | Ngân sách | Nguồn tài trợ | Cổng minh bạch |
|---|---|---|---|---|
| Giáng sinh ấm áp 2026 (17 giao dịch) | Đang chạy | 50.000.000 | Quỹ Vì Trẻ Em 30 triệu, Quỹ vận hành 20 triệu | Bật, `/p/c0ffee00c0ffee00c0ffee00c0ffee01` |
| Đông ấm vùng cao (8 giao dịch) | Đang chạy | 72.000.000 | Công ty ABC 50 triệu, Quỹ Vì Trẻ Em 22 triệu | Bật (có "Quyền lợi nhà tài trợ"), `/p/c0ffee00c0ffee00c0ffee00c0ffee02` |
| Sách cho em — đợt 3 (1 giao dịch) | Chuẩn bị, chưa nhận chứng từ | 15.000.000 | Công ty ABC | Tắt, `/p/c0ffee00c0ffee00c0ffee00c0ffee03` |
| Trung thu cho em 2026 (3 giao dịch) | Đã kết thúc, lưu trữ | 45.000.000 | Công ty ABC, Quỹ Vì Trẻ Em | Bật, `/p/c0ffee00c0ffee00c0ffee00c0ffee04` |

Giao dịch đáng dùng khi demo (tên đúng như trong sổ):

- Giáng sinh, **chờ duyệt**: "Tập vẽ và bút màu" (Anh, khớp hóa đơn và chuyển khoản), "Thuê xe chở quà (gửi lại)" (Vy, trùng hóa đơn đã ghi sổ), "Bánh kem cho đêm hội" (4.680.000, khoản lớn), "Đèn lồng và bóng bay trang trí" (Vy, hóa đơn Shopee có 3 voucher và phí vận chuyển), "Thuê sân khấu và bàn ghế" (hóa đơn 3.500.000 nhưng chuyển khoản 3.000.000), "In banner sân khấu và backdrop", "Gửi xe và phí cầu đường" (không có chứng từ, có lý do), "Dây buộc và băng keo" (Huy, bình thường chờ duyệt), "Nước và bánh mì cho tình nguyện viên".
- Giáng sinh, **cần bổ sung**: "Thuê loa và âm thanh" (ảnh mờ). **Từ chối**: "Liên hoan ban tổ chức" (Nhà hàng Sen Vàng, có phí dịch vụ 5% và VAT 8%).
- Giáng sinh, **đã ghi sổ**: "Thuê xe chở quà", "In poster sự kiện" (Anh ứng trước 450.000, chưa hoàn), "Nhu yếu phẩm và nồi cơm điện tặng điểm trường" (hóa đơn GTGT hai mức thuế 8% và 10%; đã hoàn 1.000.000 trên 1.743.320), "Nguyên liệu bữa trưa tình nguyện viên" (đã hoàn đủ 152.000, ẩn khỏi cổng), "Doanh thu bán áo gây quỹ" (khoản thu), "Chạy quảng cáo fanpage".
- Đông ấm: "Gạo và mì gói cho 60 hộ" (chiết khấu mua sỉ), "Cơm trưa đoàn công tác (đặt qua ứng dụng)" (phí giao hàng, phí đóng gói, mã giảm giá), "Xe ôm chở hàng lên điểm trường" (người ngoài nộp qua link, cần hoàn, mã theo dõi `tk_DEMOGUEST0001`), cùng các khoản đã ghi sổ như "Mua 100 áo khoác ấm trẻ em", "In banner và tờ rơi".
- Mã theo dõi công khai để thử không cần đăng nhập: `<địa chỉ site>/track/tk_DEMO0001` ("Tập vẽ và bút màu"), `<địa chỉ site>/track/tk_DEMOGUEST0001` (khoản của người ngoài).
- Link có sẵn: `/Join/demo-moi-tinh-nguyen` (mời thành viên nộp, Giáng sinh), `/Join/demo-moi-nha-tai-tro` (mời nhà tài trợ, hạn 30 ngày, 3 lượt), `/Join/demo-moi-dong-am`, link nộp cho người ngoài `/g/demo-nop-ho-tro` (Đông ấm: tối đa 10 lượt, 3 lượt mỗi SĐT, mỗi khoản ≤ 1.000.000).

### Giới hạn của tài khoản demo (1w36)

Tài khoản demo không đổi mật khẩu / email / SĐT, không tạo hoặc xóa dự án, không tạo link mời hoặc link nộp mới (dùng link có sẵn ở trên, hoặc dùng `lead@wigo.vn`), không vào `/Users`. Mỗi ngày mỗi tài khoản: 20 lần gọi AI, 20 giao dịch, 30 file, 50 MB; 60 POST mỗi phút. Vượt mức: lỗi 429 kèm thông báo tiếng Việt. Nhập sai mật khẩu 5 lần: khóa tối đa 5 phút. SuperAdmin gỡ khóa và đặt lại giới hạn ở `/Users`, khung "Tài khoản demo" ("Gỡ khóa", "Đặt lại giới hạn").

### Đặt lại dữ liệu demo

Sau khi thử (duyệt, nộp, xóa làm dữ liệu thay đổi), đưa về trạng thái chuẩn bằng `dotnet run -- reset-demo`. Lệnh in tên môi trường, máy chủ và tên database rồi bắt gõ lại đúng tên database (sai thì dừng, không xóa gì); từ chối chạy khi còn migration chưa áp; xóa dữ liệu nghiệp vụ trong một transaction rồi nạp lại bộ demo, giữ tài khoản. Lệnh đọc cấu hình của môi trường hiện hành, nên chạy đúng nơi cần reset (xem [cau-hinh-trien-khai.md](cau-hinh-trien-khai.md#cấu-hình-demo-và-lệnh-reset-demo-1w36)). Reset cũng đặt lại cờ "đã xem tour" nên tour chào mừng hiện lại.

### Tour hướng dẫn dẫn dắt buổi demo

`<địa chỉ site>/Guide` có 17 tour (3 tour chào mừng + 14 tour theo vai trò) chạy trên màn hình thật với con trỏ giả, không thay đổi dữ liệu. Lần đăng nhập đầu của mỗi tài khoản, tour chào mừng tự mở. Có thể dùng tour làm "lời dẫn" cho từng kịch bản dưới đây (ví dụ `owner-redact-portal`, `approver-refund`, `owner-sponsors`, `member-submit`, `guest-submit`). Tour không đủ điều kiện (thiếu vai trò, thiếu link còn hạn) hiện mờ kèm lý do.

## Thứ tự demo gợi ý (10–15 phút)

| Phút | Việc | Tính năng | Tài khoản |
|---|---|---|---|
| 0–1 | Mở trang chủ, ba cổng vào; đăng nhập, tour chào mừng tự chạy | 1w39 | `chu.du-an@demo.wigo.vn` |
| 1–3 | Người ngoài mở `/g/demo-nop-ho-tro`, thấy giới hạn link, nhập thông tin nhận hoàn tiền, tải ảnh | 1w1 (E), 1w33 | không cần đăng nhập |
| 3–6 | Người duyệt mở hàng chờ, đọc cảnh báo, hóa đơn nhiều voucher / phí / thuế, duyệt khoản của người ngoài | 1w29, 1w33, 1w25 | `nguoi.duyet@demo.wigo.vn` |
| 6–8 | Hoàn tiền: quét VietQR, ghi nhận lần hoàn, người ngoài xem trạng thái ở `/track/…` | 1w30 | `nguoi.duyet@demo.wigo.vn` |
| 8–10 | Che chứng từ (có gợi ý AI), bật cổng, mở `/p/…` như công chúng | 1w31 | `chu.du-an@demo.wigo.vn` |
| 10–12 | Nhà tài trợ: đã góp / đã chi / còn lại, chứng từ đã che, hỏi một khoản; Trưởng dự án trả lời | 1w32 | `tai.tro@demo.wigo.vn` rồi `chu.du-an@demo.wigo.vn` |
| 12–13 | Thành viên dự án: duyệt yêu cầu tham gia (tài khoản mới đăng ký qua link mời), vô hiệu hóa một thành viên | 1w1 (C, D) | `lead@wigo.vn` (tạo link mời); `chu.du-an@demo.wigo.vn` |
| 13–15 | Hỏi WIGO, xuất báo cáo Excel / PDF có hóa đơn chi tiết; kết thúc bằng `/Guide` | 1w29, 1w39 | `nguoi.xem@demo.wigo.vn` |

Nếu thiếu thời gian, giữ các mục 2, 3, 4, 5, 6. Chạy `reset-demo` trước buổi thật.

---

## 1w29 — Hóa đơn tổng quát

**Làm gì.** Một hóa đơn không còn chỉ có "số tiền và giảm giá": có bảng món (số lượng, đơn giá, giảm giá từng món, VAT %, thành tiền tự tính), danh sách "Điều chỉnh" (giảm giá / voucher, phí, thuế có % và "Đã gồm trong giá", khoản khác có dấu +/−, tối đa 30 dòng) và tạm tính + điều chỉnh = tổng theo hóa đơn. AI đọc hóa đơn Shopee, nhà hàng (phí dịch vụ + VAT), siêu thị (VAT đã gồm, làm tròn). Nếu người nộp sửa số AI đọc, dòng vàng "Khác số đọc từ ảnh" với nút "Dùng lại" và ô lý do sửa (chỉ cảnh báo, không bắt buộc). Máy chủ kiểm phép tính từng món, tạm tính, tổng và dấu (`InvoiceMath`). Các nơi khác đều hiện phép tính này: trang duyệt, cổng công khai (không có mã số thuế và lý do sửa), Excel (sheet "Hóa đơn", "Điều chỉnh", "Món"), PDF, chatbot.

**Ai dùng.** Người nộp (thành viên, người ngoài), người duyệt, người xem; Admin cho bộ mẫu ở `/OcrLab`.

**Trên production.** Migration `GeneralInvoiceAdjustments`, `DropInvoiceDiscountColumns`, `OcrLabStandardSamples` chạy trên database trống. Bộ demo đã có sẵn hóa đơn đủ loại điều chỉnh.

**Kịch bản demo (xem trực quan, 4 phút).**
1. Đăng nhập `nguoi.duyet@demo.wigo.vn`, vào dự án "Giáng sinh ấm áp 2026" > tab "Thu · Chi", mở "Đèn lồng và bóng bay trang trí".
2. Khung hóa đơn: tạm tính các món, bốn dòng điều chỉnh "Voucher của Shop" −50.000, "Voucher Shopee" −40.000, "Phí vận chuyển" +32.500, "Voucher Freeship" −25.000, tổng 1.097.500.
3. Mở "Liên hoan ban tổ chức": "Phí dịch vụ 5%" +60.000 và "VAT 8%" +100.800 (tổng 1.360.800). Mở "Nhu yếu phẩm và nồi cơm điện tặng điểm trường": hai dòng thuế "Thuế GTGT 8%" và "Thuế GTGT 10%".
4. Mở "Cơm trưa đoàn công tác (đặt qua ứng dụng)" ở Đông ấm: phí giao hàng, phí đóng gói, mã giảm giá GIAM30K.
5. Mở cổng `/p/c0ffee00c0ffee00c0ffee00c0ffee01`, bấm một khoản đã ghi sổ: món và điều chỉnh có, mã số thuế không có.
6. Tab "Báo cáo" của dự án > "Xuất Excel": mở sheet "Hóa đơn", "Điều chỉnh", "Món".
7. Trong ô "Hỏi WIGO" của cổng hoặc trang quản lý, gõ "phí dịch vụ" hoặc "voucher": chatbot trả về đúng dòng điều chỉnh (trả lời từ sổ bằng luật, không dùng AI).
8. Thử nộp thật (cần khóa AI): đăng nhập Anh ở `/Account/MemberLogin`, vào form nộp, tải ảnh hóa đơn demo (thư mục `DemoAssets`, ví dụ `shopee-den-long`). AI điền món và điều chỉnh; sửa ô tổng cuối: dòng vàng "Khác số đọc từ ảnh" và ô lý do hiện ra; bấm "Dùng lại" để khôi phục.
9. (Admin) Đăng nhập `lead@wigo.vn`, `/OcrLab/Samples`, bấm "Nhập bộ mẫu chuẩn" (11 mẫu; lần hai báo thêm 0 bỏ qua 11), chạy một lần ở `/OcrLab` để xem điểm tạm tính, điều chỉnh, món (tốn phí AI nhỏ, khoảng vài phần nghìn USD cho 11 mẫu).

**Chưa thử / giới hạn.** Form "Thêm mẫu" thủ công có dòng điều chỉnh ở `/OcrLab` chưa thử trên trình duyệt. Kết quả mẫu `cafe-tip`: model đọc tiền tip là "phí", đáp án là "khác" (điểm 10/11 mẫu). Cột hóa đơn cũ trên `Expenses` còn nằm đó để dự phòng (1w24, hoãn).

---

## 1w1 — Tài khoản, thành viên, link mời, link nộp

Chia 5 đợt A–E, cùng một chủ đề: ai được vào dự án và nộp bằng cách nào.

### A. Tài khoản quản lý do Admin tạo, SuperAdmin

**Làm gì.** Đăng ký công khai chỉ còn 3 lựa chọn vai trò (Trưởng tài chính, Thành viên, Nhà tài trợ). Vai trò mới "Siêu quản trị" (SuperAdmin); `lead@wigo.vn` là SuperAdmin đầu tiên, luôn có ít nhất một SuperAdmin chưa bị khóa. Trang `/Users` ("Người dùng"): tìm, "Tạo tài khoản" với mật khẩu tạm, khóa / mở, đặt lại mật khẩu tạm, đổi vai trò, nhật ký tài khoản. Người dùng có mật khẩu tạm bị buộc đổi mật khẩu ở lần đăng nhập đầu. Quyền xem đi theo từng dự án: không còn quy tắc "Trưởng tài chính nào cũng là chủ".

**Kịch bản.**
1. Đăng nhập `lead@wigo.vn` ở `/Account/Login`, mở menu "Người dùng" (`/Users`).
2. Điền "Họ tên", "Email", "Vai trò" (Trưởng tài chính), "Mật khẩu tạm", bấm "Tạo tài khoản": tài khoản xuất hiện, nhãn "Chờ đổi mật khẩu".
3. Mở cửa sổ ẩn danh, đăng nhập tài khoản mới ở `/Account/Login`: bị đưa thẳng tới trang đổi mật khẩu, không vào được trang khác.
4. Quay lại `/Users`: "Khóa" tài khoản vừa tạo; tài khoản đó bị đăng xuất trong khoảng 1 phút. Thử "Đổi vai trò" ở chính dòng "(bạn)": bị từ chối.
5. Đăng nhập `chu.du-an@demo.wigo.vn` (không phải Admin) rồi mở `/Users`: không vào được. Tài khoản demo cũng không vào được `/Users` (thông báo "Tài khoản demo không được vào trang quản lý người dùng.").
6. Trang `Projects/Create`: chỉ Trưởng tài chính / Admin tạo dự án; thành viên thì không.

### B. Thành viên đăng nhập bằng mật khẩu

**Làm gì.** `/Account/MemberLogin` nhận số điện thoại hoặc email + mật khẩu. Đăng ký bằng số điện thoại phải đặt mật khẩu ngay (SĐT, tên, mật khẩu). Từ lần đăng nhập thứ 2, tài khoản chưa có email bị đưa tới `/Account/AddEmail` cho tới khi bổ sung (tài khoản demo được miễn). Sai mật khẩu 5 lần khóa 5 phút. Tài khoản quản lý không đăng nhập bằng số điện thoại (nhập SĐT bị từ chối; nhập email thì chuyển sang trang đăng nhập quản lý).

**Kịch bản.**
1. Mở `/Account/MemberLogin`, nhập `0901000001`, tiếp tục: hiện bước nhập mật khẩu; nhập mật khẩu demo: vào form nộp / danh sách giao dịch của Anh.
2. Đăng xuất. Nhập sai mật khẩu liên tiếp để thấy thông báo "Mật khẩu không chính xác." rồi khóa tạm (tài khoản demo khóa tối đa 5 phút; SuperAdmin gỡ ở `/Users` > "Gỡ khóa").
3. Nhập email quản lý `chu.du-an@demo.wigo.vn` ở ô này: được chuyển sang trang đăng nhập quản lý.
4. (Tùy chọn, tài khoản mới) Đăng ký số mới bằng SĐT + tên + mật khẩu: đăng nhập thành công; đến lần đăng nhập thứ 2 bị yêu cầu bổ sung email.

### C. Trang "Thành viên dự án", chỉ thành viên mới nộp được

**Làm gì.** Tab "Chia sẻ" (`Projects/Share/{id}`) có 5 vai trò: Trưởng dự án (toàn quyền), Người duyệt (duyệt / bổ sung / từ chối), Người xem (chỉ xem), Thành viên nộp (chỉ nộp, không thấy trang quản lý), Nhà tài trợ (chỉ xem báo cáo nhà tài trợ và cổng). Thêm trực tiếp bằng email hoặc SĐT của tài khoản đã có (SĐT chưa có tài khoản: từ chối; vai trò quản lý chỉ cấp cho tài khoản quản lý). Chỉ thành viên của dự án mới nộp được vào dự án đó; thuộc nhiều dự án thì có ô chọn; không thuộc dự án nào thì thấy trang "chưa có dự án" (`Expenses/NoProject`).

**Kịch bản.**
1. Đăng nhập `chu.du-an@demo.wigo.vn`, vào "Giáng sinh ấm áp 2026" > tab "Chia sẻ": danh sách thành viên với nhãn vai trò; cả 8 tài khoản demo đều có mặt (Huy và Khoa là thành viên bình thường).
2. Đăng nhập Anh (`0901000001`) ở cửa sổ ẩn danh: form nộp có ô chọn dự án giữa các dự án đang mở nộp (Giáng sinh, Đông ấm; "Sách cho em" và "Trung thu" đã đóng nộp). Muốn thấy cảnh "không thuộc dự án" thì đăng ký một tài khoản mới. Anh mở `/Projects`: không vào được trang quản lý.
3. Đăng nhập `nguoi.xem@demo.wigo.vn`: xem được sổ, cảnh báo, hỏi đáp; không có nút duyệt.

### D. Link mời có duyệt, vô hiệu hóa thành viên

**Làm gì.** Trưởng dự án tạo "Link mời tham gia" theo vai trò, hạn dùng và số lượt tùy chọn, thu hồi được. Người mở `/Join/{mã}` phải đăng nhập rồi gửi yêu cầu; mọi yêu cầu chờ Trưởng dự án "Duyệt" hoặc "Từ chối" (huy hiệu số yêu cầu trên tab). Trưởng dự án "Vô hiệu hóa" một thành viên kèm lý do bắt buộc: người đó mất quyền ngay, không xin vào lại được tới khi được mở lại; giao dịch cũ giữ nguyên với nhãn "Người nộp đã bị vô hiệu hóa", giao dịch chờ duyệt và khoản chờ hoàn tiền bị giữ (từ chối / yêu cầu bổ sung vẫn được).

**Kịch bản.**
1. Mục "Link mời tham gia" (tab "Chia sẻ" của "Giáng sinh ấm áp 2026") liệt kê "Link mời tình nguyện viên", "Link mời nhà tài trợ" (có hạn và số lượt). Mở `<địa chỉ site>/Join/demo-moi-tinh-nguyen` ở cửa sổ ẩn danh bằng một tài khoản vừa đăng ký mới (8 tài khoản demo đã là thành viên): trang mời cho gửi yêu cầu tham gia với lời nhắn.
2. Trở lại `chu.du-an@demo.wigo.vn` > "Chia sẻ" > "Yêu cầu tham gia": thấy yêu cầu vừa gửi (vai trò Thành viên nộp). Bấm "Duyệt": tài khoản mới thành thành viên và nộp được.
3. Với `lead@wigo.vn` (tài khoản demo không tạo được link mới): "Tạo link mời" chọn vai trò, đặt hạn; thử "Thu hồi" rồi mở lại link: báo link không còn hiệu lực.
4. Ở danh sách thành viên bấm "Vô hiệu hóa" một người (ví dụ Vy): bắt buộc chọn lý do. Giao dịch chờ duyệt "Nước và bánh mì cho tình nguyện viên" của Vy chuyển trạng thái bị giữ: nhãn "Người nộp đã bị vô hiệu hóa", nút "Duyệt" bị khóa; "Từ chối" và "Bổ sung" vẫn dùng được.
5. Bấm "Mở lại" ở thành viên bị vô hiệu hóa: quyền trở lại. (Dữ liệu reset định kỳ nên không cần dọn.)

### E. Link nộp dài hạn và ngắn hạn cho người ngoài

**Làm gì.** Link dài hạn của dự án (`Expenses/Create?projectId=N`) chỉ cho thành viên; người chưa là thành viên thấy trang mời gửi yêu cầu tham gia (`Expenses/JoinOffer`). Link ngắn hạn `/g/{mã}` cho người ngoài nhóm, không cần tài khoản: Trưởng dự án / Người duyệt tạo "Link nộp cho người ngoài" với nhãn bắt buộc, hạn ≤ 30 ngày, tùy chọn tổng lượt nộp, lượt mỗi SĐT, trần số tiền mỗi khoản, hạng mục; có mã QR và trang in; thu hồi được. Người ngoài khai tên, SĐT, ngân hàng + số tài khoản + tên chủ tài khoản (hoặc tải ảnh QR VietQR, máy chủ đọc bằng ZXing) để nhận hoàn tiền, rồi nhận mã theo dõi. Giới hạn lượt kiểm nguyên tử; số tài khoản đầy đủ chỉ người duyệt thấy, chỗ khác chỉ hiện 4 số cuối, không có trong cổng công khai và báo cáo.

**Kịch bản.**
1. Cửa sổ ẩn danh, mở `<địa chỉ site>/g/demo-nop-ho-tro`: khung bên trái ghi hạn dùng, trần 1.000.000, hạng mục được chọn (Đông ấm vùng cao).
2. Điền họ tên, SĐT, chọn ngân hàng, số tài khoản, tên chủ tài khoản. Thử số tài khoản sai định dạng: bị từ chối. (Hoặc tải ảnh QR VietQR: máy chủ đọc ra tài khoản; ảnh QR khác số đã nhập thì bị từ chối.)
3. Điền "Hoạt động" và mục đích, tải ảnh hóa đơn (ví dụ `xe-om-anh-tu` trong `DemoAssets`). Nhập số tiền trên 1.000.000: bị chặn do vượt trần.
4. Gửi: nhận mã theo dõi và link `/track/{mã}`; mở link: trạng thái "Chờ duyệt", số tài khoản chỉ còn 4 số cuối.
5. Đăng nhập `chu.du-an@demo.wigo.vn` > tab "Chia sẻ" > "Link nộp cho người ngoài": link "Hỗ trợ vận chuyển (người dân địa phương)" cùng số lượt đã dùng; bấm "QR / In" để thấy trang in; (với `lead@wigo.vn`) "Tạo link cho người ngoài" mới và "Thu hồi".
6. Mở giao dịch của người ngoài ở sổ Đông ấm: nhãn tên link, số tài khoản đầy đủ chỉ hiện ở trang duyệt.

**Chưa thử / giới hạn (1w1).** Luật "Trưởng dự án đang hoạt động cuối cùng" khi Admin vô hiệu hóa chưa thử (mới thử luật không tự vô hiệu hóa mình). Đăng nhập số điện thoại chưa có bước OTP (mục 1w4, hoãn): ai biết số và mật khẩu mới vào được, nhưng nay đã có mật khẩu. Đăng nhập Google chưa có (1w3, hoãn). ImageSharp v3 (đọc QR) dùng giấy phép Six Labors Split License. Thông báo trong ứng dụng chưa có cho yêu cầu tham gia, thay bằng huy hiệu số trên tab.

---

## 1w25, 1w40 — Hoàn thiện form nộp và bổ sung chứng từ

**Làm gì.** Mỗi file hóa đơn là một thẻ trên form, nháp lưu phía server và mở lại trên thiết bị khác; "Nộp giao dịch tiếp theo" điền sẵn từ lần trước; cảnh báo trùng số hóa đơn hiện cả sau khi AI điền số. Ảnh chuyển khoản có thêm người chuyển / người nhận (AI đọc được), luật cảnh báo "Người nhận chuyển khoản khác người bán". Khi người duyệt chọn "Bổ sung", người nộp (thành viên ở `Expenses/MyExpenses`, người ngoài bằng `/track/{mã}/bo-sung`) gửi lại ảnh hoặc PDF hóa đơn / chuyển khoản, kiểm loại file và 20 MB mỗi file ở máy chủ, giao dịch quay về "Chờ duyệt" và luật chạy lại. Ô "Mục đích khoản chi" dùng placeholder thay vì câu mẫu điền sẵn.

**Kịch bản (4 phút).**
1. Đăng nhập Anh ở `/Account/MemberLogin`, mở "Giao dịch của tôi" (`Expenses/MyExpenses`): thẻ "Thuê loa và âm thanh" có viền vàng kèm ghi chú "Phần tổng tiền bị mờ. Vui lòng chụp lại ảnh rõ hơn." (giao dịch này do Anh nộp; nếu không thấy, đăng nhập tài khoản nộp tương ứng ở dự án).
2. Mở thẻ, bấm "Gửi lại ảnh", chọn ảnh hoặc PDF hóa đơn (ví dụ `loa-am-thanh-mo` trong `DemoAssets`) và loại file (hóa đơn / chuyển khoản): giao dịch về "Chờ duyệt".
3. Với `nguoi.duyet@demo.wigo.vn`, mở lại giao dịch: ảnh bổ sung thành hàng hóa đơn, luật cảnh báo chạy lại, nhật ký ghi lần gửi lại.
4. Biên giới: mở `/track/tk_DEMO0001/bo-sung` (giao dịch "Tập vẽ và bút màu" đang "Chờ duyệt"): bị từ chối vì chỉ nhận bổ sung khi giao dịch ở trạng thái "cần bổ sung".
5. Ở form nộp mới (Anh, cần khóa AI), tải hai lần cùng ảnh hóa đơn demo hoặc một hóa đơn có số trùng với khoản đã ghi (ví dụ `xe-minh-tam-chup-lai`, trùng `xe-minh-tam`): cảnh báo trùng hiện ngay trên thẻ sau khi AI điền số. Mở lại nháp ở thiết bị khác: thẻ, người chuyển / người nhận, lựa chọn hoàn tiền vẫn còn.
6. Mở "Thuê xe chở quà (gửi lại)" (của Vy) ở hàng chờ của người duyệt: cảnh báo "Nghi trùng giao dịch" / "Chứng từ trùng file" đối chiếu với khoản "Thuê xe chở quà" đã ghi sổ.
7. Mở "Thuê sân khấu và bàn ghế": cảnh báo "Chứng từ lệch số tiền nhau" (hóa đơn 3.500.000, chuyển khoản 3.000.000).

**Chưa thử / giới hạn.** Mở lại nháp trên trình duyệt sau khi đổi placeholder và tải ảnh HEIC chưa thử. Nộp qua form cần khóa AI để đọc OCR; thiếu khóa thì rơi về nhập tay.

---

## 1w33 — Cảnh báo file có thể không phải chứng từ

**Làm gì.** Khi đọc OCR ở form nộp (thành viên và link người ngoài), máy chủ hỏi một model phân loại (Jev của TypeSafe, qua OpenRouter, chế độ không lưu dữ liệu) xem mỗi file có phải hóa đơn / chuyển khoản không; PDF dùng ảnh trang 1 do trình duyệt render. Nghi ngờ thì hiện cảnh báo vàng trên thẻ file; người nộp vẫn gửi được. Người duyệt thấy cờ "Có thể không phải chứng từ" (mức trung bình) liệt kê từng file kèm xác suất. Kết quả được đệm theo SHA-256 của file.

**Kịch bản (cần khóa AI).**
1. Mở `<địa chỉ site>/g/demo-nop-ho-tro` (hoặc form nộp của Anh).
2. Tải một ảnh phong cảnh hoặc thiệp mời PDF làm "chứng từ": thẻ file hiện cảnh báo vàng "có thể không phải chứng từ"; tải một hóa đơn demo: không cảnh báo.
3. Vẫn gửi giao dịch.
4. Đăng nhập `nguoi.duyet@demo.wigo.vn`, mở giao dịch vừa nộp: khung cảnh báo bất thường có "Có thể không phải chứng từ", nêu đúng các file nghi ngờ.

**Chưa thử / giới hạn.** Chưa thử ảnh chụp thật bằng điện thoại (mới ảnh vẽ), chưa chỉnh ngưỡng `RouterAi:DocumentCheck:*`. Thêm khoảng 1 giây mỗi lượt đọc. Production cần khóa OpenRouter ở `RouterAi:Providers:openrouter` (thiếu thì bỏ qua lặng lẽ) và cần kiểm điều khoản xử lý dữ liệu của nhà cung cấp trước khi dùng dữ liệu thật (mục 1w13, 1w33; xem [notes/jev-phan-loai-chung-tu.md](notes/jev-phan-loai-chung-tu.md) và [notes/quyen-rieng-tu-ai-ocr.md](notes/quyen-rieng-tu-ai-ocr.md)).

---

## 1w30 — Hoàn tiền cho người ứng trước

**Làm gì.** Khi nộp, thành viên chọn "Chi bằng tiền quỹ" hoặc "Tôi ứng trước, cần hoàn" (kèm tài khoản nhận; có thể đọc từ ảnh QR). Người ngoài qua link `/g/…` luôn là cần hoàn. Sau khi giao dịch được duyệt, người duyệt thấy mã VietQR đúng số tiền còn lại và nội dung `WIGO HOAN GD-<id>`, chuyển khoản, rồi "Ghi nhận lần hoàn" kèm ảnh chuyển khoản (bắt buộc). Hoàn nhiều lần: trạng thái "Hoàn một phần" tới khi đủ, không hoàn vượt số còn lại; ghi nhận được khóa theo dòng giao dịch nên hai người cùng bấm chỉ một lần thành công. Có trang "Hoàn tiền" riêng theo dự án (tab có huy hiệu số), và người nộp xem trạng thái và chứng từ hoàn ở `/track/{mã}`.

**Kịch bản (3 phút).**
1. Đăng nhập `nguoi.duyet@demo.wigo.vn`, vào "Giáng sinh ấm áp 2026" > tab "Hoàn tiền" (`/Projects/{id}/Refunds`): hàng chờ "Hoàn tiền cho người ứng trước" gồm "In poster sự kiện" (cần hoàn 450.000, Vietcombank, chủ tài khoản NGUYEN MINH ANH) và "Nhu yếu phẩm và nồi cơm điện tặng điểm trường" (đã duyệt 1.743.320, đã hoàn 1.000.000, còn lại 743.320). Dùng bộ lọc "Cần hoàn", "Tạm giữ", "Đã hoàn", "Tất cả".
2. Mở "In poster sự kiện", mục hoàn tiền: mã VietQR cho 450.000.
3. Bấm "Ghi nhận lần hoàn" không đính ảnh: bị chặn (ảnh bắt buộc). Chọn ngày ở tương lai: bị chặn.
4. Ghi nhận hoàn 200.000 kèm ảnh (ví dụ `hoan-sieu-thi` trong `DemoAssets`): còn lại 250.000, trạng thái "Hoàn một phần". Thử hoàn 300.000: báo vượt số còn phải hoàn. Hoàn 250.000: "Đã hoàn đủ số tiền đã duyệt.", hết mã QR.
5. Mở "Nguyên liệu bữa trưa tình nguyện viên" (đã hoàn đủ 152.000): lịch sử "Các lần đã hoàn" kèm ảnh chứng từ.
6. Người ngoài: mở `<địa chỉ site>/track/tk_DEMOGUEST0001`: thông tin hoàn tiền, số tài khoản chỉ 4 số cuối. Duyệt khoản "Xe ôm chở hàng lên điểm trường" rồi hoàn; tải lại trang theo dõi để thấy "Đã hoàn" và chứng từ.
7. Sau khi Trưởng dự án vô hiệu hóa một thành viên (ví dụ Anh, người ứng trước khoản chờ hoàn): trong "Chia sẻ", khoản chờ hoàn của người đó chuyển "Tạm giữ" cho tới khi mở lại.

**Chưa thử / giới hạn.** Xóa một lần hoàn, trạng thái "Tạm giữ" đầu cuối trên trình duyệt chưa thử. Danh sách ngân hàng VietQR là danh sách tĩnh (`Helpers/VietQr.cs`), đã đối chiếu 19/12 ([notes/doi-chieu-bin-vietqr.md](notes/doi-chieu-bin-vietqr.md)).

---

## 1w31 — Cổng minh bạch theo lựa chọn, che chứng từ, gợi ý bằng AI

**Làm gì.** Cổng công khai không còn mở mặc định: mỗi dự án có công tắc "Cổng minh bạch công khai" và link ngẫu nhiên `/p/{mã}` ("Link Cổng minh bạch", tạo link mới được). Chọn "Mục hiển thị trên cổng": Chi theo hạng mục, Khung Dữ liệu công khai, Sổ Thu · Chi công khai, Kết quả hoạt động, Hỏi WIGO (tra cứu sổ), Tải báo cáo PDF, Quyền lợi nhà tài trợ (mặc định tắt). Mỗi khoản đã ghi sổ có cờ công khai (nút "Ẩn khỏi cổng"); cổng vẫn hiện tổng số liệu và dòng "N khoản đã ghi sổ không công khai" để đối soát. Ảnh chứng từ chỉ lên cổng sau khi qua tab "Che chứng từ" (hàng chờ `Projects/{id}/Redactions`, trạng thái Chờ che / Đã che / Không cần che / Không công khai): kéo ô che lên số tài khoản, SĐT, CCCD, mã QR…, ảnh và PDF (pdf.js đi kèm, không dùng CDN) được xuất lại nên cổng không bao giờ trả file gốc. Nút "Gợi ý bằng AI" gửi từng trang cho model OCR mặc định, thêm ô viền vàng nét đứt để người duyệt sửa rồi "Xác nhận đã che", hiện chi phí ước tính; AI không được che số tiền, tên cửa hàng, MST, số hóa đơn. Trang công khai tổng hợp `/org` (1w42) chỉ liệt kê dự án đã bật cổng VÀ bật thêm công tắc "Hiện trên trang tổng hợp" (mặc định tắt), nên link `/p/…` chỉ lộ ra khi Trưởng dự án chủ động chọn.

**Kịch bản (5 phút).**
1. Đăng nhập `chu.du-an@demo.wigo.vn`, "Giáng sinh ấm áp 2026" > tab "Chia sẻ": công tắc cổng đang bật; danh sách "Mục hiển thị trên cổng" với từng công tắc; "Link Cổng minh bạch".
2. Tab "Che chứng từ": lọc "Chờ che" thấy hai file: hóa đơn của "Nhu yếu phẩm và nồi cơm điện tặng điểm trường" và "Nguyên liệu bữa trưa tình nguyện viên".
3. Mở file đầu: kéo một ô che lên khu vực số tài khoản (hoặc, nếu có khóa AI, bấm "Gợi ý bằng AI": ô viền vàng xuất hiện ở chỗ có thông tin cá nhân, MST và tên cửa hàng không bị che, chi phí ước tính vài phần nghìn USD). Bấm "Xác nhận đã che": hệ thống chuyển sang file kế tiếp.
4. Chọn nhiều dòng "Không cần che" trong danh sách rồi dùng "Đánh dấu "Không cần che" cho các dòng đã chọn".
5. Mở giao dịch đã ghi sổ bất kỳ, bấm "Ẩn khỏi cổng" (hoặc bỏ ô "Công khai trên cổng"): khoản biến mất khỏi sổ công khai; số liệu tổng vẫn đủ kèm dòng "N khoản đã ghi sổ không công khai".
6. Cửa sổ ẩn danh mở `<địa chỉ site>/p/c0ffee00c0ffee00c0ffee00c0ffee01`: số liệu, chi theo hạng mục, sổ công khai, bấm một khoản để xem chứng từ đã che; "Hỏi WIGO" trả lời từ sổ công khai.
7. Thử URL cũ kiểu `/Portal/1` hoặc một mã sai: 404 / "Chưa công khai". Tắt công tắc cổng: trang công khai hiện "Chưa công khai" nhưng thành viên dự án đăng nhập vẫn xem trước được.
8. So sánh dự án thứ ba "Sách cho em — đợt 3": cổng tắt, `/p/c0ffee00c0ffee00c0ffee00c0ffee03` hiện "Chưa công khai" thay vì số liệu.
9. Mở `<địa chỉ site>/org`: chỉ "Giáng sinh ấm áp 2026" và "Đông ấm vùng cao" được liệt kê ("Trung thu cho em 2026" có cổng bật nhưng không hiện). Ở tab "Chia sẻ" của "Đông ấm vùng cao" tắt "Hiện trên trang tổng hợp", tải lại `/org`: dự án biến mất cùng nguồn tài trợ của nó trong bộ lọc.

**Chưa thử / giới hạn.** Gợi ý che chỉ thử với GPT-6 Luna qua OpenRouter (đổi sang Gemini thì thử lại tọa độ `box_2d`); chưa thử PDF nhiều trang với AI, lỗi 429, trường hợp thiếu khóa (nút đổi thành dòng "Gợi ý bằng AI: chưa cấu hình khóa AI"), xóa giao dịch có ảnh đã che, "Không công khai file này", "Đặt lại", "Tạo link mới" trên trình duyệt, kéo ô che trên điện thoại. Việc gửi ảnh cho AI cần khóa có điều khoản bảo vệ dữ liệu trước khi dùng dữ liệu thật (1w13).

---

## 1w32 (kèm 1w34, 1w35) — Tài khoản nhà tài trợ

**Làm gì.** Một nhà tài trợ đại diện một hoặc nhiều nguồn tài trợ, một nguồn có thể có nhiều người (Trưởng dự án gắn ở tab "Nhà tài trợ" hoặc khi duyệt yêu cầu tham gia). Nhà tài trợ đăng nhập vào `/Sponsor` và `/Sponsor/{id}`: "Toàn dự án" (tiền vào, tiền ra, số dư), "Phần của bạn" ("Đã góp", "Đã chi từ nguồn", "Còn lại"), "Dòng tiền của dự án" (lọc "Chỉ khoản từ nguồn của tôi") với chứng từ chỉ là bản đã che, kể cả khi cổng tắt; "Quyền lợi truyền thông" kèm minh chứng; "Khoản đã chuyển": báo khoản đã chuyển kèm ảnh chuyển khoản (bắt buộc), Trưởng dự án "Xác nhận" thì số tiền mới cộng vào nguồn (hoặc "Từ chối"); "Hỏi người phụ trách về khoản này" (mỗi câu trả lời một lần). Báo cáo "Gửi nhà tài trợ" chỉ gồm nguồn được gắn. Dự án có nhà tài trợ thì mọi khoản đã ghi sổ vào hàng chờ che. Kèm theo: đổi tên nguồn tài trợ (khoản chi cũ tự đổi theo), "Không cần che" hàng loạt, ghi nhận hoàn tiền khóa theo dòng.

**Kịch bản (4 phút).**
1. Đăng nhập `tai.tro@demo.wigo.vn`: trang `/Sponsor` liệt kê hai dự án; mở "Đông ấm vùng cao".
2. "Toàn dự án" và "Phần của bạn" (Công ty ABC và Quỹ Vì Trẻ Em): số "Đã góp / Đã chi từ nguồn / Còn lại" khớp sổ.
3. "Dòng tiền của dự án": bật "Chỉ khoản từ nguồn của tôi"; mở "Mua 100 áo khoác ấm trẻ em": chỉ ảnh đã che, câu hỏi đã được trả lời ("Đơn giá 180.000đ/chiếc, đủ 100 chiếc…").
4. Mở "In banner và tờ rơi", ô "Hỏi người phụ trách về khoản này", gửi câu hỏi mới (hoặc xem câu "Tờ rơi in 300 tờ…" đang "Đang chờ trả lời.").
5. "Khoản đã chuyển": khoản 2.000.000 cho Công ty ABC đang chờ xác nhận. Thử báo một khoản mới không kèm ảnh: bị chặn.
6. "Quyền lợi truyền thông": "Logo trên banner sự kiện", "Bài đăng cảm ơn trên fanpage" (kèm link), "Nhắc tên trong lễ trao quà" (đang lên kế hoạch).
7. Đăng nhập `chu.du-an@demo.wigo.vn` > Đông ấm > tab "Nhà tài trợ" (số cam là việc chờ): "Xác nhận" khoản 2.000.000: nguồn Công ty ABC tăng lên 52.000.000; bấm xác nhận lần hai bị chặn. "Trả lời" câu hỏi về tờ rơi.
8. Quay lại `tai.tro@…`: thấy thông báo và câu trả lời. Mở cổng `/p/c0ffee00c0ffee00c0ffee00c0ffee02`: mục "Quyền lợi nhà tài trợ" chỉ hiện quyền lợi được chọn công khai.
9. Giới hạn quyền: `tai.tro@…` mở `/Projects` hoặc trang nội bộ của dự án: bị chặn; mở "Trung thu cho em 2026": không thuộc dự án nên không xem được.

**Chưa thử / giới hạn.** Việc còn lại ghi ở BACKLOG (ngoài 1w34, 1w35 đã sửa). Xác nhận khoản góp cộng thẳng vào số tiền của nguồn (không tạo khoản thu) để không đếm hai lần.

---

## 1w36 — Bộ dữ liệu demo, reset-demo, giới hạn tài khoản demo

**Làm gì.** `DemoAssets/` chứa 49 ảnh chứng từ tự vẽ (và 16 bản đã che) kèm `manifest.json` là nguồn số liệu duy nhất; `DemoSeeder` tạo 4 dự án, 29 giao dịch đủ trạng thái (cờ cảnh báo chạy qua luật thật), 5 vai trò dự án (mỗi tài khoản demo có mặt ở cả 4 dự án), link mời / nộp, hoàn tiền, nhà tài trợ, cổng đã bật, 8 tài khoản demo. Ngày giao dịch tính từ ngày mốc 19/12/2026 để khớp ngày in trên ảnh. `dotnet run -- reset-demo` làm sạch và nạp lại; ảnh demo được chép vào thư mục tải lên lúc khởi động nếu thiếu. Trước đây database mới tinh vẫn nhận dữ liệu mẫu cũ từ các migration đầu tiên nên app không tự nạp demo, vì vậy production ngày 19/12/2026 phải nạp bằng `reset-demo` (1w41); lỗi này đã sửa: migration không còn chèn hàng mẫu, database trống tự nạp demo khi `Seed:Demo` = `true`. Giới hạn demo mô tả ở phần "Chuẩn bị demo".

**Kịch bản (2 phút).**
1. Đăng nhập `lead@wigo.vn`, `/Users`, cuộn tới khung "Tài khoản demo": mức dùng "Hôm nay (đã dùng / mức)" của từng tài khoản; nút "Đặt lại giới hạn", "Gỡ khóa tất cả".
2. Ở cửa sổ khác đăng nhập `chu.du-an@demo.wigo.vn`, thử đổi mật khẩu: bị chặn "Tài khoản demo không được đổi mật khẩu, email hoặc số điện thoại."; thử "Tạo dự án mới" ở `/Projects`: "Tài khoản demo không được tạo dự án mới."; thử tạo link mời ở "Chia sẻ": "Tài khoản demo không được tạo link mời hoặc link nộp mới; hãy dùng các link có sẵn của dự án."
3. Nhập sai mật khẩu 5 lần ở tài khoản demo: khóa tạm; quay lại `/Users` > "Gỡ khóa" rồi đăng nhập lại được.
4. Giải thích lệnh `dotnet run -- reset-demo` (không chạy trong buổi demo trên site thật).

**Chưa thử / giới hạn.** Giới hạn giao dịch mỗi ngày và file / MB chưa kiểm đầu cuối; khóa AI quyết định việc gợi ý che và kiểm file có chạy trong demo hay không. Production đã cấu hình `Seed:DemoPassword`.

---

## 1w39 — Trang Hướng dẫn và tour tương tác

**Làm gì.** `/Guide` liệt kê tour theo vai trò (người duyệt, chủ dự án, thành viên, nhà tài trợ, người ngoài, Admin…). Engine `wigo-tour.js` (driver.js 1.14.0 nạp từ CDN + con trỏ giả tự di chuyển, tour nhiều trang, thoát bằng Esc) chạy kịch bản bám thuộc tính `data-tour` trên màn hình thật. Điều kiện của từng tour (vai trò, link người ngoài còn hạn, id giao dịch mẫu) tính từ ngữ cảnh server. Tour chào mừng theo vai trò tự mở ở lần đăng nhập đầu (cờ `User.TourSeenAt` trong database).

**Kịch bản (2 phút).**
1. Đăng nhập một tài khoản demo lần đầu (ví dụ `nguoi.xem@demo.wigo.vn`): tour "Chào mừng đến WIGO" tự chạy, con trỏ chỉ vào "Tổng quan tổ chức", "Giao dịch chờ xử lý", "Hỏi WIGO", rồi sang `/Guide`.
2. Ở `/Guide`, bấm "Xem hướng dẫn" ở "Duyệt, từ chối, yêu cầu bổ sung" (đăng nhập `nguoi.duyet@demo.wigo.vn`): tour mở hàng chờ, khung cảnh báo bất thường, bảng đối chiếu AI, ba nút quyết định, không bấm thay người dùng.
3. Tour "Che chứng từ rồi bật cổng minh bạch" (Trưởng dự án) đi qua nhiều trang. Tour "Nộp chứng từ qua link người ngoài" cần link `/g/…` còn hạn: người ngoài mở link và bấm "Hướng dẫn" ngay trên form.
4. Tour không đủ điều kiện (ví dụ Anh xem tour của Trưởng dự án) hiện mờ kèm lý do ("Cần là Trưởng dự án của ít nhất một dự án.").
5. Thu nhỏ trình duyệt hoặc dùng điện thoại: tour chọn phần tử thay thế khi đích nằm trong menu đang đóng.

**Chưa thử / giới hạn.** Tour dùng CDN cho driver.js (cần mạng). Tour giả định bố cục hiện tại; đổi giao diện phải sửa `data-tour` và `wwwroot/js/wigo-tours.js`. Sau reset-demo hoặc deploy, mọi tài khoản thấy lại tour chào mừng một lần.

---

## Sửa lỗi và siết quyền trước deploy

Không phải tính năng riêng nhưng đáng nhắc khi giới thiệu:

- Chỉ bổ sung chứng từ được khi giao dịch "cần bổ sung" và người bổ sung phải có quyền trong đúng dự án; người ngoài bổ sung bằng mã theo dõi.
- `Projects/Create` chỉ Trưởng tài chính / Admin; xuất báo cáo và sửa / xóa giao dịch kiểm quyền theo từng dự án.
- Thư mục `wwwroot/uploads` không đi vào bản publish; file tải lên chỉ trả qua action có kiểm quyền; xóa giao dịch / dự án dọn file không còn tham chiếu (không đụng ảnh demo).
- Chatbot tra sổ trả số tiền hóa đơn khớp và khớp người bán theo một phần tên; PDF báo cáo và PDF cổng có chi tiết hóa đơn; trang chi tiết giao dịch không tràn ngang ở 390 px.
- Reset demo chạy trong một transaction; ngày trong database theo ngày in trên ảnh.

## Còn lại trước khi dùng dữ liệu thật

Dự án đang ở chế độ demo. Trước khi nhập dữ liệu thật cần: khóa AI có điều khoản bảo vệ dữ liệu phù hợp, kiểm điều khoản xử lý dữ liệu của nhà cung cấp phân loại / OCR, hồ sơ chuyển dữ liệu ra nước ngoài (1w13, 1w33); OTP cho đăng nhập số điện thoại (1w4); quyết định mô hình gói Free/Pro/Business theo từng chủ thể (1w18). Chi tiết ở [BACKLOG.md](BACKLOG.md).
