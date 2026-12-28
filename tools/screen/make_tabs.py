"""Draws tabs.png: the signs of the five pages for the interface that has them on its side, in the order of PdaPage.
Run: python tools/screen/make_tabs.py"""
import math, pathlib
from PIL import Image, ImageDraw
OUT = pathlib.Path(__file__).resolve().parents[2] / "assets/screen"; S, q = 96, 6
atlas = Image.new("L", (8 * S, S), 0)
def sign(n, draw):
    m = Image.new("L", (S * q, S * q), 0); draw(ImageDraw.Draw(m), lambda *p: [(x * q, y * q) for x, y in p]); atlas.paste(m.resize((S, S), Image.LANCZOS), (n * S, 0))
def path(d, p, w=6, v=255):
    d.line(p, fill=v, width=w * q, joint="curve")
    for x, y in p: d.ellipse((x - w * q / 2, y - w * q / 2, x + w * q / 2, y + w * q / 2), fill=v)
def map_(d, P):
    path(d, P((14, 24), (36, 14), (60, 24), (82, 14), (82, 72), (60, 82), (36, 72), (14, 82), (14, 24))); path(d, P((36, 14), (36, 72)), 5); path(d, P((60, 24), (60, 82)), 5)
def tasks(d, P):
    path(d, P((20, 18), (76, 18), (76, 84), (20, 84), (20, 18))); d.rectangle(P((36, 9), (60, 25)), fill=255)
    for y in (42, 58, 74): d.rectangle(P((30, y - 3), (36, y + 3)), fill=255); d.rectangle(P((43, y - 2.5), (66, y + 2.5)), fill=255)
def diary(d, P):
    path(d, P((24, 12), (76, 12), (76, 84), (24, 84), (24, 12))); d.rectangle(P((24, 12), (35, 84)), fill=255)
    for y in (32, 46): d.rectangle(P((45, y - 2.5), (66, y + 2.5)), fill=255)
def stats(d, P):
    path(d, P((14, 12), (14, 84), (84, 84)))
    for x, y in ((28, 56), (46, 36), (64, 20)): d.rectangle(P((x, y), (x + 11, 76)), fill=255)
def settings(d, P):
    pts = []
    for i in range(8):
        a = i * math.pi / 4
        for off, r in ((-.24, 26), (-.17, 38), (.17, 38), (.24, 26)): pts.append((48 + r * math.sin(a + off), 48 - r * math.cos(a + off)))
    d.polygon(P(*pts), fill=255); d.ellipse(P((35, 35), (61, 61)), fill=0)
for n, f in enumerate((map_, tasks, diary, stats, settings)): sign(n, f)
Image.merge("RGBA", [Image.new("L", atlas.size, 255)] * 3 + [atlas]).save(OUT / "tabs.png", optimize=True); print("tabs.png", atlas.size)
