"""The mod's arm math (src/FieldTerminal/ArmPoser.cs) on the game's real glove mesh, offline.

The mesh is not part of this repository. hands.npz and scene.json are exported from an installed game: vertices, triangles,
skin weights, bind poses, and the first-person arm rig. Point PDA_HANDS at the folder that holds both.

Spaces: Unity axes everywhere (x right, y up, z away from the player). "Device" space has its origin in the middle of
the case, "eye" space at the player's eyes. Rotations are 3x3 matrices."""
import json, math, os
import numpy as np

FOLDER = os.environ.get("PDA_HANDS", "H:/SPTMods/animimport/.work/scene")
DEPTH, PALM_SIDE, PALM_BELOW, PALM_GAP, WRIST_TO_PALM = .022, .116, .042, .030, .075      # as in ArmPoser.cs
FINGER_ANGLE = math.radians(56)
CLOSED = [(4, 10, 8), (8, 13, 8), (8, 13, 8), (8, 10, 8)]
OPEN = (6, 14, 10)

def q2m(q):
    x, y, z, w = np.asarray(q, float) / np.linalg.norm(q)
    return np.array([[1-2*(y*y+z*z), 2*(x*y-z*w), 2*(x*z+y*w)], [2*(x*y+z*w), 1-2*(x*x+z*z), 2*(y*z-x*w)], [2*(x*z-y*w), 2*(y*z+x*w), 1-2*(x*x+y*y)]])
def m2q(m):
    w = math.sqrt(max(0, 1 + m[0, 0] + m[1, 1] + m[2, 2])) / 2
    if w > 1e-4: return np.array([(m[2, 1]-m[1, 2])/(4*w), (m[0, 2]-m[2, 0])/(4*w), (m[1, 0]-m[0, 1])/(4*w), w])
    i = int(np.argmax(np.diag(m))); j, k = (i+1) % 3, (i+2) % 3; s = math.sqrt(1 + m[i, i] - m[j, j] - m[k, k]) * 2
    q = np.zeros(4); q[i] = s/4; q[j] = (m[j, i]+m[i, j])/s; q[k] = (m[k, i]+m[i, k])/s; q[3] = (m[k, j]-m[j, k])/s; return q
def slerp(a, b, t):
    a, b = np.asarray(a, float) / np.linalg.norm(a), np.asarray(b, float) / np.linalg.norm(b); d = a @ b
    if d < 0: b, d = -b, -d
    if d > .9995: q = a + (b - a) * t; return q / np.linalg.norm(q)
    o = math.acos(d); return (math.sin((1-t)*o) * a + math.sin(t*o) * b) / math.sin(o)
def axis(v, deg):
    v = np.asarray(v, float) / np.linalg.norm(v); s = math.sin(math.radians(deg)/2); return q2m([*(v*s), math.cos(math.radians(deg)/2)])
def euler(pitch, yaw, roll): return axis((0, 1, 0), yaw) @ axis((1, 0, 0), pitch) @ axis((0, 0, 1), roll)   # Unity's order
def turn(v):
    """One turn around v, as many degrees as it is long."""
    a = np.linalg.norm(v); return np.eye(3) if a < 1e-9 else axis(np.asarray(v, float) / a, a)
def turned(a, b, c, t):
    """PdaController.Turned"""
    a, b, c = (np.asarray(q, float) / np.linalg.norm(q) for q in (a, b, c)); b = b if a @ b >= 0 else -b; c = c if b @ c >= 0 else -c
    q = (1-t)**2 * a + 2*t*(1-t) * b + t*t * c; return q / np.linalg.norm(q)
WIPE_ROLL, WIPE_TURN = 19.8, (-46.9, 33.1, -5.1)
WIPE = None                                                       # the same for another device than the PDA: units.py
def wiping(hold, flat, lean):
    """PdaPoses.OnGlass and HalfTurned, joined as PdaController does"""
    a = math.radians(lean); x = np.array([math.sin(a), -math.cos(a), 0]); y = np.array([0, 0, -1.])
    glass = m2q(np.stack([x, y, np.cross(x, y)], 1) @ axis((1, 0, 0), WIPE_ROLL) @ axis((0, 0, 1), 8.3))
    middle = m2q(hold @ (axis((1, 0, 0), WIPE_TURN[0]) @ axis((0, 0, 1), WIPE_TURN[1]) @ axis((0, 1, 0), WIPE_TURN[2]) if WIPE is None else q2m(WIPE))); held = m2q(hold)
    return q2m(turned(held, middle, glass, flat))
