"""Small things drawn by script: a picture in millimetres with its colour, shine, smoothness and height, and a shape that is written the way the mod reads it.
Used by make_batteries.py and the make_usb_*.py, which take the folder they write to as their first argument."""
import math, os, struct, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont

OUT = sys.argv[1]; UP = 2; FONTS = "C:/Windows/Fonts/"; rng = np.random.default_rng(7)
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
