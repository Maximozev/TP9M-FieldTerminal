"""The USB port on the top edge of the PDA and of the rugged tablet: a real hole with a metal shell, the tongue and its four contacts, in a raised frame. Real
size, so that a stick fits. Called by the build scripts with their own tools (kit's, or build_pda.py's)."""
import bpy, math
from mathutils import Matrix
DEEP = .0125                                                      # of the hole, from the top of the frame

def usb_port(k, x, top, solids, frame, tongue, high=.0014):
    """k: the names of the script that builds. x: its middle along the case. top: height of the surface it stands on. solids: names of the closed shapes that the hole goes through.
    frame: what the frame is made of. tongue: colour of the plastic. Returns the middle of the opening (x, z, y), for the hands and for a stick."""
    stack, block, box, rounded, material, STEEL, DARK, parts = (k[n] for n in ("stack", "block", "box", "rounded", "material", "STEEL", "DARK", "parts"))
    at = Matrix.Translation((x, 0, top + high)) @ Matrix.Rotation(math.radians(-90), 4, "X")            # its own x: along the case, z: to the back, y: down into it
    block("UsbFrame", 0, 0, .0192, .0106, .0024, high + .0010, 0, .0006, frame, 5, at)
    for name in (*solids, "UsbFrame"):
        ob = next(o for o in parts if o.name.split(".")[0].endswith("_" + name)); ob.data.materials.append(DARK)
        block("UsbCut", 0, 0, .0136, .0062, .0010, DEEP, -.004, .0001, DARK, 3, at); hole = parts.pop()
        md = ob.modifiers.new("Usb", "BOOLEAN"); md.operation = "DIFFERENCE"; md.solver = "EXACT"; md.object = hole; md.material_mode = "TRANSFER"
        bpy.context.view_layer.update(); hollow = bpy.data.meshes.new_from_object(ob.evaluated_get(bpy.context.evaluated_depsgraph_get()))
        ob.modifiers.clear(); ob.data = hollow; bpy.data.objects.remove(hole)
        if "part" not in hollow.attributes: hollow.attributes.new("part", "INT", "FACE")
    plastic = material("UsbTongue", tongue, tuple(c * .8 for c in tongue), chips=0, rough=.55, spec=.25, grain=.1, dirt=.7, scratches=.2, dust=.4, dents=0)
    gold = material("UsbContact", (.36, .25, .085), (.26, .18, .07), chips=0, rough=.36, spec=.6, grain=.1, dirt=.5, scratches=.4, dust=.2, dents=0)
    # the shell: up its outside, over the rim and down its inside, 12.5 x 5.1 mm wide
    stack("UsbShell", rounded(box(0, 0, .0133, .0059), [.0009]*4, 3), [(0, DEEP - .0002), (0, .0007), (.0001, .0006), (.0003, .0006), (.0004, .0007), (.0004, DEEP - .0008)], STEEL, at)
    block("UsbFloor", 0, 0, .0124, .0050, .0004, DEEP - .0005, DEEP - .0011, .0001, DARK, 2, at)
    block("UsbTongue", 0, .0010, .0112, .0019, .0003, DEEP - .0009, .0017, .0002, plastic, 2, at)
    for i, a in enumerate((-.0035, -.0010, .0010, .0035)):       # the outer two are longer, and touch first
        block(f"UsbContact{i}", a, .0010 - .00098, .0010, .00016, .00005, DEEP - .0011, .0023 if i in (0, 3) else .0031, .00004, gold, 1, at)
    return [x, top + high, 0]
