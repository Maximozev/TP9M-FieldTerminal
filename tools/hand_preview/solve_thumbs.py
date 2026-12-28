"""Finds the thumb poses in ArmPoser.cs on the real glove mesh: which way the thumb has to turn and curl so that its pad lies on a button
without going into the case. Both sides are solved on their own hand and printed the way ArmPoser wants them (written for the left).
Run: python -I solve_thumbs.py <out.json>"""
import sys, os, json; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np, hands as h
F = -.011; PX, PY = -.1040, .0080; QX, QY = .0995, .0100
#        side, x, y, height of what is touched, how far above it the thumb stays
PAD = dict(Ok=(0, 0), Up=(0, .0085), Down=(0, -.0085), Left=(-.0060, 0), Right=(.0075, 0))
JOBS = dict(RestL=(1, -.1050, .0310, F, 0), HoverL=(1, PX, PY + .004, F - .0030, .012), PowerL=(1, PX, PY, F - .0016, 0), RestR=(-1, .1040, .0310, F - .0013, 0))
for k, (x, y) in PAD.items(): JOBS["Over" + k] = (-1, QX + x, QY + y, F - (.0018 if k == "Ok" else .0010), .006)
for k, (x, y) in PAD.items(): JOBS["On" + k] = (-1, QX + x, QY + y, F - (.0018 if k == "Ok" else .0010), 0)
# The right thumb slides between its poses, so each one starts from its neighbour and stays as close to it as it can.
FROM = dict(OverUp="OverOk", OverDown="OverOk", OverLeft="OverOk", OverRight="OverOk", OnOk="OverOk", OnUp="OnOk", OnDown="OnOk", OnLeft="OnOk", OnRight="OnOk")
arms = h.Arms(); rng = np.random.default_rng(3)
def setup(side):
    arms.reset(); arms.hold(side, (0, -.1, .3), np.eye(3), 1, h.REST); s = "LR"[side < 0]
    R0, t0 = arms.world(arms.B(s + "Palm")); D = np.array([0, -.1, .3]); to = lambda R, t: (arms.eye_rot.T @ R, arms.eye_rot.T @ (t - arms.eye) - D)
    digits = [f"{s}Digit1{j}" for j in "123"]; idx = np.nonzero(arms.mask(*digits))[0]; ids = [next(i for i, n in enumerate(arms.names) if n.endswith(d)) for d in digits]
    fixed = np.zeros((len(arms.names), 3, 4))
    for i, n in enumerate(arms.names):
        if n in arms.rot: R, t = to(*arms.world(n)); fixed[i] = np.hstack([R, t[:, None]]) @ arms.bind[i]
    P = to(R0, t0); pos = [arms.pos[arms.B(d)] for d in digits]; V, W, B = arms.v[idx], arms.w[idx], arms.b[idx]; own = np.einsum("ij,nj->ni", arms.bind[ids[2]][:, :3], V) + arms.bind[ids[2]][:, 3]; last = (W * (B == ids[2])).sum(1) > .5; end = own[last, 0].min()
    tip = last & (own[:, 0] > end + .004) & (own[:, 0] < end + .013)          # the pad: 4 to 13 mm from the end of the thumb
    def pose(root, c1, c2):
        m = fixed.copy(); R, t = P[0] @ h.q2m(h.sided(root, side)), P[1] + P[0] @ pos[0]
        for k in range(3):
            if k: t = t + R @ pos[k]; R = R @ h.axis((0, 0, 1), (c1, c2)[k-1])
            m[ids[k]] = np.hstack([R, t[:, None]]) @ arms.bind[ids[k]]
        b = np.einsum("nk,nkij->nij", W, m[B]); return np.einsum("nij,nj->ni", b[:, :, :3], V) + b[:, :, 3]
    return pose, tip
def mul(a, b): return h.m2q(h.q2m(a) @ h.q2m(b))
def height(p):
    """Front surface under each point: case, and the metal surround of the display."""
    z = np.full(len(p), F); z[(p[:, 0] > -.0941) & (p[:, 0] < .0851)] = F - .0022; out = (abs(p[:, 0]) > .1175) | (abs(p[:, 1]) > .073); z[out] = 1; return z
def cost(v, job, x, base, pull=1):
    side, tx, ty, surface, up = job; p, tip = v; near = p[tip]; order = np.argsort(near[:, 2])[-12:]; pad = near[order]; low = pad[:, 2].max(); c = pad.mean(0)
    deep = np.maximum(0, p[:, 2] - np.minimum(height(p), 1) - .0006); deep[p[:, 2] > .004] = 0
    onto = 0 if up else abs(low - surface)
    if up: onto = abs(low - (surface - up))
    hidden = p[(abs(p[:, 0]) < .1175)]; fat = np.maximum(0, hidden[:, 2] - F).max() if len(hidden) and not up else 0
    return 3*np.hypot(c[0]-tx, c[1]-ty) + 6*onto + 4*deep.max() + 1*fat*(fat > .0012) + pull*.00005*np.linalg.norm(x - base) + .00003*(abs(x[3]-15) + abs(x[4]-20)) + .001*max(0, -x[3]) + .001*max(0, -x[4]) + .001*max(0, x[4]-60) + .001*max(0, x[3]-50), dict(pad=c.round(4).tolist(), low=round(float(low), 4), deep=round(float(deep.max()), 4))
out = {}; before = {}
for name, job in JOBS.items():
    pose, tip = setup(job[0]); best = None
    near = FROM.get(name); pull = 2 if near else 1
    for start in ([(np.array(out[near][0]), *out[near][1:])] if near else (h.REST, h.PRESS)):
        base = np.array([0, 0, 0, start[1], start[2]], float)
        make = lambda x: (mul(start[0], h.m2q(h.axis((1, 0, 0), x[0]) @ h.axis((0, 1, 0), x[1]) @ h.axis((0, 0, 1), x[2]))), x[3], x[4])
        x = base.copy(); score, info = cost((pose(*make(x)), tip), job, x, base, pull); step = np.array([18, 18, 18, 14, 14.])
        for it in range(2600):
            y = x + rng.normal(size=5) * step * .996 ** (it / 2.2); c, i = cost((pose(*make(y)), tip), job, y, base, pull)
            if c < score: x, score, info = y, c, i
        if best is None or score < best[0]: best = (score, make(x), info)
    q, c1, c2 = best[1]; out[name] = [[round(float(v), 4) for v in q], round(float(c1), 1), round(float(c2), 1)]
    print(f"{name:8} cost {best[0]:.4f} {best[2]}  target {job[1:4]} -> {out[name]}", flush=True)
json.dump(out, open(sys.argv[1], "w"), indent=1)
