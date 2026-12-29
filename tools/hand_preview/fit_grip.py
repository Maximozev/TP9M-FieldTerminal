"""Finds how the left hand holds a device: where the wrist is, how the hand is turned and how far each finger is closed, on the real glove mesh.
The right hand is the same, mirrored. Run: python fit_grip.py <device> [seconds] ; writes the grip into units.json"""
import sys, os, json, math, time; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np, hands as h, units
from concurrent.futures import ProcessPoolExecutor
LIMITS = [(-75, 97), (-62, 50), (-20, 40), (10, 140), (-6, 6)]
# Where the device is held, in eye space: hold, near, low, one hand. PdaPoses.cs
POSES = [((0, -.032, .245), (7, 0, 0)), ((0, -.014, .137), (5, 0, 0)), ((0, -.219, .235), (38, 0, 0)), ((-.087, -.125, .328), (18, -12, 6)), ((-.020, -.208, .307), (16, -20, 30)), ((-.06, -.44, .24), (71, -14, 10))]
def joints(a, k="L"):
    P = lambda x: a.B(k + x); f = a.rot[P("Forearm1")] @ np.array([-1, 0, 0]); palm, pp = a.world(P("Palm")); el = a.world(P("Forearm1"))[1]; sh = a.world(P("Upperarm"))[1]; w = palm.T @ ((pp - el) / np.linalg.norm(pp - el)); sg = 1 if k == "L" else -1
    q = a.rot[P("Forearm2")]; tw = 2*math.degrees(math.atan2(q[2, 1], q[1, 1])) * -sg; u = (el - sh) / np.linalg.norm(el - sh); fo = (pp - el) / np.linalg.norm(pp - el)
    return [tw, math.degrees(math.atan2(-w[1], -w[0])), math.degrees(math.atan2(w[2]*sg, -w[0])), math.degrees(math.acos(np.clip(u @ fo, -1, 1))), math.degrees(math.asin(np.clip(f[2], -1, 1)))]
ELBOW = lambda i: (-.7, -1, .3) if i < 5 else (-.8, -2.4, -1.7)
def thumb_of(x): q = h.m2q(h.q2m(h.PRESS[0]) @ h.axis((1, 0, 0), x[0]) @ h.axis((0, 1, 0), x[1]) @ h.axis((0, 0, 1), x[2])); return q, x[3], x[4]
WEIGHT = {1: float(os.environ.get("POWER", 1)), -1: float(os.environ.get("PAD", 1))}                      # how much the power button and the pad count
class Hand:
    """Only the vertices of one hand, for any place and any curl."""
    def __init__(self, side=1, thin=1):
        a = self.a = h.Arms(); s = "LR"[side < 0]; self.side = side; self.names = [s + "Palm"] + [f"{s}Digit{f}{j}" for f in range(1, 6) for j in range(1, 4)]
        ids = [next(i for i, n in enumerate(a.names) if n.endswith(x)) for x in self.names]; m = a.mask(*self.names); idx = np.nonzero(m)[0][::thin]; self.idx = idx; self.V = np.c_[a.v[idx], np.ones(len(idx))]
        W = np.zeros((len(idx), 16)); own = {b: k for k, b in enumerate(ids)}
        for c in range(a.w.shape[1]):
            for r, (b, w) in enumerate(zip(a.b[idx, c], a.w[idx, c])): W[r, own.get(int(b), 0)] += w
        self.W = W; self.bind = a.bind[ids][:, :3]; self.local = np.einsum("bij,nj->bni", self.bind, self.V); self.off = [a.pos[a.B(n)] for n in self.names]; self.bone = W.argmax(1); self.N = a.n[idx]
    def bones(self, wrist, hand, closed, thumb):
        R, t = [hand], [np.asarray(wrist, float)]
        for f in range(5):
            r, p = hand, t[0]
            for j in range(3):
                p = p + r @ self.off[1 + f*3 + j]; r = r @ ((h.q2m(h.sided(thumb[0], self.side)) if j == 0 else h.axis((0, 0, 1), thumb[j])) if f == 0 else (h.axis((0, 1, 0), self.side * closed[f-1][3]) if j == 0 and len(closed[f-1]) > 3 else np.eye(3)) @ h.axis((0, 0, 1), closed[f-1][j])); R.append(r); t.append(p)
        return np.array(R), np.array(t)
    def thumb(self, wrist, hand, thumb):
        """Only the thumb, and which of its vertices are the pad: 4 to 13 mm from its end."""
        if not hasattr(self, "T"):
            m = np.nonzero((self.bone >= 1) & (self.bone <= 3))[0]; own = self.local[3][m]; last = self.bone[m] == 3; end = own[last, 0].min(); self.T = m, last & (own[:, 0] > end + .004) & (own[:, 0] < end + .013), self.W[m][:, :4], self.local[:4, m]
        m, tip, W, local = self.T; R, t = [hand], [np.asarray(wrist, float)]; r, p = hand, t[0]
        for j in range(3): p = p + r @ self.off[1 + j]; r = r @ (h.q2m(h.sided(thumb[0], self.side)) if j == 0 else h.axis((0, 0, 1), thumb[j])); R.append(r); t.append(p)
        return np.einsum("nb,bni->ni", W, np.einsum("bij,bnj->bni", np.array(R), local) + np.array(t)[:, None]), tip
    def __call__(self, wrist, hand, closed, thumb):
        R, t = self.bones(wrist, hand, closed, thumb); return np.einsum("nb,bni->ni", self.W, np.einsum("bij,bnj->bni", R, self.local) + t[:, None])
    def pads(self):
        """The palm's side of each finger's two outer bones: the fingers' inside faces -Y of their bones."""
        n = np.einsum("nij,nj->ni", self.bind[self.bone][:, :, :3], self.N); return [np.nonzero((self.bone == 1 + f*3 + j) & (n[:, 1] < -.5))[0] for f in range(1, 5) for j in (1, 2)], np.nonzero((self.bone == 0) & (n[:, 1] < -.5))[0]
