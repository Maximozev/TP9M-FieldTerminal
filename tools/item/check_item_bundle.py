"""Reads a bundle of make_item_bundle.py back, checks it against the installed game and draws the icon's view.

    python -I tools/item/check_item_bundle.py <bundle> --game <SPT folder> [--unitypy <folder>] [--picture icon.png]"""
import argparse, hashlib, math, pathlib, struct, sys, zlib
arguments = argparse.ArgumentParser(); arguments.add_argument("bundle"); arguments.add_argument("--game", required=True); arguments.add_argument("--unitypy"); arguments.add_argument("--picture"); arguments.add_argument("--device", choices=("pda", "rugged", "snake", "blocks", "thermal"), default="pda"); arguments.add_argument("--model", help="folder with the mesh and the packed pictures")
options = arguments.parse_args()
MESH, PICTURES, BUILD = {"pda": ("pda.mesh", "T_PDA_", "build"), "rugged": ("rugged.mesh", "T_Rugged_", "build_rugged"), **{d: (f"pda_usb_{d}.mesh", f"T_PDA_Usb{d.title()}_", "build") for d in ("snake", "blocks", "thermal")}}[options.device]
if options.unitypy: sys.path.insert(0, options.unitypy)
import numpy as np
import UnityPy
from UnityPy.helpers.MeshHelper import MeshHandler
from PIL import Image

wrong = []
def expect(ok, text): print(("ok    " if ok else "WRONG ") + text); ok or wrong.append(text)
windows = pathlib.Path(options.game) / "EscapeFromTarkov_Data/StreamingAssets/Windows"
env = UnityPy.load(options.bundle); file = env.assets[0]
layout = UnityPy.load(str(windows / "assets/content/items/barter/item_barter_electr_lcd/item_barter_electr_lcd_clean.bundle")).assets[0]
expect(file.unity_version == layout.unity_version, f"made for Unity {file.unity_version}, the game's own items are {layout.unity_version}")
expect([n for n in env.file.files] == [file.name] and file.name != layout.name, f"one inner file with its own name: {file.name}")
trees = {i: (o.type.name, o.read_typetree()) for i, o in file.objects.items()}
kinds = {}
for i, (kind, tree) in trees.items(): kinds.setdefault(kind, []).append((i, tree))
print("      " + ", ".join(f"{len(v)} {k}" for k, v in sorted(kinds.items())))

shaders = UnityPy.load(str(windows / "shaders")).assets[0]
def walk(value, path=""):
    if isinstance(value, dict):
        if set(value) == {"m_FileID", "m_PathID"}: yield path, value["m_FileID"], value["m_PathID"]
        else:
            for k, v in value.items(): yield from walk(v, f"{path}.{k}")
    elif isinstance(value, (list, tuple)) and len(value) < 5000:
        for v in value: yield from walk(v, path)
loose = [f"{kind}{path}" for kind, tree in trees.values() for path, where, to in walk(tree) if to and not (where == 0 and to in trees or where == 1 and to in shaders.objects)]
expect(not loose, f"everything that is referred to exists {loose}")
expect([e.path for e in file.externals] == [f"archive:/{shaders.name}/{shaders.name}"], f"needs only the game's shaders: {[e.path for e in file.externals]}")
material = kinds["Material"][0][1]; shader = shaders.objects[material["m_Shader"]["m_PathID"]].read_typetree()["m_ParsedForm"]
expect(shader["m_Name"] == "p0/Reflective/Bumped Specular SMap", f"shader {shader['m_Name']}")
expect(dict(material["m_SavedProperties"]["m_Floats"])["_StencilType"] == 1, "it has the mark of the game's items, so no snow lies on it")
known = {p["m_Name"] for p in shader["m_PropInfo"]["m_Props"]}
saved = material["m_SavedProperties"]; used = [k for group in ("m_TexEnvs", "m_Floats", "m_Colors") for k, _ in saved[group]]
expect(all(k in known for k in ("_MainTex", "_BumpMap", "_SpecMap", "_Color", "_Glossness", "_Specularness", "_SpecVals", "_DefVals", "_ReflectColor", "_StencilType")), f"the shader knows what the model needs; it ignores {[k for k in used if k not in known]}")
script = kinds["MonoScript"][0][1]; own = [o for o in layout.objects.values() if o.type.name == "MonoScript"][0].read_typetree()
expect(script == own and script["m_ClassName"] == "PreviewPivot", "PreviewPivot is the same script as in the game's own item")
index = {i: file.types[o.type_id].script_type_index for i, o in file.objects.items() if o.type.name == "MonoBehaviour"}
expect(all(file.script_types[s].local_identifier_in_file == kinds["MonoScript"][0][0] for s in index.values()), "the component finds its script")
bundle = kinds["AssetBundle"][0][1]
expect(sorted(p["m_PathID"] for p in bundle["m_PreloadTable"] if p["m_FileID"] == 0) == sorted(i for i in trees if i != 1), "all objects are in the preload table")
roots = [t["m_GameObject"]["m_PathID"] for _, t in kinds["Transform"] if not t["m_Father"]["m_PathID"]]
expect([a["asset"]["m_PathID"] for _, a in bundle["m_Container"]] == roots, f"the prefab is the root: {bundle['m_Container'][0][0]}, bundle {bundle['m_AssetBundleName']}")
raw = pathlib.Path(options.bundle).read_bytes(); plain = env.file.save(packer="none")
strange = [t["m_Name"] for o in layout.objects.values() for t in [o.read_typetree()] if t.get("m_Name") and t["m_Name"] not in ("PreviewPivot",) and t["m_Name"].encode() in plain]
expect(not strange, f"nothing of the layout item is left {strange}")

