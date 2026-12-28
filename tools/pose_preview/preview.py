"""Offline preview of the arm poses. Same math as src/FieldTerminal/ArmPoser.cs, drawn as capsules.
Run: blender -b -P preview.py -- <Left_hand_actions.prefab> <output folder>
Points are kept in Unity axes (x right, y up, z forward) and only swapped to Blender's axes for drawing."""
import bpy, re, sys, math, os
from mathutils import Vector as V, Quaternion as Q, Matrix

prefab, out = sys.argv[sys.argv.index("--") + 1:][:2]

# ---- skeleton from the modding kit's prefab
text = open(prefab, encoding="utf-8").read()
docs = re.split(r"^--- !u!(\d+) &(-?\d+).*$", text, flags=re.M)
names, nodes = {}, {}
for i in range(1, len(docs), 3):
    kind, fid, body = docs[i:i + 3]
    if kind == "1": names[fid] = re.search(r"m_Name: (.*)", body).group(1).strip()
    if kind == "4":
        def vec(key):
            raw = re.search(key + r": \{(.*?)\}", body).group(1)
            return [float(x) for x in re.findall(r"[xyzw]: ([-+\d.eE]+)", raw)]
        x, y, z, w = vec("m_LocalRotation")
        nodes[fid] = dict(go=re.search(r"m_GameObject: \{fileID: (-?\d+)", body).group(1), rot=Q((w, x, y, z)),
                          pos=V(vec("m_LocalPosition")), father=re.search(r"m_Father: \{fileID: (-?\d+)", body).group(1))
bone = {names[n["go"]]: n for n in nodes.values()}
def parent(n): return nodes.get(n["father"])
def wrot(n): p = parent(n); return (wrot(p) @ n["rot"]).normalized() if p else n["rot"].normalized()
def wpos(n): p = parent(n); return wpos(p) + wrot(p) @ n["pos"] if p else n["pos"].copy()
def set_wrot(n, q): p = parent(n); n["rot"] = (wrot(p).inverted() @ q).normalized() if p else q
B = lambda s: bone["Base Human" + s]


# ---- real camera axes: right = root x, up = root z, forward = root -y... found from where the arms are.
cam = bone["Camera_animated"]
CP, CQ = wpos(cam), wrot(cam)
RIGHT, UP, FWD = CQ @ V((1, 0, 0)), CQ @ V((0, 0, 1)), CQ @ V((0, -1, 0))
def to_world(p): return CP + RIGHT * p[0] + UP * p[1] + FWD * p[2]
def to_view(p): d = p - CP; return V((d.dot(RIGHT), d.dot(UP), d.dot(FWD)))
def basis(x, y, z): return Matrix((x, y, z)).transposed().to_quaternion()
CAM = basis(RIGHT, UP, FWD)
def euler(pitch, yaw, roll):  # Unity order: z, x, y
    r = math.radians
    return Q((0, 1, 0), r(yaw)) @ Q((1, 0, 0), r(pitch)) @ Q((0, 0, 1), r(roll))

LEN = dict(w=0.235, h=0.146, d=0.022)
SCREEN = (0.168, 0.1108); GLASS = (-0.0045, 0.0012)
GRIP_X, GRIP_Y = .09, .02            # palm centre: towards the edge and below the middle (set by the solver)
PALM_GAP, PALM_LEN = 0.034, 0.075      # wrist bone to device back, wrist to palm centre

