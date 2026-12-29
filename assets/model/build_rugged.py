"""Builds the PDA-7M v2, called Rugged in all files: a flat dark case with thick rubber corners, black glass around the display, and a column with a touch pad and keys
on the right. Run: blender -b --factory-startup -P build_rugged.py -- <output folder> [texture size] [shape]"""
import os, sys; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import kit; from kit import *
from camera import rear_camera; from usb import usb_port
W, H, D = .246, .146, .022; X0, Z0 = W/2, H/2
SW = .17675; SH = SW * .1108 / .168; SX, SZ = -.012875, .0         # the same shape as the PDA's display, so the page is not stretched
POWER, PAD, STEP = (-.1158, -.0140), (.1035, -.0220), .0103      # under the left and the right thumb; the keys are so far from the middle of the four
READER = (.1022, .0365, .0296, .0420)
LENS, TORCH = (-.0075, .0565), (.0087, .0565)                    # the camera and the lamp on the back: between the hands
LAMPS = ((-.1158, .0390), (-.1158, .0325))
BOLTS = [(sx*(X0 - .0044), sz*(Z0 - .0044), a) for sx, sz, a in ((-1, 1, .3), (1, 1, 1.0), (-1, -1, .7), (1, -1, .1))]
BACK = [(-.088, .050, .2), (.088, .050, .9), (-.088, -.050, .5), (.088, -.050, 1.3)]
KEYS = dict(Up=(PAD[0], PAD[1] + STEP), Down=(PAD[0], PAD[1] - STEP), Left=(PAD[0] - STEP, PAD[1]), Right=(PAD[0] + STEP, PAD[1]))
keys = list(KEYS.values())
def front(text, shape, bar, arc):
    text("ПДА-7М v2", .1010, -.0598, .0033, ink="pale"); text("ПИТ", POWER[0] + .0009, POWER[1] - .0118, .0026, ink="pale")
    x, z = READER[:2]                                            # the touch pad: only its corners are marked
    for sx in (-1, 1):
        for sz in (-1, 1): bar(x + sx*.0106, z + sz*.0180, .0030, .0004, "pale"); bar(x + sx*.0119, z + sz*.0167, .0004, .0030, "pale")
    for n, (x, z) in KEYS.items():                               # an arrow on each key
        c, q = dict(Up=(1, 0), Right=(0, -1), Down=(-1, 0), Left=(0, 1))[n]; shape([(x + u*c - v*q, z + u*q + v*c) for u, v in ((-.0025, -.0014), (.0025, -.0014), (0, .0022))], "pale")
def back(text, shape, bar, arc):
    text("ПДА-7М v2", 0, .0374, .0110, ink="pale"); text("ПОЛЕВОЙ НАЛАДОННЫЙ КОМПЬЮТЕР", 0, .0236, .0036, ink="pale"); text("ИЗГОТОВЛЕНО В СССР   3,6 В", 0, .0168, .0032, ink="pale")
    # stickers: the radiation sign of the first PDA, a number somebody put on it by hand, and the mark of the last inspection. x runs from the left as the back is seen.
    x, z = .0800, .0235; three = lambda r: [(x + r*math.cos(math.radians(90 + 120*i)), z + r*math.sin(math.radians(90 + 120*i))) for i in range(3)]
    shape(three(.0165), "black", -.002); shape(three(.0140), "yellow", -.001); arc(x, z, 0, .0011, 0, 360, "black"); [arc(x, z, .0017, .0056, 60 + 120*i, 120 + 120*i, "black", 10) for i in range(3)]
    def tag(x, z, w, h, turn, ink, y):
        c, s = math.cos(math.radians(turn)), math.sin(math.radians(turn)); at = lambda a, b: (x + a*c - b*s, z + a*s + b*c); r = .0012
        shape([at(sx*(w/2 - r) + r*math.cos(math.radians(q + k*30)), sz*(h/2 - r) + r*math.sin(math.radians(q + k*30))) for sx, sz, q in ((1, 1, 0), (-1, 1, 90), (-1, -1, 180), (1, -1, 270)) for k in range(4)], ink, y); return at
    at = tag(-.0800, .0245, .0300, .0190, 3, "pale", -.002); shape([at(a, b) for a, b in ((-.0150, .0036), (.0150, .0036), (.0150, .0082), (-.0150, .0082))], "red", -.001)
    text("ИМУЩЕСТВО НИИ", *at(0, .0059), .0020, ink="pale", turn=3); text("ИНВ. № 0926", *at(0, .0004), .0031, turn=3); text("НЕ ВСКРЫВАТЬ", *at(0, -.0056), .0023, turn=3)
    at = tag(.0955, -.0270, .0200, .0125, -5, "yellow", -.002)
    text("ПРОВЕРЕНО", *at(0, .0030), .0018, turn=-5); text("ОТК 4", *at(0, -.0022), .0036, turn=-5)
    for i in range(4): bar(-.0990 + .0032*i, -.030, .0006, .0085, "pale", 3 - 2*i)
    bar(-.0940, -.030, .0150, .0006, "pale", 24)
    text("БАТАРЕЯ", 0, -.0300, .0042, ink="pale")                   # on the cover, with the way it slides
    for s in (-1, 1): x = s*.0260; bar(x, -.0312, .0010, .0050, "pale"); shape([(x - .0024, -.0290), (x + .0024, -.0290), (x, -.0258)], "pale")
