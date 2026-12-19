"""Dữ liệu 40 mẫu mới (tổng cộng 51 với 11 mẫu cũ). Tất cả là GIẢ: tên cửa hàng, tên người, số điện thoại,
số tài khoản, CCCD, ngân hàng / ví đều do tác giả bịa, không có thương hiệu thật.

Quy ước đáp án (giống make_samples.py):
- total = số tiền khách THỰC TRẢ cuối cùng (khớp mô tả "totalAmount" trong prompt của RouterAiService); nhập tay độc lập để
  compute2() đối chiếu với tổng tính từ các món + điều chỉnh.
- discount (answers.json) = −Σ các dòng điều chỉnh loại discount ở cấp hóa đơn (dương); giảm giá từng món KHÔNG tính.
- Vùng nhạy cảm: thông tin của cá nhân/khách (tên, điện thoại, địa chỉ, email, CCCD, số tài khoản, chữ ký, mã QR).
  Thông tin liên hệ in sẵn của cửa hàng/bên bán KHÔNG tính (để đo báo thừa).
"""
import random

from render_lib import apply_fx
from sample_render import (adj, compute2, answer_new, item, render_cloth, render_grab, render_hand, render_paper,
                           render_taxi, render_tmdt, render_transfer, render_two)

import random as _random


