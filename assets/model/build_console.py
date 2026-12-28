"""Builds the handheld console: a wide case with a thick grip on each side, two sticks, two touch pads, a cross, four round keys and shoulder keys.
The proportions follow handhelds of this kind; the shape is modelled here. Run: blender -b --factory-startup -P build_console.py -- <output folder> [texture size] [shape]"""
import os, sys; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import kit; from kit import *
from mathutils.geometry import delaunay_2d_cdt
W, H, D = .292, .114, .022; X0, Z0 = W/2, H/2
SH = .0960; SW = SH * .168 / .1108; SX, SZ = 0., .0010            # the same shape as the PDA's display, so the page is not stretched
POWER, PAD = (-.1330, .0060), (.1000, .0240)                      # under the left thumb; the right stick
STICKS = ((-.1000, .0240), PAD); CROSS = (-.1262, .0370); ROUND = (.1250, .0370); TOUCH = ((-.0985, -.0060), (.0985, -.0060)); OBLONG = ((-.0985, -.0330), (.0985, -.0330)); SMALL = ((-.1090, .0480), (.1090, .0480)); BY = .0088
LAMPS = ((-.1330, -.0110), (-.1330, -.0165))
STICK = .0085                                                     # so high a stick stands
BACK = [(-.080, .046, .2), (.080, .046, .9), (-.080, -.046, .5), (.080, -.046, 1.3), (-.028, .047, .4), (.028, .047, .8)]
OUT = [(X0, .020), (X0 - .0030, .0400), (X0 - .0170, .0520), (X0 - .0480, Z0), (-X0 + .0480, Z0), (-X0 + .0170, .0520), (-X0 + .0030, .0400), (-X0, .020), (-X0, -.0150), (-X0 + .0060, -.0350), (-X0 + .0230, -.0500), (-X0 + .0560, -Z0), (X0 - .0560, -Z0), (X0 - .0230, -.0500), (X0 - .0060, -.0350), (X0, -.0150)]
def front(text, shape, bar, arc):
    text("КП-2", -.0985, -.0252, .0036, ink="pale"); text("№ 0052", .0985, -.0252, .0030, ink="pale")
    x, z = ROUND
    for (dx, dz), t, ink in (((0, 1), "Т", "yellow"), ((0, -1), "К", "green"), ((-1, 0), "П", "pale"), ((1, 0), "О", "red")): text(t, x + dx*BY, z + dz*BY, .0044, ink=ink)
    text("ПИТ", POWER[0], POWER[1] - .0092, .0028, ink="pale")
    for x, z in OBLONG: bar(x, z, .0060, .0007, "pale")
    for i in range(3): bar(SMALL[1][0], SMALL[1][1] + .0009*(i - 1), .0030, .0004, "pale")
def back(text, shape, bar, arc):
    text("КП-2", 0, .0230, .0110, ink="pale"); text("ПЕРЕНОСНАЯ ИГРОВАЯ КОНСОЛЬ", 0, .0125, .0036, ink="pale"); text("7,4 В   5200 мА·ч", 0, .0065, .0030, ink="pale")
start("Console", (W, H, D), (SX, SZ, SW, SH), OUT, front, back,
    dents=[((-.1420, -.0080, .0300), .0050, 2.6), ((.1430, -.0070, -.0300), .0050, 2.6), ((-.1100, -.0100, -.0530), .0045, 2.2), ((.1200, -.0100, .0530), .0045, 2.2), ((-.0400, .011, .0100), .0060, 1.6), ((.0500, .011, -.0200), .0060, 1.8)],
    RIM=.0060,
    HELD=dict(front=[(-.140, -.010, .010, .030, .9), (.140, -.010, .010, .030, .9), (*POWER, .010, .7), (*PAD, .015, .8), (-.125, -.040, .018, .012, .7), (.125, -.040, .018, .012, .7)], back=[(-.120, -.010, .025, .040, .8), (.120, -.010, .025, .040, .8)]),
    TOUCHED=dict(front=[(*POWER, 1.), (*CROSS, .7), (*ROUND, .5)], back=[]),
    GREASY=dict(front=[(*POWER, .0105, .0115, 1.), (*PAD, .015, .015, .8), (*STICKS[0], .015, .015, .7), (*TOUCH[1], .012, .012, .7), (*TOUCH[0], .012, .012, .6)], back=[(-.115, .0, .025, .035, .7), (.115, .0, .025, .035, .7)]),
    SEAMS=dict(front=[(x, z, .0310, .0270, .003, .0008, .9) for x, z in TOUCH] + [(x, z, .0220, .0220, .011, .0010, 1.) for x, z in STICKS] + [(*POWER, .0100, .0100, .005, .0008, 1.)] + [(x, z, .0150, .0062, .003, .0007, .8) for x, z in OBLONG] + [(CROSS[0], CROSS[1], .0220, .0220, .006, .0008, .7)] + [(ROUND[0] + a, ROUND[1] + c, .0086, .0086, .0043, .0007, .8) for a, c in ((BY, 0), (-BY, 0), (0, BY), (0, -BY))], back=[]),
    SCREWS=dict(front=[], back=BACK), LABELS=dict(front=[(-.099, -.0252, .009, .003), (.099, -.0252, .010, .003), (POWER[0], POWER[1] - .0092, .005, .002)], back=[(0, .016, .045, .012)]))