def eyes(name):
    """The player's eye in the case's space, while both hands hold it, close up, and in one hand."""
    s = np.array(units.ALL[name].get("shift", (0, 0, 0)), float); return [h.euler(*POSES[i][1]).T @ -h.in_game(np.array(POSES[i][0]) + (s if i < 3 else 0)) for i in (0, 1, 3)]
def shows(v, eye, half, top=.073):
    """How far the highest of these points shows above the case's upper edge, seen by that eye. Below 0 it is hidden."""
    q = v[(v[:, 2] > .011) & (np.abs(v[:, 0]) < half - .004)]
    return float((np.minimum(*(eye[1] + (q[:, 1] - eye[1]) * (z - eye[2]) / (q[:, 2] - eye[2]) for z in (-.011, .011))) - top).max()) if len(q) else -.05
def lines(p, hand, v):
    """The middle line of each finger, from its root to its end."""
    out, k = [], np.linspace(0, 3, 13); i = np.minimum(k.astype(int), 2)
    for b in range(4, 16, 3): a = np.concatenate([p[b:b+3], v[hand.bone == b + 2].mean(0)[None]]); out.append(a[i] + (a[i+1] - a[i]) * (k - i)[:, None])
    return out
def order(L):
    """How far each finger stays on its own side of the next one, across the fingers. Below 0 they cross."""
    d = sum(l[-1] - l[0] for l in L)[:2]; n = np.array((-d[1], d[0])) / np.linalg.norm(d); n = n * np.sign((L[0][0] - L[3][0])[:2] @ n); return [float(((a - b)[4:, :2] @ n).min()) for a, b in zip(L, L[1:])]
