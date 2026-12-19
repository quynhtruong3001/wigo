"""Tính đáp án + vẽ 40 mẫu mới của bộ mẫu chuẩn (dữ liệu ở extra_samples.py). Toàn bộ dữ liệu là GIẢ."""
import math
import random
import unicodedata
from decimal import ROUND_HALF_UP, Decimal

from PIL import Image, ImageDraw, ImageFilter

from render_lib import Canvas2, Pic, apply_fx, font

GREY = (120, 125, 135)
GREEN = (0, 150, 80)


# --------------------------------------------------------------------------- tiện ích dữ liệu

def strip_accents(s):
    s = unicodedata.normalize("NFD", s.replace("đ", "d").replace("Đ", "D"))
    return "".join(ch for ch in s if unicodedata.category(ch) != "Mn")


def item(name, qty, unit, discounts=(), vat=None, qty_str=None, free=False, crossed=None):
    return {"name": name, "qty": qty, "unit": unit, "discounts": list(discounts), "vat": vat,
            "qty_str": qty_str, "free": free, "crossed": crossed}


def adj(kind, label, amount=None, rate=None, included=None, calc=None):
    a = {"kind": kind, "label": label, "amount": amount}
    if rate is not None:
        a["rate"] = rate
    if kind == "tax" and included is not None:
        a["included"] = included
    if calc:
        a["calc"] = calc
    return a


def vn(n):
    s = f"{abs(int(n)):,}".replace(",", ".")
    return ("-" if n < 0 else "") + s


def fm(n, mode="dot", total=False):
    """Định dạng tiền theo kiểu in trên hóa đơn: dot, comma, d, mix, k, en."""
    neg = "-" if n < 0 else ""
    a = abs(int(n))
    dot, comma = f"{a:,}".replace(",", "."), f"{a:,}"
    if mode == "dot":
        return neg + dot + (" đ" if total else "")
    if mode == "comma":
        return neg + comma + (" VND" if total else "")
    if mode == "d":
        return neg + dot + "đ"
    if mode == "mix":
        return neg + dot + (" ₫" if total else " VNĐ")
    if mode == "k":
        assert a % 1000 == 0, "giá kiểu k phải chẵn nghìn"
        return f"{neg}{a // 1000}k"
    if mode == "en":
        return neg + ("VND " + comma if total else comma)
    raise ValueError(mode)


MONTHS_EN = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"]


def date_text(iso, fmt, time=None):
    y, m, d = iso.split("-")
    if fmt == "dmy":
        s = f"{d}/{m}/{y}"
    elif fmt == "dmy2":
        s = f"{d}-{m}-{y[2:]}"
    elif fmt == "long":
        return f"Ngày {d} tháng {m} năm {y}"
    elif fmt == "iso":
        s = f"{y}-{m}-{d}"
    elif fmt == "en":
        s = f"{MONTHS_EN[int(m) - 1]} {d}, {y}"
    elif fmt == "dmy_short":
        s = f"{int(d)}/{int(m)}/{y}"
    else:
        raise ValueError(fmt)
    return s + (" " + time if time else "")


def _round(x):
    return int(Decimal(x).quantize(Decimal(1), rounding=ROUND_HALF_UP))


def _calc_amount(a, base, cum, items):
    rate = Decimal(a["rate"])
    c = a["calc"]
    if c == "sub":
        raw = Decimal(base) * rate / 100
    elif c == "cum":
        raw = Decimal(cum) * rate / 100
    elif c == "incl":
        raw = Decimal(base) * rate / (100 + rate)
    elif c == "vat_items":
        raw = Decimal(sum(i["line"] for i in items if i["vat"] == a["rate"])) * rate / 100
    else:
        raise ValueError(c)
    v = _round(raw)
    return -v if a["kind"] == "discount" else v


