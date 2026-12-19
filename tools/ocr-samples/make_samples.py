#!/usr/bin/env python3
"""Sinh bộ hóa đơn mẫu chuẩn cho /OcrLab (dữ liệu tổng hợp, không có dữ liệu cá nhân).

Chạy:  python tools/ocr-samples/make_samples.py
Ghi ảnh PNG và answers.json vào OcrSamples/standard/ (tính từ thư mục gốc repo), ghi đè file cũ.
Đáp án được tính từ chính các con số dùng để vẽ ảnh; script dừng ngay nếu số liệu không khớp.

Quy ước dấu giống Models/InvoiceAdjustment.cs và Services/Rules/InvoiceMath.cs:
- giảm giá: số âm; phí và thuế cộng thêm: số dương; làm tròn / tip: kind "other", có dấu.
- thuế: included=false là VAT cộng thêm vào tổng; included=true là VAT đã nằm trong giá (dòng thông tin,
  số tiền dương, KHÔNG cộng vào tổng).
Bộ mẫu gồm 11 mẫu gốc (RECEIPTS, vẽ bằng draw_receipt) và 40 mẫu mới (extra_samples.py, vẽ bằng sample_render.py /
render_lib.py). Mỗi đáp án có thêm `discount` (= −Σ dòng giảm giá cấp hóa đơn, dương) và `sensitive` (các vùng nhạy cảm
chuẩn hóa 0..1 trên ảnh PNG cuối cùng; [] = ảnh không có thông tin nhạy cảm).
Phụ thuộc: Pillow (bắt buộc); thư viện `qrcode` (tùy chọn, thiếu thì vẽ khối giống QR); font Windows trong C:/Windows/Fonts.
"""
import json
import random
import sys
from pathlib import Path

from PIL import Image, ImageDraw, ImageEnhance, ImageFilter, ImageFont

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "OcrSamples" / "standard"
FONTS = Path("C:/Windows/Fonts")


def font(name, size):
    return ImageFont.truetype(str(FONTS / name), size)


def vn(n):
    """Số nguyên kiểu Việt Nam: 181.440, -20.000."""
    s = f"{abs(int(n)):,}".replace(",", ".")
    return ("-" if n < 0 else "") + s


def money(n):
    return vn(n) + " đ"


def vi_date(iso):
    y, m, d = iso.split("-")
    return f"{d}/{m}/{y}"


# --------------------------------------------------------------------------- dữ liệu

def item(name, qty, unit, discounts=(), vat=None):
    return {"name": name, "qty": qty, "unit": unit, "discounts": list(discounts), "vat": vat}


def adj(kind, label, amount, rate=None, included=None):
    a = {"kind": kind, "label": label, "amount": amount}
    if rate is not None:
        a["rate"] = rate
    if kind == "tax" and included is not None:
        a["included"] = included
    return a