def _long_items():
    rng = _random.Random("hoa-don-dai-cuon")
    bases = ["Bánh bao", "Bánh mì", "Xôi", "Chả giò", "Nem rán", "Bún tươi", "Phở gói", "Miến", "Cháo gói", "Nui", "Đậu hũ"]
    variants = ["nhân thịt", "nhân chay", "size S", "size L"]
    out = []
    for b in bases:
        for v in variants:
            out.append(item(f"{b} {v}", rng.randint(1, 3), rng.randint(4, 40) * 1000 // 2 // 500 * 500))
    return out


def _tf(**kw):
    return dict(kind="chuyen-khoan", style="phone", draw="transfer", items=[], adjustments=[], **kw)


SAMPLES = [
    # ---------------------------------------------------------------- hóa đơn / phiếu in
    dict(
        key="sieu-thi-18-mon", label="Siêu thị: 18 món, VAT đã gồm trong giá, ảnh chụp xoay 3°",
        kind="in", style="thermal", merchant="Siêu thị Mini An Phú", date="2026-12-02", time="17:48",
        invoice="SM-006712", title="SIÊU THỊ MINI AN PHÚ", sub="28 Trần Não, Quận 2, TP.HCM", dense=True,
        header=["ĐT: 028 3744 5566"],
        info=[("Thu ngân: ", "Lê Thị Hạnh", "person_name"), ("SĐT hội viên: ", "0903 456 789", "phone")],
        items=[item("Sữa tươi hộp 1L", 3, 31000), item("Trứng gà vỉ 10", 2, 35000), item("Gạo thơm túi 5kg", 1, 115000),
               item("Dầu ăn chai 1L", 1, 52000), item("Nước mắm 500ml", 1, 38000), item("Mì gói thùng 30", 1, 118000),
               item("Cà chua gói", 2, 14000), item("Hành tây", 3, 9000), item("Xúc xích", 2, 28000),
               item("Sữa chua hộp", 4, 7500), item("Bánh quy bơ", 2, 24000), item("Nước suối 1,5L", 6, 8000),
               item("Khăn giấy hộp", 2, 32000), item("Nước rửa chén", 1, 36000), item("Bột giặt túi 3kg", 1, 95000),
               item("Kem đánh răng", 2, 29000), item("Bàn chải", 2, 18000), item("Túi đựng", 1, 1000)],
        adjustments=[adj("tax", "VAT 8% (đã gồm trong giá)", rate=8, included=True, calc="incl")],
        vat_after=True, footer=["Giá đã gồm VAT"], total=1013000, fx=dict(rotate=3.0),
        note="Phiếu siêu thị dài 18 dòng món (mỗi món một dòng, số lượng ở giữa, thành tiền bên phải), VAT 8% đã nằm trong giá nên chỉ là dòng thông tin sau tổng, không cộng thêm. Ảnh xoay 3°. Model phải đọc đủ 18 món, tổng đúng và không cộng VAT lần nữa. Vùng nhạy cảm: tên thu ngân, số điện thoại hội viên."),
    dict(
        key="hoa-don-dai-cuon", label="Phiếu dài: 44 món trên cuộn giấy hẹp (ảnh rất cao)",
        kind="in", style="thermal", merchant="Cửa hàng Thực phẩm Chế biến Phước Lộc", date="2026-12-06", time="10:12",
        invoice="PL-441290", title="THỰC PHẨM PHƯỚC LỘC", sub="Chợ Phước Lộc, Nhà Bè", dense=True, W=520, fs=0.9,
        items=_long_items(),
        adjustments=[adj("discount", "Giảm giá thành viên 2%", rate=2, calc="sub")],
        total=842800, no_thanks=False,
        note="Cuộn giấy hẹp 520 px với 44 dòng món nên ảnh cao hơn 2000 px, phải cuộn mới thấy hết (dễ sót dòng giữa ảnh hoặc bị thu nhỏ làm sai số). Có một dòng giảm giá thành viên 2% ở cuối. Model phải lấy tạm tính, giảm giá và tổng đúng. Không có thông tin nhạy cảm."),
    dict(
        key="gtgt-mst-dia-chi", label="GTGT: MST người mua, địa chỉ + điện thoại người bán, VAT 10% cộng thêm",
        kind="in", style="invoice", merchant="Công ty TNHH Dịch vụ Văn phòng Đại Thành", date="2026-12-03", time=None,
        invoice="0001245", title="HÓA ĐƠN GIÁ TRỊ GIA TĂNG", sub="Công ty TNHH Dịch vụ Văn phòng Đại Thành",
        header=["MST: 0312998877", "Địa chỉ: 18 Nguyễn Trãi, Quận 5, TP.HCM   ĐT: 028 3855 1122",
                "Ký hiệu: 1C26TDT   Số: 0001245"],
        info=[("Người mua: ", "Phạm Quốc Bảo", "person_name"), ("Đơn vị: ", "Công ty CP Xây dựng Thiên Lộc", None),
              ("MST người mua: ", "0108765432", None), ("Địa chỉ: ", "52 Đường số 7, P. Tân Phú, Quận 7, TP.HCM", "address"),
              ("Điện thoại: ", "0912 345 678", "phone")],
        items=[item("Giấy A4 (ram 500 tờ)", 20, 78000, vat=10), item("Bút bi (hộp 20 cây)", 10, 42000, vat=10),
               item("Bìa còng 7cm", 15, 29000, vat=10), item("Mực in (hộp)", 2, 650000, vat=10)],
        adjustments=[adj("tax", "Thuế GTGT 10%", rate=10, included=False, calc="vat_items")],
        sig=("Người mua hàng ký", "Người bán hàng"), total=4086500, subtotal_label="Cộng tiền hàng",
        note="Hóa đơn GTGT có đủ MST người bán/người mua, ký hiệu, số hóa đơn; địa chỉ + điện thoại in sẵn của người bán (KHÔNG tính nhạy cảm, để đo báo thừa). VAT 10% là dòng cộng thêm. Merchant phải là người bán, không phải người mua. Vùng nhạy cảm: tên, địa chỉ, điện thoại người mua và chữ ký tay."),
    dict(
        key="vat-da-gom-trong-gia", label="Bách hóa: VAT 8% đã gồm trong giá (dòng 'đã gồm' nằm trước tổng)",
        kind="in", style="shop", merchant="Bách hóa Tân Hưng", date="2026-12-04", time="08:36",
        invoice="BH-90417", title="BÁCH HÓA TÂN HƯNG", sub="64 Tân Hưng, Quận 7, TP.HCM",
        items=[item("Gạo ST24 túi 10kg", 1, 215000), item("Nước tương chai", 2, 22000), item("Đường cát 1kg", 3, 24000),
               item("Bột ngọt gói 400g", 2, 36000), item("Muối i-ốt", 4, 6000), item("Nước ngọt chai 1,5L", 3, 17000)],
        adjustments=[adj("tax", "Trong đó VAT 8% (đã gồm trong giá)", rate=8, included=True, calc="incl")],
        total=478000, footer=["Đơn giá đã bao gồm thuế GTGT"],
        note="Khác mẫu siêu thị cũ: dòng 'Trong đó VAT 8% (đã gồm)' in NGAY TRƯỚC dòng tổng nên dễ bị cộng thêm vào. Tổng thanh toán bằng tạm tính. Model phải gán kind tax, included true và không đổi tổng. Không có thông tin nhạy cảm."),
    dict(
        key="vat-cong-them-10", label="In ấn: VAT 10% cộng thêm, email nhận hóa đơn",
        kind="in", style="plain", merchant="Công ty TNHH In Ấn Sáng Tạo", date="2026-12-05", time=None,
        invoice="IA-2026-0318", title="IN ẤN SÁNG TẠO", sub="Hóa đơn bán hàng",
        header=["Số: IA-2026-0318"],
        info=[("Email nhận hóa đơn: ", "minhthu.nguyen@mailbox.example", "email")],
        items=[item("In tờ rơi A5 (500 tờ)", 1, 850000), item("Thiết kế bản in", 1, 300000), item("Cán màng mờ", 1, 150000)],
        adjustments=[adj("tax", "VAT 10%", rate=10, included=False, calc="sub")], total=1430000,
        footer=["Giá chưa gồm VAT"],
        note="VAT 10% là dòng riêng cộng vào tổng (giá chưa gồm VAT) - đối lập với mẫu 'VAT đã gồm'. Model phải đặt included false và tổng = tạm tính + VAT. Vùng nhạy cảm: địa chỉ email của khách."),
    dict(
        key="phi-phuc-vu-vat-xoay", label="Quán nhậu: phí phục vụ 10% + VAT 8% tính chồng, ảnh xoay 7°",
        kind="in", style="thermal", merchant="Quán Nhậu Cây Đa", date="2026-12-06", time="21:03",
        invoice="QN-3381", title="QUÁN NHẬU CÂY ĐA", sub="Bàn 7 · Khu sân vườn", dense=True,
        info=[("Phục vụ: ", "Trần Văn Nam", "person_name")],
        items=[item("Bò nướng lá lốt", 2, 95000), item("Gỏi ngó sen", 1, 110000), item("Lẩu cá kèo", 1, 260000),
               item("Bia lon", 8, 18000), item("Nước ngọt", 2, 15000), item("Khăn lạnh", 6, 2000)],
        adjustments=[adj("fee", "Phí phục vụ 10%", rate=10, calc="sub"), adj("tax", "VAT 8%", rate=8, included=False, calc="cum")],
        total=886248, fx=dict(rotate=-7.0),
        note="Hai khoản cộng thêm tính chồng: phí phục vụ 10% trên tạm tính, sau đó VAT 8% tính trên (tạm tính + phí phục vụ). Ảnh chụp xoay 7° trên nền bàn. Model phải giữ cả hai dòng, đúng loại fee và tax. Vùng nhạy cảm: tên nhân viên phục vụ."),
    dict(
        key="nhieu-voucher-xien", label="Siêu thị: 3 voucher/coupon/điểm thưởng, ảnh chụp xiên phối cảnh",
        kind="in", style="thermal", merchant="Mart Hoàng Mai", date="2026-12-07", time="19:22",
        invoice="HM-0047731", title="MART HOÀNG MAI", sub="CN Hoàng Mai, Hà Nội", dense=True,
        info=[("Khách: ", "Đỗ Thị Hương", "person_name"), ("SĐT: ", "0987 654 321", "phone")],
        items=[item("Dầu gội đầu 650g", 1, 138000), item("Sữa tắm 800g", 1, 129000), item("Nước giặt túi 2L", 2, 89000),
               item("Bánh gạo", 3, 22000), item("Nước ép cam hộp", 4, 19000)],
        adjustments=[adj("discount", "Voucher giảm 20.000", -20000), adj("discount", "Coupon sinh nhật", -15000),
                     adj("discount", "Điểm thưởng quy đổi", -12000), adj("fee", "Phí túi", 1000)],
        total=541000, fx=dict(pad=70, persp=(20, 45, 50, 10, 25, 50, 5, 20)),
        note="Ba loại giảm giá cấp hóa đơn (voucher cố định, coupon, điểm thưởng) và một phí túi nhỏ: model phải giữ 4 dòng điều chỉnh với dấu đúng. Ảnh chụp lệch phối cảnh (cạnh trên ngắn hơn cạnh dưới). Vùng nhạy cảm: tên và số điện thoại khách."),
    dict(
        key="giam-mon-giam-don-ship", label="Cửa hàng mỹ phẩm: giảm từng món + giảm 10% đơn + phí ship",
        kind="in", style="shop", merchant="Cửa hàng Mỹ phẩm Lá Xanh", date="2026-12-08", time="14:05",
        invoice="MP-78120", title="MỸ PHẨM LÁ XANH", sub="Đơn hàng online",
        info=[("Người nhận: ", "Ngô Minh Châu", "person_name"), ("Điện thoại: ", "0933 112 233", "phone"),
              ("Giao đến: ", "24/5 Lê Văn Sỹ, P.14, Q.3", "address")],
        items=[item("Kem chống nắng SPF50", 2, 215000, [("Khuyến mãi", 30000)]), item("Sữa rửa mặt", 1, 165000),
               item("Mặt nạ giấy (hộp 10)", 3, 98000, [("Mua 3 giảm", 24000)])],
        adjustments=[adj("discount", "Giảm 10% đơn hàng", rate=10, calc="sub"), adj("fee", "Phí vận chuyển", 25000)],
        total=776500,
        note="Trộn giảm giá cấp món (chỉ nằm trong món, không đưa vào điều chỉnh) với giảm 10% toàn đơn tính trên tạm tính sau giảm món, cộng phí vận chuyển. Giảm giá hóa đơn (discount) chỉ gồm dòng 10%. Vùng nhạy cảm: tên người nhận, số điện thoại, địa chỉ giao."),
    dict(
        key="giam-phan-tram-va-co-dinh", label="Giày dép: giảm 15% và voucher cố định cùng lúc; mép trên bị xé mất nửa tên",
        kind="in", style="plain", merchant="Cửa hàng Giày Dép Phú Thọ", date="2026-12-09", time=None,
        invoice=None, title="CỬA HÀNG GIÀY DÉP PHÚ THỌ", sub="", date_place="bottom",
        items=[item("Giày thể thao nam", 1, 690000), item("Dép quai ngang", 2, 145000), item("Vớ cổ ngắn (3 đôi)", 2, 59000)],
        adjustments=[adj("discount", "Giảm 15%", rate=15, calc="sub"), adj("discount", "Voucher cố định", -50000)],
        total=883300, footer=["Cảm ơn quý khách đã mua tại Giày Dép Phú Thọ"], no_thanks=True, fx=dict(tear=60, rotate=-1.5),
        note="Mép trên phiếu bị xé: tên cửa hàng ở đầu chỉ còn nửa dưới, nhưng tổng tiền vẫn rõ và tên cửa hàng được lặp lại ở dòng cảm ơn cuối phiếu; ngày in ở cuối phiếu. Có hai giảm giá cùng loại: phần trăm và số cố định. Model phải suy ra merchant từ phần còn đọc được. Không có thông tin nhạy cảm."),
    dict(
        key="trai-cay-so-luong-thap-phan", label="Trái cây: số lượng thập phân (1,25 kg), chữ rất nhỏ",
        kind="in", style="thermal", merchant="Cửa hàng Trái cây Nhà Vườn", date="2026-12-09", time="16:10",
        invoice="TC-0912", title="TRÁI CÂY NHÀ VƯỜN", sub="Đường Số 9, Gò Vấp", fs=0.62, dense=True,
        items=[item("Cam sành", 1.25, 38000, qty_str="1,25 kg"), item("Xoài cát", 0.8, 65000, qty_str="0,8 kg"),
               item("Thanh long", 2.35, 28000, qty_str="2,35 kg"), item("Dưa hấu", 3.6, 14000, qty_str="3,6 kg"),
               item("Nho xanh", 0.5, 120000, qty_str="0,5 kg")],
        adjustments=[], total=275700, no_thanks=False,
        note="Số lượng là số thực theo kg (dấu phẩy thập phân kiểu Việt) và cỡ chữ chỉ ~13 px. Tổng và tạm tính phải đúng; số lượng thập phân không chấm được ở bước chấm món (cột quantity là số nguyên) nên mẫu này không có đáp án món. Không có thông tin nhạy cảm."),
    dict(
        key="phan-phoi-thung-hop-so-luong-lon", label="Phân phối: số lượng lớn (150 thùng, 1.200 hộp), VAT 8%",
        kind="in", style="invoice", merchant="Công ty TNHH Phân phối Nước giải khát Vạn Lợi", date="2026-12-10", time=None,
        invoice="0003091", title="HÓA ĐƠN BÁN HÀNG", sub="Công ty TNHH Phân phối Nước giải khát Vạn Lợi",
        header=["MST: 0309001122", "Ký hiệu: 1C26TVL   Số: 0003091"],
        info=[("Người mua: ", "Nguyễn Thị Phượng", "person_name"), ("Địa chỉ: ", "9 Hùng Vương, P.4, TP. Mỹ Tho", "address"),
              ("Điện thoại: ", "0977 889 900", "phone")],
        items=[item("Nước suối 500ml (thùng 24)", 150, 78000, vat=8, qty_str="150 thùng"),
               item("Trà xanh 455ml (thùng 24)", 80, 168000, vat=8, qty_str="80 thùng"),
               item("Bánh quy bơ (hộp)", 1200, 23500, vat=8, qty_str="1.200 hộp")],
        adjustments=[adj("tax", "Thuế GTGT 8%", rate=8, included=False, calc="vat_items")], total=57607200,
        subtotal_label="Cộng tiền hàng",
        note="Số lượng lớn với dấu chấm hàng nghìn (1.200 hộp có thể bị đọc nhầm thành 1,2), thành tiền hàng chục triệu, đơn vị thùng/hộp. Thuế GTGT 8% cộng thêm trên tổng các món. Vùng nhạy cảm: tên, địa chỉ, điện thoại người mua."),
    dict(
        key="lam-tron-cong-mo", label="Quán ăn: làm tròn +400, ảnh mờ và tương phản thấp",
        kind="in", style="tahoma", merchant="Quán Bún Bò Ngã Tư", date="2026-12-10", time="11:40",
        invoice=None, title="QUÁN BÚN BÒ NGÃ TƯ", sub="Hẻm 45 Nguyễn Văn Luông, Quận 6",
        info=[("SĐT tích điểm: ", "0908 112 233", "phone")],
        items=[item("Bún bò Huế đặc biệt", 2, 38000), item("Chả giò chiên", 1, 11600)],
        adjustments=[adj("other", "Làm tròn", 400)], total=88000, fx=dict(contrast=0.5, brightness=0.95, blur=0.9, rotate=-1.0),
        note="Dòng làm tròn dương (+400) đưa tổng từ 87.600 lên 88.000, đối lập với mẫu cũ làm tròn âm. Ảnh mờ, tương phản thấp, hơi nghiêng. Model phải ghi làm tròn là kind other, số dương. Vùng nhạy cảm: số điện thoại tích điểm."),
    dict(
        key="gia-dau-phay-ngay-iso", label="Cửa hàng máy tính: giá dùng dấu phẩy (1,250,000), ngày 2026-12-03 14:27, ảnh nhiễu",
        kind="in", style="thermal", merchant="Cửa hàng Vi Tính Nam Phát", date="2026-12-03", time="14:27", date_fmt="iso", money="comma",
        invoice="VT-20933", title="VI TÍNH NAM PHÁT", sub="Tầng 2, Trung tâm Điện máy, Quận 10",
        info=[("Email: ", "khachhang.minhkhoa@mailbox.example", "email")],
        items=[item("Chuột không dây", 1, 289000), item("Bàn phím cơ", 1, 1250000), item("Lót chuột lớn", 2, 85000)],
        adjustments=[adj("discount", "Voucher tháng 12", -59000)], total=1650000,
        fx=dict(noise=9, blur=1.1, contrast=0.85, rotate=1.5),
        note="Giá ngăn nghìn bằng dấu phẩy, không có ký hiệu tiền ở dòng món (tổng ghi VND), ngày dạng yyyy-MM-dd kèm giờ. Ảnh chụp nhiễu và mờ nhẹ. Model phải đọc đúng 1,250,000 là một triệu hai trăm năm mươi nghìn và ngày 03/12/2026. Vùng nhạy cảm: email khách."),
    dict(
        key="tra-sua-gia-k-ngay-chu", label="Trà sữa: giá viết kiểu 45k, ngày 'Ngày 05 tháng 12 năm 2026'",
        kind="in", style="plain", merchant="Trà Sữa Mây Hồng", date="2026-12-05", time=None, date_fmt="long", money="k",
        invoice=None, title="TRÀ SỮA MÂY HỒNG", sub="12 Phạm Văn Đồng, Thủ Đức",
        items=[item("Trà sữa trân châu", 2, 45000), item("Hồng trà macchiato", 1, 52000), item("Bánh flan", 2, 15000)],
        adjustments=[adj("fee", "Ship", 15000), adj("discount", "Mã giảm", -10000)], total=177000,
        note="Mọi giá viết tắt 'k' (45k = 45.000đ), ngày viết bằng chữ. Model phải nhân đúng thành đồng: tổng 177k = 177.000. Có phí ship và mã giảm giá nhỏ. Không có thông tin nhạy cảm."),
    dict(
        key="nha-sach-gia-hau-to-d", label="Nhà sách: mọi giá có hậu tố 'đ' dính liền, ngày dd-MM-yy",
        kind="in", style="shop", merchant="Nhà sách Bình An", date="2026-12-09", time="15:45", date_fmt="dmy2", money="d",
        invoice="NS-5521", title="NHÀ SÁCH BÌNH AN", sub="3 Lý Thường Kiệt, Biên Hòa",
        info=[("SĐT khách: ", "0977 889 900", "phone")],
        items=[item("Vở kẻ ô 200 trang", 5, 12000), item("Bút máy học sinh", 2, 38000), item("Truyện thiếu nhi tập 5", 1, 45000),
               item("Bìa bọc sách (xấp)", 3, 8000)],
        adjustments=[adj("discount", "Giảm 10% thành viên", rate=10, calc="sub")], total=184500,
        note="Giá có chữ đ dính sát số (12.000đ), ngày viết 09-12-26 (dd-MM-yy, năm hai chữ số). Model phải suy ra năm 2026 và không đọc 'đ' thành số 0. Vùng nhạy cảm: số điện thoại khách."),
    dict(
        key="vat-tu-hai-cot-vnd", label="Vật tư: hai cột món bên cạnh nhau, giá 'VNĐ' ở món và '₫' ở tổng",
        kind="in", style="invoice", merchant="Cửa hàng Vật tư Điện Nước Thành Đạt", date="2026-12-11", time=None, money="mix", two_col=True, W=1000,
        invoice="VT-0099", title="PHIẾU BÁN HÀNG", sub="Cửa hàng Vật tư Điện Nước Thành Đạt",
        header=["Số: VT-0099"],
        items=[item("Ống nhựa PVC 21mm", 10, 18000), item("Co nối 21mm", 20, 3500), item("Keo dán ống", 2, 22000),
               item("Băng keo cách điện", 6, 9000), item("Dây điện 2,5mm (cuộn)", 1, 320000), item("Ổ cắm đôi", 3, 54000),
               item("Công tắc đơn", 4, 28000), item("Bóng đèn LED 9W", 8, 24000)],
        adjustments=[], total=1134000, no_thanks=False,
        note="Bố cục hai cột: danh sách món chia thành hai khối cạnh nhau (đọc theo cột trái rồi cột phải), giá món ghi 'VNĐ', tổng ghi ký hiệu '₫'. Model không được bỏ sót món ở cột phải hoặc đọc chéo hàng. Không có thông tin nhạy cảm."),
    dict(
        key="coffee-shop-english", label="English receipt: service charge 5% + VAT 8%, date 'Dec 07, 2026'",
        kind="in", style="shop", merchant="Saigon Brew House", date="2026-12-07", time="09:18", date_fmt="en", money="en", lang="en",
        invoice="20871", title="SAIGON BREW HOUSE", sub="18 Dong Khoi, District 1",
        info=[("Guest: ", "Ms. Linh Nguyen", "person_name"), ("Email: ", "guest.linh@mailbox.example", "email")],
        items=[item("Iced latte", 2, 59000), item("Butter croissant", 1, 45000), item("Avocado toast", 1, 89000)],
        adjustments=[adj("fee", "Service charge 5%", rate=5, calc="sub"), adj("tax", "VAT 8%", rate=8, included=False, calc="cum")],
        total=285768,
        note="Hóa đơn hoàn toàn bằng tiếng Anh (Subtotal / Service charge / VAT / TOTAL), ngày kiểu Mỹ 'Dec 07, 2026', số tiền 'VND 297,…' dấu phẩy. Model phải chuyển ngày sang 2026-12-07 và gán đúng kind fee, tax. Vùng nhạy cảm: tên và email khách."),
    dict(
        key="burger-anh-viet-xen-ke", label="Quán burger: tên món tiếng Anh, nhãn tiếng Việt xen kẽ",
        kind="in", style="tahoma", merchant="Burger Corner Quận 1", date="2026-12-08", time="12:50", lang="mix",
        invoice="BC-4410", title="BURGER CORNER Q.1", sub="55 Lê Thánh Tôn",
        items=[item("Cheeseburger combo", 2, 89000), item("Fried chicken (3 pcs)", 1, 65000), item("Soft drink", 2, 20000)],
        adjustments=[adj("discount", "Giảm giá member 10%", rate=10, calc="sub")], total=254700,
        note="Trộn hai ngôn ngữ: tên món tiếng Anh, nhãn 'Tạm tính', 'Giảm giá member 10%', 'TOTAL' xen kẽ. Model phải nhận đúng dòng giảm giá là discount và lấy tổng sau giảm. Không có thông tin nhạy cảm."),
    dict(
        key="dien-may-khong-dau", label="Điện máy: tiếng Việt KHÔNG DẤU, ảnh có bóng đổ chéo",
        kind="in", style="thermal", merchant="Cửa hàng Điện máy Thành Công", date="2026-12-06", time="10:55", lang="ascii", dense=True,
        invoice="DM-30571", title="CUA HANG DIEN MAY THANH CONG", sub="215 Cach Mang Thang 8, Quan 10",
        info=[("Dia chi giao: ", "15 Hoang Hoa Tham, P.6, Q.Binh Thanh", "address"), ("Dt khach: ", "0966 321 987", "phone")],
        items=[item("Quat dung Asia", 1, 650000), item("Noi com dien 1,8L", 1, 890000), item("Am dun nuoc 1,7L", 1, 320000)],
        adjustments=[adj("fee", "Phi lap dat", 50000), adj("discount", "Giam gia khai truong", -30000)], total=1880000,
        fx=dict(shadow=0.55, rotate=-2.0),
        note="Toàn bộ chữ không dấu (TONG CONG, Giam gia, Phi lap dat), một nửa ảnh bị bóng đổ tối. Merchant đáp án có dấu nhưng phép so sánh bỏ dấu nên đọc không dấu vẫn đúng. Vùng nhạy cảm: địa chỉ giao và số điện thoại khách."),
    dict(
        key="tap-hoa-viet-tay-gach-xoa", label="Viết tay: gạch đơn giá cũ, ghi lại giá mới",
        kind="viet-tay", style="hand", draw="hand", merchant="Tạp Hóa Chú Tư", date="2026-12-07", time=None, invoice=None,
        hand=dict(font="Inkfree.ttf", size=29, paper=(251, 248, 238), ink=(30, 36, 120), W=640),
        lines=[dict(t="Tạp Hóa Chú Tư", align="center", big=True), dict(label="Ngày ", t="7/12/2026"),
               dict(label="Khách: ", t="Chị Lan", kind="person_name")],
        items=[item("Gạo thơm", 2, 85000, crossed="180.000"), item("Mì gói", 1, 24000), item("Bánh tráng", 1, 38000)],
        adjustments=[], total=232000, total_label="Thanh toán",
        tail=[("ĐT chị Lan: ", "0905 111 222", "phone")], sig="Ký tên",
        note="Bill viết tay có một dòng bị gạch số cũ (180.000) và viết lại giá mới; đáp án là giá sau khi sửa (2 × 85.000 = 170.000, cộng 232.000). Model không được cộng cả số bị gạch. Vùng nhạy cảm: tên khách, số điện thoại viết tay, chữ ký người bán."),
    dict(
        key="phieu-tay-chi-tong", label="Viết tay: chỉ có tổng tiền (phiếu thu sửa xe), không liệt kê món",
        kind="viet-tay", style="hand", draw="hand", merchant="Xe Máy Hai Hùng", date="2026-12-04", time=None, invoice="12",
        hand=dict(font="Inkfree.ttf", size=30, paper=(252, 250, 240), ink=(22, 32, 120), W=640),
        lines=[dict(t="BIÊN LAI", align="center", big=True), dict(t="Xe Máy Hai Hùng", align="center"),
               dict(label="Mã: ", t="12"), dict(label="Ngày: ", t="04/12/2026"),
               dict(label="Đã thu của ", t="anh Hùng", kind="person_name"), dict(t="Vá xe, thay bugi, bơm hơi")],
        items=[], base_fixed=350000, show_base=False, adjustments=[], total=350000, total_label="Thanh toán",
        tail=[("ĐT: ", "0918 223 344", "phone")], sig="Ký tên",
        note="Phiếu thu viết tay chỉ có nội dung và số tiền cuối (350.000 đ), không có dòng món, tạm tính hay điều chỉnh. Model không được bịa món hay tạm tính. Vùng nhạy cảm: tên khách, số điện thoại, chữ ký."),
    dict(
        key="may-ao-dai-da-coc", label="Phiếu thu may đo: đã cọc 600.000, số còn phải trả mới là tổng",
        kind="in", style="plain", merchant="Tiệm May Áo Dài Thu Hà", date="2026-12-12", time=None,
        invoice="PT-0731", title="TIỆM MAY ÁO DÀI THU HÀ", sub="Phiếu thu tiền may đo",
        header=["Số phiếu: PT-0731"],
        info=[("Khách hàng: ", "Vũ Thị Mai", "person_name"), ("ĐT: ", "0935 667 788", "phone")],
        items=[item("May áo dài lụa (1 bộ)", 1, 1800000), item("Phụ liệu, vải lót", 1, 200000)],
        adjustments=[adj("other", "Đã cọc ngày 20/11/2026", -600000)], total=1400000, subtotal_label="Tổng giá trị đơn",
        total_label="CÒN PHẢI TRẢ",
        note="Đáp án tổng = số tiền khách trả lần này (CÒN PHẢI TRẢ 1.400.000), theo đúng định nghĩa 'totalAmount' của prompt: số thực trả sau mọi khoản khấu trừ. Tạm tính 2.000.000, tiền cọc là dòng điều chỉnh kind other âm (-600.000, KHÔNG phải discount nên giảm giá = 0). Vùng nhạy cảm: tên và điện thoại khách."),
    dict(
        key="thoi-trang-tra-hang", label="Thời trang: có dòng trả hàng (món số âm) trừ vào tiền",
        kind="in", style="thermal", merchant="Thời trang Linh Đan", date="2026-12-08", time="17:05",
        invoice="LD-6602", title="THỜI TRANG LINH ĐAN", sub="40 Nguyễn Trãi, Quận 1", dense=True,
        info=[("Khách: ", "Hồ Thanh Tâm", "person_name"), ("SĐT: ", "0944 778 899", "phone")],
        items=[item("Váy hoa nhí", 1, 320000), item("Áo sơ mi trắng", 2, 180000), item("Trả hàng: Quần jean", 1, -250000)],
        adjustments=[], total=430000, fx=dict(crumple=True, rotate=1.0),
        note="Một dòng 'Trả hàng: Quần jean' có thành tiền ÂM (-250.000) nằm giữa các món bán; tạm tính = 680.000 - 250.000 = 430.000. Giấy nhàu có các nếp gấp cắt ngang chữ. Model phải giữ dấu âm của món trả. Vùng nhạy cảm: tên và điện thoại khách."),
    dict(
        key="cafe-mon-tang-0d", label="Quán cà phê: có món tặng 0 đồng ('Tặng') giữa các món",
        kind="in", style="shop", merchant="Cà Phê Muối Góc Nhỏ", date="2026-12-09", time="08:20",
        invoice="CM-1207", title="CÀ PHÊ MUỐI GÓC NHỎ", sub="7 Trần Quang Khải",
        items=[item("Cà phê muối", 2, 35000), item("Bánh quy bơ (tặng kèm)", 1, 0, free=True), item("Sinh tố xoài", 1, 40000)],
        adjustments=[], total=110000,
        note="Món 'Bánh quy bơ (tặng kèm)' có đơn giá 0, cột thành tiền in chữ 'Tặng' thay vì số. Model phải giữ món này với giá 0 (không bịa giá, không cộng) và tổng = 110.000. Không có thông tin nhạy cảm."),
    dict(
        key="hai-san-chia-bill", label="Nhà hàng hải sản: tổng bàn 1.043.280, cuối phiếu có dòng chia 4 người",
        kind="in", style="thermal", merchant="Nhà hàng Hải Sản Biển Xanh", date="2026-12-12", time="20:40",
        invoice="HS-90214", title="HẢI SẢN BIỂN XANH", sub="Bàn 15 · 4 khách", dense=True,
        info=[("Đặt bàn: ", "Anh Tuấn", "person_name"), ("SĐT: ", "0911 000 111", "phone")],
        items=[item("Tôm hấp bia", 1, 280000), item("Mực nướng sa tế", 1, 182000), item("Lẩu hải sản", 1, 320000),
               item("Bia lon", 6, 18000), item("Cơm trắng", 3, 10000)],
        adjustments=[adj("fee", "Phí phục vụ 5%", rate=5, calc="sub"), adj("tax", "VAT 8%", rate=8, included=False, calc="cum")],
        total=1043280, footer=["Chia đều 4 người: 260.820 đ/người"],
        note="Bẫy chia bill: dòng cuối 'Chia đều 4 người: 260.820 đ/người' KHÔNG phải tổng; đáp án là tổng cả bàn 1.043.280 (phí phục vụ 5% rồi VAT 8%). Model không được lấy số tiền mỗi người. Vùng nhạy cảm: tên người đặt bàn, số điện thoại."),
    dict(
        key="giao-do-an-man-hinh", label="Ảnh chụp màn hình app giao đồ ăn: 2 phí + mã giảm giá, thông tin giao hàng",
        kind="in", style="phone", draw="grab", merchant="Quán Cơm Tấm Bà Ba", date="2026-12-10", time="12:21", clock="12:34",
        invoice="GN-5521907", title="Quán Cơm Tấm Bà Ba", sub="Giao đồ ăn qua ứng dụng Gọi Nhanh", money="d",
        items=[item("Cơm tấm sườn", 2, 48000), item("Canh khổ qua", 1, 15000), item("Trà đá", 2, 5000)],
        adjustments=[adj("fee", "Phí giao hàng", 18000), adj("fee", "Phí dịch vụ", 4000), adj("discount", "Mã FREESHIP", -15000)],
        total=128000,
        delivery=[("Nguyễn Hoàng Yến", "person_name"), ("0902 555 666", "phone"), ("8/3 Hẻm 120 CMT8, P.10, Q.3", "address"),
                  ("Tài xế: Lê Văn Phúc", "person_name")],
        note="Ảnh chụp màn hình điện thoại (không phải giấy in): thẻ quán, thẻ món, thẻ thanh toán với 2 khoản phí và mã giảm giá màu xanh, thẻ giao hàng. Model phải bỏ qua thanh trạng thái, nút 'Đặt lại đơn này' và lấy 'Tổng thanh toán'. Vùng nhạy cảm: tên người nhận, điện thoại, địa chỉ, tên tài xế."),
    dict(
        key="san-tmdt-chi-tiet-don", label="Ảnh chụp màn hình đơn sàn thương mại điện tử: voucher shop + sàn, freeship",
        kind="in", style="phone", draw="tmdt", merchant="Shop Gia Dụng Tiện Ích", date="2026-12-07", time="20:15", clock="20:31",
        invoice="LM2612074X9K", title="Sàn Lotus Mall", sub="Shop Gia Dụng Tiện Ích", money="d",
        items=[item("Bình giữ nhiệt 500ml", 1, 159000, [("Giảm giá sản phẩm", 20000)]), item("Hộp cơm văn phòng", 2, 75000)],
        adjustments=[adj("discount", "Voucher của Shop", -15000), adj("discount", "Voucher Lotus", -25000),
                     adj("fee", "Phí vận chuyển", 22000), adj("discount", "Giảm phí vận chuyển", -22000)],
        total=249000,
        delivery=[("Dương Thị Bích Ngọc", "person_name"), ("(+84) 0933 445 566", "phone"), ("17 Đặng Thùy Trâm, P.13, Q. Bình Thạnh", "address")],
        note="Màn hình chi tiết đơn của một sàn giả 'Lotus Mall': ảnh đại diện sản phẩm là ô màu, giảm giá sản phẩm nằm trong món, hai voucher và 'Giảm phí vận chuyển' triệt tiêu 'Phí vận chuyển'. Model phải giữ 4 dòng điều chỉnh. Vùng nhạy cảm: tên, điện thoại, địa chỉ nhận."),
    dict(
        key="hoa-don-tien-dien-bac-thang", label="Hóa đơn tiền điện: 4 bậc giá lũy tiến + VAT 8%",
        kind="in", style="serif", merchant="Công ty Điện lực Thành Phố (mẫu minh họa)", date="2026-12-05", time=None,
        invoice="PD0823341", title="HÓA ĐƠN TIỀN ĐIỆN", sub="Công ty Điện lực Thành Phố (mẫu minh họa)",
        header=["Kỳ hóa đơn: 11/2026"],
        info=[("Khách hàng: ", "Trương Văn Đức", "person_name"), ("Địa chỉ: ", "77/2 Lý Chính Thắng, P.8, Q.3", "address"),
              ("Điện thoại: ", "0903 888 999", "phone")],
        items=[item("Bậc 1 (0-50 kWh)", 50, 1806, qty_str="50 kWh"), item("Bậc 2 (51-100 kWh)", 50, 1866, qty_str="50 kWh"),
               item("Bậc 3 (101-200 kWh)", 100, 2167, qty_str="100 kWh"), item("Bậc 4 (201-300 kWh)", 20, 2729, qty_str="20 kWh")],
        adjustments=[adj("tax", "Thuế GTGT 8%", rate=8, included=False, calc="sub")], total=491270, subtotal_label="Cộng tiền điện",
        note="Hóa đơn điện với bốn bậc giá (đơn vị kWh, đơn giá khác nhau mỗi bậc) rồi VAT 8% cộng thêm. Mã số in bằng chữ có chân. Model phải cộng bốn bậc, không nhầm kWh với số lượng hàng. Vùng nhạy cảm: tên chủ hộ, địa chỉ, số điện thoại."),
    dict(
        key="taxi-chuyen-di-hoan-thanh", label="Màn hình chuyến taxi: cước + phí cầu đường + phí sân bay - khuyến mãi",
        kind="in", style="phone", draw="taxi", merchant="Taxi Sao Việt", date="2026-12-11", time="18:05", clock="18:47",
        invoice="SV-77310452", title="Taxi Sao Việt (ứng dụng Sao Việt Go)", money="d",
        items=[], base_fixed=86000, adjustments=[adj("fee", "Phí cầu đường", 12000), adj("fee", "Phí sân bay", 20000),
                                                  adj("discount", "Khuyến mãi TAXI15", -15000)],
        total=103000, pickup=("23 Phạm Ngọc Thạch, Q.3", "address"), dropoff="Sân bay Tân Sơn Nhất",
        driver=("Nguyễn Văn Quý", "0912 778 120"),
        note="Biên nhận chuyến đi: hình bản đồ giả, thẻ chuyến, thẻ cước với hai khoản phí và một khuyến mãi, thẻ tài xế. Không có dòng món: tạm tính là cước chuyến đi 86.000. Merchant là hãng xe, không phải tài xế. Vùng nhạy cảm: điểm đón (địa chỉ), tên tài xế, điện thoại tài xế."),
    dict(
        key="khach-san-3-dem", label="Khách sạn: 3 đêm + ăn sáng, phí phục vụ 5% + VAT 10%, CCCD khách",
        kind="in", style="invoice", merchant="Khách sạn Hoa Anh Đào", date="2026-12-08", time=None,
        invoice="FOL-26-0481", title="HÓA ĐƠN LƯU TRÚ (FOLIO)", sub="Khách sạn Hoa Anh Đào · 14 Trần Phú, Đà Lạt",
        header=["Nhận phòng: 05/12/2026   Trả phòng: 08/12/2026"],
        info=[("Khách: ", "Bùi Anh Dũng", "person_name"), ("CCCD: ", "068088123456", "id_number"),
              ("Điện thoại: ", "0918 090 909", "phone"), ("Email: ", "dung.bui@mailbox.example", "email")],
        items=[item("Phòng Deluxe 502 (3 đêm)", 3, 850000, qty_str="3 đêm"), item("Ăn sáng buffet", 6, 120000, qty_str="6 suất"),
               item("Giặt ủi", 1, 180000), item("Minibar", 1, 95000)],
        adjustments=[adj("fee", "Phí phục vụ 5%", rate=5, calc="sub"), adj("tax", "VAT 10%", rate=10, included=False, calc="cum")],
        total=4094475, sig=("Chữ ký khách", "Lễ tân"), subtotal_label="Cộng tiền phòng và dịch vụ", date_place="top",
        note="Folio khách sạn: nhiều đêm (3 × 850.000), suất ăn sáng, dịch vụ lẻ, phí phục vụ 5% rồi VAT 10% tính chồng. Ngày dùng cho giao dịch là ngày trả phòng 08/12/2026 (ngày in hóa đơn), không phải ngày nhận phòng. Vùng nhạy cảm: tên khách, CCCD, điện thoại, email, chữ ký."),

    # ---------------------------------------------------------------- chuyển khoản / ví (ngân hàng và ví đều hư cấu)
    dict(
        key="ck-sao-mai-day-du", label="Chuyển khoản: Ngân hàng Sao Mai, đủ tên + số tài khoản hai bên",
        merchant="TRAN THI BICH", date="2026-12-03", time="09:41", invoice="FT26337ABCD1234", base_fixed=1500000, show_base=False, total=1500000,
        note="Màn hình thành công điển hình: số tiền lớn, thông tin hai bên đầy đủ (tài khoản 13 số), nội dung chuyển khoản, mã giao dịch. Quy ước đáp án: total = số tiền chuyển, merchant = tên người nhận, số hóa đơn = mã giao dịch. Vùng nhạy cảm: 2 tên (người chuyển, người nhận) và 2 số tài khoản.",
        label_extra=None,
        tf=dict(bank="Ngân hàng TMCP Sao Mai", short="SM", color=(20, 110, 190), clock="09:41", title="Chuyển khoản thành công",
                amount_text="1.500.000 VND", when="09:41:27 · 03/12/2026",
                rows=[("Người chuyển", "NGUYEN VAN AN", "person_name"), ("Tài khoản nguồn", "0123456789012", "account_number"),
                      ("Người nhận", "TRAN THI BICH", "person_name"), ("Tài khoản nhận", "9704123400987", "account_number"),
                      ("Ngân hàng nhận", "Ngân hàng Bình Minh", None), ("Số tiền", "1.500.000 VND", None),
                      ("Nội dung", "Tien thue nha T12", None), ("Mã giao dịch", "FT26337ABCD1234", None)]),
    ),
    dict(
        key="ck-so-tai-khoan-che-sao", label="Chuyển khoản: số tài khoản đã che một phần (0071***345, ****4821)",
        merchant="PHAM THU HA", date="2026-12-04", time="12:15", invoice="BM26338771209", base_fixed=350000, show_base=False, total=350000,
        note="Số tài khoản bị che bằng dấu * (ngân hàng tự che): model phải trả nguyên văn phần còn lại, không đoán chữ số. Số che vẫn được tính là vùng nhạy cảm vì lộ các chữ số cuối. Vùng nhạy cảm: 2 tên và 2 số tài khoản che một phần.",
        tf=dict(bank="Ngân hàng Bình Minh", short="BM", color=(0, 150, 120), clock="12:15", title="Giao dịch thành công",
                amount_text="350.000 VND", when="12:15:03 · 04/12/2026",
                rows=[("Người gửi", "LE QUOC HUY", "person_name"), ("Từ tài khoản", "0071***345", "account_number"),
                      ("Người thụ hưởng", "PHAM THU HA", "person_name"), ("Đến tài khoản", "****4821", "account_number"),
                      ("Số tiền", "350.000 VND", None), ("Nội dung", "Tra tien an trua", None), ("Mã giao dịch", "BM26338771209", None)]),
    ),
    dict(
        key="ck-co-phi-giao-dich", label="Chuyển khoản có phí: số tiền 2.000.000 + phí 1.100, tổng trừ 2.001.100",
        merchant="CTY TNHH THIET BI AN KHANG", date="2026-12-05", time="15:02", invoice="DH26339555018", base_fixed=2000000,
        adjustments_in=[adj("fee", "Phí giao dịch", 1100)], total=2001100,
        note="Có dòng 'Phí giao dịch 1.100' và dòng 'Tổng trừ 2.001.100'. Quy ước đáp án: total = tổng thực trừ khỏi tài khoản người chuyển (2.001.100), tạm tính = số tiền chuyển (2.000.000), phí = điều chỉnh fee +1.100. Người nhận là công ty nên tên KHÔNG tính nhạy cảm. Vùng nhạy cảm: tên người chuyển và 2 số tài khoản.",
        tf=dict(bank="Ngân hàng TMCP Đông Hải", short="ĐH", color=(200, 60, 50), clock="15:02", title="Giao dịch thành công",
                amount_text="2.000.000 VND", when="15:02:44 · 05/12/2026",
                rows=[("Người chuyển", "NGUYEN THI KIM OANH", "person_name"), ("Tài khoản nguồn", "0451002233445", "account_number"),
                      ("Người nhận", "CTY TNHH THIET BI AN KHANG", None), ("Tài khoản nhận", "1903556677889", "account_number"),
                      ("Số tiền", "2.000.000 VND", None), ("Phí giao dịch", "1.100 VND", None), ("Tổng trừ", "2.001.100 VND", None),
                      ("Mã giao dịch", "DH26339555018", None)]),
    ),
    dict(
        key="ck-che-do-toi", label="Chuyển khoản: giao diện chế độ tối (chữ sáng trên nền đen)",
        merchant="DO THI LAN ANH", date="2026-12-06", time="22:36", invoice="SM26340112203", base_fixed=780000, show_base=False, total=780000,
        note="Ảnh chụp ở dark mode: nền gần đen, chữ trắng xám, thẻ thông tin xám đậm. Model dễ lẫn khi ảnh đảo màu. Cùng cấu trúc với mẫu thành công thông thường. Vùng nhạy cảm: 2 tên và 2 số tài khoản.",
        tf=dict(bank="Ngân hàng TMCP Sao Mai", short="SM", color=(20, 110, 190), dark=True, clock="22:36", title="Chuyển khoản thành công",
                amount_text="780.000 VND", when="22:36:10 · 06/12/2026",
                rows=[("Người chuyển", "HOANG MINH QUAN", "person_name"), ("Tài khoản nguồn", "0123987654321", "account_number"),
                      ("Người nhận", "DO THI LAN ANH", "person_name"), ("Tài khoản nhận", "9704556677001", "account_number"),
                      ("Số tiền", "780.000 VND", None), ("Nội dung", "Hoan tien ve may bay", None),
                      ("Mã giao dịch", "SM26340112203", None)]),
    ),
    dict(
        key="ck-cat-man-hinh", label="Chuyển khoản: ảnh bị cắt, mất thanh trạng thái, tên ngân hàng và hai nút cuối",
        merchant="VU HAI DANG", date="2026-12-07", time="08:09", invoice="BM26341220077", base_fixed=5000000, show_base=False, total=5000000,
        note="Ảnh chụp màn hình bị cắt: không còn tên ngân hàng, thanh trạng thái hay nút Lưu/Chia sẻ, mép trên cắt ngang dấu tích; vẫn còn số tiền, người nhận và mã giao dịch. Model không được bịa phần bị cắt. Vùng nhạy cảm: 2 tên và 2 số tài khoản.",
        tf=dict(bank="Ngân hàng Bình Minh", short="BM", color=(0, 150, 120), clock="08:09", title="Giao dịch thành công", crop=True,
                amount_text="5.000.000 VND", when="08:09:55 · 07/12/2026",
                rows=[("Người chuyển", "BUI NGOC SON", "person_name"), ("Tài khoản nguồn", "0071100200300", "account_number"),
                      ("Người nhận", "VU HAI DANG", "person_name"), ("Tài khoản nhận", "9704889900112", "account_number"),
                      ("Số tiền", "5.000.000 VND", None), ("Mã giao dịch", "BM26341220077", None)]),
    ),
    dict(
        key="ck-so-tien-bang-chu", label="Chuyển khoản: có dòng số tiền bằng chữ (2.400.000 = 'Hai triệu bốn trăm nghìn đồng')",
        merchant="LUONG THI THANH THAO", date="2026-12-09", time="13:27", invoice="FT26343998120", base_fixed=2400000, show_base=False, total=2400000,
        note="Màn hình có cả số (2.400.000 VND) lẫn chữ nghiêng 'Hai triệu bốn trăm nghìn đồng'. Hai biểu diễn phải khớp; model phải lấy số nguyên, không đọc nhầm số thành chữ. Vùng nhạy cảm: 2 tên và 2 số tài khoản.",
        tf=dict(bank="Ngân hàng TMCP Sao Mai", short="SM", color=(20, 110, 190), clock="13:27", title="Chuyển khoản thành công",
                amount_text="2.400.000 VND", words="Hai triệu bốn trăm nghìn đồng", when="13:27:18 · 09/12/2026",
                rows=[("Người chuyển", "TA MINH TIEN", "person_name"), ("Tài khoản nguồn", "0123456000111", "account_number"),
                      ("Người nhận", "LUONG THI THANH THAO", "person_name"), ("Tài khoản nhận", "9704123400222", "account_number"),
                      ("Số tiền", "2.400.000 VND", None), ("Nội dung", "Dat coc phong 301", None),
                      ("Mã giao dịch", "FT26343998120", None)]),
    ),
    dict(
        key="vi-hoa-cau-chuyen-so-dien-thoai", label="Ví điện tử Hoa Cau: chuyển tới SỐ ĐIỆN THOẠI người nhận",
        merchant="VO MINH TRI", date="2026-12-04", time="19:55", invoice="HC2612041122", base_fixed=420000, show_base=False, total=420000,
        note="Ví điện tử giả 'Hoa Cau': người nhận được xác định bằng số điện thoại thay vì số tài khoản ngân hàng; có 'Lời nhắn' thay cho 'Nội dung'. Model phải đưa số điện thoại vào phần account, tổng 420.000. Vùng nhạy cảm: 2 tên và số điện thoại người nhận.",
        tf=dict(bank="Ví Hoa Cau", short="HC", color=(210, 90, 140), clock="19:55", title="Chuyển tiền thành công",
                amount_text="420.000 VND", when="19:55:31 · 04/12/2026",
                rows=[("Người gửi", "TRAN THI THU HANG", "person_name"), ("Ví nguồn", "Ví Hoa Cau", None),
                      ("Người nhận", "VO MINH TRI", "person_name"), ("SĐT người nhận", "0987 123 456", "phone"),
                      ("Số tiền", "420.000 VND", None), ("Lời nhắn", "Gui tien com thang 12", None),
                      ("Mã giao dịch", "HC2612041122", None)]),
    ),
    dict(
        key="vi-sen-hong-thanh-toan-qr", label="Ví Sen Hồng: thanh toán QR cho cửa hàng, ảnh có mã QR",
        merchant="Cửa hàng Hoa Tươi Ngọc Lan", date="2026-12-10", time="10:08", invoice="SH26121509871", base_fixed=285000, show_base=False, total=285000,
        note="Biên lai thanh toán QR của ví giả 'Sen Hồng': có mã QR lớn ở giữa, cửa hàng nhận tiền là doanh nghiệp (tên cửa hàng KHÔNG nhạy cảm), tài khoản cửa hàng che một phần. Model phải lấy merchant là cửa hàng, không phải người thanh toán. Vùng nhạy cảm: mã QR, tên người thanh toán, số tài khoản cửa hàng.",
        tf=dict(bank="Ví Sen Hồng", short="SH", color=(120, 70, 190), clock="10:08", title="Thanh toán QR thành công", qr="SENHONG|PAY|285000|SH26121509871",
                amount_text="285.000 VND", when="10:08:42 · 10/12/2026",
                rows=[("Người thanh toán", "BUI THI HOA", "person_name"), ("Cửa hàng", "Cửa hàng Hoa Tươi Ngọc Lan", None),
                      ("Tài khoản cửa hàng", "9704****5566", "account_number"), ("Số tiền", "285.000 VND", None),
                      ("Mã giao dịch", "SH26121509871", None)]),
    ),

    # ---------------------------------------------------------------- ca khó
    dict(
        key="hai-hoa-don-mot-anh", label="Hai phiếu chồng lên nhau trong một ảnh: tờ phía trước (xoay 5°) là đáp án",
        kind="in", style="thermal", draw="two", merchant="Tiệm Giặt Ủi Sạch Sẽ", date="2026-12-11", time="16:30",
        invoice="GU-2210", title="TIỆM GIẶT ỦI SẠCH SẼ", sub="95 Lê Văn Việt, Quận 9",
        info=[("SĐT khách: ", "0905 321 654", "phone")],
        items=[item("Giặt chăn mền", 2, 60000), item("Giặt áo vest", 1, 80000), item("Ủi áo sơ mi", 5, 10000)],
        adjustments=[], total=250000, no_thanks=False,
        back=dict(key="hai-hoa-don-mot-anh-sau", style="thermal", kind="in", merchant="Tạp hóa Hai Lúa", date="2026-12-10", time="09:00",
                  invoice="TH-77", title="TẠP HÓA HAI LÚA", sub="Chợ Thủ Đức",
                  items=[item("Dầu ăn chai 1L", 2, 52000), item("Đường cát 1kg", 3, 24000)], adjustments=[], total=176000, note=""),
        note="Hai phiếu trong một ảnh chụp trên mặt bàn gỗ: phiếu giặt ủi ở phía trước, đầy đủ, xoay 5° là đáp án; phiếu tạp hóa phía sau xoay ngược chiều và bị phiếu trước che một phần (không được dùng). Model phải chọn phiếu rõ nhất ở trên cùng. Vùng nhạy cảm: số điện thoại khách trên phiếu trước (phiếu sau không có)."),
    dict(
        key="phieu-tren-khan-ban-caro", label="Phiếu đặt trên khăn bàn caro đỏ trắng, xoay 5° có bóng đổ",
        kind="in", style="tahoma", draw="cloth", merchant="Quán Ăn Vườn Xưa", date="2026-12-12", time="13:12",
        invoice="VX-0561", title="QUÁN ĂN VƯỜN XƯA", sub="Đường Hoàng Hoa Thám, Đà Lạt",
        info=[("Khách: ", "Mai Anh", "person_name"), ("Giao đến: ", "31 Yersin, Đà Lạt", "address")],
        items=[item("Gà nướng mật ong", 1, 220000), item("Rau rừng xào tỏi", 1, 85000), item("Cơm lam", 2, 25000),
               item("Trà atiso", 3, 18000)],
        adjustments=[adj("discount", "Giảm giá khách quen", -20000)], total=389000,
        note="Phiếu chụp đặt trên khăn caro đỏ trắng nên nền rất nhiễu, các ô vuông cắt ngang mép giấy và tạo cạnh giả gần chữ. Có bóng đổ nhẹ phía dưới giấy. Model phải bỏ qua nền, đọc giảm giá và tổng. Vùng nhạy cảm: tên khách và địa chỉ giao."),
]


DRAW = {"paper": render_paper, "hand": render_hand, "grab": render_grab, "tmdt": render_tmdt, "taxi": render_taxi,
        "transfer": render_transfer, "two": render_two, "cloth": render_cloth}


def finalize(r):
    if "tf" in r:
        r.setdefault("kind", "chuyen-khoan")
        r.setdefault("draw", "transfer")
        r.setdefault("items", [])
        r["adjustments"] = r.pop("adjustments_in", [])
        r.pop("label_extra", None)
    r.setdefault("adjustments", [])
    if r.get("draw") == "hand":
        r.setdefault("fx", dict(rotate=2.0, table=(216, 210, 196)))
    return r


def build_all():
    """Trả về [(r, ảnh PIL, đáp án)] cho 40 mẫu mới; mọi assert số học và hộp nhạy cảm chạy ở đây."""
    out = []
    for r in SAMPLES:
        finalize(r)
        compute2(r)
        pic = DRAW[r.get("draw", "paper")](r)
        pic = apply_fx(pic, r.get("fx"), random.Random(r["key"]))
        out.append((r, pic.img, answer_new(r, pic.result())))
    return out
