"""Packs the picture that says which parts of a case are paint and ink (build script with "finish") for the mod: a byte for each point, the upper half
how much paint is there, the lower how much ink, from the bottom row up. Run: python pack_mask.py <build folder> ..."""
import sys, os, glob, zlib
import numpy as np
from PIL import Image
for folder in sys.argv[1:]:
    for f in glob.glob(os.path.join(folder, "T_*_Finish.png")):
        p = np.round(np.asarray(Image.open(f).convert("RGB"))[::-1] / 17.).astype(np.uint8); z = zlib.compressobj(9, zlib.DEFLATED, -15); packed = z.compress((p[..., 0] << 4 | p[..., 1]).tobytes()) + z.flush()
        open(f.replace("_Finish.png", ".mask"), "wb").write(packed); print(os.path.basename(f), len(packed))
