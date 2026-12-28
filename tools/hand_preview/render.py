"""Draws frames made with hands.py. Run: blender -b --factory-startup -P render.py -- <frames.npz> <out prefix> [model folder] [eye|side|front,...] [width] [samples]
frames.npz: v (frames, points, 3), n, uv, t, m, d (frames, 3), r (frames, 3, 3), and optionally screen (frames of png names) and part_<name> (frames, 4, 4) for moving parts."""
import bpy, sys, os, math
import numpy as np
from mathutils import Matrix, Vector as V
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
arg = sys.argv[sys.argv.index("--") + 1:]; data = np.load(arg[0], allow_pickle=True); prefix = arg[1]; model = arg[2] if len(arg) > 2 and arg[2] != "-" else None
views = (arg[3] if len(arg) > 3 else "eye").split(","); W = int(arg[4]) if len(arg) > 4 else 1100; samples = int(arg[5]) if len(arg) > 5 else 24
bpy.ops.wm.read_factory_settings(use_empty=True); sc = bpy.context.scene
def many(k): x = data[k]; return x if x.ndim == 3 else x[None]
FV, FN = many("v"), many("n"); FD = data["d"].reshape(-1, 3); FR = data["r"].reshape(-1, 3, 3)
sw = lambda a: np.asarray(a)[..., [0, 2, 1]]                     # Unity's axes to Blender's; mirrors, so windings turn around
S = Matrix(((1, 0, 0, 0), (0, 0, 1, 0), (0, 1, 0, 0), (0, 0, 0, 1)))
import json
FOLDER = os.environ.get("PDA_HANDS", "H:/SPTMods/animimport/.work/scene"); info = json.load(open(os.path.join(FOLDER, "scene.json"), encoding="utf-8"))["hands"]["materials"]
def tex(path, srgb=True): i = bpy.data.images.load(path); i.colorspace_settings.name = "sRGB" if srgb else "Non-Color"; i.alpha_mode = "CHANNEL_PACKED"; return i
def material(name, image=None, color=(.3, .3, .3), rough=.75):
    m = bpy.data.materials.new(name); m.use_nodes = True; b = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED"); b.inputs["Roughness"].default_value = rough; b.inputs["Base Color"].default_value = (*color, 1)
    if image: x = m.node_tree.nodes.new("ShaderNodeTexImage"); x.image = image; m.node_tree.links.new(x.outputs[0], b.inputs["Base Color"])
    return m
def mesh(name, v, t, uv=None):
    me = bpy.data.meshes.new(name); me.vertices.add(len(v)); me.vertices.foreach_set("co", np.asarray(v, np.float32).ravel()); t = np.asarray(t)[:, ::-1]
    me.loops.add(t.size); me.loops.foreach_set("vertex_index", t.ravel().astype(np.int32)); me.polygons.add(len(t)); me.polygons.foreach_set("loop_start", np.arange(0, t.size, 3, dtype=np.int32)); me.polygons.foreach_set("loop_total", np.full(len(t), 3, np.int32))
    if uv is not None: l = me.uv_layers.new(); l.data.foreach_set("uv", np.asarray(uv, np.float32)[t.ravel()].ravel())
    me.update(calc_edges=True); me.validate(); me.polygons.foreach_set("use_smooth", np.ones(len(me.polygons), bool)); o = bpy.data.objects.new(name, me); sc.collection.objects.link(o); return o