def unpack(x, base): return base[0] + x[:3] / 1000, base[1] @ h.axis((0, 0, 1), x[5]) @ h.axis((0, 1, 0), x[4]) @ h.axis((1, 0, 0), x[3]), x[6:18].reshape(4, 3)
def run(job):
    name, seed, seconds, start = job; rng = np.random.default_rng(seed); u = units.ALL[name]; room = units.Room(name); hand = Hand(1, 2); pads, palm = hand.pads(); arms = h.Arms(); base = (h.wrist_from_device(1), h.hand_in_device(1)); thumb = h.PRESS
    look, half = eyes(name) if name == 'Rugged' else [], u['size'][0] / 2
    at = u['thumb_at']; power = np.array([*u['power'], -.011 - at['power_high']]); pad = np.array([-u['pad'][0] - at.get('grip_out', at.get('ok_out', 0)), u['pad'][1], -.011 - at['ok_high']])
    pda = Hand(1, 9).bones(*base, h.CLOSED, thumb)[1][1]; global PDA_ROOT, OWN; PDA_ROOT = pda; OWN = []
    for i, (p, e) in enumerate(POSES): arms.reset(); arms.touch(1, h.in_game(p), h.euler(*e), *base, 1, thumb, 1, ELBOW(i)); OWN.append(joints(arms))
    def cost(x, full=False):
        w, R, c = unpack(x, base); v = hand(w, R, c, thumb); d = room(v); own = hand.bone; notthumb = (own == 0) | (own > 3); deep = np.maximum(0, -d - .0015) * notthumb           # leather gives: on the PDA it is up to 3.5 mm
        touch = [max(0, d[p].min() - .0005) if len(p) else 0 for p in pads]; hold = max(0, np.sort(d[palm])[len(palm)//12] - .001); root = hand.bones(w, R, c, thumb)[1][1]
        root = hand.bones(w, R, c, thumb)[1][1]; presses = 0; told = []
        for x5, goal_, over in ((x[18:23], power, 1), (x[23:28], pad, -1)):                            # the thumb on the power button, and on the pad with the other hand
            tv, tip = hand.thumb(w, R, thumb_of(x5)); near = tv[tip]; at = near[np.argsort(near[:, 2])[-8:]]; miss = np.hypot(*(at.mean(0)[:2] - goal_[:2])); high = abs(at[:, 2].max() - goal_[2]); inside = np.maximum(0, -room(tv * (over, 1, 1)) - .0020); told.append([round(float(q) * 1000, 1) for q in (miss, high, inside.max())])
            presses += WEIGHT[over] * (3*miss + 4*high + 9*inside.max() + 20*inside.mean() + .00003*np.abs(x5[:3]).sum() + .001*(max(0, -x5[3]) + max(0, -x5[4]) + max(0, x5[3] - 50) + max(0, x5[4] - 60)))
        s = 10*deep.max() + 30*deep.mean() + .9*sum(touch[1::2]) + .4*sum(touch[0::2]) + 1.2*hold + presses
        s += 2*np.maximum(0, -.004 - v[notthumb, 2]).max() + 3*max(0, w[1] - u['thumb_at'].get('wrist_below', 9))           # only the thumb comes to the front
        if look: L = lines(hand.bones(w, R, c, thumb)[1], hand, v); fingers = v[own > 3]; s += 5*max(0, fingers[:, 0].max() + .008) + 6*sum(max(0, shows(fingers, e, half) + .004) for e in look) + 4*sum(max(0, .017 - q) for q in order(L))      # clear of the other hand's, no fingertip above the edge, and none across another
        want = np.array(h.CLOSED, float); lean = np.maximum(0, c - (55, 65, 45)) + np.maximum(0, (-4, 0, 0) - c); s += .0010*lean.sum() + .00002*np.abs(np.diff(c, axis=0)).sum() + .000012*np.abs(c - c.mean(0)).sum() + .00003*np.maximum(0, np.abs(x[3:6]) - 25).sum()
        s += .00004*np.maximum(0, np.abs(c[:, 1]*.62 - c[:, 2]) - 8).sum()
        worst = []
        if full or s < cost.best * 1.6 + .004:
            for i, (p, e) in enumerate(POSES):
                arms.reset(); r = h.euler(*e); g = arms.touch(1, h.in_game(p), r, w, R, 1, thumb, 1, ELBOW(i)); q = joints(arms); worst.append(q); s += .0009*sum(max(0, min(a + 2, o) - v_) + max(0, v_ - max(b - 2, o)) for v_, o, (a, b) in zip(q[:4], OWN[i], LIMITS)) + .02*max(0, getattr(arms, "pulled", 0) - .02)
        if full: return s, dict(deep=round(float(deep.max())*1000, 2), touch=[round(float(t)*1000, 1) for t in touch], palm=round(float(hold)*1000, 1), presses=told, reach=round(float(v[own > 3, 0].max())*1000, 1), shows=[round(shows(v[own > 3], e, half)*1000, 1) for e in look], order=[round(q*1000, 1) for q in order(lines(hand.bones(w, R, c, thumb)[1], hand, v))], root=(root*1000).round().tolist(), joints=[[round(z) for z in q] for q in worst])
        return s
    cost.best = 9; x = np.array(start, float); best = cost(x); cost.best = best; step = np.array([12, 12, 12, 14, 14, 14] + [10]*12 + [18, 18, 18, 14, 14]*2, float); began = time.time(); k = 0; top, now = x, best; hot = float(os.environ.get('HOT', 1))
    while (gone := (time.time() - began) / seconds) < 1:
        heat = hot * .02 ** gone; y = x + rng.normal(size=28) * step * heat * (rng.random(28) < (.25 if k % 3 else .7)); c = cost(y); k += 1
        if c < now or rng.random() < math.exp(min(0, (now - c) / (.010 * hot * .01 ** gone))): x, now = y, c        # now and then a step back, to find a way round
        if c < best: top, best = y, c; cost.best = best
    return cost(top, True), top, k
def known(name):
    """The search's numbers for the grip that is in units.json."""
    w, R, c = units.grip(name, 1); r = h.hand_in_device(1).T @ R; y = math.asin(np.clip(-r[2, 0], -1, 1)); c = [r_[:3] for r_ in c]; return [*((w - h.wrist_from_device(1)) * 1000), math.degrees(math.atan2(r[2, 1], r[2, 2])), math.degrees(y), math.degrees(math.atan2(r[1, 0], r[0, 0])), *np.ravel(c), 0, 0, 0, 30, 36, 0, 0, 0, 20, 20]
if __name__ == "__main__":
    name, seconds = sys.argv[1], float(sys.argv[2]) if len(sys.argv) > 2 else 60; half = units.ALL[name]["size"][0]/2; C = [(8, 14, 9)]*4
    starts = [[(-half + .1175)*1000 + a - 12, b, c + 14, d, e, 0, *np.ravel([(0, 6, 4)]*4), *[0, 0, 0, 30, 36]*2] for a, b, c, d, e in ((0, 0, 0, 0, 0), (-4, 6, 8, 0, 15), (-4, 6, 8, 0, -15), (-10, 10, 5, 15, 0), (-10, 10, 5, -15, 0), (-12, 16, 14, 0, 25), (-12, 16, 14, 0, -25), (-6, 20, 18, 10, 10))]
    if name == "Console":                                         # the palm at the side of the grip, the fingers around it
        full = np.ravel([(20, 50, 25), (30, 50, 25), (40, 45, 25), (45, 50, 25)]).tolist(); starts = [[x_, y_ - 45, z_, a_, b_, c_, *full, 0, 0, 0, 30, 36, 0, 0, 0, 20, 20] for x_, y_, z_, a_, b_, c_ in ((-50, 50, -22, 39, 4, -15), (-55, 45, -20, 45, 0, 0), (-55, 35, -20, 50, 10, 15), (-60, 50, -25, 45, 20, 0), (-48, 40, -10, 30, 0, 10), (-60, 30, -15, 55, 0, 20), (-55, 60, -25, 40, 10, 0), (-50, 40, -20, 35, -10, 25), (-60, 45, -30, 60, 10, 10), (-55, 25, -20, 45, 20, 0), (-45, 55, -10, 35, 10, 20), (-65, 45, -20, 50, -5, 30))]
    if name == "Rugged": starts = [[a, b, c, d, 0, e, *np.ravel([(4, 10, 8), (8, 13, 8), (8, 13, 8), (8, 10, 8)]), *[0, 0, 0, 30, 36]*2] for a, b, c, d, e in ((-6, 0, 2, 0, 0), (-6, 4, 2, 0, -6), (-9, -4, 3, 5, 6), (-6, 8, 3, 0, -12), (-10, 4, 5, 8, 0), (-4, -8, 2, 0, 8), (-8, 0, 4, -6, -4), (-8, 6, 4, 10, -8))]
    keep = os.path.join(os.environ.get("TEMP", "."), f"grip_{name}.json")
    if "on" in sys.argv: starts = [json.load(open(keep)) if os.path.exists(keep) else known(name)] * 12                   # goes on from the last run
    if 'wide' in sys.argv: starts = [[*(np.array(starts[i % len(starts)][:6]) + np.random.default_rng(i).normal(0, (8, 10, 8, 12, 8, 14))), *starts[i % len(starts)][6:]] for i in range(16)] + [[*x_, *starts[0][6:]] for x_ in ((-57, 60, -28, 54, 4, -15), (-57, 50, -28, 54, 4, 0))]
    with ProcessPoolExecutor(int(os.environ.get('CORES', 18))) as ex: done = sorted(ex.map(run, [(name, i, seconds, s) for i, s in enumerate(starts)]), key=lambda r: r[0][0])
    print("PDA root", (Hand(1, 9).bones(h.wrist_from_device(1), h.hand_in_device(1), h.CLOSED, h.PRESS)[1][1]*1000).round())
    for (s, info), x, k in done[:4]: print(round(s, 5), k, info, x[:6].round(1).tolist(), flush=True)
    (s, info), x, _ = done[0]; json.dump(x.tolist(), open(keep, "w")); w, R, c = unpack(x, (h.wrist_from_device(1), h.hand_in_device(1))); units.ALL[name]["grip"] = dict(wrist=[round(float(q), 4) for q in w], hand=[round(float(q), 4) for q in h.m2q(R)], closed=[[round(float(q), 1) for q in r] for r in c])
    if name != "Pda": units.save()
    print(json.dumps(units.ALL[name]["grip"]))
