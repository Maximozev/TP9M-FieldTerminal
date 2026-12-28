"""Draws the dirt and wear on the display's glass. assets/screen/glass_dust.png: how much light the dirt scatters, and in its alpha how well the glass
mirrors there. glass_gloss.png: how smooth it is. Everything is drawn here from noise and lines; no pictures are used. Run: python tools/screen/make_glass.py [out folder]"""
import math, os, sys
import numpy as np
from PIL import Image

W, H, K = 1024, 676, 2                                        # both sizes multiples of 4; drawn K times larger
w, h = W * K, H * K
rng = np.random.default_rng(417)
Y, X = np.mgrid[0:h, 0:w].astype(np.float32); X = (X + .5) / h; Y = (Y + .5) / h; A = w / h          # y down 0..1, x 0..A

def cloud(cells, octaves=4, turn=0., stretch=1.):
    """Smooth noise, 0 to 1."""
    c, s = math.cos(turn), math.sin(turn); u, v = X*c + Y*s + 3, (-X*s + Y*c) * stretch + 3 * stretch; out = 0; amp = 1.; total = 0
    for _ in range(octaves):
        gx, gy = u * cells, v * cells; ix, iy = gx.astype(int), gy.astype(int); fx, fy = gx - ix, gy - iy; fx = fx*fx*(3 - 2*fx); fy = fy*fy*(3 - 2*fy)
        iy -= iy.min(); ix -= ix.min(); g = rng.random((iy.max() + 2, ix.max() + 2)).astype(np.float32)
        out = out + amp * ((g[iy, ix]*(1 - fx) + g[iy, ix+1]*fx)*(1 - fy) + (g[iy+1, ix]*(1 - fx) + g[iy+1, ix+1]*fx)*fy); total += amp; amp *= .55; cells *= 2.03
    return np.clip((out / total - .5) * 1.6 + .5, 0, 1)
def step(v, a, b): t = np.clip((v - a) / (b - a), 0, 1); return t*t*(3 - 2*t)
def spot(x, y, rx, ry, turn=0.):
    c, s = math.cos(turn), math.sin(turn); dx, dy = X - x, Y - y; return np.sqrt(((dx*c + dy*s) / rx)**2 + ((-dx*s + dy*c) / ry)**2)

film = np.zeros((h, w), np.float32)
def smear(x, y, turn, length, width, power):
    """A gloved thumb dragged over the glass: streaks along the way, a soft end where it came off."""
    global film
    c, s = math.cos(turn), math.sin(turn); u = ((X - x)*c + (Y - y)*s) / length; v = (-(X - x)*s + (Y - y)*c) / width - .7*u*u
    body = np.exp(-np.abs(v)**3 * 1.6) * step(u, -.15, .12) * (1 - step(u, .45, 1.05)); streaks = cloud(4.5, 3, turn, 22.)
    film = np.maximum(film, power * body * (.45 + .65 * step(streaks, .20, .85)) * (.60 + .5*cloud(6, 3)))
def press(x, y, r, power, turn=0.):
    """Where a thumb rested: a grainy oval a little heavier at the rim."""
    global film
    d = spot(x, y, r, r*1.3, turn) + (cloud(16, 3) - .5) * .35; film = np.maximum(film, power * (1 - step(d, .55, 1.2)) * (.75 + .25*step(d, .3, .9)) * (.60 + .5*step(cloud(60, 2), .25, .75)))

for args in ((A - .05, .80, 3.75, .36, .085, .24), (A - .04, .60, 3.35, .28, .065, .18), (A - .10, .93, 3.30, .40, .055, .20), (.05, .84, -.55, .32, .075, .22), (.04, .66, -.15, .24, .060, .16), (.10, .95, -.12, .34, .050, .17), (A - .30, .10, 2.95, .22, .035, .08)): smear(*args)
for args in ((A - .085, .72, .060, .15, .5), (A - .15, .88, .052, .13, .8), (.080, .76, .058, .14, -.5), (.055, .52, .046, .08, -.3), (A - .06, .42, .046, .08, .3)): press(*args)
# somebody wiped it with a sleeve: wide faint arcs, most to be seen away from the middle
wipe = np.zeros_like(film)
for cx, cy, r, bw, p in ((.35, 1.55, 1.10, .16, .050), (1.15, 1.70, 1.22, .20, .045), (.75, -1.0, 1.22, .12, .035)):
    d = np.hypot(X - cx, Y - cy) - r; hair = np.interp(d, np.linspace(-.4, .4, 700), np.convolve(rng.random(706), np.ones(7)/7, "valid")); wipe += p * np.exp(-(d / bw)**2) * step(hair.astype(np.float32), .42, .62) * (.4 + .8*cloud(5, 3))
