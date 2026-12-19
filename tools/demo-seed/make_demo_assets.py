#!/usr/bin/env python3
"""Sinh bộ ảnh chứng từ DEMO (bill, ảnh chuyển khoản, minh chứng quyền lợi truyền thông) và DemoAssets/manifest.json.

Chạy:  python tools/demo-seed/make_demo_assets.py
Ghi vào DemoAssets/ (tính từ thư mục gốc repo), xóa file cũ do chính script này sinh ra rồi ghi lại.

- manifest.json là NGUỒN SỐ LIỆU DUY NHẤT của dữ liệu demo: số trong ảnh được vẽ từ chính các con số này,
  C# (Services/Demo/DemoSeeder.cs) đọc lại manifest, không nhập lại số.
- Quy ước dấu giống Models/InvoiceAdjustment.cs / Services/Rules/InvoiceMath.cs (xem tools/ocr-samples/make_samples.py):
  giảm giá: số âm; phí và thuế cộng thêm: số dương; thuế "đã gồm trong giá" (included=true) không cộng vào tổng.
- Script dừng ngay nếu số liệu không khớp phép kiểm của 1w29:
  SL × đơn giá − giảm món = thành tiền; Σ thành tiền các món (hoặc tạm tính) + Σ điều chỉnh có tính = tổng.
- Ngày in trên ảnh = ANCHOR − daysAgo. Khi seed, C# tính ngày theo thời điểm seed (daysAgo); nếu seed lúc khác ANCHOR
  thì ngày in trên ảnh lệch ngày trong database đúng bằng khoảng chênh đó (chỉ là ảnh minh họa).
- File gốc được đặt tên {sha256}_{key}.png như file người dùng tải lên (Helpers/UploadedFiles.HashOfUrl dùng tiền tố này).
- Bản ĐÃ CHE là file JPEG che_{key}.jpg: ô đen vẽ lên tên người nhận / số tài khoản / nội dung / SĐT; tọa độ ghi trong manifest.
Phụ thuộc: Pillow + tools/ocr-samples/make_samples.py (dùng lại bộ vẽ hóa đơn).
"""
import datetime
import hashlib
import importlib.util
import io
import json
import random
import sys
from pathlib import Path

from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "DemoAssets"
ANCHOR = datetime.date(2026, 12, 19)

spec = importlib.util.spec_from_file_location("make_samples", ROOT / "tools" / "ocr-samples" / "make_samples.py")
ms = importlib.util.module_from_spec(spec)
spec.loader.exec_module(ms)
font, vn, item, adj = ms.font, ms.vn, ms.item, ms.adj

# ghi lại vị trí các dòng căn giữa để biết chỗ che (chỉ dùng cho ảnh không xoay)
LOG = []
_orig_center = ms.Canvas.center


def _center(self, text, f, jitter=0):
    w = self.d.textlength(text, font=f)
    LOG.append((text, (self.w - w) / 2, self.y + jitter, w, self.height_of(f)))
    return _orig_center(self, text, f, jitter)


ms.Canvas.center = _center


def iso(days_ago):
    return (ANCHOR - datetime.timedelta(days=days_ago)).isoformat()


# --------------------------------------------------------------------------- hóa đơn

SENSITIVE = "SĐT"


def R(key, style, merchant, days, time, invoice, title, sub, header, items, adjustments=(), tax_code=None, symbol=None,
      **extra):
    r = dict(key=key, label=key, kind="in", style=style, merchant=merchant, date=iso(days), time=time, invoice=invoice,
             title=title, sub=sub, header=list(header), items=list(items), adjustments=list(adjustments),
             note="", _days=days, _tax=tax_code, _symbol=symbol)
    r.update(extra)
    return r


