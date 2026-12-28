"""Lays the forefingers down once fit_grip.py has found the hold: on the console over the shoulder keys, on the tablet along its back under the
upper edge, against the next finger. Nothing else of the hand moves. Run: python fit_index.py <device>"""
import sys, os; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np, units, fit_grip as g, hands as h
from concurrent.futures import ProcessPoolExecutor
TOP = dict(Rugged=.071, Console=.0665)                            # nothing of the finger is higher than this
def run(a):
    name, seed, start = a; rng = np.random.default_rng(seed); room = units.Room(name); hand = g.Hand(1, 1); w, R, c = units.grip(name, 1); c = [list(r) for r in c]; own = [hand.bone == 4 + j for j in range(3)]
    n = np.einsum("nij,nj->ni", hand.bind[hand.bone][:, :, :3], hand.N); inside = [m & (n[:, 1] < -.5) for m in own]
    def cost(x):
        cl = [[*x[:3], x[3]]] + [r[:3] for r in c[1:]]; v = hand(w, R, cl, h.PRESS); _, p = hand.bones(w, R, cl, h.PRESS); d = room(v); deep = [max(0, -d[m].min() - .0012) for m in own]; off = [max(0, d[m].min()) for m in inside]
        tip = v[own[2]].mean(0); a = np.concatenate([p[4:7], tip[None]]); a = np.concatenate([a, (a[1:] + a[:-1]) / 2]); b = np.concatenate([p[7:10], v[hand.bone == 9].mean(0)[None]]); b = np.concatenate([b, (b[1:] + b[:-1]) / 2]); near = np.sqrt(((a[2:, None] - b[None]) ** 2).sum(2)).min()
        high = max(0, v[own[1] | own[2], 1].max() - TOP[name]); front = max(0, -.004 - v[own[1] | own[2], 2].min())
        s = 12*max(deep) + 1.5*off[2] + 1.0*off[1] + .2*off[0] + 1.5*high + 2*front + 4*max(0, .0165 - near) + .00006*abs(x[3]) + .00002*np.abs(np.diff(x[:3])).sum() + .002*(max(0, -8 - x[0]) + max(0, -x[1]) + max(0, -x[2]) + max(0, x[0] - 80) + max(0, x[1] - 90) + max(0, x[2] - 60) + max(0, abs(x[3]) - 22))
        return s, dict(deep=(np.array(deep)*1000).round(1).tolist(), off=(np.array(off)*1000).round(1).tolist(), high=round(high*1000, 1), next=round(near*1000, 1), tip=(tip*1000).round().tolist())
    x = np.array(start, float); best, info = cost(x)
    for k in range(3500):
        y = x + rng.normal(size=4) * (16, 16, 12, 8) * .9985**k * (rng.random(4) < .6); q, i = cost(y)
        if q < best: x, best, info = y, q, i
    return best, x.round(1).tolist(), info
if __name__ == "__main__":
    name = sys.argv[1]; first = units.ALL[name]["grip"]["closed"][0]
    with ProcessPoolExecutor(12) as ex: done = sorted(ex.map(run, [(name, s, (first[0] + 10*(s % 3), first[1], first[2], (-8, 0, 8, 14)[s % 4])) for s in range(12)]), key=lambda r: r[0])
    for r in done[:4]: print(round(r[0], 4), *r[1:])
    units.ALL[name]["grip"]["closed"][0] = done[0][1]; units.save()
