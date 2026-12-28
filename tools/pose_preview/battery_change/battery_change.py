"""Draws a battery change with the real model and the mod's own movement, and prints how far a hand goes into the case and into a battery.
dotnet run --project states -- states.json
blender -b -P battery_change.py -- <Left_hand_actions.prefab> <output folder> states.json green|aa|pack|look <seconds, comma separated> 480x300 <columns> <sheet.png>"""
import bpy, re, sys, math, os
from mathutils import Vector as V, Quaternion as Q, Matrix

prefab, out = map(os.path.abspath, sys.argv[sys.argv.index("--") + 1:][:2])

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
SCREEN = (0.168, 0.1108); GLASS = (-0.0045, 0.0012); CASE = ("pda_body", "pda_power", "pda_pad", "pda_ok", "pda_ledred", "pda_ledgreen")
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


# ---- the working hand: solved as a left hand in a mirrored picture, as the mod does it
rng = np.random.default_rng(4)
R_F, R_T = R_FINGER, R_THUMB
PITCH = math.radians(16); DEV = np.array([0, -.065, .30])                       # where the PDA is held for the change
BASE = np.array([[1,0,0],[0,math.cos(PITCH),-math.sin(PITCH)],[0,math.sin(PITCH),math.cos(PITCH)]])  # view <- device, Unity pitch
SHOULDER = np.array(to_view(wpos(B("LUpperarm")))); ARM = ((wpos(B("LForearm1"))-wpos(B("LUpperarm"))).length, (wpos(B("LPalm"))-wpos(B("LForearm1"))).length)
print("shoulder", SHOULDER.round(3), "arm", ARM)
def rot3(v):                                                                  # rows of rotation vectors -> matrices
    a = np.linalg.norm(v, axis=1)[:, None, None] + 1e-9; k = v / a[:, :, 0]; K = np.zeros((len(v), 3, 3))
    K[:, 0, 1], K[:, 0, 2], K[:, 1, 0], K[:, 1, 2], K[:, 2, 0], K[:, 2, 1] = -k[:, 2], k[:, 1], k[:, 2], -k[:, 0], -k[:, 1], k[:, 0]
    return np.eye(3) + np.sin(a) * K + (1 - np.cos(a)) * K @ K
TH0 = np.array(THUMB_REST.to_matrix())
def chain(H, wrist, f, R0, a2, a3):
    P = [np.array(v) for v in REST_POS[f]]; m = lambda R, p: np.einsum("nij,j->ni", R, p)
    p1 = wrist + m(H, P[0]); R1 = H @ R0; p2 = p1 + m(R1, P[1]); R2 = R1 @ rotz(a2); p3 = p2 + m(R2, P[2]); R3 = R2 @ rotz(a3); tip = p3 + m(R3, np.array([-.022, 0, 0]))
    return p1, p2, p3, tip
D0 = np.array([.62, .25, .74]); D0 /= np.linalg.norm(D0); Y0 = np.array([.25, 1, -.25]); Y0 -= D0 * Y0.dot(D0); Y0 /= np.linalg.norm(Y0)
H0 = np.stack([-D0, Y0, np.cross(-D0, Y0)], 1)
# x: rotation vector 3, wrist 3, four fingers x (root, second), thumb rotation 3, thumb curls 2
N = 3 + 3 + 8 + 3 + 2
def unpack(x):
    H = rot3(x[:, :3]) @ H0; w = x[:, 3:6]; ch = {}
    for i, f in enumerate("2345"): ch[f] = chain(H, w, f, rotz(x[:, 6+2*i]), x[:, 7+2*i], x[:, 7+2*i] * .65)
    ch["1"] = chain(H, w, "1", TH0 @ rot3(x[:, 14:17]), x[:, 17], x[:, 18]); return H, w, ch
