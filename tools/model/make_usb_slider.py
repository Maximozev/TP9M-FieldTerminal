"""The game's Sliderkey drive as a USB stick for the port on both tablets: its shape at 83% with round edges, and its picture five times as fine, with everything where the game has it.
The shape comes from slider_shape.py. How to run it: see usb_parts.py, with the shape's file behind the folder of the picture.
Mesh space, in metres: 0 is where the fingertips hold it, y runs along it with the plug at -y, and -z is the side that the player sees."""
import json
from usb_parts import *

LOW = -25.7; MOVE = LOW + 20.2*K; PLUG_END = LOW - 13.1*K; PLUG_L = -PLUG_END + LOW + .3
W, H, FINE = 376, 336, 5.                                        # the game's points that belong to the slider: from 0 to 376, and from the lower edge up. Turned round, so the print is upright
DARK, BLUE, BLACK = (56, 54, 57), (62, 146, 196), (31, 31, 30); WHITE = dict(colour=(226, 226, 224), shine=.10, smooth=.40)

def body():
    s = Sheet(W, H, FINE); k = s.k; a = fit(cut(0, 512 - H, W, 512, lambda q: q[::-1, ::-1]), s.colour.size); h_, w_ = a.shape[:2]
    # the plastic is as uneven as in the game, and its bright specks have an edge
    grey = a[..., :3].mean(-1); wide = gaussian_filter(grey, 5*k, mode="nearest"); plain = (np.abs(grey - .215) < .07).astype(np.float32); soft = gaussian_filter((grey*plain).astype(np.float32), 6*k)/np.maximum(gaussian_filter(plain, 6*k), .05); shade = np.clip(soft/.215, .82, 1.15)
    fine = noise((h_, w_), .12*k, .12*k); speck = step(grey - gaussian_filter(grey, 1.5*k) + .006*fine, .030, .075)*plain; grain = noise((h_, w_), 1.1, 1.1) + .6*noise((h_, w_), 3, 3)
    c = np.array(DARK, np.float32)/255*shade[..., None]*(1 + .035*grain[..., None]) + speck[..., None]*.10; put = lambda v: Image.fromarray(np.asarray(v, np.float32))
    s.colour = Image.fromarray((np.clip(c, 0, 1)*255 + .5).astype(np.uint8)); s.shine = put(.10 + .05*speck); s.smooth = put(.36 + .03*grain - .08*speck); s.high = put(.020*grain - .05*speck)
    paint = lambda colour, **v: dict(colour=colour, shine=.13, smooth=.46, **v)
    # the sliding part, once in blue with a label, once like the case. Where it ends there is a gap
    for x0, x1, blue in ((234, 359, True), (26.5, 152.5, False)):
        for y0, r, v in ((110, 27, dict(colour=(9, 9, 10), shine=.02, smooth=.2, high=-1.1)), (111.3, 26, dict(high=.25, **(paint(BLUE) if blue else dict(colour=(60, 58, 61))))), (112.3, 25, dict(high=.75)), (113.2, 24, dict(high=1.0))):
            g = y0 - 110; s.box(x0 + g, y0, x1 - g, 246 if g == 0 else 400, r, **v)
        if not blue: continue
        s.box(243.6, 117.8, 347.4, 241.2, 11, colour=(26, 26, 26), high=.8); s.box(244.4, 118.6, 346.6, 240.4, 10.4, colour=BLACK, shine=.16, smooth=.55, high=1.05)
        word(s, "SLIDER X2", 259, 172, 333.5, 192, high=1.15, **WHITE); word(s, "FLASH VOYAGER", 261.5, 160, 332, 168, colour=(170, 180, 88), shine=.1, smooth=.4, high=1.15)
    s.box(108, 274, 376, 400, colour=DARK, shine=.10, smooth=.36, high=0.); s.box(274, 292.8, 400, 400, **paint(BLUE)); s.box(274, 291.6, 400, 293, colour=(10, 10, 11), high=-.6)      # the end with the plug, and the other one, half blue
    # the maker's sign: a town, as high and as wide as in the game
    for x in (0, -211.2):
        word(s, "RAPID", 277 + x, 64, 323.5 + x, 83, high=.08, **WHITE)
        for a_, b_, end in ((211, 229, 1192), (232, 249, 1175), (255, 269, 1220), (272, 280, 1268), (284, 308, 1232), (315, 337, 1249), (340, 352, 1228), (359, 384, 1200), (388, 397, 1175)): s.box(376 - b_/4 + x, 342 - end/4, 376 - a_/4 + x, 61.2, high=.08, **WHITE)
    # ribs on both narrow sides
    s.box(176.2, 43.2, 207.3, 205.8, .8, colour=(40, 39, 41), high=-.9); n = 26; p = 161./n
    for i in range(n):
        for g, v in ((0, dict(colour=(52, 50, 53), high=-.35)), (.7, dict(colour=(60, 58, 61), high=.25)), (1.3, dict(colour=(63, 61, 64), high=.45))): s.box(177.2 + g*.5, 44.2 + i*p + g, 206.3 - g*.5, 44.2 + (i + 1)*p - .9 - g, .6, **v)
    # around the plug
    s.box(154.5, 281, 233.5, 314, 3, colour=(38, 37, 39), high=-.5); s.box(156.5, 283, 231.5, 312, 2.2, colour=(16, 16, 17), shine=.04, smooth=.25, high=-1.6)
    s.box(76, 251, 103.5, 280, 1, colour=(12, 12, 12), shine=.03, smooth=.2, high=-.4)             # inside the eye for a cord
    return s
