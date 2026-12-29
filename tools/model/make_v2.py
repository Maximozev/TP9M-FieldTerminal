"""Makes the model of the PDA-7M v2 from build_rugged.py to the inventory bundle: three bakes one after the other, pictures, bundle, check.

    python -I tools/model/make_v2.py --blender <blender.exe> --game <SPT folder> --unitypy <folder> [--size 2048] [--cpu] [--threads 8] [--work <folder>] [--baked]

--baked: the bakes are in the work folder already. Each bake that is there and whole is kept, so it can go on where it was stopped.
It does not start beside the game or its server, and stops its own Blender when one of them starts, or when less than 4 GB of memory stays free."""
import argparse, ctypes, pathlib, shutil, subprocess, sys, time
from ctypes import wintypes

a = argparse.ArgumentParser(); a.add_argument("--blender"); a.add_argument("--game", required=True); a.add_argument("--unitypy"); a.add_argument("--size", default="2048"); a.add_argument("--cpu", action="store_true")
a.add_argument("--threads", default="8"); a.add_argument("--work"); a.add_argument("--baked", action="store_true"); a.add_argument("--model", help="where the model goes, for a trial"); a.add_argument("--bundle", help="where the bundle goes, for a trial"); o = a.parse_args()
root = pathlib.Path(__file__).resolve().parents[2]; work = (pathlib.Path(o.work) if o.work else root / ".work/bake4k").resolve(); model = pathlib.Path(o.model) if o.model else root / "assets/model/build_rugged"
NEEDS = dict(main=["DiffuseSpec", "Gloss", "Normal", "NormalPacked"], finish=["Finish"], metal=["MetalRelief", "MetalSheen"])


def busy():
    running = subprocess.run(["tasklist"], capture_output=True, text=True).stdout.lower()
    return "escapefromtarkov.exe" in running or "spt.server.exe" in running


def free():
    """Memory nobody uses, in GB."""
    class Memory(ctypes.Structure): _fields_ = [("size", wintypes.DWORD), ("load", wintypes.DWORD)] + [(n, ctypes.c_ulonglong) for n in ("all", "free", "a", "b", "c", "d", "e")]
    m = Memory(); m.size = ctypes.sizeof(m); ctypes.windll.kernel32.GlobalMemoryStatusEx(ctypes.byref(m)); return m.free / 2**30


def most(process):
    """Its largest share of the memory, in GB."""
    class Counters(ctypes.Structure): _fields_ = [("size", wintypes.DWORD), ("faults", wintypes.DWORD)] + [(n, ctypes.c_size_t) for n in ("peak", "set", "a", "b", "c", "d", "page", "most")]
    c = Counters(); c.size = ctypes.sizeof(c); ctypes.windll.psapi.GetProcessMemoryInfo(wintypes.HANDLE(int(process._handle)), ctypes.byref(c), c.size); return c.most / 2**30


def whole(name): return (work / name / "rugged.mesh").exists() and all((work / name / f"T_Rugged_{p}.png").exists() for p in NEEDS[name])      # the mesh is written last


for name in NEEDS:
    if whole(name): print(f"{name}: is there"); continue
    if o.baked: sys.exit(f"{name} is missing in {work}")
    if busy(): sys.exit("The game or its server is running: not started")
    folder = work / name; folder.mkdir(parents=True, exist_ok=True); start = time.time()
    with open(folder / "log.txt", "w") as log:
        bake = subprocess.Popen([o.blender, "-b", "-t", o.threads, "--factory-startup", "-P", str(root / "assets/model/build_rugged.py"), "--", str(folder), o.size, *(["cpu"] if o.cpu else []), *([] if name == "main" else [name])],
                                stdout=log, stderr=subprocess.STDOUT, creationflags=0x40 if o.cpu else 0x4000)
        while bake.poll() is None:
            time.sleep(2)
            if busy(): bake.kill(); sys.exit(f"The game or its server started: {name} was stopped, run this again later")
            if free() < 4 or most(bake) > 20: bake.kill(); sys.exit(f"Too little memory ({free():.1f} GB free): {name} was stopped")
    print(f"{name}: {time.time() - start:.0f} s, at most {most(bake):.1f} GB", flush=True)
    if not whole(name): sys.exit(f"{name} failed, see {folder / 'log.txt'}")


def shape(name):
    """Places and pictures' places of all parts. The normals are left out: Blender rounds them a little differently from run to run (0.0002)."""
    import struct
    data = (work / name / "rugged.mesh").read_bytes(); at, all = 4, []
    for _ in range(struct.unpack_from("<i", data)[0]):
        length = struct.unpack_from("<i", data, at)[0]; at += 4; all.append(data[at:at + length + 12]); at += length + 12; points, corners = struct.unpack_from("<ii", data, at); at += 8
        for _ in range(points): all.append(data[at:at + 12] + data[at + 24:at + 32]); at += 32
        all.append(data[at:at + corners * 2]); at += corners * 2
    return b"".join(all)


for name in ("finish", "metal"):
    if shape("main") != shape(name): sys.exit(f"The mesh of {name} is another one: its pictures do not fit")
model.mkdir(parents=True, exist_ok=True)
for file in ("rugged.mesh", "layout.json", *(f"T_Rugged_{p}.png" for p in NEEDS["main"])): shutil.copyfile(work / "main" / file, model / file)
shutil.copyfile(work / "finish/T_Rugged_Finish.png", model / "T_Rugged_Finish.png")
run = lambda *what: subprocess.run([sys.executable, *map(str, what)], check=True, cwd=root)
run("tools/model/pack_textures.py", model); run("tools/model/pack_mask.py", model); run("tools/model/pack_metal.py", work / "metal", model)
bundle = pathlib.Path(o.bundle) if o.bundle else root / "src/FieldTerminal.Server/bundles/assets/content/items/fieldterminal/item_fieldterminal_v2.bundle"; extra = ["--unitypy", o.unitypy] if o.unitypy else []
run("-I", "tools/item/make_item_bundle.py", "--game", o.game, *extra, "--device", "rugged", "--model", model, "--out", bundle)
run("-I", "tools/item/check_item_bundle.py", bundle, "--game", o.game, *extra, "--device", "rugged", "--model", model, "--picture", work / "icon.png")