INVOICES = [
    # ---- dự án 1: Giáng sinh ấm áp 2026
    R("nha-sach-fahasa", "thermal", "Nhà sách FAHASA", 4, "18:42", "HD-028491", "NHÀ SÁCH FAHASA", "Nhà sách · Văn phòng phẩm",
      ["Số HĐ: HD-028491"], [item("Tập vẽ A4", 40, 18000), item("Bút màu 12 cây", 20, 26500)]),
    R("xe-minh-tam", "plain", "Nhà xe Minh Tâm", 22, None, "PX-8821", "NHÀ XE MINH TÂM", "Phiếu thu cước vận chuyển",
      ["Số phiếu: PX-8821", "Nội dung: Thuê xe 16 chỗ chở quà", "SĐT tài xế: 0988 112 233"], [], subtotal_fixed=2_800_000),
    R("xe-minh-tam-chup-lai", "thermal", "Nhà xe Minh Tâm", 22, None, "PX-8821", "NHÀ XE MINH TÂM", "Phiếu thu cước vận chuyển (chụp lại)",
      ["Số phiếu: PX-8821", "Nội dung: Thuê xe 16 chỗ chở quà"], [], subtotal_fixed=2_800_000, photo=True),
    R("banh-kem-hy-lam-mon", "thermal", "Tiệm bánh Hỷ Lâm Môn", 5, "08:45", "HLM-2408", "HỶ LÂM MÔN", "Bánh · Kẹo · Quà tặng",
      ["Số HĐ: HLM-2408"], [item("Bánh kem mini thiếu nhi", 120, 39000)]),
    R("loa-am-thanh-mo", "thermal", "Âm thanh Thành Công", 10, "20:05", None, "ÂM THANH THÀNH CÔNG", "Cho thuê thiết bị sự kiện",
      [], [item("Thuê loa kéo", 2, 300000), item("Micro không dây", 2, 100000)], photo=True),
    R("in-poster", "thermal", "In Nhanh 24h", 14, "14:21", "IN-261205", "IN NHANH 24H", "Dịch vụ in ấn",
      ["Số HĐ: IN-261205"], [item("Poster A2", 30, 15000)]),
    R("shopee-den-long", "shop", "Cửa hàng Đèn Lồng Hội An (Shopee)", 6, "19:42", None, "Cửa hàng Đèn Lồng Hội An",
      "Mua trên Shopee · Chi tiết đơn hàng", ["Mã đơn hàng: 2612138K3QX7M2"],
      [item("Đèn lồng ngôi sao", 20, 32000), item("Dây đèn LED 10m", 5, 58000), item("Set bóng bay", 10, 25000)],
      [adj("discount", "Voucher của Shop", -50000), adj("discount", "Voucher Shopee", -40000),
       adj("fee", "Phí vận chuyển", 32500), adj("discount", "Voucher Freeship", -25000)]),
    R("lien-hoan-sen-vang", "thermal", "Nhà hàng Sen Vàng", 12, "20:15", "0000123", "NHÀ HÀNG SEN VÀNG", "45 Nguyễn Huệ, Quận 1, TP.HCM",
      ["Bàn: 12   Thu ngân: Lan"],
      [item("Lẩu thái", 2, 320000), item("Gỏi cuốn tôm thịt", 3, 60000), item("Cơm chiên hải sản", 4, 55000), item("Nước ngọt", 8, 20000)],
      [adj("fee", "Phí dịch vụ 5%", 60000, rate=5), adj("tax", "VAT 8%", 100800, rate=8, included=False)],
      footer=["Giá chưa gồm VAT"]),
    R("qua-diem-truong-gtgt", "invoice", "Công ty TNHH Thương mại Hòa Phát Đạt", 16, None, "0004587", "HÓA ĐƠN GIÁ TRỊ GIA TĂNG",
      "Công ty TNHH Thương mại Hòa Phát Đạt",
      ["MST: 0312345678", "Địa chỉ: 27 Lê Lợi, Quận 1, TP.HCM", "Ký hiệu: 1C26TAA   Số: 0004587", "SĐT người mua: 0903 456 789"],
      [item("Gạo ST25 túi 5kg", 2, 165000, vat=8), item("Dầu ăn 1 lít", 3, 58000, vat=8),
       item("Nồi cơm điện 1.8L", 1, 850000, vat=10), item("Ổ cắm điện 4 lỗ", 2, 120000, vat=10)],
      [adj("tax", "Thuế GTGT 8%", 40320, rate=8, included=False), adj("tax", "Thuế GTGT 10%", 109000, rate=10, included=False)],
      tax_code="0312345678", symbol="1C26TAA", subtotal_label="Cộng tiền hàng"),
    R("sieu-thi-coop-smart", "thermal", "Siêu thị Co.op Smart", 9, "18:20", "0098231", "SIÊU THỊ CO.OP SMART", "CN Quận 7, TP.HCM",
      ["Số HĐ: 0098231"],
      [item("Trứng gà vỉ 10 quả", 2, 34000), item("Rau muống bó", 3, 12000), item("Nước mắm Nam Ngư", 1, 48300)],
      [adj("tax", "VAT 8% (đã gồm trong giá)", 11281, rate=8, included=True), adj("other", "Làm tròn", -300)],
      footer=["Giá đã gồm VAT"], vat_line_after_total=True),
    R("nuoc-banh-viet-tay", "hand", "Quán Bà Tư", 1, None, None, "Quán Bà Tư", "",
      ["Ngày " + ms.vi_date(iso(1))], [item("Nước suối chai", 10, 8000), item("Bánh mì", 10, 15000)], print_subtotal=False),
    R("san-khau-anh-sang", "plain", "Công ty Sự kiện Ánh Sáng", 8, None, "PT-0442", "SỰ KIỆN ÁNH SÁNG", "Phiếu thu",
      ["Số phiếu: PT-0442", "Nội dung: Thuê sân khấu và bàn ghế"], [], subtotal_fixed=3_500_000),
    R("quang-cao-fanpage", "plain", "Công ty TNHH Truyền thông Số Việt", 20, None, "QC-3391", "TRUYỀN THÔNG SỐ VIỆT", "Phiếu thu dịch vụ quảng cáo",
      ["Số phiếu: QC-3391", "Nội dung: Chạy quảng cáo fanpage 7 ngày"], [], subtotal_fixed=6_500_000),
    R("in-banner-san-khau", "thermal", "In Nhanh 24h", 3, "10:30", "IN-261216", "IN NHANH 24H", "Dịch vụ in ấn",
      ["Số HĐ: IN-261216"], [item("Banner sân khấu 4x2m", 1, 900000), item("Backdrop chụp ảnh", 1, 300000)]),
    # ---- dự án 2: Đông ấm vùng cao
    R("ao-am-tre-em", "invoice", "Công ty CP May Thời Trang Ấm", 35, None, "0001207", "HÓA ĐƠN GIÁ TRỊ GIA TĂNG",
      "Công ty CP May Thời Trang Ấm", ["MST: 0301234567", "Ký hiệu: 1C26TMA   Số: 0001207"],
      [item("Áo khoác lông cừu trẻ em", 100, 180000, vat=8)],
      [adj("tax", "Thuế GTGT 8%", 1_440_000, rate=8, included=False)], tax_code="0301234567", symbol="1C26TMA",
      subtotal_label="Cộng tiền hàng"),
    R("chan-len", "invoice", "Công ty TNHH Chăn Gối Bình Minh", 33, None, "0000561", "HÓA ĐƠN GIÁ TRỊ GIA TĂNG",
      "Công ty TNHH Chăn Gối Bình Minh", ["MST: 0309876543", "Ký hiệu: 1C26TCB   Số: 0000561"],
      [item("Chăn len người lớn", 60, 150000, vat=8)],
      [adj("tax", "Thuế GTGT 8%", 720_000, rate=8, included=False)], tax_code="0309876543", symbol="1C26TCB",
      subtotal_label="Cộng tiền hàng"),
    R("xe-tai-hoang-phat", "plain", "Vận tải Hoàng Phát", 28, None, "VT-1184", "VẬN TẢI HOÀNG PHÁT", "Phiếu thu cước vận chuyển",
      ["Số phiếu: VT-1184", "Nội dung: Xe tải 5 tấn Hà Nội - Hà Giang"], [], subtotal_fixed=4_500_000),
    R("gao-mi-phu-gia", "thermal", "Đại lý Lương thực Phú Gia", 3, "15:10", "PG-0932", "ĐẠI LÝ LƯƠNG THỰC PHÚ GIA", "Gạo · Mì · Nhu yếu phẩm",
      ["Số HĐ: PG-0932"], [item("Gạo thơm bao 10kg", 40, 190000), item("Mì gói thùng 30 gói", 20, 110000)],
      [adj("discount", "Chiết khấu mua sỉ", -300000)]),
    R("com-ga-hai-nam", "shop", "Cơm Gà Hải Nam (qua ứng dụng giao đồ ăn)", 2, "12:08", None, "Cơm Gà Hải Nam",
      "Đơn giao đồ ăn · Chi tiết thanh toán", ["Mã đơn: GF-7731904"],
      [item("Cơm gà xối mỡ", 2, 55000), item("Trà sữa trân châu", 1, 42000)],
      [adj("fee", "Phí giao hàng", 15000), adj("fee", "Phí đóng gói", 3000), adj("discount", "Mã giảm giá GIAM30K", -30000)]),
    R("in-banner-to-roi", "thermal", "In Nhanh 24h", 26, "09:12", "IN-261123", "IN NHANH 24H", "Dịch vụ in ấn",
      ["Số HĐ: IN-261123"], [item("Banner", 3, 250000), item("Tờ rơi A5", 300, 1900)]),
    R("xe-om-anh-tu", "hand", "Xe ôm Anh Tư", 1, None, None, "Xe ôm Anh Tư", "", ["Ngày " + ms.vi_date(iso(1))],
      [item("Công chở hàng", 3, 120000)], print_subtotal=False),
    # ---- dự án 3: Sách cho em - đợt 3
    R("nha-sach-phuong-nam", "plain", "Nhà sách Phương Nam", 12, None, "PT-7781", "NHÀ SÁCH PHƯƠNG NAM", "Phiếu thu",
      ["Số phiếu: PT-7781", "Nội dung: Đặt cọc đơn sách đợt 3"], [], subtotal_fixed=1_500_000),
    # ---- dự án 4: Trung thu cho em 2026 (đã đóng)
    R("banh-nha-may", "thermal", "Bếp Nhà Mây", 62, "11:03", "BNM-1086", "BẾP NHÀ MÂY", "Bánh trung thu thủ công",
      ["Số HĐ: BNM-1086"], [item("Bánh trung thu", 20, 43000)]),
    R("den-long-lac-viet", "shop", "Xưởng Đèn Lồng Lạc Việt (Shopee)", 58, "21:17", None, "Xưởng Đèn Lồng Lạc Việt",
      "Mua trên Shopee · Chi tiết đơn hàng", ["Mã đơn hàng: 2610228Q1ZP4TT"], [item("Đèn lồng kéo quân", 50, 24000)],
      [adj("fee", "Phí vận chuyển", 30000), adj("discount", "Voucher Shopee", -20000)]),
    R("thue-xe-trung-thu", "plain", "Nhà xe Minh Tâm", 64, None, "PX-7710", "NHÀ XE MINH TÂM", "Phiếu thu cước vận chuyển",
      ["Số phiếu: PX-7710", "Nội dung: Thuê xe 29 chỗ đêm hội"], [], subtotal_fixed=2_000_000),
]

