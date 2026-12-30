"""Puts the damage of a case onto its pictures, for the mod to mix in as the PDA wears (CaseDamage.cs).
Run: python -I tools/damage/make_case_damage.py [pda|rugged ...]     writes assets/damage/case_pda.bin, case_rugged.bin. About a minute each.

The marks that hit one place (cracks, scratches, dents, chips, rust) are drawn on flat sheets, seen from the front, 260 x 200 mm: assets/damage/sheets.
Worn edges are worked out here from the shape of the model. Every mark has a birth, the wear 0..1 at which it appears, and a number, so that the mod
can leave some of them out: that is how two PDAs differ.

File, packed: per picture size (2048 down to 64) five layers, each: number of blocks, their places, then for the 16 points of all of them the four bytes
one after the other (first, second, birth, mark). Only blocks of 4 x 4 points with something in them are in the file.
  edges      which kind (0 paint gone, 128 broken plastic or rubber) + grit 0..127, how much
  cracks     how much, its lighter lip
  scratches  how much, how much bare metal shows 0..127, + 128 on rubber
  dents      slope along the picture's x and y, 128 = level, 1 up = 1/85
  rust       how much, its flecks"""
import os, struct, sys, zlib
import numpy as np
from PIL import Image
from scipy.ndimage import distance_transform_edt as edt, gaussian_filter, label, map_coordinates
from scipy.spatial import cKDTree

HERE = os.path.dirname(os.path.abspath(__file__)); ROOT = os.path.join(HERE, "..", ".."); K, W, H = 9, 2340, 1800; SIZE = 2048
UNITS = dict(pda=dict(folder="build", mesh="pda.mesh", pictures="T_PDA", share=.075), rugged=dict(folder="build_rugged", mesh="rugged.mesh", pictures="T_Rugged", share=.085))

def read_mesh(path):
    b, o, parts = open(path, "rb").read(), 4, []
    for _ in range(struct.unpack_from("<i", b)[0]):
        n = struct.unpack_from("<i", b, o)[0]; name = b[o+4:o+4+n].decode(); o += 4+n; pivot = np.array(struct.unpack_from("<3f", b, o)); points, corners = struct.unpack_from("<ii", b, o+12); o += 20
        v = np.frombuffer(b, "<f4", points*8, o).reshape(-1, 8).astype(float); o += points*32; c = np.frombuffer(b, "<u2", corners, o).reshape(-1, 3); o += corners*2; v = v.copy(); v[:, :3] += pivot; parts.append((name, v, c))
    return parts

def spread_out(parts):
    """For every point of the picture: where it is on the device in mm (right, up, to the back), which way it faces, and which ways the picture runs there."""
    at = np.zeros((SIZE, SIZE, 3), np.float32); face, right, up = (np.zeros((SIZE, SIZE, 3), np.float32) for _ in range(3)); part = np.full((SIZE, SIZE), -1, np.int16)
    for i, (_, v, corners) in enumerate(parts):
        for t in corners:
            q = v[t]; uv = q[:, 6:8]*SIZE-.5; lo = np.maximum(np.floor(uv.min(0)).astype(int), 0); hi = np.minimum(np.ceil(uv.max(0)).astype(int)+1, SIZE)
            a, b = uv[1]-uv[0], uv[2]-uv[0]; area = a[0]*b[1]-a[1]*b[0]
            if abs(area) < 1e-9 or (hi <= lo).any(): continue
            gx, gy = np.meshgrid(np.arange(lo[0], hi[0])-uv[0, 0], np.arange(lo[1], hi[1])-uv[0, 1]); s, r = (gx*b[1]-gy*b[0])/area, (gy*a[0]-gx*a[1])/area; e = 1e-4; ok = (s >= -e) & (r >= -e) & (s+r <= 1+e)
            if not ok.any(): continue
            y, x = np.nonzero(ok); s, r = s[ok][:, None], r[ok][:, None]; y, x = y+lo[1], x+lo[0]; at[y, x] = (q[0, :3]+(q[1, :3]-q[0, :3])*s+(q[2, :3]-q[0, :3])*r)*1000; face[y, x] = q[0, 3:6]+(q[1, 3:6]-q[0, 3:6])*s+(q[2, 3:6]-q[0, 3:6])*r; part[y, x] = i
            d1, d2 = q[1, :3]-q[0, :3], q[2, :3]-q[0, :3]; tx, ty = (d1*b[1]-d2*a[1])/area, (d2*a[0]-d1*b[0])/area; right[y, x] = tx/max(1e-12, np.linalg.norm(tx)); up[y, x] = ty/max(1e-12, np.linalg.norm(ty))
    face /= np.maximum(np.linalg.norm(face, axis=-1, keepdims=True), 1e-6); return at, face, right, up, part

