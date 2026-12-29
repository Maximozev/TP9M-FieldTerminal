"""What the build scripts of the other devices share: worn materials, stencils, lofted shapes, baking and the file for the mod. It is the
tool set of build_pda.py, with everything that is about one device taken out and told by its own script through start().
Blender axes: x right, z up, y away from the player. The front of every case is at y = -0.011, as the PDA's is."""
import bpy, bmesh, json, math, os, sys, struct
import numpy as np
from mathutils import Vector as V, Matrix
F = -.011
out = sys.argv[sys.argv.index("--") + 1]; more = sys.argv[sys.argv.index("--") + 2:]; SIZE = int(([x for x in more if x.isdigit()] or [2048])[0]); QUICK = "shape" in more      # shape: no pictures, to look at it
parts, NAMES, now = [], ["Body"], "Body"

def start(name, size, screen, outline, front, back, dents, **told):
    """told: HELD, TOUCHED, GREASY, SEAMS, SCREWS, LABELS, each for the front and the back; RIM: how wide the black around the display is."""
    global W, H, D, SX, SZ, SW, SH, GLASS, OUTLINE, NAME, PREFIX, DENTS, WEAR, sc, col, MW, MH, MX, MZ
    os.makedirs(out, exist_ok=True); bpy.ops.wm.read_factory_settings(use_empty=True); sc = bpy.context.scene; col = bpy.data.collections.new("COL"); sc.collection.children.link(col)
    NAME, PREFIX, (W, H, D), (SX, SZ, SW, SH), OUTLINE, DENTS = name, f"T_{name}_", size, screen, outline, dents; GLASS = F - .0008; globals().update(told)
    MX, MZ = W/2 + .010, H/2 + .011; MW, MH = 3200, int(3200 * MZ / MX); WEAR = wear_maps(); decals(front, back); materials()