# ảnh được che (hóa đơn): khóa -> các tiền tố dòng cần che
INVOICE_REDACT = {"qua-diem-truong-gtgt": [SENSITIVE], "xe-minh-tam": [SENSITIVE]}


# --------------------------------------------------------------------------- ảnh chuyển khoản

BRAND = (95, 49, 168)
GREEN = (0, 122, 94)


def draw_transfer(t):
    W = 720
    img = Image.new("RGB", (W, 900), (245, 246, 250))
    d = ImageDraw.Draw(img)
    d.rectangle((0, 0, W, 170), fill=GREEN)
    d.text((W / 2, 62), t["title"], font=font("arialbd.ttf", 34), fill="white", anchor="mm")
    d.text((W / 2, 112), t["bank"], font=font("arial.ttf", 24), fill=(214, 240, 232), anchor="mm")
    d.text((W / 2, 250), ("+" if t.get("income") else "-") + vn(t["amount"]) + " VND", font=font("arialbd.ttf", 56),
           fill=(30, 30, 40), anchor="mm")
    when = datetime.datetime.combine(ANCHOR - datetime.timedelta(days=t["days"]), datetime.time.fromisoformat(t["time"]))
    d.text((W / 2, 306), when.strftime("%H:%M · %d/%m/%Y"), font=font("arial.ttf", 24), fill=(110, 110, 120), anchor="mm")
    d.rounded_rectangle((28, 350, W - 28, 860), radius=18, fill="white")
    lab, val = font("arial.ttf", 24), font("arialbd.ttf", 22)
    rows = [("Người nhận", t["to"], True), ("Số tài khoản", t["account"], True), ("Ngân hàng", t["bank_to"], False),
            ("Người chuyển", t["from"], False), ("Nội dung", t["content"], True), ("Mã giao dịch", t["code"], False)]
    y, boxes = 384, []
    for label, value, sensitive in rows:
        d.text((52, y + 20), label, font=lab, fill=(120, 120, 130), anchor="lm")
        w = d.textlength(value, font=val)
        assert w <= W - 52 - 52 - 150, f"quá dài: {value!r}"
        x = W - 52 - w
        d.text((x, y + 20), value, font=val, fill=(25, 25, 35), anchor="lm")
        if sensitive:
            boxes.append([int(x - 8), int(y + 4), int(w + 16), 34])
        d.line((52, y + 66, W - 52, y + 66), fill=(228, 230, 238), width=2)
        y += 76
    img = img.crop((0, 0, W, 890))
    return img, boxes