arms = mesh("arms", sw(FV[0]), data["t"], data["uv"])
for i in info: arms.data.materials.append(material(i["name"], tex(os.path.join(FOLDER, i["texture"])) if i["texture"] else None))
arms.data.polygons.foreach_set("material_index", data["m"].astype(np.int32))
root = bpy.data.objects.new("device", None); sc.collection.objects.link(root); parts = {}
import struct
glass = None
if model:
    MESH = next(x for x in sorted(os.listdir(model), key=len) if x.endswith(".mesh")); LOOK = next(x for x in sorted(os.listdir(model), key=len) if x.startswith("T_") and x.endswith("_Gloss.png"))[:-len("_Gloss.png")]
    d, n, g = (tex(os.path.join(model, f"{LOOK}_{x}.png"), x == "DiffuseSpec") for x in ("DiffuseSpec", "Normal", "Gloss"))
    m = material("pda", d); T = m.node_tree; b = next(x for x in T.nodes if x.type == "BSDF_PRINCIPLED")
    def node(i): x = T.nodes.new("ShaderNodeTexImage"); x.image = i; return x
    nm = T.nodes.new("ShaderNodeNormalMap"); T.links.new(node(n).outputs[0], nm.inputs["Color"]); T.links.new(nm.outputs[0], b.inputs["Normal"])
    iv = T.nodes.new("ShaderNodeInvert"); T.links.new(node(g).outputs[0], iv.inputs["Color"]); T.links.new(iv.outputs[0], b.inputs["Roughness"]); T.links.new(node(d).outputs[1], b.inputs["Specular IOR Level"])
    with open(os.path.join(model, MESH), "rb") as f:
        for _ in range(struct.unpack("<i", f.read(4))[0]):
            name = f.read(struct.unpack("<i", f.read(4))[0]).decode(); pivot = np.array(struct.unpack("<3f", f.read(12))); nv, ni = struct.unpack("<2i", f.read(8))
            vb = np.frombuffer(f.read(nv*32), "<f4").reshape(-1, 8); ib = np.frombuffer(f.read(ni*2), "<u2").reshape(-1, 3)
            o = mesh(name, sw(vb[:, :3]), ib, vb[:, 6:]); o.data.normals_split_custom_set_from_vertices(sw(vb[:, 3:6]).tolist()); o.parent = root; o.location = sw(pivot); parts[name] = (o, pivot)
            if name.startswith("Led"):
                e = bpy.data.materials.new(name); e.use_nodes = True; em = e.node_tree.nodes.new("ShaderNodeEmission"); em.name = "E"; em.inputs[0].default_value = (.02, .02, .02, 1); e.node_tree.links.new(em.outputs[0], next(x for x in e.node_tree.nodes if x.type == "OUTPUT_MATERIAL").inputs[0]); o.data.materials.append(e)
            else: o.data.materials.append(m)
    if "extra" in data:                                         # more parts with their own mesh and pictures: "name=file=pictures", as the batteries
        looks = {}
        for one in data["extra"]:
            name, file, look = str(one).split("=")
            if look not in looks:
                mine = m.copy(); mine.name = look; looks[look] = mine
                for x in mine.node_tree.nodes:
                    if x.type == "TEX_IMAGE": x.image = tex(x.image.filepath.replace(LOOK + "_", look + "_"), "DiffuseSpec" in x.image.filepath)
            with open(os.path.join(model, file), "rb") as f: nv, ni = struct.unpack("<2i", f.read(8)); vb = np.frombuffer(f.read(nv*32), "<f4").reshape(-1, 8); ib = np.frombuffer(f.read(ni*2), "<u2").reshape(-1, 3)
            o = mesh(name, sw(vb[:, :3]), ib, vb[:, 6:]); o.data.normals_split_custom_set_from_vertices(sw(vb[:, 3:6]).tolist()); o.parent = root; parts[name] = (o, np.zeros(3)); o.data.materials.append(looks[look])
    lay = json.load(open(os.path.join(model, "layout.json"))); s = lay["screen"]
    x, y, w, h_, z = s["x"], s["y"], s["w"]/2, s["h"]/2, s["z"]; glass = mesh("glass", sw([(x-w, y-h_, z), (x-w, y+h_, z), (x+w, y+h_, z), (x+w, y-h_, z)]), [(0, 1, 2), (0, 2, 3)], [(0, 0), (0, 1), (1, 1), (1, 0)]); glass.parent = root
    e = bpy.data.materials.new("screen"); e.use_nodes = True; T = e.node_tree; em = T.nodes.new("ShaderNodeEmission"); em.name = "E"; em.inputs[0].default_value = (.004, .005, .005, 1); T.links.new(em.outputs[0], next(x for x in T.nodes if x.type == "OUTPUT_MATERIAL").inputs[0]); it = T.nodes.new("ShaderNodeTexImage"); it.name = "I"; glass.data.materials.append(e)
    shine = os.environ.get("PDA_GLASS")                         # folder with glass_dust.png and glass_gloss.png: the light falls on the screen
    if shine:
        new = T.nodes.new; b = new("ShaderNodeBsdfPrincipled"); add = new("ShaderNodeAddShader"); out = next(x for x in T.nodes if x.type == "OUTPUT_MATERIAL"); link = T.links.new
        dust, smooth = new("ShaderNodeTexImage"), new("ShaderNodeTexImage"); dust.image, smooth.image = (tex(os.path.join(shine, f"glass_{x}.png"), False) for x in ("dust", "gloss"))
        rough = new("ShaderNodeInvert"); link(smooth.outputs[0], rough.inputs["Color"]); link(rough.outputs[0], b.inputs["Roughness"]); dim = new("ShaderNodeVectorMath"); dim.operation = "SCALE"; dim.inputs["Scale"].default_value = .125; link(dust.outputs[0], dim.inputs[0]); link(dim.outputs[0], b.inputs["Base Color"])
        uv = new("ShaderNodeTexCoord"); mapped = new("ShaderNodeVectorMath"); mapped.operation = "MULTIPLY_ADD"; mapped.inputs[1].default_value = (.174, .174, 0); mapped.inputs[2].default_value = (-.087, -.087, 1)
        link(uv.outputs["UV"], mapped.inputs[0]); half = new("ShaderNodeVectorMath"); half.operation = "MULTIPLY_ADD"; half.inputs[1].default_value = (.5, .5, .5); half.inputs[2].default_value = (.5, .5, .5); link(mapped.outputs[0], half.inputs[0])
        nm = new("ShaderNodeNormalMap"); link(half.outputs[0], nm.inputs["Color"]); link(nm.outputs[0], b.inputs["Normal"])      # bulges by 5 degrees at the edges
        link(em.outputs[0], add.inputs[0]); link(b.outputs[0], add.inputs[1]); link(add.outputs[0], out.inputs[0])