def wear_maps():
    """Three pictures a side. marks: fine scratches, deep scratches, chips. use: rubbed, grime, dust. more: worn print, grease, rust."""
    X, Z = np.meshgrid(np.linspace(-MX, MX, MW, dtype=np.float32), np.linspace(-MZ, MZ, MH, dtype=np.float32)); res = {}
    step = lambda v, a, b: (lambda t: t*t*(3 - 2*t))(np.clip((v - a) / (b - a), 0, 1))
    def cloud(rng, mm, octaves=4, sx=1., sz=1.):
        """Smooth noise about 0.5, its biggest blobs `mm` wide."""
        s = np.zeros_like(X); amp = 1.; tot = 0
        for o in range(octaves):
            c = mm * .001 / 2**o; co_, si = (math.cos(.7 + 1.9*o), math.sin(.7 + 1.9*o)) if sx == sz else (1, 0); gx, gz = (X*co_ - Z*si) / (c*sx), (X*si + Z*co_) / (c*sz); gx -= gx.min(); gz -= gz.min(); ix, iz = gx.astype(np.int32), gz.astype(np.int32); fx, fz = gx - ix, gz - iz; fx = fx*fx*(3 - 2*fx); fz = fz*fz*(3 - 2*fz)
            g = rng.random((iz.max() + 2, ix.max() + 2), dtype=np.float32); s += amp * ((g[iz, ix]*(1 - fx) + g[iz, ix+1]*fx)*(1 - fz) + (g[iz+1, ix]*(1 - fx) + g[iz+1, ix+1]*fx)*fz); tot += amp; amp *= .55
        return np.clip((s / tot - .5) * 1.5 + .5, 0, 1)
    def spot(x, z, rx, rz=None): return np.exp(-((X - x) / rx)**2 - ((Z - z) / (rz or rx))**2)
    def scratch(layer, rng, x, z, turn, length, width, power, bend=0., skip=.0):
        c, s = math.cos(turn), math.sin(turn); r = length / 2 + abs(bend) + .001; px = 2*MX / MW
        i0, i1 = [int(np.clip((v + MX) / px, 0, MW)) for v in (x - r*abs(c) - .001 - abs(bend*s), x + r*abs(c) + .001 + abs(bend*s))]; j0, j1 = [int(np.clip((v + MZ) / px, 0, MH)) for v in (z - r*abs(s) - .001 - abs(bend*c), z + r*abs(s) + .001 + abs(bend*c))]
        if i1 <= i0 or j1 <= j0: return
        dx, dz = X[j0:j1, i0:i1] - x, Z[j0:j1, i0:i1] - z; u = (dx*c + dz*s) / (length / 2); v = -dx*s + dz*c - bend*u*u
        body = np.clip(1 - np.abs(u), 0, 1)**.45; gaps = np.interp(u, np.linspace(-1, 1, 24), np.clip(rng.random(24) * 1.6 - skip, 0, 1))
        w = width * (.35 + .65*body) / 2; a = np.clip((w - np.abs(v)) / px + .5, 0, 1) * np.clip(2*w / px, .3, 1) * (body > 0) * gaps * power; layer[j0:j1, i0:i1] = np.maximum(layer[j0:j1, i0:i1], a)
    def rect(cx, cz, w, h, r): qx, qz = np.abs(X - cx) - w/2 + r, np.abs(Z - cz) - h/2 + r; return np.hypot(np.maximum(qx, 0), np.maximum(qz, 0)) + np.minimum(np.maximum(qx, qz), 0) - r
    k = .0035; s = 0                                                                       # depth inside the outline of the case, soft at the corners
    for (ax, az), (bx, bz) in zip(OUTLINE, OUTLINE[1:] + OUTLINE[:1]): l = math.hypot(bx - ax, bz - az); s = s + np.exp(-((X - ax)*-(bz - az) + (Z - az)*(bx - ax)) / l / k)
    inside = -k * np.log(s)
    for side, seed in (("front", 11), ("back", 23)):
        rng = np.random.default_rng(seed); front = side == "front"; zero = lambda: np.zeros_like(X); fine, deep = zero(), zero(); big, mid, small = cloud(rng, 30), cloud(rng, 7), cloud(rng, 1.6)
        corner = np.maximum.reduce([spot(sx*W/2, sz*H/2, .020) for sx in (-1, 1) for sz in (-1, 1)])
        rub = np.maximum.reduce([spot(*t[:-1]) * t[-1] for t in HELD[side]] + [corner * .8]); press = np.maximum.reduce([spot(x, z, .0036, .0040) * p for x, z, p in TOUCHED[side]] + [zero()])
        grease = np.maximum.reduce([spot(*t[:-1]) * t[-1] for t in GREASY[side]] + [zero()]) * (.70 + .40*mid); screws = SCREWS[side]
        hugs = [(rect(*r), w, p) for *r, w, p in SEAMS[side]] + [(np.hypot(X - x, Z - z) - .0033, .0008, 1.) for x, z, _ in screws]
        if front: hugs.append((rect(SX, SZ, SW + 2*RIM, SH + 2*RIM, .006), .0011, 1.))
        grime = zero()
        for d, w, p in hugs: grime = np.maximum(grime, p * np.exp(-np.abs(d) / np.where(d > 0, w*1.35, w*.8) * (1.5 - .9*mid)) * (.42 + .85*step(mid, .22, .7)))
        grime = np.maximum(grime, step(big*.5 + mid*.5, .56, .86) * .26); grime = np.maximum(grime, step(cloud(rng, 9, 4, .22, 1.8), .68, .92) * .22 * step(big, .35, .7))
        dust = step(cloud(rng, 22) * .7 + cloud(rng, 1.1, 3) * .3, .36, .95) * (.35 + .65 * step(-Z, -.01, .07)) + .45 * np.exp(-np.abs(rect(SX, SZ, SW + 2*RIM, SH + 2*RIM, .006) - .0014) / .0022) * step(big, .35, .85) * front; dust = dust * (1 - .8*np.clip(rub + grease, 0, 1))
        # fine scratches: lots, short and long, mostly near the rim and the places that are touched; some in bundles from one knock
        for _ in range(420):
            x, z = rng.uniform(-W/2, W/2), rng.uniform(-H/2, H/2); edge = min(W/2 - abs(x), H/2 - abs(z))
            if front and abs(x - SX) < SW/2 + .002 and abs(z - SZ) < SH/2 + .002: continue
            if rng.random() > .35 + .65*math.exp(-edge / .012): continue
            scratch(fine, rng, x, z, rng.uniform(0, math.pi), min(.045, .0035 * math.exp(rng.normal(0, .85))), rng.uniform(.00012, .00020), rng.uniform(.2, .8), rng.normal(0, .0005), .25)
        def around(n, far=.010):                                                             # places near the rim, where it was knocked
            for _ in range(n): t = rng.uniform(0, 2*math.pi); q = min(W/2 / max(abs(math.cos(t)), 1e-3), H/2 / max(abs(math.sin(t)), 1e-3)) - rng.uniform(.002, far); yield q*math.cos(t), q*math.sin(t), rng.uniform(0, math.pi)
        bundles = list(around(9)) + ([] if front else [(rng.uniform(-.09, .09), rng.uniform(-.045, .045), rng.uniform(0, math.pi)) for _ in range(6)])
        for x, z, a in bundles:
            for _ in range(rng.integers(6, 13)): scratch(fine, rng, x + rng.normal(0, .0022), z + rng.normal(0, .0022), a + rng.normal(0, .13), rng.uniform(.004, .016), .00015, rng.uniform(.3, .9), rng.normal(0, .0003), .35)
        # deep ones, and screwdriver slips beside the screws
        for x, z, a, l, w in [(x, z, a, rng.uniform(.008, .020), rng.uniform(.00022, .00032)) for x, z, a in around(8)] + ([] if front else [(rng.uniform(-.09, .09), rng.uniform(-.045, .045), rng.uniform(0, math.pi), rng.uniform(.020, .050), rng.uniform(.00022, .00030)) for _ in range(6)]):
            scratch(deep, rng, x, z, a, l, w*1.35, 1., rng.normal(0, .0009), .12); scratch(fine, rng, x + .0004, z - .0003, a + .05, l*.7, .0001, .7, 0, .3)
        for x, z, a in screws: t = -a + rng.normal(0, .15); [scratch(deep, rng, x + sg*.0052*math.cos(t), z + sg*.0052*math.sin(t), t + rng.normal(0, .2), rng.uniform(.003, .0055), .00034, .9, rng.normal(0, .0003), .1) for sg in ((-1, 1) if rng.random() < .5 else (1,))]
        # paint gone along the rim, ragged, more of it at the corners and under the palms
        ragged = .5*mid + .5*small; reach = .0012 + .0030*corner + .0022*step(rub, .35, .9) + .0012*step(big, .55, .8); near = np.exp(-np.maximum(inside, 0) / reach); chips = step(near * .95 + (ragged - .5) * 1.25, .56, .62)
        if front: d = np.maximum(rect(SX, SZ, SW + 2*RIM, SH + 2*RIM, .006), 0); chips = np.maximum(chips, step(np.exp(-d / .0010) * .55 * (.4 + step(big, .45, .8)) + (ragged - .5) * 1.1, .60, .66))
        chips = np.maximum(chips, step(np.clip(rub, 0, 1)*.40 + (cloud(rng, 2.6, 4, 3.0, .8) - .5) * 1.1, .57, .70) * .75)                         # palms: thin, streaky, along the brushing
        rust = zero()
        for i, (x, z, a) in enumerate(screws):
            r = np.hypot(X - x, Z - z); rust = np.maximum(rust, np.exp(-np.abs(r - .0032) / (.0009 + .0010*mid)) * step(mid, .3, .62) * (.5 + .5*(i % 2)))
            if i % 2: down = z - Z; rust = np.maximum(rust, (down > 0) * np.exp(-((X - x - .0006*np.sin(down*900)) / .0011)**2 - np.maximum(down, 0) / .0055) * .75 * (.4 + .8*small))
        rust = np.maximum(rust, step(chips, .1, .9) * step(mid*.6 + small*.4, .64, .80) * .35)
        worn = np.clip(step(small*.6 + mid*.4, .60, .74) * .85 + fine*.7 + deep + step(small, .52, .72) * np.clip(press*1.1, 0, 1) * .55, 0, 1)
        keep = np.maximum.reduce([spot(*t) for t in LABELS[side]] + [zero()]); worn *= 1 - .65*np.clip(keep*1.5, 0, 1); chips *= 1 - .8*np.clip(keep*1.4, 0, 1); grime *= 1 - .5*keep; grease *= 1 - .75*np.clip(keep*1.4, 0, 1)
        for name, ch in dict(marks=(fine, deep, chips), use=(np.maximum(rub*.75, press), grime, dust), more=(worn, grease, rust)).items():
            im = bpy.data.images.new(f"wear_{side}_{name}", MW, MH, alpha=False); im.colorspace_settings.name = "Non-Color"; a = np.ones((MH, MW, 4), np.float32)
            for i, v in enumerate(ch): a[..., i] = np.clip(v, 0, 1)
            im.pixels.foreach_set(a.ravel()); res[side, name] = im
    return res

