"""Packs the picture that says which parts of a case are paint and ink (build script with "finish") for the mod: a byte for each point, the upper half
how much paint is there, the lower how much ink, from the bottom row up. Stickers are
marked as ink there, but they keep their own picture on a metal case, so they count as neither. Run: python pack_mask.py <build folder> ..."""
import sys, os, glob, zlib
import numpy as np
from PIL import Image
from scipy.ndimage import binary_closing, binary_dilation, binary_fill_holes, binary_opening, label

def stickers(ink, colours):
    """Inked places that are wider than any stroke of a letter, or in a colour of their own."""
    whole = binary_closing(ink, np.ones((3, 3))); wide = binary_opening(whole, np.ones((3, 3)), 8); spots, n = label(whole); found = np.zeros(ink.shape, bool)
    colourful = colours.max(-1).astype(int) - colours.min(-1) > 60
    for i in range(1, n + 1):
        spot = spots == i
        if (spot & wide).any() or spot.sum() > 300 and (colourful & spot).sum() > .3 * spot.sum(): found |= spot
    return binary_dilation(binary_fill_holes(binary_closing(found, np.ones((3, 3)), 5)), np.ones((3, 3)), 3)
for folder in sys.argv[1:]:
    for f in glob.glob(os.path.join(folder, "T_*_Finish.png")):
        p = np.round(np.asarray(Image.open(f).convert("RGB"))[::-1] / 17.).astype(np.uint8); on = stickers(p[..., 1] > 7, np.asarray(Image.open(f.replace("_Finish", "_DiffuseSpec")).convert("RGB"))[::-1]); p[on] = 0; z = zlib.compressobj(9, zlib.DEFLATED, -15); packed = z.compress((p[..., 0] << 4 | p[..., 1]).tobytes()) + z.flush()
        open(f.replace("_Finish.png", ".mask"), "wb").write(packed); print(os.path.basename(f), len(packed), "stickers", round(float(on.mean()), 5))