else:
    x, y, z = .1175, .075, .011; c = [(i*x, j*y, k*z) for i in (-1, 1) for j in (-1, 1) for k in (-1, 1)]
    o = mesh("box", sw(c), [(0,1,3),(0,3,2),(4,6,7),(4,7,5),(0,4,5),(0,5,1),(2,3,7),(2,7,6),(0,2,6),(0,6,4),(1,5,7),(1,7,3)]); o.data.polygons.foreach_set("use_smooth", np.zeros(len(o.data.polygons), bool)); o.parent = root; o.data.materials.append(material("box", color=(.2, .25, .18)))
w = bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True; bg = next(x for x in w.node_tree.nodes if x.type == "BACKGROUND"); bg.inputs[0].default_value = (.42, .47, .52, 1); bg.inputs[1].default_value = .55
def light(loc, e, size, c): l = bpy.data.lights.new("l", "AREA"); l.energy = e; l.size = size; l.color = c; o = bpy.data.objects.new("l", l); o.location = loc; o.rotation_euler = (V((0, .3, -.1)) - V(loc)).to_track_quat("-Z", "Y").to_euler(); sc.collection.objects.link(o)
light((-.7, -.3, .9), 16, .5, (1, .95, .86)); light((.8, .6, .7), 9, .5, (.8, .9, 1))
if os.environ.get("PDA_SUN"):                                   # "side,height,power": degrees from straight behind the player
    side, high, power = map(float, os.environ["PDA_SUN"].split(",")); l = bpy.data.lights.new("sun", "SUN"); l.energy = power; l.angle = .02; l.color = (1, .93, .8); o = bpy.data.objects.new("sun", l); sc.collection.objects.link(o)
    a, h_ = math.radians(side), math.radians(high); o.rotation_euler = V((-math.sin(a) * math.cos(h_), math.cos(a) * math.cos(h_), -math.sin(h_))).to_track_quat("-Z", "Y").to_euler()