RECEIPTS = [
    dict(
        key="shopee-nhieu-voucher", label="Shopee: voucher shop + voucher Shopee + freeship",
        kind="in", style="shop", merchant="Phụ Kiện Điện Thoại Minh Phát", date="2026-11-14", time="19:42",
        invoice=None, title="Phụ Kiện Điện Thoại Minh Phát", sub="Mua trên Shopee · Chi tiết đơn hàng",
        header=["Mã đơn hàng: 2611148K3QX7M2"],
        items=[item("Ốp lưng điện thoại silicon", 1, 89000),
               item("Cáp sạc nhanh Type-C 1m", 2, 45000),
               item("Miếng dán cường lực", 1, 35000)],
        adjustments=[adj("discount", "Voucher của Shop", -20000),
                     adj("discount", "Voucher Shopee", -30000),
                     adj("fee", "Phí vận chuyển", 32500),
                     adj("discount", "Voucher Freeship", -25000)],
        note="Ba loại voucher và phí vận chuyển nằm riêng; model phải giữ đủ 4 dòng điều chỉnh.",
    ),
    dict(
        key="nha-hang-phi-vat", label="Nhà hàng: phí dịch vụ 5% + VAT 8%",
        kind="in", style="thermal", merchant="Nhà hàng Sen Vàng", date="2026-11-20", time="20:15",
        invoice="0000123", title="NHÀ HÀNG SEN VÀNG", sub="45 Nguyễn Huệ, Quận 1, TP.HCM",
        header=["Bàn: 12   Thu ngân: Lan"],
        items=[item("Gỏi cuốn tôm thịt", 2, 30000),
               item("Cơm chiên hải sản", 1, 55000),
               item("Nước chanh", 2, 15000),
               item("Trà đá", 1, 15000)],
        adjustments=[adj("fee", "Phí dịch vụ 5%", 8000, rate=5),
                     adj("tax", "VAT 8%", 13440, rate=8, included=False)],
        note="VAT 8% tính trên tạm tính cộng phí dịch vụ, cộng thêm vào tổng.",
        footer=["Giá chưa gồm VAT"],
    ),
    dict(
        key="gtgt-nhieu-thue-suat", label="Hóa đơn GTGT: VAT 8% và 10% tách hai dòng",
        kind="in", style="invoice", merchant="Công ty TNHH Thương mại Hòa Phát Đạt", date="2026-11-25", time=None,
        invoice="0004587", title="HÓA ĐƠN GIÁ TRỊ GIA TĂNG", sub="Công ty TNHH Thương mại Hòa Phát Đạt",
        header=["MST: 0312345678-001", "Địa chỉ: 27 Lê Lợi, Quận 1, TP.HCM", "Ký hiệu: 1C26TAA   Số: 0004587"],
        items=[item("Gạo ST25 túi 5kg", 2, 165000, vat=8),
               item("Dầu ăn 1 lít", 3, 58000, vat=8),
               item("Máy xay sinh tố", 1, 850000, vat=10),
               item("Ổ cắm điện 4 lỗ", 2, 120000, vat=10)],
        adjustments=[adj("tax", "Thuế GTGT 8%", 40320, rate=8, included=False),
                     adj("tax", "Thuế GTGT 10%", 109000, rate=10, included=False)],
        note="Hai mức thuế suất, hai dòng thuế cộng thêm.",
        subtotal_label="Cộng tiền hàng",
    ),
    dict(
        key="giam-tung-mon", label="Giảm giá từng món (không giảm toàn đơn)",
        kind="in", style="thermal", merchant="Cửa hàng Thời trang Bảo Anh", date="2026-11-08", time="15:30",
        invoice="HD-20871", title="THỜI TRANG BẢO ANH", sub="12 Trần Phú, Đà Nẵng",
        header=["Số HĐ: HD-20871"],
        items=[item("Áo thun nam cổ tròn", 2, 150000, [("Khuyến mãi", 20000)]),
               item("Quần short kaki", 1, 220000),
               item("Nón lưỡi trai", 1, 120000, [("Giảm giá", 30000)])],
        adjustments=[],
        note="Giảm giá nằm trong từng món, không có dòng điều chỉnh toàn đơn.",
        subtotal_label="Cộng tiền hàng",
    ),
    dict(
        key="giam-mon-va-giam-tong", label="Giảm giá từng món + giảm giá toàn đơn",
        kind="in", style="thermal", merchant="Cửa hàng Tiện lợi Hoa Mai", date="2026-11-12", time="09:05",
        invoice="0056012", title="TIỆN LỢI HOA MAI", sub="88 Hai Bà Trưng, Hà Nội",
        header=["Số HĐ: 0056012", "Khách hàng thành viên"],
        items=[item("Sữa tươi 1 lít", 4, 32000, [("Mua 4 giảm 8.000", 8000)]),
               item("Bánh mì sandwich", 3, 15000),
               item("Phô mai lát", 2, 45000)],
        adjustments=[adj("discount", "Giảm 10% thành viên", -25500, rate=10)],
        note="Có cả giảm giá món (8.000) và giảm giá toàn đơn (25.500).",
    ),
    dict(
        key="sieu-thi-lam-tron", label="Siêu thị: VAT đã gồm trong giá + làm tròn",
        kind="in", style="thermal", merchant="Siêu thị Co.op Smart", date="2026-11-17", time="18:20",
        invoice="0098231", title="SIÊU THỊ CO.OP SMART", sub="CN Quận 7, TP.HCM",
        header=["Số HĐ: 0098231"],
        items=[item("Trứng gà vỉ 10 quả", 2, 34000),
               item("Rau muống bó", 3, 12000),
               item("Nước mắm Nam Ngư", 1, 48300)],
        adjustments=[adj("tax", "VAT 8% (đã gồm trong giá)", 11281, rate=8, included=True),
                     adj("other", "Làm tròn", -300)],
        note="Dòng VAT chỉ để tham khảo (đã gồm trong giá), không cộng vào tổng; làm tròn -300.",
        footer=["Giá đã gồm VAT"],
        vat_line_after_total=True,
    ),
    dict(
        key="bill-viet-tay", label="Bill viết tay, không điều chỉnh",
        kind="viet-tay", style="hand", merchant="Quán Cà Phê Góc Phố", date="2026-11-05", time=None,
        invoice=None, title="Quán Cà Phê Góc Phố", sub="",
        header=["Ngày 05/11/2026"],
        items=[item("Cà phê sữa", 2, 25000),
               item("Bánh flan", 1, 18000),
               item("Sinh tố bơ", 1, 35000)],
        adjustments=[],
        note="Chữ viết tay, hơi nghiêng, không tạm tính.",
        print_subtotal=False,
    ),
    dict(
        key="giao-do-an-phi", label="Giao đồ ăn: phí giao, phí đóng gói, mã giảm giá",
        kind="in", style="shop", merchant="Cơm Gà Hải Nam (qua ứng dụng giao đồ ăn)", date="2026-11-22", time="12:08",
        invoice=None, title="Cơm Gà Hải Nam", sub="Đơn giao đồ ăn · Chi tiết thanh toán",
        header=["Mã đơn: GF-7731904"],
        items=[item("Cơm gà xối mỡ", 2, 55000),
               item("Trà sữa trân châu", 1, 42000)],
        adjustments=[adj("fee", "Phí giao hàng", 15000),
                     adj("fee", "Phí đóng gói", 3000),
                     adj("discount", "Mã giảm giá GIAM30K", -30000)],
        note="Hai khoản phí cùng loại fee và một mã giảm giá.",
    ),
    dict(
        key="cafe-tip", label="Quán cà phê: có dòng tiền tip",
        kind="in", style="thermal", merchant="The Coffee Garden", date="2026-11-28", time="16:45",
        invoice="0003317", title="THE COFFEE GARDEN", sub="21 Pasteur, Quận 3, TP.HCM",
        header=["Số HĐ: 0003317"],
        items=[item("Cappuccino", 2, 55000),
               item("Bánh tiramisu", 1, 65000)],
        adjustments=[adj("other", "Tip", 20000)],
        note="Tip là kind other, số dương.",
    ),
    dict(
        key="khong-mon-chi-tong", label="Chỉ có tạm tính, giảm giá và tổng (không liệt kê món)",
        kind="in", style="plain", merchant="Phòng khám Nha khoa Nụ Cười", date="2026-11-30", time=None,
        invoice="PT-0192", title="NHA KHOA NỤ CƯỜI", sub="Phiếu thu",
        header=["Số phiếu: PT-0192", "Nội dung: Điều trị nha khoa"],
        items=[],
        subtotal_fixed=500000,
        adjustments=[adj("discount", "Ưu đãi khách hàng cũ", -50000)],
        note="Không có dòng món: chỉ tạm tính, một dòng giảm giá, tổng.",
    ),
    dict(
        key="tap-hoa-mo", label="Ảnh chụp mờ, độ tương phản thấp",
        kind="in", style="thermal", merchant="Tạp hóa Bà Sáu", date="2026-11-03", time="07:50",
        invoice=None, title="TẠP HÓA BÀ SÁU", sub="Chợ Bến Thành",
        header=[],
        items=[item("Đường cát 1kg", 2, 24000),
               item("Mì gói", 6, 4500),
               item("Nước ngọt lon", 3, 11000, [("Khuyến mãi", 3000)])],
        adjustments=[],
        note="Ảnh chụp mờ nhẹ, hơi nghiêng, độ tương phản thấp.",
        photo=True,
    ),
]


