"""Draws the files that go into the mod: the PDA from behind with its battery slot open, once per battery, and closed.
blender -b --factory-startup -P review_slot.py -- <folder with the build>"""
import bpy, sys, os, math, struct
import numpy as np
from mathutils import Vector as V
out = os.path.abspath(sys.argv[sys.argv.index("--") + 1]); bpy.ops.wm.read_factory_settings(use_empty=True); sc = bpy.context.scene
def look(prefix):
    m = bpy.data.materials.new(prefix); m.use_nodes = True; t = m.node_tree; b = next(n for n in t.nodes if n.type == "BSDF_PRINCIPLED")
    def tex(n, srgb):
        x = t.nodes.new("ShaderNodeTexImage"); x.image = bpy.data.images.load(os.path.join(out, prefix + n + ".png")); x.image.colorspace_settings.name = "sRGB" if srgb else "Non-Color"; x.image.alpha_mode = "CHANNEL_PACKED"; return x
    d, n, g = tex("_DiffuseSpec", True), tex("_Normal", False), tex("_Gloss", False)
    t.links.new(d.outputs[0], b.inputs["Base Color"]); nm = t.nodes.new("ShaderNodeNormalMap"); t.links.new(n.outputs[0], nm.inputs["Color"]); t.links.new(nm.outputs[0], b.inputs["Normal"])
    inv = t.nodes.new("ShaderNodeInvert"); t.links.new(g.outputs[0], inv.inputs["Color"]); t.links.new(inv.outputs[0], b.inputs["Roughness"]); t.links.new(d.outputs[1], b.inputs["Specular IOR Level"]); return m
def mesh(name, mat, at=(0, 0, 0)):
    raw = open(os.path.join(out, name + ".mesh"), "rb").read(); nv, ni = struct.unpack_from("<ii", raw)
    v = np.frombuffer(raw, "<f4", nv * 8, 8).reshape(nv, 8); f = np.frombuffer(raw, "<u2", ni, 8 + nv * 32).reshape(-1, 3)
    me = bpy.data.meshes.new(name); me.from_pydata([(p[0], p[2], p[1]) for p in v.tolist()], [], [(a, c, b) for a, b, c in f.tolist()])
    uv = me.uv_layers.new(); uv.data.foreach_set("uv", v[f[:, [0, 2, 1]].ravel(), 6:8].ravel()); me.materials.append(mat)
    me.normals_split_custom_set([(n[3], n[5], n[4]) for n in v[f[:, [0, 2, 1]].ravel()].tolist()])
    o = bpy.data.objects.new(name, me); o.location = at; sc.collection.objects.link(o); return o
body, cells = look("T_PDA"), look("T_PDA_Battery"); [mesh("pda_" + n, body) for n in ("body", "power", "pad", "ok", "ledred", "ledgreen")]; cover = mesh("pda_cover", body)
SETS = {"closed": [], "aa": [("pda_battery_aa", (-.0255, .0032, -.030)), ("pda_battery_aa", (.0255, .0032, -.030))], "green": [("pda_battery_green", (0, .0030, -.030))], "pack": [("pda_battery_pack", (0, .0030, -.030))]}
w = bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True; bg = next(x for x in w.node_tree.nodes if x.type == "BACKGROUND"); bg.inputs[0].default_value = (.55, .62, .70, 1); bg.inputs[1].default_value = .8
def light(loc, e, size, c):
    l = bpy.data.lights.new("l", "AREA"); l.energy = e; l.size = size; l.color = c; o = bpy.data.objects.new("l", l); o.location = loc; o.rotation_euler = (-V(loc)).to_track_quat("-Z", "Y").to_euler(); sc.collection.objects.link(o)
light((.4, .5, .6), 8, .3, (1, .95, .86)); light((-.6, .5, .3), 5, .3, (.8, .9, 1))
sc.render.engine = "CYCLES"; sc.cycles.samples = 16; sc.cycles.use_denoising = True; sc.view_settings.view_transform = "AgX"; sc.render.resolution_x, sc.render.resolution_y = 800, 560
c = bpy.data.cameras.new("c"); c.angle = math.radians(42); c.clip_start = .01; o = bpy.data.objects.new("c", c); o.location = (.05, .33, .10); o.rotation_euler = (V((0, 0, -.004)) - V(o.location)).to_track_quat("-Z", "Y").to_euler(); sc.collection.objects.link(o); sc.camera = o
cells_px = []
for name, items in SETS.items():
    cover.location = (0, .0013, .038) if items else (0, 0, 0); shown = [mesh(n, cells, at) for n, at in items]
    path = os.path.join(out, "slot_" + name + ".png"); sc.render.filepath = path; bpy.ops.render.render(write_still=True)
    i = bpy.data.images.load(path); p = np.empty(800*560*4, np.float32); i.pixels.foreach_get(p); cells_px.append(p.reshape(560, 800, 4))
    for x in shown: bpy.data.objects.remove(x)
b = np.vstack([np.hstack(cells_px[2:]), np.hstack(cells_px[:2])]); i = bpy.data.images.new("all", 1600, 1120); i.pixels.foreach_set(b.ravel()); i.filepath_raw = os.path.join(out, "review_slot.png"); i.file_format = "PNG"; i.save()