def compute2(r):
    """Tính từng món / tạm tính / điều chỉnh / tổng từ chính các số dùng để vẽ, rồi đối chiếu với `total` nhập tay."""
    key = r["key"]
    items = []
    for it in r["items"]:
        gross = Decimal(str(it["qty"])) * it["unit"]
        assert gross == gross.to_integral_value(), f"{key}: {it['name']} không ra số nguyên"
        line = int(gross) - sum(a for _, a in it["discounts"])
        items.append({**it, "line": line})
    base = sum(i["line"] for i in items) if items else r["base_fixed"]
    cum = base
    for a in r["adjustments"]:
        if a.get("calc"):
            calc = _calc_amount(a, base, cum, items)
            assert a["amount"] is None or a["amount"] == calc, f"{key}: {a['label']} {a['amount']} != {calc}"
            a["amount"] = calc
        assert a["amount"] is not None, f"{key}: {a['label']} thiếu số tiền"
        if a["kind"] == "discount":
            assert a["amount"] < 0, key
        if a["kind"] in ("fee", "tax"):
            assert a["amount"] > 0, key
        if not (a["kind"] == "tax" and a.get("included") is not False):
            cum += a["amount"]
    assert cum == r["total"], f"{key}: tính ra {cum}, nhập tay {r['total']}"
    r["_items"], r["_subtotal"], r["_total"] = items, base, cum
    r["_print_sub"] = r.get("print_subtotal", True) and (bool(items) or r.get("base_fixed") is not None and r.get("show_base", True))
    return r


def num(q):
    q = Decimal(str(q))
    return int(q) if q == q.to_integral_value() else float(q)


def answer_new(r, sens):
    items = [{"name": i["name"], "quantity": num(i["qty"]), "unitPrice": i["unit"],
              "discounts": [{"label": l, "amount": a} for l, a in i["discounts"]], "lineTotal": i["line"]}
             for i in r["_items"]]
    adjs = [{k: v for k, v in a.items() if k != "calc"} for a in r["adjustments"]]
    discount = -sum(a["amount"] for a in adjs if a["kind"] == "discount")
    return {
        "key": r["key"], "file": r["key"] + ".png", "label": r["label"], "kind": r["kind"],
        "merchant": r["merchant"], "date": r["date"], "invoiceNumber": r.get("invoice"),
        "total": r["_total"], "subtotal": r["_subtotal"] if r["_print_sub"] else None,
        "discount": discount, "items": items, "adjustments": adjs, "note": r["note"], "sensitive": sens,
    }


# --------------------------------------------------------------------------- phiếu giấy

THEMES = {
    "thermal": dict(W=640, paper=(250, 250, 247), ink=(25, 25, 25), reg=("consola.ttf", 22), bold=("consolab.ttf", 22),
                    big=("consolab.ttf", 30), small=("consola.ttf", 19), dashed=True),
    "invoice": dict(W=840, paper=(255, 255, 255), ink=(15, 15, 60), reg=("arial.ttf", 22), bold=("arialbd.ttf", 22),
                    big=("arialbd.ttf", 28), small=("arial.ttf", 19), dashed=False),
    "shop": dict(W=780, paper=(255, 255, 255), ink=(35, 35, 35), reg=("arial.ttf", 23), bold=("arialbd.ttf", 23),
                 big=("arialbd.ttf", 30), small=("arial.ttf", 20), dashed=True),
    "plain": dict(W=700, paper=(255, 255, 255), ink=(20, 20, 20), reg=("arial.ttf", 25), bold=("arialbd.ttf", 25),
                  big=("arialbd.ttf", 32), small=("arial.ttf", 21), dashed=True),
    "serif": dict(W=760, paper=(253, 251, 244), ink=(30, 30, 30), reg=("times.ttf", 25), bold=("timesbd.ttf", 25),
                  big=("timesbd.ttf", 32), small=("times.ttf", 21), dashed=False),
    "tahoma": dict(W=680, paper=(255, 255, 252), ink=(30, 30, 30), reg=("tahoma.ttf", 22), bold=("tahomabd.ttf", 22),
                   big=("tahomabd.ttf", 29), small=("tahoma.ttf", 19), dashed=True),
}

LABELS = {
    "vi": dict(name="Tên hàng", amt="Thành tiền", sub="Tạm tính", total="TỔNG CỘNG", thanks="Cảm ơn quý khách!",
               inv="Số HĐ", date="Ngày", vat_in="Trong đó VAT {r}%", buyer="Người mua hàng", seller="Người bán hàng", free="Tặng"),
    "en": dict(name="Item", amt="Amount", sub="Subtotal", total="TOTAL", thanks="Thank you!", inv="Receipt No",
               date="Date", vat_in="Incl. VAT {r}%", buyer="Customer", seller="Cashier", free="Free"),
    "mix": dict(name="Item", amt="Thành tiền", sub="Tạm tính", total="TOTAL", thanks="Cảm ơn / Thank you!",
                inv="Số HĐ / Inv", date="Ngày / Date", vat_in="Trong đó VAT {r}%", buyer="Người mua", seller="Cashier", free="Free"),
}