def box_out(p, h): q = np.abs(p) - h; return np.linalg.norm(np.maximum(q, 0), axis=-1) + np.minimum(q.max(-1), 0)
def score(x, gap, depth):
    """Middle of the pinch is 0. depth: how far the finger pads reach past the front of the case (which is at z = -.008)."""
    H, w, ch = unpack(x); c = 0; front = -.008
    want = {"2": (.0, gap/2 + R_F*.80, front - R_F*.35 + depth), "1": (.0, -gap/2 - R_T*.80, front - R_T*.35 + depth)}
    for f, t in want.items(): c = c + 60 * np.linalg.norm(ch[f][3] - np.array(t), axis=1)
    c = c + 6 * np.linalg.norm(ch["3"][3] - np.array([-.004, gap/2 + R_F*.8 + .019, front - .014]), axis=1)
    for f in "2345": c = c + 12 * np.maximum(0, np.stack(ch[f])[..., 0] - .010).max(0)      # what it holds stays in view
    for f in "12345":                                                                  # nothing goes into the case
        p = ch[f]; pts = np.stack([p[0], (p[0]+p[1])/2, p[1], (p[1]+p[2])/2, p[2], (p[2]+p[3])/2, p[3]])
        lim = (-.004 if f in "123" else .0); c = c + 60 * np.maximum(0, pts[..., 2] + (R_T if f == "1" else R_F) - (front + (.012 if f in "123" else 0))).max(0)
        if f in "45": c = c + 25 * np.maximum(0, gap/2 + R_F*.8 - pts[-3:, :, 1]).max(0)
    # neighbours stay apart and bend alike
    for a, b in ("23", "34", "45"): c = c + 25 * np.maximum(0, .019 - np.linalg.norm(ch[a][3] - ch[b][3], axis=1)) + 25 * np.maximum(0, .017 - np.linalg.norm(ch[a][2] - ch[b][2], axis=1))
    a = x[:, 6:14]; c = c + .10 * (np.maximum(0, -a - .15) + np.maximum(0, a - 1.25)).sum(1) * 10 + .06 * np.abs(np.diff(a[:, ::2], axis=1)).sum(1) + .06 * np.abs(np.diff(a[:, 1::2], axis=1)).sum(1) + .02 * np.abs(a - .45).sum(1)
    c = c + .12 * np.linalg.norm(x[:, 14:17], axis=1) + .3 * np.maximum(0, np.linalg.norm(x[:, 14:17], axis=1) - 1.0) + .08 * np.abs(x[:, 17:19] - .25).sum(1) + 3 * np.maximum(0, -x[:, 17:19] - .05).sum(1) + 3 * np.maximum(0, x[:, 17:19] - 1.0).sum(1)
    # the forearm: comes from the elbow, and the wrist does not bend much
    slot = DEV + BASE @ np.array([0, .030, -.003]); W = slot + np.einsum("ij,nj->ni", BASE, w); t = W - SHOULDER; L = np.linalg.norm(t, axis=1)
    c = c + 30 * np.maximum(0, L - sum(ARM) * .97)
    dd = t / L[:, None]; hint = np.array([-.8, -1, -.1]); bend = hint - dd * (dd @ hint)[:, None]; bend /= np.linalg.norm(bend, axis=1)[:, None]
    along = (ARM[0]**2 - ARM[1]**2 + L**2) / (2*L); el = SHOULDER + dd * along[:, None] + bend * np.sqrt(np.maximum(0, ARM[0]**2 - along**2))[:, None]
    fore = W - el; fore /= np.linalg.norm(fore, axis=1)[:, None]; fing = np.einsum("ij,nj->ni", BASE, -H[:, :, 0]); ang = np.arccos(np.clip((fore * fing).sum(1), -1, 1))
    c = c + 1.2 * np.maximum(0, ang - .45) + .25 * ang
    return c, np.degrees(ang)