def png16(path):
    b = open(path, "rb").read(); w, h, bits, kind = struct.unpack_from(">IIBB", b, 16); assert bits == 16 and kind == 2; o, data = 8, b""
    while o < len(b):
        n = struct.unpack_from(">I", b, o)[0]
        if b[o+4:o+8] == b"IDAT": data += b[o+8:o+8+n]
        o += 12+n
    rows = np.frombuffer(zlib.decompress(data), np.uint8).reshape(h, 1+w*6); assert not rows[:, 0].any(); return rows[:, 1:].copy().view(">u2").reshape(h, w, 3).astype(np.float32)/65535

def make(unit):
    u = UNITS[unit]; folder = os.path.join(ROOT, "assets", "model", u["folder"]); sheets = os.path.join(ROOT, "assets", "damage", "sheets", unit)
    parts = read_mesh(os.path.join(folder, u["mesh"])); names = [p[0] for p in parts]; at, face, right, up, part = spread_out(parts); on = part >= 0; r = np.random.default_rng(41)
    print(unit, "used", round(float(on.mean()), 3), flush=True); X, Z, Y = (at[..., i] for i in range(3)); back = Y > 0     # right, up, to the back
    finish = np.asarray(Image.open(os.path.join(folder, u["pictures"]+"_Finish.png")).convert("RGB"), np.float32)[::-1]/255; paint = finish[..., 0] > .5
    def grain(mm, squash=(1, 1, 1)):
        """Noise that lies in the device itself, so it runs on over edges and seams. Spread 1."""
        lo, hi = np.array([-132., -82, -16])*squash, np.array([132., 100, 16])*squash; n = np.ceil((hi-lo)/mm*1.6).astype(int)+3; cube = gaussian_filter(r.normal(size=n).astype(np.float32), .8, mode="wrap"); cube /= cube.std()
        return map_coordinates(cube, [(at[..., i]*squash[i]-lo[i])/mm*1.6 for i in range(3)], order=1, mode="nearest")
    # Edges: how far the surface around a place lies behind it.
    ys, xs = np.nonzero(on); pick = r.permutation(len(ys))[:420000]; pts, nor = at[ys, xs], face[ys, xs]; tree = cKDTree(pts[pick]); ask = np.nonzero(paint[ys, xs])[0]
    dist, near = tree.query(pts[ask], k=28, workers=4, distance_upper_bound=2.4); hit = np.isfinite(dist); near = np.where(hit, near, 0); away = pts[pick][near]-pts[ask][:, None]
    turned = (nor[pick][near]*nor[ask][:, None]).sum(-1); behind = -(away*nor[ask][:, None]).sum(-1); weight = np.exp(-(dist/1.1)**2)*hit*~((turned > .7) & (behind > .4*dist));     # not the shell that runs on under a plate
    bend = (np.clip(behind/np.maximum(dist, .15), -1, 1)*weight*(turned > -.6)).sum(1)/np.maximum(weight.sum(1), 1e-6)
    edge = np.zeros((SIZE, SIZE), np.float32); edge[ys[ask], xs[ask]] = np.clip(bend*3.2, 0, 1); print("  edges found", flush=True)
    fine, small, mid, wide = grain(.35), grain(1.1), grain(4), grain(18)
    corner = np.clip((np.abs(X)-78)/40, 0, 1)*np.clip((np.abs(Z)-40)/32, 0, 1); score = edge*(1+.60*corner)+(.13*small+.24*mid+.30*wide+.05*fine)*np.clip(edge*2.4, 0, 1)     # in patches: a rim that is bare all along looks drawn
    # Paint leaves in flakes, not as a stain.
    cells = pts[r.permutation(len(ys))[:90000]]; where = cKDTree(cells); painted = ys[ask], xs[ask]; warp = at[painted]+np.stack([fine[painted], small[painted], mid[painted]], -1)*.12; cell = where.query(warp, workers=4)[1]; s = score[painted]
    total, count = np.bincount(cell, s, len(cells)), np.bincount(cell, minlength=len(cells)); s = .4*s+.6*(total/np.maximum(count, 1))[cell]
    order = np.argsort(-s); place = np.empty(len(s)); place[order] = np.arange(len(s))/len(s); born = .10+.90*(place/u["share"])**(1/1.5); worn = np.full((SIZE, SIZE), 2., np.float32); worn[painted] = np.where((born < 1) & (s > .12), born, 2.)
    # ---- the sheets
    place_ = [(100-Z)*K-.5, (X+130)*K-.5]
    def both(name, ch, order=1, wide_=False):
        out = np.zeros((SIZE, SIZE), np.float32)
        for side, m in (("front", ~back & on), ("back", back & on)):
            f = os.path.join(sheets, f"case_{side}{name}.png"); a = png16(f)[..., ch] if wide_ else np.asarray(Image.open(f).convert("RGB"))[..., ch].astype(np.float32)/255; out[m] = map_coordinates(a, [c[m] for c in place_], order=order, mode="constant")
        return out
    def marks(name, ch=0, least=2):
        out = np.zeros((SIZE, SIZE), np.uint8)
        for k, (side, m) in enumerate((("front", ~back & on), ("back", back & on))):
            f = os.path.join(sheets, f"case_{side}{name}.png"); a = (png16(f)[..., ch] < .998) if name in ("_shape", "_dent") else np.asarray(Image.open(f).convert("RGB"))[..., ch] > least; l, n = label(a, np.ones((3, 3))); zoom = a.shape[1]/W; d, i = edt(l == 0, return_indices=True); l = np.where(d < 14*zoom, l[i[0], i[1]], 0)
            out[m] = map_coordinates(((l*37+k*101) % 255+1)*(l > 0), [c[m]*zoom for c in place_], order=0, mode="constant")
        return out
    layout = __import__("json").load(open(os.path.join(folder, "layout.json")))["screen"]; pane = (np.abs(X-layout["x"]*1000) < layout["w"]*500+.4) & (np.abs(Z-layout["y"]*1000) < layout["h"]*500+.4) & (face[..., 2] < -.5)
    slot = (np.abs(X) < 60) & (Z > -51) & (Z < -9); inside = slot & back & (Y < 9.7) | (np.array([n == "Cover" for n in names]+[False])[part] & (face[..., 2] < .3) & (Y < 10.6)); still = np.array([n in ("LedRed", "LedGreen", "Flash", "Camera") for n in names]+[True])[part]
    open_ = on & ~pane & ~inside & ~still; hard, soft = open_ & paint, open_ & ~paint; near = open_ & (np.abs(Y) > 6+.8*mid+.4*small); worn[~hard] = 2
    never = lambda b: np.where(b > .997, 2., b); layers = []; region = where_region = (cKDTree(r.uniform((-130, -80, -14), (130, 80, 14), (90, 3))).query(at.reshape(-1, 3), workers=4)[1].reshape(SIZE, SIZE)+1).astype(np.uint8)
    grit = np.clip(64+24*(.6*fine+.5*grain(.5, (.12, 1, 1))), 0, 127); lo = [both("_loss", i, 0 if unit == "pda" else 1) for i in range(2)]
    if unit == "pda": chip = never(lo[1]); chip[lo[1] <= 0] = 2; chip_mark = marks("_shape", 2)
    else: chip = np.where(lo[0] > .30, lo[1]+(1.02-lo[0])/.62/9, 2.); chip_mark = marks("_loss", 0)
    chip = np.where(near & (hard | soft), chip, 2.); first = chip < worn; layers.append((np.where(first, 128+grit, grit), np.full((SIZE, SIZE), 255.), np.minimum(chip, worn), np.where(first, np.maximum(chip_mark, 1), region)))
    crack, crack_born, crack_mark = both("", 0), never(both("", 1, 0)), marks("")
    lip = both("", 2) if unit == "pda" else np.clip(np.roll(crack, 0)*0+both_shifted(sheets, X, Z+.32, back, on)-crack, 0, 1)*.7
    crack, lip = crack*(near & hard), lip*(near & hard)
    if unit == "pda": hole = never(both("_shape", 0, 0, True)); hole[hole <= 0] = 2; deep = near & (hard | soft) & (hole < 1); crack = np.where(deep, 1, crack); crack_born = np.where(deep, hole, crack_born); crack_mark = np.where(deep, np.maximum(chip_mark, 1), crack_mark)
    else: cut = both("_rub", 0)*(near & soft); crack = np.where(cut > crack, cut, crack); crack_born = np.where(cut > 0, never(both("_rub", 1, 0)), crack_born); crack_mark = np.where(cut > 0, marks("_rub"), crack_mark)
    # Paint does not end at a crack like cut paper: small flakes are gone on both sides of it.
    main = crack > .5; far, i = edt(~main, return_indices=True); far = np.where(near & hard, far*.36, 9); flake = np.clip((.42+.42*small+.30*fine+.25*mid-far)/.35, 0, 1)*(far < 1.6)*(crack < .5); take = flake > lip
    lip = np.maximum(lip, flake*.9); crack_born = np.where(take, crack_born[i[0], i[1]], crack_born); crack_mark = np.where(take, crack_mark[i[0], i[1]], crack_mark)
    layers.append((crack*255, lip*255, np.where((crack > .02) | (lip > .02), crack_born, 2.), crack_mark))
    scratch = both("_scratch", 0)*near; bare = both("_scratch", 2) if unit == "pda" else np.clip(both("_scratch", 0)*.8-.25, 0, 1); layers.append((scratch*255, np.clip(np.rint(bare*127), 0, 127)+128*soft, np.where(scratch > .03, never(both("_scratch", 1, 0)), 2.), marks("_scratch")))
    # Dents: a height on the sheet becomes a slope in the picture's own directions.
    name, ch, when = ("_shape", 1, 2) if unit == "pda" else ("_dent", 0, 1); slopes = []
    for axis in (1, 0):
        out = np.zeros((SIZE, SIZE), np.float32)
        for side, m in (("front", ~back & on), ("back", back & on)):
            h = png16(os.path.join(sheets, f"case_{side}{name}.png"))[..., ch]
            if h.shape != (H, W): h = np.asarray(Image.fromarray(h).resize((W, H), Image.BICUBIC))
            h = (h-.5)*4 if unit == "pda" else -(h-.5)*2.6; g = np.gradient(gaussian_filter(h, 1.2), 1/K, axis=axis)*(1 if axis else -1); out[m] = map_coordinates(g, [c[m] for c in place_], order=1)
        slopes.append(out)
    birth = both(name, when, 0, True) if unit == "pda" else both_small(sheets, X, Z, back, on, when); dx, dy = (-(slopes[0]*ways[..., 0]+slopes[1]*ways[..., 1]) for ways in (right, up)); dents = near & hard & (np.hypot(dx, dy) > .02) & (birth > 0)
    layers.append((np.where(dents, np.clip(128+dx*85, 1, 255), 128), np.where(dents, np.clip(128+dy*85, 1, 255), 128), np.where(dents, never(birth), 2.), marks(name, when)))
    rust = both("_rust", 0)*(near & hard); fleck = np.clip(.5+.22*fine+.18*small, 0, 1); layers.append((np.clip(rust*(.55+.9*fleck), 0, 1)*255, fleck*255, np.where(rust > .03, never(both("_rust", 1, 0)), 2.), marks("_rust")))
    # ---- what is beside a used place in the picture has to look like it: smaller pictures and soft edges mix them
    d, i = edt(~on, return_indices=True); fill = (d > 0) & (d < 7); out = b""
    done = []
    for a, b, born, mark in layers:
        q = np.stack([np.clip(np.rint(a), 0, 255), np.clip(np.rint(b), 0, 255), np.where(born >= 1, 255, np.clip(np.rint(born*255), 1, 254)), mark], -1).astype(np.uint8); q[q[..., 3] == 0, 3] = 1; q[fill] = q[i[0][fill], i[1][fill]]; q[(d >= 7)] = (0, 0, 255, 1); done.append(q)
    print("  bare at 0.25 .5 .75 1:", [round(float((done[0][..., 2][hard] <= w*255).mean()), 3) for w in (.25, .5, .75, .99)], " marks", [len(np.unique(q[..., 3][q[..., 2] < 255])) for q in done])
    size = SIZE; levels = 0
    while size >= 64:
        for n, q in enumerate(done):
            b = q.reshape(size//4, 4, size//4, 4, 4).transpose(0, 2, 1, 3, 4).reshape(-1, 16, 4); some = np.nonzero((b[..., 2] < 255).any(1))[0]; out += struct.pack("<i", len(some))+some.astype("<i4").tobytes()+b[some].transpose(2, 0, 1).tobytes()
        levels += 1; size //= 2; small_ = []
        for n, q in enumerate(done):          # half the size: the four points mixed; the birth and the mark are those of the strongest
            f = q.reshape(size, 2, size, 2, 4).transpose(0, 2, 1, 3, 4).reshape(size, size, 4, 4).astype(np.float32); there = f[..., 2] < 255; share = there.mean(-1)
            force = np.where(there, np.abs(f[..., 0]-128)+np.abs(f[..., 1]-128)+1 if n == 3 else f[..., 1 if n == 0 else 0]+1, -1); best = force.argmax(-1)[..., None]; m = np.empty((size, size, 4), np.float32)
            for c in (0, 1): v = np.where(there, f[..., c], 128 if n == 3 else 0); m[..., c] = v.mean(-1)
            if n in (0, 2): m[..., n//2] = np.take_along_axis(f[..., n//2], best, -1)[..., 0]
            m[..., 2:] = np.take_along_axis(f[..., 2:], best[..., None], 2)[:, :, 0]; m[..., 2] = np.where(there.any(-1), m[..., 2], 255); small_.append(np.rint(m).astype(np.uint8))
        done = small_
    z = zlib.compressobj(9, zlib.DEFLATED, -15); packed = z.compress(out)+z.flush(); path = os.path.join(ROOT, "assets", "damage", f"case_{unit}.bin"); open(path, "wb").write(packed); print(" ", os.path.basename(path), len(packed), "of", len(out), levels, "sizes")

def both_shifted(sheets, X, Z, back, on):
    out = np.zeros(X.shape, np.float32)
    for side, m in (("front", ~back & on), ("back", back & on)): out[m] = map_coordinates(np.asarray(Image.open(os.path.join(sheets, f"case_{side}.png")).convert("RGB"))[..., 0].astype(np.float32)/255, [((100-Z)*K-.5)[m], ((X+130)*K-.5)[m]], order=1)
    return out

def both_small(sheets, X, Z, back, on, ch):
    """The dents of the v2 are on a sheet a third as fine."""
    out = np.zeros(X.shape, np.float32)
    for side, m in (("front", ~back & on), ("back", back & on)): a = png16(os.path.join(sheets, f"case_{side}_dent.png"))[..., ch]; k = a.shape[1]/260; out[m] = map_coordinates(a, [((100-Z)*k-.5)[m], ((X+130)*k-.5)[m]], order=0)
    return out

if __name__ == "__main__":
    for name in sys.argv[1:] or list(UNITS): make(name)