def render_paper(r):
    th = THEMES[r.get("style", "thermal")]
    fs = r.get("fs", 1.0)
    W = r.get("W", th["W"])
    reg, bold, big, small = (font(th[k][0], th[k][1] * fs) for k in ("reg", "bold", "big", "small"))
    lang = r.get("lang", "vi")
    T = strip_accents if lang == "ascii" else (lambda s: s)
    L = {k: T(v) for k, v in LABELS["vi" if lang == "ascii" else lang].items()}
    mode = r.get("money", "dot")
    margin = int(36 * fs) if fs < 1 else 36
    c = Canvas2(W, th["paper"], th["ink"], reg, bold, margin=margin, seed=r["key"])

    def money(n, total=False):
        return fm(n, mode, total)

    c.center(T(r["title"]), big)
    if r.get("sub"):
        c.center(T(r["sub"]), small)
    header_txt = []
    for h in r.get("header", []):
        txt, kind = (h, None) if isinstance(h, str) else h
        header_txt.append(txt)
        c.center(T(txt), small, kind=kind)
    if r.get("invoice") and not any(r["invoice"] in t for t in header_txt):
        c.center(f"{L['inv']}: {r['invoice']}", small)
    dtxt = date_text(r["date"], r.get("date_fmt", "dmy"), r.get("time"))
    date_line = T(dtxt) if r.get("date_fmt") == "long" else f"{L['date']}: {T(dtxt)}"
    if r.get("date_place", "top") == "top":
        c.center(date_line, small)
    for label, value, kind in r.get("info", []):
        c.kv(T(label), T(value), small, kind=kind)
    c.space(6)
    c.rule(dashed=th["dashed"])

    items = r["_items"]
    if items:
        if r.get("two_col"):
            colw = (W - 3 * margin) // 2
            half = math.ceil(len(items) / 2)
            c.row(L["name"], L["amt"], bold)
            c.rule()
            for k in range(half):
                y0 = c.y
                bottoms = []
                for col, idx in ((0, k), (1, k + half)):
                    if idx >= len(items):
                        continue
                    i = items[idx]
                    x0 = margin + col * (colw + margin)
                    x1 = x0 + colw
                    c.y = y0
                    assert c.tw(T(i["name"]), reg) < colw, i["name"]
                    c.put(x0, c.y, T(i["name"]), reg)
                    c.y += c.hgt(reg)
                    qtxt = f"{i['qty_str'] or i['qty']} x {money(i['unit'])}"
                    c.row("   " + qtxt, money(i["line"]), small, x0=x0, x1=x1)
                    bottoms.append(c.y)
                c.y = max(bottoms) + 4
        else:
            c.row(L["name"], L["amt"], bold)
            c.rule()
            for i in items:
                name = T(i["name"])
                line = L["free"] if i["free"] else money(i["line"])
                qtxt = f"{i['qty_str'] or i['qty']} x {money(i['unit'])}" + (f"  (VAT {i['vat']}%)" if i["vat"] else "")
                if r.get("dense"):
                    qcol = c.w - margin - c.tw("00.000.000", reg) - 16
                    assert c.tw(name, reg) + 10 < qcol - c.tw(qtxt, small), f"món quá dài: {name}"
                    c.put(margin, c.y, name, reg)
                    c.put(qcol - c.tw(qtxt, small), c.y + 2, qtxt, small)
                    c.put(c.w - margin - c.tw(line, reg), c.y, line, reg)
                    c.y += c.hgt(reg) - 2
                    continue
                c.left(name, reg)
                c.row("   " + qtxt, line, reg)
                for label, amount in i["discounts"]:
                    c.row(f"   {T(label)}", money(-amount), small)
        c.rule()

    sub_label = T(r.get("subtotal_label", L["sub"]))
    if r["_print_sub"]:
        c.row(sub_label, money(r["_subtotal"]), reg)
    for a in r["adjustments"]:
        if r.get("vat_after") and a["kind"] == "tax" and a.get("included"):
            continue
        c.row(T(a["label"]), money(a["amount"]), reg)
    c.rule(dashed=False)
    c.row(T(r.get("total_label", L["total"])), money(r["_total"], True), big, rf=big)
    c.space(4)
    if r.get("vat_after"):
        for a in r["adjustments"]:
            if a["kind"] == "tax" and a.get("included"):
                c.row(L["vat_in"].format(r=a["rate"]), money(a["amount"]), small)
    c.space(8)
    for line in r.get("tail", []):
        if isinstance(line, str):
            c.left(T(line), small)
        else:
            label, value, kind = line
            c.kv(T(label), T(value), small, kind=kind)
    if r.get("date_place") == "bottom":
        c.center(date_line, small)
    for f_ in r.get("footer", []):
        txt, kind = (f_, None) if isinstance(f_, str) else f_
        c.center(T(txt), small, kind=kind)
    if r.get("qr"):
        c.space(8)
        size = 150
        c.qr(r["qr"], size, (W - size) / 2, c.y)
        c.y += size + 10
    if r.get("sig"):
        c.space(8)
        c.row(T(r["sig"][0]), T(r["sig"][1]), small)
        c.scribble(margin + 14, c.y, 170, 52)
        c.space(64)
    elif r.get("style") == "invoice":
        c.space(10)
        c.row(L["buyer"], L["seller"], small)
    if not r.get("no_thanks"):
        c.center(L["thanks"], small)
    return c.crop()


