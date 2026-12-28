"""Turns a recorded run of the mod's own timelines (one JSON line per frame, made by the screen preview) into frames for render.py.
Run: python sequence.py <folder with seq.jsonl and f_000.png ...> <thumbs.json> <out.npz> [one] [first] [last] [step]
For another device than the PDA set PDA_UNIT to its name in units.json; its thumbs come from there."""
import sys, os, json, math
import numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import hands as h, units

folder, thumbs, out = sys.argv[1:4]; one = "one" in sys.argv[4:]; nums = [int(x) for x in sys.argv[4:] if x.isdigit()]
rows = [json.loads(x) for x in open(os.path.join(folder, "seq.jsonl"))]; ids = list(range(len(rows)))
if nums: ids = ids[nums[0]:(nums[1] if len(nums) > 1 else None):(nums[2] if len(nums) > 2 else 1)]
name = os.environ.get("PDA_UNIT", "Pda"); U = units.ALL[name]; h.use(name); keys = [k for k in ("KeyUp", "KeyDown", "KeyLeft", "KeyRight") if name == "Rugged"]
T = {k: (np.array(v[0]), v[1], v[2]) for k, v in (U.get("thumbs") or json.load(open(thumbs))).items()}
ASIDE = np.array([-(U["size"][0] - .235) / 2 if one else U.get("shift", [0])[0], 0, 0])                                # PdaController.Placing
TURN_ELBOW, WIPE_ELBOW = (-0.41, -2.13, 0.47), (-2.09, -2.08, 1.38)                                                 # PdaPoses
TURN_ELBOW = U.get("wipe", {}).get("elbow", TURN_ELBOW)
smooth = lambda t: t * t * (3 - 2 * t)
def mix(a, b, t): return h.slerp(a[0], b[0], t), a[1] + (b[1] - a[1]) * t, a[2] + (b[2] - a[2]) * t
def left(hover, press): return mix(mix(T["RestL"], T["HoverL"], hover), T["PowerL"], press)
def right(lift, push, x, y):
    def at(k): return mix(mix(T[k + "Ok"], T[k + ("Left" if x < 0 else "Right")], abs(x)), T[k + ("Down" if y < 0 else "Up")], abs(y))
    return mix(mix(T["RestR"], at("Over"), lift), at("On"), push)
SIDE = np.array([-.087, -.125, .328, 18, -12, 6])                                          # PdaPoses.OneHand
arms = h.Arms(); K = {k: [] for k in "v n d r screen part_Power part_Pad part_Ok glow_LedRed glow_LedGreen beads".split() + ["part_" + k for k in keys]}
for i in ids:
    f = rows[i]; p = np.array(f["pose"])
    if one: p = p + (SIDE - p) * (1 - f["belt"])
    lh, lp, ld = f["left"]; rl, rp, rd, rx, ry = f["right"]; belt = f["belt"]
    d = p[:3] + ASIDE * (1 - f["belt"]) + (0, 0, 0.0011 * rp * (1 + rd) + .0030 * lp); r = h.euler(p[3], p[4] + 0.55 * rp * (1 + rd) - 1.7 * lp, p[5])
    m, look = np.array(f["ins"]), np.array(f["look"]); belt, over = f["belt"], f["over"]
    d = h.in_game(d + m[:3] + look[:3]); r = h.turn(look[3:]) @ h.euler(*m[3:]) @ r                    # what walking adds, and looking it over
    mix3 = lambda a, b, t: np.array(a) * (1 - t) + np.array(b) * t                                    # PdaPoses: which way the elbows point
    hint = mix3(mix3((-.7, -1, .3), U.get("low_elbow", (-.8, -2.4, -1.7)), belt), (-1.05, -.8, .1), over); right_hint = U.get("right_elbow", (-.8, -1, -.3))
    arms.reset(); arms.hold(1, d, r, f["grip"], left(lh, lp), f["weight"], hint)
    if f["hand"] > 0:                                                                                 # HandJoin.cs
        way = f["hand"]; ease = lambda t: smooth(min(1, max(0, t))); off = 1 - ease((way - .50) / .50); thumb = right(rl, rp, rx, ry); at, lies = h.wrist_from_device(-1), h.hand_in_device(-1)
        if f.get("wipe"):                                                                             # WipeMotion.cs
            x, y, z, flat, grip, lean = f["wipe"]; q = h.wiping(lies, flat, lean)
            arms.touch(-1, d, r, (x, y, z), q, grip, mix(thumb, (np.array([.5809, .3853, -.047, .7155]), 0., 0.), flat), ease(way / .40), mix3(mix3(right_hint, TURN_ELBOW, flat), mix3(TURN_ELBOW, WIPE_ELBOW, flat), flat))
        else: arms.touch(-1, d, r, at + np.array(U.get("join", (.105, -.030, .004))) * off, lies, ease((way - .58) / .42) * f.get("rgrip", 1), thumb, ease(way / .40), right_hint)
    K["beads"].append(np.array(f.get("beads", []), float).reshape(-1, 6))
    v, n = arms.skin()
    if one or f["hand"] <= 0: v[arms.v[:, 0] * 0 + (arms.w * np.array([("HumanR" in x) for x in arms.names])[arms.b]).sum(1) > .5] += (0, -5, 0)  # an empty right hand is out of view
    K["v"].append(v); K["n"].append(n); K["d"].append(d if f["seen"] else d + (0, -5, 0)); K["r"].append(r)
    K["screen"].append(os.path.abspath(os.path.join(folder, f"f_{i:03d}.png")))
    def part(z, rot=np.eye(3)): m = np.eye(4); m[:3, :3] = rot; m[2, 3] = z; return m
    side = min(1, math.hypot(rx, ry)); lean = max(rd, rp * .35) * U.get("tilt", 4.5); R = h.euler(ry * lean, -rx * lean, 0)
    K["part_Power"].append(part(.0014 * ld)); down = (.0008 + (.0003 - .0008) * side) * rd                  # DeviceBody.Move
    if keys:
        K["part_Pad"].append(np.eye(4)); K["part_Ok"].append(part(.0009 * rd * (1 - side)))
        for k, by in zip(keys, (ry, -ry, -rx, rx)): K["part_" + k].append(part(.0009 * rd * min(1, max(0, by))))
    else: K["part_Pad"].append(part(down if name == "Console" else .0003 * rd * side, R)); K["part_Ok"].append(part(down, R))
    K["glow_LedRed"].append((3., .15, .08) if f["red"] else (.05, .008, .006)); K["glow_LedGreen"].append((.25, 2.2, .35) if f["green"] else (.008, .04, .01))
np.savez(out, uv=arms.uv, t=arms.tris, m=arms.mat, **{k: np.array(v) if k != "beads" else np.array(v + [None], object)[:-1] for k, v in K.items()})
print(len(ids), "frames")
