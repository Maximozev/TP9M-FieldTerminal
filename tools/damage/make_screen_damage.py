"""The damage on the screen: assets/damage/screen_N.bin, read by ScreenDamage.cs. Run: python tools/damage/make_screen_damage.py

Every mark has a birth: the wear (0 to 1, stored times 250) at which it appears, so cracks grow. One set fits every device, the screens
have the same shape. Deflated bytes, the highest row first:
  cracks    1480 x 976    how strong, then birth
  pieces    1024 x 676    how the piece of glass leans to the right, then down (128: not at all, 1 up = 1/500), then birth (255: never)
  scratches 1024 x 676    how strong, then birth (only seen where light falls on the glass)
  page      740 x 488     what the dot becomes, then birth (255: never)
"""
import sys, zlib
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw
from scipy.ndimage import distance_transform_edt as edt, gaussian_filter, label
from scipy.spatial import cKDTree

OUT = Path(__file__).resolve().parents[2] / "assets" / "damage"
SEEDS = [417, 52, 808, 1313]
WIDE, HIGH, FINE = 168.0, 110.8, 11   # the glass in mm, pixels per mm it is drawn with
CRACKS, SCRATCHES, PAGE = (1480, 976), (1024, 676), (740, 488)
# What a dot can be, the same list is in ScreenDamage.cs. The first seven are single dots, INK is the dark that runs out of a broken place and
# gets darker there, DIM is a row that hardly works, and the last ones are the colours of broken rows: the page is still to be seen through them.
BLACK, RED, GREEN, BLUE, PINK, CYAN, WHITE, INK, DIM, ROW_RED, ROW_GREEN, ROW_BLUE, ROW_PINK, ROW_CYAN = range(14)


class Sheet:
    """Scratches: lines that have nothing to do with each other."""
    def __init__(self): self.lines = []

    def line(self, points, widths, births, lights=None):
        """lights: how much of the light each part catches, 0 to 1."""
        for i, (a, b, w, t) in enumerate(zip(points[:-1], points[1:], widths, births)): self.lines.append((t, a, b, w, 1 if lights is None else lights[i]))

    def draw(self, size):
        """How strong and born when, both as bytes of that size."""
        k = FINE * 2
        full = int(WIDE * k), int(HIGH * k)
        mark, born = Image.new("L", full), Image.new("L", full, 255)
        on, when = ImageDraw.Draw(mark), ImageDraw.Draw(born)
        for t, a, b, w, shine in sorted(self.lines, key=lambda q: -q[0]):
            p = [(a[0] * k, a[1] * k), (b[0] * k, b[1] * k)]
            wide = max(1, w * k)
            light = int(np.clip((110 + w * 500) * shine, 0, 255))
            on.line(p, fill=light, width=int(round(wide)))
            when.line(p, fill=int(t * 250), width=int(wide + 10))
            r = wide / 2
            on.ellipse((p[1][0] - r, p[1][1] - r, p[1][0] + r, p[1][1] + r), fill=light)
        return np.asarray(mark.resize(size, Image.BOX)), np.asarray(born.resize(size, Image.NEAREST))


class Tip:
    """The end of a crack that is still growing."""
    def __init__(self, at, angle, length, width, name, forks=0, bend=0.):
        self.at, self.angle, self.length, self.width, self.name, self.forks, self.bend = np.array(at, float), angle, length, width, name, forks, bend
        self.gone, self.glint, self.path = 0., 0., [np.array(at, float)]