# --------------------------------------------------------------------------- tính và kiểm tra

def compute(r):
    items = []
    for it in r["items"]:
        gross = it["qty"] * it["unit"]
        disc = sum(a for _, a in it["discounts"])
        line = gross - disc
        items.append({**it, "line": line})
    if r["items"]:
        subtotal = sum(i["line"] for i in items)
    else:
        subtotal = r["subtotal_fixed"]
    total = subtotal + sum(a["amount"] for a in r["adjustments"]
                           if not (a["kind"] == "tax" and a.get("included") is not False))
    r["_items"] = items
    r["_subtotal"] = subtotal
    r["_total"] = total
    where = r["key"]
    for i in items:
        assert i["qty"] * i["unit"] - sum(a for _, a in i["discounts"]) == i["line"], where
    if items:
        assert sum(i["line"] for i in items) == subtotal, where
    assert subtotal + sum(a["amount"] for a in r["adjustments"]
                          if not (a["kind"] == "tax" and a.get("included") is not False)) == total, where
    for a in r["adjustments"]:
        if a["kind"] == "discount":
            assert a["amount"] < 0, where
        if a["kind"] in ("fee", "tax"):
            assert a["amount"] > 0, where
    # kiểm tra riêng từng loại thuế/phí tính theo tỷ lệ
    if r["key"] == "nha-hang-phi-vat":
        service = round(subtotal * 5 / 100)
        assert service == 8000 and round((subtotal + service) * 8 / 100) == 13440, where
    if r["key"] == "gtgt-nhieu-thue-suat":
        for rate in (8, 10):
            base = sum(i["line"] for i in items if i["vat"] == rate)
            tax = [a for a in r["adjustments"] if a["kind"] == "tax" and a["rate"] == rate][0]
            assert round(base * rate / 100) == tax["amount"], (where, rate)
    if r["key"] == "sieu-thi-lam-tron":
        assert round(subtotal * 8 / 108) == 11281, where
    if r["key"] == "giam-mon-va-giam-tong":
        assert round((subtotal) * 10 / 100) == 25500, where
    return r


