"""Thư viện vẽ cho bộ mẫu OCR: canvas có ghi vùng nhạy cảm, biến đổi ảnh kèm biến đổi tọa độ, hiệu ứng ảnh chụp.

Mọi dữ liệu là giả. Hộp nhạy cảm được ghi bằng pixel khi vẽ (từ `textbbox` của Pillow), mỗi phép biến đổi hình học
(đệm, xoay, phối cảnh, cắt) biến đổi luôn 4 góc của hộp; cuối cùng lấy hộp bao trục của 4 góc rồi chuẩn hóa về 0..1
theo kích thước ảnh PNG cuối cùng.
"""
import math
import random
from pathlib import Path

from PIL import Image, ImageDraw, ImageFilter, ImageFont, ImageEnhance

FONTS = Path("C:/Windows/Fonts")

SENSITIVE_KINDS = ("account_number", "phone", "id_number", "address", "email", "qr_code", "signature", "person_name")


def font(name, size):
    return ImageFont.truetype(str(FONTS / name), int(round(size)))


# --------------------------------------------------------------------------- hình học

def solve_homography(src, dst):
    """Ma trận 8 hệ số h sao cho (u,v) = ((h0 x+h1 y+h2)/d, (h3 x+h4 y+h5)/d), d = h6 x+h7 y+1; src,dst: 4 điểm."""
    a, b = [], []
    for (x, y), (u, v) in zip(src, dst):
        a.append([x, y, 1, 0, 0, 0, -u * x, -u * y]); b.append(u)
        a.append([0, 0, 0, x, y, 1, -v * x, -v * y]); b.append(v)
    n = 8
    for i in range(n):
        p = max(range(i, n), key=lambda r: abs(a[r][i]))
        a[i], a[p] = a[p], a[i]; b[i], b[p] = b[p], b[i]
        for r in range(n):
            if r != i:
                f = a[r][i] / a[i][i]
                a[r] = [x - f * y for x, y in zip(a[r], a[i])]
                b[r] -= f * b[i]
    return [b[i] / a[i][i] for i in range(n)]


def apply_h(h, x, y):
    d = h[6] * x + h[7] * y + 1
    return ((h[0] * x + h[1] * y + h[2]) / d, (h[3] * x + h[4] * y + h[5]) / d)


