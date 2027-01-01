"""The camera on the back of the PDA and of the rugged tablet: a worn metal plate held by four rivets, a lens behind a raised ring, and a small lamp
beside it. Called by the build scripts with their own tools (kit's, or build_pda.py's)."""
import math

def rear_camera(k, lens, lamp, back, size=1.):
    """k: the names of the script that builds. lens, lamp: middles on the case (x, z). back: where the case's back is. size: of the whole thing. Two parts: Camera, and Flash, the
    lamp's window, so that it can light up. Returns their pivots and what the mod has to know: middle and height of the glass and of the window."""
    stack, block, round_, material, FRAME, STEEL, DARK, BRIGHT = (k[n] for n in ("stack", "block", "round_", "material", "FRAME", "STEEL", "DARK", "BRIGHT"))
    glass = dict(chips=0, rough=.16, spec=.55, grain=0, dirt=.25, scratches=.35, dust=.22, dents=0)
    GLASS = material("LensGlass", (.0050, .0056, .0085), (.0065, .0070, .0100), **glass); IRIS = material("LensIris", (.019, .017, .018), (.015, .014, .015), **glass); PUPIL = material("LensPupil", (.0020, .0020, .0026), (.0025, .0025, .0030), **glass)
    WINDOW = material("LampWindow", (.36, .34, .28), (.28, .26, .21), chips=0, rough=.34, spec=.35, grain=.15, dirt=.45, scratches=.5, dust=.3, dents=0); CHIP = material("LampChip", (.58, .43, .10), (.50, .37, .09), chips=0, rough=.40, spec=.30, grain=.1, dirt=.3, scratches=.2, dust=.2, dents=0)
    (lx, lz), (fx, fz) = lens, lamp; n = 28
    def turned(name, prof, mat, x=lx, z=lz):
        """A round thing that stands on the back. prof: (radius, height over the back) from its middle outwards, and down its side."""
        stack(name, lambda r: [(x + r*math.cos(2*math.pi*i/n), z + r*math.sin(2*math.pi*i/n)) for i in range(n)], [(r, back + h) for r, h in prof], mat)
    whole_block, whole_round, turned_ = block, round_, turned
    def block(name, x, z, w, h, r, y1, y0, b, mat, seg): return whole_block(name, x, z, w*size, h*size, r*size, back + (y1 - back)*size, back + (y0 - back)*size, b*size, mat, seg)
    def round_(name, x, z, rad, y1, y0, b, mat, seg): return whole_round(name, x, z, rad*size, back + (y1 - back)*size, back + (y0 - back)*size, b*size, mat, seg)
    def turned(name, prof, mat): return turned_(name, [(r*size, h*size) for r, h in prof], mat)
    k["now"] = "Camera"
    cx, w, h = (lx + fx) / 2 - .0006, (fx - lx)/size + .0148, .0155             # the lamp is on the right of the lens, seen from the front of the case
    block("CameraPlate", cx, lz, w, h, .0040, back + .0012, back - .001, .0005, BRIGHT, 5)
    for i, (sx, sz) in enumerate(((-1, -1), (1, -1), (-1, 1), (1, 1))):
        x, z = cx + sx*(w/2 - .0018)*size, lz + sz*(h/2 - .0018)*size; round_(f"RivetWell{i}", x, z, .0013, back + .00125, back, .00004, DARK, 2); round_(f"Rivet{i}", x, z, .0010, back + .0016, back, .0003, STEEL, 3)
    turned("LensSeam", [(.0066, .00126), (.0072, .00126), (.0072, .0002)], DARK)
    turned("LensRing", [(.0052, .0010), (.0052, .0023), (.0055, .0026), (.0061, .0026), (.0065, .0024), (.0068, .0019), (.0068, 0)], STEEL)
    turned("Barrel", [(.0034, .0008), (.0034, .0012), (.0040, .0012), (.0040, .0015), (.0046, .0015), (.0046, .0019), (.00525, .0019), (.00525, .0005)], FRAME)
    dome = lambda r: .0014 - 14. * r*r                              # nearly flat, like the outermost glass of any small lens
    turned("LensOuter", [(.0026, dome(.0026)), (.0030, dome(.0030)), (.0034, dome(.0034)), (.0034, .0006)], GLASS)
    turned("LensIris", [(.0012, dome(.0012)), (.0016, dome(.0016)), (.0021, dome(.0021)), (.0021, .0006)], IRIS)
    turned("LensPupil", [(.0002, dome(0) + .00001), (.0008, dome(.0008) + .00001), (.00125, dome(.00125) + .00001), (.00125, .0006)], PUPIL)
    block("LampRim", fx, fz, .0082, .0082, .0020, back + .0018, back, .0005, FRAME, 4); block("LampWell", fx, fz, .0062, .0062, .0013, back + .00184, back, .00004, DARK, 3)
    k["now"] = "Flash"
    block("LampWindow", fx, fz, .0056, .0056, .0011, back + .0021, back + .0005, .0003, WINDOW, 3); block("LampChip", fx, fz, .0022, .0022, .0004, back + .00213, back + .0010, .00003, CHIP, 2)
    return dict(Camera=(lx, lz, back), Flash=(fx, fz, back)), dict(lens=[lx, lz, back + dome(0)*size], lamp=[fx, fz, back + .0021*size])