reader = next(o for o in file.objects.values() if o.type.name == "Mesh"); tree = kinds["Mesh"][0][1]
handler = MeshHandler(reader.read()); handler.process(); v, n, uv, tan = (np.array(a, float) for a in (handler.m_Vertices, handler.m_Normals, handler.m_UV0, handler.m_Tangents)); n = n[:, :3]; t = np.array(handler.m_IndexBuffer).reshape(-1, 3)
low, high = v.min(0), v.max(0); box = tree["m_LocalAABB"]; middle, half = (np.array([box[k][a] for a in "xyz"]) for k in ("m_Center", "m_Extent"))
expect(np.allclose(middle - half, low, atol=1e-6) and np.allclose(middle + half, high, atol=1e-6), f"size {np.round((high - low) * 100, 2)} cm, centre {np.round(middle * 100, 2)} cm")
expect(t.max() < len(v) and np.isfinite(np.concatenate([v, n, uv, tan], 1)).all(), f"{len(v)} points, {len(t)} triangles")
expect(np.allclose(np.linalg.norm(n, axis=1), 1, atol=.01) and np.allclose(np.linalg.norm(tan[:, :3], axis=1), 1, atol=.01), "normals and tangents have length 1")
a, b, c = v[t[:, 0]], v[t[:, 1]], v[t[:, 2]]; face = np.cross(b - a, c - a); share = (np.einsum("ij,ij->i", face, n[t].sum(1)) > 0).mean()
expect(share > .995, f"{share:.2%} of the triangles face outwards")
print("      leftovers to look at:", {k: x for k, x in tree.items() if k in ("m_MeshLodInfo", "m_MeshMetrics[0]", "m_MeshMetrics[1]", "m_CookingOptions", "m_MeshUsageFlags", "m_KeepVertices", "m_StreamData")})
pictures = {o.read_typetree()["m_Name"]: o.read() for o in file.objects.values() if o.type.name == "Texture2D"}
for name, p in pictures.items(): print(f"      {name}: {p.m_Width}x{p.m_Height}, format {p.m_TextureFormat}, {p.m_MipCount} sizes, colour space {p.m_ColorSpace}")

# Is it our own model? The same points, faces and pictures as in the build folder, turned with the front to +z.
model = pathlib.Path(options.model) if options.model else pathlib.Path(__file__).resolve().parents[2] / "assets/model" / BUILD
data, at, ours, faces, names = (model / MESH).read_bytes(), 4, [], [], []
if options.device not in ("pda", "rugged"): data = struct.pack("<ii5s3f", 1, 5, b"Drive", 0, 0, 0) + data
for _ in range(struct.unpack_from("<i", data)[0]):
    length = struct.unpack_from("<i", data, at)[0]; at += 4; names.append(data[at:at + length].decode()); at += length; pivot = np.frombuffer(data, "<f4", 3, at); at += 12
    count, corners = struct.unpack_from("<ii", data, at); at += 8; q = np.frombuffer(data, "<f4", count * 8, at).reshape(count, 8).copy(); at += count * 32; q[:, :3] += pivot
    faces.append(np.frombuffer(data, "<u2", corners, at).astype(int).reshape(-1, 3) + sum(map(len, ours))); at += corners * 2; ours.append(q)
ours, faces = np.concatenate(ours), np.concatenate(faces); ours[:, [0, 2, 3, 5]] *= -1; extra = len(v) - len(ours)
expect(np.array_equal(ours[:, :6].astype("<f4"), np.concatenate([v, n], 1)[:len(ours)].astype("<f4")) and np.array_equal(ours[:, 6:], uv[:len(ours)].astype("<f4")), f"all {len(ours)} points of {MESH} ({', '.join(names)}), unchanged; {extra} more for the dark display")
expect(len(t) == len(faces) and np.allclose(ours[faces][:, :, :3], v[t], atol=1e-7), f"all {len(faces)} triangles of {MESH}")
expect(np.allclose((ours[:, :3].min(0) + ours[:, :3].max(0)) / 2, middle, atol=1e-6) and np.allclose([kinds["BoxCollider"][0][1]["m_Size"][a] for a in "xyz"], high - low, atol=1e-6)
       and np.allclose([kinds["MonoBehaviour"][0][1]["pivotPosition"][a] for a in "xyz"], middle, atol=1e-6), "collider and pivot fit the case")
