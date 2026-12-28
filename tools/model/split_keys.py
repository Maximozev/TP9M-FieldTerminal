"""Takes the keys that the thumbs press out of the body of a finished mesh, so that they can move. Their pictures stay where they are.
The build scripts leave them in the body; run this after them. A mesh that is split already stays as it is. Run: python split_keys.py"""
import os, struct
import numpy as np
HERE = os.path.dirname(os.path.abspath(__file__)); MODELS = os.path.join(HERE, "..", "..", "assets", "model"); F = -.011
#        name: middle, size, height above the front, everything else that moves with it
PDA = dict(KeyMenu=(.0921, .0329, .0118, .0135, .0013), KeyTool=(.1060, .0320, .0124, .0126, .0013), KeyPlus=(.0921, -.0130, .0118, .0135, .0013), KeyRound=(.1060, -.0125, .0124, .0126, .0013))
BY = .0088
CONSOLE = dict(Cross=(-.1262, .0370, .0216, .0216, .0024), CrossDip=(-.1262, .0370, .0044, .0044, .00245), RoundUp=(.1250, .0370 + BY, .0084, .0084, .0024), RoundDown=(.1250, .0370 - BY, .0084, .0084, .0024),
    RoundLeft=(.1250 - BY, .0370, .0084, .0084, .0024), RoundRight=(.1250 + BY, .0370, .0084, .0084, .0024), TouchLeft=(-.0985, -.0060, .0302, .0262, .0007), TouchRight=(.0985, -.0060, .0302, .0262, .0007),
    OblongLeft=(-.0985, -.0330, .0146, .0060, .0011), OblongRight=(.0985, -.0330, .0146, .0060, .0011), SmallLeft=(-.1090, .0480, .0078, .0038, .0009), SmallRight=(.1090, .0480, .0078, .0038, .0009))
def read(path):
    out = []
    with open(path, "rb") as f:
        for _ in range(struct.unpack("<i", f.read(4))[0]):
            name = f.read(struct.unpack("<i", f.read(4))[0]).decode(); pivot = struct.unpack("<3f", f.read(12)); nv, ni = struct.unpack("<2i", f.read(8))
            out.append((name, pivot, np.frombuffer(f.read(nv*32), "<f4").reshape(-1, 8).copy(), np.frombuffer(f.read(ni*2), "<u2").reshape(-1, 3).astype(int)))
    return out
def write(path, parts):
    with open(path, "wb") as f:
        f.write(struct.pack("<i", len(parts)))
        for name, pivot, v, t in parts: n = name.encode(); f.write(struct.pack("<i", len(n)) + n + struct.pack("<3f", *pivot) + struct.pack("<2i", len(v), t.size) + v.astype("<f4").tobytes() + t.astype("<u2").tobytes())
def pieces(v, t):
    """The body is many closed shapes: which one each triangle belongs to."""
    from scipy.sparse import coo_matrix; from scipy.sparse.csgraph import connected_components
    _, at = np.unique(np.round(v[:, :3] / 2e-6).astype(np.int64), axis=0, return_inverse=True); at = at.ravel(); a = at[t]; n = at.max() + 1
    _, label = connected_components(coo_matrix((np.ones(len(t)*2), (np.r_[a[:, 0], a[:, 1]], np.r_[a[:, 1], a[:, 2]])), (n, n)), directed=False); return label[a[:, 0]]
def split(path, keys):
    parts = read(path); have = {p[0] for p in parts}
    if keys.keys() & have: print(os.path.basename(path), "is split already"); return
    i = next(k for k, p in enumerate(parts) if p[0] == "Body"); name, pivot, v, t = parts[i]; label = pieces(v, t); assert not any(pivot); own = {}
    box = {k: (v[np.unique(t[label == k])][:, :3].min(0), v[np.unique(t[label == k])][:, :3].max(0)) for k in np.unique(label)}
    for key, (x, y, w, h, high) in keys.items():
        want = np.array([x - w/2, y - h/2, x + w/2, y + h/2, F - high]); off = {k: abs(np.array([*lo[:2], *hi[:2], lo[2]]) - want).max() for k, (lo, hi) in box.items()}; best = min(off, key=off.get)
        assert off[best] < .0011, (key, off[best], [np.round(q, 4) for q in box[best]]); own[key] = best; print(f"{key:12} {off[best]*1000:.2f} mm off, {(label == best).sum()} triangles")
    assert len(set(own.values())) == len(own)
    if "CrossDip" in own: label[label == own.pop("CrossDip")] = own["Cross"]
    def part(mask, at): used, t2 = np.unique(t[mask], return_inverse=True); w = v[used].copy(); w[:, :3] -= np.array(at, "f4"); return at, w, t2.reshape(-1, 3)
    parts[i] = (name, *part(~np.isin(label, list(own.values())), (0., 0., 0.)))
    for key, k in own.items(): x, y = keys[key][:2]; parts.append((key, *part(label == k, (x, y, F))))
    write(path, parts); print(os.path.basename(path), len(parts), "parts,", sum(len(p[3]) for p in parts), "triangles")
if __name__ == "__main__":
    split(os.path.join(MODELS, "build", "pda.mesh"), PDA); split(os.path.join(MODELS, "build_console", "console.mesh"), CONSOLE)
