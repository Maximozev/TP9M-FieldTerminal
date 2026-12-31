"""Makes the bundle with the inventory model of a PDA, without the Unity editor.

    python -I tools/item/make_item_bundle.py --game <SPT folder> [--unitypy <folder with UnityPy 1.25.4 or newer>] [--device rugged | snake | blocks | thermal]

A bundle has to be written the way the game's own version of Unity reads it. So a small item of the installed game is opened for
its layout, everything in it is replaced by our model, pictures and names, and nothing of its content is kept.
Run it after the build scripts, split_keys.py and pack_textures.py. Everything is written the same way each time."""
import argparse, hashlib, json, math, os, pathlib, struct, sys, zlib

arguments = argparse.ArgumentParser()
arguments.add_argument("--game", required=True, help="SPT folder of the game version the bundle is for")
arguments.add_argument("--device", choices=("pda", "rugged", "snake", "blocks", "thermal"), default="pda", help="the first PDA, the PDA-7M2, or a USB drive")
arguments.add_argument("--unitypy", help="folder that holds UnityPy, when it is not installed")
arguments.add_argument("--model", help="folder with the mesh and the packed pictures")
arguments.add_argument("--out", help="where the bundle goes")
options = arguments.parse_args()
if options.unitypy: sys.path.insert(0, options.unitypy)
import numpy as np
import UnityPy
from UnityPy.enums import ArchiveFlags

root = pathlib.Path(__file__).resolve().parents[2]
model = pathlib.Path(options.model) if options.model else root / "assets/model" / dict(rugged="build_rugged").get(options.device, "build")
MESH, PICTURES, NAME = dict(pda=("pda.mesh", "T_PDA", "item_fieldterminal"), rugged=("rugged.mesh", "T_Rugged", "item_fieldterminal_v2"), 
    **{d: (f"pda_usb_{d}.mesh", f"T_PDA_Usb{d.title()}", f"item_fieldterminal_{d}") for d in ("snake", "blocks", "thermal")})[options.device]
HAS_SCREEN = options.device in ("pda", "rugged")
KEY = f"assets/content/items/fieldterminal/{NAME}.bundle"
out = pathlib.Path(options.out) if options.out else root / "src/FieldTerminal.Server/bundles" / KEY
ASSET = f"Assets/FieldTerminal/{NAME}.prefab"
SHADER = "p0/Reflective/Bumped Specular SMap"
windows = pathlib.Path(options.game) / "EscapeFromTarkov_Data/StreamingAssets/Windows"
LAYOUT = windows / "assets/content/items/barter/item_barter_electr_lcd/item_barter_electr_lcd_clean.bundle"


# The model: all parts at rest, the battery cover closed. The mod holds the PDA with its screen towards -z, an item shows its front at +z.
def read_model(path):
    data, at = path.read_bytes(), 4
    # The USB drives have one part, and their files only its numbers.
    if not HAS_SCREEN: data = struct.pack("<ii5s3f", 1, 5, b"Drive", 0, 0, 0) + data
    points, corners, names, count = [], [], [], 0
    for _ in range(struct.unpack_from("<i", data)[0]):
        length = struct.unpack_from("<i", data, at)[0]; at += 4
        names.append(data[at:at + length].decode()); at += length
        pivot = np.frombuffer(data, "<f4", 3, at); at += 12
        n, m = struct.unpack_from("<ii", data, at); at += 8
        p = np.frombuffer(data, "<f4", n * 8, at).reshape(n, 8).copy(); at += n * 32
        c = np.frombuffer(data, "<u2", m, at).astype(np.int64); at += m * 2
        p[:, :3] += pivot
        points.append(p); corners.append(c + count); count += n
    if at != len(data): sys.exit(f"{path} has {len(data) - at} bytes that were not understood")
    p = np.concatenate(points); p[:, [0, 2, 3, 5]] *= -1
    return names, p, np.concatenate(corners)