sc.render.engine = "CYCLES"; sc.cycles.samples = samples; sc.cycles.use_denoising = True; sc.render.use_persistent_data = True
pr = bpy.context.preferences.addons["cycles"].preferences
for kind in ("OPTIX", "CUDA"):
    try: pr.compute_device_type = kind
    except TypeError: continue
    pr.get_devices()
    if any(x.type == kind for x in pr.devices):
        for x in pr.devices: x.use = x.type == kind
        sc.cycles.device = "GPU"; break
sc.view_settings.view_transform = "Standard"; sc.render.resolution_x, sc.render.resolution_y = W, W * 5 // 8; cams = {}
import hands; fov = hands.in_game_fov(float(os.environ.get("PDA_FOV", 65)))
for v in views:
    c = bpy.data.cameras.new(v); c.sensor_fit = "VERTICAL"; c.clip_start = .005; o = bpy.data.objects.new(v, c); sc.collection.objects.link(o); cams[v] = o; c.angle = math.radians(fov if v == "eye" else 34)
beads = data["beads"] if "beads" in data and any(len(b) for b in data["beads"]) else None; water = flakes = None
if beads is not None and glass:                                 # DeviceWeather.cs: domes that show the page upside down, and flakes
    wet = bpy.data.materials.new("water"); wet.use_nodes = True; T = wet.node_tree; new = T.nodes.new; link = T.links.new; b = next(x for x in T.nodes if x.type == "BSDF_PRINCIPLED"); out = next(x for x in T.nodes if x.type == "OUTPUT_MATERIAL")
    b.inputs["Base Color"].default_value = (.01, .01, .01, 1); b.inputs["Roughness"].default_value = .08; em = new("ShaderNodeEmission"); em.name = "E"; it = new("ShaderNodeTexImage"); it.name = "I"; add = new("ShaderNodeAddShader")
    link(it.outputs[0], em.inputs[0]); link(em.outputs[0], add.inputs[0]); link(b.outputs[0], add.inputs[1]); link(add.outputs[0], out.inputs[0]); snow = material("snow", color=(.62, .65, .70), rough=.9)
    ring = np.array([(math.cos(k * math.pi / 5), math.sin(k * math.pi / 5)) for k in range(10)]); cap = [t for k in range(10) for t in ((0, 1 + (k + 1) % 10, 1 + k), (1 + k, 1 + (k + 1) % 10, 11 + (k + 1) % 10), (1 + k, 11 + (k + 1) % 10, 11 + k))]
    def cover(name, some, mat, star):
        P, U, N = [], [], []; size = np.array([s["w"], s["h"]])
        for x0, y0, rad, ice, speed, turn in some:
            c = np.array([s["x"] + x0, s["y"] + y0, s["z"] - .00012 - (.0002 if star else 0)]); uv0 = np.array([x0, y0]) / size + .5; tall = 1 + min(.7, speed * 14)
            r1 = rad * (math.sqrt(ice) if star else .7 * (1 - ice) if ice > 0 else 1)
            if speed < 0: c = c + (-.36 * rad, .40 * rad, -.42 * rad + .0002); r1 = .2 * rad
            P.append(c - (0, 0, r1 * (.3 if star else .45))); U.append(uv0); N.append((0, 0, -1))
            for q in range(2):
                for k, (a, e) in enumerate(ring):
                    if star: ro = math.sin((k + q * 10) * 12.99 + turn * 78.23) * 437.58 % 1; far = r1 * (.40 + .2 * ro if q == 0 else .62 + .42 * ro); P.append(c + (a * far, e * far, -r1 * (.18 + .2 * ro) if q == 0 else 0)); U.append((.5, .5)); g = .5 * ro if q == 0 else .7; N.append((a * g, e * g, -1))
                    else:
                        wide, rise, lean, shows = ((.62, .72, .55, -.35 * 2.6) if q == 0 else (1, 0, 1.15, -2.6)); P.append(c + (a * (1 - .45 * (tall - 1) * e if e > 0 else 1) * r1 * wide, e * (2 * tall - 1 if e > 0 else 1) * r1 * wide, -r1 * .45 * rise)); U.append(uv0 + np.array([a, e]) / size * r1 * shows); N.append((a * math.sin(lean), e * math.sin(lean), -math.cos(lean)))
        if not P: return None
        o = mesh(name, sw(np.array(P)), np.concatenate([np.array(cap) + 21 * i for i in range(len(some))]), np.array(U)); N = np.array(N); o.data.normals_split_custom_set_from_vertices(sw(N / np.linalg.norm(N, axis=1, keepdims=True)).tolist()); o.data.materials.append(mat); o.parent = root; return o