def between(a, b):
    a, b = a / np.linalg.norm(a), b / np.linalg.norm(b); return q2m([*np.cross(a, b), 1 + a @ b])
def sided(q, side): return np.array(q) if side > 0 else np.array([-q[0], -q[1], q[2], q[3]])
# The game shrinks the arms, and what they hold, in depth: to 0.80 at a field of view of 65 degrees, and the mod's places are 0.93
# of what they say. Everything here is drawn unshrunk instead, which looks the same through a camera with a narrower view.
DEEP = float(os.environ.get("PDA_SQUASH", ".8"))
def in_game(place): return np.asarray(place, float) * (2 + DEEP) / 3 / (1, 1, DEEP)
def in_game_fov(fov): return math.degrees(2 * math.atan(DEEP * math.tan(math.radians(fov) / 2)))
def fingers(side): return np.array([side * math.sin(FINGER_ANGLE), math.cos(FINGER_ANGLE), 0])
GRIP = None                                                       # how another device than the PDA is held: units.py
def use(device):
    """From here on the hands hold this device."""
    global GRIP, CLOSED, WIPE
    import units; WIPE = units.ALL[device].get("wipe", {}).get("turn"); g = units.ALL[device].get("grip"); GRIP = None
    if g: GRIP = {s: units.grip(device, s)[:2] for s in (1, -1)}; CLOSED = g["closed"]
def wrist_from_device(side):
    if GRIP: return GRIP[side][0].copy()
    return np.array([-side*PALM_SIDE, -PALM_BELOW, DEPTH/2 + PALM_GAP]) - fingers(side) * WRIST_TO_PALM
def hand_in_device(side):
    if GRIP: return GRIP[side][1].copy()
    x, y = -fingers(side), np.array([0, 0, 1.]); return np.stack([x, y, np.cross(x, y)], 1)