def solve(side, wrist, palm_q, hint):
    up, fo, f2, f3, pa = (B(side + n) for n in ("Upperarm", "Forearm1", "Forearm2", "Forearm3", "Palm"))
    S, E, H = wpos(up), wpos(fo), wpos(pa)
    a, b = (E - S).length, (H - E).length
    t = wrist - S; reach = max(abs(a - b) + .001, min(a + b - .001, t.length)); d = t.normalized()
    bend = (hint - d * hint.dot(d)).normalized()
    along = (a*a - b*b + reach*reach) / (2 * reach); sidew = math.sqrt(max(0, a*a - along*along))
    elbow = S + d * along + bend * sidew
    set_wrot(up, (E - S).rotation_difference(elbow - S) @ wrot(up))
    set_wrot(fo, (wpos(pa) - wpos(fo)).rotation_difference(S + d * reach - wpos(fo)) @ wrot(fo))
    # share the wrist twist with the two forearm twist bones
    f2["rot"], f3["rot"] = Q(), Q()
    rest = Q((0.695, -0.718, -0.013, -0.038)).normalized() if side == "L" else Q((0.695, 0.718, 0.013, -0.038)).normalized()
    delta = (wrot(f3).inverted() @ palm_q) @ rest.inverted()
    if delta.w < 0: delta.negate()
    twist = 2 * math.atan2(delta.x, delta.w)
    f2["rot"] = Q((1, 0, 0), twist / 2); f3["rot"] = Q((1, 0, 0), twist / 2)
    set_wrot(pa, palm_q)
    bend_angle = math.degrees((-(palm_q @ V((1,0,0)))).angle(-(wrot(f3) @ V((1,0,0)))))
    print(f"  {side}: reach {t.length:.3f} of {a+b:.3f}, forearm twist {math.degrees(twist):.0f}, wrist bend {bend_angle:.0f}")

def mirror(q): return Q((q.w, -q.x, -q.y, q.z))
def grab(side, c, q, hint):
    m = 1 if side == "L" else -1
    r, u, f = q @ V((m,0,0)), q @ V((0,1,0)), q @ V((0,0,1)); a = math.radians(HAND_ANGLE); d = u * math.cos(a) + r * math.sin(a)
    wrist = c - r * GRIP_X - u * GRIP_Y + f * (LEN["d"]/2 + PALM_GAP) - d * PALM_LEN
    X, Y = -d, f; h = V(hint); h.x *= m
    solve(side, wrist, basis(X, Y, X.cross(Y)), CAM @ h.normalized())
    for finger in "2345":
        for j, ang in zip("123", GRIP[finger]): B(f"{side}Digit{finger}{j}")["rot"] = Q((0, 0, 1), math.radians(ang))
    for j, qz in zip("123", GRIP["1"] if m == 1 or THUMB_R is None else THUMB_R): B(f"{side}Digit1{j}")["rot"] = qz if m == 1 else mirror(qz)
def hold(device, rot, both, hint):
    c, q = to_world(device), CAM @ euler(*rot)
    grab("L", c, q, hint)
    if both: grab("R", c, q, hint)
    return c, q

# ---- drawing
def bl(p): v = to_view(p); return V((v.x, v.z, v.y))
def mat(name, col):
    m = bpy.data.materials.new(name); m.diffuse_color = (*col, 1); return m
def capsule(a, b, r, m):
    a, b = bl(a), bl(b); d = b - a
    bpy.ops.mesh.primitive_cylinder_add(radius=r, depth=max(d.length, .001), location=(a + b) / 2, rotation=d.to_track_quat("Z", "Y").to_euler())
    bpy.context.object.data.materials.append(m)
    for p in (a, b):
        bpy.ops.mesh.primitive_uv_sphere_add(radius=r, location=p, segments=12, ring_count=8); bpy.context.object.data.materials.append(m)
def box(c, q, size, m):
    pts = [bl(c + q @ V((x*size[0]/2, y*size[1]/2, z*size[2]/2))) for x in (-1,1) for y in (-1,1) for z in (-1,1)]
    me = bpy.data.meshes.new("b"); me.from_pydata(pts, [], [(0,1,3,2),(4,6,7,5),(0,4,5,1),(2,3,7,6),(0,2,6,4),(1,5,7,3)])
    o = bpy.data.objects.new("b", me); bpy.context.collection.objects.link(o); me.materials.append(m)