def material(name, base, worn, edge=(.155, .145, .125), chips=.5, rough=.6, spec=.25, edge_spec=.8, grain=.25, dirt=.6, glow=0, decal=False, scratches=.5, rust=0., brushed=0., rubbed=None, polish=.5, dust=.5, dents=1., primer=None, bends=1.):
    m = bpy.data.materials.new("MAT_" + name); m.use_nodes = True; t = m.node_tree; N, L = t.nodes, t.links
    N.clear()
    def n(kind, **kw):
        x = N.new(kind)
        for k, v in kw.items():
            if k.startswith("i_"): x.inputs[k[2:].replace("_", " ")].default_value = v
            else: setattr(x, k, v)
        return x
    def math_(op, a, b=None, c=None, clamp=False):
        x = n("ShaderNodeMath", operation=op, use_clamp=clamp)
        for i, v in enumerate((a, b, c)):
            if v is None: continue
            if isinstance(v, (int, float)): x.inputs[i].default_value = v
            else: L.new(v, x.inputs[i])
        return x.outputs[0]
    mul = lambda *v: v[0] if len(v) == 1 else math_("MULTIPLY", v[0], mul(*v[1:])); add = lambda *v: v[0] if len(v) == 1 else math_("ADD", v[0], add(*v[1:])); most = lambda *v: v[0] if len(v) == 1 else math_("MAXIMUM", v[0], most(*v[1:])); sub = lambda a, b: math_("SUBTRACT", a, b)
    def mix(f, a, b):
        x = n("ShaderNodeMix", data_type="RGBA"); x.clamp_factor = True; L.new(f, x.inputs[0]) if not isinstance(f, (int, float)) else setattr(x.inputs[0], "default_value", f)
        for v, i in ((a, 6), (b, 7)):
            if isinstance(v, tuple): x.inputs[i].default_value = (*v, 1)
            else: L.new(v, x.inputs[i])
        return x.outputs[2]
    def n_map(v, lo, hi):
        x = n("ShaderNodeMapRange"); x.interpolation_type = "SMOOTHSTEP"; L.new(v, x.inputs[0]); x.inputs[1].default_value = lo; x.inputs[2].default_value = hi
        return x.outputs[0]
    co = n("ShaderNodeTexCoord").outputs["Object"]
    def noise(scale, detail=4, stretch=None, rot=0):
        p = co
        if stretch:
            mp = n("ShaderNodeMapping"); L.new(co, mp.inputs[0]); mp.inputs["Scale"].default_value = stretch; mp.inputs["Rotation"].default_value = (0, rot, 0); p = mp.outputs[0]
        x = n("ShaderNodeTexNoise", i_Scale=scale, i_Detail=detail); L.new(p, x.inputs["Vector"]); return x.outputs[0]
    dark = lambda c, k: tuple(x * k for x in c)
    geo = n("ShaderNodeNewGeometry"); bev = n("ShaderNodeBevel", samples=12); bev.inputs["Radius"].default_value = .0013
    dot = n("ShaderNodeVectorMath", operation="DOT_PRODUCT"); L.new(bev.outputs[0], dot.inputs[0]); L.new(geo.outputs["Normal"], dot.inputs[1])
    edge_raw = sub(1, dot.outputs["Value"])
    ao = n("ShaderNodeAmbientOcclusion", samples=12); ao.inputs["Distance"].default_value = .006
    cavity = sub(1, ao.outputs["AO"]); convex = math_("SUBTRACT", 1, mul(cavity, 2.6), clamp=True)
    sep = n("ShaderNodeSeparateXYZ"); L.new(co, sep.inputs[0]); nz = n("ShaderNodeSeparateXYZ"); L.new(geo.outputs["Normal"], nz.inputs[0]); ny = nz.outputs[1]
    # what the pictures say about this spot
    flat = n_map(math_("ABSOLUTE", ny), .70, .95); behind = math_("GREATER_THAN", ny, 0.); cb = n("ShaderNodeCombineXYZ"); L.new(math_("MULTIPLY_ADD", sep.outputs[0], .5 / MX, .5), cb.inputs[0]); L.new(math_("MULTIPLY_ADD", sep.outputs[2], .5 / MZ, .5), cb.inputs[1])
    def seen(what):
        two = []
        for side in ("front", "back"): img = n("ShaderNodeTexImage", image=WEAR[side, what], extension="EXTEND"); L.new(cb.outputs[0], img.inputs[0]); two.append(img.outputs[0])
        s = n("ShaderNodeSeparateColor"); L.new(mix(behind, *two), s.inputs[0]); return s.outputs[0], s.outputs[1], s.outputs[2]
    fine, deep, chip = (mul(v, flat) for v in seen("marks")); rub, dirty, dusty = seen("use"); gone, grease, rusty = seen("more"); dirty = mul(dirty, flat); rusty = mul(rusty, flat); grease = mul(grease, flat)
    # the sides have no picture: scratches from stretched noise, in patches
    s1 = n_map(noise(60, 2, (1, 1, 34), .5), .725, .765); s2 = n_map(noise(48, 2, (30, 1, 1), -.35), .73, .77); fine = mul(most(fine, mul(most(s1, s2), n_map(noise(30, 2), .50, .62), sub(1, flat), .8)), scratches); deep = mul(deep, min(1, scratches))
    # edges: paint goes first where the case is bent over, by how much it was handled, and in a ragged line
    bent = mul(math_("MULTIPLY", mul(ny, ny), sub(1, mul(ny, ny))), 4. * bends)
    ragged = add(mul(noise(330, 5), .5), mul(noise(80, 4), .5)); lip = mul(most(n_map(edge_raw, .004, .075), mul(bent, .92)), convex); field = add(mul(lip, .62), mul(rub, .14), mul(add(mul(sub(noise(24, 3), .5), .55), mul(sub(ragged, .5), 1.25)), add(.22, mul(lip, .78))))
    lim = .74 - .26 * chips; bare_edge = n_map(field, lim, lim + .05) if chips else 0.; rim = n_map(field, lim - .10, lim - .01) if chips else 0.
    bare = math_("MULTIPLY", most(bare_edge, mul(chip, min(1, chips)), mul(deep, .9)), 1. if chips else 0., clamp=True)
    tone = mix(n_map(noise(26, 5), .35, .68), base, worn)
    if brushed:                                                                          # the grain of the sheet, faint through the paint
        streak = add(mul(noise(26, 3, (1, 1, 60)), .6), mul(noise(90, 2, (.35, 1, 14)), .4)); tone = mix(mul(n_map(streak, .36, .66), brushed), tone, dark(base, .70)); tone = mix(mul(n_map(noise(9, 4), .46, .72), .45), tone, dark(base, .62))
    tone = mix(mul(rub, add(.55, mul(n_map(noise(140, 4), .30, .70), .45)), polish), tone, rubbed or worn)
    inked = 0.
    if decal:
        for side, sign in (("front", 1), ("back", -1)):
            cb2 = n("ShaderNodeCombineXYZ"); L.new(math_("MULTIPLY_ADD", sep.outputs[0], sign / W, .5), cb2.inputs[0]); L.new(math_("MULTIPLY_ADD", sep.outputs[2], 1 / W, .5), cb2.inputs[1])
            img = n("ShaderNodeTexImage", image=DECALS[side], extension="CLIP"); L.new(cb2.outputs[0], img.inputs[0])
            ink = mul(img.outputs[1], n_map(mul(ny, -sign), .8, .95), math_("SUBTRACT", 1, gone, clamp=True)); inked = ink if inked == 0. else math_("MAXIMUM", inked, ink); tone = mix(mul(ink, .90), tone, img.outputs[0])
    c = mix(mul(fine, .68), tone, tuple(min(1, x * 1.7 + .03) for x in worn))
    if chips: c = mix(mul(rim, .75), c, primer or dark(base, .45))
    metal = mix(n_map(noise(210, 5), .36, .66), dark(edge, .50), edge)
    if rust: metal = mix(mul(n_map(noise(150, 5), .50, .66), rust), metal, (.095, .045, .019))
    c = mix(bare, c, metal)
    if rust: c = mix(mul(rusty, min(1., rust * 2.2)), c, (.080, .036, .015))
    grime = math_("MULTIPLY", add(mul(n_map(cavity, .10, .75), .95), mul(dirty, .85), mul(n_map(noise(17, 6), .56, .78), .22)), dirt, clamp=True); shine = mul(grease, sub(1, mul(grime, .5)))
    c = mix(mul(grease, .50), c, (.020, .017, .013)); c = mix(mul(grime, .86), c, (.026, .021, .014)); dst = mul(add(dusty, mul(n_map(cavity, .05, .40), n_map(noise(48, 4), .45, .68), .6)), dust); c = mix(mul(dst, .42), c, (.150, .132, .100))
    if glow: c = mix(1.0, c, base)
    gloss = add(math_("MULTIPLY_ADD", noise(70, 5), .22, 1 - rough - .11), mul(bare, .17), mul(rub, .12), mul(shine, .16), mul(fine, .06)); gloss = math_("SUBTRACT", gloss, add(mul(grime, .24), mul(dst, .28), mul(rusty, .20)), clamp=True)
    sp = math_("MULTIPLY", add(spec, mul(bare, edge_spec - spec), mul(shine, .08), mul(rub, .06)), sub(1, math_("MINIMUM", add(mul(grime, .70), mul(dst, .45), mul(rusty, .5)), .9)), clamp=True)
    h = sub(mul(noise(1500, 3), grain), add(mul(bare, .75), mul(fine, .45), mul(deep, 2.2)))
    if dents:
        for at, size, depth in DENTS:
            q = n("ShaderNodeVectorMath", operation="DISTANCE"); L.new(co, q.inputs[0]); q.inputs[1].default_value = at; h = sub(h, mul(sub(1, n_map(add(q.outputs["Value"], mul(sub(noise(190, 2), .5), size * .9)), size * .15, size)), depth * 1.7 * dents))
    bump = n("ShaderNodeBump"); bump.inputs["Strength"].default_value = .60; bump.inputs["Distance"].default_value = .00022; L.new(h, bump.inputs["Height"])
    bsdf = n("ShaderNodeBsdfPrincipled"); L.new(c, bsdf.inputs["Base Color"]); L.new(sub(1, gloss), bsdf.inputs["Roughness"]); L.new(bump.outputs[0], bsdf.inputs["Normal"])
    em = n("ShaderNodeEmission"); o = n("ShaderNodeOutputMaterial"); L.new(bsdf.outputs[0], o.inputs[0])
    def grey(v): x = n("ShaderNodeCombineColor"); [L.new(v, x.inputs[i]) for i in range(3)]; return x.outputs[0]
    paint = n("ShaderNodeCombineColor"); paint.inputs[0].default_value = float(name in ("Case", "Bezel", "Shell"))        # what a metal finish takes the place of, and the letters on it
    if inked != 0.: L.new(inked, paint.inputs[1])
    # The same part as bare metal. No skin of paint, no chips and no grime in patches: a mirror turns every unevenness into a blotch. Scratches are only lines in its sheen.
    dip = 0.
    for at, size, depth in DENTS if dents else ():
        q = n("ShaderNodeVectorMath", operation="DISTANCE"); L.new(co, q.inputs[0]); q.inputs[1].default_value = at; dip = add(dip, mul(sub(1, n_map(q.outputs["Value"], 0, size)), depth * .8 * dents))
    smooth = n("ShaderNodeBump"); smooth.inputs["Strength"].default_value = .60; smooth.inputs["Distance"].default_value = .00022; L.new(sub(0., dip), smooth.inputs["Height"])
    turned = n("ShaderNodeBsdfPrincipled"); L.new(smooth.outputs[0], turned.inputs["Normal"])
    # red: how open the place is, green: the brushing of the sheet along the case, about a half, less in scratches
    def lines(*ways): return add(mul(noise(1, 2, ways[0]), .6), mul(noise(1, 2, ways[1]), .4))
    end = n_map(math_("ABSOLUTE", nz.outputs[0]), .60, .80); brush = add(mul(lines((30, 3600, 3600), (70, 1500, 1500)), sub(1, end)), mul(lines((3600, 3600, 30), (1500, 1500, 70)), end))        # on the ends upwards, or it would be specks
    sheen = n("ShaderNodeCombineColor"); L.new(sub(1, mul(n_map(cavity, .12, .85), .85)), sheen.inputs[0]); L.new(math_("SUBTRACT", brush, add(mul(fine, .18), mul(deep, .22)), clamp=True), sheen.inputs[1])
    SOCK[m.name] = dict(paint=paint.outputs[0], color=c, spec=grey(sp), gloss=grey(gloss), sheen=sheen.outputs[0], em=em, bsdf=bsdf, metal=turned, out=o)
    return m