def search(gap, depth, start=None, rounds=320, pop=900):
    best = None
    for seed in range(1 if start is not None else 5):
        m = np.zeros(N) if start is None else start.copy(); s = np.r_[[.5]*3, [.05]*3, [.35]*8, [.4]*3, [.25]*2] * (1 if start is None else .3)
        if start is None: m[3:6] = -D0 * .15; m[6:14] = .4; m[17:19] = .25; m += rng.normal(size=N) * s * .5
        for k in range(rounds):
            x = m + rng.normal(size=(pop, N)) * s; x[0] = m; c, _ = score(x, gap, depth); o = np.argsort(c)[:60]; m = x[o].mean(0) * .7 + x[o[0]] * .3; s = s * .65 + (x[o].std(0) + 1e-5) * .35
        c, ang = score(m[None], gap, depth)
        if best is None or c[0] < best[0]: best = (c[0], m, ang[0])
    return best
def tell(name, gap, res):
    c, m, ang = res; H, w, ch = unpack(m[None]); q = Matrix(H[0].tolist()).to_quaternion(); th = Matrix((TH0 @ rot3(m[None, 14:17]))[0].tolist()).to_quaternion()
    print(f"PINCH {name} cost {c:.2f} wrist bend {ang:.0f}\n  wrist ({w[0][0]:.4f}, {w[0][1]:.4f}, {w[0][2]:.4f}) hand xyzw ({q.x:.4f}, {q.y:.4f}, {q.z:.4f}, {q.w:.4f})\n  fingers", [[round(math.degrees(v), 1) for v in (m[6+2*i], m[7+2*i], m[7+2*i]*.65)] for i in range(4)],
          f"\n  thumb xyzw ({th.x:.4f}, {th.y:.4f}, {th.z:.4f}, {th.w:.4f}) curls {np.degrees(m[17:19]).round(1)}", "\n  tips", {f: ch[f][3][0].round(3).tolist() for f in "1234"})
import time as _t; t0 = _t.time()
SMALL = search(.015, -.0005); WIDE = search(.031, -.0035, SMALL[1]); FLAT = search(.020, -.0035, SMALL[1]); print("took", round(_t.time() - t0, 1))
tell("small", .015, SMALL); tell("wide", .031, WIDE); tell("flat", .020, FLAT)
np.savez(os.path.join(out, "pinch.npz"), small=SMALL[1], wide=WIDE[1], flat=FLAT[1])


import json, struct
TH_END = Q((0.4477, 0.8570, 0.1923, 0.1676)).normalized(); F_END = ((-8, 39, 28), (-8, 54, 28), (-8, 49, 28), (-8, 44, 28))
def quat(M): return Matrix(np.array(M).tolist()).to_quaternion()
def goal_grip():
    H, w = frame(GRIP_X, GRIP_Y, PALM_GAP, HAND_ANGLE); return quat(H), w, [[Q((0,0,1), math.radians(a)) for a in GRIP[f]] for f in "2345"], list(GRIP["1"])
def goal_slid(t):                                                                  # ArmPoser.Grip
    H, w = frame(GRIP_X + .055*t, GRIP_Y - .05*t, PALM_GAP + .006*t, HAND_ANGLE + (80 - HAND_ANGLE)*t); g = GR[3]
    return quat(H), w, [[sl(a, Q((0,0,1), math.radians(e)), t) for a, e in zip(f, end)] for f, end in zip(GR[2], F_END)], [sl(g[0], TH_END, t), sl(g[1], Q(), t), sl(g[2], Q(), t)]
def goal_pinch(m):
    H, w, _ = unpack(m[None]); return quat(H[0]), w[0], [[Q((0,0,1), a) for a in (m[6+2*i], m[7+2*i], m[7+2*i]*.65)] for i in range(4)], [quat((TH0 @ rot3(m[None, 14:17]))[0]), Q((0,0,1), m[17]), Q((0,0,1), m[18])]