REST = {k: n["rot"].copy() for k, n in bone.items()}
def scene(name, right_wrist, right_rot, hold_args, gun, cams):
    for k, n in bone.items(): n["rot"] = REST[k].copy()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    skinL, skinR, cloth, dev, scr, steel = (mat(n, c) for n, c in dict(L=(.75,.5,.38), R=(.6,.42,.33), C=(.25,.27,.2), D=(.3,.32,.22), S=(.1,.8,.45), G=(.12,.12,.13)).items())
    print(name)
    q = CAM @ euler(*right_rot); X, Y = -(q @ V((0,0,1))), -(q @ V((1,0,0)))
    solve("R", to_world(right_wrist), basis(X, Y, X.cross(Y)), CAM @ V((.7, -1, 0)).normalized())
    c, dq = hold(*hold_args)
    for s, m in (("L", skinL), ("R", skinR)):
        capsule(wpos(B(s+"Upperarm")), wpos(B(s+"Forearm1")), .045, cloth)
        capsule(wpos(B(s+"Forearm1")), wpos(B(s+"Forearm3")), .037, cloth); capsule(wpos(B(s+"Forearm3")), wpos(B(s+"Palm")), .03, cloth)
        for f in "2345":
            capsule(wpos(B(s+"Palm")), wpos(B(f"{s}Digit{f}1")), .014, m)
        for f in "12345":
            for j in "12": capsule(wpos(B(f"{s}Digit{f}{j}")), wpos(B(f"{s}Digit{f}{int(j)+1}")), .0085, m)
            tip = B(f"{s}Digit{f}3"); capsule(wpos(tip), wpos(tip) - wrot(tip) @ V((.022, 0, 0)), .0075, m)
    box(c, dq, (LEN["w"], LEN["h"], LEN["d"]), dev)
    box(c - dq @ V((0, 0, LEN["d"]/2 + .001)), dq, (*SCREEN, .001), scr)
    if gun:
        g = to_world(gun); box(g, CAM, (.028, .03, .18), steel); box(g + CAM @ V((0, -.06, -.05)), CAM @ euler(-15, 0, 0), (.026, .1, .04), steel)
    sc = bpy.context.scene; sc.render.engine = "BLENDER_WORKBENCH"; sc.display.shading.light = "STUDIO"; sc.display.shading.color_type = "MATERIAL"
    sc.display.shading.show_shadows = True; sc.display.shading.show_cavity = True
    sc.render.resolution_x, sc.render.resolution_y = 960, 600
    sc.world = bpy.data.worlds.new("w"); sc.world.color = (.5, .55, .6)
    for tag, loc, target, fov in cams:
        cd = bpy.data.cameras.new(tag); cd.sensor_fit = "VERTICAL"; cd.angle = math.radians(fov); cd.clip_start = .02
        co = bpy.data.objects.new(tag, cd); bpy.context.collection.objects.link(co); co.location = loc
        co.rotation_euler = (V(target) - V(loc)).to_track_quat("-Z", "Y").to_euler(); sc.camera = co
        sc.render.filepath = os.path.join(out, f"{name}_{tag}.png"); bpy.ops.render.render(write_still=True)

EYE = ("eye", (0, 0, 0), (0, 1, 0), 65)
SIDE = ("side", (.55, .12, .02), (.05, .25, -.09), 32)
Tz = lambda x, y, z: Q((0,1,0), math.radians(y)) @ Q((0,0,1), math.radians(z)) @ Q((1,0,0), math.radians(x))
# ---- grip: close every finger on the case without going into it
import numpy as np
HAND_ANGLE = 48
R_FINGER, R_THUMB = .0115, .0125        # gloved
def qmat(q): return np.array(q.to_matrix())
def rotz(a):
    c, s = np.cos(a), np.sin(a); o = np.zeros_like(a); i = np.ones_like(a)
    return np.stack([np.stack([c, -s, o], -1), np.stack([s, c, o], -1), np.stack([o, o, i], -1)], -2)
def box_distance(p):
    h = np.array([LEN["w"], LEN["h"], LEN["d"]]) / 2; q = np.abs(p) - h
    return np.linalg.norm(np.maximum(q, 0), axis=-1) + np.minimum(q.max(-1), 0)
def frame(gx, gy, gap, angle):
    """Hand axes and wrist, in the PDA's own space (x right, y up, z away from the player)."""
    a = math.radians(angle); d = np.array([math.sin(a), math.cos(a), 0]); f = np.array([0, 0, 1.])
    X, Y = -d, f; H = np.stack([X, Y, np.cross(X, Y)], 1)
    return H, np.array([-gx, -gy, LEN["d"]/2 + gap]) - d * PALM_LEN