SOCK, DECALS = {}, {}

SOCK, DECALS = {}, {}

def decals(front, back):
    s2 = bpy.data.scenes.new("decals"); s2.render.engine = "BLENDER_WORKBENCH"; s2.display.shading.light = "FLAT"; s2.display.shading.color_type = "MATERIAL"; s2.render.film_transparent = True
    s2.view_settings.view_transform = "Standard"; s2.render.resolution_x = s2.render.resolution_y = 4096; s2.render.image_settings.color_mode = "RGBA"
    inks = {}
    for name, c in dict(dark=(.018, .018, .018), pale=(.50, .49, .43), red=(.36, .028, .018), green=(.030, .22, .045), yellow=(.55, .33, .022), black=(.010, .010, .010)).items():
        inks[name] = bpy.data.materials.new("ink_" + name); inks[name].diffuse_color = (*c, 1)
    cd = bpy.data.cameras.new("dc"); cd.type = "ORTHO"; cd.ortho_scale = W; cam = bpy.data.objects.new("dc", cd); cam.location = (0, 0, 1); s2.collection.objects.link(cam); s2.camera = cam
    objs = []
    arial = os.path.join(os.environ.get("WINDIR", ""), "Fonts", "arial.ttf"); font = bpy.data.fonts.load(arial) if os.path.exists(arial) else None      # Blender's own one has overlapping strokes in Р, Ь and Я, which it fills with holes
    def text(body, x, y, size, al="CENTER", ink="dark", turn=0):
        cu = bpy.data.curves.new("t", "FONT"); cu.body = body; cu.size = size * (1.35 if font is None else 1.72); cu.font = font or cu.font; cu.align_x = al; cu.align_y = "CENTER"; cu.space_character = 1.12; cu.materials.append(inks[ink])
        for dx, dy in ((-1, -1), (1, -1), (-1, 1), (1, 1)):      # bolder by laying copies side by side: the curve's own offset breaks letters such as В and З
            ob = bpy.data.objects.new("t", cu); ob.location = (x + dx*size*.014, y + dy*size*.014, 0); ob.rotation_euler.z = math.radians(turn); s2.collection.objects.link(ob); objs.append(ob)
    def shape(points, ink, z=0):
        me = bpy.data.meshes.new("s"); me.from_pydata([(x, y, z) for x, y in points], [], [tuple(range(len(points)))]); me.materials.append(inks[ink]); ob = bpy.data.objects.new("s", me); s2.collection.objects.link(ob); objs.append(ob)
    def bar(x, y, w, h, ink, turn=0):
        c, s = math.cos(math.radians(turn)), math.sin(math.radians(turn)); shape([(x + a*w/2*c - b*h/2*s, y + a*w/2*s + b*h/2*c) for a, b in ((-1, -1), (1, -1), (1, 1), (-1, 1))], ink)
    def arc(x, y, r0, r1, a0, a1, ink, n=24, z=0):
        an = [math.radians(a0 + (a1 - a0) * i / n) for i in range(n + 1)]
        for p, q in zip(an, an[1:]): shape([(x + r*math.cos(t), y + r*math.sin(t)) for r, t in ((r0, p), (r1, p), (r1, q), (r0, q))], ink, z)
    def draw(side):
        path = os.path.join(out, f"decal_{side}.png"); s2.render.filepath = path; bpy.ops.render.render(write_still=True, scene=s2.name)
        DECALS[side] = bpy.data.images.load(path); DECALS[side].pack(); os.remove(path)
        for ob in objs: bpy.data.objects.remove(ob)
        objs.clear()
    ink = dict(text=text, shape=shape, bar=bar, arc=arc)
    front(**ink); draw("front"); back(**ink); draw("back"); bpy.data.scenes.remove(s2)