def sl(a, b, t):
    b = b.copy()
    if a.dot(b) < 0: b.negate()
    if t > 1: ang = a.rotation_difference(b); return (Q(ang.axis, ang.angle * t) @ a) if ang.angle > 1e-6 else a
    return a.slerp(b, t)
def mix(a, b, t): return sl(a[0], b[0], t), a[1] + (b[1]-a[1])*t, [[sl(x, y, t) for x, y in zip(p, q)] for p, q in zip(a[2], b[2])], [sl(x, y, t) for x, y in zip(a[3], b[3])]
GR, SM, WI, FL = goal_grip(), goal_pinch(SMALL[1]), goal_pinch(WIDE[1]), goal_pinch(FLAT[1])
def put(side, c, q, g, hint):
    M = 1 if side == "L" else -1; w = V((g[1][0]*M, g[1][1], g[1][2])); hq = g[0] if M == 1 else mirror2(g[0]); h = V(hint); h.x *= M
    place(side, c + q @ w, q @ hq, g, h)
def place(side, wrist, hand, g, h):
    M = 1 if side == "L" else -1
    solve(side, wrist, hand, CAM @ V(h).normalized())
    for i, f in enumerate("2345"):
        for j, r in zip("123", g[2][i]): B(f"{side}Digit{f}{j}")["rot"] = r
    for j, r in zip("123", g[3]): B(f"{side}Digit1{j}")["rot"] = r if M == 1 else mirror(r)
def mirror2(q):   # the hand seen in a mirror, with its own z turned around
    M = np.diag([-1., 1, 1]) @ np.array(q.to_matrix()); M[:, 2] *= -1; return quat(M)
raw = {}
BUILD = os.path.join(os.path.dirname(os.path.abspath(__file__)), "../../../assets/model/build/")
for n in (*CASE, "pda_cover", "pda_battery_aa", "pda_battery_green", "pda_battery_pack"):
    b = open(BUILD + n + ".mesh", "rb").read(); nv, ni = struct.unpack_from("<ii", b); raw[n] = (np.frombuffer(b, "<f4", nv*8, 8).reshape(nv, 8)[:, [0,1,2,6,7]], np.frombuffer(b, "<u2", ni, 8+nv*32).reshape(-1, 3))
C2V = np.array(CAM.inverted().to_matrix())
def model(name, c, q, at, tilt, tex):
    v, f = raw[name]; R = np.array((q @ Q((0,0,1), math.radians(tilt))).to_matrix()); p = v[:, :3] @ R.T + np.array(c + q @ V(at)); p = (p - np.array(CP)); p = np.stack([p @ np.array(RIGHT), p @ np.array(FWD), p @ np.array(UP)], 1)
    me = bpy.data.meshes.new(name); me.from_pydata(p.tolist(), [], f.tolist()); uv = me.uv_layers.new(); uv.data.foreach_set("uv", v[f.ravel(), 3:].ravel()); me.materials.append(tex); me.shade_smooth()
    o = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(o)
def look(prefix):
    m = bpy.data.materials.new(prefix); m.use_nodes = True; t = m.node_tree; x = t.nodes.new("ShaderNodeTexImage"); x.image = bpy.data.images.load(BUILD + prefix + "_DiffuseSpec.png"); x.image.alpha_mode = "CHANNEL_PACKED"
    e = next(n for n in t.nodes if n.type == "BSDF_PRINCIPLED"); t.links.new(x.outputs[0], e.inputs["Base Color"]); e.inputs["Roughness"].default_value = .6; t.nodes.active = x; return m