def render_hand(r):
    h = r["hand"]
    reg = font(h["font"], h["size"])
    bold = font(h["font"], h["size"] + 5)
    big = font(h["font"], h["size"] + 10)
    W = h.get("W", 640)
    c = Canvas2(W, h["paper"], h["ink"], reg, bold, margin=40, seed=r["key"])
    c.strict = True
    rng = c.rng
    jit = lambda: rng.randint(-2, 2)  # noqa: E731
    for ln in r["lines"]:
        kind = ln.get("kind")
        if "label" in ln:
            c.kv(ln["label"], ln["t"], reg, kind=kind, dy=jit())
        elif ln.get("align") == "center":
            c.center(ln["t"], big if ln.get("big") else reg, kind=kind, dy=jit())
        else:
            c.left(ln["t"], reg, kind=kind, dy=jit())
    c.space(6)
    c.rule()
    for i in r["_items"]:
        line = vn(i["line"])
        qtxt = f"{i['qty']} x {vn(i['unit'])}"
        c.put(c.m, c.y + jit(), i["name"], reg)
        c.put(W * 0.31, c.y + jit(), qtxt, reg)
        lx = W - c.m - c.tw(line, reg)
        c.put(lx, c.y + jit(), line, reg)
        if i.get("crossed"):
            old = i["crossed"]
            ox = lx - c.tw(old, reg) - 22
            c.put(ox, c.y, old, reg)
            hh = c.hgt(reg) - 8
            c.d.line((ox - 4, c.y + hh * 0.62, ox + c.tw(old, reg) + 4, c.y + hh * 0.38), fill=h["ink"], width=3)
            c.d.line((ox - 2, c.y + hh * 0.35, ox + c.tw(old, reg) + 2, c.y + hh * 0.7), fill=h["ink"], width=2)
        c.y += c.hgt(reg) + 6
    if r["_items"]:
        c.rule()
    c.row(r["total_label"], f"{vn(r['_total'])} đ", big, rf=big, dy=jit())
    c.space(10)
    for ln in r.get("tail", []):
        label, value, kind = ln
        c.kv(label, value, reg, kind=kind, dy=jit())
    if r.get("sig"):
        c.space(6)
        c.put(c.m, c.y, r["sig"], reg)
        c.scribble(c.m + c.tw(r["sig"], reg) + 14, c.y - 8, 170, 56, color=h["ink"])
        c.space(60)
    pic = c.crop()
    d = ImageDraw.Draw(pic.img)
    if h.get("lined", True):
        for y in range(70, pic.img.height, 44):
            d.line((0, y, pic.img.width, y), fill=(205, 215, 235), width=1)
    pic.img = pic.img.filter(ImageFilter.GaussianBlur(0.4))
    return pic


# --------------------------------------------------------------------------- màn hình điện thoại

