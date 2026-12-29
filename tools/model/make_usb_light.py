"""Cuts the lights out of the USB drives' meshes, green on the white one and blue on the slider, as parts of their own that can flash: python tools/model/make_usb_light.py
Every triangle is clipped to where the light is in the picture and lifted off the drive by a hair. Run it again when one of the meshes is made anew."""
import math, os, struct
import numpy as np
HERE = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "assets", "model", "build"); SIZE, LIFT = 2048, .00012
def rect(x0, y0, x1, y1): return [(x0, y0), (x1, y0), (x1, y1), (x0, y1)]
def rod(x0, x1, y0, y1):                                         # round at the upper end in the picture
    r = (x1 - x0)/2; return [((x0 + x1)/2 - r*math.cos(a), y0 + r - r*math.sin(a)) for a in np.linspace(0, math.pi, 13)] + [(x1, y1), (x0, y1)]
def clip(poly, shape):
    """Sutherland and Hodgman, on (u, v, point, normal) rows."""
    area = sum(a[0]*b[1] - b[0]*a[1] for a, b in zip(shape, shape[1:] + shape[:1])); sign = 1 if area > 0 else -1
    for a, b in zip(shape, shape[1:] + shape[:1]):
        side = lambda p: sign*((b[0]-a[0])*(p[1]-a[1]) - (b[1]-a[1])*(p[0]-a[0])); out = []
        for p, q in zip(poly, poly[1:] + poly[:1]):
            s, t = side(p), side(q)
            if s >= 0: out.append(p)
            if (s >= 0) != (t >= 0): out.append(p + (q - p)*(s/(s - t)))
        poly = out
        if len(poly) < 3: return []
    return poly
def pill(x0, x1, y0, y1): r = (y1 - y0)/2; return [(x1 - r + r*math.sin(a), y0 + r - r*math.cos(a)) for a in np.linspace(0, math.pi, 9)] + [(x0 + r - r*math.sin(a), y1 - r + r*math.cos(a)) for a in np.linspace(0, math.pi, 9)]
# The slider's is on its black plate, on the side that faces the player.
LIGHTS = dict(key=(rod(281, 338, 1388, 1619), rect(1240, 1852, 1322, 1889)), slider=(pill(1400, 1572, 1098, 1130),))
for name, shapes in LIGHTS.items():
    with open(os.path.join(HERE, f"pda_usb_{name}.mesh"), "rb") as f:
        nv, ni = struct.unpack("<2i", f.read(8)); v = np.frombuffer(f.read(nv*32), "<f4").reshape(-1, 8).astype(float); t = np.frombuffer(f.read(ni*2), "<u2").reshape(-1, 3)
    rows = np.c_[v[:, 6]*SIZE, (1 - v[:, 7])*SIZE, v[:, :6]]; pts, tri = [], []         # rows of the picture from the top
    for c in t:
        for shape in shapes:
            p = clip([rows[i] for i in c], shape)
            if len(p) < 3: continue
            k = len(pts); pts += [np.r_[q[2:5] + q[5:8]*LIFT, q[5:8], .5, .5] for q in p]; tri += [(k, k+i, k+i+1) for i in range(1, len(p) - 1)]
    if not pts: raise SystemExit(f"the light of the {name} was not found")
    a = np.array(pts); print(name, len(pts), "points", len(tri), "triangles", (a[:, :3].min(0)*1000).round(1), (a[:, :3].max(0)*1000).round(1), "mean normal", a[:, 3:6].mean(0).round(2))
    with open(os.path.join(HERE, f"pda_usb_{name}_light.mesh"), "wb") as f: f.write(struct.pack("<2i", len(pts), len(tri)*3) + a.astype("<f4").tobytes() + np.array(tri, "<u2").tobytes())
