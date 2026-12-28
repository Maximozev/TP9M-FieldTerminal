"""Finds how the thumbs reach the keys beside the pad, for all devices, and writes src/FieldTerminal.Core/Units.Keys.cs. The keys are "keys" in units.json:
side (1 left, -1 right), place, how far the hand slides along the edge to get there, how high it stands, how far it goes in, and for a pad or a cross how far its sides are from its middle.
Run after fit_thumbs.py: python fit_keys.py [key ...], and then write_units.py. The poses go to keys.json; with names only those are found again."""
import sys, os; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import json, re, numpy as np, hands as h, units
from concurrent.futures import ProcessPoolExecutor
import fit_thumbs as ft
WAYS = dict(Middle=(0, 0), Up=(0, 1), Down=(0, -1), Left=(-1, 0), Right=(1, 0)); F = -.011
def pda_thumbs():
    text = open(os.path.join(units.HERE, "..", "..", "src", "FieldTerminal.Core", "Units.cs"), encoding="utf-8-sig").read(); at = text[text.index("PdaUnit.FieldPda, Name"):text.index("PdaUnit.RuggedTablet, Name")]
    return {n: ([float(q) for q in m.replace("f", "").split(",")], float(a), float(b)) for n, m, a, b in re.findall(r"(\w+): new\(new\(([^)]*)\), ([\d.]+)f, ([\d.]+)f\)", at)}
GRIP = units.grip
def run(a):
    name, key, way, up, start, seed = a; k = units.ALL[name]["keys"][key]; units.grip = lambda n, side: (lambda w, R, c: (w + (0, k.get("slide", 0), 0), R, c))(*GRIP(n, side)); ft.SOLID.setdefault((name, key), units.Room(name, skip=(k.get("part", key),))); ft.SOLID[name] = ft.SOLID[name, key]
    dx, dy = np.array(WAYS[way]) * k.get("step", 0); surface = F - k["high"] + (0 if up else k["in"])
    return key, way, up, ft.solve((name, ("Over" if up else "On") + key, (k["side"], k["at"][0] + dx, k["at"][1] + dy, surface, .006 if up else 0), start, seed, 1500))[1]
if __name__ == "__main__":
    found = {}
    with ProcessPoolExecutor(12) as ex:
        def go(jobs):
            for name, (key, way, up, d) in zip([j[0] for j in jobs], ex.map(run, jobs)):
                if (name, key, way, up) not in found or d[0] < found[name, key, way, up][0]: found[name, key, way, up] = d
        old = {n: (pda_thumbs() if n == "Pda" else {a: tuple(v) for a, v in u["thumbs"].items()}) for n, u in units.ALL.items()}; T = {}
        for n, o in old.items(): T[n, -1] = tuple((np.array(o[a][0]), *o[a][1:]) for a in ("OverOk", "RightRest" if n == "Pda" else "RestR")); T[n, 1] = tuple((np.array(o[a][0]), *o[a][1:]) for a in (("OnPower", "LeftRest") if n == "Pda" else ("PowerL", "RestL")))
        keys = [(n, k, v) for n, u in units.ALL.items() for k, v in u.get("keys", {}).items() if not sys.argv[1:] or k in sys.argv[1:]]
        go([(n, k, "Middle", True, (*T[n, v["side"]], (h.PRESS[0], 5., 10.)), s) for n, k, v in keys for s in range(3)])
        go([(n, k, "Middle", False, (found[n, k, "Middle", True][1],), s) for n, k, v in keys for s in range(2)])
        go([(n, k, w, up, (found[n, k, "Middle", up][1],), s) for n, k, v in keys if v.get("step") for w in ("Up", "Down", "Left", "Right") for up in (True, False) for s in range(2)])
    for (n, k, w, up), d in sorted(found.items(), key=str): print(f"{n:7} {k:11} {w:6} {'over' if up else 'on  '} {d[0]:.4f} {d[2]}")
    path = os.path.join(units.HERE, "keys.json"); before = json.load(open(path)) if sys.argv[1:] and os.path.exists(path) else {}
    json.dump({**before, **{"|".join(map(str, q)): [[round(float(x), 4) for x in d[1][0]], round(float(d[1][1]), 1), round(float(d[1][2]), 1), float(d[0])] for q, d in found.items()}}, open(path, "w"), indent=0)