def card(c, fn, pad=16, fill=(255, 255, 255), radius=16, gap=14):
    scratch = Canvas2(c.w, fill, c.ink, c.reg, c.bold, margin=c.m, height=3000)
    scratch.y = 0
    fn(scratch)
    h = scratch.y
    y0 = c.y
    c.d.rounded_rectangle((12, y0, c.w - 12, y0 + h + 2 * pad), radius, fill=fill)
    c.y = y0 + pad
    fn(c)
    c.y = y0 + h + 2 * pad + gap


def status_bar(c, time_txt, dark=False):
    col = (240, 240, 240) if dark else (30, 30, 30)
    c.put(24, 10, time_txt, font("segoeuib.ttf", 18), fill=col)
    x = c.w - 70
    c.d.rounded_rectangle((x, 14, x + 36, 30), 3, outline=col, width=2)
    c.d.rectangle((x + 3, 17, x + 26, 27), fill=col)
    c.d.rectangle((x + 37, 19, x + 40, 25), fill=col)
    for i in range(4):
        c.d.rectangle((c.w - 130 + i * 8, 28 - (i + 1) * 4, c.w - 125 + i * 8, 28), fill=col)
    c.y = 46


def app_header(c, title, fill=(255, 255, 255), ink=(30, 30, 30)):
    c.d.rectangle((0, c.y, c.w, c.y + 58), fill=fill)
    c.d.line((28, c.y + 29, 40, c.y + 17), fill=ink, width=3)
    c.d.line((28, c.y + 29, 40, c.y + 41), fill=ink, width=3)
    f = font("segoeuib.ttf", 24)
    c.put((c.w - c.tw(title, f)) / 2, c.y + 12, title, f, fill=ink)
    c.y += 70


def phone_fonts():
    return (font("segoeui.ttf", 22), font("segoeuib.ttf", 22), font("segoeui.ttf", 18), font("segoeuib.ttf", 30))


def render_grab(r):
    reg, bold, small, big = phone_fonts()
    c = Canvas2(540, (244, 245, 247), (30, 30, 30), reg, bold, margin=34, seed=r["key"])
    status_bar(c, r["clock"])
    app_header(c, "Chi tiết đơn hàng")
    items = r["_items"]

    def shop(s):
        s.left(r["title"], big)
        s.left(r["sub"], small, fill=GREY)
        s.left("Mã đơn: " + r["invoice"], small, fill=GREY)
        s.left(date_text(r["date"], "dmy", r["time"]), small, fill=GREY)
    card(c, shop)

    def lines(s):
        for i in items:
            s.row(f"{i['qty']}x  {i['name']}", fm(i["line"], "d"), reg)
        s.rule()
        s.row("Tạm tính", fm(r["_subtotal"], "d"), reg)
        for a in r["adjustments"]:
            s.row(a["label"], fm(a["amount"], "d"), reg, rfill=GREEN if a["amount"] < 0 else None)
        s.rule(dashed=False)
        s.row("Tổng thanh toán", fm(r["_total"], "d"), bold, rf=big)
    card(c, lines)

    def delivery(s):
        s.left("Giao đến", bold)
        for text, kind in r["delivery"]:
            s.left(text, reg, kind=kind)
    card(c, delivery)
    c.d.rounded_rectangle((20, c.y + 4, c.w - 20, c.y + 58), 12, fill=(0, 160, 90))
    txt = "Đặt lại đơn này"
    c.put((c.w - c.tw(txt, bold)) / 2, c.y + 15, txt, bold, fill=(255, 255, 255))
    c.y += 70
    return c.crop(bottom_margin=10)


