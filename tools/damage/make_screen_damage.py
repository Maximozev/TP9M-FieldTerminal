"""The damage on the screen: assets/damage/screen_N.bin, read by ScreenDamage.cs. Run: python tools/damage/make_screen_damage.py

Every mark has a birth: the wear (0 to 1, stored times 250) at which it appears, so cracks grow. One set fits every device, the screens
have the same shape. Deflated bytes, the highest row first:
  cracks    1480 x 976    how strong, then birth
  scratches 1024 x 676    how strong, then birth (only seen where light falls on the glass)
  page      740 x 488     colour out of COLOURS, then birth (255: never)
"""
import sys, zlib
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw
from scipy.ndimage import gaussian_filter

OUT = Path(__file__).resolve().parents[2] / "assets" / "damage"
SEEDS = [417, 52, 808, 1313]
WIDE, HIGH, FINE = 168.0, 110.8, 11   # the glass in mm, pixels per mm it is drawn with
CRACKS, SCRATCHES, PAGE = (1480, 976), (1024, 676), (740, 488)
# The same list is in ScreenDamage.cs.
COLOURS = [(0, 0, 0), (255, 40, 40), (40, 255, 70), (60, 90, 255), (255, 60, 255), (60, 255, 255), (255, 255, 255), (7, 2, 16)]
BLACK, RED, GREEN, BLUE, PINK, CYAN, WHITE, INK = range(8)


class Sheet:
    def __init__(self): self.lines = []

    def line(self, points, widths, births):
        for a, b, w, t in zip(points[:-1], points[1:], widths, births): self.lines.append((t, a, b, w))

    def draw(self, size):
        """How strong and born when, both as bytes of that size."""
        k = FINE * 2
        full = int(WIDE * k), int(HIGH * k)
        mark, born = Image.new("L", full), Image.new("L", full, 255)
        on, when = ImageDraw.Draw(mark), ImageDraw.Draw(born)
        for t, a, b, w in sorted(self.lines, key=lambda q: -q[0]):
            p = [(a[0] * k, a[1] * k), (b[0] * k, b[1] * k)]
            wide = max(1, w * k)
            light = int(np.clip(110 + w * 500, 0, 255))
            on.line(p, fill=light, width=int(round(wide)))
            when.line(p, fill=int(t * 250), width=int(wide + 10))
            r = wide / 2
            on.ellipse((p[1][0] - r, p[1][1] - r, p[1][0] + r, p[1][1] + r), fill=light)
        return np.asarray(mark.resize(size, Image.BOX)), np.asarray(born.resize(size, Image.NEAREST))


def ray(sheet, rng, p, angle, length, width, t0, t1, fork=.35):
    """A crack in glass: long nearly straight pieces that seldom fork."""
    n = max(2, int(length / rng.uniform(7, 12)))
    points, b, forks = [np.array(p, float)], angle, []
    for i in range(n):
        b += rng.normal() * .09
        end = points[-1] + np.array([np.cos(b), np.sin(b)]) * length / n * rng.uniform(.7, 1.3)
        points.append(end)
        if i and rng.random() < fork / n * 1.6:
            forks.append((end, b + rng.choice([-1, 1]) * rng.uniform(.3, .65), length * (1 - i / n) * rng.uniform(.3, .8), t0 + (t1 - t0) * i / n))
    k = 5
    fine = [points[i] + (points[i + 1] - points[i]) * j / k + rng.normal(size=2) * .05 * (j > 0) for i in range(n) for j in range(k)] + [points[-1]]
    m = len(fine) - 1
    sheet.line(fine, [width * (1 - .75 * i / m) * rng.uniform(.75, 1.25) for i in range(m)], [t0 + (t1 - t0) * i / m for i in range(m)])
    for end, a, l, t in forks: ray(sheet, rng, end, a, l, width * .6, t, t1 + .03, fork * .5)


