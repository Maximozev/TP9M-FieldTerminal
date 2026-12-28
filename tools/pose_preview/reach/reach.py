"""Draws the hand that reaches for something (PdaController.ReachPlace and ArmPoser.Hold with away), and prints how far it goes into the case.
blender -b -P reach.py -- <Left_hand_actions.prefab> <output folder> <pinch.npz of battery_change.py> <L|R> <x,y,z from the eyes> <sheet.png>"""
import os, sys
P = os.path.join(os.path.dirname(os.path.abspath(__file__)), "../battery_change/battery_change.py")
s = open(P, encoding="utf8").read(); i = s.index("SMALL = search("); j = s.index("\nimport json, struct"); k = s.index("def moment(")
a = sys.argv[sys.argv.index("--") + 1:]
s = s[:i] + "_z = np.load(%r); SMALL = (0, _z['small'], 0); WIDE = (0, _z['wide'], 0); FLAT = (0, _z['flat'], 0)\n" % a[2] + s[j:k]
exec(compile(s.replace("os.path.abspath(__file__)", repr(P)), "base", "exec"))
side, goal, M = a[3], V([float(v) for v in a[4].split(",")]), 1 if a[3] == "L" else -1
Z = lambda d: Q((0, 0, 1), math.radians(d))
OPEN = (None, None, [[Z(v) for v in f] for f in ((6, 16, 11), (8, 18, 12), (9, 20, 13), (10, 22, 14))], [WI[3][0], Z(6), Z(6)])
def place_of():
    sd = -1 if side == "L" else 1; sh = V((.17 * sd, -.22, -.02)); way = goal - sh; t = way.normalized()
    w = sh + t * max(.34, min(.56, way.length - .12)); w = V((w.x, max(w.y, -.20), max(w.z, .24)))
    f = t.lerp(V((0, 0, 1)), .35).normalized(); up = V((.55 * sd, 1, 0)); up = (up - f * up.dot(f)).normalized()
    return to_world(w), CAM @ basis(-f, up, (-f).cross(up))
W_, H_ = 480, 300; paths = []
for n, (away, grasp) in enumerate(((.02, 0), (.1, 0), (.25, 0), (.4, 0), (.6, 0), (.8, 0), (1, 0), (1, 1))):
    for kk, nn in bone.items(): nn["rot"] = REST[kk].copy()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    skin, cloth, body, scr = mat("L", (.55, .38, .29)), mat("C", (.25, .27, .2)), look("T_PDA"), mat("S", (.1, .8, .45))
    dq = CAM @ euler(16, 0, 0); c = to_world(V((0, -.085, .265)) + V((.095 * away * M, -.095 * away, 0))); other = "R" if side == "L" else "L"
    put(other, c, dq, GR, V(E)); w = V((GR[1][0] * M, GR[1][1], GR[1][2])); wr = c + dq @ w; hq = dq @ (GR[0] if M == 1 else mirror2(GR[0])); gw, gq = place_of()
    around = math.sin(math.pi * math.sqrt(away)); h = V(E); h.x *= M; g = grasp * grasp * (3 - 2 * grasp)
    shape = [[sl(sl(x, y, g), z, 1 - away) for x, y, z in zip(p, q, r)] for p, q, r in zip(OPEN[2], SM[2], GR[2])]; th = [sl(sl(x, y, g), z, 1 - away) for x, y, z in zip(OPEN[3], SM[3], GR[3])]
    place(side, wr.lerp(gw, away) + dq @ V((-.055 * M, -.005, .030)) * around, sl(hq, gq, away), (None, None, shape, th), h)
    deep = (0, "")
    for S in "LR":
        capsule(wpos(B(S+"Upperarm")), wpos(B(S+"Forearm1")), .045, cloth); capsule(wpos(B(S+"Forearm1")), wpos(B(S+"Forearm3")), .037, cloth); capsule(wpos(B(S+"Forearm3")), wpos(B(S+"Palm")), .03, cloth)
        segs = [(wpos(B(S+"Palm")), wpos(B(f"{S}Digit{f}1")), .014, f+"0") for f in "2345"] + [(wpos(B(S+"Forearm3")), wpos(B(S+"Palm")), .03, "arm")]
        for f in "12345":
            segs += [(wpos(B(f"{S}Digit{f}{j}")), wpos(B(f"{S}Digit{f}{int(j)+1}")), .0085, f+j) for j in "12"]; t = B(f"{S}Digit{f}3"); segs.append((wpos(t), wpos(t) - wrot(t) @ V((.022, 0, 0)), .0075, f+"3"))
        for p, q, r, nm in segs:
            if nm != "arm": capsule(p, q, r, skin)
            for u in np.linspace(0, 1, 9):
                x = dq.inverted() @ (p + (q - p) * float(u) - c); d = float(box_distance(np.array(x)[None])[0]) - r
                if d < deep[0]: deep = (d, S + nm)
    [model(n_, c, dq, (0, 0, 0), 0, body) for n_ in (*CASE, "pda_cover")]; box(c + dq @ V((*GLASS, -LEN["d"]/2 - .0003)), dq, (*SCREEN, .001), scr); box(to_world(goal), CAM, (.02, .02, .02), scr)
    sc = bpy.context.scene; sc.render.engine = "BLENDER_WORKBENCH"; sh = sc.display.shading; sh.light = "STUDIO"; sh.color_type = "TEXTURE"; sh.show_shadows = sh.show_cavity = True
    sc.render.resolution_x, sc.render.resolution_y = W_, H_; sc.world = bpy.data.worlds.new("w"); sc.world.color = (.5, .55, .6)
    cam, loc, target, fov = EYE; cd = bpy.data.cameras.new(cam); cd.sensor_fit = "VERTICAL"; cd.angle = math.radians(fov); cd.clip_start = .02; co = bpy.data.objects.new(cam, cd); bpy.context.collection.objects.link(co); co.location = loc
    co.rotation_euler = (V(target) - V(loc)).to_track_quat("-Z", "Y").to_euler(); sc.camera = co; sc.render.filepath = os.path.join(out, f"r{n}.png"); bpy.ops.render.render(write_still=True); paths.append(sc.render.filepath)
    print("AT", side, away, grasp, f"{-deep[0]*1000:.1f} mm {deep[1]}")
px = []
for p in paths: i = bpy.data.images.load(p); v = np.empty(W_*H_*4, np.float32); i.pixels.foreach_get(v); px.append(v.reshape(H_, W_, 4))
b = np.vstack([np.hstack(px[4:]), np.hstack(px[:4])]); i = bpy.data.images.new("s", b.shape[1], b.shape[0]); i.pixels.foreach_set(b.ravel()); i.filepath_raw = os.path.join(out, a[5]); i.file_format = "PNG"; i.save()
