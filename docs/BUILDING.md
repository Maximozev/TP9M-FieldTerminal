# Build it yourself

This branch is the version for SPT 5.0. The one for SPT 4.1 is on [`spt-4.1`](https://github.com/JoelHauser/TP9M-FieldTerminal/tree/spt-4.1).

You need the .NET 10 SDK and an SPT folder where the game was started once with BepInEx.

```
dotnet run --project tests/FieldTerminal.Core.Tests
dotnet build -c Release src/FieldTerminal/FieldTerminal.csproj -p:GameDir="C:\SPT"
python tools/package.py dev1
```

The build is in `src/FieldTerminal/bin/Release/TP9M-FieldTerminal`, the zip in `dist`.

The sources of the model, sounds and hand poses are here too:

- `assets/model/build_pda.py` makes the model, its moving parts and its textures in Blender 4.5. The results are in `assets/model/build`.
- `assets/model/build_rugged.py` and `assets/model/build_console.py` make the tablet and the console in the same way, with `kit.py`. `tools/model/pack_textures.py` packs the textures into the small files the mod loads. The tablet and the console are shelved and not in the download; `-p:AllDevices=true` builds them in.
- `tools/screen/make_chrome.py` draws the frame around the pages, the icons and the pointer, `tools/screen/make_tabs.py` the signs of the Field theme, `tools/screen/make_glass.py` the marks on the glass.
- `tools/model/make_batteries.py` makes the batteries, their shapes and their labels. Run `pack_textures.py` after it.
- `tools/sounds/make_sounds.py` makes the device's own sounds, `tools/sounds/make_candidates.py` the ones to choose from (run it first, into `assets/sounds/candidates`).
- The movements are calculated in code: `src/FieldTerminal/PdaPoses.cs`, `src/FieldTerminal/ArmPoser.cs` and `src/FieldTerminal.Core`. `tools/hand_preview` finds how the hands hold each device (`units.json`, written into the code by `write_units.py`) and draws everything in Blender. It needs the hand mesh from your own game, which is not included.