def moment(tag, st, shape, cams, W, H_):
    slide, work, x, y, z, gap, flat, cover, push, far = st["m"]; lx, ly, lz, lp, lw, lr, over = st["look"]
    for k, n in bone.items(): n["rot"] = REST[k].copy()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    skin, cloth = mat("L", (.55,.38,.29)), mat("C", (.25,.27,.2)); body, cells, scr = look("T_PDA"), look("T_PDA_Battery"), mat("S", (.1,.8,.45))
    upr = CAM @ euler(16, 0, 0); v = V((lp, lw, lr)); dq = CAM @ (Q(v.normalized(), math.radians(v.length)) if v.length > 1e-6 else Q()) @ euler(16, 0, 0)
    c = to_world(V((0, -.085, .265)) + V((lx, ly, lz)) + V((0, 0, .004*push)))
    put("L", c, dq, goal_slid(slide), V(E).lerp(V((-1.05, -.8, .1)), over))
    space = sl(dq @ Q((1,0,0), math.pi), upr, far); turned = space @ Q((0,0,1), math.radians(-22)); pinch = mix(mix(SM, WI, gap), FL, flat)   # ArmPoser.Working
    turns = min(1, max(0, (work - .4) / .6)); turns = turns*turns*(3 - 2*turns)
    a = c + dq @ V((-GR[1][0], GR[1][1], GR[1][2])); b = c + dq @ V((0, -.030, .003)) + space @ V((x, y, z)) + turned @ V((-pinch[1][0], pinch[1][1], pinch[1][2]))
    place("R", a.lerp(b, (lambda t: t*t*(3 - 2*t))(max(0, (work - .2) / .8))) + dq @ V((.110, 0, .010)) * math.sin(math.pi * math.sqrt(work)), sl(dq @ mirror2(GR[0]), turned @ mirror2(pinch[0]), turns), mix(GR, pinch, turns), V((-E[0], E[1], E[2])))
    segs = []
    for s in "LR":
        capsule(wpos(B(s+"Upperarm")), wpos(B(s+"Forearm1")), .045, cloth); capsule(wpos(B(s+"Forearm1")), wpos(B(s+"Forearm3")), .037, cloth); capsule(wpos(B(s+"Forearm3")), wpos(B(s+"Palm")), .03, cloth)
        for f in "2345": a, b = wpos(B(s+"Palm")), wpos(B(f"{s}Digit{f}1")); capsule(a, b, .014, skin); segs.append((s, f+"0", a, b, .012))
        for f in "12345":
            for j in "12": a, b = wpos(B(f"{s}Digit{f}{j}")), wpos(B(f"{s}Digit{f}{int(j)+1}")); capsule(a, b, .0085, skin); segs.append((s, f+j, a, b, .0085))
            t = B(f"{s}Digit{f}3"); a = wpos(t); b = a - wrot(t) @ V((.022, 0, 0)); capsule(a, b, .0075, skin); segs.append((s, f+"3", a, b, .0075))
    deep = {}
    for s, n, a, b, r in segs:                      # how far into the case, the slot does not count
        for k in np.linspace(0, 1, 7):
            p = dq.inverted() @ (a + (b - a) * float(k) - c); h = np.array([abs(p.x) - .1175, abs(p.y) - .073, abs(p.z) - .011]); d = np.linalg.norm(np.maximum(h, 0)) + min(h.max(), 0) - r
            if cover > .5 and abs(p.x) < .056 and abs(p.y + .030) < .018 and p.z > 0: continue
            if d < deep.get(s, (0,))[0]: deep[s] = (d, n)
    [model(n_, c, dq, (0,0,0), 0, body) for n_ in CASE]; model("pda_cover", c, dq, (0, .038*cover, .0013*min(1, cover*6)), 0, body)
    box(c + dq @ V((*GLASS, -LEN["d"]/2 - .0003)), dq, (*SCREEN, .001), scr)
    X180 = Q((1,0,0), math.pi); touch = {}
    for seen, bx, by, bz, tilt, held in st["p"]:                                     # TabletModel.Show
        if not seen: continue
        turn = (X180.inverted() @ dq.inverted() @ space) if held else Q(); r = X180 @ turn @ X180.inverted() @ Q((0,1,0), math.radians(tilt))
        kind = {"green": "pda_battery_green", "aa": "pda_battery_aa", "pack": "pda_battery_pack"}[shape]
        # how far a finger goes into this battery, as a rod or as the box around the pack
        lo, hi = raw[kind][0][:, :3].min(0), raw[kind][0][:, :3].max(0); half, mid = (hi - lo) / 2, (hi + lo) / 2; at = c + dq @ (V((0, -.030, .003)) + X180 @ (turn @ V((bx, by, bz)))); back = (dq @ r).inverted()
        for s, n, a, b, thick in segs:
            for k in np.linspace(0, 1, 9):
                p = np.array(back @ (a + (b - a) * float(k) - at)) - mid
                if shape == "pack": e = np.abs(p) - half; d = np.linalg.norm(np.maximum(e, 0)) + min(e.max(), 0) - thick
                else: e = np.array([abs(p[0]) - half[0], math.hypot(p[1], p[2]) - half[1:].min()]); d = np.linalg.norm(np.maximum(e, 0)) + min(e.max(), 0) - thick
                if d < touch.get(s, (0,))[0]: touch[s] = (d, n)
        model(kind, c + dq @ (V((0, -.030, .003)) + X180 @ (turn @ V((bx, by, bz)))), dq @ r, (0,0,0), 0, cells)
    sc = bpy.context.scene; sc.render.engine = "BLENDER_WORKBENCH"; sh = sc.display.shading; sh.light = "STUDIO"; sh.color_type = "TEXTURE"; sh.show_shadows = True; sh.show_cavity = True
    sc.render.resolution_x, sc.render.resolution_y = W, H_; sc.world = bpy.data.worlds.new("w"); sc.world.color = (.5,.55,.6)
    for cam, loc, target, fov in cams:
        cd = bpy.data.cameras.new(cam); cd.sensor_fit = "VERTICAL"; cd.angle = math.radians(fov); cd.clip_start = .02; co = bpy.data.objects.new(cam, cd); bpy.context.collection.objects.link(co); co.location = loc
        co.rotation_euler = (V(target) - V(loc)).to_track_quat("-Z", "Y").to_euler(); sc.camera = co; sc.render.filepath = os.path.join(out, f"{tag}_{cam}.png"); bpy.ops.render.render(write_still=True)
    print("AT", tag, {s: f"{-d*1000:.1f} mm {n}" for s, (d, n) in deep.items()}, "BATTERY", {s: f"{-d*1000:.1f} mm {n}" for s, (d, n) in touch.items()})
