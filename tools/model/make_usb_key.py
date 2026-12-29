"""The game's Secure Flash drive as a USB stick for the port on both tablets: its shape at 83%, and its picture five times as fine. What the game's picture has stays where it is:
the metal, its marks, the print, the light, the hole. Print and edges are drawn anew over it, the grain of the metal is added. How to run it: see usb_parts.py.
Mesh space, in metres: 0 is where the fingertips hold it, y runs along it with the plug at -y, and -z is the side that the player sees."""
from usb_parts import *

WIDE, THICK, LOW, TOP = 26*K, 9.5*K, -24.7, 32.5; TALL = TOP - LOW
PLUG_END = -36.1; PLUG_L = -25.0 - PLUG_END
SEAL_W, SEAL_T, SEAL_END = 23.3*K, 6.7*K, -25.7
INK = dict(colour=(118, 116, 113), shine=.30, smooth=.40, high=-.012)
P = 122.5 / WIDE                                                 # the game's points in a millimetre

def printed(s, x, y, text, small):
    """The maker's sign and name. x, y: the middle of the ring, and the lines below it, in the game's points."""
    mid, top = x/P, y/P; ring = Image.new("L", s.colour.size); d = ImageDraw.Draw(ring); k = s.k; R, r = 20.7/P*k, 14.4/P*k; cx, cy = mid*k, top*k
    d.ellipse([cx - R, cy - R, cx + R, cy + R], 255); d.ellipse([cx - r, cy - r, cx + r, cy + r], 0); d.rectangle([cx - 30/P*k, cy - 5/P*k, cx - 10/P*k, cy + 5/P*k], 0); d.rectangle([cx - 29/P*k, cy - 3/P*k, cx + 11.7/P*k, cy + 3/P*k], 255)
    s._on(ring, *(INK[q] for q in ("colour", "shine", "smooth", "high")))
    for word, (y0, y1), wide, style in (("IRONKEY", text, 82, "Bold"), ("BY SLAVE", small, 41, "SemiBold")):
        # as high and as wide as in the game
        f = ImageFont.truetype("C:/Windows/Fonts/bahnschrift.ttf", 400); f.set_variation_by_name(style); b = f.getbbox(word); t = Image.new("L", (b[2] - b[0], b[3] - b[1])); ImageDraw.Draw(t).text((-b[0], -b[1]), word, 255, f)
        m = Image.new("L", s.colour.size); m.paste(t.resize((round(wide/P*k), round((y1 - y0)/P*k)), Image.LANCZOS), (round((x - 40.6)/P*k), round(y0/P*k))); s._on(m, *(INK[q] for q in ("colour", "shine", "smooth", "high")))
def light(s, x0, y0, x1, y1, r):
    """The light: a groove with a clear green rod in it, brighter in the middle."""
    s.box(x0 - .16, y0 - .16, x1 + .16, y1 + .16, r + .16, colour=(92, 96, 90), shine=.3, smooth=.4, high=-.10); s.box(x0 - .03, y0 - .03, x1 + .03, y1 + .03, r + .03, shine=.35, smooth=.85, high=.02)
    for t in np.linspace(0, 1, 16): g = .03 - .80*t; u = 1 - (1 - t)**2; s.box(x0 - g, y0 - g, x1 + g, y1 + g, max(.05, r + g), colour=tuple(round(a + (b - a)*u) for a, b in zip((200, 238, 192), (92, 205, 66))))

turned = lambda a: a[::-1, ::-1]; across = lambda a: np.rot90(a, 1)[::-1, ::-1]          # two ways the pieces lie in the game's picture
def front():
    s = metal(WIDE, TALL, cut(386.6, 184, 509.1, 508.2, turned), [(3, 32, 19.2, 47), (8.6, 47.8, 13, 60)]); printed(s, 61.4, 206.5, (235, 249), (253, 259.4)); light(s, 55.4/P, 280/P, 66.6/P, TALL + 9, 5.6/P); return s
def back():
    # x runs along it there, with the plug on the left
    s = metal(WIDE, TALL, cut(51.5, 50.6, 375.6, 173, lambda a: a.transpose(1, 0, 2)[:, ::-1]), [(3, 38.4, 19.2, 53.6)]); printed(s, 59.3, 244, (273, 287.4), (290.6, 297)); return s
SIDE = (65.7 + 2*2.53 + 9.8)*K
def side():
    s = metal(THICK, SIDE, cut(2.4, 2.3, 381.6, 47.1, lambda a: a.transpose(1, 0, 2)), [(1.6, 48.8, 6.4, 54.4), (-1, 65, 4, SIDE)]); x, y = 22/P, 293.6/P
    s.disc(x, y, 1.42, colour=(150, 149, 146), high=-.10); s.disc(x, y, 1.22, colour=(60, 59, 57), shine=.2, smooth=.4, high=-.35); s.disc(x, y, 1.08, colour=(9, 9, 9), shine=.02, smooth=.2, high=-.6)
    light(s, -9, SIDE - 5.6/P, 15/P, SIDE + 9, .4)
    return s