def materials():
    global METAL, BRIGHT, FRAME, RUBBER, KEY, STEEL, DARK, RED, TAPE, LAMP
    METAL = material("Case", (.074, .079, .073), (.093, .097, .089), edge=(.265, .263, .248), chips=1.0, rough=.60, spec=.30, edge_spec=.80, grain=.55, dirt=1.05, scratches=1., decal=True, rust=.45, brushed=.8, rubbed=(.138, .141, .134), polish=.75, dust=.7, primer=(.034, .031, .026))
    BRIGHT = material("Bezel", (.052, .055, .053), (.068, .071, .067), edge=(.205, .203, .19), chips=.95, rough=.60, spec=.28, edge_spec=.75, grain=.35, dirt=1.05, scratches=1., brushed=.3, rubbed=(.13, .13, .125), dust=.9, rust=.25, primer=(.036, .033, .028))
    FRAME = material("Frame", (.012, .013, .013), (.020, .020, .020), edge=(.050, .049, .046), chips=.6, rough=.70, spec=.14, edge_spec=.2, grain=.30, dirt=.4, dust=.6)
    RUBBER = material("Rubber", (.018, .019, .019), (.030, .030, .028), edge=(.070, .067, .060), chips=.55, rough=.84, spec=.08, edge_spec=.08, grain=1.1, scratches=.6, dirt=.7, rubbed=(.024, .024, .023), dust=.65, primer=(.024, .024, .023))
    KEY = material("Keys", (.112, .116, .109), (.130, .133, .125), edge=(.25, .245, .225), chips=.88, rough=.62, spec=.24, edge_spec=.45, grain=.25, scratches=.6, dirt=1.05, decal=True, rubbed=(.170, .168, .156), polish=.8, dust=.45, dents=0, primer=(.075, .072, .062))
    STEEL = material("Steel", (.120, .114, .102), (.075, .063, .049), edge=(.22, .21, .185), chips=.75, rough=.52, spec=.50, dirt=1., grain=.2, rust=.9, dents=0)
    DARK = material("Dark", (.008, .008, .008), (.012, .012, .011), chips=0, rough=.85, spec=.05, dirt=.3, scratches=0, dust=.5, dents=0)
    RED = material("Red", (.150, .018, .012), (.110, .017, .012), edge=(.30, .13, .095), chips=.75, rough=.58, spec=.18, edge_spec=.25, dirt=.75, scratches=.6, rubbed=(.330, .098, .070), polish=1., dust=.3, dents=0, primer=(.10, .015, .011))
    TAPE = material("Tape", (.200, .172, .112), (.120, .098, .060), edge=(.085, .068, .044), chips=.85, rough=.86, spec=.06, edge_spec=.05, grain=1.6, dirt=1.2, scratches=.5, dust=.8, dents=0, primer=(.075, .058, .036))
    LAMP = material("Lamp", (.05, .05, .05), (.05, .05, .05), chips=0, rough=.2, spec=.6, dirt=0, scratches=0, dust=0, dents=0)

def finish(name, verts, faces, mat, matrix=None):
    me = bpy.data.meshes.new("SM_" + name); me.from_pydata([tuple(v) for v in verts], [], faces); me.materials.append(mat)
    if matrix: me.transform(matrix)
    if now not in NAMES: NAMES.append(now)
    me.attributes.new("part", "INT", "FACE").data.foreach_set("value", np.full(len(me.polygons), NAMES.index(now), np.int32))
    ob = bpy.data.objects.new(me.name, me); col.objects.link(ob); parts.append(ob); return ob
def rounded(points, radii, seg):
    """Outline of a convex polygon with round corners, as a function of how far it is pulled in."""
    arcs = []
    for i, p in enumerate(points):
        p = V(p); a = (V(points[i-1]) - p).normalized(); b = (V(points[(i+1) % len(points)]) - p).normalized(); half = a.angle(b) / 2; r = radii[i]
        c = p + (a + b).normalized() * (r / math.sin(half)); n0, n1 = V((-a.y, a.x)), V((b.y, -b.x))
        if n0.dot(p - c) < 0: n0.negate()
        if n1.dot(p - c) < 0: n1.negate()
        t0 = math.atan2(n0.y, n0.x); t1 = math.atan2(n1.y, n1.x); t1 += 2*math.pi * round((t0 - t1) / (2*math.pi)); arcs.append((c, r, t0, t1))
    def at(d):
        pts = []
        for c, r, t0, t1 in arcs:
            for k in range(seg + 1): t = t0 + (t1 - t0) * k / seg; q = max(r - d, 1e-5); pts.append((c.x + q*math.cos(t), c.y + q*math.sin(t)))
        return pts
    return at
def stack(name, shape, rings, mat, matrix=None):
    """rings: (pulled in by, y) from the back to the front."""
    v = [(x, y, z) for d, y in rings for x, z in shape(d)]; n = len(shape(0)); f = []
    for k in range(len(rings) - 1):
        for i in range(n): a, b = k*n + i, k*n + (i+1) % n; f.append((a, b, b + n, a + n))
    f.append(tuple(reversed(range(n)))); f.append(tuple(range((len(rings)-1)*n, len(rings)*n))); return finish(name, v, f, mat, matrix)