CLOSE = ("close", (0, .02, .02), (0, .32, -.075), 34)
args = sys.argv[sys.argv.index("--") + 3:]; data = json.load(open(args[0])); shape = args[1]; times = [float(t) for t in args[2].split(",")]; W, H_ = (int(v) for v in args[3].split("x"))
import builtins; say = builtins.print
def print(*a, **k):
    if a and str(a[0]).startswith("  ") and "reach" in str(a[0]) and "finger" not in str(a[0]): return
    say(*a, **k)
paths = []
for t in times:
    fr = min(data[shape]["frames"], key=lambda f: abs(f["t"] - t)); moment(f"{shape}_{t:.2f}", fr, shape, [CLOSE if len(args) > 6 else EYE], W, H_); paths.append(os.path.join(out, f"{shape}_{t:.2f}_{'close' if len(args) > 6 else 'eye'}.png"))
cols = int(args[4]); px = []
for p in paths:
    i = bpy.data.images.load(p); a = np.empty(W*H_*4, np.float32); i.pixels.foreach_get(a); px.append(a.reshape(H_, W, 4))
while len(px) % cols: px.append(np.ones_like(px[0]))
b = np.vstack([np.hstack(px[r:r+cols]) for r in range(0, len(px), cols)][::-1]); i = bpy.data.images.new("s", b.shape[1], b.shape[0]); i.pixels.foreach_set(b.ravel()); i.filepath_raw = os.path.join(out, args[5]); i.file_format = "PNG"; i.save()
