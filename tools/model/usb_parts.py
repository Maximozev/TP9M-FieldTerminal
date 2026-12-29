"""What both USB drives have in common: the game's pictures as fine ones, the plug, the sheet that everything lies on, and sleeves with round edges.
Used by make_usb_key.py and make_usb_slider.py, which are run as: python <script> <build folder> <folder with flash_card_d.png> ..., then pack_textures.py on the T_PDA_Usb*.png.
The game's own files are not kept in this repository: the picture is in assets/content/items/infosubject/textures.bundle, the shapes are in item_flash_card_*.bundle beside it."""
import math, os, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy.ndimage import gaussian_filter, map_coordinates
from drawn import OUT, Shape, Sheet

SIZE, SCALE, GAP, K = 2048, 28., 8, .83                         # the picture, points per millimetre, the room between two pieces, and the size against the game's: there its plug is as large as a real one
GAME = np.asarray(Image.open(os.path.join(sys.argv[2], "flash_card_d.png")), np.float32) / 255
PLUG_W, PLUG_T = 14.5*K, 5.1*K; rng = np.random.default_rng(11)

def cut(x0, y0, x1, y1, turn):
    """A piece of the game's picture, in its points, turned so that the plug is up."""
    n = 6; y, x = np.mgrid[y0:y1:complex(0, int((y1 - y0)*n)), x0:x1:complex(0, int((x1 - x0)*n))]; a = np.stack([map_coordinates(GAME[..., i], [y - .5, x - .5], order=3, mode="nearest") for i in range(4)], -1); return turn(np.clip(a, 0, 1))
def noise(shape, sy, sx): n = gaussian_filter(rng.normal(size=shape).astype(np.float32), (sy, sx), mode="reflect"); return n/n.std()
def fit(a, size): return np.stack([np.asarray(Image.fromarray(a[..., i]).resize(size, Image.BICUBIC)) for i in range(a.shape[-1])], -1)
def step(a, lo, hi): t = np.clip((a - lo)/(hi - lo), 0, 1); return t*t*(3 - 2*t)

def metal(w, h, piece, holes=(), grain=1., along=True):
    """The game's metal, sharp. holes: what is drawn anew, (x0, y0, x1, y1) in millimetres: there the metal beside it goes on."""
    s = Sheet(w, h, SCALE); a = fit(piece, s.colour.size); H, W = a.shape[:2]; k = s.k
    for x0, y0, x1, y1 in holes:
        x0, y0, x1, y1 = (int(max(0, v)*k) for v in (x0, y0, x1, y1)); x1, y1 = min(x1, W), min(y1, H); n = y1 - y0; other = a[y0 - n:y0, x0:x1][::-1] if y0 >= n else a[y1:y1 + n, x0:x1][::-1]
        soft = np.zeros((H, W), np.float32); soft[y0:y1, x0:x1] = 1; soft = np.clip(gaussian_filter(soft, .25*k)*2 - 1, 0, 1)[y0:y1, x0:x1, None]; a[y0:y1, x0:x1] = a[y0:y1, x0:x1]*(1 - soft) + other*soft
    grey = a[..., :3].mean(-1); wide = gaussian_filter(grey, 1.2*k, mode="nearest"); marks = wide - gaussian_filter(grey, .05*k)
    # The marks get an edge, a little ragged, where the small picture had only a blur
    marks = marks + .012*noise((H, W), .035*k, .035*k); pit = step(marks, .035, .085); depth = np.clip(marks*2.0, 0, .26)
    tone = gaussian_filter(a[..., :3], (1.2*k, 1.2*k, 0), mode="nearest"); tint = np.array([1.0, .985, .93])
    run = ((lambda y, x: noise((H, W), y*k, x*k)) if along else (lambda y, x: noise((H, W), x*k, y*k)))
    lines = .5*run(2.2, .016) + .35*run(.9, .03) + .3*run(5, .07)
    c = tone*(1 + .024*grain*lines[..., None]) * (1 - (pit*depth)[..., None]*(2 - tint)); shine = gaussian_filter(a[..., 3], .3*k)*(1 - .55*pit) + .012*grain*lines
    s.colour = Image.fromarray((np.clip(c, 0, 1)*255 + .5).astype(np.uint8)); put = lambda v: Image.fromarray(v.astype(np.float32))
    s.shine = put(np.clip(shine, 0, 1)); s.smooth = put(np.clip(.60 - .22*pit + .018*grain*lines, 0, 1)); s.high = put(-.020*pit + .0011*grain*lines); return s