def box(cx, cz, w, h): return [(cx + w/2, cz + h/2), (cx - w/2, cz + h/2), (cx - w/2, cz - h/2), (cx + w/2, cz - h/2)]
def solid(name, points, r, y_back, y_front, b, mat, seg=4, matrix=None):
    q = b * .3; r = [max(x, b + 1e-4) for x in (r if isinstance(r, (list, tuple)) else [r] * len(points))]
    return stack(name, rounded(points, r, seg), [(b, y_back), (q, y_back - q), (0, y_back - b), (0, y_front + b), (q, y_front + q), (b, y_front)], mat, matrix)
def block(name, cx, cz, w, h, r, y_back, y_front, b, mat, seg=4, matrix=None): return solid(name, box(cx, cz, w, h), min(r, w/2 - 1e-5, h/2 - 1e-5), y_back, y_front, b, mat, seg, matrix)

def round_(name, cx, cz, rad, y0, y1, b, mat, seg=6, matrix=None): return block(name, cx, cz, 2*rad, 2*rad, rad, y0, y1, b, mat, seg, matrix)
def screw(i, cx, cz, a, s=1, rad=.0026, lift=0.):
    m = Matrix.Translation((cx, -lift*s, cz)) @ (Matrix.Rotation(math.pi, 4, "Z") if s < 0 else Matrix()) @ Matrix.Rotation(a, 4, "Y"); y = abs(F)
    round_(f"Well{i}", 0, 0, rad + .0007, -y + .001, -y - .00012, .0001, DARK, 5, m); round_(f"Screw{i}", 0, 0, rad, -y + .001, -y - .0007, .0004, STEEL, 5, m)
    block(f"Slot{i}", 0, 0, 2*rad*.78, .0008, .0002, -y + .0005, -y - .00078, .00005, DARK, 2, m)
def turned(name, x, z, y, prof, mat, seg=8):
    """A round thing that stands on the front. prof: (radius, how far in front of y)."""
    n = 4*seg; return stack(name, lambda d: [(x + d * math.cos(2*math.pi * k / n), z + d * math.sin(2*math.pi * k / n)) for k in range(n)], [(r, y - h) for r, h in prof], mat)
def part(name):
    """What is made from here on is this part."""
    global now
    now = name
def compartment(slot, solids):
    """The hole for the battery with its contacts, as in the PDA: the change of the battery and the batteries themselves are fitted to that one, see build_pda.py.
    slot: its middle (x, z), width, height and depth from the back. solids: closed shapes that it goes through, by name, each with how much wider its hole is."""
    x, z, w, h, deep = slot
    for name, wider in solids.items():
        ob = next(o for o in parts if o.name.split(".")[0] == "SM_" + name); ob.data.materials.append(DARK)
        block("Cut", x, z, w + wider, h + wider, .0025 + wider * .3, D/2 + .004, D/2 - deep, .0004, DARK, 4); hole = parts.pop()
        md = ob.modifiers.new("Slot", "BOOLEAN"); md.operation = "DIFFERENCE"; md.solver = "EXACT"; md.object = hole; md.material_mode = "TRANSFER"
        bpy.context.view_layer.update(); hollow = bpy.data.meshes.new_from_object(ob.evaluated_get(bpy.context.evaluated_depsgraph_get()))
        ob.modifiers.clear(); ob.data = hollow; bpy.data.objects.remove(hole)
        if "part" not in hollow.attributes: hollow.attributes.new("part", "INT", "FACE")
    for sx in (-1, 1):
        for dz in (-.0065, .0065): block(f"Contact_{sx}{dz}", x + sx*(w/2 - .0005), z + dz, .0014, .0080, .0005, D/2 - .0035, D/2 - .0125, .0003, STEEL, 2)

RINGS = {}
def under(name, x, z, w, h, s=-1, ring=False):
    """Cuts a rectangle out of the front (s: -1) or the back (1) of a part, as a face of its own: what something else lies over needs next to no texture, and close() finds out
    itself that nobody sees it. ring: what is left around it goes into the picture as four strips, because a ring would keep the room in its middle."""
    ob = next(o for o in parts if o.name.split(".")[0] == "SM_" + name); bm = bmesh.new(); bm.from_mesh(ob.data); at = V((x, z))
    if ring: RINGS[s] = (x, z, w, h)
    def face():
        fits = [f for f in bm.faces if f.normal.y * s > .99 and all(min(v.co[k] for v in f.verts) < at[i] < max(v.co[k] for v in f.verts) for i, k in enumerate((0, 2)))]; return max(fits, key=lambda f: f.calc_area())
    for co, no in (((x - w/2, 0, z), (1, 0, 0)), ((x + w/2, 0, z), (1, 0, 0)), ((x, 0, z - h/2), (0, 0, 1)), ((x, 0, z + h/2), (0, 0, 1))):
        f = face(); bmesh.ops.bisect_plane(bm, geom=[f, *f.edges, *f.verts], dist=1e-6, plane_co=co, plane_no=no)
    f = face(); assert abs(f.calc_area() - w*h) < 1e-7, (name, f.calc_area(), w*h)
    bm.to_mesh(ob.data); bm.free()

def free(points):
    """Any outline, also one with hollows, as rounded() gives it."""
    p = [V(q) for q in points]; n = len(p); area = sum(p[i].x*p[(i+1) % n].y - p[(i+1) % n].x*p[i].y for i in range(n)); s = 1 if area > 0 else -1; way = []
    for i in range(n): a, b = (p[i] - p[i-1]).normalized(), (p[(i+1) % n] - p[i]).normalized(); m = V((-(a.y + b.y), a.x + b.x)); m = m.normalized() * s if m.length > 1e-6 else V((0, 0)); way.append(m / max(.5, abs(m.dot(V((-a.y, a.x))))))
    return lambda d: [tuple(q + m * d) for q, m in zip(p, way)]

def soft(points, times=2, by=.22):
    """The same outline with its corners cut again and again."""
    for _ in range(times): points = [tuple(V(p).lerp(V(q), t)) for p, q in zip(points, points[1:] + points[:1]) for t in (by, 1 - by)]
    return points

def pack(me, visible):
    """Lays all pieces out in the picture. There are over a thousand that nobody sees, and the gaps around them would take a third of it: those go into one small tile, close together."""
    def lay(which, margin):
        bpy.ops.object.mode_set(mode="OBJECT"); me.polygons.foreach_set("select", which); bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_mode(type="FACE")
        bpy.ops.uv.select_all(action="SELECT"); bpy.ops.uv.pack_islands(margin=margin, margin_method="FRACTION", rotate=True); bpy.ops.object.mode_set(mode="OBJECT")
    def read(): a = np.empty(len(me.loops)*2, np.float32); me.uv_layers.active.data.foreach_get("uv", a); return a.reshape(-1, 2)
    total = 0; a = read()
    for p in me.polygons:
        if visible[p.index]: q = a[list(p.loop_indices)]; x, y = q.T; total += abs((x*np.roll(y, -1) - y*np.roll(x, -1)).sum()) / 2
    side = .03 * (total / .7) ** .5; lay([not v for v in visible], .0005)
    bm = bmesh.new(); bm.from_mesh(me); layer = bm.loops.layers.uv.active; tile = bm.faces.new([bm.verts.new((9 + x, 0, y)) for x, y in ((0, 0), (1, 0), (1, 1), (0, 1))])          # holds the tile's place
    for loop, (x, y) in zip(tile.loops, ((0, 0), (1, 0), (1, 1), (0, 1))): loop[layer].uv = (-9 + x*side, y*side)
    bm.to_mesh(me); bm.free(); lay([*visible, True], .0015); a = read(); tile = a[list(me.polygons[-1].loop_indices)]
    low, wide = tile.min(0), tile.max(0) - tile.min(0); assert abs(wide[0] - wide[1]) < 1e-4, wide
    for p in me.polygons:
        if p.index < len(visible) and not visible[p.index]: i = list(p.loop_indices); a[i] = low + a[i] * wide
    me.uv_layers.active.data.foreach_set("uv", a.ravel()); bm = bmesh.new(); bm.from_mesh(me); bm.faces.ensure_lookup_table(); bmesh.ops.delete(bm, geom=list(bm.faces[-1].verts), context="VERTS"); bm.to_mesh(me); bm.free()
    assert len(me.polygons) == len(visible); print("picture: tile of the hidden", np.round(low, 3), np.round(wide, 3))