# --------------------------------------------------------------------------- vẽ ảnh

class Canvas:
    def __init__(self, width, paper, ink, regular, bold, margin=36):
        self.w = width
        self.m = margin
        self.img = Image.new("RGB", (width, 3200), paper)
        self.d = ImageDraw.Draw(self.img)
        self.ink = ink
        self.reg = regular
        self.bold = bold
        self.y = margin

    def height_of(self, f):
        b = f.getbbox("Ágy")
        return b[3] - b[1] + 8

    def center(self, text, f, jitter=0):
        w = self.d.textlength(text, font=f)
        self.d.text(((self.w - w) / 2, self.y + jitter), text, font=f, fill=self.ink)
        self.y += self.height_of(f)

    def left(self, text, f, x=None, jitter=0):
        self.d.text((x if x is not None else self.m, self.y + jitter), text, font=f, fill=self.ink)
        self.y += self.height_of(f)

    def row(self, left, right, f, x=None, jitter=0, advance=True, right_f=None):
        rf = right_f or f
        self.d.text((x if x is not None else self.m, self.y + jitter), left, font=f, fill=self.ink)
        w = self.d.textlength(right, font=rf)
        self.d.text((self.w - self.m - w, self.y + jitter), right, font=rf, fill=self.ink)
        if advance:
            self.y += self.height_of(f)

    def rule(self, dashed=True, gap=6):
        y = self.y + 6
        if dashed:
            x = self.m
            while x < self.w - self.m:
                self.d.line((x, y, min(x + 8, self.w - self.m), y), fill=self.ink, width=1)
                x += 8 + gap
        else:
            self.d.line((self.m, y, self.w - self.m, y), fill=self.ink, width=2)
        self.y += 16

    def space(self, n):
        self.y += n

    def crop(self):
        return self.img.crop((0, 0, self.w, self.y + self.m))


def fits(canvas, text, f, limit):
    assert canvas.d.textlength(text, font=f) <= limit, f"quá dài: {text!r}"


