"""Draws the thumbs on their rests and on each button, with the poses read out of ArmPoser.cs, and prints how far it goes into the case.
blender -b -P thumb.py -- <Left_hand_actions.prefab> <output folder> <pinch.npz of battery_change.py> <sheet.png>"""
import os, sys
P = os.path.join(os.path.dirname(os.path.abspath(__file__)), "../battery_change/battery_change.py")
s = open(P, encoding="utf8").read(); i = s.index("SMALL = search("); j = s.index("\nimport json, struct"); k = s.index("def moment(")
a = sys.argv[sys.argv.index("--") + 1:]
s = s[:i] + "_z = np.load(%r); SMALL = (0, _z['small'], 0); WIDE = (0, _z['wide'], 0); FLAT = (0, _z['flat'], 0)\n" % a[2] + s[j:k]
exec(compile(s.replace("os.path.abspath(__file__)", repr(P)), "base", "exec"))
text = open(os.path.join(os.path.dirname(P), "../../../src/FieldTerminal/ArmPoser.cs"), encoding="utf8").read()
def pose(name):
    m = re.search(r"\b" + name + r" = new\(new Quaternion\(([^)]*)\)\.normalized, ([^)]*)\)", text); x, y, z, w = (float(v.strip(" f")) for v in m[1].split(",")); c = [float(v.strip(" f")) for v in m[2].split(",")]
    return [Q((w, x, y, z)).normalized(), Q((0, 0, 1), math.radians(c[0])), Q((0, 0, 1), math.radians(c[1]))]
W_, H_ = 480, 300; paths = []
for n, name in enumerate(("RightRest", "OnOk", "OnUp", "OnDown", "OnLeft", "OnRight", "LeftRest", "OnPower")):
    for kk, nn in bone.items(): nn["rot"] = REST[kk].copy()
    bpy.ops.wm.read_factory_settings(use_empty=True); skin, body, scr = mat("L", (.55, .38, .29)), look("T_PDA"), mat("S", (.1, .8, .45))
    dq = CAM @ euler(16, 0, 0); c = to_world(V((0, -.085, .265))); deep = (0, "")
    S = "L" if name in ("LeftRest", "OverPower", "OnPower") else "R"; M = -1 if S == "L" else 1
    put(S, c, dq, (GR[0], GR[1], GR[2], pose(name)), V((-E[0]*M, E[1], E[2])))
    for f in "2345": capsule(wpos(B(S + "Palm")), wpos(B(f"{S}Digit{f}1")), .014, skin)
    t = B(S + "Digit13"); segs = [(wpos(B(S + "Digit11")), wpos(B(S + "Digit12"))), (wpos(B(S + "Digit12")), wpos(t)), (wpos(t), wpos(t) - wrot(t) @ V((.022, 0, 0)))]
    for p, q in segs:
        capsule(p, q, .0085, skin)
        for u in np.linspace(0, 1, 9): d = float(box_distance(np.array(dq.inverted() @ (p + (q - p) * float(u) - c))[None])[0]) - R_THUMB; deep = min(deep, (d, "thumb"))
    print("AT", name, f"{-deep[0]*1000:.1f} mm, tip", np.round(np.array(dq.inverted() @ (segs[2][1] - c)), 4))
    [model(n_, c, dq, (0, 0, 0), 0, body) for n_ in (*CASE, "pda_cover")]; box(c + dq @ V((*GLASS, -LEN["d"]/2 - .0003)), dq, (*SCREEN, .001), scr)
    sc = bpy.context.scene; sc.render.engine = "BLENDER_WORKBENCH"; sh = sc.display.shading; sh.light = "STUDIO"; sh.color_type = "TEXTURE"; sh.show_shadows = sh.show_cavity = True
    sc.render.resolution_x, sc.render.resolution_y = W_, H_; sc.world = bpy.data.worlds.new("w"); sc.world.color = (.5, .55, .6)
    cam, loc, target, fov = ("keys", (.10*M, .06, .02), (.095*M, .27, -.08), 34); cd = bpy.data.cameras.new(cam); cd.sensor_fit = "VERTICAL"; cd.angle = math.radians(fov); cd.clip_start = .02; co = bpy.data.objects.new(cam, cd); bpy.context.collection.objects.link(co); co.location = loc
    co.rotation_euler = (V(target) - V(loc)).to_track_quat("-Z", "Y").to_euler(); sc.camera = co; sc.render.filepath = os.path.join(out, f"r{n}.png"); bpy.ops.render.render(write_still=True); paths.append(sc.render.filepath)
px = []
for p in paths: i = bpy.data.images.load(p); v = np.empty(W_*H_*4, np.float32); i.pixels.foreach_get(v); px.append(v.reshape(H_, W_, 4))
b = np.vstack([np.hstack(px[4:]), np.hstack(px[:4])]); i = bpy.data.images.new("s", b.shape[1], b.shape[0]); i.pixels.foreach_set(b.ravel()); i.filepath_raw = os.path.join(out, a[3]); i.file_format = "PNG"; i.save()