STEEL = dict(shine=.62, smooth=.66)
def plug(side_, length):
    q = 69.5/PLUG_W; piece = dict(front=(442, 2.8, 509, 72.3, lambda a: a.transpose(1, 0, 2)[:, ::-1]), back=(442, 105.3, 509, 174.7, lambda a: a.transpose(1, 0, 2)), side=(442, 77, 509, 101.3, lambda a: a.transpose(1, 0, 2)))[side_]
    wins = [] if side_ == "side" else [(9.6, 24.0), (43.7, 58.0)] if side_ == "front" else [(10.8, 25.0), (44.9, 59.4)]; w = PLUG_T if side_ == "side" else PLUG_W
    # stamped sheet, so it is not brushed
    grey = cut(*piece); s = metal(w, length, np.broadcast_to(grey.mean((0, 1)), (8, 8, 4)).astype(np.float32).copy(), grain=.35)
    s.box(-1, length - .9, w + 1, length + 1, colour=(104, 101, 96)); s.box(-1, -1, w + 1, .14, colour=(196, 192, 184), high=-.03)
    for a, b in wins:
        a, b, c, d = a/q, b/q, 26.6/q, 38/q; s.box(a - .16, c - .16, b + .16, d + .16, .28, colour=(176, 171, 163), high=-.05); s.box(a, c, b, d, .2, colour=(11, 11, 12), shine=.05, smooth=.3, high=-.35)
        if side_ == "front": s.box(a + .25, c + .75, b - .25, d - .05, .15, colour=(98, 95, 90), shine=.45, smooth=.6, high=-.16); s.box(a + .25, c + 1.25, b - .25, c + 1.4, colour=(158, 154, 147), high=-.10)      # the springs that hold it
    if side_ == "front":
        for a, b in ((16, 23.5), (42.5, 50.5)): s.box(a/q, 55.6/q, b/q, 59/q, .15, colour=(40, 39, 38), high=-.15)
        for dy, c in ((.05, (190, 186, 178)), (0., (128, 124, 117))): [s.text(n, x/q, 11.6/q + dy, 2.2, "mm", "Regular", colour=c, high=-.05) for n, x in zip("1415", (14, 25, 36, 47))]
    if side_ == "back":
        x, j = 37.7/q, 28.4/q; s.line([(x, -1), (x, 11.5/q), (j, 11.5/q), (j, 21.6/q), (x, 21.6/q), (x, length + 1)], .10, colour=(44, 42, 40), shine=.1, smooth=.3, high=-.12)
    return s
CAVE = (6.6*K, -.3*K, -2.0*K, 6.7*K)                             # half as wide as this, from here to here in z, and so deep
def mouth():
    s = Sheet(PLUG_W, PLUG_T, SCALE); s.box(0, 0, PLUG_W, PLUG_T, colour=(150, 146, 139), **STEEL); m = PLUG_T/2; s.box(PLUG_W/2 - CAVE[0], m + CAVE[1] + .05, PLUG_W/2 + CAVE[0], PLUG_T - .38, .1, colour=(38, 78, 128), shine=.12, smooth=.5, high=-.08); return s
def cave():
    s = Sheet(2*CAVE[0], CAVE[3], SCALE); s.box(0, 0, 20, 20, colour=(26, 54, 92), shine=.1, smooth=.45)
    for x in (-3.5, -1., 1., 3.5): s.box(CAVE[0] + x - .5, .5, CAVE[0] + x + .5, 5.2, .1, colour=(178, 138, 70), shine=.5, smooth=.7, high=.05)
    return s
def dark(): s = Sheet(4, 4, SCALE); s.box(0, 0, 4, 4, colour=(40, 39, 37), shine=.2, smooth=.45); return s