def render_tmdt(r):
    reg, bold, small, big = phone_fonts()
    c = Canvas2(540, (244, 245, 247), (30, 30, 30), reg, bold, margin=34, seed=r["key"])
    status_bar(c, r["clock"])
    app_header(c, "Thông tin đơn hàng")
    c.d.rectangle((0, c.y - 12, c.w, c.y + 50), fill=(255, 112, 67))
    c.put(34, c.y + 6, "Đơn hàng đã hoàn thành", bold, fill=(255, 255, 255))
    c.y += 62

    def addr(s):
        s.left("Địa chỉ nhận hàng", bold)
        for text, kind in r["delivery"]:
            s.left(text, reg, kind=kind)
    card(c, addr)
    palette = [(255, 205, 178), (181, 228, 140), (160, 196, 255), (255, 214, 165)]

    def products(s):
        s.left(r["sub"], bold)
        for n, i in enumerate(r["_items"]):
            y0 = s.y
            s.d.rounded_rectangle((34, y0 + 4, 106, y0 + 76), 10, fill=palette[n % 4])
            s.put(58, y0 + 20, i["name"][0], big, fill=(255, 255, 255))
            s.put(124, y0 + 4, i["name"], reg)
            s.put(124, y0 + 34, f"x{i['qty']}", small, fill=GREY)
            pr = fm(i["unit"], "d")
            s.put(s.w - 34 - s.tw(pr, reg), y0 + 4, pr, reg)
            s.y = y0 + 64
            for label, amount in i["discounts"]:
                s.put(124, s.y, label, small, fill=GREEN)
                s.put(s.w - 34 - s.tw(fm(-amount, "d"), small), s.y, fm(-amount, "d"), small, fill=GREEN)
                s.y += 26
            s.y = max(s.y, y0 + 84)
    card(c, products)

    def pay(s):
        s.row("Tổng tiền hàng", fm(r["_subtotal"], "d"), reg)
        for a in r["adjustments"]:
            s.row(a["label"], fm(a["amount"], "d"), reg, rfill=GREEN if a["amount"] < 0 else None)
        s.rule(dashed=False)
        s.row("Thành tiền", fm(r["_total"], "d"), bold, rf=big)
        s.left("Mã đơn hàng: " + r["invoice"], small, fill=GREY)
        s.left("Đặt lúc: " + date_text(r["date"], "dmy", r["time"]), small, fill=GREY)
    card(c, pay)
    return c.crop(bottom_margin=10)


def render_taxi(r):
    reg, bold, small, big = phone_fonts()
    c = Canvas2(540, (244, 245, 247), (30, 30, 30), reg, bold, margin=34, seed=r["key"])
    status_bar(c, r["clock"])
    app_header(c, "Chuyến đi hoàn thành")
    rng = c.rng
    c.d.rectangle((12, c.y, c.w - 12, c.y + 190), fill=(222, 234, 222))
    for _ in range(9):
        x = rng.randint(12, c.w - 60)
        c.d.line((x, c.y, x + rng.randint(-60, 60), c.y + 190), fill=(255, 255, 255), width=8)
    route = [(70, c.y + 150), (170, c.y + 110), (260, c.y + 120), (340, c.y + 60), (450, c.y + 40)]
    c.d.line(route, fill=(0, 120, 255), width=6, joint="curve")
    c.d.ellipse((route[0][0] - 9, route[0][1] - 9, route[0][0] + 9, route[0][1] + 9), fill=(0, 160, 90))
    c.d.ellipse((route[-1][0] - 9, route[-1][1] - 9, route[-1][0] + 9, route[-1][1] + 9), fill=(230, 60, 60))
    c.y += 204

    def trip(s):
        s.left(r["title"], bold)
        s.left(date_text(r["date"], "dmy", r["time"]) + " · Mã chuyến " + r["invoice"], small, fill=GREY)
        s.kv("Điểm đón: ", r["pickup"][0], small, kind=r["pickup"][1])
        s.kv("Điểm đến: ", r["dropoff"], small)
    card(c, trip)

    def fare(s):
        s.row("Cước chuyến đi", fm(r["_subtotal"], "d"), reg)
        for a in r["adjustments"]:
            s.row(a["label"], fm(a["amount"], "d"), reg, rfill=GREEN if a["amount"] < 0 else None)
        s.rule(dashed=False)
        s.row("Tổng cộng", fm(r["_total"], "d"), bold, rf=big)
        s.left("Thanh toán: Tiền mặt", small, fill=GREY)
    card(c, fare)

    def driver(s):
        s.kv("Tài xế: ", r["driver"][0], reg, kind="person_name")
        s.kv("Điện thoại: ", r["driver"][1], reg, kind="phone")
        s.left("Biển số: 51B-123.45", small, fill=GREY)
    card(c, driver)
    return c.crop(bottom_margin=10)