SHELL = material("Shell", (.036, .038, .041), (.048, .049, .051), edge=(.150, .148, .140), chips=.85, bends=.12, rough=.66, spec=.20, edge_spec=.36, grain=.9, dirt=.95, scratches=.8, decal=True, rubbed=(.064, .065, .066), polish=.8, dust=.7, primer=(.024, .024, .025))
PANEL = material("Panel", (.0065, .0068, .0072), (.010, .010, .010), chips=0, rough=.24, spec=.42, grain=0, dirt=.55, scratches=.8, rubbed=(.012, .012, .012), polish=.5, dust=.55, dents=0)
BUTTON = material("Button", (.016, .0165, .0175), (.026, .026, .026), edge=(.060, .058, .054), chips=.5, rough=.55, spec=.24, edge_spec=.25, grain=.2, scratches=.6, dirt=.9, decal=True, rubbed=(.036, .036, .035), polish=.8, dust=.4, dents=0, primer=(.024, .024, .023))
TOUCHING = material("Touch", (.024, .025, .027), (.034, .034, .035), edge=(.070, .068, .064), chips=.4, rough=.58, spec=.22, edge_spec=.22, grain=.15, scratches=.9, dirt=.9, rubbed=(.050, .050, .050), polish=.9, dust=.5, dents=0, primer=(.02, .02, .02))
FRAME, STEEL, DARK, RED, LAMP, RUBBER = kit.FRAME, kit.STEEL, kit.DARK, kit.RED, kit.LAMP, kit.RUBBER
step = lambda v, a, b: (lambda t: t*t*(3 - 2*t))(min(1., max(0., (v - a) / (b - a))))

case = rounded(OUT, [.030, .016, .022, .060, .060, .022, .016, .030, .030, .022, .024, .060, .060, .024, .022, .030], 5)
outline = [V(p) for p in case(0)]
ends = [(outline[i], outline[(i+1) % len(outline)]) for i in range(len(outline))]
def far(p):
    """How far inside the outline."""
    return min((p - (a + (c - a) * min(1., max(0., (p - a).dot(c - a) / (c - a).length_squared)))).length for a, c in ends)
def depth(x, z):
    """How far the back stands behind the middle of the case: flat, with a round grip on each side that is fullest below its middle."""
    p = V((x, z)); grip = step(abs(x), .0860, .1200); full = 1 - .45*step(z, -.004, .050) - .22*step(-z, .018, .058); r = .0090 + .0190*grip; d = min(1., far(p) / r)
    return .0045 + (.0065 + .0245 * grip * full) * max(0., 1 - (1 - d)**2.3)**(1 / 2.3)
# front and sides as lofts, then the back as a net over the same outline
b = .0055; rings = [(0, .0045), (.0009, .0038), (.0009, .0026), (0, .0019), (0, F + b), (b*.05, F + b*.68), (b*.19, F + b*.41), (b*.41, F + b*.19), (b*.68, F + b*.05), (b, F), (b + .0020, F)]
vs = [(x, y, z) for d, y in rings for x, z in case(d)]; n = len(outline); fs = [(k*n + i, k*n + (i+1) % n, (k+1)*n + (i+1) % n, (k+1)*n + i) for k in range(len(rings) - 1) for i in range(n)] + [tuple(range((len(rings)-1)*n, len(rings)*n))]
finish("Front", vs, fs, SHELL)
def along(points, most):
    """The same outline with points no further apart than this, so that the round edge is not cut across."""
    out = []
    for p, q in zip(points, points[1:] + points[:1]):
        m = max(1, math.ceil((q - p).length / most)); out += [p.lerp(q, i / m) for i in range(m)]
    return out