def close(pivots, layout, glass):
    """Joins it all, spreads the pictures over it, bakes them and writes the files. glass: how far in front the page is drawn, just before the case's own panel."""
    global parts
    PIVOT = dict(Body=(0, 0, 0), **pivots); json.dump(dict(screen=dict(x=SX, y=SZ, w=SW, h=SH, z=glass), **layout), open(os.path.join(out, "layout.json"), "w"), indent=1)
    for o in parts: o.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]; bpy.ops.object.join(); tab = parts[0]; tab.name = tab.data.name = "SM_" + NAME
    for m in tab.data.materials: x = m.node_tree.nodes.new("ShaderNodeTexImage"); x.image = DECALS["front"]; m.node_tree.nodes.active = x      # Blender stretches UVs to fit the active picture: make it a square one
    bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_all(action="SELECT"); bpy.ops.mesh.normals_make_consistent(inside=False)
    bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=0, area_weight=0, correct_aspect=True); bpy.ops.object.mode_set(mode="OBJECT")
    me = tab.data
    # The player sees the front all the time and the back only for a moment: give the front more texture.
    uv = me.uv_layers.active.data
    # Faces nobody can see (backs of parts, what lies under the glass) get next to no texture. A face is seen if a ray leaves the case.
    from mathutils.bvhtree import BVHTree
    g = GLASS - 1e-5; pts = [v.co.copy() for v in me.vertices] + [V((SX + a*(SW/2 - .0002), g, SZ + b_*(SH/2 - .0002))) for a, b_ in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    lid = NAMES.index("Cover") if "Cover" in NAMES else -1; covers = [v.value == lid for v in me.attributes["part"].data]          # each seen as if the other was not there: the cover comes off
    trees = [BVHTree.FromPolygons(pts, [tuple(p.vertices) for p, c in zip(me.polygons, covers) if c == k] + ([] if k else [tuple(range(len(pts) - 4, len(pts)))])) for k in ((False, True) if lid >= 0 else (False,))]; turn = [V((math.cos(i*2.4)*math.sqrt(1 - z*z), math.sin(i*2.4)*math.sqrt(1 - z*z), z)) for i, z in ((i, (i + .5) / 24) for i in range(24))]
    def seen(p):
        tree = trees[covers[p.index]]; q = p.normal.to_track_quat("Z", "Y"); ways = [q @ w for w in turn]
        c = [me.vertices[v].co for v in p.vertices]; more = [p.center.lerp(a.lerp(b, u), k) for a, b in zip(c, c[1:] + c[:1]) for u in (.2, .4, .6, .8) for k in (.35, .65, .95)] if p.area > 4e-6 else []    # a large face may show between two parts that cover its corners
        for at in [p.center] + [p.center.lerp(v, .96) for v in c] + more:
            if any(tree.ray_cast(at + p.normal * 2e-5, w)[0] is None for w in ways): return True
        return False
    visible = [seen(p) for p in me.polygons]; print("hidden faces", visible.count(False), "of", len(visible))
    def rarely(p):
        """The inside of the compartment and of its cover: dark, and only seen for a moment."""
        c = p.center; return lid >= 0 and (p.normal.y < .5 if covers[p.index] and c.y < D/2 + .0001 else abs(c.x - SLOT[0]) < SLOT[2]/2 + 1e-4 and abs(c.z - SLOT[1]) < SLOT[3]/2 + 1e-4 and -.0050 < c.y < D/2 - 1e-4)
    def page(p):
        """The glass that the page is drawn over: only the item in the inventory shows it, and it is plain dark there."""
        return p.normal.y < -.99 and all(abs(me.vertices[v].co.x - SX) < SW/2 and abs(me.vertices[v].co.z - SZ) < SH/2 and me.vertices[v].co.y < F - .001 for v in p.vertices)
    for p in me.polygons:
        k = .02 if not visible[p.index] else .1 if page(p) else .4 if rarely(p) else 1.0 if p.normal.y < -.2 or p.normal.z > .5 else .75
        if k < 1:
            for i in p.loop_indices: uv[i].uv *= k
        side = -1 if p.normal.y < -.2 else 1 if p.normal.y > .2 else 0
        if side in RINGS and visible[p.index] and not covers[p.index]:
            x, z, w, h = RINGS[side]; c = p.center; strip = 1 if c.x < x - w/2 else 2 if c.x > x + w/2 else 3 if c.z < z - h/2 else 4 if c.z > z + h/2 else 0
            for i in p.loop_indices: uv[i].uv.x += strip * 4
    pack(me, visible)
    bpy.ops.object.shade_smooth_by_angle(angle=math.radians(38)); wn = tab.modifiers.new("WN", "WEIGHTED_NORMAL"); wn.keep_sharp = True; wn.weight = 60
    for md in list(tab.modifiers): bpy.ops.object.modifier_apply(modifier=md.name)
    me = tab.data; me.calc_loop_triangles(); print("tris", len(me.loop_triangles), "size", [round(x, 4) for x in tab.dimensions])
    if QUICK:
        bpy.ops.wm.save_as_mainfile(filepath=os.path.join(out, NAME + ".blend")); return
    sc.render.engine = "CYCLES"; cy = sc.cycles
    try:
        if "cpu" in more: raise RuntimeError("asked for")                       # beside a running game
        pr = bpy.context.preferences.addons["cycles"].preferences
        for kind in ("OPTIX", "CUDA", "HIP", "ONEAPI"):
            try: pr.compute_device_type = kind
            except TypeError: continue
            pr.get_devices()
            if any(d.type == kind for d in pr.devices):
                for d in pr.devices: d.use = d.type == kind
                cy.device = "GPU"; print("GPU", kind); break
    except Exception as e: print("CPU:", e)
    sc.render.bake.margin = 12; sc.view_settings.view_transform = "Standard"
    def bake(kind, what, samples, size=SIZE):
        img = bpy.data.images.new("bake_" + (what or kind), size, size, alpha=False, float_buffer=True); img.colorspace_settings.name = "Non-Color"; cy.samples = samples; sc.render.bake.margin = 12 * size // SIZE
        for m in me.materials:
            t = m.node_tree; s = SOCK[m.name]; tn = t.nodes.new("ShaderNodeTexImage"); tn.image = img; t.nodes.active = tn; s["node"] = tn
            if what == "metal": t.links.new(s[what].outputs[0], s["out"].inputs[0])
            elif what: t.links.new(s[what], s["em"].inputs[0]); t.links.new(s["em"].outputs[0], s["out"].inputs[0])
        bpy.ops.object.bake(type=kind)
        for m in me.materials: s = SOCK[m.name]; m.node_tree.nodes.remove(s["node"]); m.node_tree.links.new(s["bsdf"].outputs[0], s["out"].inputs[0])
        a = np.empty(size*size*4, np.float32); img.pixels.foreach_get(a); bpy.data.images.remove(img); return a.reshape(size, size, 4)
    def fine_bake(kind, what, samples):
        """Twice the size, then averaged: thin scratches stay whole. A picture of 8192 would take about 15 GB, so a large one is baked four times, moved by a quarter of a point: the same places, a quarter of the memory."""
        if SIZE <= 2048 and "quarters" not in more: a = bake(kind, what, samples, SIZE * 2); return a.reshape(SIZE, 2, SIZE, 2, 4).mean((1, 3))
        uv = me.uv_layers.active.data; rest = np.empty(len(uv)*2, np.float32); uv.foreach_get("uv", rest); total = 0
        for x in (-.25, .25):
            for y in (-.25, .25): uv.foreach_set("uv", (rest.reshape(-1, 2) + np.array((x, y), np.float32) / SIZE).ravel()); me.update(); total = total + bake(kind, what, samples) / 4; print("baked", kind, what, x, y, flush=True)
        uv.foreach_set("uv", rest); me.update(); return total
    def save(name, rgba, srgb=False):
        rgba = np.clip(rgba, 0, 1).astype(np.float32); s = rgba.shape[0]
        if srgb: c = rgba[..., :3]; rgba[..., :3] = np.where(c <= .0031308, c * 12.92, 1.055 * np.power(np.maximum(c, 1e-6), 1/2.4) - .055)
        im = bpy.data.images.new(name, s, s, alpha=True); im.alpha_mode = "CHANNEL_PACKED"; im.colorspace_settings.name = "Non-Color"; im.pixels.foreach_set(rgba.ravel()); im.filepath_raw = os.path.join(out, name + ".png"); im.file_format = "PNG"; im.save(); return im
    if "finish" in more:                                                    # only which parts are paint, for the metal finishes
        p = fine_bake("EMIT", "paint", 4); save(PREFIX + "Finish", np.concatenate([p[..., :3], np.ones_like(p[..., :1])], -1))
    elif "metal" in more:                                                   # the relief and the sheen of the metal finishes
        normal = fine_bake("NORMAL", "metal", 4)[..., :3] * 2 - 1; normal /= np.maximum(np.linalg.norm(normal, axis=-1, keepdims=True), .2); one = np.ones_like(normal[..., :1])
        save(PREFIX + "MetalRelief", np.concatenate([normal * .5 + .5, one], -1)); save(PREFIX + "MetalSheen", np.concatenate([fine_bake("EMIT", "sheen", 8)[..., :3], one], -1))
    else:
        color, spec, gloss, normal, ao = fine_bake("EMIT", "color", 12), fine_bake("EMIT", "spec", 12), fine_bake("EMIT", "gloss", 12), fine_bake("NORMAL", None, 12), bake("AO", None, 64)
        if lid >= 0:                                                        # the inside is only lit with the cover off
            def shift_cover(y):
                for v in {v for p, c in zip(me.polygons, covers) if c for v in p.vertices}: me.vertices[v].co.y += y
                me.update()
            shift_cover(.3); ao = np.maximum(ao, bake("AO", None, 64) * .6); shift_cover(-.3)
        length = np.linalg.norm(normal[..., :3] * 2 - 1, axis=-1, keepdims=True); normal[..., :3] = np.where(length > .2, (normal[..., :3] * 2 - 1) / np.maximum(length, .2) * .5 + .5, normal[..., :3])
        occ = np.clip(ao[..., :1], 0, 1) ** .8
        save(PREFIX + "DiffuseSpec", np.concatenate([color[..., :3] * (.35 + .65 * occ), spec[..., :1]], -1), True)
        one = np.ones_like(occ); save(PREFIX + "Normal", np.concatenate([normal[..., :3], one], -1))
        half = lambda a: a if lid >= 0 else a.reshape(SIZE//2, 2, SIZE//2, 2, -1).mean((1, 3)); small = half(normal[..., :3] * 2 - 1); small = small / np.maximum(np.linalg.norm(small, axis=-1, keepdims=True), .2) * .5 + .5; o1 = np.ones_like(small[..., :1]); save(PREFIX + "NormalPacked", np.concatenate([o1, small[..., 1:2], o1, small[..., 0:1]], -1))       # x in alpha, y in green: what the game's shaders read
        save(PREFIX + "Gloss", np.concatenate([np.repeat(gloss[..., :1], 3, -1), one], -1)[::2, ::2])

    # ---------------------------------------------------------------- meshes for the mod: Unity axes (x, z, y), so the winding flips
    # File: number of parts; for each its name, pivot, points, corners. Points are relative to the pivot.
    me.calc_loop_triangles(); uvs = me.uv_layers.active.data; cn = me.corner_normals; part_of = np.empty(len(me.polygons), np.int32); me.attributes["part"].data.foreach_get("value", part_of)
    total = 0
    with open(os.path.join(out, NAME.lower() + ".mesh"), "wb") as fh:
        fh.write(struct.pack("<i", len(NAMES)))
        for pi, name in enumerate(NAMES):
            table, vb, ib = {}, [], []; ox, oz, oy = PIVOT[name] if name != "Body" else (0, 0, 0)
            for t in me.loop_triangles:
                if part_of[t.polygon_index] != pi: continue
                ids = []
                for li in t.loops:
                    c = me.vertices[me.loops[li].vertex_index].co; nn = cn[li].vector; u = uvs[li].uv
                    k = tuple(round(x, 6) for x in (c.x - ox, c.z - oz, c.y - oy, nn.x, nn.z, nn.y, u.x, u.y))
                    if k not in table: table[k] = len(vb); vb.append(k)
                    ids.append(table[k])
                ib += [ids[0], ids[2], ids[1]]
            assert 0 < len(vb) < 65536
            raw = name.encode(); fh.write(struct.pack("<i", len(raw))); fh.write(raw); fh.write(struct.pack("<3f", ox, oz, oy)); fh.write(struct.pack("<ii", len(vb), len(ib))); fh.write(np.array(vb, "<f4").tobytes()); fh.write(np.array(ib, "<u2").tobytes())
            print(name, "verts", len(vb), "tris", len(ib) // 3)