class Pic:
    """Ảnh + các hộp nhạy cảm (kind, 4 góc) cùng chịu mọi phép biến đổi."""

    def __init__(self, img, boxes):
        self.img = img
        self.boxes = list(boxes)

    def _map(self, fn):
        self.boxes = [(k, [fn(x, y) for x, y in pts]) for k, pts in self.boxes]

    def pad(self, left, top, right, bottom, color):
        out = Image.new("RGB", (self.img.width + left + right, self.img.height + top + bottom), color)
        out.paste(self.img, (left, top))
        self.img = out
        self._map(lambda x, y: (x + left, y + top))
        return self

    def rotate(self, angle, color):
        """Xoay ngược chiều kim đồng hồ `angle` độ, mở rộng khung; color=None thì nền trong suốt (RGBA)."""
        w, h = self.img.size
        src = self.img if color is not None else self.img.convert("RGBA")
        fill = color if color is not None else (0, 0, 0, 0)
        self.img = src.rotate(angle, expand=True, resample=Image.BICUBIC, fillcolor=fill)
        W, H = self.img.size
        th = math.radians(angle)
        c, s = math.cos(th), math.sin(th)
        self._map(lambda x, y: ((x - w / 2) * c + (y - h / 2) * s + W / 2, -(x - w / 2) * s + (y - h / 2) * c + H / 2))
        return self

    def perspective(self, dst_quad, size, color):
        """Đưa 4 góc ảnh (TL,TR,BR,BL) tới dst_quad trong khung `size`."""
        w, h = self.img.size
        corners = [(0, 0), (w, 0), (w, h), (0, h)]
        coeffs = solve_homography(dst_quad, corners)       # PIL cần ánh xạ ngược: đầu ra → đầu vào
        fwd = solve_homography(corners, dst_quad)
        self.img = self.img.transform(size, Image.PERSPECTIVE, coeffs, resample=Image.BICUBIC, fillcolor=color)
        self._map(lambda x, y: apply_h(fwd, x, y))
        return self

    def crop(self, x0, y0, x1, y1):
        self.img = self.img.crop((x0, y0, x1, y1))
        self._map(lambda x, y: (x - x0, y - y0))
        return self

    def place(self, bg, x, y, shadow=True):
        """Dán ảnh (RGBA) lên nền bg tại (x,y); trả về Pic mới có hộp đã dịch."""
        base = bg.copy().convert("RGBA")
        img = self.img if self.img.mode == "RGBA" else self.img.convert("RGBA")
        if shadow:
            sh = Image.new("RGBA", base.size, (0, 0, 0, 0))
            mask = img.getchannel("A").point(lambda v: int(v * 0.55))
            sh.paste((0, 0, 0, 255), (x + 8, y + 10), mask)
            sh = sh.filter(ImageFilter.GaussianBlur(7))
            base = Image.alpha_composite(base, sh)
        base.alpha_composite(img, (x, y))
        return Pic(base.convert("RGB"), [(k, [(px + x, py + y) for px, py in pts]) for k, pts in self.boxes])

    def result(self):
        """Danh sách {kind,x,y,w,h} chuẩn hóa 0..1 theo ảnh hiện tại (hộp bao trục của 4 góc)."""
        W, H = self.img.size
        out = []
        for kind, pts in self.boxes:
            assert kind in SENSITIVE_KINDS, kind
            x0, x1 = min(p[0] for p in pts), max(p[0] for p in pts)
            y0, y1 = min(p[1] for p in pts), max(p[1] for p in pts)
            assert x0 >= -0.5 and y0 >= -0.5 and x1 <= W + 0.5 and y1 <= H + 0.5, f"hộp {kind} nằm ngoài ảnh: {x0, y0, x1, y1} / {W, H}"
            x0, y0, x1, y1 = max(0, x0), max(0, y0), min(W, x1), min(H, y1)
            out.append({"kind": kind, "x": round(x0 / W, 4), "y": round(y0 / H, 4),
                        "w": round((x1 - x0) / W, 4), "h": round((y1 - y0) / H, 4)})
        return out


# --------------------------------------------------------------------------- canvas

_GLYPH_CACHE = {}


def has_glyph(f, ch):
    """Font có glyph thật cho ký tự (không rơi về ô vuông .notdef)? So mặt nạ với một ký tự chắc chắn không có."""
    key = (id(f), ch)
    if key not in _GLYPH_CACHE:
        _GLYPH_CACHE[key] = bytes(f.getmask(ch)) != bytes(f.getmask("\ue000"))
    return _GLYPH_CACHE[key]


