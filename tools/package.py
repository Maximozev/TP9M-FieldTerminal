"""Makes the release zip from the Release build. Run: python tools/package.py
The zip is unpacked straight into the SPT folder."""
import pathlib, re, sys, zipfile

root = pathlib.Path(__file__).resolve().parent.parent
folder = "BepInEx/plugins/TP9M-FieldTerminal/"
server_folder = "SPT_Runtime/user/mods/TP9M-FieldTerminal/"
build = root / "src/FieldTerminal/bin/Release/TP9M-FieldTerminal"
server = root / "src/FieldTerminal.Server/bin/Release/TP9M-FieldTerminal"
version = re.search(r"<Version>(.+?)</Version>", (root / "Directory.Build.props").read_text("utf-8"))[1]
plugin = re.search(r'BepInPlugin\(Id, "(.+?)", "(.+?)"\)', (root / "src/FieldTerminal/Plugin.cs").read_text("utf-8"))
if plugin[2] != version: sys.exit(f"Plugin.cs says {plugin[2]}, Directory.Build.props says {version}")
metadata = re.search(r'Version Version .*?new\("(.+?)"\)', (root / "src/FieldTerminal.Server/ModMetadata.cs").read_text("utf-8"))
if metadata[1] != version: sys.exit(f"ModMetadata.cs says {metadata[1]}, Directory.Build.props says {version}")
if not re.fullmatch(r"[A-Za-z0-9]+-[A-Za-z0-9]+", plugin[1]): sys.exit(f"{plugin[1]} is not Username-ModName")

files = [build / "FieldTerminal.dll", build / "FieldTerminal.Core.dll", root / "LICENSE", root / "README.md"]
server_files = [server / "FieldTerminal.Server.dll", server / "bundles.json", server / "bundles/assets/content/items/fieldterminal/item_fieldterminal.bundle"]
target = root / "dist" / f"TP9M-FieldTerminal-{version}.zip"
target.parent.mkdir(exist_ok=True)
with zipfile.ZipFile(target, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as pack:
    for file in files: pack.write(file, folder + file.name)
    for file in server_files: pack.write(file, server_folder + file.relative_to(server).as_posix())
print(target, target.stat().st_size)