class Atlas:
    """All pieces on one picture, and where each of them is."""
    def __init__(self):
        self.colour, self.shine, self.smooth = np.zeros((SIZE, SIZE, 3), np.float32), *(np.zeros((SIZE, SIZE), np.float32) for _ in range(2)); self.normal = np.zeros((SIZE, SIZE, 3), np.float32); self.normal[..., 2] = 1; self.place = {}
    def put(self, name, s, x, y, grain=.5):
        c, a, g, hi = s.done(grain=grain); H, W = hi.shape; assert min(x, y) >= GAP and x + W + GAP <= SIZE and y + H + GAP <= SIZE, (name, x, y, W, H)
        up = np.pad(hi, GAP, "edge"); du, dv = np.gradient(up, axis=1)*s.scale, -np.gradient(up, axis=0)*s.scale; n = np.stack([np.clip(-du, -1.2, 1.2), np.clip(-dv, -1.2, 1.2), np.ones_like(du)], -1); n /= np.linalg.norm(n, axis=-1, keepdims=True)
        at = np.s_[y - GAP:y + H + GAP, x - GAP:x + W + GAP]; edge = lambda q: np.pad(q, [(GAP, GAP), (GAP, GAP)] + [(0, 0)]*(q.ndim - 2), "edge"); self.colour[at], self.shine[at], self.smooth[at], self.normal[at] = edge(c), edge(a), edge(g), n; self.place[name] = (x, y, W, H); return x + W + 2*GAP, y + H + 2*GAP
    def uv(self, name, a, b): x, y, w, h = self.place[name]; return np.stack([(x + np.clip(a, 0, 1)*w) / SIZE, 1 - (y + np.clip(b, 0, 1)*h) / SIZE], -1)
    def save(self, start):
        def one(name, a): Image.fromarray((np.clip(a, 0, 1)*255 + .5).astype(np.uint8)).save(os.path.join(OUT, f"{start}_{name}.png"))
        half = lambda a: a.reshape(SIZE//2, 2, SIZE//2, 2, -1).mean((1, 3)); n = half(self.normal); n /= np.linalg.norm(n, axis=-1, keepdims=True); n = n*.5 + .5; o = np.ones_like(n[..., :1])
        one("DiffuseSpec", np.concatenate([self.colour, self.shine[..., None]], -1)); one("Gloss", half(self.smooth).repeat(3, -1)); one("Normal", n); one("NormalPacked", np.concatenate([o, n[..., 1:2], o, n[..., 0:1]], -1))

def rounded(corners):
    """corners: (x, y of the middle of the arc, radius, from, to in degrees, steps), counter-clockwise."""
    P, O = [], []
    for x, y, r, a, b, m in corners:
        for t in np.radians(np.linspace(a, b, m)): o = (math.cos(t), math.sin(t)); P.append((x + r*o[0], y + r*o[1])); O.append(o)
    return np.array(P), np.array(O)
def box(s, uv, w, t, y0, y1, r, wide, thin, end, cave=None):
    """A sleeve along y with round edges. end: the picture of its end at y0."""
    pts, out = rounded([(sx*(w/2 - r), sz*(t/2 - r), r, a, a + 90, 5) for sx, sz, a in ((1, 1, 0), (-1, 1, 90), (-1, -1, 180), (1, -1, 270))]); k = len(pts); bev = [(y0, .12), (y0 + .12, 0), (y1, 0)]; tilt = [.7, 0, 0]
    for i in range(4):
        ids = np.arange(5*i + 2, 5*i + 8) % k; P, N, W = [], [], []
        for (y, inset), d in zip(bev, tilt):
            q = pts[ids] - out[ids]*inset; m = math.sqrt(1 - d*d); P.append(np.column_stack([q[:, 0], np.full(6, y), q[:, 1]])/1000); N.append(np.column_stack([out[ids][:, 0]*m, np.full(6, -d), out[ids][:, 1]*m])); b = np.full(6, (y - y0)/(y1 - y0))
            W.append(uv(wide[1], (q[:, 0] + w/2)/w, b) if i == 0 else uv(thin, (t/2 - q[:, 1])/t, b) if i == 1 else uv(wide[0], (w/2 - q[:, 0])/w, b) if i == 2 else uv(thin, (q[:, 1] + t/2)/t, b))
        s.grid(np.stack(P), np.stack(N), np.stack(W))
    inner = pts - out*.12; place = lambda q: uv(end, (w/2 - q[:, 0])/w, (q[:, 1] + t/2)/t); flat = lambda q, tri: s.add(np.column_stack([q[:, 0], np.full(len(q), y0), q[:, 1]])/1000, np.tile([0, -1., 0], (len(q), 1)), place(q), np.array(tri))
    if cave is None: return flat(np.concatenate([[[0, 0]], inner]), [(0, 1 + i, 1 + (i + 1) % k) for i in range(k)])
    # around the opening: from each point of the edge to the opening's nearest corner
    c, za, zb, deep = cave; hole = np.array([(c, za), (-c, za), (-c, zb), (c, zb)]); q = np.concatenate([inner, hole]); tri = []
    for i in range(k):
        j = (i + 1) % k; a, b = k + i//5, k + j//5; tri.append((i, j, a))
        if a != b: tri.append((j, b, a))
    flat(q, tri); y2 = y0 + deep
    def quad(a, b, c_, d, n, name): s.grid(np.array([[a, b], [d, c_]], float)/1000, np.tile(np.array(n, float), (2, 2, 1)), np.stack([uv(name, np.array([0., 1.]), np.full(2, v)) for v in (0., 1.)]))
    quad((-c, y0, za), (c, y0, za), (c, y2, za), (-c, y2, za), (0, 0, -1), "cave"); quad((-c, y0, zb), (c, y0, zb), (c, y2, zb), (-c, y2, zb), (0, 0, 1), "dark"); quad((c, y0, za), (c, y0, zb), (c, y2, zb), (c, y2, za), (-1, 0, 0), "dark"); quad((-c, y0, za), (-c, y0, zb), (-c, y2, zb), (-c, y2, za), (1, 0, 0), "dark"); quad((-c, y2, za), (c, y2, za), (c, y2, zb), (-c, y2, zb), (0, -1, 0), "dark")
