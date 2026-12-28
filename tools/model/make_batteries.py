"""Makes the batteries: two cells (alkaline, GreenBat) and the rechargeable pack, their shapes and their pictures. All of it is drawn here, nothing comes
from the game. The outer sizes are fixed: the hands of the battery change are fitted to them.
Run: python make_batteries.py <build folder>, then pack_textures.py on the T_PDA_Battery_*.png in it.
Mesh space: x along the battery, the plus end at +x. Its +z side is what the player sees during a change, with -y up."""
import sys, os, math, struct
import numpy as np
from PIL import Image, ImageDraw, ImageFont

OUT = sys.argv[1]; SIZE = 2048; UP = 2; FONTS = "C:/Windows/Fonts/"; rng = np.random.default_rng(7)
CELL, PACK, DISC = 17.5, 15.5, 13.0          # points per millimetre
def font(mm, scale, name="bahnschrift.ttf", style="Bold"):
    f = ImageFont.truetype(FONTS + name, max(4, int(mm * 1.38 * scale * UP)))
    if name.startswith("bahn"): f.set_variation_by_name(style)
    return f

class Sheet:
    """A piece of the picture in millimetres, x to the right and y down, drawn twice as large: colour, shine, smoothness and height."""
    def __init__(self, w, h, scale):
        self.w, self.h, self.k = w, h, scale * UP; size = (round(w * scale) * UP, round(h * scale) * UP)
        self.colour = Image.new("RGB", size); self.shine, self.smooth, self.high = (Image.new("F", size, 0) for _ in range(3)); self.scale = scale
    def _on(self, mask, colour, shine, smooth, high):
        box = mask
        if colour is not None: self.colour.paste(colour, (0, 0), box)
        for im, v in ((self.shine, shine), (self.smooth, smooth), (self.high, high)):
            if v is not None:
                a = np.asarray(im).copy(); m = np.asarray(box, np.float32) / 255; a[:] = a * (1 - m) + v * m; im.paste(Image.fromarray(a), (0, 0))
    def shape(self, draw, colour=None, shine=None, smooth=None, high=None):
        m = Image.new("L", self.colour.size); draw(ImageDraw.Draw(m)); self._on(m, colour, shine, smooth, high)
    def box(self, x0, y0, x1, y1, r=0., **v): k = self.k; self.shape(lambda d: d.rounded_rectangle([x0*k, y0*k, x1*k - 1, y1*k - 1], r*k, 255), **v)
    def frame(self, x0, y0, x1, y1, r, wide, **v): k = self.k; self.shape(lambda d: d.rounded_rectangle([x0*k, y0*k, x1*k, y1*k], r*k, None, 255, max(1, round(wide*k))), **v)
    def disc(self, x, y, r, **v): k = self.k; self.shape(lambda d: d.ellipse([(x-r)*k, (y-r)*k, (x+r)*k, (y+r)*k], 255), **v)
    def poly(self, points, **v): k = self.k; self.shape(lambda d: d.polygon([(x*k, y*k) for x, y in points], 255), **v)
    def line(self, points, wide, **v): k = self.k; self.shape(lambda d: d.line([(x*k, y*k) for x, y in points], 255, max(1, round(wide*k)), "curve"), **v)
    def text(self, s, x, y, mm, anchor="lm", style="Bold", turn=0, name="bahnschrift.ttf", wide=99., **v):
        """wide: so many millimetres are free for it, and it gets smaller when it needs more."""
        k = self.k; f = font(mm, self.scale, name, style); f = font(mm * min(1, wide*k / f.getlength(s)), self.scale, name, style)
        if not turn: return self.shape(lambda d: d.text((x*k, y*k), s, 255, f, anchor), **v)
        b = f.getbbox(s, anchor="lt"); t = Image.new("L", (b[2] + 8, b[3] + 8)); ImageDraw.Draw(t).text((4, 4), s, 255, f, "lt"); t = t.rotate(turn, expand=True)
        m = Image.new("L", self.colour.size); m.paste(t, (round(x*k - t.width/2), round(y*k - t.height/2))); self._on(m, *(v.get(q) for q in ("colour", "shine", "smooth", "high")))
    def bars(self, x, y, w, h, seed, **v):
        r = np.random.default_rng(seed); at = x; todo = []
        while at < x + w: wide = r.choice([.14, .14, .28, .42]); todo.append((at, wide)); at += wide + r.choice([.14, .28, .28, .42])
        k = self.k; self.shape(lambda d: [d.rectangle([a*k, y*k, (a+b)*k, (y+h)*k], 255) for a, b in todo if a + b < x + w], **v)
    def bin(self, x, y, s, **v):            # do not throw away
        self.poly([(x-.36*s, y-.30*s), (x+.36*s, y-.30*s), (x+.26*s, y+.45*s), (x-.26*s, y+.45*s)], **v); self.line([(x-.46*s, y-.40*s), (x+.46*s, y-.40*s)], .10*s, **v)
        self.line([(x-.5*s, y-.5*s), (x+.5*s, y+.5*s)], .09*s, **v); self.line([(x+.5*s, y-.5*s), (x-.5*s, y+.5*s)], .09*s, **v)
    def cycle(self, x, y, s, **v):          # three arrows
        for i in range(3):
            a = [math.radians(-90 + 120*i + t) for t in np.linspace(12, 88, 9)]; p = [(x + .42*s*math.cos(q), y + .42*s*math.sin(q)) for q in a]; self.line(p, .11*s, **v)
            e, q = p[-1], a[-1]; c, n = (-math.sin(q), math.cos(q)), (math.cos(q), math.sin(q)); self.poly([(e[0]+n[0]*.17*s, e[1]+n[1]*.17*s), (e[0]-n[0]*.17*s, e[1]-n[1]*.17*s), (e[0]+c[0]*.26*s, e[1]+c[1]*.26*s)], **v)
    def bolt(self, x, y, s, **v): self.poly([(x+.10*s, y-.5*s), (x-.28*s, y+.08*s), (x-.02*s, y+.08*s), (x-.10*s, y+.5*s), (x+.28*s, y-.10*s), (x+.02*s, y-.10*s)], **v)
    def sign(self, x, y, s, plus, **v):
        self.box(x-.5*s, y-.12*s, x+.5*s, y+.12*s, **v)
        if plus: self.box(x-.12*s, y-.5*s, x+.12*s, y+.5*s, **v)
    def done(self, grain=1., wraps=False):
        size = (self.colour.width // UP, self.colour.height // UP); c = np.asarray(self.colour.resize(size, Image.LANCZOS), np.float32) / 255
        s, g, h = (np.asarray(im.resize(size, Image.BOX), np.float32).copy() for im in (self.shine, self.smooth, self.high)); H, W = h.shape
        # Wear: faint, and never in blotches. Fine scratches take off a little of the print, and the hands leave it a touch uneven.
        soft = Image.fromarray(rng.random((max(2, H//90), max(2, W//90))).astype(np.float32)); uneven = np.asarray(soft.resize(size, Image.BICUBIC)) - .5
        if wraps: b = np.clip(np.minimum(np.arange(H), H - 1 - np.arange(H)) / 60, 0, 1)[:, None]; uneven = uneven * b
        fine = rng.normal(0, 1, (H, W)).astype(np.float32); marks = Image.new("L", (W*2, H*2)); d = ImageDraw.Draw(marks)
        for _ in range(int(W * H / 26000 * grain)):
            x, y, a, l = rng.random()*W*2, rng.random()*H*2, rng.normal(0, .5), rng.gamma(2, 26); d.line([(x, y), (x + l*math.cos(a), y + l*math.sin(a))], int(40 + 110*rng.random()), int(rng.integers(1, 3)))
        m = np.asarray(marks.resize(size, Image.BOX), np.float32) / 255 * .55
        c = c * (1 + .05*uneven[..., None] + .010*fine[..., None]); c = c + (c.mean(-1, keepdims=True)*.6 + .22 - c) * (m*.5)[..., None]
        return np.clip(c, 0, 1), np.clip(s * (1 + .10*uneven), 0, 1), np.clip(g + .05*uneven - .16*m, 0, 1), h - .010*m

# colours as the game has them, a little darker than print
WHITE, BLACK, COPPER, GOLD, STEEL = (206, 204, 196), (17, 17, 18), (176, 112, 62), (188, 150, 88), (132, 129, 122)
LABEL = dict(shine=.24, smooth=.66); METAL = dict(shine=.62, smooth=.70)
INK = dict(shine=.24, smooth=.66)

# ------------------------------------------------------------ the labels of the cells: x from the minus end, y around
LONG = 47.9; FROM = -.0247                  # the label runs from here, in metres, to where the shoulder at the plus end begins to fall
def seam(s, colour):                        # the label overlaps itself on the side the player does not see first
    y = s.h * .25 - 1.0; s.box(0, y, s.w, y + .16, colour=colour, high=.02); s.box(0, y - 1.6, s.w, y, high=.05)
def cell_alkaline():
    s = Sheet(LONG, 2*math.pi*7.15, CELL); h = s.h; s.box(0, 0, s.w, h, colour=(34, 35, 38), high=.06, **LABEL)
    s.box(32.6, 0, s.w, h, colour=COPPER, shine=.55, smooth=.72); s.box(32.0, 0, 32.35, h, colour=GOLD, shine=.6, smooth=.72); s.box(31.35, 0, 31.5, h, colour=GOLD, shine=.6, smooth=.72)
    s.box(0, 0, .9, h, colour=COPPER, shine=.55, smooth=.72); seam(s, (24, 24, 26))
    for y, face in ((h*.5, 0), (0, 1), (h, 1)):
        copper, white, grey = dict(colour=(204, 134, 78), shine=.5, smooth=.7), dict(colour=WHITE, **INK), dict(colour=(134, 134, 132), **INK)
        s.sign(42.4, y, 5.0, True, colour=(30, 26, 24), **INK)
        if not face:
            s.text("AA", 5.4, y - .2, 7.2, wide=10.6, **copper); s.text("ALKALINE", 17.4, y - 2.5, 2.9, wide=13.0, **white); s.text("ЩЕЛОЧНАЯ", 17.4, y + .5, 1.75, style="SemiBold", wide=13.0, **grey)
            s.box(17.4, y + 2.15, 30.4, y + 2.3, **copper); s.text("LR6   1.5 V", 17.4, y + 3.8, 1.75, wide=13.0, **copper); s.sign(3.0, y, 2.2, False, **white)
        else:
            s.text("LR6", 4.6, y - 3.2, 2.6, **white); s.text("1.5 V", 12.6, y - 3.2, 2.6, **copper)
            for i, line in enumerate(("НЕ ЗАРЯЖАТЬ, НЕ ВСКРЫВАТЬ,", "НЕ БРОСАТЬ В ОГОНЬ.", "DO NOT RECHARGE OR OPEN.")): s.text(line, 4.6, y - .6 + i*1.35, .95, style="SemiBold", wide=17.0, **grey)
            s.text("ГОДЕН ДО 03-2034", 4.6, y + 3.9, 1.05, style="SemiBold", **white); s.bin(23.4, y - 2.9, 3.0, **white); s.cycle(28.0, y - 2.9, 3.2, **white); s.bars(22.4, y + .3, 8.0, 3.6, 3, **white)
    for x in np.arange(33.6, 38.6, .62): s.box(x, 0, x + .16, h, colour=(150, 92, 50), shine=.5, smooth=.6, high=.045)
    s.box(46.9, 0, s.w, h, colour=(26, 26, 28)); return s
def cell_green():
    s = Sheet(LONG, 2*math.pi*7.4, CELL); h = s.h; green, pale, deep = (40, 112, 62), (120, 186, 92), (22, 66, 40)
    s.box(0, 0, s.w, h, colour=green, high=.06, **LABEL); s.box(0, 0, 5.4, h, colour=(150, 150, 144), shine=.5, smooth=.7); s.box(5.4, 0, 5.75, h, colour=pale, **INK); s.box(6.2, 0, 6.35, h, colour=pale, **INK)
    s.box(41.2, 0, s.w, h, colour=deep, **INK); s.box(40.6, 0, 40.9, h, colour=pale, **INK); seam(s, (30, 90, 50))
    white = dict(colour=WHITE, **INK)
    for y, face in ((h*.5, 0), (0, 1), (h, 1)):
        light = dict(colour=(150, 205, 120), **INK); s.sign(44.2, y, 3.6, True, **white); s.sign(2.8, y, 2.4, False, colour=(36, 40, 38), **INK)
        if not face:
            for i in range(3): s.poly([(7.4 + i*1.5, y + 6.4), (8.2 + i*1.5, y + 6.4), (11.4 + i*1.5, y + 3.4), (10.6 + i*1.5, y + 3.4)], colour=pale, **INK)
            s.text("GREENBAT", 7.6, y - 1.7, 4.9, wide=27.0, **white); s.text("LITHIUM  AA", 16.4, y + 3.2, 2.0, wide=14.5, **light); s.text("3.6 V", 39.6, y + 3.2, 2.0, "rm", wide=7.0, **white); s.box(16.4, y + 5.0, 39.6, y + 5.15, **light); s.bolt(37.6, y - 1.7, 5.6, **light)
        else:
            s.text("ЛИТИЕВЫЙ ЭЛЕМЕНТ", 7.6, y - 4.0, 1.7, wide=20.5, **white); s.text("ER14505   3.6 V   2700 mAh", 7.6, y - 1.7, 1.25, wide=20.5, **light)
            for i, line in enumerate(("НЕ ЗАРЯЖАТЬ. НЕ НАГРЕВАТЬ ВЫШЕ 85 °C.", "DO NOT RECHARGE, CRUSH OR BURN.")): s.text(line, 7.6, y + .5 + i*1.4, .95, style="SemiBold", wide=21.0, **white)
            s.text("LOT 1127-04", 7.6, y + 4.2, 1.05, style="SemiBold", **light); s.bin(31.4, y - 2.8, 3.0, **white); s.cycle(36.2, y - 2.8, 3.2, **white); s.bars(30.0, y + .5, 8.8, 3.6, 5, **white)
    return s
def cap(plus, ring):                        # an end: distance along its surface from the middle
    s = Sheet(20, 20, DISC); s.box(0, 0, 20, 20, colour=ring, high=.06, **LABEL)
    if plus:
        s.disc(10, 10, 7.0, colour=(52, 50, 48), shine=.3, smooth=.4, high=0); s.disc(10, 10, 6.3, colour=STEEL, high=0, **METAL); s.disc(10, 10, 3.55, colour=(148, 145, 138), high=0, **METAL); s.disc(10, 10, .5, colour=(100, 97, 92), high=-.05)
        for i in range(3): a = math.radians(90 + 120*i); s.disc(10 + 4.6*math.cos(a), 10 + 4.6*math.sin(a), .55, colour=(20, 19, 18), shine=.1, smooth=.2, high=-.2)
    else:
        s.disc(10, 10, 6.2, colour=(96, 93, 88), shine=.45, smooth=.5, high=0); s.disc(10, 10, 5.7, colour=STEEL, high=0, **METAL)
        for r, up in ((4.4, -.05), (4.1, 0), (2.2, -.05), (1.95, 0)): s.disc(10, 10, r, high=up)
        for a in (.4, 1.3, 2.7, 4.1): s.line([(10, 10), (10 + 3.4*math.cos(a), 10 + 3.4*math.sin(a))], .07, colour=(168, 165, 158), smooth=.55)
    return s

# ------------------------------------------------------------ the pack
PL, PH, PD, PR, PB = 101.2, 31.0, 13.4, 3.2, 1.0        # length, height, depth, radius of the corners and of the edges
SHELL = dict(colour=(43, 46, 51), shine=.16, smooth=.40)
def pack_face(front):
    s = Sheet(PL, PH, PACK); s.box(0, 0, PL, PH, high=0, **SHELL)
    white, black, red, grey = (dict(colour=c, shine=.2, smooth=.5) for c in ((196, 194, 186), (24, 24, 25), (158, 44, 34), (96, 96, 94)))
    def label(x0, y0, x1, y1, tone): s.box(x0 - .25, y0 - .25, x1 + .25, y1 + .25, 1.45, colour=(30, 32, 35), high=-.12); s.box(x0, y0, x1, y1, 1.2, high=-.03, **tone)
    if front:
        label(9.0, 3.6, 71.5, 27.4, white); s.box(9.0, 3.6, 71.5, 10.4, 1.2, **black); s.box(9.0, 8.4, 71.5, 10.4, **black); s.box(9.0, 10.4, 71.5, 11.1, **red)
        s.bolt(12.6, 7.0, 5.0, colour=(222, 160, 52), shine=.2, smooth=.5); s.text("АККУМУЛЯТОР", 16.0, 7.05, 3.5, **white); s.text("Li-Ion", 69.6, 7.05, 3.0, "rm", colour=(222, 160, 52), shine=.2, smooth=.5)
        s.text("3.7 V", 11.2, 14.9, 4.0, wide=12.6, **black); s.text("5200 mAh", 25.6, 14.9, 4.0, wide=25.0, **black); s.text("RECHARGEABLE BATTERY PACK   19.2 Wh", 11.2, 19.1, 1.5, **black)
        for i, line in enumerate(("ЗАРЯЖАТЬ ТОЛЬКО ШТАТНЫМ УСТРОЙСТВОМ. НЕ ВСКРЫВАТЬ,", "НЕ НАГРЕВАТЬ ВЫШЕ 60 °C. CHARGE 4.2 V MAX.")): s.text(line, 11.2, 21.9 + i*1.55, 1.05, style="SemiBold", wide=41.0, **grey)
        s.text("S/N 0451-7730-26", 11.2, 25.7, 1.2, style="SemiBold", **black); s.bars(54.2, 13.0, 15.4, 6.0, 11, **black); s.text("0 4517730 26", 61.9, 20.2, 1.1, "mm", style="SemiBold", **black); s.bin(57.6, 24.0, 3.6, **black); s.cycle(64.2, 24.0, 3.9, **black)
        # the contacts
        s.box(77.6, 5.4, 89.2, 25.6, 1.0, colour=(20, 20, 21), shine=.1, smooth=.3, high=-.28)
        for i, name in enumerate(("+", "T", "D", "−")):
            y = 7.9 + i*5.07; s.box(78.8, y - 1.7, 86.0, y + 1.7, .5, colour=(186, 132, 72), shine=.62, smooth=.72, high=-.10); s.box(79.4, y - .12, 85.4, y + .12, colour=(150, 100, 52), high=-.13)
            if name in "+−": s.sign(87.6, y, 1.4, name == "+", colour=(170, 168, 160))
            else: s.text(name, 87.6, y, 1.7, "mm", colour=(170, 168, 160))
        s.poly([(74.6, 13.6), (74.6, 17.4), (76.6, 15.5)], colour=(170, 168, 160), shine=.16, smooth=.4)
    else:
        label(30.0, 6.0, 71.0, 25.0, dict(colour=(212, 156, 48), shine=.2, smooth=.5)); s.poly([(33.2, 21.4), (45.0, 21.4), (39.1, 10.6)], **black); s.poly([(35.2, 20.3), (43.0, 20.3), (39.1, 13.0)], colour=(212, 156, 48)); s.bolt(39.1, 17.4, 5.0, **black)
        s.text("ВНИМАНИЕ", 47.4, 10.4, 3.0, wide=21.6, **black)
        for i, line in enumerate(("НЕ ЗАМЫКАТЬ КОНТАКТЫ", "НЕ ПРОТЫКАТЬ", "НЕ БРОСАТЬ В ОГОНЬ")): s.text(line, 47.4, 14.2 + i*2.5, 1.45, style="SemiBold", wide=21.6, **black)
    for i in range(6):                      # ribs for the fingers at both ends
        for x in (2.6 + i*.95,) + ((92.6 + i*.95,) if front else (93.0 + i*.95,)): s.box(x, 5.0, x + .45, PH - 5.0, .2, high=.16, colour=(52, 55, 60), smooth=.46)
    return s
def pack_side():
    s = Sheet(PL, PD, PACK); s.box(0, 0, PL, PD, high=0, **SHELL); s.box(0, PD/2 - .16, PL, PD/2 + .16, colour=(24, 25, 27), high=-.14)
    for x in (22, 50.6, 79): s.box(x - 3.2, PD/2 - 1.5, x + 3.2, PD/2 + 1.5, .5, colour=(38, 40, 44), high=-.10); s.box(x - 2.6, PD/2 - .9, x + 2.6, PD/2 + .9, .4, colour=(47, 50, 55), high=.02)
    return s
def pack_end(plus):
    s = Sheet(PD, PH, PACK); s.box(0, 0, PD, PH, high=0, **SHELL); s.box(PD/2 - .16, 0, PD/2 + .16, PH, colour=(24, 25, 27), high=-.14)
    for y in (PH/2 - 6.5, PH/2 + 6.5): s.box(PD/2 - 3.4, y - 4.6, PD/2 + 3.4, y + 4.6, .7, colour=(20, 20, 21), shine=.1, smooth=.3, high=-.22); s.box(PD/2 - 2.7, y - 3.9, PD/2 + 2.7, y + 3.9, .5, colour=(186, 132, 72), shine=.62, smooth=.72, high=-.08)
    if plus: s.sign(PD/2, PH/2, 1.8, True, colour=(170, 168, 160))
    return s

# ------------------------------------------------------------ one picture of all
SHEETS = dict(aa=(cell_alkaline(), True), green=(cell_green(), True), aa_plus=(cap(True, (26, 26, 28)), False), aa_minus=(cap(False, COPPER), False), green_plus=(cap(True, (22, 66, 40)), False), green_minus=(cap(False, (150, 150, 144)), False),
    front=(pack_face(True), False), back=(pack_face(False), False), side=(pack_side(), False), end_plus=(pack_end(True), False), end_minus=(pack_end(False), False))
GAP = 8; colour, shine, smooth, high = np.zeros((SIZE, SIZE, 3), np.float32), *(np.zeros((SIZE, SIZE), np.float32) for _ in range(3)); normal = np.zeros((SIZE, SIZE, 3), np.float32); normal[..., 2] = 1; PLACE = {}
def put(name, x, y):
    s, wraps = SHEETS[name]; c, a, g, h = s.done(wraps=wraps); H, W = h.shape; assert x >= GAP and y >= GAP and x + W + GAP <= SIZE and y + H + GAP <= SIZE, (name, x, y, W, H)
    mode = [(GAP, GAP), (GAP, GAP)]; up = np.pad(h, mode, "edge")
    if wraps: up[:GAP] = up[H:H + GAP]; up[H + GAP:] = up[GAP:2*GAP]
    b = up.copy(); b[1:-1, 1:-1] = (up[1:-1, 1:-1]*4 + up[:-2, 1:-1]*2 + up[2:, 1:-1]*2 + up[1:-1, :-2]*2 + up[1:-1, 2:]*2 + up[:-2, :-2] + up[2:, 2:] + up[:-2, 2:] + up[2:, :-2]) / 16
    du, dv = np.gradient(b, axis=1) * s.scale, -np.gradient(b, axis=0) * s.scale; n = np.stack([-du, -dv, np.ones_like(du)], -1); n[..., :2] = np.clip(n[..., :2], -1.2, 1.2); n /= np.linalg.norm(n, axis=-1, keepdims=True)
    at = np.s_[y - GAP:y + H + GAP, x - GAP:x + W + GAP]; edge = lambda q: np.pad(q, mode + [(0, 0)]*(q.ndim - 2), "edge") if not wraps else np.pad(np.pad(q, [(GAP, GAP), (0, 0)] + [(0, 0)]*(q.ndim - 2), "wrap"), [(0, 0), (GAP, GAP)] + [(0, 0)]*(q.ndim - 2), "edge")
    colour[at], shine[at], smooth[at], normal[at] = edge(c), edge(a), edge(g), n; PLACE[name] = (x, y, W, H); return x + W + 2*GAP, y + H + 2*GAP
x, _ = put("aa", GAP, GAP); x, low = put("green", x, GAP); y = GAP
for n in ("aa_plus", "aa_minus", "green_plus"): _, y = put(n, x, y)
right, y = put("front", GAP, low); _, y = put("back", GAP, y); _, end = put("side", GAP, y)
a, _ = put("end_plus", right, low); put("end_minus", a, low); put("green_minus", right, low + SHEETS["end_plus"][0].colour.height // UP + 2*GAP)
def uv(name, a, b):
    """a, b: 0 to 1 from the left and from the top of a piece."""
    x, y, w, h = PLACE[name]; return np.stack([(x + np.asarray(a)*w) / SIZE, 1 - (y + np.asarray(b)*h) / SIZE], -1)
def save(name, a): Image.fromarray((np.clip(a, 0, 1) * 255 + .5).astype(np.uint8)).save(os.path.join(OUT, f"T_PDA_Battery_{name}.png"))
half = lambda a: a.reshape(SIZE//2, 2, SIZE//2, 2, -1).mean((1, 3)); n = half(normal); n /= np.linalg.norm(n, axis=-1, keepdims=True); n = n*.5 + .5; one = np.ones_like(n[..., :1])
save("DiffuseSpec", np.concatenate([colour, shine[..., None]], -1)); save("Gloss", half(smooth).repeat(3, -1)); save("Normal", n); save("NormalPacked", np.concatenate([one, n[..., 1:2], one, n[..., 0:1]], -1))

# ------------------------------------------------------------ shapes
class Shape:
    def __init__(self): self.v, self.t = [], []; self.n = 0
    def grid(self, p, n, w):                # rows, columns, 3 and 2. Which way round is seen from the normals.
        h, k = p.shape[:2]; i = np.arange(h*k).reshape(h, k); a, b, c, d = i[:-1, :-1].ravel(), i[:-1, 1:].ravel(), i[1:, :-1].ravel(), i[1:, 1:].ravel(); t = np.concatenate([np.stack([a, b, c], 1), np.stack([b, d, c], 1)]); self.add(p.reshape(-1, 3), n.reshape(-1, 3), w.reshape(-1, 2), t)
    def add(self, p, n, w, t):
        x = np.cross(p[t[:, 1]] - p[t[:, 0]], p[t[:, 2]] - p[t[:, 0]]); t = t[np.linalg.norm(x, axis=1) > 1e-12]; x = np.cross(p[t[:, 1]] - p[t[:, 0]], p[t[:, 2]] - p[t[:, 0]]); wrong = (x * n[t].mean(1)).sum(1) < 0; t = t.copy(); t[wrong] = t[wrong][:, [0, 2, 1]]
        self.v.append(np.concatenate([p, n, w], 1)); self.t.append(t + self.n); self.n += len(p)
    def write(self, file):
        v, t = np.concatenate(self.v).astype("<f4"), np.concatenate(self.t); assert len(v) < 65535; open(os.path.join(OUT, file), "wb").write(struct.pack("<2i", len(v), t.size) + v.tobytes() + t.astype("<u2").tobytes())
        print(file, len(v), "points", len(t), "faces", "from", (v[:, :3].min(0)*1000).round(2), "to", (v[:, :3].max(0)*1000).round(2))
SIDES = 40
def lathe(shape, profile, where, sharp=38):
    """profile: x and radius in metres, from the minus end. Edges flatter than that angle are rounded."""
    p = np.array(profile); d = np.diff(p, axis=0); n = np.stack([-d[:, 1], d[:, 0]], 1); n /= np.linalg.norm(n, axis=1, keepdims=True); f = np.linspace(0, 2*np.pi, SIDES + 1); ring = np.stack([np.zeros_like(f), -np.sin(f), np.cos(f)], 1)
    for i in range(len(d)):
        def lean(j):
            if 0 <= j < len(d) and n[i] @ n[j] > math.cos(math.radians(sharp)): m = n[i] + n[j]; return m / np.linalg.norm(m)
            return n[i]
        P, N = [], []
        for q, m in ((p[i], lean(i - 1)), (p[i + 1], lean(i + 1))): P.append(ring*q[1] + (q[0], 0, 0)); N.append(ring*m[1] + (m[0], 0, 0))
        shape.grid(np.stack(P), np.stack(N), np.stack([where(i, 0, f, p), where(i, 1, f, p)]))
def cell(name, r, file):
    k = r / 7.15; b = 2.58*k; mm = lambda pts: [(x/1000, y/1000) for x, y in pts]; o = r - .7; s = Shape(); left = FROM*1000
    # minus end: a rim of the label around a plate that lies a little deeper. Then the label. Then the shoulder, the plate and the button.
    minus = mm([(-24.95, 0), (-24.95, 5.3*k), (-25.2, 5.6*k), (-25.2, o - .15), (-25.08, o + .12), (-24.7, r - .18)]); body = mm([(-24.7, r - .18), (-24.3, r), (22.55, r), (22.95, r - .10), (23.2, r - .22)]); plus = mm([(23.2, r - .22), (23.6, o), (23.6, o - .5), (23.35, o - .8), (23.35, b + .55), (23.55, b + .12), (24.65, b), (24.93, b - .18), (25.0, b - .5), (25.0, 0)])
    def flat(prof, piece, start):
        far = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(np.array(prof), axis=0), axis=1))]) * 1000; far = far if start else far[-1] - far; most = 9.6
        # the sheet has the button's edge, the plate and the label's rim at these distances
        if start: far = np.interp(far, [0, 5.3*k, far[4], far[-1]], [0, 5.7, 6.4, 8.4])
        else: edge, plate, rim = far[6], far[3], far[2]; far = np.interp(far, [0, edge, plate, rim, far[0]], [0, 3.55, 6.3, 7.05, 8.6])
        return lambda i, e, f, p: uv(piece, .5 + far[i + e]*np.cos(f)/20, .5 + far[i + e]*np.sin(f)/20)
    lathe(s, minus, flat(minus, name + "_minus", True)); wrap(s, body, name, left); lathe(s, plus, flat(plus, name + "_plus", False)); s.write(file)
def wrap(s, prof, name, left):
    """The label: the middle of its sheet is on the +z side, its upper edge towards -y, and its ends meet at the back."""
    p = np.array(prof); d = np.diff(p, axis=0); n = np.stack([-d[:, 1], d[:, 0]], 1); n /= np.linalg.norm(n, axis=1, keepdims=True); f = np.linspace(-np.pi, np.pi, SIDES + 1); ring = np.stack([np.zeros_like(f), -np.sin(f), np.cos(f)], 1); m = np.concatenate([n[:1], n[:-1] + n[1:], n[-1:]]); m /= np.linalg.norm(m, axis=1, keepdims=True)
    P = np.stack([ring*q[1] + (q[0], 0, 0) for q in p]); N = np.stack([ring*q[1] + (q[0], 0, 0) for q in m]); W = np.stack([uv(name, np.full_like(f, (q[0]*1000 - left) / LONG), .5 - f/(2*np.pi)) for q in p]); s.grid(P, N, W)
cell("aa", 7.15, "pda_battery_aa.mesh"); cell("green", 7.4, "pda_battery_green.mesh")

def pack():
    s = Shape(); L, H, D, R, B = PL/2, PH/2, PD/2, PR, PB; arc = np.linspace(0, np.pi/2, 7); bev = np.linspace(0, np.pi/2, 5)
    around = [(sx, sy, a) for sx, sy, turn in ((1, 1, 0), (-1, 1, 1), (-1, -1, 2), (1, -1, 3)) for a in arc + turn*np.pi/2]; out = np.array([(math.cos(a), math.sin(a)) for *_, a in around]); core = np.array([(sx*(L - R), sy*(H - R)) for sx, sy, _ in around])
    def ring(e): return core + out*(R - B + B*math.sin(e) if e < 9 else R)          # e: 0 on the face, 90 degrees on the side
    face = lambda q, up: uv("front" if up else "back", (q[:, 0] + L) / PL, (q[:, 1] + H) / PH if up else (H - q[:, 1]) / PH)
    for up in (True, False):
        z = 1 if up else -1; q = ring(0); p = np.concatenate([[[0, 0]], q]); P = np.column_stack([p, np.full(len(p), z*D)]); k = len(q); t = np.array([(0, 1 + i, 1 + (i + 1) % k) for i in range(k)]); s.add(P/1000, np.tile([0, 0, z*1.], (len(p), 1)), face(p, up), t)
        closed = np.r_[np.arange(k), 0]; Ps, Ns, Ws = [], [], []
        for e in bev: q = ring(e)[closed]; Ps.append(np.column_stack([q, np.full(k + 1, z*(D - B + B*math.cos(e)))])/1000); Ns.append(np.column_stack([out[closed]*math.sin(e), np.full(k + 1, z*math.cos(e))])); Ws.append(face(q, up))
        s.grid(np.stack(Ps), np.stack(Ns), np.stack(Ws))
    # The sides: long ones and ends, split in the middle of every corner.
    k = len(out); half_ = len(arc)//2; starts = [half_ + i*len(arc) for i in range(4)]
    for i, a in enumerate(starts):
        ids = [(a + j) % k for j in range(len(arc) + 1)]; q = core[ids] + out[ids]*R; row = lambda z: np.column_stack([q, np.full(len(q), z)])/1000; nn = np.column_stack([out[ids], np.zeros(len(q))])
        if i % 2 == 0: W = [uv("side", (q[:, 0] + L)/PL, np.full(len(q), .5 - z/PD)) for z in (D - B, B - D)]
        else: W = [uv("end_minus" if i == 1 else "end_plus", np.full(len(q), .5 + z/PD * (1 if i == 1 else -1)), (q[:, 1] + H)/PH) for z in (D - B, B - D)]
        s.grid(np.stack([row(D - B), row(B - D)]), np.stack([nn, nn]), np.stack(W))
    # The middle of the new one is where that of the old one was.
    for v in s.v: v[:, 0] -= .0001; v[:, 2] += .0001
    s.write("pda_battery_pack.mesh")
pack()