start("Rugged", (W, H, D), (SX, SZ, SW, SH), [(X0, Z0 - .014), (X0 - .014, Z0), (-X0 + .014, Z0), (-X0, Z0 - .014), (-X0, -Z0 + .014), (-X0 + .014, -Z0), (X0 - .014, -Z0), (X0, -Z0 + .014)], front, back,
    dents=[((-.1200, -.011, .0300), .0045, 2.6), ((.1190, -.0105, -.0420), .0045, 2.4), ((.0300, -.0110, .0700), .0045, 2.), ((-.0600, .011, .0400), .0060, 1.6), ((.0700, .011, -.0300), .0050, 2.2), ((-.1230, -.0135, .0740), .0050, 3.4), ((.1240, -.0130, -.0745), .0045, 3.4)],
    RIM=.0065,
    HELD=dict(front=[(-.1180, .020, .008, .020, .8), (*POWER, .010, .8), (.1190, -.010, .008, .030, .8), (*PAD, .020, .7), (-.1200, -.040, .008, .030, .9), (.1200, -.040, .008, .030, .9)], back=[(-.060, .000, .030, .040, .6), (.060, .000, .030, .040, .6), (-.118, -.02, .010, .040, .9), (.118, -.02, .010, .040, .9)]),
    TOUCHED=dict(front=[(*POWER, 1.)] + [(x, z, p) for (x, z), p in zip(keys, (.30, .25, .20, .30))] + [(*PAD, .9)], back=[]),
    GREASY=dict(front=[(*POWER, .0110, .0130, 1.), (*PAD, .019, .019, .9), (READER[0], READER[1] - .0065, .0115, .0130, .8)], back=[(-.055, .000, .030, .030, .5), (.055, .000, .030, .030, .5)]),
    SEAMS=dict(front=[(READER[0], READER[1], READER[2] + .001, READER[3] + .001, .004, .0008, .9)] + [(x, z, .0120, .0120, .003, .0008, .9) for x, z in keys] + [(*POWER, .0092, .0150, .0046, .0008, 1.)] + [(x, z, .0080, .0040, .0014, .0007, .8) for x, z in LAMPS], back=[(0, -.0270, .150, .060, .006, .0011, 1.), (0, -.0300, .1186, .0406, .004, .0009, 1.), (0, .0565, .0310, .0155, .0040, .0011, 1.)]),
    SCREWS=dict(front=[], back=BACK), LABELS=dict(front=[(.1022, -.060, .020, .004), (POWER[0], POWER[1] - .012, .009, .005), *[(x, z, .0065, .0065) for x, z in keys], (READER[0], READER[1], .0125, .0190)], back=[(0, .030, .050, .014), (0, -.030, .030, .005), (-.080, .0235, .014, .013), (.080, .0245, .016, .011), (-.0955, -.027, .011, .008)]))
