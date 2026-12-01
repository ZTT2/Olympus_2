"""Draws the Demonstration Data photos: DemoData/photos/site-*.jpg (one per demo facility) and unit-*.jpg (three
variants per unit type). Stylised illustrations made with Pillow: invented, unbranded buildings and equipment, no
text, logos or people. Deterministic (fixed seeds). Run from the repository root: python3 DemoData/make-photos.py
"""
import math, os, random
from PIL import Image, ImageDraw, ImageFilter

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "DemoData", "photos")
W, H, S = 1280, 854, 2          # output size; drawn at S times and scaled down (anti-aliasing)


def lerp(a, b, t): return tuple(int(a[i] + (b[i] - a[i]) * t) for i in range(3))


def shade(c, f): return tuple(max(0, min(255, int(v * f))) for v in c)


def canvas(): return Image.new("RGB", (W * S, H * S), (240, 240, 240))


def vgrad(img, box, top, bottom):
    d = ImageDraw.Draw(img)
    x0, y0, x1, y1 = [int(v) for v in box]
    for y in range(y0, y1):
        d.line([(x0, y), (x1, y)], fill=lerp(top, bottom, (y - y0) / max(1, y1 - y0)))


def save(img, name):
    img = img.resize((W, H), Image.LANCZOS)
    img = img.filter(ImageFilter.UnsharpMask(radius=1, percent=40, threshold=2))
    path = os.path.join(OUT, name)
    q = 84
    while True:
        img.save(path, "JPEG", quality=q, optimize=True, progressive=True)
        if os.path.getsize(path) < 260_000 or q < 55: break
        q -= 6
    print(name, os.path.getsize(path) // 1024, "KB")


def rr(d, box, r, fill, outline=None, width=0):
    d.rounded_rectangle([int(v) for v in box], radius=int(r), fill=fill, outline=outline, width=int(width))


def shadow(img, box, blur=30, alpha=90):
    x0, y0, x1, y1 = box
    layer = Image.new("L", img.size, 0)
    ImageDraw.Draw(layer).ellipse([x0, y0, x1, y1], fill=alpha)
    layer = layer.filter(ImageFilter.GaussianBlur(blur * S))
    dark = Image.new("RGB", img.size, (40, 40, 48))
    img.paste(dark, (0, 0), layer)


# ------------------------------------------------------------------ rooms

PALETTES = [
    dict(wall=(222, 230, 236), wall2=(200, 212, 222), floor=(184, 190, 196), accent=(70, 140, 170), trim=(150, 160, 170)),
    dict(wall=(236, 230, 220), wall2=(214, 204, 190), floor=(170, 160, 150), accent=(120, 160, 110), trim=(160, 150, 140)),
    dict(wall=(226, 226, 238), wall2=(204, 204, 222), floor=(160, 168, 182), accent=(150, 110, 170), trim=(140, 140, 160)),
]


def room(variant, mirror=False):
    p = PALETTES[variant % 3]
    img = canvas()
    w, h = W * S, H * S
    horizon = int(h * (0.62 + 0.03 * (variant % 2)))
    vgrad(img, (0, 0, w, horizon), p["wall"], p["wall2"])
    vgrad(img, (0, horizon, w, h), shade(p["floor"], 1.08), shade(p["floor"], 0.82))
    d = ImageDraw.Draw(img)
    d.rectangle([0, horizon - 10 * S, w, horizon], fill=p["trim"])
    # ceiling light panels
    for i in range(3):
        cx = int(w * (0.2 + 0.3 * i))
        rr(d, (cx - 110 * S, 18 * S, cx + 110 * S, 44 * S), 6 * S, (250, 250, 246))
    # floor tile lines in perspective
    for i in range(-8, 9):
        x = w / 2 + i * 180 * S
        d.line([(w / 2 + i * 60 * S, horizon), (x, h)], fill=shade(p["floor"], 0.93), width=2 * S)
    for k in range(1, 6):
        y = horizon + (h - horizon) * (k / 6) ** 1.6
        d.line([(0, y), (w, y)], fill=shade(p["floor"], 0.93), width=2 * S)
    # accent stripe and a cabinet / window on the wall
    d.rectangle([0, int(horizon * 0.55), w, int(horizon * 0.55) + 14 * S], fill=p["accent"])
    side = (w * 0.06, w * 0.24) if not mirror else (w * 0.76, w * 0.94)
    if variant % 3 == 0:
        rr(d, (side[0], horizon * 0.18, side[1], horizon * 0.5), 8 * S, (205, 225, 240), outline=p["trim"], width=6 * S)
        d.line([((side[0] + side[1]) / 2, horizon * 0.18), ((side[0] + side[1]) / 2, horizon * 0.5)], fill=p["trim"], width=5 * S)
    elif variant % 3 == 1:
        rr(d, (side[0], horizon * 0.62, side[1], horizon), 6 * S, shade(p["wall"], 0.9), outline=p["trim"], width=4 * S)
        rr(d, (side[0], horizon * 0.62 - 18 * S, side[1], horizon * 0.62), 3 * S, shade(p["trim"], 1.1))
    else:
        rr(d, (side[0], horizon * 0.2, side[1], horizon * 0.48), 6 * S, (120, 150, 120), outline=p["trim"], width=5 * S)
        for t in range(5):
            x = side[0] + (side[1] - side[0]) * (0.15 + 0.17 * t)
            d.polygon([(x, horizon * 0.46), (x + 30 * S, horizon * 0.28), (x + 60 * S, horizon * 0.46)], fill=(90, 130, 100))
    return img, d, p, horizon


WHITE = (244, 245, 247)
GREY = (196, 201, 207)
DARK = (70, 76, 86)
SCREEN = (34, 48, 64)


def monitor_on_arm(d, x, y, sw, sh, glow=(90, 150, 190)):
    rr(d, (x, y, x + sw, y + sh), 8 * S, DARK)
    rr(d, (x + 8 * S, y + 8 * S, x + sw - 8 * S, y + sh - 8 * S), 4 * S, SCREEN)
    d.ellipse([x + sw * 0.3, y + sh * 0.25, x + sw * 0.7, y + sh * 0.75], fill=shade(glow, 0.7))


def xray_room(img, d, p, hz, v, m):
    w, h = W * S, H * S
    cx = w * (0.55 if not m else 0.45)
    shadow(img, (cx - 420 * S, hz + 110 * S, cx + 380 * S, hz + 220 * S))
    rr(d, (cx - 380 * S, hz + 20 * S, cx + 340 * S, hz + 80 * S), 14 * S, WHITE, outline=GREY, width=3 * S)    # table top
    rr(d, (cx - 90 * S, hz + 80 * S, cx + 40 * S, hz + 170 * S), 10 * S, GREY)                                   # pedestal
    d.rectangle([cx - 300 * S, 30 * S, cx + 260 * S, 52 * S], fill=GREY)                                          # ceiling rail
    d.rectangle([cx - 40 * S, 52 * S, cx - 10 * S, hz - 230 * S], fill=WHITE)                                     # column
    rr(d, (cx - 120 * S, hz - 260 * S, cx + 70 * S, hz - 150 * S), 16 * S, WHITE, outline=GREY, width=3 * S)    # tube head
    rr(d, (cx - 80 * S, hz - 150 * S, cx + 30 * S, hz - 90 * S), 8 * S, shade(GREY, 0.9))                       # collimator
    wx = w * (0.16 if not m else 0.84)
    d.rectangle([wx - 14 * S, hz - 480 * S, wx + 14 * S, hz + 120 * S], fill=GREY)                              # wall stand
    rr(d, (wx - 110 * S, hz - 330 * S, wx + 110 * S, hz - 60 * S), 14 * S, WHITE, outline=GREY, width=4 * S)
    rr(d, (wx - 70 * S, hz - 290 * S, wx + 70 * S, hz - 100 * S), 8 * S, shade(p["accent"], 1.2))
    if v == 2: monitor_on_arm(d, w * (0.8 if not m else 0.12), hz - 380 * S, 200 * S, 130 * S)


def portable(img, d, p, hz, v, m):
    w = W * S
    cx = w * (0.5 + (0.05 if m else -0.05))
    shadow(img, (cx - 260 * S, hz + 170 * S, cx + 280 * S, hz + 250 * S))
    rr(d, (cx - 200 * S, hz - 60 * S, cx + 160 * S, hz + 190 * S), 30 * S, WHITE, outline=GREY, width=4 * S)    # base
    for wx in (cx - 160 * S, cx + 120 * S):
        d.ellipse([wx - 36 * S, hz + 170 * S, wx + 36 * S, hz + 242 * S], fill=DARK)
    d.rectangle([cx - 150 * S, hz - 420 * S, cx - 115 * S, hz - 60 * S], fill=GREY)                            # column
    d.rectangle([cx - 150 * S, hz - 420 * S, cx + 200 * S, hz - 390 * S], fill=GREY)                           # arm
    rr(d, (cx + 150 * S, hz - 400 * S, cx + 290 * S, hz - 300 * S), 18 * S, WHITE, outline=GREY, width=3 * S)
    rr(d, (cx + 175 * S, hz - 300 * S, cx + 265 * S, hz - 250 * S), 8 * S, shade(GREY, 0.9))
    monitor_on_arm(d, cx - 120 * S, hz - 170 * S, 190 * S, 120 * S)
    rr(d, (cx - 30 * S, hz + 20 * S, cx + 130 * S, hz + 60 * S), 8 * S, shade(p["accent"], 1.1))


def cabinet(img, d, p, hz, v, m):
    w = W * S
    cx = w * 0.5
    if v == 2:   # baggage / parcel scanner: a conveyor tunnel
        shadow(img, (cx - 520 * S, hz + 150 * S, cx + 520 * S, hz + 230 * S))
        rr(d, (cx - 480 * S, hz + 40 * S, cx + 480 * S, hz + 90 * S), 10 * S, DARK)
        for k in range(14): d.line([(cx - 470 * S + k * 68 * S, hz + 45 * S), (cx - 470 * S + k * 68 * S, hz + 85 * S)], fill=(90, 96, 104), width=3 * S)
        rr(d, (cx - 230 * S, hz - 260 * S, cx + 230 * S, hz + 160 * S), 24 * S, WHITE, outline=GREY, width=4 * S)
        rr(d, (cx - 160 * S, hz - 150 * S, cx + 160 * S, hz + 60 * S), 10 * S, (40, 44, 52))
        for k in range(6): d.rectangle([cx - 150 * S + k * 52 * S, hz - 150 * S, cx - 130 * S + k * 52 * S, hz - 40 * S], fill=(60, 66, 74))
        monitor_on_arm(d, cx + 280 * S, hz - 320 * S, 200 * S, 130 * S)
        return
    shadow(img, (cx - 300 * S, hz + 170 * S, cx + 300 * S, hz + 240 * S))
    rr(d, (cx - 260 * S, hz - 40 * S, cx + 260 * S, hz + 200 * S), 16 * S, shade(GREY, 1.05))                  # cart
    rr(d, (cx - 220 * S, hz - 380 * S, cx + 220 * S, hz - 40 * S), 22 * S, WHITE, outline=GREY, width=4 * S)    # cabinet
    rr(d, (cx - 160 * S, hz - 300 * S, cx + 120 * S, hz - 120 * S), 12 * S, (60, 70, 84))                       # door window
    d.ellipse([cx + 150 * S, hz - 230 * S, cx + 180 * S, hz - 200 * S], fill=p["accent"])
    monitor_on_arm(d, cx + (300 if not m else -500) * S, hz - 330 * S, 200 * S, 130 * S)


def fluoro_room(img, d, p, hz, v, m):
    w = W * S
    cx = w * 0.52
    shadow(img, (cx - 470 * S, hz + 130 * S, cx + 430 * S, hz + 230 * S))
    rr(d, (cx - 420 * S, hz - 40 * S, cx + 380 * S, hz + 40 * S), 18 * S, WHITE, outline=GREY, width=3 * S)      # tilting table
    rr(d, (cx - 160 * S, hz + 40 * S, cx + 120 * S, hz + 190 * S), 14 * S, GREY)
    rr(d, (cx - 200 * S, hz - 330 * S, cx + 140 * S, hz - 120 * S), 26 * S, WHITE, outline=GREY, width=4 * S)    # detector tower
    rr(d, (cx - 150 * S, hz - 120 * S, cx + 90 * S, hz - 60 * S), 10 * S, shade(p["accent"], 1.15))
    monitor_on_arm(d, w * (0.12 if not m else 0.72), hz - 420 * S, 230 * S, 150 * S)
    monitor_on_arm(d, w * (0.12 if not m else 0.72) + 240 * S, hz - 420 * S, 230 * S, 150 * S)


def c_arm(img, d, p, hz, v, m, mini=False, oarm=False):
    w = W * S
    k = 0.65 if mini else 1.0
    cx = w * (0.45 if not m else 0.55)
    base_y = hz + 160 * S
    shadow(img, (cx - 300 * k * S, base_y + 10 * S, cx + 330 * k * S, base_y + 90 * S))
    rr(d, (cx - 220 * k * S, base_y - 160 * k * S, cx + 220 * k * S, base_y + 40 * S), 24 * S, WHITE, outline=GREY, width=4 * S)
    for wx in (cx - 170 * k * S, cx + 170 * k * S):
        d.ellipse([wx - 30 * S, base_y + 20 * S, wx + 30 * S, base_y + 80 * S], fill=DARK)
    if oarm:   # a closed gantry ring
        r = 260 * S
        gy = hz - 300 * S
        d.rectangle([cx - 40 * S, gy + r - 30 * S, cx + 40 * S, base_y - 150 * S], fill=GREY)
        d.ellipse([cx - r, gy - r, cx + r, gy + r], fill=WHITE, outline=GREY, width=6 * S)
        d.ellipse([cx - r * 0.62, gy - r * 0.62, cx + r * 0.62, gy + r * 0.62], fill=p["wall2"])
    else:
        r = 250 * k * S
        gy = hz - 190 * k * S
        d.arc([cx - r, gy - r, cx + r, gy + r], 60, 300, fill=WHITE, width=int(64 * k * S))
        d.arc([cx - r, gy - r, cx + r, gy + r], 60, 300, fill=GREY, width=int(6 * S))
        ty = gy + math.sin(math.radians(60)) * r
        tx = cx + math.cos(math.radians(60)) * r
        rr(d, (tx - 70 * k * S, ty - 40 * k * S, tx + 70 * k * S, ty + 50 * k * S), 14 * S, WHITE, outline=GREY, width=3 * S)
        dy = gy - math.sin(math.radians(60)) * r
        rr(d, (tx - 110 * k * S, dy - 60 * k * S, tx + 110 * k * S, dy + 40 * k * S), 20 * S, WHITE, outline=GREY, width=3 * S)
        rr(d, (tx - 90 * k * S, dy + 20 * k * S, tx + 90 * k * S, dy + 40 * k * S), 4 * S, shade(p["accent"], 1.1))
        d.rectangle([cx - r - 20 * S, gy - 30 * S, cx - r + 60 * S, base_y - 150 * k * S], fill=GREY)
    if not mini:   # monitor cart
        mx = w * (0.8 if not m else 0.1)
        rr(d, (mx - 20 * S, hz - 120 * S, mx + 200 * S, hz + 200 * S), 14 * S, WHITE, outline=GREY, width=3 * S)
        monitor_on_arm(d, mx - 30 * S, hz - 300 * S, 240 * S, 160 * S)


def cath_lab(img, d, p, hz, v, m):
    w = W * S
    cx = w * 0.5
    shadow(img, (cx - 520 * S, hz + 120 * S, cx + 480 * S, hz + 220 * S))
    rr(d, (cx - 480 * S, hz - 10 * S, cx + 440 * S, hz + 50 * S), 14 * S, WHITE, outline=GREY, width=3 * S)
    rr(d, (cx + 60 * S, hz + 50 * S, cx + 200 * S, hz + 180 * S), 10 * S, GREY)
    r = 280 * S
    gy = hz - 160 * S
    d.arc([cx - 220 * S - r, gy - r, cx - 220 * S + r, gy + r], 250, 470, fill=WHITE, width=58 * S)
    rr(d, (cx - 300 * S, gy - r - 50 * S, cx - 120 * S, gy - r + 70 * S), 18 * S, WHITE, outline=GREY, width=3 * S)
    d.rectangle([cx - 240 * S, 30 * S, cx - 180 * S, gy - r - 50 * S], fill=GREY)
    # ceiling monitor bank
    for i in range(3):
        for j in range(2):
            monitor_on_arm(d, cx + 100 * S + i * 150 * S, 70 * S + j * 100 * S, 140 * S, 90 * S, glow=(110, 160 + 20 * j, 150))
    d.rectangle([cx + 90 * S, 30 * S, cx + 560 * S, 70 * S], fill=GREY)


def ct(img, d, p, hz, v, m):
    w = W * S
    gx = w * (0.4 if not m else 0.6)
    shadow(img, (gx - 380 * S, hz + 130 * S, gx + 600 * S, hz + 230 * S))
    rr(d, (gx - 300 * S, hz - 440 * S, gx + 300 * S, hz + 170 * S), 120 * S, WHITE, outline=GREY, width=5 * S)
    r = 165 * S
    gy = hz - 140 * S
    d.ellipse([gx - r - 18 * S, gy - r - 18 * S, gx + r + 18 * S, gy + r + 18 * S], fill=shade(p["accent"], 1.2))
    d.ellipse([gx - r, gy - r, gx + r, gy + r], fill=shade(p["wall2"], 0.9))
    tx0, tx1 = (gx - 40 * S, gx + 620 * S) if not m else (gx - 620 * S, gx + 40 * S)
    rr(d, (tx0, gy + 60 * S, tx1, gy + 110 * S), 18 * S, WHITE, outline=GREY, width=3 * S)
    rr(d, ((tx0 + tx1) / 2 - 90 * S, gy + 110 * S, (tx0 + tx1) / 2 + 90 * S, hz + 170 * S), 12 * S, GREY)
    if v == 1: d.arc([gx - 260 * S, hz - 420 * S, gx + 260 * S, hz - 100 * S], 200, 340, fill=shade(GREY, 1.05), width=8 * S)


def mri(img, d, p, hz, v, m, open_bore=False):
    w = W * S
    gx = w * (0.42 if not m else 0.58)
    shadow(img, (gx - 420 * S, hz + 140 * S, gx + 640 * S, hz + 240 * S))
    if open_bore:
        rr(d, (gx - 330 * S, hz - 470 * S, gx + 330 * S, hz - 250 * S), 60 * S, WHITE, outline=GREY, width=5 * S)
        rr(d, (gx - 330 * S, hz - 20 * S, gx + 330 * S, hz + 180 * S), 60 * S, WHITE, outline=GREY, width=5 * S)
        d.rectangle([gx - 330 * S, hz - 260 * S, gx - 250 * S, hz - 10 * S], fill=WHITE)
    else:
        rr(d, (gx - 340 * S, hz - 480 * S, gx + 340 * S, hz + 180 * S), 220 * S, WHITE, outline=GREY, width=5 * S)
        r = 190 * S
        gy = hz - 150 * S
        d.ellipse([gx - r - 22 * S, gy - r - 22 * S, gx + r + 22 * S, gy + r + 22 * S], fill=shade(p["accent"], 1.25))
        d.ellipse([gx - r, gy - r, gx + r, gy + r], fill=(206, 214, 224))
        d.ellipse([gx - r * 0.7, gy - r * 0.7, gx + r * 0.7, gy + r * 0.7], fill=(186, 196, 208))
    tx0, tx1 = (gx - 20 * S, gx + 640 * S) if not m else (gx - 640 * S, gx + 20 * S)
    gy = hz - 150 * S
    rr(d, (tx0, gy + 80 * S, tx1, gy + 130 * S), 20 * S, WHITE, outline=GREY, width=3 * S)
    rr(d, ((tx0 + tx1) / 2 - 40 * S, gy + 130 * S, (tx0 + tx1) / 2 + 160 * S, hz + 180 * S), 14 * S, GREY)


def ultrasound(img, d, p, hz, v, m):
    w = W * S
    cx = w * (0.5 + (0.06 if m else -0.06))
    shadow(img, (cx - 220 * S, hz + 180 * S, cx + 240 * S, hz + 250 * S))
    rr(d, (cx - 160 * S, hz - 40 * S, cx + 160 * S, hz + 200 * S), 30 * S, WHITE, outline=GREY, width=4 * S)
    for wx in (cx - 120 * S, cx + 120 * S):
        d.ellipse([wx - 26 * S, hz + 190 * S, wx + 26 * S, hz + 242 * S], fill=DARK)
    rr(d, (cx - 210 * S, hz - 110 * S, cx + 210 * S, hz - 30 * S), 22 * S, WHITE, outline=GREY, width=4 * S)    # control panel
    rr(d, (cx - 120 * S, hz - 100 * S, cx + 60 * S, hz - 50 * S), 10 * S, SCREEN)
    d.ellipse([cx + 90 * S, hz - 95 * S, cx + 140 * S, hz - 45 * S], fill=p["accent"])
    d.rectangle([cx - 14 * S, hz - 300 * S, cx + 14 * S, hz - 110 * S], fill=GREY)
    rr(d, (cx - 190 * S, hz - 470 * S, cx + 190 * S, hz - 230 * S), 12 * S, DARK)
    rr(d, (cx - 175 * S, hz - 455 * S, cx + 175 * S, hz - 245 * S), 6 * S, SCREEN)
    d.pieslice([cx - 150 * S, hz - 450 * S, cx + 150 * S, hz - 150 * S], 235, 305, fill=(80, 88, 96))   # a sector image
    for side in (-1, 1):
        px = cx + side * 230 * S
        d.rectangle([px - 8 * S, hz - 120 * S, px + 8 * S, hz - 60 * S], fill=GREY)
        rr(d, (px - 14 * S, hz - 170 * S, px + 14 * S, hz - 120 * S), 6 * S, (220, 222, 226))
    if v == 2: d.rectangle([w * 0.75, hz - 60 * S, w * 0.98, hz + 20 * S], fill=(235, 236, 238))   # exam bed edge


def mammo(img, d, p, hz, v, m, stereo=False):
    w = W * S
    cx = w * (0.45 if not m else 0.55)
    shadow(img, (cx - 260 * S, hz + 150 * S, cx + 260 * S, hz + 230 * S))
    rr(d, (cx - 110 * S, hz - 520 * S, cx + 110 * S, hz + 180 * S), 40 * S, WHITE, outline=GREY, width=4 * S)     # column
    rr(d, (cx - 220 * S, hz - 470 * S, cx + 220 * S, hz - 360 * S), 40 * S, WHITE, outline=GREY, width=4 * S)    # tube head
    rr(d, (cx - 200 * S, hz - 250 * S, cx + 200 * S, hz - 200 * S), 10 * S, (220, 236, 244), outline=GREY, width=3 * S)  # paddle
    rr(d, (cx - 220 * S, hz - 170 * S, cx + 220 * S, hz - 110 * S), 16 * S, shade(p["accent"], 1.15))          # detector
    rr(d, (cx - 180 * S, hz - 100 * S, cx + 180 * S, hz - 70 * S), 8 * S, GREY)
    if stereo:   # biopsy module and a device holder
        rr(d, (cx - 120 * S, hz - 200 * S, cx + 120 * S, hz - 170 * S), 6 * S, DARK)
        d.rectangle([cx - 10 * S, hz - 340 * S, cx + 10 * S, hz - 200 * S], fill=DARK)
        rr(d, (cx - 60 * S, hz - 360 * S, cx + 60 * S, hz - 320 * S), 8 * S, (120, 126, 136))
    # acquisition station behind a lead-glass screen
    sx = w * (0.78 if not m else 0.08)
    rr(d, (sx, hz - 420 * S, sx + 230 * S, hz + 160 * S), 12 * S, (196, 214, 226), outline=GREY, width=5 * S)
    monitor_on_arm(d, sx + 20 * S, hz - 330 * S, 190 * S, 130 * S)


def monitors(img, d, p, hz, v, m):
    w, h = W * S, H * S
    # a reading room: darker walls, a desk, two (or three) portrait monitors
    dimg = Image.new("RGB", img.size, (0, 0, 0))
    img.paste(Image.blend(img, dimg, 0.45))
    d = ImageDraw.Draw(img)
    desk_y = hz + 40 * S
    rr(d, (w * 0.08, desk_y, w * 0.92, desk_y + 50 * S), 10 * S, (120, 104, 90))
    d.rectangle([w * 0.12, desk_y + 50 * S, w * 0.14, h], fill=(90, 80, 70))
    d.rectangle([w * 0.86, desk_y + 50 * S, w * 0.88, h], fill=(90, 80, 70))
    n = 3 if v == 1 else 2
    mw, mh = 300 * S, 400 * S
    total = n * mw + (n - 1) * 40 * S
    x0 = (w - total) / 2
    for i in range(n):
        x = x0 + i * (mw + 40 * S)
        wide = (v == 2 and i == 0)
        bw = mw * (1.6 if wide else 1)
        if v == 2 and i == 1: x += mw * 0.6
        rr(d, (x, desk_y - mh - 60 * S, x + bw, desk_y - 60 * S), 10 * S, (28, 30, 34))
        rr(d, (x + 12 * S, desk_y - mh - 48 * S, x + bw - 12 * S, desk_y - 72 * S), 4 * S, (52, 56, 62))
        # a faint test pattern (grey steps): no text
        for k in range(8):
            g = 60 + k * 22
            d.rectangle([x + 30 * S + k * (bw - 60 * S) / 8, desk_y - mh * 0.55, x + 30 * S + (k + 1) * (bw - 60 * S) / 8, desk_y - mh * 0.45], fill=(g, g, g))
        d.rectangle([x + bw / 2 - 12 * S, desk_y - 60 * S, x + bw / 2 + 12 * S, desk_y], fill=(40, 42, 46))
        rr(d, (x + bw / 2 - 70 * S, desk_y - 10 * S, x + bw / 2 + 70 * S, desk_y + 4 * S), 4 * S, (40, 42, 46))
    rr(d, (w * 0.38, desk_y + 4 * S, w * 0.62, desk_y + 28 * S), 6 * S, (60, 62, 66))                         # keyboard
    d.ellipse([w * 0.66, desk_y + 6 * S, w * 0.69, desk_y + 26 * S], fill=(60, 62, 66))


def gamma(img, d, p, hz, v, m, pet=False, cardiac=False):
    w = W * S
    gx = w * (0.42 if not m else 0.58)
    shadow(img, (gx - 440 * S, hz + 140 * S, gx + 640 * S, hz + 240 * S))
    if pet:
        rr(d, (gx - 320 * S, hz - 460 * S, gx + 320 * S, hz + 170 * S), 150 * S, WHITE, outline=GREY, width=5 * S)
        r = 170 * S
        gy = hz - 150 * S
        d.ellipse([gx - r - 20 * S, gy - r - 20 * S, gx + r + 20 * S, gy + r + 20 * S], fill=shade(p["accent"], 1.2))
        d.ellipse([gx - r, gy - r, gx + r, gy + r], fill=shade(p["wall2"], 0.9))
        rr(d, (gx + 300 * S, hz - 380 * S, gx + 420 * S, hz + 160 * S), 40 * S, shade(WHITE, 0.97), outline=GREY, width=4 * S)
    elif cardiac:   # upright chair camera
        rr(d, (gx - 120 * S, hz - 120 * S, gx + 120 * S, hz + 170 * S), 30 * S, WHITE, outline=GREY, width=4 * S)
        rr(d, (gx - 100 * S, hz - 330 * S, gx + 60 * S, hz - 120 * S), 30 * S, shade(p["accent"], 1.2))          # seat back
        rr(d, (gx + 80 * S, hz - 420 * S, gx + 300 * S, hz - 120 * S), 40 * S, WHITE, outline=GREY, width=5 * S)  # detector
        rr(d, (gx + 110 * S, hz - 390 * S, gx + 130 * S, hz - 150 * S), 6 * S, GREY)
    else:   # dual-head gantry
        rr(d, (gx - 280 * S, hz - 520 * S, gx + 280 * S, hz + 170 * S), 60 * S, WHITE, outline=GREY, width=5 * S)
        r = 220 * S
        gy = hz - 190 * S
        d.ellipse([gx - r, gy - r, gx + r, gy + r], fill=shade(p["wall2"], 0.92))
        rr(d, (gx - 200 * S, gy - r - 40 * S, gx + 200 * S, gy - r + 80 * S), 20 * S, shade(p["accent"], 1.1))   # upper head
        rr(d, (gx - 200 * S, gy + r - 80 * S, gx + 200 * S, gy + r + 40 * S), 20 * S, shade(p["accent"], 1.1))   # lower head
    if not cardiac:
        tx0, tx1 = (gx - 40 * S, gx + 640 * S) if not m else (gx - 640 * S, gx + 40 * S)
        rr(d, (tx0, hz - 90 * S, tx1, hz - 45 * S), 18 * S, WHITE, outline=GREY, width=3 * S)
        rr(d, ((tx0 + tx1) / 2 - 40 * S, hz - 45 * S, (tx0 + tx1) / 2 + 160 * S, hz + 170 * S), 12 * S, GREY)


def dexa(img, d, p, hz, v, m):
    w = W * S
    cx = w * 0.5
    shadow(img, (cx - 560 * S, hz + 130 * S, cx + 520 * S, hz + 220 * S))
    rr(d, (cx - 520 * S, hz - 30 * S, cx + 480 * S, hz + 40 * S), 22 * S, WHITE, outline=GREY, width=4 * S)        # table
    rr(d, (cx - 500 * S, hz + 40 * S, cx + 460 * S, hz + 170 * S), 18 * S, shade(WHITE, 0.95), outline=GREY, width=3 * S)
    ax = cx + (250 if not m else -330) * S
    rr(d, (ax, hz - 340 * S, ax + 80 * S, hz - 30 * S), 14 * S, WHITE, outline=GREY, width=4 * S)                  # C-arm upright
    rr(d, (ax - 160 * S, hz - 380 * S, ax + 160 * S, hz - 300 * S), 22 * S, WHITE, outline=GREY, width=4 * S)     # detector arm
    rr(d, (ax - 140 * S, hz - 310 * S, ax + 140 * S, hz - 296 * S), 4 * S, shade(p["accent"], 1.1))
    monitor_on_arm(d, w * (0.06 if not m else 0.78), hz - 360 * S, 230 * S, 150 * S)


def dental_intra(img, d, p, hz, v, m):
    w = W * S
    if v == 2:   # a handheld unit on a counter
        rr(d, (w * 0.15, hz - 20 * S, w * 0.85, hz + 30 * S), 10 * S, (226, 222, 214))
        cx = w * 0.5
        shadow(img, (cx - 200 * S, hz - 40 * S, cx + 200 * S, hz + 10 * S), blur=14)
        rr(d, (cx - 170 * S, hz - 230 * S, cx + 110 * S, hz - 80 * S), 36 * S, WHITE, outline=GREY, width=4 * S)
        rr(d, (cx + 100 * S, hz - 200 * S, cx + 230 * S, hz - 120 * S), 20 * S, shade(p["accent"], 1.1))
        rr(d, (cx - 80 * S, hz - 90 * S, cx + 10 * S, hz - 10 * S), 14 * S, GREY)
        rr(d, (cx - 120 * S, hz - 200 * S, cx - 20 * S, hz - 140 * S), 8 * S, SCREEN)
        return
    # wall-mounted tube head on a folding arm, a dental chair
    ax = w * (0.18 if not m else 0.82)
    rr(d, (ax - 50 * S, hz - 520 * S, ax + 50 * S, hz - 420 * S), 10 * S, WHITE, outline=GREY, width=3 * S)
    s = 1 if not m else -1
    pts = [(ax, hz - 470 * S), (ax + s * 260 * S, hz - 400 * S), (ax + s * 460 * S, hz - 470 * S)]
    d.line(pts, fill=GREY, width=22 * S, joint="curve")
    hx, hy = pts[-1]
    rr(d, (hx - 70 * S, hy - 60 * S, hx + 70 * S, hy + 60 * S), 30 * S, WHITE, outline=GREY, width=4 * S)
    d.rectangle([hx + s * 50 * S - 30 * S, hy - 22 * S, hx + s * 50 * S + 60 * S, hy + 22 * S], fill=shade(GREY, 0.9))
    cx = w * (0.62 if not m else 0.38)
    shadow(img, (cx - 300 * S, hz + 150 * S, cx + 300 * S, hz + 230 * S))
    d.polygon([(cx - 280 * S, hz + 20 * S), (cx + 160 * S, hz + 20 * S), (cx + 280 * S, hz - 260 * S), (cx + 220 * S, hz - 280 * S), (cx + 100 * S, hz - 40 * S), (cx - 280 * S, hz - 40 * S)],
              fill=shade(p["accent"], 1.25))
    rr(d, (cx - 60 * S, hz + 20 * S, cx + 60 * S, hz + 170 * S), 10 * S, GREY)
    rr(d, (cx - 160 * S, hz + 160 * S, cx + 160 * S, hz + 200 * S), 12 * S, GREY)


def dental_pano(img, d, p, hz, v, m, cbct=False):
    w = W * S
    cx = w * 0.5
    shadow(img, (cx - 240 * S, hz + 150 * S, cx + 240 * S, hz + 220 * S))
    d.rectangle([cx - 50 * S, hz - 560 * S, cx + 50 * S, hz + 180 * S], fill=WHITE, outline=GREY, width=3 * S)   # column
    rr(d, (cx - 130 * S, hz + 150 * S, cx + 130 * S, hz + 190 * S), 10 * S, GREY)
    arm_y = hz - 470 * S
    rr(d, (cx - 60 * S, arm_y - 30 * S, cx + 300 * S, arm_y + 40 * S), 20 * S, WHITE, outline=GREY, width=4 * S)  # top arm
    rr(d, (cx + 80 * S, arm_y + 40 * S, cx + 150 * S, arm_y + 230 * S), 16 * S, WHITE, outline=GREY, width=3 * S)  # tube side
    rr(d, (cx + 300 * S, arm_y + 40 * S, cx + 380 * S, arm_y + 230 * S), 16 * S, WHITE, outline=GREY, width=3 * S)  # sensor side
    d.rectangle([cx + 150 * S, arm_y + 40 * S, cx + 300 * S, arm_y + 60 * S], fill=GREY)
    rr(d, (cx + 160 * S, arm_y + 260 * S, cx + 290 * S, arm_y + 300 * S), 12 * S, shade(p["accent"], 1.1))        # chin rest
    if cbct: rr(d, (cx + 310 * S, arm_y + 70 * S, cx + 370 * S, arm_y + 200 * S), 8 * S, DARK)
    monitor_on_arm(d, w * (0.1 if not m else 0.74), hz - 380 * S, 220 * S, 150 * S)


UNIT_TYPES = {
    "xray-room": xray_room, "xray-portable": portable, "xray-cabinet": cabinet, "fluoro-room": fluoro_room,
    "fluoro-c-arm": lambda i, d, p, hz, v, m: c_arm(i, d, p, hz, v, m, oarm=(v == 2)),
    "fluoro-mini-c-arm": lambda i, d, p, hz, v, m: c_arm(i, d, p, hz, v, m, mini=True),
    "fluoro-cath-lab": cath_lab, "ct": ct,
    "mri": lambda i, d, p, hz, v, m: mri(i, d, p, hz, v, m, open_bore=(v == 2)),
    "ultrasound": ultrasound, "mammo-room": mammo,
    "mammo-stereo": lambda i, d, p, hz, v, m: mammo(i, d, p, hz, v, m, stereo=True),
    "mammo-monitor": monitors,
    "nm-gamma-camera": lambda i, d, p, hz, v, m: gamma(i, d, p, hz, v, m, cardiac=(v == 2)),
    "nm-pet": lambda i, d, p, hz, v, m: gamma(i, d, p, hz, v, m, pet=True),
    "dental-intraoral": dental_intra, "dental-panoramic": dental_pano,
    "dental-cbct": lambda i, d, p, hz, v, m: dental_pano(i, d, p, hz, v, m, cbct=True),
    "dexa": dexa,
}


# ------------------------------------------------------------------ facilities

def sky(img, top=(118, 168, 214), bottom=(214, 232, 244)):
    vgrad(img, (0, 0, W * S, H * S), top, bottom)


def tree(d, x, y, r, c=(86, 132, 84)):
    d.rectangle([x - 8 * S, y, x + 8 * S, y + r * 1.1], fill=(104, 84, 66))
    for dx, dy, k in ((0, -r * 0.6, 1), (-r * 0.5, -r * 0.2, 0.8), (r * 0.5, -r * 0.2, 0.8)):
        d.ellipse([x + dx - r * k, y + dy - r * k, x + dx + r * k, y + dy + r * k], fill=shade(c, 0.9 + 0.1 * k))


def windows(d, x0, y0, x1, y1, cols, rows, frame, glass, gap=0.22):
    cw, ch = (x1 - x0) / cols, (y1 - y0) / rows
    for i in range(cols):
        for j in range(rows):
            gx0, gy0 = x0 + i * cw + cw * gap / 2, y0 + j * ch + ch * gap / 2
            d.rectangle([gx0, gy0, gx0 + cw * (1 - gap), gy0 + ch * (1 - gap)], fill=lerp(glass, (235, 245, 250), (i * 7 + j * 3) % 5 / 10), outline=frame)


def ground(img, d, y, grass=(132, 168, 102)):
    w, h = W * S, H * S
    d.rectangle([0, y, w, h], fill=grass)
    d.polygon([(w * 0.35, h), (w * 0.47, y), (w * 0.53, y), (w * 0.65, h)], fill=(150, 152, 156))   # drive
    for k in range(6):
        yy = y + (h - y) * (k / 6) ** 1.5
        d.line([(w * 0.5, yy), (w * 0.5, yy + 18 * S)], fill=(240, 236, 210), width=6 * S)


def site_large_hospital():
    img = canvas(); sky(img); d = ImageDraw.Draw(img)
    w, h = W * S, H * S
    gy = h * 0.74
    d.rectangle([w * 0.18, h * 0.12, w * 0.58, gy], fill=(208, 212, 218))                         # tower
    windows(d, w * 0.2, h * 0.15, w * 0.56, gy - 40 * S, 10, 12, (170, 176, 184), (120, 160, 196), gap=0.12)
    d.rectangle([w * 0.58, h * 0.34, w * 0.9, gy], fill=(196, 186, 172))                          # wing
    windows(d, w * 0.6, h * 0.37, w * 0.88, gy - 40 * S, 8, 7, (160, 150, 140), (130, 166, 198))
    d.rectangle([w * 0.04, h * 0.42, w * 0.18, gy], fill=(196, 186, 172))
    windows(d, w * 0.05, h * 0.45, w * 0.17, gy - 40 * S, 3, 6, (160, 150, 140), (130, 166, 198))
    d.polygon([(w * 0.3, gy - 110 * S), (w * 0.5, gy - 110 * S), (w * 0.53, gy - 80 * S), (w * 0.27, gy - 80 * S)], fill=(90, 120, 150))   # canopy
    d.rectangle([w * 0.29, gy - 80 * S, w * 0.3, gy], fill=(90, 96, 104)); d.rectangle([w * 0.5, gy - 80 * S, w * 0.51, gy], fill=(90, 96, 104))
    d.rectangle([w * 0.3, h * 0.08, w * 0.46, h * 0.12], fill=(180, 186, 194))                     # rooftop plant room
    ground(img, d, gy)
    for x in (0.08, 0.66, 0.78, 0.93): tree(d, w * x, gy - 20 * S, 70 * S)
    return img


def site_community_hospital():
    img = canvas(); sky(img, (140, 180, 220), (226, 236, 242)); d = ImageDraw.Draw(img)
    w, h = W * S, H * S
    gy = h * 0.72
    d.rectangle([w * 0.1, h * 0.3, w * 0.9, gy], fill=(170, 96, 76))                              # brick
    for yy in range(int(h * 0.3), int(gy), 14 * S): d.line([(w * 0.1, yy), (w * 0.9, yy)], fill=(158, 88, 70), width=2 * S)
    d.rectangle([w * 0.1, h * 0.27, w * 0.9, h * 0.31], fill=(220, 214, 200))
    windows(d, w * 0.13, h * 0.34, w * 0.87, gy - 60 * S, 14, 3, (236, 232, 224), (120, 150, 180))
    d.rectangle([w * 0.42, gy - 150 * S, w * 0.58, gy], fill=(236, 232, 224))                       # entrance
    rr(d, (w * 0.45, gy - 120 * S, w * 0.55, gy), 4 * S, (150, 180, 200))
    d.polygon([(w * 0.38, gy - 150 * S), (w * 0.62, gy - 150 * S), (w * 0.6, gy - 190 * S), (w * 0.4, gy - 190 * S)], fill=(70, 96, 120))
    ground(img, d, gy, (126, 160, 96))
    for x in (0.04, 0.2, 0.8, 0.96): tree(d, w * x, gy - 10 * S, 80 * S, (76, 120, 74))
    return img


def site_outpatient():
    img = canvas(); sky(img, (110, 160, 210), (220, 232, 240)); d = ImageDraw.Draw(img)
    w, h = W * S, H * S
    gy = h * 0.7
    d.rectangle([w * 0.08, h * 0.42, w * 0.92, gy], fill=(232, 232, 228))
    d.rectangle([w * 0.08, h * 0.4, w * 0.92, h * 0.44], fill=(70, 80, 92))
    d.rectangle([w * 0.3, h * 0.46, w * 0.86, gy - 10 * S], fill=(110, 150, 186))                  # curtain wall
    for k in range(12): d.line([(w * 0.3 + k * (w * 0.56) / 12, h * 0.46), (w * 0.3 + k * (w * 0.56) / 12, gy - 10 * S)], fill=(200, 210, 220), width=4 * S)
    d.rectangle([w * 0.12, h * 0.48, w * 0.26, gy], fill=(196, 160, 120))                          # wood panel
    for k in range(8): d.line([(w * 0.12 + k * w * 0.0175, h * 0.48), (w * 0.12 + k * w * 0.0175, gy)], fill=(176, 142, 106), width=3 * S)
    ground(img, d, gy, (140, 170, 110))
    for x in (0.03, 0.28, 0.95): tree(d, w * x, gy, 60 * S)
    return img


def site_womens():
    img = canvas(); sky(img, (150, 176, 214), (236, 226, 236)); d = ImageDraw.Draw(img)
    w, h = W * S, H * S
    gy = h * 0.72
    d.rectangle([w * 0.1, h * 0.32, w * 0.62, gy], fill=(240, 232, 228))
    windows(d, w * 0.13, h * 0.36, w * 0.59, gy - 30 * S, 7, 3, (210, 196, 196), (150, 170, 196))
    d.pieslice([w * 0.5, h * 0.28, w * 0.94, gy + (gy - h * 0.28)], 180, 360, fill=(204, 160, 176))   # curved pavilion
    d.pieslice([w * 0.54, h * 0.34, w * 0.9, gy + (gy - h * 0.34)], 180, 360, fill=(150, 176, 204))
    for k in range(1, 8):
        a = math.radians(180 + k * 22.5)
        cx, cy, r = w * 0.72, gy, (w * 0.18)
        d.line([(cx, cy), (cx + math.cos(a) * r, cy + math.sin(a) * (gy - h * 0.34))], fill=(220, 220, 230), width=4 * S)
    ground(img, d, gy, (136, 172, 112))
    for x in (0.05, 0.47, 0.97): tree(d, w * x, gy - 10 * S, 70 * S, (96, 140, 90))
    for x in range(8): d.ellipse([w * (0.15 + x * 0.04), gy + 8 * S, w * (0.17 + x * 0.04), gy + 30 * S], fill=(210, 120, 150))  # flower bed
    return img


def site_clinic():
    img = canvas(); sky(img, (96, 156, 214), (232, 222, 200)); d = ImageDraw.Draw(img)
    w, h = W * S, H * S
    gy = h * 0.72
    d.polygon([(0, gy - 60 * S), (w * 0.3, h * 0.36), (w * 0.55, gy - 80 * S), (w, h * 0.42), (w, gy), (0, gy)], fill=(196, 160, 132))   # mesa
    d.rectangle([w * 0.1, h * 0.44, w * 0.88, gy], fill=(222, 180, 140))                            # stucco
    d.rectangle([w * 0.1, h * 0.42, w * 0.88, h * 0.45], fill=(200, 160, 122))
    for k in range(10): d.ellipse([w * (0.12 + k * 0.08), h * 0.445, w * (0.13 + k * 0.08), h * 0.465], fill=(120, 86, 60))   # vigas
    for i in range(5):
        x = w * (0.14 + i * 0.15)
        rr(d, (x, h * 0.5, x + w * 0.09, gy - 40 * S), 30 * S, (110, 150, 176))
    rr(d, (w * 0.44, h * 0.48, w * 0.54, gy), 40 * S, (90, 110, 120))
    ground(img, d, gy, (190, 176, 140))
    for x in (0.06, 0.92):
        d.rectangle([w * x - 10 * S, gy - 120 * S, w * x + 10 * S, gy], fill=(96, 132, 90))         # cactus
        d.rectangle([w * x - 50 * S, gy - 90 * S, w * x - 30 * S, gy - 40 * S], fill=(96, 132, 90))
        d.rectangle([w * x - 50 * S, gy - 50 * S, w * x, gy - 34 * S], fill=(96, 132, 90))
    return img


SITES = {"site-regional-medical-center": site_large_hospital, "site-community-hospital": site_community_hospital,
         "site-outpatient-imaging": site_outpatient, "site-womens-imaging": site_womens, "site-clinic-dental": site_clinic}

if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    random.seed(20261130)
    for name, draw in SITES.items(): save(draw(), name + ".jpg")
    for key, draw in UNIT_TYPES.items():
        for v in range(3):
            img, d, p, hz = room(v, mirror=(v == 1))
            draw(img, d, p, hz, v, v == 1)
            save(img, f"unit-{key}-{v + 1}.jpg")
