"""Writes the hands of units.json into Units.Hands.cs and WipeWays.cs of src/FieldTerminal.Core. Run: python write_units.py"""
import os, units
T = [("LeftRest", "RestL"), ("LeftHover", "HoverL"), ("OnPower", "PowerL"), ("RightRest", "RestR")] + [(a + b,) * 2 for a in ("Over", "On") for b in ("Ok", "Up", "Down", "Left", "Right")]
f = lambda v, n: f"{v:.{n}f}".replace("-0." + "0"*n, "0." + "0"*n) + "f"; turn = lambda q: "new(" + ", ".join(f(x, 4) for x in q) + ")"
out = """namespace FieldTerminal.Core;

// Written by tools/hand_preview/write_units.py from units.json, which fit_grip.py and fit_thumbs.py fill. Do not change it by hand.
public sealed partial record DeviceUnit
{
"""
for n in ("Rugged", "Console"):
    u = units.ALL[n]; g, t = u["grip"], u["thumbs"]
    out += f"    private static Grip {n}Grip => new({', '.join(f(x, 4) for x in g['wrist'])}, {turn(g['hand'])},\n        [" + ", ".join("[" + ", ".join(f(x, 1) for x in c) + "]" for c in ([*r[:3]] for r in g["closed"])) + "], " + f(g["closed"][0][3] if len(g["closed"][0]) > 3 else 0, 1) + ");\n\n"
    w = u["wipe"]; out += f"    private static Turn {n}WipeTurn => {turn(w['turn'])};\n    private static (float, float, float) {n}WipeElbow => ({', '.join(f(x, 2) for x in w['elbow'])});\n\n"
    out += f"    private static Thumbs {n}Thumbs => new(\n" + ",\n".join(f"        {a}: new({turn(t[b][0])}, {f(t[b][1], 1)}, {f(t[b][2], 1)})" for a, b in T) + ");\n" + ("\n" if n == "Rugged" else "")
def write(file, text): open(os.path.join(units.HERE, "..", "..", "src", "FieldTerminal.Core", file), "w", encoding="utf-8", newline="\n").write(text + "}\n")
write("Units.Hands.cs", out)

out = """namespace FieldTerminal.Core;

/// <summary>The ways to wipe the other devices, see WipeMotion. Written by tools/hand_preview/write_units.py from units.json. Do not change it by hand.</summary>
internal static class WipeWays
{
"""
for n in ("Rugged", "Console"):
    out += ("\n" if n == "Console" else "") + f"    internal static readonly WipeMotion.Way[] {n} =\n    [\n"
    for style in ("Sweep", "Slant", "Light"):
        w = units.ALL[n]["wipe"]["ways"][style]; j = lambda v, d: ", ".join(f(x, d) for x in v)
        out += f"        // WipeStyle.{style}\n        new({j(w['lean'], 1)}, {f(w['trails'], 2)}, {f(w['weight'], 1)}, [{j(w['turns'], 2)}],\n        [\n" + "".join(f"            [{f(p[0], 2)}, {j(p[1:], 4)}],\n" for p in w["path"]) + "        ]),\n"
    out += "    ];\n"
write("WipeWays.cs", out)

import json
found = json.load(open(os.path.join(units.HERE, "keys.json"))); at = lambda v: f"new({turn(v[0])}, {f(v[1], 1)}, {f(v[2], 1)})"
out = """namespace FieldTerminal.Core;

// The keys beside the pad and how the thumbs reach them. Written by tools/hand_preview/write_units.py from units.json and keys.json (fit_keys.py). Do not change it by hand.
public sealed partial record DeviceUnit
{
"""
for n in ("Pda", "Rugged", "Console"):
    out += ("\n" if n != "Pda" else "") + f"    private static DeviceKey[] {n}Keys =>\n    [\n"
    for k, v in units.ALL[n]["keys"].items():
        p = [[at(found["|".join((n, k, w, up))]) for w in (("Middle", "Up", "Down", "Left", "Right") if v.get("step") else ("Middle",))] for up in ("True", "False")]
        out += f"        new(\"{k}\", {'true' if v['side'] > 0 else 'false'}, {f(v['at'][0], 4)}, {f(v['at'][1], 4)}, {f(v['in'], 4)}, {f(v.get('tilt', 0), 1)}, {f(v.get('slide', 0), 3)},\n            [" + ",\n                ".join(p[0]) + "],\n            [" + ",\n                ".join(p[1]) + "]),\n"
    out += "    ];\n"
write("Units.Keys.cs", out)