edge = np.minimum(np.minimum(X, A - X), np.minimum(Y, 1 - Y)); corner = np.minimum(np.hypot(X, Y), np.minimum(np.hypot(A - X, Y), np.minimum(np.hypot(X, 1 - Y), np.hypot(A - X, 1 - Y))))
grime = .09 * np.exp(-edge / .011) * (.35 + .9*cloud(12)) + .10 * np.exp(-(corner / .13)**1.5) * (.3 + cloud(14)) + .060 * cloud(4)
middle = 1 - .70 * np.exp(-(spot(A/2, .47, .56, .36))**4); a = (film + wipe + grime) * middle

marks = np.zeros_like(film)
def scratch(x, y, turn, length, width, power, bend=0.):
    c, s = math.cos(turn), math.sin(turn); r = length / 2 + abs(bend) + .004
    x0, x1 = (int(np.clip(v * h, 0, w)) for v in (x - r, x + r)); y0, y1 = (int(np.clip(v * h, 0, h)) for v in (y - r, y + r))
    if x1 <= x0 or y1 <= y0: return
    dx, dy = X[y0:y1, x0:x1] - x, Y[y0:y1, x0:x1] - y; u = (dx*c + dy*s) / (length / 2); v = -dx*s + dy*c - bend*u*u; fade = np.clip(1 - np.abs(u), 0, 1)**.6
    worn = np.interp(u, np.linspace(-1, 1, 18), .35 + .65*rng.random(18)); marks[y0:y1, x0:x1] = np.maximum(marks[y0:y1, x0:x1], np.clip(width/2 + .5 - np.abs(v)*h, 0, 1) * fade * worn * power)
for _ in range(150):
    x, y = rng.uniform(0, A), rng.uniform(0, 1); inner = math.exp(-(((x - A/2) / .55)**2 + ((y - .47) / .36)**2)**2)
    if rng.random() < .55 * inner: continue
    scratch(x, y, rng.normal(.3, .5) if rng.random() < .6 else rng.uniform(0, math.pi), min(.45, .05 * math.exp(rng.normal(0, .8))), rng.uniform(1.3, 2.2), rng.uniform(.10, .30) * (1 - .45*inner), rng.normal(0, .006))
for args in ((1.30, .20, .62, .23, 3.2, .72, .004), (.20, .30, 2.35, .16, 2.8, .60, -.003), (.47, .87, .12, .28, 2.8, .52, .006), (1.36, .55, 1.9, .10, 3.0, .62, .002), (1.02, .14, 2.8, .13, 2.0, .38, .003)): scratch(*args)
for _ in range(90):                                          # specks of dust, a few of them tiny hairs
    x, y = rng.uniform(0, A), rng.uniform(0, 1)
    if rng.random() < .5 * math.exp(-(((x - A/2) / .55)**2 + ((y - .47) / .36)**2)**2): continue
    if rng.random() < .1: scratch(x, y, rng.uniform(0, math.pi), rng.uniform(.012, .03), 1.8, .26, rng.uniform(-.004, .004)); continue
    r = rng.uniform(1.0, 2.6); j, i = int(y*h), int(x*w/A); y0, y1, x0, x1 = max(j - 5, 0), j + 6, max(i - 5, 0), i + 6; d = np.hypot(X[y0:y1, x0:x1]*h - i, (Y[y0:y1, x0:x1]*h - j) * rng.uniform(.8, 1.5)); marks[y0:y1, x0:x1] = np.maximum(marks[y0:y1, x0:x1], np.clip(r + .5 - d, 0, 1) * rng.uniform(.14, .45))
a = np.clip(1 - (1 - a) * (1 - marks), 0, .75)
small = np.asarray(Image.fromarray(a.astype(np.float32)).resize((W, H), Image.BOX)); small = np.clip(small + (rng.random(small.shape) - .5) / 255, 0, 1)      # a grain of noise hides steps
out = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(os.path.abspath(__file__)), "../../assets/screen")
byte = lambda v: np.round(np.clip(v, 0, 1) * 255).astype(np.uint8)
dust, gloss = byte((.015 + .16*small) * 8), byte(.84 - .5*small)          # eight times too bright: Glass.cs takes that back
Image.fromarray(np.dstack([dust, dust, dust, byte(1 - .4*small)])).save(os.path.join(out, "glass_dust.png"), optimize=True)
Image.fromarray(np.dstack([gloss, gloss, gloss])).save(os.path.join(out, "glass_gloss.png"), optimize=True); m = small[H//4:3*H//4, W//4:3*W//4]
print(f"mean {small.mean():.3f}, middle {m.mean():.3f}, highest {small.max():.2f}")