def web(sheet, rng, p, radius, t0, t1, rays=13, width=.2):
    """Where it was hit."""
    p = np.array(p, float)
    angles = np.linspace(0, 2 * np.pi, rays, False) + rng.normal(size=rays) * .15
    lengths = radius * np.clip(rng.lognormal(-.35, .5, rays), .25, 1.7)
    for a, l in zip(angles, lengths): ray(sheet, rng, p, a, l, width, t0, t1)
    for r in radius * np.array([.05, .1, .17, .28, .43]):   # the pieces between the rays
        for i in range(rays):
            a, b = angles[i], angles[(i + 1) % rays] + (2 * np.pi if i == rays - 1 else 0)
            if rng.random() < .9 - 1.3 * r / radius and min(lengths[i], lengths[(i + 1) % rays]) > r and b > a:
                r1, r2 = r * rng.uniform(.82, 1.18, 2)
                sheet.line([p + r1 * np.array([np.cos(a), np.sin(a)]), p + r2 * np.array([np.cos(b), np.sin(b)])], [width * .7], [t0 + (t1 - t0) * r / radius])
    for _ in range(70):                                      # splinters
        a, r, d = rng.uniform(0, 6.3), abs(rng.normal()) * radius * .035, rng.uniform(0, 6.3)
        e = p + r * np.array([np.cos(a), np.sin(a)])
        sheet.line([e, e + rng.uniform(.4, 1.8) * np.array([np.cos(d), np.sin(d)])], [rng.uniform(.1, .5)], [t0 + .02 * rng.random()])


def make(number):
    rng = np.random.default_rng(SEEDS[number])
    # The first set is as it was drawn. In the others it was hit elsewhere.
    def near(x, y, by=1.0): return (x, y) if number == 0 else (float(x + rng.uniform(-26, 26) * by), float(y + rng.uniform(-15, 15) * by))
    first = near(112, 40)
    glass = Sheet()
    ray(glass, rng, near(168, 17, .5), 2.72, 92, .15, .28, .42, .7)
    for a, l in ((-.12, 62), (-.42, 100), (-.78, 74), (-1.2, 58)): ray(glass, rng, (0, HIGH), a, l, .22, .42, .54, .8)
    web(glass, rng, first, 48, .58, .66, 14)
    for p, r, t in ((first, 75, .74), (near(42, 70), 52, .82), (near(143, 90, .6), 40, .88)): web(glass, rng, p, r, t, t + .05, 16, .24)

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
    for _ in range(230):
        x, y, z = rng.integers(0, w - 3), rng.integers(0, h - 3), rng.choice([1, 2, 2, 3])
        put(slice(y, y + z), slice(x, x + z), BLACK if rng.random() < .6 else 1 + rng.integers(6), rng.uniform(.2, .85))
    for cx, cy, t in ((560 + moved(70), 330 + moved(60), .42), (210 + moved(90), 130 + moved(60), .55)):
        for _ in range(110):
            x, y = np.clip((rng.normal(size=2) * 9 + (cx, cy)).astype(int), 0, (w - 2, h - 2))
            put(slice(y, y + 2), slice(x, x + 2), BLACK, t + rng.uniform(0, .15))
    a, b, c, d = moved(60), moved(60), moved(40), moved(50)
    for x, z, k, t in ((497 + a, 2, BLACK, .38), (503 + a, 1, PINK, .46), (188 + b, 1, BLUE, .5), (612 + c, 3, BLACK, .57), (618 + c, 1, RED, .57),
                       (301 + d, 1, CYAN, .66), (305 + d, 5, BLACK, .7), (90, 1, GREEN, .72)): put(slice(0, h), slice(x, x + z), k, t)
    e, f = moved(50), moved(50)
    for y, z, k, t in ((151 + e, 2, BLACK, .48), (377 + f, 1, CYAN, .62), (381 + f, 4, BLACK, .64), (70, 1, RED, .78)): put(slice(y, y + z), slice(0, w), k, t)
    block, bar = 640 + moved(36), 300 + moved(60)
    put(slice(0, h), slice(block, block + 60), BLACK, .84)
    put(slice(bar, bar + 72), slice(0, w), BLACK, .93)
    for x in range(block, block + 60, 7): put(slice(0, h), slice(x, x + 1), 1 + x % 5, .84)
    yy, xx = np.mgrid[0:h, 0:w]   # the ink runs out of the broken place
    n, fine = gaussian_filter(rng.normal(size=(h, w)), 14), gaussian_filter(rng.normal(size=(h, w)), 5)
    n, fine = n / n.std(), fine / fine.std()
    for cx, cy, r, t0, t1 in ((first[0] / WIDE * w, first[1] / HIGH * h, 120, .7, .99), (0, h, 150, .62, .95)):
        away = np.hypot(xx - cx, (yy - cy) * 1.15) / r + .13 * n + .03 * fine
        t = t0 + (t1 - t0) * np.clip(away, 0, 9)
        new = (away < 1) & (t * 250 < born)
        colour[new] = np.where(away[new] > .93, INK, BLACK)
        born[new] = (t[new] * 250).astype(np.uint8)

    parts = [*glass.draw(CRACKS), *scratched.draw(SCRATCHES), colour, born]
    for at in (0, 2): parts[at + 1] = np.where(parts[at] == 0, 0, parts[at + 1])   # packs better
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