def word(s, text, x0, y0, x1, y1, **v):
    """Fills this box, in narrow capitals as in the game."""
    f = ImageFont.truetype("C:/Windows/Fonts/bahnschrift.ttf", 500); f.set_variation_by_name("Bold Condensed"); b = f.getbbox(text); t = Image.new("L", (b[2] - b[0], b[3] - b[1])); ImageDraw.Draw(t).text((-b[0], -b[1]), text, 255, f); k = s.k
    m = Image.new("L", s.colour.size); m.paste(t.resize((round((x1 - x0)*k), round((y1 - y0)*k)), Image.LANCZOS), (round(x0*k), round(y0*k))); s._on(m, *(v.get(q) for q in ("colour", "shine", "smooth", "high")))
def notch():
    """The two walls of the eye for a cord: from 382 to 436 and from 104 to 178 in the game's picture."""
    s = Sheet(54, 74, 4.); s.box(0, 0, 54, 74, colour=(30, 29, 31), shine=.06, smooth=.3); s.box(0, 0, 54, 48, colour=BLUE, shine=.12, smooth=.45); s.box(0, 47.4, 54, 48.8, colour=(10, 10, 11), high=-.5)
    x = np.linspace(1, .42, s.colour.width)[None, :, None]; s.colour = Image.fromarray((np.asarray(s.colour)*x).astype(np.uint8)); return s

A = Atlas(); uv = A.uv; _, y = A.put("body", body(), GAP, GAP, .25); x = GAP
for name, piece in (("plug", plug("front", PLUG_L)), ("plug_back", plug("back", PLUG_L)), ("mouth", mouth()), ("cave", cave()), ("notch", notch()), ("plug_side", plug("side", PLUG_L)), ("dark", dark())): x, _ = A.put(name, piece, x, y)
A.save("T_PDA_UsbSlider")

s = Shape(); d = json.load(open(sys.argv[3])); v = np.array(d["v"], float); t = np.array(d["t"]); p = v[:, :3]*-K; p[:, 1] += MOVE; px, py = v[:, 6], 512 - v[:, 7]
# what lies on the picture's right side are the walls of the eye
eye = (px > 377); w = np.where(eye[:, None], uv("notch", (px - 382)/54, (py - 104)/74), uv("body", (W - px)/W, (512 - py)/H)); s.add(p/1000, -v[:, 3:6], w, t)
box(s, uv, PLUG_W, PLUG_T, PLUG_END, LOW + .3, .45, ("plug", "plug_back"), "plug_side", "mouth", CAVE); s.write("pda_usb_slider.mesh")
