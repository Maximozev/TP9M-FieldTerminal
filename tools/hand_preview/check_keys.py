"""How deep the thumb and the rest of the hand get into the case on the way between any two buttons on their side, and pressing them. Run: python check_keys.py"""
import sys, os; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import itertools, json, numpy as np, hands as h, units, fit_grip as g, fit_keys as fk
from concurrent.futures import ProcessPoolExecutor
mix = lambda a, b, t: (h.slerp(np.array(a[0], float), np.array(b[0], float), t), a[1] + (b[1] - a[1]) * t, a[2] + (b[2] - a[2]) * t)
def run(a):
    name, side = a; K = units.ALL[name]["keys"]; P = json.load(open(os.path.join(units.HERE, "keys.json"))); hand = g.Hand(side, 1); w, R, c = units.grip(name, side); room = units.Room(name, skip=tuple(K)); T = fk.pda_thumbs() if name == "Pda" else units.ALL[name]["thumbs"]
    spots = {k: (P[f"{name}|{k}|Middle|True"], P[f"{name}|{k}|Middle|False"], v.get("slide", 0)) for k, v in K.items() if v["side"] == side}
    if side < 0: spots["Pad"] = (T["OverOk"], T["OnOk"], 0)
    rest = T[("LeftRest" if side > 0 else "RightRest") if name == "Pda" else ("RestL" if side > 0 else "RestR")]; thumb = (hand.bone >= 1) & (hand.bone <= 3)
    def deep(pose, slide): d = -room(hand(w + (0, slide, 0), R, c, pose)); return d[thumb].max() * 1000, d[~thumb].max() * 1000
    base = deep(rest, 0); out = [f"{name} {side}: at rest thumb {base[0]:.1f} hand {base[1]:.1f}"]
    for k, (over, on, s) in spots.items():
        up = np.array([deep(mix(rest, over, t), s * t) for t in np.linspace(0, 1, 9)]).max(0); down = np.array([deep(mix(over, on, t), s) for t in np.linspace(0, 1, 5)]).max(0); out.append(f"  {k:11} from rest {up.round(1)}  pressing {down.round(1)}")
    for a, b in itertools.combinations(spots, 2):
        d = np.array([deep(mix(spots[a][0], spots[b][0], t), spots[a][2] * (1 - t) + spots[b][2] * t) for t in np.linspace(0, 1, 11)]).max(0)
        if d[0] > 1.5: out.append(f"  {a} to {b}: {d.round(1)}")
    return "\n".join(out)
if __name__ == "__main__":
    with ProcessPoolExecutor(4) as ex: print("\n".join(ex.map(run, [("Pda", -1), ("Rugged", -1), ("Console", -1), ("Console", 1)])))
