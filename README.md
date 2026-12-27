# TP-9M Field Terminal (PDA)

A PDA you take out during a raid. It shows the live map, your tasks, notifications and raid statistics while you keep moving.

![Statistics page, drawn with example numbers](docs/images/stats-tab-mockup.png)

- **Map:** the live map of [Dynamic Maps](https://github.com/acidphantasm/SPT-DynamicMaps), centered on you, with zoom.
- **Tasks:** all active tasks, those for the current map first, with trader, description and progress.
- **Notifications:** finished objectives, finished tasks and achievements of this raid.
- **Stats:** your character with the gear you wear, carried value, the most valuable thing you found in this raid, kills, combat, health, looting and more.
- **Two hands or one:** normally held with both hands. With a handgun you can hold it in one hand and still shoot and aim.
- **Adjustable screen:** make it brighter or darker with two keys while it is out.
- **Night vision:** the screen stays sharp with goggles on. The game's blur of close things is off while the device is out.

## Requirements

- SPT 5.0 (client 1.3.5.1.48982)
- [Dynamic Maps](https://github.com/acidphantasm/SPT-DynamicMaps) 1.4.0 or newer for the map page (played with 1.4.0; the parts this mod uses are the same in 1.4.1). Without it, the other pages still work.

This is a client mod. It changes nothing on the server or in your profile.

## Install

1. Close the game.
2. Unpack the zip into your SPT folder, the one with the `BepInEx` folder in it. You should then have `BepInEx/plugins/TP9M-FieldTerminal/FieldTerminal.dll`.
3. Start the game and go into a raid. Press `J`.

**Update:** unpack the new zip over the old files. **Remove:** delete `BepInEx/plugins/TP9M-FieldTerminal`, and `BepInEx/config/com.maximozev.fieldterminal.cfg` if you also want the settings gone.

## Controls

| Key | What it does |
|---|---|
| `J` | Take out or put away. With a handgun in hand it opens in one hand, otherwise in two. |
| `Ctrl` + `J` | Switch between one and two hands |
| `Alt` + `J` | Next page |
| `Left` / `Right` | Previous / next page |
| `Up` / `Down` | Pick a task, or scroll |
| `Enter` | Show or hide a task's details |
| Mouse wheel | Zoom the map, or scroll |
| `-` / `=` (`+`) | Screen darker / brighter, with one or two hands. Your choice is saved. |

Changing pages, scrolling and zooming need both hands on the device. All keys and the volume can be changed in the F12 menu or in `BepInEx/config/com.maximozev.fieldterminal.cfg`. More settings there:

- **Sprint with the PDA out** (on): off means you cannot sprint until it is away again.
- **Lower the PDA while sprinting** (on): off keeps it up where you can read it.
- **Show Notifications tab** and **Show Stats tab** (on): off leaves the tab out.
- **Take out and put away speed**, **Sway** and **Holding distance** (1 is normal).

## If something does not work

Look in `BepInEx/LogOutput.log` for lines with `Maximozev-FieldTerminal`. If an update of Dynamic Maps changes something this mod needs, only that part stops, and one of these lines says which.

## Build it yourself

You need the .NET 10 SDK and an SPT folder where the game was started once with BepInEx.

```
dotnet run --project tests/FieldTerminal.Core.Tests
dotnet build -c Release src/FieldTerminal/FieldTerminal.csproj -p:GameDir="C:\SPT"
python tools/package.py
```

The build is in `src/FieldTerminal/bin/Release/TP9M-FieldTerminal`, the zip in `dist`.

The sources of the model, sounds and hand poses are here too:

- `assets/model/build_tablet.py` makes the model and its textures in Blender 5.1. The results are in `assets/model/build` (`.blend`, `.fbx`, `.png`).
- `tools/sounds/make_sounds.py` makes the device's own sounds.
- The movements are calculated in code: `src/FieldTerminal/PdaPoses.cs`, `src/FieldTerminal/ArmPoser.cs` and `src/FieldTerminal.Core`. `tools/pose_preview` shows the poses in Blender without the game.

## Tests

The rules that need no game are tested automatically (94 tests, all pass for 0.9.6). The rest has to be seen in a raid:

- [x] Taking out and putting away, with both hands and with a handgun
- [x] Shooting and aiming with a handgun while holding the device
- [x] Running, in both modes
- [x] Healing, grenades, climbing, inventory, reloading and changing weapons while it is out
- [x] Map page with Dynamic Maps 1.4.0
- [x] Tasks page
- [x] Stats page with the character, changing while you play
- [x] Map zoom
- [x] Most valuable find: ignores what you brought and secure containers
- [x] Taking it out does not make the game stutter, the first time and later (0.9.5)
- [x] Looking straight down, the device comes from behind the hip and goes back there (0.9.5)
- [x] A second raid without restarting the game: map, tasks and stats belong to the new raid (0.9.5)
- [x] Sprinting: the device goes down to the chest and comes back up, with one and two hands (0.9.6)
- [x] "Sprint with the PDA out" off: no sprinting while it is out, normal sprinting afterwards (0.9.6)
- [x] Tabs switched off in the settings are gone, also when changed during a raid (0.9.6)
- [x] Taking it out with a rifle in hand: the left hand already reaches for the belt while the rifle goes away (0.9.6)
- [x] Changing between one and two hands looks smooth (0.9.6)
- [x] Speed, sway and holding distance at their lowest and highest, with one and two hands (0.9.6)
- [x] Map text stays light after taking the device out many times (0.9.6)
- [ ] Notifications: a finished objective, task or achievement appears
- [ ] Brightness keys: with one and two hands, and the choice is still there after a restart
- [x] Night vision: the screen is sharp, in both modes
- [ ] Night vision: the blur is back once the device is away
- [ ] Dying and extracting with the device out, then a second raid
- [ ] Map page and zoom with Dynamic Maps 1.4.1
- [ ] Without Dynamic Maps: the map page says what is missing, the other pages work
- [ ] Fresh install from the zip

## Credits and license

The device, its textures and its electronic sounds are original. The handling sounds are played from your own game installation and are not included. The map comes from Dynamic Maps by mpstark, CJ, acidphantasm and contributors, which is a separate mod.

MIT license, see [LICENSE](LICENSE).
