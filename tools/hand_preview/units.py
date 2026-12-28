"""The devices as the hand tools see them: units.json (the same numbers as src/FieldTerminal.Core/Units.cs) and the room their mesh takes."""
import json, os, struct, sys
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__)); ALL = json.load(open(os.path.join(HERE, "units.json"), encoding="utf-8"))
MODELS = os.environ.get("PDA_MODELS", os.path.join(HERE, "..", "..", "assets", "model"))
def save(): open(os.path.join(HERE, "units.json"), "w", encoding="utf-8", newline="\n").write("{\n" + ",\n".join(f' "{k}": {json.dumps(v)}' for k, v in ALL.items()) + "\n}\n")
def folder(name): return os.path.join(MODELS, ALL[name]["folder"])
def parts(name):
    """{part: (pivot, vertices, triangles)} from the mod's own mesh file."""
    out = {}
    with open(os.path.join(folder(name), ALL[name]["mesh"]), "rb") as f:
        for _ in range(struct.unpack("<i", f.read(4))[0]):
            n = f.read(struct.unpack("<i", f.read(4))[0]).decode(); pivot = np.array(struct.unpack("<3f", f.read(12))); nv, ni = struct.unpack("<2i", f.read(8))
            out[n] = pivot, np.frombuffer(f.read(nv*32), "<f4").reshape(-1, 8)[:, :3] + pivot, np.frombuffer(f.read(ni*2), "<u2").reshape(-1, 3).astype(int)
    return out
class Room:
    """How far a point is from the case, in metres; below 0 it is inside. Only what shows from the front or the back counts, holes are filled."""
    CELL, PAD = .001, .040
    def __init__(self, name, skip=()):
        from scipy.ndimage import distance_transform_edt
        pts = []; rng = np.random.default_rng(1)
        for n, (_, v, t) in parts(name).items():
            if n in skip: continue
            a, b, c = v[t[:, 0]], v[t[:, 1]], v[t[:, 2]]; area = np.linalg.norm(np.cross(b - a, c - a), axis=1) / 2; k = np.maximum(1, np.ceil(area / 1.0e-7)).astype(int); i = np.repeat(np.arange(len(t)), k)
            u, w = rng.random(len(i)), rng.random(len(i)); f = u + w > 1; u[f], w[f] = 1 - u[f], 1 - w[f]; pts += [v, a[i] + (b - a)[i] * u[:, None] + (c - a)[i] * w[:, None]]
        p = np.concatenate(pts); self.low = p.min(0) - self.PAD; n = np.ceil((p.max(0) + self.PAD - self.low) / self.CELL).astype(int) + 1; q = np.round((p - self.low) / self.CELL).astype(int)
        near, far = np.full(n[:2], 10**6), np.full(n[:2], -1); np.minimum.at(near, (q[:, 0], q[:, 1]), q[:, 2]); np.maximum.at(far, (q[:, 0], q[:, 1]), q[:, 2])
        z = np.arange(n[2])[None, None]; full = (z >= near[..., None]) & (z <= far[..., None]); self.near, self.far = near, far
        self.field = ((distance_transform_edt(~full) - distance_transform_edt(full)) * self.CELL).astype(np.float32); self.size = n
    def __call__(self, p):
        q = (np.asarray(p) - self.low) / self.CELL; out = np.maximum(0, np.maximum(-q, q - (self.size - 1.001))); q = np.clip(q, 0, self.size - 1.001); i = q.astype(int); f = q - i; d = 0
        for a in (0, 1):
            for b in (0, 1):
                for c in (0, 1): d = d + self.field[i[..., 0]+a, i[..., 1]+b, i[..., 2]+c] * abs(1-a-f[..., 0]) * abs(1-b-f[..., 1]) * abs(1-c-f[..., 2])
        return d + np.linalg.norm(out, axis=-1) * self.CELL
def grip(name, side):
    """The wrist and the hand in the device's space."""
    import hands as h
    g = ALL[name].get("grip")
    if not g: return h.wrist_from_device(side), h.hand_in_device(side), h.CLOSED
    x, y, z = g["wrist"]; q = np.array(g["hand"], float)
    if side < 0: q = mirrored(q)
    return np.array([side * x, y, z]), h.q2m(q), g["closed"]
def mirrored(q):
    """The left hand's turn for the right one, whose bones are the left one's seen in a mirror (x to the other side, and its own z too)."""
    import hands as h
    m = h.q2m(q); return h.m2q(np.diag([-1., 1, 1]) @ m @ np.diag([1., 1, -1]))
