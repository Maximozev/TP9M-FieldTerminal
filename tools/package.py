"""Makes the zip from the Release build. Run: python tools/package.py dev25, or for a release: python tools/package.py release, and before it rc1, rc2...
Dev builds have the USB drives. A release and its candidates do not: build all of it with -p:UsbDrives=false first.
The zip is unpacked straight into the SPT folder."""
import json, pathlib, re, struct, sys, zipfile

def heaps(dll):
    """The heaps of a .NET DLL: "#US" has the texts written in the code, "#Blob" the values of attributes."""
    start = dll.index(b"BSJB")
    at = start + 16 + struct.unpack_from("<I", dll, start + 12)[0]
    count, at, found = struct.unpack_from("<H", dll, at + 2)[0], at + 4, {}
    for _ in range(count):
        offset, size = struct.unpack_from("<II", dll, at)
        end = dll.index(b"\0", at + 8)
        found[dll[at + 8:end].decode()] = dll[start + offset:start + offset + size]
        at += 8 + (end - at - 8) // 4 * 4 + 4
    return found


def texts(dll):
    """Every text written in the code, whole."""
    heap, at, found = heaps(dll)["#US"], 1, set()
    while at < len(heap):
        first = heap[at]
        if first < 0x80: size, at = first, at + 1
        elif first < 0xC0: size, at = (first & 0x3F) << 8 | heap[at + 1], at + 2
        else: size, at = (first & 0x1F) << 24 | heap[at + 1] << 16 | heap[at + 2] << 8 | heap[at + 3], at + 4
        if size > 1: found.add(heap[at:at + size - 1].decode("utf-16-le", "replace"))
        at += size
    return found


def check(path, guid, version):
    """The Forge reads the ID and the version from both DLLs without running them, so they have to be written out in each."""
    with zipfile.ZipFile(path) as pack:
        client, server = pack.read(folder + "FieldTerminal.dll"), pack.read(server_folder + "FieldTerminal.Server.dll")
    text = lambda s: bytes([len(s)]) + s.encode()
    wrong = [f"the server part does not write out {v}" for v in (guid, version) if v not in texts(server)]
    blob = heaps(client)["#Blob"]
    if not re.search(re.escape(b"\x01\x00" + text(guid)) + b"." + rb"[ -~]+" + re.escape(text(version)), blob, re.S): wrong.append(f"the game part does not declare {guid} {version}")
    return wrong


if len(sys.argv) != 2 or not re.fullmatch(r"dev\d+|rc\d+|release", sys.argv[1]): sys.exit("Say what it is: python tools/package.py dev25, rc1, or release")
kind = sys.argv[1]
has_drives = kind.startswith("dev")
root = pathlib.Path(__file__).resolve().parent.parent
folder = "BepInEx/plugins/TP9M-FieldTerminal/"
server_folder = "SPT_Runtime/user/mods/TP9M-FieldTerminal/"
build = root / "src/FieldTerminal/bin/Release/TP9M-FieldTerminal"
server = root / "src/FieldTerminal.Server/bin/Release/TP9M-FieldTerminal"
unity = "6000.5.7f1"  # the bundle has to be made for the Unity version of the game this zip is for
version = re.search(r"<Version>(.+?)</Version>", (root / "Directory.Build.props").read_text("utf-8"))[1]
plugin = re.search(r'BepInPlugin\(Id, "(.+?)", "(.+?)"\)', (root / "src/FieldTerminal/Plugin.cs").read_text("utf-8"))
if plugin[2] != version: sys.exit(f"Plugin.cs says {plugin[2]}, Directory.Build.props says {version}")
if not re.fullmatch(r"[A-Za-z0-9]+-[A-Za-z0-9]+", plugin[1]): sys.exit(f"{plugin[1]} is not Username-ModName")

# A server only loads a mod that was made for its own version or an older one, so ours is made for the first one.
project = (root / "src/FieldTerminal.Server/FieldTerminal.Server.csproj").read_text("utf-8")
packages = re.findall(r'<PackageReference Include="SP\w+\.[\w.]+" Version="(.+?)"', project)
if "<Reference " in project or not packages or not all(re.fullmatch(r"\[\d+\.\d+\.0\]", p) for p in packages): sys.exit(f"The server part is not made for the oldest server: {packages}")

for part, words in ((build / "FieldTerminal.dll", "Dev build, with the USB drives"), (server / "FieldTerminal.Server.dll", "dev build, with the USB drives; ")):
    if any(words in text for text in texts(part.read_bytes())) != has_drives:
        sys.exit(f"{part.name} was built {'without' if has_drives else 'with'} the USB drives: build it again with -p:UsbDrives={'true' if has_drives else 'false'}")
# The names of the files inside the plugin are plain text in it.
if any(name in (build / "FieldTerminal.dll").read_bytes() for name in (b"pda_usb_snake", b"T_PDA_UsbBlocks", b"T_PDA_UsbThermal", b"pda_snake_", b"snake_spot.png")) != has_drives or b"T_PDA_UsbKey" not in (build / "FieldTerminal.dll").read_bytes(): sys.exit("FieldTerminal.dll has the wrong files inside: delete src/FieldTerminal/obj and build it again")

bundles = [server / f"bundles/assets/content/items/fieldterminal/item_fieldterminal{which}.bundle" for which in ("", "_v2", *(("_snake", "_blocks", "_thermal") if has_drives else ()))]
server_files = [server / "FieldTerminal.Server.dll", *bundles]
# Only what is in the zip may be in its list, or the game asks for files that are not there.
manifest = [b for b in json.loads((server / "bundles.json").read_text("utf-8"))["manifest"] if any(f.as_posix().endswith(b["key"]) for f in bundles)]
if len(manifest) != len(bundles): sys.exit("bundles.json does not list all bundles")
if version.encode() not in server_files[0].read_bytes(): sys.exit(f"The server part was not built as {version}")
for bundle in bundles:
    if unity.encode() not in bundle.read_bytes()[:64]: sys.exit(f"{bundle.name} is not for Unity {unity}: run tools/item/make_item_bundle.py")
    if bundle.read_bytes() != (root / "src/FieldTerminal.Server" / bundle.relative_to(server)).read_bytes(): sys.exit(f"{bundle.name} is newer than the server part's build")

files = [build / "FieldTerminal.dll", build / "FieldTerminal.Core.dll", root / "LICENSE"]
target = root / "dist" / f"TP9M-FieldTerminal-{version}{"" if kind == "release" else "-" + kind}-SPT5.0.zip"
target.parent.mkdir(exist_ok=True)
with zipfile.ZipFile(target, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as pack:
    for file in files: pack.write(file, folder + file.name)
    for file in server_files: pack.write(file, server_folder + file.relative_to(server).as_posix())
    pack.writestr(server_folder + "bundles.json", json.dumps({"manifest": manifest}, indent=4))
wrong = check(target, re.search(r'Id = "(.+?)"', (root / "src/FieldTerminal/Plugin.cs").read_text("utf-8"))[1], version)
if wrong:
    target.unlink()
    sys.exit("The Forge would refuse this: " + "; ".join(wrong))
print(target, target.stat().st_size, "- ID and version are the same in both parts")