SHELL = material("Shell", (.040, .042, .043), (.052, .053, .053), edge=(.185, .182, .170), chips=.93, rough=.64, spec=.22, edge_spec=.45, grain=.8, dirt=1., scratches=.9, decal=True, rubbed=(.080, .081, .078), polish=.85, dust=1., primer=(.026, .026, .025))
PANEL = material("Panel", (.0065, .0068, .0072), (.010, .010, .010), chips=0, rough=.24, spec=.42, grain=0, dirt=.55, scratches=.8, decal=True, rubbed=(.012, .012, .012), polish=.5, dust=.55, dents=0)
BUTTON = material("Button", (.050, .052, .053), (.064, .065, .064), edge=(.115, .112, .104), chips=.7, rough=.62, spec=.22, edge_spec=.30, grain=.3, scratches=.6, dirt=1., decal=True, rubbed=(.082, .082, .079), polish=.8, dust=.5, dents=0, primer=(.030, .030, .029))
RUB = material("Bumper", (.013, .0135, .014), (.024, .024, .023), edge=(.078, .075, .068), chips=.75, rough=.82, spec=.09, edge_spec=.09, grain=1.0, scratches=.7, dirt=.9, rubbed=(.030, .030, .029), dust=.9, primer=(.022, .022, .021))
FRAME, STEEL, DARK, RED, LAMP, RUBBER = kit.FRAME, kit.STEEL, kit.DARK, kit.RED, kit.LAMP, kit.RUBBER

case = rounded([(X0, Z0), (-X0, Z0), (-X0, -Z0), (X0, -Z0)], [.016]*4, 8); b = .0030
stack("Case", case, [(.0042, D/2), (b, D/2), (b*.6, D/2 - b*.08), (b*.29, D/2 - b*.29), (b*.08, D/2 - b*.6), (0, D/2 - b), (0, .0022), (.0010, .0015), (.0010, .0002), (0, -.0005), (0, F + b), (b*.08, F + b*.6), (b*.29, F + b*.29), (b*.6, F + b*.08), (b, F), (.0042, F)], SHELL)
# black glass over most of the front, in a shallow lip; the display lies in it
gw, gh = SW + 2*kit.RIM, SH + 2*kit.RIM
block("Lip", SX, SZ, gw + .0030, gh + .0030, .0070, F + .001, F - .0009, .0008, SHELL, 6)
block("Panel", SX, SZ, gw, gh, .0055, F, F - .00145, .0004, PANEL, 6); solid("Mask", box(SX, SZ, SW + .0010, SH + .0010), .0008, F, F - .0012, .0001, DARK, 2)
round_("Eye", SX, SZ + SH/2 + kit.RIM/2, .0014, F, F - .00152, .0001, FRAME, 5)
# the column: a raised plate, the reader's window
solid("Plate", [(.1195, Z0 - .0100), (.0858, Z0 - .0100), (.0858, -Z0 + .0080), (.1195, -Z0 + .0080)], .0060, F + .001, F - .0006, .0005, SHELL, 6)
block("ReaderWell", *READER[:2], READER[2] + .0016, READER[3] + .0016, .0042, F, F - .00072, .0001, DARK, 5); block("Reader", *READER, .0036, F, F - .0013, .0004, PANEL, 6)
for n, (x, z) in KEYS.items(): block(f"Well{n}", x, z, .0108, .0108, .0028, F, F - .00072, .0001, DARK, 4)
block("WellOk", *PAD, .0096, .0096, .0048, F, F - .00072, .0001, DARK, 6)
block("PowerCollar", *POWER, .0094, .0152, .0047, F + .001, F - .0010, .0006, FRAME, 7); block("PowerWell", *POWER, .0078, .0136, .0039, F, F - .00112, .0001, DARK, 7)
for i, (x, z) in enumerate(LAMPS): block(f"LampWell{i}", x, z, .0082, .0042, .0014, F + .001, F - .0005, .0003, FRAME, 4)
# corners: thick rubber, a rib along each side of it, and a bolt
for sx in (-1, 1):
    for sz in (-1, 1):
        L, e = .0310, .0044; pts = [(X0 + e, Z0 - L), (X0 + e, Z0 - .0110), (X0 + e - .0022, Z0 - .0055), (X0 - .0055, Z0 + e - .0022), (X0 - .0110, Z0 + e), (X0 - L, Z0 + e), (X0 - L + .0016, Z0 - .0040), (X0 - .0150, Z0 - .0052), (X0 - .0098, Z0 - .0098), (X0 - .0052, Z0 - .0150), (X0 - .0040, Z0 - L + .0016)]
        pts = soft(pts)                                          # rounder: each corner cut twice
        pts = [(x*sx, z*sz) for x, z in pts]; at = free(pts if sx*sz > 0 else pts[::-1]); r = .0016; yb, yf = D/2 + .0016, F - .0019
        stack(f"Corner{sx}{sz}", at, [(r, yb), (r*.3, yb - r*.3), (0, yb - r), (0, yf + r), (r*.3, yf + r*.3), (r, yf)], RUB)
        for k, t in enumerate((.0145, .0205, .0265)):             # ribs
            block(f"RibA{sx}{sz}{k}", sx*(X0 + e), sz*(Z0 - t), .0026, .0032, .0010, D/2 - .0015, F + .0015, .0009, RUB, 4); block(f"RibB{sx}{sz}{k}", sx*(X0 - t), sz*(Z0 + e), .0032, .0026, .0010, D/2 - .0015, F + .0015, .0009, RUB, 4)