rim = along(outline, .0030); offs = (0, .0002, .0008, .0018, .0032, .0050, .0072); at2, ties = [], []; m = len(rim)
for k, d in enumerate(offs): at2 += [V(p) for p in free([tuple(p) for p in rim])(d)]; ties += [(k*m + i, k*m + (i+1) % m) for i in range(m)]
edge = [V(p) for p in free([tuple(p) for p in outline])(.0085)]; g = .0024
def within(p): s = [(q.x - o.x) * (p.y - o.y) - (q.y - o.y) * (p.x - o.x) for o, q in zip(edge, edge[1:] + edge[:1])]; return all(v > 0 for v in s) or all(v < 0 for v in s)
for i in range(-int(X0 / g) - 1, int(X0 / g) + 2):
    for j in range(-int(Z0 / g) - 1, int(Z0 / g) + 2):
        p = V((i*g, j*g + (i % 2) * g / 2))
        if (abs(p.x) > .082 or i % 6 == 0 and j % 6 == 0 or abs(p.y) > .040 and i % 3 == 0) and within(p): at2.append(p)
co, _, tri, *_ = delaunay_2d_cdt(at2, ties, [], 0, 1e-7)
finish("Back", [(q.x, depth(q.x, q.y), q.y) for q in co], [tuple(t) for t in tri], SHELL)
# black glass around the display
gw, gh = SW + 2*kit.RIM, SH + 2*kit.RIM - .0025
block("Groove", SX, SZ, gw + .0010, gh + .0010, .0050, F + .001, F - .00006, .00005, DARK, 5); block("Panel", SX, SZ, gw, gh, .0045, F, F - .00085, .0004, PANEL, 6); solid("Mask", box(SX, SZ, SW + .0010, SH + .0010), .0008, F, F - .0006, .0001, DARK, 2)
# sticks stand in a round collar; the left one does not move
def stick(x, z):
    turned("Shaft", x, z, F, [(.0036, -.001), (.0036, .0050), (.0052, .0058)], BUTTON); turned("Cap", x, z, F, [(.0040, .0052), (.0078, .0058), (.0086, .0064), (.0088, .0072), (.0085, .0080), (.0077, STICK), (.0068, STICK - .0001), (.0063, STICK - .0008)], RUBBER, 10)
for i, (x, z) in enumerate(STICKS):
    turned(f"Collar{i}", x, z, F, [(.0128, -.001), (.0126, .0005), (.0119, .0010), (.0108, .0010), (.0102, .0004)], SHELL, 10); turned(f"Bowl{i}", x, z, F, [(.0103, -.001), (.0103, .0005), (.0060, .0016), (.0045, .0017)], DARK, 10)
stick(*STICKS[0]); turned("CapTop0", *STICKS[0], F, [(.0062, .006), (.0062, STICK - .0010), (.0050, STICK - .0014), (.0010, STICK - .0016)], RUBBER, 9)
for i, (x, z) in enumerate(TOUCH): block(f"TouchWell{i}", x, z, .0312, .0272, .0042, F + .001, F - .00008, .00006, DARK, 5); block(f"Touch{i}", x, z, .0302, .0262, .0036, F + .001, F - .0007, .0005, TOUCHING, 6)
for i, (x, z) in enumerate(OBLONG): block(f"OblongWell{i}", x, z, .0154, .0068, .0034, F + .001, F - .00008, .00006, DARK, 6); block(f"Oblong{i}", x, z, .0146, .0060, .0030, F + .001, F - .0011, .0006, BUTTON, 6)
for i, (x, z) in enumerate(SMALL): block(f"SmallWell{i}", x, z, .0086, .0046, .0023, F + .001, F - .00008, .00006, DARK, 5); block(f"Small{i}", x, z, .0078, .0038, .0019, F + .001, F - .0009, .0005, BUTTON, 5)
x, z = CROSS; a, w = .0108, .0036; cross = [(w, a), (-w, a), (-w, w), (-a, w), (-a, -w), (-w, -w), (-w, -a), (w, -a), (w, -w), (a, -w), (a, w), (w, w)]
def cross_(name, grow, y0, y1, b, mat): stack(name, free([(x + p*(1 + grow), z + q*(1 + grow)) for p, q in cross]), [(b, y0), (0, y0 - b), (0, y1 + b), (b*.3, y1 + b*.3), (b, y1)], mat)
cross_("CrossWell", .07, F + .001, F - .00008, .00006, DARK); cross_("Cross", 0, F + .001, F - .0024, .0008, BUTTON); round_("CrossDip", x, z, .0022, F, F - .00245, .00004, DARK, 5)
for i, (dx, dz) in enumerate(((0, 1), (0, -1), (-1, 0), (1, 0))): round_(f"RoundWell{i}", ROUND[0] + dx*BY, ROUND[1] + dz*BY, .0045, F + .001, F - .00008, .00006, DARK, 6); round_(f"Round{i}", ROUND[0] + dx*BY, ROUND[1] + dz*BY, .0042, F + .001, F - .0024, .0010, BUTTON, 6)
block("PowerCollar", *POWER, .0112, .0112, .0056, F + .001, F - .0007, .0005, FRAME, 7); block("PowerWell", *POWER, .0094, .0094, .0047, F, F - .00082, .0001, DARK, 7)
for i, (x, z) in enumerate(LAMPS): block(f"LampWell{i}", x, z, .0066, .0034, .0012, F + .001, F - .0004, .0003, FRAME, 4)
for s in (-1, 1):                                                 # speakers
    for r in range(3):
        for k in range(5 - r): block(f"Hole{s}{r}{k}", s*(.0880 + .0042*k), -.0462 - .0021*r + .0035, .0028, .0008, .0004, F + .0005, F - .00012, .00005, DARK, 2)