def low(): s = Sheet(WIDE, THICK, SCALE); s.box(0, 0, WIDE, THICK, colour=(150, 149, 146), shine=.5, smooth=.55); return s
def seal(w, h, slot=False):
    s = Sheet(w, h, SCALE); s.box(0, 0, w, h, colour=(38, 38, 39), shine=.08, smooth=.32)
    if slot: s.box(w/2 - PLUG_W/2 - .5, h/2 - PLUG_T/2 - .5, w/2 + PLUG_W/2 + .5, h/2 + PLUG_T/2 + .5, .5, colour=(14, 14, 15), high=-.15)
    return s

A = Atlas(); uv = A.uv; x = y = GAP
for name, piece in (("front", front()), ("back", back()), ("side", side())): x, _ = A.put(name, piece, x, GAP, 1.2)
for name, piece in (("plug", plug("front", PLUG_L)), ("plug_back", plug("back", PLUG_L)), ("cave", cave()), ("mouth", mouth()), ("seal", seal(SEAL_W, SEAL_T, True)), ("seal_side", seal(SEAL_W, 1.2))): _, y = A.put(name, piece, x, y)
under = A.place["front"][3] + 3*GAP; A.put("low", low(), GAP, under); A.put("plug_side", plug("side", PLUG_L), A.place["plug"][0] + A.place["plug"][2] + 2*GAP, GAP); A.put("dark", dark(), A.place["back"][0], under)
A.save("T_PDA_UsbKey")

s = Shape()
def slab(outline, out, thick, edge, sides, face, rear, n=5):
    """An outline with a thickness and round edges. outline: around it, in x and y, out: outwards there. sides: (first, last, what gives the picture's place) of each stretch. face, rear: the same for the two flat sides."""
    H = thick/2; a = np.linspace(0, np.pi/2, n); rows = [(-H + edge*(1 - math.sin(t)), edge*(1 - math.cos(t)), math.cos(t), -math.sin(t)) for t in a[::-1]] + [(H - edge*(1 - math.sin(t)), edge*(1 - math.cos(t)), math.cos(t), math.sin(t)) for t in a]
    for i, j, place in sides:
        ids = np.arange(i, j + 1) % len(outline); p, o = outline[ids], out[ids]; P, N, W = [], [], []
        for z, inset, flat, up in rows: q = p - o*inset; P.append(np.column_stack([q, np.full(len(q), z)])/1000); N.append(np.column_stack([o*flat, np.full(len(q), up)])); W.append(place(np.arange(len(ids)), np.full(len(q), (z + H)/thick)))
        s.grid(np.stack(P), np.stack(N), np.stack(W))
    inner = outline - out*edge; k = len(inner); c = inner.mean(0); q = np.concatenate([[c], inner])
    for z, up, place in ((-H, -1., face), (H, 1., rear)): s.add(np.column_stack([q, np.full(k + 1, z)])/1000, np.tile([0, 0, up], (k + 1, 1)), place(q), np.array([(0, 1 + i, 1 + (i + 1) % k) for i in range(k)]))
W2, R, r = WIDE/2, 3.2*K, .5                                    # large corners at the light's end, as the game's, small ones at the plug's
p, o = rounded([(-W2 + r, LOW + r, r, 180, 270, 4), (W2 - r, LOW + r, r, 270, 360, 4), (W2 - R, TOP - R, R, 0, 90, 12), (0, TOP - 1, 1, 90, 90, 1), (-W2 + R, TOP - R, R, 90, 180, 12)]); long = lambda ids: np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(p[ids], axis=0), axis=1))])
def along(ids): d = long(ids); return d/d[-1]
aR = along(np.arange(7, 21)); aL = along(np.array([0, *range(32, 19, -1)]))[::-1]            # from the plug's end to the middle of the light's end
slab(p, o, THICK, .42, [(0, 7, lambda i, z: uv("low", i/7, z)), (7, 20, lambda i, z: uv("side", z, aR[i])), (20, 33, lambda i, z: uv("side", z, aL[i]))],
     lambda q: uv("front", (W2 - q[:, 0])/WIDE, (q[:, 1] - LOW)/TALL), lambda q: uv("back", (q[:, 0] + W2)/WIDE, (q[:, 1] - LOW)/TALL))
box(s, uv, SEAL_W, SEAL_T, SEAL_END, LOW + .1, .4, ("seal_side", "seal_side"), "seal_side", "seal"); box(s, uv, PLUG_W, PLUG_T, PLUG_END, -25.0, .45, ("plug", "plug_back"), "plug_side", "mouth", CAVE)
s.write("pda_usb_key.mesh")