class Pane(Sheet):
    """Glass that breaks as glass does: cracks run from where it was hit, bend a little, fork, and end where they meet another one. What lies between them
    are pieces, and each of them leans its own way."""
    STEP, CELL = .3, .3

    def __init__(self, rng):
        super().__init__()
        self.rng, self.taken, self.names, self.hits = rng, np.zeros((int(HIGH / self.CELL) + 2, int(WIDE / self.CELL) + 2), np.int32), 0, []

    def name(self): self.names += 1; return self.names

    def cell(self, p): return int(p[1] / self.CELL), int(p[0] / self.CELL)

    def grow(self, tips, t0, t1, free=0.):
        """All of them at the same time. free: so far from its start a crack does not mind the others."""
        rng, STEP = self.rng, self.STEP
        most = max(t.length for t in tips)
        tips, ended = list(tips), []
        while tips:
            for t in list(tips):
                # Straight for a while, with a hint of a curve, then a small sharp turn.
                if rng.random() < STEP / 9: t.angle += rng.normal() * .13; t.bend = rng.normal() * .006
                t.angle += t.bend * STEP
                to = t.at + STEP * np.array([np.cos(t.angle), np.sin(t.angle)])
                t.gone += STEP
                share = t.gone / t.length
                birth = t0 + (t1 - t0) * min(1, t.gone / most)
                out = not (0 < to[0] < WIDE and 0 < to[1] < HIGH)
                other = 0 if out else self.taken[self.cell(to)]
                hit = other not in (0, t.name) and t.gone > free
                # Which way a crack stands decides how much light it throws back, and that changes slowly along it.
                t.glint = .93 * t.glint + rng.normal() * .14
                shine = float(np.clip(.74 + .20 * np.cos(2 * t.angle + .9) + .55 * t.glint, .38, 1))
                self.line([t.at, to], [t.width * (1 - .66 * share ** .8) * rng.uniform(.8, 1.2)], [birth], [shine])
                if t.width > .1 and rng.random() < .07 * (1 - share):   # a flat chip at its side
                    side, long = t.angle + rng.choice([-1, 1]) * rng.uniform(.25, .7), rng.uniform(.35, 1.3)
                    e = t.at + long * np.array([np.cos(side), np.sin(side)])
                    self.line([t.at, e], [rng.uniform(.05, .16)], [min(1, birth + .02)], [rng.uniform(.35, .8)])
                if not out:
                    if other == 0: self.taken[self.cell(to)] = t.name
                t.at = to
                t.path.append(to)
                if out or hit or share >= 1:
                    tips.remove(t)
                    if share >= 1 and not hit and not out: ended.append(t)
                elif t.forks and .15 < share < .8 and rng.random() < t.forks * STEP / (.65 * t.length):
                    t.forks -= 1
                    lean = rng.uniform(.22, .5) * rng.choice([-1, 1])
                    new = Tip(to, t.angle + lean, (t.length - t.gone) * rng.uniform(.5, 1), t.width * (1 - .72 * share ** .7) * .85, self.name(), max(0, t.forks - 1))
                    new.at = to + 1.5 * STEP * np.array([np.cos(new.angle), np.sin(new.angle)])   # clear of the one it leaves
                    self.line([to, new.at], [new.width], [birth], [shine])
                    new.gone = 0.
                    t.angle -= lean * .35
                    tips.append(new)
        return ended

    def hit(self, p, radius, t0, t1, rays, width):
        """Rays first, then rings from ray to ray, and crushed glass in the middle. Gives back the rays, they can go on later."""
        rng, p = self.rng, np.array(p, float)
        self.hits.append((p, radius, t0))
        angles = np.linspace(0, 2 * np.pi, rays, False) + rng.uniform(0, 6) + rng.normal(size=rays) * 1.5 / rays
        tips = [Tip(p + .9 * np.array([np.cos(a), np.sin(a)]), a, radius * np.clip(rng.lognormal(-.25, .45), .35, 1.8), width * rng.uniform(.7, 1.2), self.name(), int(rng.integers(0, 3))) for a in angles]
        every = list(tips)
        ended = self.grow(tips, t0, t1, 1.5)
        for _ in range(int(radius * .9)):   # hairs out of the crushed middle
            a, r = rng.uniform(0, 6.3), rng.uniform(.3, 1.6)
            far = r + rng.gamma(2, radius * .045)
            q = [p + d * np.array([np.cos(a + e), np.sin(a + e)]) for d, e in ((r, 0), ((r + far) / 2, rng.normal() * .03), (far, rng.normal() * .05))]
            self.line(q, [rng.uniform(.05, .13), rng.uniform(.04, .08)], [t0 + .01, t0 + .02], [rng.uniform(.4, 1), rng.uniform(.3, .7)])
        self.rings(p, every, radius, t0 + .4 * (t1 - t0), t1 + .02, width)
        return ended

    def rings(self, p, rays, radius, t0, t1, width):
        rng = self.rng
        def at(ray, r):
            away = [np.hypot(*(q - p)) for q in ray.path]
            return next((q for q, d in zip(ray.path, away) if d >= r), None)
        way = sorted(rays, key=lambda t: np.arctan2(*(t.path[min(6, len(t.path) - 1)] - p)[::-1]))
        for r in radius * np.array([.07, .13, .22, .34, .5, .7]):
            for one, two in zip(way, way[1:] + way[:1]):
                if rng.random() > .86 - .95 * r / radius: continue
                a, b = at(one, r * rng.uniform(.68, 1.35)), at(two, r * rng.uniform(.68, 1.35))
                if a is None or b is None: continue
                (ra, ta), (rb, tb) = [(np.hypot(*(q - p)), np.arctan2(*(q - p)[::-1])) for q in (a, b)]
                turn = (tb - ta + np.pi) % (2 * np.pi) - np.pi
                if abs(turn) > 1.3: continue
                n = max(3, int(abs(turn) * r / self.STEP))
                sag, own, before, glint = rng.choice([-.02, .02, .05]) * rng.uniform(.3, 1), self.name(), a, rng.uniform(.45, 1)   # not inwards: that is a spider's web
                kink, off = rng.uniform(.3, .7), rng.normal() * .07
                for i in range(1, n + 1):
                    f = i / n
                    q = ta + turn * f
                    chord = ra * rb * np.sin(abs(turn)) / max(1e-6, ra * np.sin(abs(turn) * f) + rb * np.sin(abs(turn) * (1 - f)))   # straight from one to the other
                    d = chord * (1 + sag * 4 * f * (1 - f) + off * min(f / kink, (1 - f) / (1 - kink)))
                    here = p + d * np.array([np.cos(q), np.sin(q)])
                    if not (0 < here[0] < WIDE and 0 < here[1] < HIGH): break
                    other = self.taken[self.cell(here)]
                    self.line([before, here], [width * .62 * rng.uniform(.8, 1.2)], [t0 + (t1 - t0) * r / radius], [glint * rng.uniform(.8, 1.1)])
                    if other not in (0, own, one.name) and 2 < i < n - 1: break   # it met another crack
                    if other == 0: self.taken[self.cell(here)] = own
                    before = here

    def finish(self, size, small):
        """The cracks, and which way every piece leans: its slopes to the right and down, and when it came loose."""
        rng, (w, h) = self.rng, size
        mark, born = (x.astype(np.float32) for x in self.draw(size))
        yy, xx = np.mgrid[0:h, 0:w]
        mx, my = (xx + .5) / w * WIDE, (yy + .5) / h * HIGH
        lines = mark > 26
        near = np.full((h, w), 1e9, np.float32)
        for p, radius, t0 in self.hits:   # crushed: many small grains, the smallest in the middle
            d = np.hypot(mx - p[0], my - p[1]); near = np.minimum(near, d)
            size_ = min(1., .45 + radius / 60) * 2.3
            a, r = rng.uniform(0, 2 * np.pi, 110), size_ * 1.3 * rng.random(110) ** .8
            grains = np.stack([p[0] + r * np.cos(a), p[1] + r * np.sin(a)], -1)
            y0, y1, x0, x1 = (int(np.clip(v, 0, m)) for v, m in (((p[1] - 5) / HIGH * h, h), ((p[1] + 5) / HIGH * h, h), ((p[0] - 5) / WIDE * w, w), ((p[0] + 5) / WIDE * w, w)))
            part = slice(y0, y1), slice(x0, x1)
            where = np.stack([mx[part], my[part]], -1)
            dist, which = cKDTree(grains).query(where, k=2)
            whole_ = np.hypot(*(grains - p).T) < size_ * rng.uniform(.62, 1.1, 110)   # its rim is that of the grains
            inside = whole_[which[..., 0]] & (d[part] < 1.5 * size_)
            seam = (dist[..., 1] - dist[..., 0] < .09) & inside
            white = rng.uniform(.08, .8, 110)[which[..., 0]] * np.clip(1.2 - .8 * d[part] / size_, .15, 1) * 255
            light = np.where(seam, 130 + 120 * rng.random(110)[which[..., 1]], white) * inside
            stronger = light > mark[part]
            mark[part][stronger], born[part][inside] = light[stronger], np.minimum(born[part][inside], (t0 + .012 * d[part][inside]) * 250)
            lines[part] |= seam
        pieces, n = label(~lines)
        i = edt(pieces == 0, return_distances=False, return_indices=True)
        whole = pieces[i[0], i[1]]
        area = np.bincount(whole.ravel(), minlength=n + 1) * (WIDE / w) * (HIGH / h)
        away = np.minimum(np.bincount(whole.ravel(), near.ravel(), n + 1) / np.maximum(np.bincount(whole.ravel(), minlength=n + 1), 1), 1e3)
        # A piece is loose when the last crack around it is there.
        rim = lines & (born < 255)
        loose = np.zeros(n + 1)
        order = np.argsort(born[rim]); ids = whole[rim][order]; values = born[rim][order]
        at = np.argsort(ids, kind="stable"); ids, values = ids[at], values[at]
        first, count = np.unique(ids, return_index=True)[1], np.unique(ids, return_counts=True)
        for k, start, many in zip(count[0], first, count[1]): loose[k] = values[start + int(.93 * (many - 1))]
        steep = (.016 + .125 * np.exp(-away / 13)) * np.clip(1.25 - area / 2600, .12, 1)
        lean = rng.normal(size=(n + 1, 2)) * steep[:, None]
        lean[loose == 0] = 0
        pick = lambda v: v[np.clip(((np.arange(small[1]) + .5) * h / small[1]).astype(int), 0, h - 1)][:, np.clip(((np.arange(small[0]) + .5) * w / small[0]).astype(int), 0, w - 1)]
        slopes = [pick(np.clip(np.rint(128 + lean[:, k] * 500), 1, 255).astype(np.uint8)[whole]) for k in (0, 1)]
        when = pick(np.where(loose > 0, np.clip(loose + 2, 1, 250), 255).astype(np.uint8)[whole])
        mark = np.clip(mark, 0, 255).astype(np.uint8)
        return mark, np.where(mark > 0, born, 0).astype(np.uint8), *slopes, when