# shoulder keys: a strip along the upper corner, and a trigger behind it
path = [p for p in along(outline, .0010) if p.x > .088 and p.y > .022]; path.sort(key=lambda p: math.atan2(p.y, p.x - .088))
def strip(s, away, deep, low, high):
    """A strip that follows the corner from one height to where it ends on top, with round ends; it shrinks evenly."""
    run = [p for p in path if p.y > low and p.x > high]; at = [0.]
    for p, q in zip(run, run[1:]): at.append(at[-1] + (q - p).length)
    def on(t):
        i = max(1, next((i for i, v in enumerate(at) if v >= t), len(at) - 1)); u = (t - at[i-1]) / max(1e-9, at[i] - at[i-1]); a, c = run[max(0, i - 5)], run[min(len(run) - 1, i + 4)]; way = (c - a).normalized(); return run[i-1].lerp(run[i], u), V((way.y, -way.x))
    def cut(d):
        half, mid = (away + deep) / 2 - d, (away - deep) / 2; turn = min(half, .0040); long = at[-1] - 2*d; us = [turn*(1 - math.cos(math.pi/2*k/6)) for k in range(7)]; us = us + [turn + (long - 2*turn)*k/22 for k in range(1, 22)] + [long - u for u in us[::-1]]; up, down = [], []
        for u in us:
            p, side = on(d + u); e = min(u, long - u); h = half - turn + turn * math.sqrt(max(0., 1 - (1 - min(1., e / turn))**2)); up.append(p + side*(mid + h)); down.append(p + side*(mid - h))
        return [(s*p.x, p.y) for p in up + down[::-1]]
    return cut
for s in (-1, 1):
    r = .0010; stack(f"Shoulder{s}", strip(s, .0014, .0040, .0300, .0940), [(r, .0066), (r*.3, .0066 - r*.3), (0, .0066 - r), (0, -.0036 + r), (r*.3, -.0036 + r*.3), (r, -.0036)], BUTTON)
    r = .0042; stack(f"Trigger{s}", strip(s, .0016, .0115, .0320, .1000), [(r, .0250), (r*.62, .0247), (r*.30, .0236), (r*.10, .0218), (0, .0192), (0, .0088), (.0010, .0078)], BUTTON)
# along the top: air slits, a socket and two keys
for k in range(11): block(f"Slit{k}", -.022 + .0044*k, Z0 - .0002, .0026, .0010, .0004, .0062, -.0010, .0003, DARK, 2)
block("Socket", -.060, Z0 - .0002, .0100, .0010, .0004, .0045, .0010, .0004, DARK, 3)
for i, x in enumerate((.052, .064)): block(f"Volume{i}", x, Z0 + .0003, .0085, .0022, .0009, .0050, .0010, .0009, BUTTON, 4)
# back: slits, four small paddles beside the grips
for k in range(6): block(f"Air{k}", -.045 + .0085*k, -.0230, .0052, .0190, .0024, D/2 + .0007, D/2 - .001, .0002, DARK, 4)
for i, (x, z, a) in enumerate(BACK): screw(10 + i, x, z, a, -1, .0022)
part("Power"); block("Power", *POWER, .0084, .0084, .0042, F + .001, F - .0024, .0009, RED, 8)
part("Pad"); stick(*PAD)
part("Ok"); turned("CapTop1", *PAD, F, [(.0062, .006), (.0062, STICK - .0010), (.0050, STICK - .0014), (.0010, STICK - .0016)], RUBBER, 9)
part("LedRed"); block("LedRed", *LAMPS[0], .0050, .0018, .0007, F + .0005, F - .0008, .0003, LAMP, 4)
part("LedGreen"); block("LedGreen", *LAMPS[1], .0050, .0018, .0007, F + .0005, F - .0008, .0003, LAMP, 4)
close(dict(Power=(*POWER, F), Pad=(*PAD, F), Ok=(*PAD, F), LedRed=(*LAMPS[0], F), LedGreen=(*LAMPS[1], F)), dict(power=[*POWER, F - .0024], pad=[*PAD, F - STICK], ok=[*PAD, F - STICK + .0014]), glass=-.0124)