def tangents(p, corners):
    """Like Mesh.RecalculateTangents, which the mod uses for the model in the hands."""
    t = corners.reshape(-1, 3); v, n, uv = p[:, :3].astype(float), p[:, 3:6].astype(float), p[:, 6:8].astype(float)
    a, b = v[t[:, 1]] - v[t[:, 0]], v[t[:, 2]] - v[t[:, 0]]; s, q = uv[t[:, 1]] - uv[t[:, 0]], uv[t[:, 2]] - uv[t[:, 0]]
    d = s[:, 0] * q[:, 1] - q[:, 0] * s[:, 1]; r = np.where(abs(d) > 1e-14, 1 / np.where(d == 0, 1, d), 0)[:, None]
    along, across = (a * q[:, 1:] - b * s[:, 1:]) * r, (b * s[:, :1] - a * q[:, :1]) * r
    x, y = np.zeros_like(v), np.zeros_like(v)
    for k in range(3): np.add.at(x, t[:, k], along); np.add.at(y, t[:, k], across)
    x -= n * (n * x).sum(1, keepdims=True); size = np.linalg.norm(x, axis=1, keepdims=True)
    other = np.cross(n, np.where(abs(n[:, 1:2]) < .9, [[0, 1, 0]], [[1, 0, 0]])); other /= np.linalg.norm(other, axis=1, keepdims=True)
    x = np.where(size > 1e-12, x / np.maximum(size, 1e-12), other)
    return np.concatenate([x, np.where((np.cross(n, x) * y).sum(1, keepdims=True) < 0, -1., 1.)], 1).astype("<f4")


def picture(name):
    """What pack_textures.py wrote: DXT1 or DXT5 with all smaller sizes, already the right way up."""
    data = (model / f"{name}.tex").read_bytes(); width, height, alpha, size = struct.unpack_from("<4i", data)
    pixels = zlib.decompress(data[16:], -15)
    if len(pixels) != size: sys.exit(f"{name}.tex is damaged")
    return width, height, 12 if alpha else 10, pixels


def touches(faces, low, high):
    """Whether any of the triangles reaches into the box."""
    faces = faces[((faces.max(1) > low) & (faces.min(1) < high)).all(1)]; box = np.array([(low[0], low[1]), (high[0], low[1]), (high[0], high[1]), (low[0], high[1])])
    for face in faces:
        apart = False
        for k in range(3):
            edge = face[(k + 1) % 3] - face[k]; side = np.array((-edge[1], edge[0])); f, b = face @ side, box @ side
            apart |= f.max() <= b.min() or b.max() <= f.min()
        if not apart: return True
    return False


def dark_glass(p, corners):
    """In the hands a live screen covers the display, so in the picture it is only a speck of grain. The item shows the display itself:
    its faces all take one point in the middle of that speck, and fill() makes that point dark glass."""
    screen = json.loads((model / "layout.json").read_text("utf-8"))["screen"]
    t = corners.reshape(-1, 3); c = p[t][:, :, :3]; front = p[t][:, :, 5].min(1) > .99
    within = front & (abs(c[:, :, 0] + screen["x"]) < screen["w"] / 2 + .004).all(1) & (abs(c[:, :, 1] - screen["y"]) < screen["h"] / 2 + .004).all(1)
    area = np.where(within, np.linalg.norm(np.cross(c[:, 1] - c[:, 0], c[:, 2] - c[:, 0]), axis=1) / 2, 0); plane = c[area > 1e-3, 0, 2].max()  # the frontmost of several layers
    glass = within & (abs(c[:, :, 2] - plane) < 5e-5).all(1)
    if not .9 < area[glass].sum() / (screen["w"] * screen["h"]) < 1.1: sys.exit(f"The display was not found: {area[glass].sum() * 1e4:.1f} square cm")
    # The tile of 8 by 8 points nearest to the speck's middle that no other face's picture touches.
    # Counted in points of a picture with 2048. In a larger one the tile has as many times more of them.
    width = 2048; middle = p[t[glass]][:, :, 6:].reshape(-1, 2); middle = (middle.min(0) + middle.max(0)) / 2 * width; others = p[t[~glass]][:, :, 6:] * width
    base = np.round(middle / 8 - .5).astype(int); tiles = sorted(((x, y) for x in range(-2, 3) for y in range(-2, 3)), key=lambda e: np.abs((base + e) * 8 + 4 - middle).max())
    free = next((base + e for e in tiles if np.abs((base + e) * 8 + 4 - middle).max() < 8 and not touches(others, (base + e) * 8 - .5, (base + e) * 8 + 8.5)), None)
    if free is None: sys.exit("The display's place in the picture is too small to hold dark glass")
    left, top = (int(e) * 8 for e in free)
    own, back = np.unique(t[glass], return_inverse=True); extra = p[own].copy(); extra[:, 6:] = (left + 4) / width, (top + 4) / width
    t = t.copy(); t[glass] = back.reshape(-1, 3) + len(p)
    return np.concatenate([p, extra]), t.reshape(-1), (left / width, top / width)