def draw_receipt(r):
    style = r["style"]
    rng = random.Random(r["key"])
    if style == "hand":
        W, paper, ink = 640, (252, 250, 240), (22, 32, 120)
        reg = font("Inkfree.ttf", 30)
        bold = font("Inkfree.ttf", 36)
        big = font("Inkfree.ttf", 40)
        small = reg
    elif style == "thermal":
        W, paper, ink = 640, (250, 250, 247), (25, 25, 25)
        reg = font("consola.ttf", 22)
        bold = font("consolab.ttf", 22)
        big = font("consolab.ttf", 30)
        small = font("consola.ttf", 19)
    elif style == "invoice":
        W, paper, ink = 840, (255, 255, 255), (15, 15, 60)
        reg = font("arial.ttf", 22)
        bold = font("arialbd.ttf", 22)
        big = font("arialbd.ttf", 28)
        small = font("arial.ttf", 19)
    elif style == "shop":
        W, paper, ink = 780, (255, 255, 255), (35, 35, 35)
        reg = font("arial.ttf", 23)
        bold = font("arialbd.ttf", 23)
        big = font("arialbd.ttf", 30)
        small = font("arial.ttf", 20)
    else:  # plain
        W, paper, ink = 700, (255, 255, 255), (20, 20, 20)
        reg = font("arial.ttf", 25)
        bold = font("arialbd.ttf", 25)
        big = font("arialbd.ttf", 32)
        small = font("arial.ttf", 21)
    c = Canvas(W, paper, ink, reg, bold)
    hand = style == "hand"
    jit = (lambda: rng.randint(-2, 2)) if hand else (lambda: 0)

    # đầu phiếu
    c.center(r["title"], big, jit())
    if r["sub"]:
        c.center(r["sub"], small, jit())
    for h in r["header"]:
        c.center(h, small, jit())
    if r["invoice"] and not any(r["invoice"] in h for h in r["header"]):
        c.center("Số HĐ: " + r["invoice"], small)
    when = vi_date(r["date"]) + (" " + r["time"] if r["time"] else "")
    if not hand:
        c.center("Ngày: " + when, small)
    c.space(6)
    c.rule(dashed=style != "invoice")

    items = r["_items"]
    if items:
        col = reg
        c.row("Tên hàng", "Thành tiền", bold)
        c.rule()
        limit = W - 2 * c.m - 200
        for i in items:
            fits(c, i["name"], col, limit)
            qty_txt = f"{i['qty']} x {vn(i['unit'])}" + (f"   (VAT {i['vat']}%)" if i["vat"] else "")
            if hand:
                j = jit()
                c.d.text((c.m, c.y + j), i["name"], font=col, fill=c.ink)
                c.d.text((W * 0.45, c.y + jit()), f"{i['qty']} x {vn(i['unit'])}", font=col, fill=c.ink)
                tw = c.d.textlength(vn(i["line"]), font=col)
                c.d.text((W - c.m - tw, c.y + jit()), vn(i["line"]), font=col, fill=c.ink)
                c.y += c.height_of(col) + 6
                continue
            c.left(i["name"], col)
            c.row("   " + qty_txt, vn(i["line"]), col)
            for label, amount in i["discounts"]:
                c.row(f"   {label}", vn(-amount), small)
        c.rule()

    # tạm tính, điều chỉnh, tổng
    sub_label = r.get("subtotal_label", "Tạm tính")
    if r.get("print_subtotal", True):
        c.row(sub_label, vn(r["_subtotal"]), reg)
    for a in r["adjustments"]:
        if r.get("vat_line_after_total") and a["kind"] == "tax" and a.get("included"):
            continue
        c.row(a["label"], vn(a["amount"]), reg)
    c.rule(dashed=False)
    c.row("Tổng tiền" if hand else "TỔNG CỘNG", money(r["_total"]), big, right_f=big)
    c.space(4)
    if r.get("vat_line_after_total"):
        for a in r["adjustments"]:
            if a["kind"] == "tax" and a.get("included"):
                c.row(f"Trong đó VAT {a['rate']}%", vn(a["amount"]), small)
    c.space(8)
    for f_ in r.get("footer", []):
        c.center(f_, small)
    if style != "invoice":
        c.center("Cảm ơn quý khách!" if not hand else "Cảm ơn!", small)
    else:
        c.space(10)
        c.row("Người mua hàng", "Người bán hàng", small)
    out = c.crop()

    if hand:
        d = ImageDraw.Draw(out)
        for y in range(70, out.height, 44):  # dòng kẻ ngang của giấy
            d.line((0, y, out.width, y), fill=(205, 215, 235), width=1)
        out = out.filter(ImageFilter.GaussianBlur(0.4))
        out = rotate_on_table(out, 2.0, (216, 210, 196))
    if r.get("photo"):
        out = ImageEnhance.Contrast(out).enhance(0.55)
        out = ImageEnhance.Brightness(out).enhance(0.92)
        out = out.filter(ImageFilter.GaussianBlur(1.3))
        out = add_noise(out, rng, 10)
        out = rotate_on_table(out, -1.6, (150, 145, 138))
    return out


