"""Cuts the picture of the sticker out, gives it a white rim as a printed one has, and packs it for the mod (CaseSticker.cs).
Run: python tools/sticker/make_sticker.py     assets/sticker/duck.png to assets/damage/sticker.bin

File, packed: size of the picture in points, then for every point from the top row down red, green, blue, and how far it is inside the sticker: 128 at its rim,
STEPS more for each 1/100 of its width."""
import pathlib, struct, zlib
import numpy as np
from PIL import Image
from scipy.ndimage import binary_closing, binary_fill_holes, binary_opening, distance_transform_edt as edt, label

root = pathlib.Path(__file__).resolve().parents[2]; SIZE, RIM, STEPS = 256, .026, 4.
a = np.asarray(Image.open(root / "assets/sticker/duck.png").convert("RGBA")).astype(float)
# The cut of the picture is frayed: loose specks go, and a few points along its edge.
on = binary_opening(a[..., 3] > 200, np.ones((9, 9))); parts, _ = label(on); on = binary_fill_holes(parts == np.bincount(parts.ravel())[1:].argmax() + 1); on = edt(on) > 5
ys, xs = np.nonzero(on); span = max(np.ptp(ys), np.ptp(xs)) + 1; side = int(span * (1 + 2 * RIM) * 1.02); full = np.full((side, side, 3), 255.); inside = np.zeros((side, side), bool)
oy, ox = (side - np.ptp(ys) - 1) // 2 - ys.min(), (side - np.ptp(xs) - 1) // 2 - xs.min(); through = a[..., 3:] / 255
full[ys + oy, xs + ox] = (a[..., :3] * through + 255 * (1 - through))[ys, xs]; inside[ys + oy, xs + ox] = True
cut = edt(~inside) < RIM * side; pad = 80; cut = binary_closing(np.pad(cut, pad), np.hypot(*np.ogrid[-60:61, -60:61]) <= 60)[pad:-pad, pad:-pad]     # no narrow notches: a knife cuts round
far = np.where(cut, edt(cut), -edt(~cut)) / side * 100
small = np.asarray(Image.fromarray(full.astype(np.uint8)).resize((SIZE, SIZE), Image.LANCZOS)); deep = np.asarray(Image.fromarray(far.astype(np.float32)).resize((SIZE, SIZE), Image.BOX))
out = np.concatenate([small, np.clip(np.rint(128 + deep * STEPS), 0, 255).astype(np.uint8)[..., None]], -1); z = zlib.compressobj(9, zlib.DEFLATED, -15); packed = z.compress(struct.pack("<i", SIZE) + out.tobytes()) + z.flush()
(root / "assets/damage/sticker.bin").write_bytes(packed); print("sticker.bin", len(packed), "bytes, covers", round(float(cut.mean()), 3))
