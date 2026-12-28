"""Draws the fixed parts of the PDA's interface. Only their transparency matters: the plugin gives them their colours.
Run: python tools/screen/make_chrome.py        Sizes are in units of the page and match PdaScreen.cs."""
import math, pathlib
from PIL import Image, ImageDraw
OUT = pathlib.Path(__file__).resolve().parents[2] / "assets/screen"; PX, PY, UNIT, SS = 1480, 976, 3.4, 3
W, H = PX / UNIT, PY / UNIT
k = UNIT * SS
def pts(p, k=k): return [(x * k, y * k) for x, y in p]
def line(d, p, w, v=255, closed=False, k=k):
    p = pts(p + [p[0]] if closed else p, k); d.line(p, fill=v, width=max(1, round(w * k)))
    for x, y in p: r = w * k / 2; d.ellipse((x - r, y - r, x + r, y + r), fill=v)
def save(name, mask, size, colour=255):
    a = mask.resize(size, Image.LANCZOS); Image.merge("RGBA", [Image.new("L", a.size, colour)] * 3 + [a]).save(OUT / name, optimize=True); print(name, a.size)
# the window for the pages and the bar beside it, with one corner cut off each
X0, X1, Y0, Y1, G0, G1, C = 5, 420, 45, 266, 423, 430.3, 5
window = [(X0, Y0), (X1, Y0), (X1, Y1), (X0 + C, Y1), (X0, Y1 - C)]; bar = [(G0, Y0), (G1, Y0), (G1, Y1 - C), (G1 - 3, Y1), (G0, Y1)]
new = lambda: Image.new("L", (PX * SS, PY * SS), 0)
m = Image.new("L", (PX * SS, PY * SS), 255); d = ImageDraw.Draw(m); d.polygon(pts(window), fill=0); save("chrome_back.png", m, (PX, PY))
m = new(); d = ImageDraw.Draw(m); line(d, window, .7, 255, True); line(d, bar, .7, 200, True); line(d, [(5, 24), (430.3, 24)], .6, 150); save("chrome_line.png", m, (PX, PY))
# slanted ends of a tab, 8 wide and 21 high: right of the slant, left of it, and the slant itself
for name, shape in (("slant_left", [(8, 0), (8, 21), (0, 21)]), ("slant_right", [(0, 0), (8, 0), (0, 21)]), ("slant_line", None)):
    q = 24; m = Image.new("L", (8 * q, 21 * q), 0); d = ImageDraw.Draw(m)
    if shape: d.polygon(pts(shape, q), fill=255)
    else: d.line(pts([(7.6, 0), (.4, 21)], q), fill=255, width=round(.8 * q))
    save(name + ".png", m, (32, 84))