def render_transfer(r):
    t = r["tf"]
    dark = t.get("dark", False)
    bg, cardc = ((16, 18, 26), (30, 34, 46)) if dark else ((238, 243, 250), (255, 255, 255))
    ink, grey = ((236, 238, 244), (150, 156, 170)) if dark else ((30, 30, 30), GREY)
    reg, bold, small, big = phone_fonts()
    c = Canvas2(540, bg, ink, reg, bold, margin=34, seed=r["key"])
    status_bar(c, t["clock"], dark)
    # tiêu đề ngân hàng / ví (tên và logo giả)
    c.d.ellipse((30, c.y + 4, 74, c.y + 48), fill=t["color"])
    sf = font("segoeuib.ttf", 17)
    c.put(52 - c.tw(t["short"], sf) / 2, c.y + 17, t["short"], sf, fill=(255, 255, 255))
    c.put(86, c.y + 10, t["bank"], bold, fill=ink)
    c.y += 70
    top = c.y
    # dấu tích thành công
    cx, cy = c.w // 2, c.y + 40
    c.d.ellipse((cx - 36, cy - 36, cx + 36, cy + 36), fill=(0, 170, 100))
    c.d.line((cx - 16, cy + 2, cx - 4, cy + 14, cx + 18, cy - 12), fill=(255, 255, 255), width=7, joint="curve")
    c.y += 94
    c.center(t["title"], bold)
    c.center(t["amount_text"], big)
    if t.get("words"):
        wf = font("segoeuii.ttf", 18)
        c.center(t["words"], wf, dy=0)
    c.center(t["when"], small)
    c.space(14)
    marks = {"top": top}
    if t.get("qr"):
        c.qr(t["qr"], 170, (c.w - 170) / 2, c.y)
        c.y += 184
    rows = t["rows"]

    def body(s):
        for label, value, kind in rows:
            vf = bold if label in ("Số tiền", "Tổng trừ", "Phí giao dịch") else reg
            s.row(label, value, small, rkind=kind, rf=vf, lfill=grey, rfill=ink)
    card(c, body, fill=cardc)
    marks["end"] = c.y
    if not t.get("crop"):
        for text in ("Lưu ảnh", "Chia sẻ"):
            pass
        bx = 34
        for text in ("Lưu ảnh", "Chia sẻ"):
            c.d.rounded_rectangle((bx, c.y + 6, bx + 226, c.y + 56), 12, outline=t["color"], width=2)
            c.put(bx + (226 - c.tw(text, bold)) / 2, c.y + 16, text, bold, fill=t["color"])
            bx += 246
        c.y += 80
    pic = c.crop(bottom_margin=10)
    if t.get("crop"):
        pic.crop(0, int(marks["top"] + 56), pic.img.width, int(marks["end"] - 40))
    return pic


# --------------------------------------------------------------------------- bố cục ảnh chụp đặc biệt

def _wood(w, h, rng):
    img = Image.new("RGB", (w, h), (172, 128, 88))
    d = ImageDraw.Draw(img)
    for y in range(0, h, 7):
        shade = rng.randint(-14, 14)
        d.line((0, y, w, y + rng.randint(-3, 3)), fill=(172 + shade, 128 + shade, 88 + shade), width=3)
    return img


def render_two(r):
    front = render_paper(r)
    back = r["back"]
    compute2(back)
    back_pic = render_paper(back)
    front.rotate(5, None)
    back_pic.rotate(-9, None)
    rng = random.Random(r["key"])
    W = back_pic.img.width + front.img.width - 150
    H = max(front.img.height, back_pic.img.height) + 160
    table = _wood(W, H, rng)
    placed = back_pic.place(table, 20, 60)
    # nền mới là ảnh đã có tờ phía sau; tờ phía trước dán lên trên và che một phần
    placed_img = placed.img
    out = front.place(placed_img, back_pic.img.width - 220, 30)
    out.boxes = out.boxes  # chỉ hộp của tờ phía trước (tờ sau không có thông tin nhạy cảm)
    return out


def render_cloth(r):
    pic = render_paper(r)
    rng = random.Random(r["key"])
    pic.rotate(5, None)
    W, H = pic.img.width + 220, pic.img.height + 160
    cloth = Image.new("RGB", (W, H), (240, 236, 230))
    d = ImageDraw.Draw(cloth)
    sq = 46
    for gx in range(0, W // sq + 1):
        for gy in range(0, H // sq + 1):
            if (gx + gy) % 2 == 0:
                d.rectangle((gx * sq, gy * sq, (gx + 1) * sq, (gy + 1) * sq), fill=(196, 60, 60))
    cloth = cloth.filter(ImageFilter.GaussianBlur(0.8))
    out = pic.place(cloth, 110, 70)
    return out