def rotate_on_table(img, angle, table):
    padded = Image.new("RGB", (img.width + 60, img.height + 60), table)
    padded.paste(img, (30, 30))
    return padded.rotate(angle, expand=True, resample=Image.BICUBIC, fillcolor=table)


def add_noise(img, rng, amount):
    px = img.load()
    for _ in range(img.width * img.height // 18):
        x, y = rng.randrange(img.width), rng.randrange(img.height)
        n = rng.randint(-amount, amount)
        r_, g, b = px[x, y]
        px[x, y] = (max(0, min(255, r_ + n)), max(0, min(255, g + n)), max(0, min(255, b + n)))
    return img


# --------------------------------------------------------------------------- đáp án

def answer(r):
    discount = -sum(a["amount"] for a in r["adjustments"] if a["kind"] == "discount")
    items = [
        {"name": i["name"], "quantity": i["qty"], "unitPrice": i["unit"],
         "discounts": [{"label": l, "amount": a} for l, a in i["discounts"]],
         "lineTotal": i["line"]}
        for i in r["_items"]
    ]
    printed_subtotal = r.get("print_subtotal", True)
    return {
        "key": r["key"], "file": r["key"] + ".png", "label": r["label"], "kind": r["kind"],
        "merchant": r["merchant"], "date": r["date"], "invoiceNumber": r["invoice"],
        "total": r["_total"], "subtotal": r["_subtotal"] if printed_subtotal else None,
        "discount": discount, "items": items, "adjustments": r["adjustments"], "note": r["note"],
        "sensitive": [],
    }


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    random.seed(1129)
    OUT.mkdir(parents=True, exist_ok=True)
    for old in OUT.glob("*.png"):
        old.unlink()
    answers = []
    for r in RECEIPTS:
        compute(r)
        draw_receipt(r).save(OUT / (r["key"] + ".png"), optimize=True)
        answers.append(answer(r))
    from extra_samples import build_all
    new = build_all()
    for r, img, ans in new:
        img.save(OUT / (r["key"] + ".png"), optimize=True)
        answers.append(ans)
    for a in answers:
        assert len(a["label"]) <= 90, (a["key"], len(a["label"]))
        assert len(a["note"]) <= 480, (a["key"], len(a["note"]))
        assert a["kind"] in ("in", "viet-tay", "chuyen-khoan"), a["key"]
        assert isinstance(a["discount"], int) and a["discount"] >= 0, a["key"]
        for b in a["sensitive"]:
            assert 0 <= b["x"] <= 1 and 0 <= b["y"] <= 1 and b["w"] > 0 and b["h"] > 0, (a["key"], b)
            assert b["x"] + b["w"] <= 1.0001 and b["y"] + b["h"] <= 1.0001, (a["key"], b)
    assert len(new) == 40, len(new)
    assert sum(1 for _, _, a in new if a["sensitive"]) >= 25, "cần ít nhất 25 mẫu mới có thông tin nhạy cảm"
    keys = [a["key"] for a in answers]
    assert len(keys) == len(set(keys))
    (OUT / "answers.json").write_text(json.dumps(answers, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(len(answers))
    print(f"Đã ghi {len(answers)} ảnh và answers.json vào {OUT}")


if __name__ == "__main__":
    sys.exit(main())
