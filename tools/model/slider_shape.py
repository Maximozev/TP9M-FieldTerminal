"""The game's Sliderkey drive with round edges, for make_usb_slider.py. Run: blender -b --factory-startup -P slider_shape.py -- <flash_card_slider_LOD0.obj> <out.json>
The plug is left out, that is made anew. In the game's millimetres."""
import bpy, bmesh, json, math, sys
source, out = sys.argv[-2:]; bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.wm.obj_import(filepath=source, forward_axis="Y", up_axis="Z", validate_meshes=False); o = bpy.context.selected_objects[0]; m = o.data
b = bmesh.new(); b.from_mesh(m); b.transform(__import__("mathutils").Matrix.Scale(1000, 4))
gone = [f for f in b.faces if max(v.co.y for v in f.verts) > 20.6 or all(abs(v.co.x) < 7.6 and abs(v.co.z) < 2.6 and v.co.y > 19 for v in f.verts)]; bmesh.ops.delete(b, geom=gone, context="FACES"); bmesh.ops.remove_doubles(b, verts=b.verts, dist=.02)
bmesh.ops.recalc_face_normals(b, faces=b.faces)
sharp = [e for e in b.edges if len(e.link_faces) == 2 and e.calc_face_angle(0) > math.radians(20)]; bmesh.ops.bevel(b, geom=sharp, offset=.55, offset_type="OFFSET", segments=4, profile=.5, affect="EDGES", clamp_overlap=True, loop_slide=True)
bmesh.ops.triangulate(b, faces=b.faces); b.to_mesh(m); b.free(); 
for p in m.polygons: p.use_smooth = True
w = o.modifiers.new("n", "WEIGHTED_NORMAL"); w.keep_sharp = False; w.weight = 80; d = o.evaluated_get(bpy.context.evaluated_depsgraph_get()).to_mesh(); u = d.uv_layers.active.data
seen, v, t = {}, [], []
for tri in d.polygons:
    ids = []
    for l in tri.loop_indices:
        a = d.loops[l]; key = (*(round(q, 4) for q in d.vertices[a.vertex_index].co), *(round(q, 3) for q in d.corner_normals[l].vector), *(round(q*512, 3) for q in u[l].uv))
        if key not in seen: seen[key] = len(v); v.append(key)
        ids.append(seen[key])
    t.append(ids)
json.dump(dict(v=v, t=t), open(out, "w")); print("SHAPE", len(v), "points", len(t), "faces")
