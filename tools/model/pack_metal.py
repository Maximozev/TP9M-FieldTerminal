"""Packs the relief and the sheen of the metal finishes (build script with "metal") for the mod: two channels each, every one with eight steps between
two values of its own in each block. A mirror shows every step, and the ordinary format for reliefs has only 31.
Run: python pack_metal.py <folder with T_*_MetalRelief.png and T_*_MetalSheen.png> <folder of the model>"""
import sys, os, glob, struct, zlib
import numpy as np
from PIL import Image
from pack_textures import alpha, blocks
def pack(two, path):
    im = two; h, w = im.shape[:2]; data = b""
    while True:
        b = blocks(np.pad(im, ((0, -im.shape[0] % 4), (0, -im.shape[1] % 4), (0, 0)), mode="edge")); data += np.concatenate([alpha(b[..., 0]), alpha(b[..., 1])], 1).tobytes()
        if im.shape[0] == 1: break
        im = im.reshape(im.shape[0]//2, 2, im.shape[1]//2, 2, 2).mean((1, 3))
    z = zlib.compressobj(9, zlib.DEFLATED, -15); packed = z.compress(data) + z.flush(); open(path, "wb").write(struct.pack("<4i", w, h, 5, len(data)) + packed); print(os.path.basename(path), len(packed))
if __name__ == "__main__":
    read = lambda f: np.asarray(Image.open(f).convert("RGB"), float)[::-1]
    for f in glob.glob(os.path.join(sys.argv[1], "T_*_MetalRelief.png")):
        name = os.path.basename(f)[:-len("_MetalRelief.png")]; to = os.path.join(sys.argv[2], name); paint = read(to + "_Finish.png")[..., :1] / 255; painted = read(to + "_Normal.png")
        # rubber, buttons and screws keep the relief they have
        pack((painted * (1 - paint) + read(f) * paint)[..., :2], to + "_MetalRelief.tex"); pack(read(f.replace("Relief", "Sheen"))[..., :2], to + "_MetalSheen.tex")