for i, (x, z, a) in enumerate(BOLTS): screw(i, x, z, a, 1, .0023, .0017)
for i, (x, z, a) in enumerate(BACK): screw(10 + i, x, z, a, -1)
# along the top: two keys and the USB port, where the right hand can reach it while the left one holds the tablet
for i, x in enumerate((-.052, -.036)): block(f"Top{i}", x, Z0 + .0004, .0110, .0030, .0010, .0035, -.0035, .0010, RUBBER, 4)
USB = usb_port(kit.__dict__, .030, Z0, ("Case",), RUBBER, (.020, .075, .24))
# back: a raised frame around the battery's compartment
block("Bay", 0, -.0270, .150, .060, .0060, D/2 + .0006, D/2 - .002, .0005, SHELL, 5)
kit.SLOT = SLOT = (0, -.0300, .110, .034, .0155); CX, CZ, CW, CH = 0, -.0300, .118, .040      # those of the PDA: the change of the battery is made for them
under("Case", 0, -.0270, .150 - .0050, .060 - .0050, 1, ring=True); compartment(SLOT, dict(Case=0, Bay=.0092))
for k in range(5): block(f"Vent{k}", .060 + .0042*k, .0480, .0018, .0130, .0009, D/2 + .00012, D/2 - .001, .0001, DARK, 3)
# the cover lies in the frame and slides up out of it with its two latches, after the mod has lifted it by 1.3 mm: nothing in its way may be higher than that
under("Case", SX, SZ, gw - .0050, gh - .0050); under("Panel", SX, SZ, SW - .0015, SH - .0015, ring=True); under("Plate", *READER[:2], READER[2] - .0030, READER[3] - .0030)
part("Cover"); block("CoverPlate", CX, CZ, CW, CH, .0040, D/2 + .0005, D/2 - .0004, .0003, SHELL, 5)
for i, s in enumerate((-1, 1)):
    block(f"RimSide{i}", s*(CW/2 - .00165), CZ, .0021, CH - .0080, .0003, D/2, D/2 - .0011, .0002, RUBBER, 2); block(f"RimLong{i}", 0, CZ + s*(CH/2 - .00140), CW - .0080, .0016, .0003, D/2, D/2 - .0011, .0002, RUBBER, 2)
    block(f"Latch{s}", s*.0440, CZ + CH/2 - .0052, .0160, .0052, .0016, D/2 + .0009, D/2 - .0004, .0004, STEEL, 4)
    for k in range(3): block(f"Grip{s}{k}", s*.0440 + (k - 1)*.0030, CZ + CH/2 - .0052, .0009, .0034, .0004, D/2 + .00112, D/2 + .0004, .0001, DARK, 2)
part("Power"); block("Power", *POWER, .0070, .0128, .0035, F + .001, F - .0028, .0010, RED, 7)
part("Pad"); block("PadFloor", *PAD, .0020, .0020, .0009, F + .0010, F + .0005, .0001, DARK, 2)
for n, (x, z) in KEYS.items(): part("Key" + n); block(f"Key{n}", x, z, .0098, .0098, .0024, F + .001, F - .0019, .0008, BUTTON, 5)
part("Ok"); block("Ok", *PAD, .0086, .0086, .0043, F + .001, F - .0023, .0009, BUTTON, 8)
part("LedRed"); block("LedRed", *LAMPS[0], .0064, .0022, .0008, F + .0005, F - .0009, .0003, LAMP, 4)
part("LedGreen"); block("LedGreen", *LAMPS[1], .0064, .0022, .0008, F + .0005, F - .0009, .0003, LAMP, 4)
more, told = rear_camera(kit.__dict__, LENS, TORCH, D/2); told["usb"] = USB
close(dict(**more, Cover=(0, 0, 0), Power=(*POWER, F), Pad=(*PAD, F), Ok=(*PAD, F), LedRed=(*LAMPS[0], F), LedGreen=(*LAMPS[1], F), **{"Key" + n: (x, z, F) for n, (x, z) in KEYS.items()}), dict(power=[*POWER, F - .0028], pad=[*PAD, F - .0019], ok=[*PAD, F - .0023], **told), glass=-.0130)