def draw_banner(b):
    W, H = 1200, 630
    img = Image.new("RGB", (W, H), BRAND)
    d = ImageDraw.Draw(img)
    for i in range(0, H, 6):  # dải màu chuyển nhẹ
        shade = int(30 * i / H)
        d.rectangle((0, i, W, i + 6), fill=(BRAND[0] - shade, BRAND[1] - shade // 2, BRAND[2] + shade // 3))
    d.rectangle((0, H - 110, W, H), fill=(244, 158, 27))
    d.text((W / 2, 150), b["line1"], font=font("arialbd.ttf", 66), fill="white", anchor="mm")
    d.text((W / 2, 250), b["line2"], font=font("arial.ttf", 40), fill=(235, 225, 250), anchor="mm")
    d.rounded_rectangle((W / 2 - 260, 320, W / 2 + 260, 440), radius=24, fill="white")
    d.text((W / 2, 380), b["sponsor"], font=font("arialbd.ttf", 44), fill=BRAND, anchor="mm")
    d.text((W / 2, H - 55), b["footer"], font=font("arialbd.ttf", 34), fill=(60, 30, 100), anchor="mm")
    return img


def draw_post(b):
    W = 800
    img = Image.new("RGB", (W, 760), (240, 242, 245))
    d = ImageDraw.Draw(img)
    d.rounded_rectangle((20, 20, W - 20, 740), radius=16, fill="white")
    d.ellipse((44, 44, 108, 108), fill=BRAND)
    d.text((76, 76), "NA", font=font("arialbd.ttf", 26), fill="white", anchor="mm")
    d.text((124, 62), "Nhóm Nắng Ấm", font=font("arialbd.ttf", 26), fill=(30, 30, 40), anchor="lm")
    d.text((124, 94), "Hôm qua · Công khai", font=font("arial.ttf", 20), fill=(110, 110, 120), anchor="lm")
    y = 140
    for line in b["body"]:
        d.text((44, y), line, font=font("arial.ttf", 25), fill=(30, 30, 40))
        y += 38
    d.rectangle((44, y + 14, W - 44, y + 380), fill=(220, 205, 240))
    d.text((W / 2, y + 197), b["photo"], font=font("arialbd.ttf", 34), fill=BRAND, anchor="mm")
    d.line((44, y + 410, W - 44, y + 410), fill=(225, 225, 230), width=2)
    d.text((44, y + 445), "412 lượt thích   ·   38 bình luận   ·   57 lượt chia sẻ", font=font("arial.ttf", 22), fill=(110, 110, 120))
    return img.crop((0, 0, W, y + 500))


# --------------------------------------------------------------------------- bản ghi cần vẽ

def T(key, amount, days, time, frm, to, account, bank_to, content, code, bank="Vietcombank", income=False, kind="transfer",
      redact=True, title="Chuyển khoản thành công"):
    return dict(key=key, kind=kind, amount=amount, days=days, time=time, **{"from": frm}, to=to, account=account, bank_to=bank_to,
                content=content, code=code, bank=bank, income=income, redact=redact, title=title)


MEMBER = "NGUYEN MINH ANH"
TRANSFERS = [
    T("ck-nha-sach", 1_250_000, 4, "18:50", MEMBER, "NHA SACH FAHASA", "0071000812345", "Vietcombank", "TT HD-028491 Fahasa", "FT26353A1B2C3", redact=False),
    T("ck-xe-minh-tam", 2_800_000, 22, "10:05", MEMBER, "LE VAN TAM", "0381000456789", "Vietcombank", "Thanh toan PX-8821 SDT 0988112233", "FT26335D4E5F6"),
    T("ck-banh-kem", 4_680_000, 5, "09:10", MEMBER, "HY LAM MON FOOD", "1903456781234", "Techcombank", "Thanh toan HLM-2408", "FT26352G7H8I9", redact=False),
    T("ck-ban-ao", 3_600_000, 18, "21:25", "NGUYEN VAN KHACH", "NHOM NANG AM", "9704200012345", "MB Bank", "Mua ao SDT 0912345678", "FT26339J1K2L3", income=True),
    T("ck-lien-hoan", 1_360_800, 12, "21:40", "LE THAO VY", "NHA HANG SEN VANG", "0451000234567", "Vietcombank", "Thanh toan hoa don 0000123", "FT26345M4N5O6", redact=False),
    T("ck-gtgt", 1_743_320, 16, "11:20", MEMBER, "CTY TNHH HOA PHAT DAT", "0312345678901", "ACB", "TT HD 0004587 SDT 0903456789", "FT26341P7Q8R9"),
    T("ck-san-khau", 3_000_000, 8, "16:00", MEMBER, "CTY SU KIEN ANH SANG", "0441000987654", "Vietcombank", "Coc san khau PT-0442", "FT26349S1T2U3", redact=False),
    T("ck-quang-cao", 6_500_000, 20, "14:30", "NHOM NANG AM", "CTY TRUYEN THONG SO VIET", "1020304050607", "VPBank", "Thanh toan QC-3391", "FT26337V4W5X6"),
    T("ck-ao-am", 19_440_000, 35, "09:45", "CONG TY ABC", "CTY CP MAY THOI TRANG AM", "0301234567890", "BIDV", "TT HD 0001207 SDT 0911222333", "FT26322Y7Z8A1"),
    T("ck-chan-len", 9_720_000, 33, "10:15", "CONG TY ABC", "CTY CHAN GOI BINH MINH", "0309876543210", "BIDV", "Thanh toan hoa don 0000561", "FT26324B2C3D4"),
    T("ck-xe-tai", 4_500_000, 28, "13:00", "NHOM NANG AM", "VAN TAI HOANG PHAT", "0601000112233", "Agribank", "TT VT-1184 SDT 0977665544", "FT26329E5F6G7"),
    T("ck-gao-mi", 9_500_000, 3, "15:30", "NHOM NANG AM", "DAI LY LUONG THUC PHU GIA", "0501000445566", "Vietcombank", "Thanh toan PG-0932", "FT26351H8I9J1", redact=False),
    T("ck-gay-quy", 2_500_000, 20, "20:05", "TRAN THI HOA", "NHOM NANG AM", "9704200012345", "MB Bank", "Ung ho SDT 0933445566", "FT26337K2L3M4", income=True),
    T("ck-to-roi", 1_320_000, 26, "09:40", "NHOM NANG AM", "IN NHANH 24H", "0721000667788", "Vietcombank", "Thanh toan IN-261123", "FT26331N5O6P7"),
    T("ck-dat-coc", 1_500_000, 12, "10:20", "NHOM NANG AM", "NHA SACH PHUONG NAM", "0891000990011", "Vietcombank", "Dat coc don sach dot 3", "FT26345Q8R9S1"),
    T("ck-banh-nha-may", 860_000, 62, "11:30", "LE THAO VY", "BEP NHA MAY", "1903111222333", "Techcombank", "Thanh toan BNM-1086 SDT 0966778899", "FT26291T2U3V4"),
    T("ck-thue-xe-tt", 2_000_000, 64, "10:00", "NHOM NANG AM", "LE VAN TAM", "0381000456789", "Vietcombank", "Thanh toan PX-7710 SDT 0988112233", "FT26289W5X6Y7"),
    # hoàn tiền cho người ứng trước
    T("hoan-sieu-thi", 152_000, 7, "19:00", "NHOM NANG AM", MEMBER, "0071000812345", "Vietcombank", "Hoan tien ung truoc 0098231", "FT26346Z1A2B3",
      kind="refund", title="Hoàn tiền thành công"),
    T("hoan-gtgt", 1_000_000, 10, "17:20", "NHOM NANG AM", MEMBER, "0071000812345", "Vietcombank", "Hoan 1 phan HD 0004587", "FT26343C4D5E6",
      kind="refund", title="Hoàn tiền thành công"),
    # nhà tài trợ góp tiền
    T("gop-qvte", 5_000_000, 15, "09:00", "QUY VI TRE EM", "NHOM NANG AM", "9704200012345", "MB Bank", "Gop dot 2 Giang sinh am ap", "FT26340F7G8H9",
      kind="contribution", income=True, redact=False),
    T("gop-abc", 2_000_000, 2, "16:45", "CONG TY ABC", "NHOM NANG AM", "9704200012345", "MB Bank", "ABC gop Dong am vung cao", "FT26354J1K2L3",
      kind="contribution", income=True, redact=False),
]

BENEFITS = [
    dict(key="qd-banner-su-kien", kind="benefit", draw="banner",
         line1="ĐÊM HỘI ĐÔNG ẤM VÙNG CAO", line2="Cùng nhau mang hơi ấm đến trẻ em Hà Giang", sponsor="CÔNG TY ABC", footer="Đơn vị đồng hành chính"),
    dict(key="qd-bai-dang-fanpage", kind="benefit", draw="post",
         body=["Cảm ơn Công ty ABC đã đồng hành cùng chương trình", "Đông ấm vùng cao 2026!", "", "Nhờ sự giúp đỡ của ABC, 100 chiếc áo ấm và 60", "chiếc chăn len đã được gửi đến các em nhỏ.", "", "#DongAmVungCao #WIGO"],
         photo="Ảnh trao quà tại điểm trường"),
    dict(key="qd-backdrop-giang-sinh", kind="benefit", draw="banner",
         line1="GIÁNG SINH ẤM ÁP 2026", line2="Quà và đêm hội cho 3 điểm trường", sponsor="QUỸ VÌ TRẺ EM", footer="Nhà tài trợ đồng hành"),
]


# --------------------------------------------------------------------------- kiểm tra + tạo ảnh

def save_png(img, key):
    buf = io.BytesIO()
    img.save(buf, "PNG", optimize=True)
    data = buf.getvalue()
    sha = hashlib.sha256(data).hexdigest()
    name = f"{sha}_{key}.png"
    (OUT / name).write_bytes(data)
    assert len(data) < 200 * 1024, f"{key}: {len(data) // 1024} KB, vượt 200 KB"
    return name, sha


def save_redacted(img, key, boxes):
    out = img.convert("RGB")
    d = ImageDraw.Draw(out)
    for x, y, w, h in boxes:
        d.rectangle((x, y, x + w, y + h), fill=(0, 0, 0))
    name = f"che_{key}.jpg"
    out.save(OUT / name, "JPEG", quality=85)
    assert (OUT / name).stat().st_size < 200 * 1024, name
    return name


def make_invoice(r):
    ms.compute(r)
    # kiểm tra theo InvoiceMath (1w29): thành tiền món, tạm tính, tổng
    for i in r["_items"]:
        assert i["qty"] * i["unit"] - sum(a for _, a in i["discounts"]) == i["line"], r["key"]
    counted = sum(a["amount"] for a in r["adjustments"] if not (a["kind"] == "tax" and a.get("included") is not False))
    assert r["_subtotal"] + counted == r["_total"], r["key"]
    LOG.clear()
    img = ms.draw_receipt(r)
    name, sha = save_png(img, r["key"])
    redacted = None
    prefixes = INVOICE_REDACT.get(r["key"])
    if prefixes:
        assert r["style"] not in ("hand",) and not r.get("photo"), r["key"]
        boxes = [[int(x - 8), int(y), int(w + 16), int(h)] for (text, x, y, w, h) in LOG if any(text.startswith(p) for p in prefixes)]
        assert boxes, f"không tìm thấy dòng cần che trong {r['key']}"
        redacted = {"file": save_redacted(img, r["key"], boxes), "boxes": boxes}
    printed_subtotal = r.get("print_subtotal", True)
    return {
        "key": r["key"], "kind": "invoice", "file": name, "fileName": r["key"] + ".png", "sha256": sha,
        "vendor": r["merchant"], "invoiceNumber": r["invoice"], "taxCode": r["_tax"], "symbol": r["_symbol"],
        "daysAgo": r["_days"], "time": r["time"], "printedDate": r["date"],
        "items": [{"name": i["name"], "quantity": i["qty"], "unitPrice": i["unit"],
                   "discounts": [{"label": l, "amount": a} for l, a in i["discounts"]],
                   "vatRate": i["vat"], "lineTotal": i["line"]} for i in r["_items"]],
        "adjustments": [{"kind": a["kind"], "label": a["label"], "amount": a["amount"], "rate": a.get("rate"),
                         "included": a.get("included")} for a in r["adjustments"]],
        "subtotal": r["_subtotal"] if printed_subtotal else None,
        "itemsSubtotal": r["_subtotal"], "total": r["_total"], "redacted": redacted,
    }


def make_transfer(t):
    img, boxes = draw_transfer(t)
    name, sha = save_png(img, t["key"])
    redacted = {"file": save_redacted(img, t["key"], boxes), "boxes": boxes} if t["redact"] else None
    return {
        "key": t["key"], "kind": t["kind"], "file": name, "fileName": t["key"] + ".png", "sha256": sha,
        "amount": t["amount"], "daysAgo": t["days"], "time": t["time"], "printedDate": iso(t["days"]),
        "from": t["from"], "to": t["to"], "bank": t["bank_to"], "toAccount": t["account"], "fromBank": t["bank"], "content": t["content"], "code": t["code"],
        "income": t["income"], "redacted": redacted,
    }


def make_benefit(b):
    img = draw_banner(b) if b["draw"] == "banner" else draw_post(b)
    name, sha = save_png(img, b["key"])
    return {"key": b["key"], "kind": "benefit", "file": name, "fileName": b["key"] + ".png", "sha256": sha, "redacted": None}


def main():
    random.seed(1136)
    OUT.mkdir(parents=True, exist_ok=True)
    for old in list(OUT.glob("*.png")) + list(OUT.glob("*.jpg")) + list(OUT.glob("manifest.json")):
        old.unlink()
    assets = [make_invoice(r) for r in INVOICES] + [make_transfer(t) for t in TRANSFERS] + [make_benefit(b) for b in BENEFITS]
    keys = [a["key"] for a in assets]
    assert len(keys) == len(set(keys)), "trùng khóa"
    manifest = {"anchor": ANCHOR.isoformat(), "assets": assets}
    (OUT / "manifest.json").write_text(json.dumps(manifest, ensure_ascii=False, indent=1) + "\n", encoding="utf-8")
    total = sum(f.stat().st_size for f in OUT.iterdir())
    print(f"Đã ghi {len(assets)} chứng từ ({sum(1 for a in assets if a['redacted'])} có bản che) vào {OUT} ({total // 1024} KB).")


if __name__ == "__main__":
    sys.exit(main())