class Arms:
    def __init__(self):
        z = np.load(os.path.join(FOLDER, "hands.npz")); sc = json.load(open(os.path.join(FOLDER, "scene.json"), encoding="utf-8"))
        self.v, self.n, self.uv, self.tris, self.mat = z["verts"], z["normals"], z["uvs"], z["tris"], z["mat_index"]
        self.w, self.b, self.bind, self.names = z["weights"], z["bones"], z["bind"], sc["hands"]["bone_names"]
        self.textures = [os.path.join(FOLDER, m["texture"]) if m["texture"] else None for m in sc["hands"]["materials"]]
        self.bones = {b["name"]: b for b in sc["rig"]["bones"]}; self.byPath = {b["path"]: b["name"] for b in sc["rig"]["bones"]}
        self.cam = sc["camera"]; self.reset()
    def reset(self):
        self.rot = {n: q2m(b["q"]) for n, b in self.bones.items()}; self.pos = {n: np.array(b["t"], float) for n, b in self.bones.items()}
        cq, cp = self.world("Camera_animated"); u, _, vt = np.linalg.svd(cq @ np.array(self.cam["offset"])); self.eye_rot = u @ vt; self.eye = cp + cq @ np.array(self.cam["shift"])
    def parent(self, n):
        p = self.bones[n]["parent"]; return None if p is None else self.byPath.get(p, p)
    def world(self, n):
        p = self.parent(n)
        if p is None: return self.rot[n], self.pos[n]
        r, t = self.world(p); return r @ self.rot[n], t + r @ self.pos[n]
    def set_rot(self, n, r): p = self.parent(n); self.rot[n] = r if p is None else self.world(p)[0].T @ r
    def move(self, n, d): p = self.parent(n); self.pos[n] = self.pos[n] + (d if p is None else self.world(p)[0].T @ d)
    def B(self, s): return "Base Human" + s
    def hold(self, side, device, rot, grip, thumb, weight=1., hint=(-.8, -1, -.1)):
        """device, rot: in eye space. thumb: (root quaternion, curl 1, curl 2) written for the left hand."""
        R = self.eye_rot @ rot
        return self.place(side, self.eye + self.eye_rot @ np.asarray(device, float) + R @ wrist_from_device(side), R @ hand_in_device(side), grip, thumb, weight, hint)
    def touch(self, side, device, rot, wrist, hand, grip, thumb, weight, hint):
        """The hand beside or on the PDA: wrist and hand in the PDA's own space (ArmPoser.Touch)."""
        R = self.eye_rot @ rot; return self.place(side, self.eye + self.eye_rot @ np.asarray(device, float) + R @ np.asarray(wrist, float), R @ hand, grip, thumb, weight, hint)
    def place(self, side, wrist, hand, grip, thumb, weight, hint):
        E = self.eye_rot; s = "L" if side > 0 else "R"; up, f1, f2, f3, palm = (self.B(s + x) for x in ("Upperarm", "Forearm1", "Forearm2", "Forearm3", "Palm"))
        game = {n: self.rot[n].copy() for n in self.bones if n.startswith("Base Human" + s)}
        h = E @ (np.array(hint, float) * (side, 1, 1))
        S = self.world(up)[1]; a = np.linalg.norm(self.pos[f1]); b = sum(np.linalg.norm(self.pos[x]) for x in (f2, f3, palm)); t = wrist - S
        out = t / np.linalg.norm(t) * max(0, np.linalg.norm(t) - .95 * (a + b)); self.move(up, out * weight); self.pulled = np.linalg.norm(out); S = S + out; t = wrist - S
        reach = max(np.linalg.norm(t), abs(a - b) + .001); d = t / np.linalg.norm(t); bend = h - d * (h @ d); bend /= np.linalg.norm(bend)
        along = (a*a - b*b + reach*reach) / (2*reach); elbow = S + d * along + bend * math.sqrt(max(0, a*a - along*along))
        # An elbow is a hinge: both parts of the arm share its axis, so the arm folds and never bends sideways.
        u, f = (elbow - S) / a, (wrist - elbow) / np.linalg.norm(wrist - elbow); z = np.cross(f, u); z /= np.linalg.norm(z)
        bone = lambda way: np.stack([-way, np.cross(z, -way), z], 1)
        self.set_rot(up, bone(u)); self.set_rot(f1, bone(f))
        turn = m2q(bone(f).T @ hand @ q2m(sided((-.718, -.013, -.038, .695), side)).T)
        if turn[3] < 0: turn = -turn
        self.rot[f2] = self.rot[f3] = axis((1, 0, 0), math.degrees(math.atan2(turn[0], turn[3]))); self.set_rot(palm, hand); gap = wrist - self.world(palm)[1]
        for f in range(4):
            for j in range(3): self.rot[self.B(f"{s}Digit{f+2}{j+1}")] = axis((0, 0, 1), (OPEN[j] + (CLOSED[f][j] - OPEN[j]) * max(0, grip)) * (1 + min(0, grip)))
            if len(CLOSED[f]) > 3: n = self.B(f"{s}Digit{f+2}1"); self.rot[n] = axis((0, 1, 0), side * CLOSED[f][3] * max(0, grip)) @ self.rot[n]                # to the side, against the next finger
        self.rot[self.B(s + "Digit11")] = q2m(sided(thumb[0], side))
        for j in (0, 1): self.rot[self.B(f"{s}Digit1{j+2}")] = axis((0, 0, 1), thumb[1 + j] * max(0, grip))
        if weight < 1:
            for n, g in game.items(): self.rot[n] = q2m(slerp(m2q(g), m2q(self.rot[n]), weight))
        return float(np.linalg.norm(gap))
    def skin(self):
        """Vertices and normals in eye space."""
        m = np.zeros((len(self.names), 3, 4)); known = {}
        for i, n in enumerate(self.names):
            if n not in self.rot: n = self.B(("L" if "HumanL" in n else "R") + "Collarbone")
            r, t = self.world(n); m[i] = np.hstack([r, t[:, None]]) @ self.bind[i]
        blend = np.einsum("nk,nkij->nij", self.w, m[self.b]); v = np.einsum("nij,nj->ni", blend[:, :, :3], self.v) + blend[:, :, 3]
        n = np.einsum("nij,nj->ni", blend[:, :, :3], self.n); n /= np.linalg.norm(n, axis=1, keepdims=True) + 1e-9
        return (v - self.eye) @ self.eye_rot, n @ self.eye_rot
    def mask(self, *ends):
        """Vertices that belong mostly to bones with these names, e.g. LDigit13."""
        ids = [i for i, n in enumerate(self.names) if n.endswith(ends)]; return (self.w * np.isin(self.b, ids)).sum(1) > .5

REST = (np.array([.7856, .2999, .0600, .5379]), 0., 30.); LIFT = (np.array([.7724, .3633, .1553, .4973]), 6., 0.); PRESS = (np.array([.8047, .4146, .0297, .4238]), 30., 36.)