class Canvas2:
    def __init__(self, width, paper, ink, regular, bold, margin=36, height=9000, seed="x"):
        self.w, self.m = width, margin
        self.img = Image.new("RGB", (width, height), paper)
        self.d = ImageDraw.Draw(self.img)
        self.ink, self.reg, self.bold = ink, regular, bold
        self.y = margin
        self.boxes = []
        self.rng = random.Random(seed)
        self.strict = False  # True: ném lỗi nếu font thiếu glyph (font chữ tay không đủ dấu tiếng Việt)

    def rec(self, kind, x0, y0, x1, y1):
        self.boxes.append((kind, [(x0, y0), (x1, y0), (x1, y1), (x0, y1)]))

    def put(self, x, y, s, f, fill=None, kind=None):
        assert x >= 0 and x + self.d.textlength(s, font=f) <= self.w, f"chữ tràn khung: {s!r}"
        if self.strict:
            missing = [ch for ch in s if not ch.isspace() and not has_glyph(f, ch)]
            assert not missing, f"font thiếu glyph {missing} trong {s!r}"
        self.d.text((x, y), s, font=f, fill=fill or self.ink)
        if kind:
            self.rec(kind, *self.d.textbbox((x, y), s, font=f))

    def tw(self, s, f):
        return self.d.textlength(s, font=f)

    def hgt(self, f):
        b = f.getbbox("Ágy")
        return b[3] - b[1] + 8

    def center(self, s, f, kind=None, dy=0):
        self.put((self.w - self.tw(s, f)) / 2, self.y + dy, s, f, kind=kind)
        self.y += self.hgt(f)

    def left(self, s, f, kind=None, x=None, dy=0, fill=None):
        self.put(self.m if x is None else x, self.y + dy, s, f, fill=fill, kind=kind)
        self.y += self.hgt(f)

    def kv(self, label, value, f, kind=None, x=None, dy=0):
        x0 = self.m if x is None else x
        self.put(x0, self.y + dy, label, f)
        self.put(x0 + self.tw(label, f), self.y + dy, value, f, kind=kind)
        self.y += self.hgt(f)

    def row(self, left, right, f, lkind=None, rkind=None, rf=None, x0=None, x1=None, dy=0, advance=True,
            lfill=None, rfill=None):
        rf = rf or f
        x0 = self.m if x0 is None else x0
        x1 = self.w - self.m if x1 is None else x1
        assert x0 + self.tw(left, f) + 6 < x1 - self.tw(right, rf), f"hai cột chồng nhau: {left!r} | {right!r}"
        self.put(x0, self.y + dy, left, f, fill=lfill, kind=lkind)
        self.put(x1 - self.tw(right, rf), self.y + dy, right, rf, fill=rfill, kind=rkind)
        if advance:
            self.y += self.hgt(f)

    def rule(self, dashed=True, gap=6, x0=None, x1=None):
        x0 = self.m if x0 is None else x0
        x1 = self.w - self.m if x1 is None else x1
        y = self.y + 6
        if dashed:
            x = x0
            while x < x1:
                self.d.line((x, y, min(x + 8, x1), y), fill=self.ink, width=1)
                x += 8 + gap
        else:
            self.d.line((x0, y, x1, y), fill=self.ink, width=2)
        self.y += 16

    def space(self, n):
        self.y += n

    def scribble(self, x, y, w, h, color=(20, 40, 140), kind="signature"):
        pts = []
        n = 34
        ph = self.rng.uniform(0, 3)
        for i in range(n):
            t = i / (n - 1)
            pts.append((x + t * w, y + h / 2 + math.sin(t * 11 + ph) * h * 0.36 + self.rng.uniform(-h * 0.1, h * 0.1)))
        self.d.line(pts, fill=color, width=3, joint="curve")
        under = [(x + w * 0.1, y + h * 0.88), (x + w * 0.95, y + h * 0.7)]
        self.d.line(under, fill=color, width=2)
        xs = [p[0] for p in pts + under]
        ys = [p[1] for p in pts + under]
        if kind:
            self.rec(kind, min(xs) - 2, min(ys) - 2, max(xs) + 2, max(ys) + 2)

    def qr(self, data, size, x, y, kind="qr_code"):
        try:
            import qrcode
            q = qrcode.QRCode(border=1, box_size=4, error_correction=qrcode.constants.ERROR_CORRECT_M)
            q.add_data(data)
            q.make(fit=True)
            im = q.make_image(fill_color="black", back_color="white").convert("RGB").resize((size, size), Image.NEAREST)
        except ImportError:  # không có thư viện qrcode: vẽ khối giống QR
            im = Image.new("RGB", (size, size), "white")
            dd = ImageDraw.Draw(im)
            n = 25
            cell = size / n
            r = random.Random(data)
            for i in range(n):
                for j in range(n):
                    if r.random() < 0.5:
                        dd.rectangle((i * cell, j * cell, (i + 1) * cell, (j + 1) * cell), fill="black")
            for ox, oy in ((0, 0), (n - 7, 0), (0, n - 7)):
                dd.rectangle((ox * cell, oy * cell, (ox + 7) * cell, (oy + 7) * cell), fill="white")
                dd.rectangle((ox * cell, oy * cell, (ox + 7) * cell - 1, (oy + 7) * cell - 1), outline="black", width=int(cell))
                dd.rectangle(((ox + 2) * cell, (oy + 2) * cell, (ox + 5) * cell, (oy + 5) * cell), fill="black")
        self.img.paste(im, (int(x), int(y)))
        if kind:
            self.rec(kind, x, y, x + size, y + size)

    def crop(self, bottom_margin=None):
        bm = self.m if bottom_margin is None else bottom_margin
        assert self.y + bm <= self.img.height, "canvas quá thấp"
        return Pic(self.img.crop((0, 0, self.w, int(self.y + bm))), self.boxes)


# --------------------------------------------------------------------------- hiệu ứng ảnh chụp

