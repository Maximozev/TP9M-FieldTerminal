"""Renders the baked tablet the way the game shows it. blender -b PDA.blend -P review.py -- <folder>"""
import bpy, sys, os, math
from mathutils import Vector as V
out = os.path.abspath(sys.argv[sys.argv.index("--") + 1]); sc = bpy.context.scene; ob = bpy.data.objects["SM_PDA"]
m = bpy.data.materials.new("Baked"); m.use_nodes = True; t = m.node_tree; b = next(n for n in t.nodes if n.type == "BSDF_PRINCIPLED")
def tex(n, srgb):
    x = t.nodes.new("ShaderNodeTexImage"); x.image = bpy.data.images.load(os.path.join(out, n + ".png")); x.image.colorspace_settings.name = "sRGB" if srgb else "Non-Color"; x.image.alpha_mode = "CHANNEL_PACKED"; return x
d, n, g = tex("T_PDA_DiffuseSpec", True), tex("T_PDA_Normal", False), tex("T_PDA_Gloss", False)
t.links.new(d.outputs[0], b.inputs["Base Color"]); nm = t.nodes.new("ShaderNodeNormalMap"); t.links.new(n.outputs[0], nm.inputs["Color"]); t.links.new(nm.outputs[0], b.inputs["Normal"])
inv = t.nodes.new("ShaderNodeInvert"); t.links.new(g.outputs[0], inv.inputs["Color"]); t.links.new(inv.outputs[0], b.inputs["Roughness"]); t.links.new(d.outputs[1], b.inputs["Specular IOR Level"])
ob.data.materials.clear(); ob.data.materials.append(m)
for p in ob.data.polygons: p.material_index = 0
bpy.ops.mesh.primitive_plane_add(size=1, location=(-.0045, -.0118, .0012), rotation=(math.radians(90), 0, 0)); s = bpy.context.object; s.scale = (.168, .1108, 1)
sm = bpy.data.materials.new("Screen"); sm.use_nodes = True; e = sm.node_tree.nodes.new("ShaderNodeEmission"); e.inputs[0].default_value = (.10, .14, .115, 1); sm.node_tree.links.new(e.outputs[0], next(x for x in sm.node_tree.nodes if x.type == "OUTPUT_MATERIAL").inputs[0]); s.data.materials.append(sm)
w = bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True; bg = next(x for x in w.node_tree.nodes if x.type == "BACKGROUND"); bg.inputs[0].default_value = (.55, .62, .70, 1); bg.inputs[1].default_value = .55
def light(loc, e, size, c):
    l = bpy.data.lights.new("l", "AREA"); l.energy = e; l.size = size; l.color = c; o = bpy.data.objects.new("l", l); o.location = loc; o.rotation_euler = (-V(loc)).to_track_quat("-Z", "Y").to_euler(); sc.collection.objects.link(o)
light((-.5, -.5, .7), 9, .3, (1, .95, .86)); light((.6, .5, .5), 6, .3, (.8, .9, 1))
sc.render.engine = "CYCLES"; sc.cycles.samples = 24; sc.cycles.use_denoising = True; sc.view_settings.view_transform = "AgX"; sc.render.resolution_x, sc.render.resolution_y = 1200, 800
for name, loc, target, fov in (("front", (0, -.33, .10), (0, 0, .010), 42), ("back", (.10, .33, .10), (0, 0, 0), 44), ("corner", (-.17, -.15, .13), (-.075, 0, .045), 36), ("keys", (.13, -.14, .03), (.098, 0, -.006), 36)):
    c = bpy.data.cameras.new(name); c.angle = math.radians(fov); c.clip_start = .01; o = bpy.data.objects.new(name, c); o.location = loc; o.rotation_euler = (V(target) - V(loc)).to_track_quat("-Z", "Y").to_euler(); sc.collection.objects.link(o); sc.camera = o
    sc.render.filepath = os.path.join(out, "review_" + name + ".png"); bpy.ops.render.render(write_still=True)