def fill(pixels, width, kind, spot, colour, alpha=255):
    """Writes one colour over the speck in the largest size: 8 by 8 points of a picture with 2048, 4 by 4 of one with 1024, 16 by 16 of one with 4096."""
    step = 16 if kind == 12 else 8; blocks = max(1, width // 1024); r, g, b = colour
    block = struct.pack("<HHI", *[(r * 31 // 255 << 11) | (g * 63 // 255 << 5) | b * 31 // 255] * 2, 0)
    if kind == 12: block = bytes([alpha, alpha]) + bytes(6) + block
    pixels = bytearray(pixels)
    for y in range(blocks):
        for x in range(blocks):
            at = ((round(spot[1] * width) // 4 + y) * (width // 4) + round(spot[0] * width) // 4 + x) * step; pixels[at:at + step] = block
    return bytes(pixels)


def around(x, y):
    """Unity's Quaternion.Euler(x, 0, 0) * Quaternion.Euler(0, y, 0)."""
    x, y = math.radians(x) / 2, math.radians(y) / 2
    return dict(x=math.sin(x) * math.cos(y), y=math.cos(x) * math.sin(y), z=math.sin(x) * math.sin(y), w=math.cos(x) * math.cos(y))


def rolled(q, by):
    """The same, turned in the picture: a long thing fills its square better from corner to corner."""
    s, c = math.sin(math.radians(by) / 2), math.cos(math.radians(by) / 2)
    return dict(x=c * q["x"] - s * q["y"], y=c * q["y"] + s * q["x"], z=c * q["z"] + s * q["w"], w=c * q["w"] - s * q["z"])


names, p, corners = read_model(model / MESH)
if HAS_SCREEN: p, corners, spot = dark_glass(p, corners)
if len(p) > 65535: sys.exit("Too many points for one part")
low, high = p[:, :3].min(0).astype(float), p[:, :3].max(0).astype(float)
xyz = lambda v: dict(zip("xyz", map(float, v)))
centre, size = xyz((low + high) / 2), xyz(high - low)
box = dict(m_Center=centre, m_Extent=xyz((high - low) / 2))
vertices = np.concatenate([p[:, :6], tangents(p, corners), p[:, 6:8]], 1).astype("<f4").tobytes()

env = UnityPy.load(str(LAYOUT)); bundle = env.file; file = env.assets[0]
shaders = UnityPy.load(str(windows / "shaders")); shader = None
for o in shaders.objects:
    if o.type.name == "Shader" and o.read_typetree()["m_ParsedForm"]["m_Name"] == SHADER: shader = o.path_id
if shader is None: sys.exit(f"{SHADER} is not in the game's shaders")
cab_of_shaders = shaders.assets[0].name

# One object of each kind is kept for its layout, two of those that the prefab has twice.
kinds = {}
for o in file.objects.values(): kinds.setdefault(o.type.name, []).append(o)
want = dict(GameObject=["root", "part"], Transform=["root place", "part place"], MonoScript=["script"], MonoBehaviour=["preview"], MeshFilter=["filter"],
            MeshRenderer=["renderer"], BoxCollider=["collider"], Mesh=["mesh"], Material=["material"], Texture2D=["colour", "normal", "gloss"], AssetBundle=["bundle"])
ids, chosen = {}, {}
for kind, uses in want.items():
    if len(kinds.get(kind, [])) < len(uses): sys.exit(f"{LAYOUT.name} has too few of {kind}")
    for o, use in zip(sorted(kinds[kind], key=lambda o: o.path_id), uses):
        ids[use] = 1 if kind == "AssetBundle" else struct.unpack("<q", hashlib.md5(f"{NAME} {use}".encode()).digest()[:8])[0]
        chosen[use] = o
file.externals[:] = [e for e in file.externals if cab_of_shaders in e.path]
if len(file.externals) != 1: sys.exit("The layout item does not use the game's shaders")
here = lambda use: dict(m_FileID=0, m_PathID=ids[use])
nothing = dict(m_FileID=0, m_PathID=0)
place = dict(m_LocalRotation=dict(x=0., y=0., z=0., w=1.), m_LocalPosition=xyz((0, 0, 0)), m_LocalScale=xyz((1, 1, 1)))
parts = lambda *uses: [dict(component=here(u)) for u in uses]
colour = lambda r, g, b, a: dict(r=float(r), g=float(g), b=float(b), a=float(a))
texture = lambda use: dict(m_Texture=here(use) if use else nothing, m_Scale=dict(x=1., y=1.), m_Offset=dict(x=0., y=0.))
channel = lambda offset, count: dict(stream=0, offset=offset, format=0, dimension=count)

pictures = dict(colour=PICTURES + "_DiffuseSpec", normal=PICTURES + "_NormalPacked", gloss=PICTURES + "_Gloss")
changes = {
    "root": dict(m_Component=parts("root place", "preview"), m_Layer=0, m_Name=NAME, m_Tag=0, m_IsActive=True),
    "part": dict(m_Component=parts("part place", "filter", "renderer", "collider"), m_Layer=0, m_Name="PDA", m_Tag=0, m_IsActive=True),
    "root place": dict(place, m_GameObject=here("root"), m_Children=[here("part place")], m_Father=nothing),
    "part place": dict(place, m_GameObject=here("part"), m_Children=[], m_Father=here("root place")),
    "script": {},
    # The front, turned a little to the side and seen from slightly above.
    "preview": dict(m_GameObject=here("root"), m_Enabled=1, m_Script=here("script"), m_Name="", pivotPosition=centre, pivotRotation=around(0, 180), scale=xyz((1, 1, 1)),
                    SpawnPosition=xyz((0, 0, 0)), Icon=dict(position=xyz((0, 0, 0)), hasOffset=1, rotation=around(-14, 204) if HAS_SCREEN else rolled(around(-14, 204), 38), boundsScale=.95, perspective=15., orthographic=0,
                                                            orthographicSize=10., overrideIcon=nothing)),
    "filter": dict(m_GameObject=here("part"), m_Mesh=here("mesh")),
    "renderer": dict(m_GameObject=here("part"), m_Enabled=True, m_CastShadows=1, m_ReceiveShadows=1, m_LightProbeUsage=1, m_ReflectionProbeUsage=1, m_Materials=[here("material")]),
    # So that it can lie on the ground.
    "collider": dict(m_GameObject=here("part"), m_Material=nothing, m_IsTrigger=False, m_Enabled=True, m_Size=size, m_Center=centre),
    "mesh": dict(m_Name=NAME, m_SubMeshes=[dict(firstByte=0, indexCount=len(corners), topology=0, baseVertex=0, firstVertex=0, vertexCount=len(p), localAABB=box)],
                 m_IndexFormat=0, m_IndexBuffer=list(corners.astype("<u2").tobytes()),
                 m_VertexData=dict(m_VertexCount=len(p), m_Channels=[channel(0, 3), channel(12, 3), channel(24, 4), channel(0, 0), channel(40, 2)] + [channel(0, 0)] * 9, m_DataSize=vertices),
                 m_LocalAABB=box, m_BakedConvexCollisionMesh=[], m_BakedTriangleCollisionMesh=[], m_StreamData=dict(offset=0, size=0, path="")),
    "material": dict(m_Name=NAME, m_Shader=dict(m_FileID=1, m_PathID=shader), m_ValidKeywords=[], m_InvalidKeywords=[], m_LightmapFlags=4, m_EnableInstancingVariants=False,
                     m_DoubleSidedGI=False, m_CustomRenderQueue=-1, stringTagMap=[], disabledShaderPasses=[], m_BuildTextureStacks=[], m_SavedProperties=dict(
        m_TexEnvs=[("_BumpMap", texture("normal")), ("_Cube", texture(None)), ("_MainTex", texture("colour")), ("_SpecMap", texture("gloss")), ("_TintMask", texture(None))], m_Ints=[],
        # Stencil 1 is the mark of the game's own items: without one winter covers the PDA with snow.
        # The same as DeviceModel.cs sets: strength of the shine is the colour's alpha, its sharpness the gloss picture. The rest as the shader has it.
        m_Floats=[("USEHEAT", 0.), ("_BumpTiling", 1.), ("_DropsSpec", 128.), ("_Factor", 0.), ("_Glossness", 1.), ("_HasTint", 0.), ("_HeatTemp", 0.), ("_HeatVisible", 1.), ("_NdotLOffset", .4),
                  ("_NightRippleFakeLightOffset", .2), ("_NormalIntensity", 1.), ("_NormalUVMultiplier", 1.), ("_RippleFakeLightIntensityOffset", .7), ("_RippleTexScale", 4.),
                  ("_SkinnedMeshMaterial", 0.), ("_Specularness", 1.), ("_StencilType", 1.), ("_USERAIN", 0.), ("_Units", 0.)],
        m_Colors=[("_BaseTintColor", colour(1, 1, 1, 1)), ("_Color", colour(1, 1, 1, 1)), ("_DefVals", colour(1, 1, 0, 0)), ("_HeatCenter", colour(0, 0, 0, 1)), ("_HeatColor1", colour(1, 0, 0, 1)),
                  ("_HeatColor2", colour(1, .34, 0, 1)), ("_HeatSize", colour(.02, .04, .02, 1)), ("_ReflectColor", colour(0, 0, 0, .5)), ("_SpecColor", colour(1, 1, 1, 1)),
                  ("_SpecVals", colour(1, 1, 0, 0)), ("_Temperature", colour(.1, .2, .28, 0))])),
    "bundle": dict(m_Name=KEY, m_AssetBundleName=KEY, m_Dependencies=[cab_of_shaders.lower()], m_MainAsset=dict(preloadIndex=0, preloadSize=0, asset=nothing),
                   m_PreloadTable=[here(u) for u in ids if u != "bundle"] + [dict(m_FileID=1, m_PathID=shader)], m_Container=[(ASSET, dict(preloadIndex=0, preloadSize=len(ids), asset=here("root")))]),
}
for use, name in pictures.items():
    width, height, kind, pixels = picture(name)
    if HAS_SCREEN and use == "colour": pixels = fill(pixels, width, kind, spot, (14, 16, 16), 70)
    if HAS_SCREEN and use == "gloss": pixels = fill(pixels, width, kind, spot, (150, 150, 150))
    changes[use] = {"m_Name": name, "m_IsAlphaChannelOptional": False, "m_Width": width, "m_Height": height, "m_CompleteImageSize": len(pixels), "m_TextureFormat": kind,
                    "m_MipCount": int(math.log2(max(width, height))) + 1, "m_IsReadable": False, "m_StreamingMipmaps": False, "m_ImageCount": 1, "m_TextureDimension": 2,
                    "m_TextureSettings": dict(m_FilterMode=1, m_Aniso=4, m_MipBias=0., m_WrapU=0, m_WrapV=0, m_WrapW=0), "m_LightmapFormat": 3 if use == "normal" else 0,
                    "m_ColorSpace": 1 if use == "colour" else 0, "image data": pixels, "m_StreamData": dict(offset=0, size=0, path="")}

kept = {}
for use, o in chosen.items():
    tree = o.read_typetree()
    unknown = [k for k in changes[use] if k not in tree and k != "m_BuildTextureStacks"]
    if unknown: sys.exit(f"This version of the game has no {unknown} in {o.type.name}")
    tree.update({k: v for k, v in changes[use].items() if k in tree})
    o.save_typetree(tree); kept[use] = o
for script in file.script_types: script.local_identifier_in_file = ids["script"]
file.objects.clear()
for use, o in kept.items(): o.path_id = ids[use]; file.objects[ids[use]] = o

# A name of its own: the game refuses a second bundle with the same inner name.
cab = "CAB-" + hashlib.md5((KEY + file.unity_version).encode()).hexdigest(); file.name = cab
inner = next(f for n, f in bundle.files.items() if f is file)
bundle.files.clear(); bundle.files[cab] = inner; file.mark_changed()
out.parent.mkdir(parents=True, exist_ok=True)
data = bundle.save(packer="lz4"); out.write_bytes(data)
print(f"{out}\nUnity {file.unity_version}, {len(data)} bytes, parts {', '.join(names)}, {len(p)} points, {len(corners) // 3} triangles, size {[round(v * 100, 2) for v in size.values()]} cm, shader {shader}")