def make(number):
    rng = np.random.default_rng(SEEDS[number])
    # The first set is as it was drawn. In the others it was hit elsewhere.
    def near(x, y, by=1.0): return (x, y) if number == 0 else (float(x + rng.uniform(-26, 26) * by), float(y + rng.uniform(-15, 15) * by))
    first = near(112, 40)
    glass = Pane(np.random.default_rng(SEEDS[number] + 5))
    tip = lambda at, angle, length, width, forks: Tip(at, angle, length, width, glass.name(), forks)
    glass.grow([tip(near(167.9, 17, 0) if number == 0 else (167.9, float(rng.uniform(10, 45))), 2.72, 96, .22, 2)], .28, .42)
    glass.grow([tip((.1, HIGH - .1 - .5 * i), a, l, .28, f) for i, (a, l, f) in enumerate(((-.12, 62, 1), (-.42, 105, 2), (-.78, 78, 2), (-1.2, 60, 1)))], .42, .54, 4)
    rays = glass.hit(first, 34, .58, .64, 14, .30)
    for ray in rays: ray.length, ray.gone, ray.forks, ray.width = float(glass.rng.uniform(35, 95)), 0., 2, ray.width * .62
    if rays: glass.grow(rays, .72, .80)      # the same cracks run on
    glass.hit(near(42, 70), 40, .82, .87, 13, .28)
    glass.hit(near(143, 90, .6), 34, .88, .93, 11, .27)

    scratched = Sheet()
    for _ in range(85):
        p = np.array([rng.uniform(0, WIDE), rng.uniform(0, HIGH)])
        a, l, t = rng.normal(.5, .7), rng.gamma(2, 6), rng.uniform(.06, .8)
        scratched.line([p + np.array([np.cos(a + .1 * k), np.sin(a + .1 * k)]) * l * k / 3 for k in range(4)], [rng.uniform(.03, .1)] * 3, [t] * 3)

    w, h = PAGE
    colour, born = np.zeros((h, w), np.uint8), np.full((h, w), 255, np.uint8)
    def put(y, x, c, t):   # the mark that comes first stays
        new = born[y, x] > int(t * 250)
        born[y, x][new], colour[y, x][new] = int(t * 250), c
    moved = lambda by: 0 if number == 0 else int(rng.integers(-by, by + 1))
    yy, xx = np.mgrid[0:h, 0:w]   # the ink runs out of the broken place, in tongues
    noise = [gaussian_filter(rng.normal(size=(h, w)), s) for s in (30, 12, 4)]
    a, b, c = (n / n.std() for n in noise)
    ink = np.zeros((h, w), bool)
    for cx, cy, r, t0, t1 in ((first[0] / WIDE * w, first[1] / HIGH * h, 128, .68, 1.), (0, h, 150, .60, .97)):
        away = np.hypot(xx - cx, (yy - cy) * 1.15) / r
        away = away + (.17 * a + .07 * b + .012 * c) * np.clip(away * 2, 0, 1)
        t = t0 + (t1 - t0) * np.clip(away, 0, 9)
        new = (t < .995) & (t * 250 < born)
        colour[new], born[new] = INK, (t[new] * 250).astype(np.uint8)
        ink |= away < .8
    # A row that is broken lights up all along or goes out. It is cut where the ink is, or ends on its way.
    def row(at, size, c, t, down, from_far, share=1.):
        for i in range(at, at + size):
            if not 0 <= i < (w if down else h): continue
            line = ink[:, i] if down else ink[i]
            free = ~line[::-1] if from_far else ~line
            n = min(len(free) if free.all() else int(np.argmin(free)), int(share * len(free)))
            where = slice(len(free) - n, len(free)) if from_far else slice(0, n)
            put(where if down else slice(i, i + 1), slice(i, i + 1) if down else where, c, t)
    for _ in range(150):
        x, y, z = rng.integers(0, w - 3), rng.integers(0, h - 3), rng.choice([1, 1, 2])
        if not ink[y, x]: put(slice(y, y + z), slice(x, x + z), BLACK if rng.random() < .8 else 1 + rng.integers(6), rng.uniform(.2, .85))
    for cx, cy, t in ((560 + moved(70), 330 + moved(60), .42), (210 + moved(90), 130 + moved(60), .55)):
        for _ in range(60):   # close together in the middle, a few further out
            x, y = np.clip((rng.normal(size=2) * rng.choice([3, 5, 11]) + (cx, cy)).astype(int), 0, (w - 2, h - 2)); z = rng.choice([1, 1, 2])
            put(slice(y, y + z), slice(x, x + z), BLACK, t + rng.uniform(0, .15))
    a, b, c, d = moved(60), moved(60), moved(40), moved(50)
    for x, z, k, t, share in ((497 + a, 1, BLACK, .38, 1), (499 + a, 1, ROW_PINK, .46, 1), (188 + b, 1, ROW_BLUE, .5, .62), (612 + c, 2, BLACK, .57, 1), (615 + c, 1, ROW_RED, .57, .8),
                              (301 + d, 1, ROW_CYAN, .66, 1), (303 + d, 3, DIM, .7, 1), (90, 1, ROW_GREEN, .72, .45)): row(x, z, k, t, True, bool(rng.random() < .5), share)
    e, f = moved(50), moved(50)
    for y, z, k, t, share in ((151 + e, 1, BLACK, .48, 1), (377 + f, 1, ROW_CYAN, .62, .7), (380 + f, 3, DIM, .64, 1), (70, 1, ROW_RED, .78, .55)): row(y, z, k, t, False, bool(rng.random() < .5), share)
    # Whole bundles of rows go, one after the other and from the middle out: most of them dark, some only dim, few in a colour.
    def bundle(at, size, t0, t1, down):
        for i in range(size):
            out = abs(2 * (i + .5) / size - 1)
            if rng.random() < .12 + .62 * out ** 4: continue
            kind = rng.choice([BLACK, DIM, ROW_BLUE, ROW_PINK, ROW_GREEN], p=[.665, .30, .015, .01, .01])
            t = t0 + (t1 - t0) * float(np.clip(.75 * out + .35 * rng.random(), 0, 1))
            put(slice(0, h) if down else slice(at + i, at + i + 1), slice(at + i, at + i + 1) if down else slice(0, w), kind, t)
    bundle(640 + moved(36), 62, .80, .93, True)
    bundle(300 + moved(60), 74, .88, .99, False)

    parts = [*glass.finish(CRACKS, SCRATCHES), *scratched.draw(SCRATCHES), colour, born]
    for at in (5,): parts[at + 1] = np.where(parts[at] == 0, 0, parts[at + 1])   # packs better
    # Only the change along a row is kept, see ScreenDamage.Read.
    raw = b"".join(np.diff(p.astype(np.int16), axis=1, prepend=0).astype(np.uint8).tobytes() for p in parts)
    pack = zlib.compressobj(9, zlib.DEFLATED, -15)
    OUT.mkdir(parents=True, exist_ok=True)
    data = pack.compress(raw) + pack.flush()
    (OUT / f"screen_{number}.bin").write_bytes(data)
    return number, len(raw), len(data)


if __name__ == "__main__":
    with ProcessPoolExecutor(4) as pool:
        for number, raw, packed in pool.map(make, range(len(SEEDS))): print(f"screen_{number}.bin: {raw} -> {packed}")
