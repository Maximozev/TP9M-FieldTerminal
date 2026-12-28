"""Finds the thumb poses for a device whose grip fit_grip.py has found, and writes them into units.json: on its rest, over the buttons and on
each of them. The PDA's own come from solve_thumbs.py. Both are written the way the left hand would have them. Run: python fit_thumbs.py <device>"""
import sys, os, json; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np, hands as h, units, fit_grip as g
from concurrent.futures import ProcessPoolExecutor
def jobs(u):
    F = -.011; (px, py), (qx, qy), s = u["power"], u["pad"], u["step"]; t = u["thumb_at"]; top, key = F - t["ok_high"], F - t["key_high"]; J = {}
    J["RestL"] = (1, *t["rest_left"], 0); J["HoverL"] = (1, px, py + .004, F - t["power_high"], .011); J["PowerL"] = (1, px, py, F - t["power_high"], 0); J["RestR"] = (-1, *t["rest_right"], 0)
    for k, (x, y) in dict(Ok=(0, 0), Up=(0, s), Down=(0, -s), Left=(-s, 0), Right=(s, 0)).items():
        for on, up in (("On", 0), ("Over", .006)): J[on + k] = (-1, qx + x + t.get('ok_out', 0), qy + y, top if k == "Ok" else key, up)
    return J
def mul(a, b): return h.m2q(h.q2m(a) @ h.q2m(b))
def solve(a):
    name, key, job, starts, seed, loops = a; side, tx, ty, surface, up = job; hand = g.Hand(side, 1); w, R, c = units.grip(name, side); room = SOLID[name] if name in SOLID else SOLID.setdefault(name, units.Room(name))
    m = (hand.bone >= 1) & (hand.bone <= 3); hand.V, hand.W, hand.local, hand.bone, hand.N = hand.V[m], hand.W[m], hand.local[:, m], hand.bone[m], hand.N[m]
    own = hand.local[3]; last = hand.bone == 3; end = own[last, 0].min(); tip = last & (own[:, 0] > end + .004) & (own[:, 0] < end + .013); rng = np.random.default_rng(seed); done = None
    for s0 in starts:
        base = np.array([0, 0, 0, s0[1], s0[2]], float); pose = lambda x: (mul(s0[0], h.m2q(h.axis((1, 0, 0), x[0]) @ h.axis((0, 1, 0), x[1]) @ h.axis((0, 0, 1), x[2]))), x[3], x[4])
        def cost(x):
            v = hand(w, R, c, pose(x)); near = v[tip]; pad = near[np.argsort(near[:, 2])[-12:]]; low = pad[:, 2].max(); at = pad.mean(0); deep = np.maximum(0, -room(v) - (.0006 if up or key.startswith("Rest") else .0012))
            return 3*np.hypot(at[0] - tx, at[1] - ty) + 6*abs(low - (surface - up)) + 5*deep.max() + (.00005 if len(starts) > 1 else .0001)*np.linalg.norm(x - base) + .00003*(abs(x[3]-15) + abs(x[4]-20)) + .001*(max(0, -x[3]) + max(0, -x[4]) + max(0, x[4]-60) + max(0, x[3]-50)), dict(pad=(at*1000).round(1).tolist(), low=round(float(low)*1000, 1), deep=round(float(deep.max())*1000, 1))
        x = base; best, info = cost(x)
        for i in range(loops):
            y = x + rng.normal(size=5) * (18, 18, 18, 14, 14) * .996 ** (i * 1200 / loops); k, n = cost(y)
            if k < best: x, best, info = y, k, n
        if done is None or best < done[0]: done = best, pose(x), info
    return key, done, job
SOLID = {}
if __name__ == "__main__":
    name = sys.argv[1]; J = jobs(units.ALL[name]); out = {}
    with ProcessPoolExecutor(12) as ex:
        def go(keys, start, n=2):
            for k, d, j in sorted(ex.map(solve, [(name, k, J[k], start(k), s, 1500) for k in keys for s in range(n)]), key=lambda r: -r[1][0]): out[k] = d[1]; info[k] = d, j
        info = {}; go(["RestL", "PowerL", "RestR", "OverOk"], lambda k: (h.REST, h.PRESS, (h.PRESS[0], 5., 10.)), 4)
        go(["HoverL", "OnOk"], lambda k: (out["PowerL" if k == "HoverL" else "OverOk"],)); go([a + b for a in ("Over", "On") for b in ("Up", "Down", "Left", "Right")], lambda k: (out[("Over" if k.startswith("Over") else "On") + "Ok"],))
    for k, (d, j) in info.items(): print(f"{k:9} {d[0]:.4f} {d[2]} wanted {[round(q*1000, 1) for q in j[1:]]}")
    units.ALL[name]["thumbs"] = {k: [[round(float(v), 4) for v in q], round(float(a), 1), round(float(b), 1)] for k, (q, a, b) in out.items()}; units.save()