# icons, in the order of the list in Widgets.cs: 4 by 4
q, S = 8, 64; atlas = Image.new("L", (4 * S, 4 * S), 0)
def icon(n, draw):
    m = Image.new("L", (S * q, S * q), 0); d = ImageDraw.Draw(m); draw(d, lambda *p: [(x * q, y * q) for x, y in p]); atlas.paste(m.resize((S, S), Image.LANCZOS), (n % 4 * S, n // 4 * S))
def turned(p, n):
    for _ in range(n): p = [(64 - y, x) for x, y in p]
    return p
arrow = [(32, 10), (50, 30), (38, 30), (38, 54), (26, 54), (26, 30), (14, 30)]
for n, t in enumerate((0, 2, 3, 1)): icon(n, lambda d, P, t=t: d.polygon(P(*turned(arrow, t)), fill=255))                                   # up, down, left, right
def lens(d, P): d.ellipse(P((8, 8), (44, 44)), outline=255, width=6 * q); d.line(P((40, 40), (55, 55)), fill=255, width=9 * q)
def plus(d, P): lens(d, P); d.rectangle(P((18, 23.5), (34, 28.5)), fill=255); d.rectangle(P((23.5, 18), (28.5, 34)), fill=255)
def minus(d, P): lens(d, P); d.rectangle(P((18, 23.5), (34, 28.5)), fill=255)
def me(d, P): d.ellipse(P((14, 14), (50, 50)), outline=255, width=5 * q); d.ellipse(P((26, 26), (38, 38)), fill=255); [d.rectangle(P(*r), fill=255) for r in (((29.5, 4), (34.5, 16)), ((29.5, 48), (34.5, 60)), ((4, 29.5), (16, 34.5)), ((48, 29.5), (60, 34.5)))]
def corners(d, P, a, b, o):
    for sx, sy in ((0, 0), (1, 0), (0, 1), (1, 1)):
        f = lambda x, y: (64 - x if sx else x, 64 - y if sy else y); d.line(P(f(*b), f(*a), f(*o)), fill=255, width=6 * q); x, y = P(f(*a))[0]; d.ellipse((x - 3*q, y - 3*q, x + 3*q, y + 3*q), fill=255)
def whole(d, P): corners(d, P, (10, 10), (24, 10), (10, 24)); d.rectangle(P((24, 24), (40, 40)), fill=255)
def near(d, P): corners(d, P, (22, 22), (8, 22), (22, 8)); d.rectangle(P((29, 29), (35, 35)), fill=255)
def on(d, P): d.ellipse(P((12, 12), (52, 52)), outline=255, width=5 * q); d.ellipse(P((21, 21), (43, 43)), fill=255)
def off(d, P): d.ellipse(P((12, 12), (52, 52)), outline=255, width=5 * q)
def next_(d, P): d.polygon(P((22, 14), (44, 32), (22, 50)), fill=255)
def prev(d, P): d.polygon(P((42, 14), (20, 32), (42, 50)), fill=255)
def check(d, P): d.line(P((12, 34), (26, 48), (52, 16)), fill=255, width=8 * q, joint="curve")
def opened(d, P): d.line(P((14, 24), (32, 42), (50, 24)), fill=255, width=7 * q, joint="curve")
for n, f in enumerate((plus, minus, me, whole, near, on, off, next_, prev, check, opened), 4): icon(n, f)
Image.merge("RGBA", [Image.new("L", atlas.size, 255)] * 3 + [atlas]).save(OUT / "icons.png", optimize=True)
# the glass: hardly visible rows, and a little darker towards the edges
g = Image.new("L", (PX, PY)); p = g.load()
for y in range(PY):
    s = 4 + 4 * math.cos(2 * math.pi * y / 6.8); v = (abs(2 * y / PY - 1)) ** 4
    for x in range(PX): u = abs(2 * x / PX - 1) ** 5; p[x, y] = min(255, int(s + 50 * min(1, u + v)))
save("glass.png", g, (PX, PY), 0)
# the mouse pointers, in the order of PdaPointer: 3 by 2, light with a dark edge. The plugin gives them their colour
S = 128; q = 4; k = q * 2; atlas = Image.new("RGBA", (3 * S, 2 * S))
def pointer(n, draw):
    edge, fill = (Image.new("L", (S * q, S * q), 0) for _ in range(2)); draw(ImageDraw.Draw(edge), 3.5); draw(ImageDraw.Draw(fill), 0)
    im = Image.new("RGBA", edge.size, (12, 12, 12, 0)); im.putalpha(edge); im.paste((255, 255, 255, 255), (0, 0), fill); atlas.paste(im.resize((S, S), Image.LANCZOS), (n % 3 * S, n // 3 * S))
def poly(d, p, e):
    p = [(x * k, y * k) for x, y in p]; d.polygon(p, fill=255)
    if e: [d.line((a, b), fill=255, width=round(2 * e * k)) for a, b in zip(p, p[1:] + p[:1])]; [d.ellipse((x - e * k, y - e * k, x + e * k, y + e * k), fill=255) for x, y in p]
def bar_(d, x0, y0, x1, y1, r, e): d.rounded_rectangle(((x0 - e) * k, (y0 - e) * k, (x1 + e) * k, (y1 + e) * k), (r + e) * k, fill=255)
def disc(d, r, e, hole=0):
    d.ellipse(((32 - r - e) * k, (32 - r - e) * k, (32 + r + e) * k, (32 + r + e) * k), fill=255)
    if hole: d.ellipse(((32 - hole + e) * k, (32 - hole + e) * k, (32 + hole - e) * k, (32 + hole - e) * k), fill=0)
def p_arrow(d, e): poly(d, [(4, 4), (4, 48), (15, 38), (22, 55), (31, 51), (24, 35), (39, 35)], e)
def p_hand(d, e):
    bar_(d, 20, 5, 28, 42, 4, e); [bar_(d, x, y, x + 7.4, 44, 3.7, e) for x, y in ((28.6, 22), (36.6, 24), (44.6, 28))]
    bar_(d, 20, 34, 52, 57, 8, e); poly(d, [(20, 44), (12, 33), (8, 37), (20, 54)], e)
def p_cross(d, e): [bar_(d, *r, 1, e) for r in ((30.2, 6, 33.8, 24), (30.2, 40, 33.8, 58), (6, 30.2, 24, 33.8), (40, 30.2, 58, 33.8))]; disc(d, 2.4, e)
def p_ring(d, e): disc(d, 20, e, 15); disc(d, 2.4, e)
def p_dot(d, e): disc(d, 9, e)
def p_pen(d, e): poly(d, [(4, 4), (8, 19), (45, 56), (56, 45), (19, 8)], e)
for n, f in enumerate((p_arrow, p_hand, p_cross, p_ring, p_dot, p_pen)): pointer(n, f)
atlas.save(OUT / "pointer.png", optimize=True)
# the battery beside the clock, 22 by 12 of the page's units (ScreenBars.cs): a thin frame, and a solid one for a number
q = 64; B = (22 * 6, 12 * 6); new_ = lambda: Image.new("L", (22 * q, 12 * q), 0); r = lambda a, b, c, e, v, round_=0, **k_: d.rounded_rectangle((a * q, b * q, c * q - 1, e * q - 1), round_ * q, fill=v, **k_)
m = new_(); d = ImageDraw.Draw(m); r(19, 4.2, 21.6, 7.8, 255, 1); r(0, 1, 20, 11, 255, 2.9); r(.75, 1.75, 19.25, 10.25, 0, 2.2); save("battery.png", m, B)
m = new_(); d = ImageDraw.Draw(m); r(18, 4.1, 22, 7.9, 255, 1.4); d.rectangle((0, 0, 20.7 * q, 12 * q), fill=0); r(0, .4, 20, 11.6, 255, 3.5); save("battery_full.png", m, B)
# the frame for the dark screen, twice as large but with a line that is not twice as thick
m = new_(); d = ImageDraw.Draw(m); r(19, 4.2, 21.5, 7.8, 255, 1); r(0, 1, 20, 11, 255, 2.7); r(.7, 1.7, 19.3, 10.3, 0, 2.05); save("battery_large.png", m, (22 * 12, 12 * 12))