for name in (PICTURES + "DiffuseSpec", PICTURES + "NormalPacked", PICTURES + "Gloss"):
    packed = (model / f"{name}.tex").read_bytes(); own = zlib.decompress(packed[16:], -15); inside = next(x["image data"] for _, x in kinds["Texture2D"] if x["m_Name"] == name)
    step = 8 if name.endswith("Gloss") else 16; dark = max(1, struct.unpack_from("<i", packed)[0] // 1024) ** 2 if not name.endswith("NormalPacked") else 0; changed = [k for k in range(0, len(own), step) if own[k:k + step] != bytes(inside[k:k + step])]
    expect(len(own) == len(inside) and len(changed) <= dark, f"{name} is ours: sha1 {hashlib.sha1(own).hexdigest()[:12]}, in the bundle {hashlib.sha1(bytes(inside)).hexdigest()[:12]}, {len(changed)} of {len(own) // step} blocks differ (dark display)")
preview = kinds["MonoBehaviour"][0][1]; icon = preview["Icon"]

def turn(q):
    x, y, z, w = (q[k] for k in "xyzw")
    return np.array([[1-2*(y*y+z*z), 2*(x*y-z*w), 2*(x*z+y*w)], [2*(x*y+z*w), 1-2*(x*x+z*z), 2*(y*z-x*w)], [2*(x*z-y*w), 2*(y*z+x*w), 1-2*(x*x+y*y)]])

def draw(path, size=900):
    r = turn(icon["rotation"]); p = (v - middle) @ r.T; m = n @ r.T; colour = np.asarray(pictures[PICTURES + "DiffuseSpec"].image.convert("RGB"), float) / 255
    far = np.linalg.norm(half) / math.tan(math.radians(icon["perspective"] / 2)) * icon["boundsScale"]; k = 1 / math.tan(math.radians(icon["perspective"] / 2)) * size / 2
    z = p[:, 2] + far; s = np.stack([size / 2 + p[:, 0] / z * k, size / 2 - p[:, 1] / z * k], 1); depth = np.full((size, size), 1e9); picture = np.full((size, size, 3), (.1, .11, .12))
    sun = [np.array(d) / np.linalg.norm(d) for d in ((-.45, .7, -.55), (.7, .3, -.6))]
    for tri in t:
        q = s[tri]; area = (q[1, 0]-q[0, 0])*(q[2, 1]-q[0, 1]) - (q[1, 1]-q[0, 1])*(q[2, 0]-q[0, 0])
        if area <= 0: continue
        x0, y0 = np.maximum(np.floor(q.min(0)).astype(int), 0); x1, y1 = np.minimum(np.ceil(q.max(0)).astype(int), size - 1)
        if x1 < x0 or y1 < y0: continue
        gx, gy = np.meshgrid(np.arange(x0, x1 + 1) + .5, np.arange(y0, y1 + 1) + .5)
        w1 = ((gx-q[0, 0])*(q[2, 1]-q[0, 1]) - (gy-q[0, 1])*(q[2, 0]-q[0, 0])) / area; w2 = ((q[1, 0]-q[0, 0])*(gy-q[0, 1]) - (q[1, 1]-q[0, 1])*(gx-q[0, 0])) / area; w0 = 1 - w1 - w2
        inside = (w0 >= -1e-6) & (w1 >= -1e-6) & (w2 >= -1e-6); d = w0*z[tri[0]] + w1*z[tri[1]] + w2*z[tri[2]]; part = depth[y0:y1+1, x0:x1+1]; hit = inside & (d < part)
        if not hit.any(): continue
        part[hit] = d[hit]; w = np.stack([w0[hit], w1[hit], w2[hit]], 1); at = w @ uv[tri]; h, wd = colour.shape[:2]
        c = colour[((1 - at[:, 1]) % 1 * h).astype(int) % h, (at[:, 0] % 1 * wd).astype(int) % wd]; nn = w @ m[tri]; nn /= np.linalg.norm(nn, axis=1, keepdims=True) + 1e-9
        picture[y0:y1+1, x0:x1+1][hit] = (c ** 2.2 * (.35 + 1.3 * np.maximum(nn @ sun[0], 0) + .7 * np.maximum(nn @ sun[1], 0))[:, None]).clip(0, 1) ** (1/2.2)
    Image.fromarray((picture * 255).astype(np.uint8)).save(path); print(f"      drawn: {path}")
if options.picture: draw(options.picture)
sys.exit(f"{len(wrong)} wrong" if wrong else 0)