def cost(pts, tip, r, bend):
    gap = box_distance(pts) - r
    onscreen = (np.abs(pts[..., 0]) < SCREEN[0]/2) & (np.abs(pts[..., 1]) < SCREEN[1]/2) & (pts[..., 2] < -LEN["d"]/2)
    return 60 * np.maximum(0, -gap - .001).max(0) + np.abs(gap[9:]).mean(0) + .05 * onscreen.mean(0) + bend, -gap.min(0)
REST_POS = {f: [tuple(B(f"LDigit{f}{j}")["pos"]) for j in "123"] for f in "12345"}
THUMB_REST = Q((0.778, 0.562, 0.274, 0.06)).normalized()
def solve_grip(gx, gy, gap, angle, say=False):
    H, wrist = frame(gx, gy, gap, angle); out, total = {}, 0
    g = np.radians(np.stack(np.meshgrid(np.arange(-14, 31, 2), np.arange(10, 47, 3), np.arange(8, 35, 3), indexing="ij"), -1).reshape(-1, 3))
    last = None
    for f in "2345":
        pts, tip = chain_fast(H, wrist, f, rotz(g[:, 0]), g[:, 1], g[:, 2])
        c, deep = cost(pts, tip, R_FINGER, .00006 * np.degrees(np.abs(g[:, 2] - .65 * g[:, 1])) + .00004 * np.degrees(np.abs(g[:, 0] - .25 * g[:, 1])))
        c = c + 3 * np.maximum(0, tip[:, 1] - LEN["h"]/2 + .010)                          # fingertips stay hidden behind the case
        if last is not None: c = c + .0004 * np.abs(np.degrees(g) - last).sum(1)          # neighbours bend alike
        i = int(c.argmin()); last = np.degrees(g[i]); out[f] = tuple(float(x) for x in np.degrees(g[i]).round()); total += c[i]
        if say: print(f"  finger {f}: {out[f]}, deepest {1000*deep[i]:.1f} mm into the case, tip {np.round(tip[i], 3)}")
    best = None
    curl = np.radians(np.stack(np.meshgrid(np.arange(0, 25, 6), np.arange(0, 31, 6), indexing="ij"), -1).reshape(-1, 2))
    for ax in range(-60, 61, 8):
        for ay in range(-60, 61, 8):
            q = Q((0, 1, 0), math.radians(ay)) @ Q((1, 0, 0), math.radians(ax)) @ THUMB_REST
            pts, tip = chain_fast(H, wrist, "1", np.broadcast_to(qmat(q), (len(curl), 3, 3)), curl[:, 0], curl[:, 1])
            c, deep = cost(pts, tip, R_THUMB, .00008 * (abs(ax) + abs(ay)))
            c = c + .8 * np.abs(tip[:, 0] + LEN["w"]/2 - .015) + .8 * np.abs(tip[:, 2] + LEN["d"]/2 + R_THUMB)   # thumb pad on the left bezel
            c = c + .5 * np.abs(pts[-1, :, 2] - pts[-7, :, 2]) + .0002 * np.degrees(curl).sum(1)     # lying flat, nearly straight
            i = int(c.argmin())
            if best is None or c[i] < best[0]: best = (c[i], q, curl[i], deep[i], tip[i], ax, ay)
    c, q, cu, deep, tip, ax, ay = best; total += c
    if say: print(f"  thumb: x {ax} y {ay} curl {np.degrees(cu).round()}, deepest {1000*deep:.1f} mm, tip {np.round(tip, 3)}, quaternion xyzw ({q.x:.4f}, {q.y:.4f}, {q.z:.4f}, {q.w:.4f})")
    out["1"] = (q, Q((0, 0, 1), float(cu[0])), Q((0, 0, 1), float(cu[1])))
    return total, out
def chain_fast(H, wrist, f, R0, a2, a3):
    P = [np.array(v) for v in REST_POS[f]]; p1 = wrist + H @ P[0]; R1 = H @ R0
    p2 = p1 + R1 @ P[1]; R2 = R1 @ rotz(a2); p3 = p2 + R2 @ P[2]; R3 = R2 @ rotz(a3); tip = p3 + R3 @ np.array([-.022, 0, 0])
    k = np.linspace(0, 1, 7)[:, None, None]
    return np.concatenate([p1 + (p2 - p1) * k, p2 + (p3 - p2) * k, p3 + (tip - p3) * k]), tip