screens = data["screen"] if "screen" in data else None; images = {}
for f in range(len(FV)):
    arms.data.vertices.foreach_set("co", sw(FV[f]).astype(np.float32).ravel()); arms.data.update()
    M = np.eye(4); M[:3, :3] = FR[f]; M[:3, 3] = FD[f]; root.matrix_world = S @ Matrix(M.tolist()) @ S
    for name, (o, p) in parts.items():
        if "part_" + name in data: o.matrix_local = S @ Matrix.Translation(p.tolist()) @ Matrix(data["part_" + name][f].tolist()) @ S
        if "glow_" + name in data: o.data.materials[0].node_tree.nodes["E"].inputs[0].default_value = (*data["glow_" + name][f], 1)
    if screens is not None and glass:
        T = glass.data.materials[0].node_tree; p = str(screens[f])
        if p:
            if p not in images: images[p] = tex(p)
            T.nodes["I"].image = images[p]; T.links.new(T.nodes["I"].outputs[0], T.nodes["E"].inputs[0])
        else:
            for l in list(T.nodes["E"].inputs[0].links): T.links.remove(l)
    if beads is not None and glass:
        for o in (water, flakes):
            if o: bpy.data.objects.remove(o, do_unlink=True)
        water, flakes = cover("water", [b for b in beads[f] if b[3] < 1], wet, False), cover("flakes", [b for b in beads[f] if b[3] > 0] + [(b[0], b[1], b[2] * (.7 * (1 - b[3]) if b[3] > 0 else 1), 1, -1, b[5]) for b in beads[f] if b[3] < 1 and b[2] * (.7 * (1 - b[3]) if b[3] > 0 else 1) > .0005], snow, True); wet.node_tree.nodes["I"].image = images.get(str(screens[f]))
    for v in views:
        o = cams[v]; at = V(sw(FD[f]))
        if v == "eye": loc, to = V((0, 0, 0)), V((0, 1, 0))
        else:
            off, tgt = {"front": ((0, -.30, .03), (0, 0, 0)), "left": ((-.10, -.17, .07), (-.10, 0, .015)), "right": ((.10, -.17, .05), (.10, 0, .01)), "back": ((.05, .45, .05), (0, 0, 0)), "side": ((.45, -.1, .1), (0, 0, 0)), "edge": ((-.30, -.05, .05), (-.1, 0, .01)), "edger": ((.30, -.05, .05), (.1, 0, .01))}[v]
            Rb = (S @ Matrix(M.tolist()) @ S).to_3x3(); loc, to = at + Rb @ V(off), at + Rb @ V(tgt)
        o.location = loc; o.rotation_euler = (to - loc).to_track_quat("-Z", "Y").to_euler(); sc.camera = o
        sc.render.filepath = f"{prefix}_{v}_{f:03d}.png" if len(FV) > 1 else f"{prefix}_{v}.png"; bpy.ops.render.render(write_still=True)
