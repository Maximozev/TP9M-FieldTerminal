"""One frame for each named pose of a device, for render.py. Run: python still.py <device> <out.npz> <page.png> <pose> ...
A pose is hold, near, low or one, and after a dot what the thumbs do: power, ok, up, down, left, right,
or a key of units.json that a thumb presses, such as KeyMenu."""
import sys, os; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np, json, hands as h, units
name, out, page, *want = sys.argv[1:]; h.use(name); T = units.ALL[name].get("thumbs") or json.load(open(os.environ["PDA_THUMBS"])); T = {k: (np.array(v[0]), v[1], v[2]) for k, v in T.items()}
AT = dict(hold=((0, -.032, .245), (7, 0, 0)), near=((0, -.014, .137), (5, 0, 0)), low=((0, -.219, .235), (38, 0, 0)), one=((-.087, -.125, .328), (18, -12, 6)))
AT["low"] = ((0, -.219 + (.146 - units.ALL[name]["size"][1])/2*np.cos(np.radians(38)), .235), (38, 0, 0))      # as PdaPoses.Lowered
arms = h.Arms(); K = {k: [] for k in ("v", "n", "d", "r", "screen")}; right = (arms.w * np.array([("HumanR" in x) for x in arms.names])[arms.b]).sum(1) > .5
for w in want:
    pose, _, does = w.partition("."); p, e = AT[pose]; p = np.array(p) + (np.array(units.ALL[name].get("shift", (0, 0, 0))) if pose != "one" else 0); d, r = h.in_game(p), h.euler(*e); arms.reset()
    arms.hold(1, d, r, 1, T["PowerL" if does == "power" else "RestL"], 1, (-.7, -1, .3)); arms.hold(-1, d, r, 1, T.get("On" + does.capitalize(), T["RestR"]), 1, units.ALL[name].get("right_elbow", (-.8, -1, -.3)))
    if key := units.ALL[name].get("keys", {}).get(does):
        side = key["side"]; at, R, _ = units.grip(name, side); q = json.load(open(os.path.join(units.HERE, "keys.json")))[f"{name}|{does}|Middle|False"]
        arms.touch(side, d, r, at + np.array((0, key.get("slide", 0), 0)), R, 1, (np.array(q[0]), q[1], q[2]), 1, (-.7, -1, .3) if side > 0 else units.ALL[name].get("right_elbow", (-.8, -1, -.3)))
    v, n = arms.skin()
    if pose == "one": v[right] += (0, -5, 0)
    for k, x in zip(K, (v, n, d, r, os.path.abspath(page))): K[k].append(x)
np.savez(out, uv=arms.uv, t=arms.tris, m=arms.mat, **{k: np.array(v) for k, v in K.items()})
