"""Turns the pictures that the build scripts make into what a graphics card reads (DXT1 and DXT5, with all smaller sizes), packed.
The mod only has to unpack and hand them over, so no picture is decoded while the game runs. Run: python pack_textures.py <build folder> ..."""
import sys, os, struct, zlib, glob
import numpy as np
from PIL import Image
def to565(c): return (np.round(c[..., 0] * 31 / 255).astype(int) << 11) | (np.round(c[..., 1] * 63 / 255).astype(int) << 5) | np.round(c[..., 2] * 31 / 255).astype(int)
def from565(v): return np.stack([(v >> 11 & 31) * 255 / 31, (v >> 5 & 63) * 255 / 63, (v & 31) * 255 / 31], -1)
def blocks(im): h, w = im.shape[:2]; return im.reshape(h//4, 4, w//4, 4, -1).swapaxes(1, 2).reshape(-1, 16, im.shape[2])
def sliced(work):
    """A picture of 4096 has a million blocks: a part of them at a time, or it takes several gigabytes."""
    return lambda b: np.concatenate([work(b[i:i + 65536]) for i in range(0, len(b), 65536)])
@sliced
def colour(b):
    """Four colours on a line through the block's own: along its main direction, then twice moved to fit best."""
    n = len(b); mean = b.mean(1, keepdims=True); d = b - mean; cov = np.einsum("nij,nik->njk", d, d); v = np.ones((n, 3)) * (.6, .7, .4)
    for _ in range(8): v = np.einsum("njk,nk->nj", cov, v); v /= np.linalg.norm(v, axis=1, keepdims=True) + 1e-9
    t = np.einsum("nij,nj->ni", d, v); lo, hi = t.min(1), t.max(1); inset = (hi - lo) / 32; a, c = (mean[:, 0] + v * q[:, None] for q in (hi - inset, lo + inset)); best = None
    for step in range(4):
        x, y = to565(np.clip(a, 0, 255)), to565(np.clip(c, 0, 255)); swap = x < y; x, y = np.where(swap, y, x), np.where(swap, x, y); p, q = from565(x), from565(y); pal = np.stack([p, q, (2*p + q) / 3, (p + 2*q) / 3], 1)
        dist = ((b[:, :, None] - pal[:, None]) ** 2).sum(3); idx = dist.argmin(2); idx[x == y] = 0; err = np.take_along_axis(dist, idx[..., None], 2).sum((1, 2))
        if best is None: best = [err, x, y, idx]
        else: m = err < best[0]; best = [np.where(m if o.ndim == 1 else m[:, None], o, k) for o, k in zip((err, x, y, idx), best)]
        w = np.array([1, 0, 2/3, 1/3])[idx]; aa, ab, bb = (w*w).sum(1), (w*(1-w)).sum(1), ((1-w)**2).sum(1); det = aa*bb - ab*ab; ok = abs(det) > 1e-6; det = np.where(ok, det, 1); pa, pb = np.einsum("ni,nij->nj", w, b), np.einsum("ni,nij->nj", 1-w, b)
        a, c = np.where(ok[:, None], (pa*bb[:, None] - pb*ab[:, None]) / det[:, None], p), np.where(ok[:, None], (pb*aa[:, None] - pa*ab[:, None]) / det[:, None], q)
    _, x, y, idx = best; bits = (idx.astype(np.uint64) << (2 * np.arange(16, dtype=np.uint64))).sum(1).astype("<u4"); out = np.zeros(n, [("x", "<u2"), ("y", "<u2"), ("i", "<u4")]); out["x"], out["y"], out["i"] = x, y, bits; return out.view(np.uint8).reshape(n, 8)
@sliced
def alpha(b):
    n = len(b); hi, lo = b.max(1).round().astype(int), b.min(1).round().astype(int); pal = np.stack([hi, lo] + [((7-k)*hi + k*lo) / 7 for k in range(1, 7)], 1); idx = abs(b[:, :, None] - pal[:, None]).argmin(2); idx[hi == lo] = 0
    bits = (idx.astype(np.uint64) << (3 * np.arange(16, dtype=np.uint64))).sum(1); out = np.zeros((n, 8), np.uint8); out[:, 0], out[:, 1] = hi, lo
    for k in range(6): out[:, 2 + k] = (bits >> np.uint64(8 * k)) & np.uint64(255)
    return out
def pack(path):
    im = Image.open(path); linear = "DiffuseSpec" not in path; rgba = "Gloss" not in path; im = np.asarray(im.convert("RGBA" if rgba else "RGB"), float)[::-1]; h, w = im.shape[:2]; data = b""; first = im
    while True:
        p = np.pad(im, ((0, -im.shape[0] % 4), (0, -im.shape[1] % 4), (0, 0)), mode="edge"); b = blocks(p); c = colour(b[..., :3]); data += np.concatenate([alpha(b[..., 3]), c], 1).tobytes() if rgba else c.tobytes()
        if im.shape[0] == im.shape[1] == 1: break
        q = im.copy()
        if not linear: q[..., :3] = (q[..., :3] / 255) ** 2.2
        q = q[:im.shape[0]//2*2 or 1, :im.shape[1]//2*2 or 1]; q = q.reshape(max(1, q.shape[0]//2), -1, max(1, q.shape[1]//2), min(2, q.shape[1]), q.shape[2]).mean((1, 3))
        if not linear: q[..., :3] = q[..., :3] ** (1/2.2) * 255
        im = q
    z = zlib.compressobj(9, zlib.DEFLATED, -15); packed = z.compress(data) + z.flush(); out = path[:-4] + ".tex"
    open(out, "wb").write(struct.pack("<4i", w, h, rgba, len(data)) + packed); return out, len(packed), check(data, w, h, rgba, first)
def check(data, w, h, rgba, want):
    """How close the largest size is to the picture, in decibels."""
    n = w*h//16; b = np.frombuffer(data[:n * (16 if rgba else 8)], np.uint8).reshape(n, -1); c = b[:, -8:].copy().view([("x", "<u2"), ("y", "<u2"), ("i", "<u4")])[:, 0]; p, q = from565(c["x"].astype(int)), from565(c["y"].astype(int)); pal = np.stack([p, q, (2*p + q)/3, (p + 2*q)/3], 1)
    idx = (c["i"][:, None] >> (2 * np.arange(16, dtype=np.uint32))) & 3; got = np.take_along_axis(pal, idx[..., None].astype(int), 1); return round(float(10 * np.log10(255**2 / ((got - blocks(want)[..., :3])**2).mean())), 1)
if __name__ == "__main__":
    for folder in sys.argv[1:]:
        for f in sorted(glob.glob(os.path.join(folder, "T_*.png"))):
            if not f.endswith(("_Normal.png", "_Finish.png")): print(*pack(f))
