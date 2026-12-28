"""Measures recorded runs (see sequence.py) on a device: the joints of both arms, how deep each hand and forearm is in the case, how fast they go,
how far apart the hands are, and where the glove is against the glass. Run: python measure.py <device> <thumbs.json> <folder of a run> ..."""
import json, sys, math, os, io, contextlib, runpy; HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
import numpy as np
from concurrent.futures import ProcessPoolExecutor
NAMES, LIMITS = ["turn", "bend", "tilt", "fold", "sideways"], [(-75, 97), (-62, 50), (-20, 40), (10, 140), (-6, 6)]
def one(job):
    device, thumbs, folder = job; os.environ["PDA_UNIT"] = device; import hands as h, units, fit_grip; kind = os.path.basename(os.path.normpath(folder)); npz = os.path.join(folder, "m_" + device + ".npz"); single = kind.endswith("one"); J = []; old = h.Arms.skin
    def skin(self): J.append(fit_grip.joints(self, "L") + fit_grip.joints(self, "R")); return old(self)
    h.Arms.skin = skin; sys.argv = ["x", folder, thumbs, npz] + (["one"] if single else []) + ["0", "99999", "3"]
    with contextlib.redirect_stdout(io.StringIO()): runpy.run_path(os.path.join(HERE, "sequence.py"), run_name="__main__")
    h.Arms.skin = old; z = np.load(npz, allow_pickle=True); a = h.Arms(); rows = [json.loads(x) for x in open(os.path.join(folder, "seq.jsonl"))][::3]; J = np.array(J); room = units.Room(device)
    part = lambda *n: (a.w * np.array([any(k in x for k in n) for x in a.names])[a.b]).sum(1) > .5
    L, R = part("HumanL"), part("HumanR"); glove = part("HumanRPalm", "HumanRDigit"); v, d, r = z["v"], z["d"], z["r"]; lv = np.stack([(v[i] - d[i]) @ r[i] for i in range(len(v))]); deep = lambda q: max(0, float(-room(q).min())) * 1000
    t, w, hd, seen = (np.array([f[k] for f in rows]) for k in ("t", "weight", "hand", "seen")); out = [f"{device} {kind}"]
    for k, o, m, on in (("left", 0, L, (w > .99) & (seen > 0)), ("right", 5, R, hd >= (.55 if not single else 9))):
        if not on.any(): continue
        out.append(f"  {k:5s} " + ", ".join(f"{n} {J[on, o+i].min():.0f}..{J[on, o+i].max():.0f}" + ("" if lo <= J[on, o+i].min() and J[on, o+i].max() <= hi else f" !! at {t[on][np.argmax(np.maximum(J[on, o+i] - hi, lo - J[on, o+i]))]:.2f}") for i, (n, (lo, hi)) in enumerate(zip(NAMES, LIMITS))))
        D = np.array([deep(lv[i][m]) if on[i] else 0 for i in range(len(v))]); both = on[1:] & on[:-1]; speed = np.linalg.norm(np.diff(v[:, m], axis=0), axis=2).max(1) * 20 * both; jump = np.abs(np.diff(J[:, o:o+4], axis=0)).max(1) * both
        out.append(f"        in the case {D.max():.1f} mm at {t[D.argmax()]:.2f} (usual {np.median(D[on]):.1f}), over 4 mm: " + ",".join(f"{x:.2f}" for x in t[D > 4][:14]) + f"; fastest {speed.max():.2f} m/s at {t[speed.argmax()]:.2f}; biggest joint step {jump.max():.0f} deg in 0.05 s at {t[jump.argmax()]:.2f}")
    C = [i for i, f in enumerate(rows) if f.get("wipe") and f["wipe"][3] > .98 and -.075 < f["wipe"][2] < -.060]
    if C:
        front = json.load(open(os.path.join(units.folder(device), "layout.json")))["screen"]["z"]; g = [min(front - lv[i][glove][:, 2]) * 1000 for i in C]; behind = [int(((lv[i][glove][:, 2] > .011) & (np.abs(lv[i][glove][:, 0]) < units.ALL[device]["size"][0] / 2 - .01) & (np.abs(lv[i][glove][:, 1]) < .05)).sum()) if f.get("wipe") and f["wipe"][3] > .3 else 0 for i, f in enumerate(rows)]
        out.append(f"        glove off the glass while wiping {min(g):.1f}..{max(g):.1f} mm, from {t[C[0]]:.2f} to {t[C[-1]]:.2f}; points of it behind the case with the hand turned: {max(behind)}")
    if hd.max() > 0:
        from scipy.spatial import cKDTree
        out.append("  hands apart at least %.0f mm at %.2f" % min((cKDTree(v[i][L][::3]).query(v[i][R][::3])[0].min() * 1000, t[i]) for i in range(len(v)) if hd[i] >= .55))
    z.close(); os.remove(npz); return "\n".join(out)
if __name__ == "__main__":
    with ProcessPoolExecutor(6) as ex:
        for x in ex.map(one, [(sys.argv[1], sys.argv[2], f) for f in sys.argv[3:]]): print(x, flush=True)