_, GRIP_X, GRIP_Y, PALM_GAP, HAND_ANGLE = min((solve_grip(x, y, z, an)[0], x, y, z, an) for x in (.100, .108, .116) for y in (.030, .042) for z in (.030, .036) for an in (40, 48, 56))
print(f"palm x {GRIP_X} y {GRIP_Y} gap {PALM_GAP} angle {HAND_ANGLE}"); _, GRIP = solve_grip(GRIP_X, GRIP_Y, PALM_GAP, HAND_ANGLE, True)

# ---- thumb that presses the tab button on the bezel (right hand; solved on the left, mirrored)
def solve_thumb(name, target, base):
    H, wrist = frame(GRIP_X, GRIP_Y, PALM_GAP, HAND_ANGLE); best = None
    curl = np.radians(np.stack(np.meshgrid(np.arange(-6, 37, 6), np.arange(-6, 49, 6), indexing="ij"), -1).reshape(-1, 2))
    for ax in range(-70, 71, 7):
        for ay in range(-70, 71, 7):
            for az in (-20, -10, 0, 10, 20):
                q = base @ Q((0, 1, 0), math.radians(ay)) @ Q((1, 0, 0), math.radians(ax)) @ Q((0, 0, 1), math.radians(az))
                pts, tip = chain_fast(H, wrist, "1", np.broadcast_to(qmat(q), (len(curl), 3, 3)), curl[:, 0], curl[:, 1])
                deep = -(box_distance(pts) - R_THUMB).min(0)
                c = np.linalg.norm(tip - np.array(target), axis=1) + 5 * np.maximum(0, deep - .0008) + .00006 * (abs(ax) + abs(ay) + abs(az)) + .00005 * np.degrees(np.abs(curl)).sum(1)
                i = int(c.argmin())
                if best is None or c[i] < best[0]: best = (c[i], q, curl[i], deep[i], tip[i])
    _, q, cu, deep, tip = best
    print(f"thumb {name}: curl {np.degrees(cu).round()}, off by {1000*np.linalg.norm(tip-np.array(target)):.1f} mm, deepest {1000*deep:.1f} mm, tip {np.round(tip,3)}, xyzw ({q.x:.4f}, {q.y:.4f}, {q.z:.4f}, {q.w:.4f})")
    return (q, Q((0, 0, 1), float(cu[0])), Q((0, 0, 1), float(cu[1])))
SURFACE = -LEN["d"]/2 - R_THUMB
LIFT = solve_thumb("lift", (-.104, .026, SURFACE - .034), GRIP["1"][0]); PRESS = solve_thumb("press", (-.101, .014, SURFACE + .0005), GRIP["1"][0])
THUMB_R = None
BACK = ("back", (.05, 1.0, -.02), (0, .34, -.11), 32)
GUN = ((.16, -.17, .30), (0, 0, 0)); GP = (.14, -.11, .42); E = (-.8, -1, -.1)
scene("two", *GUN, ((0, -.085, .265), (16, 0, 0), True, E), None, (EYE, BACK))
THUMB_R = LIFT; scene("lift", *GUN, ((0, -.085, .265), (16, 0, 0), True, E), None, (EYE, SIDE))
THUMB_R = PRESS; scene("press", *GUN, ((0, -.085, .265), (16, 0, 0), True, E), None, (EYE, SIDE)); THUMB_R = None
scene("rise", *GUN, ((-.05, -.29, .27), (58, 7, 16), False, (-.9, -.7, -.3)), None, (EYE, SIDE))
scene("one", *GUN, ((-.085, -.140, .34), (18, -12, 6), False, E), GP, (EYE, SIDE))
scene("ads", (.045, -.119, .274), (0, 0, 0), ((.180, -.145, .36), (16, 10, -14), False, (-.6, -1, .1)), (.0, -.045, .43), (EYE, SIDE))