def add_noise(img, rng, amount):
    px = img.load()
    for _ in range(img.width * img.height // 18):
        x, y = rng.randrange(img.width), rng.randrange(img.height)
        n = rng.randint(-amount, amount)
        r, g, b = px[x, y][:3]
        px[x, y] = (max(0, min(255, r + n)), max(0, min(255, g + n)), max(0, min(255, b + n)))
    return img


def shadow_gradient(img, strength=0.5, vertical=False):
    g = Image.linear_gradient("L")            # 256x256, đen trên → trắng dưới
    if not vertical:
        g = g.rotate(90)
    g = g.resize(img.size).point(lambda v: int(v * strength))
    return Image.composite(Image.new("RGB", img.size, (28, 26, 34)), img, g)


def crumple_lines(img, rng, n=9):
    """Vết nhàu: các đường gấp khúc sáng/tối mờ cắt ngang giấy."""
    over = Image.new("RGBA", img.size, (0, 0, 0, 0))
    d = ImageDraw.Draw(over)
    for _ in range(n):
        horizontal = rng.random() < 0.6
        pts = []
        steps = 9
        base = rng.uniform(0.08, 0.92)
        for i in range(steps + 1):
            t = i / steps
            jitter = rng.uniform(-0.035, 0.035)
            x, y = (t, base + jitter) if horizontal else (base + jitter, t)
            pts.append((x * img.width, y * img.height))
        d.line(pts, fill=(255, 255, 255, 120), width=3)
        d.line([(x + 2, y + 2) for x, y in pts], fill=(60, 60, 60, 90), width=2)
    return Image.alpha_composite(img.convert("RGBA"), over).convert("RGB")


def tear_top(pic, depth, rng, color):
    """Phủ nền lên mép trên theo đường răng cưa: giấy bị xé/che mất phần đầu (không xóa vùng nhạy cảm; hàm gọi tự kiểm)."""
    d = ImageDraw.Draw(pic.img)
    w = pic.img.width
    pts = [(0, 0), (w, 0)]
    x = w
    while x > 0:
        pts.append((x, depth + rng.randint(-6, 6)))
        x -= 26
    pts.append((0, depth + rng.randint(-6, 6)))
    d.polygon(pts, fill=color)
    return pic


def photo_fx(img, rng, contrast=1.0, brightness=1.0, blur=0.0, noise=0):
    if contrast != 1.0:
        img = ImageEnhance.Contrast(img).enhance(contrast)
    if brightness != 1.0:
        img = ImageEnhance.Brightness(img).enhance(brightness)
    if blur:
        img = img.filter(ImageFilter.GaussianBlur(blur))
    if noise:
        img = add_noise(img, rng, noise)
    return img


def apply_fx(pic, fx, rng):
    """Chuỗi hiệu ứng ảnh chụp, theo thứ tự: xé mép → nhàu → tương phản/mờ/nhiễu → đệm bàn → xoay → phối cảnh → bóng đổ.
    fx: dict với các khóa tùy chọn tear, crumple, contrast, brightness, blur, noise, pad, table, rotate, persp, shadow."""
    if not fx:
        return pic
    table = fx.get("table", (150, 145, 138))
    if "tear" in fx:
        tear_top(pic, fx["tear"], rng, table)
    if fx.get("crumple"):
        pic.img = crumple_lines(pic.img, rng)
    pic.img = photo_fx(pic.img, rng, fx.get("contrast", 1.0), fx.get("brightness", 1.0), fx.get("blur", 0.0), fx.get("noise", 0))
    pad = fx.get("pad", 30)
    pic.pad(pad, pad, pad, pad, table)
    if "rotate" in fx:
        pic.rotate(fx["rotate"], table)
    if "persp" in fx:
        w, h = pic.img.size
        o = fx["persp"]  # (tl_dx, tl_dy, tr_dx, tr_dy, br_dx, br_dy, bl_dx, bl_dy): độ lệch từng góc vào trong, px
        quad = [(o[0], o[1]), (w - o[2], o[3]), (w - o[4], h - o[5]), (o[6], h - o[7])]
        pic.perspective(quad, (w, h), table)
    if "shadow" in fx:
        pic.img = shadow_gradient(pic.img, fx["shadow"], fx.get("shadow_v", False))
    return pic
