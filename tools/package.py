"""Makes the release zip from the Release build. Run: python tools/package.py
The zip is unpacked straight into the SPT folder."""
import pathlib, re, sys, zipfile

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

bundle = server / "bundles/assets/content/items/fieldterminal/item_fieldterminal.bundle"
server_files = [server / "FieldTerminal.Server.dll", server / "bundles.json", bundle]
if version.encode() not in server_files[0].read_bytes(): sys.exit(f"The server part was not built as {version}")
if unity.encode() not in bundle.read_bytes()[:64]: sys.exit(f"The item's bundle is not for Unity {unity}: run tools/item/make_item_bundle.py")
if bundle.read_bytes() != (root / "src/FieldTerminal.Server" / bundle.relative_to(server)).read_bytes(): sys.exit("The item's bundle is newer than the server part's build")

files = [build / "FieldTerminal.dll", build / "FieldTerminal.Core.dll", root / "LICENSE"]
target = root / "dist" / f"TP9M-FieldTerminal-{version}-SPT5.0.zip"
target.parent.mkdir(exist_ok=True)
with zipfile.ZipFile(target, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as pack:
    for file in files: pack.write(file, folder + file.name)
    for file in server_files: pack.write(file, server_folder + file.relative_to(server).as_posix())
print(target, target.stat().st_size)
