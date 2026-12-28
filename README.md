# TP-9M Field Terminal (PDA)

A PDA you take out during a raid. It shows the live map, your tasks, notifications and raid statistics while you keep moving.

![Statistics page, drawn with example numbers](docs/images/stats-tab-mockup.png)

- **Map:** the live map of [Dynamic Maps](https://github.com/acidphantasm/SPT-DynamicMaps), centered on you, with zoom, all floors, and a choice of what is on it and how large.
- **Tasks:** all active tasks, those for the current map first, with trader, description and progress.
- **Notifications:** finished objectives, finished tasks and achievements of this raid.
- **Stats:** your character with the gear you wear, carried value, the most valuable thing you found in this raid, kills, combat, health, looting and more.
- **A real item with batteries:** you buy the PDA from Prapor, carry it in a special slot, a pocket or the rig, and change its battery with an animation. One setting turns this off.
- **Two hands or one:** normally held with both hands. With a handgun you can hold it in one hand and still shoot and aim.
- **Camera:** take photos and videos with the lens on the back. They are saved beside the game, in `PDA Photos` and `PDA Videos`.
- **Light:** a lamp on the back lights the way while you hold a handgun.
- **Mouse pointer, if you want it:** click tabs, tasks and settings and drag the map. It is off until you switch it on.
- **Adjustable screen:** make it brighter or darker with two keys while it is out.
- **Night vision:** the screen stays sharp with goggles on. The game's blur of close things is off while the device is out.

## Requirements

- SPT 5.0 (client 1.3.5.1.48982)
- [Dynamic Maps](https://github.com/acidphantasm/SPT-DynamicMaps) 1.4.0 or newer for the map page (played with 1.4.0; the parts this mod uses are the same in 1.4.1). Without it, the other pages still work. [Satellite](https://github.com/mrfums/satellite) can be used instead: pick it under **Map from** in the settings. Map scans by Fums (Satellite), CC BY-NC 4.0.

The mod has a part for the game and a part for the server. The server part adds the PDA as an item, Prapor's offers, and a charge for three batteries of the game.

## Install

1. Close the game and the server.
2. Unpack the zip into your SPT folder, the one with the `BepInEx` folder in it. You should then have `BepInEx/plugins/TP9M-FieldTerminal/FieldTerminal.dll` and `SPT_Runtime/user/mods/TP9M-FieldTerminal/FieldTerminal.Server.dll`.
3. Start the server and the game. Press **Clean Temp Files** in the launcher once.
4. Buy the PDA from Prapor (loyalty level 1, 100,000 roubles, AA batteries inside) and put it in a special slot, a pocket or the rig.
5. Go into a raid and press `J`.

**Update:** unpack the new zip over the old files. Coming from 0.9.6 or older, the PDA is now an item: buy one, or choose Original as described below.

**Remove:** first sell or discard every PDA, in all your profiles, because the game does not know the item without this mod. Then delete `BepInEx/plugins/TP9M-FieldTerminal` and `SPT_Runtime/user/mods/TP9M-FieldTerminal`, and `BepInEx/config/com.maximozev.fieldterminal.cfg` if you also want the settings gone.

## Controls

| Key | What it does |
|---|---|
| `J` | Take out or put away. With a handgun in hand it opens in one hand, otherwise in two. |
| `Ctrl` + `J` | Switch between one and two hands |
| `Alt` + `J` | Next page |
| `Left` / `Right` | Previous / next page |
| `Up` / `Down` | Pick a task, or scroll |
| `Enter` | Show or hide a task's details, or change the picked setting |
| Mouse wheel | Zoom the map, or scroll |
| `R` | Change the battery, only if you play with the real item and batteries. With a handgun and one hand it still reloads. |
| `L` | Look at the back of the device for a moment |
| `[` | Light on or off. Needs the PDA in one hand, with the handgun out. |
| `]` | Open or close the camera. Needs both hands. |
| `Page Up` / `Page Down` | Map: next floor up or down. `Enter` goes back to yours. |
| `-` / `=` (`+`) | Screen darker / brighter, with one or two hands. Your choice is saved. |

With the camera open: left mouse button or `Enter` takes the photo, or starts and ends the video. The wheel or `Up` / `Down` zoom, `Left` changes the flash, `Right` changes between photo and video.

Changing pages, scrolling, zooming, `R` and `L` need both hands on the device. All keys and the volume can be changed in the F12 menu or in `BepInEx/config/com.maximozev.fieldterminal.cfg`. More settings there:

- **Sprint with the PDA out** (on): off means you cannot sprint until it is away again.
- **Lower the PDA while sprinting** (on): off keeps it up where you can read it.
- **Show Tasks tab**, **Show Notifications tab** and **Show Stats tab** (on): off leaves the tab out.
- **Settings tab:** the last tab on the PDA, with 12 color themes or your own accent and background, case paint, screen lines, and the most used settings. `Up` and `Down` pick a line, `Enter` begins to change it, `Left` and `Right` change it, `Enter` ends.
- **Use the mouse on the PDA** (off): with both hands on the PDA, the mouse moves a pointer on its screen, and you do not turn. Hold the right mouse button to look around. Left off, the mouse does what it always did.
- **Light on the back** and **Camera on the back** (on): off means their keys do nothing. The light's strength, range, width, edge, color and shadows can be set, and for the camera the size of photos and videos, frames per second (60), flash (off) and video stabilizer (off).
- **Map of Dynamic Maps:** marker size, size of marker names and place names, smaller names when zoomed out (on), and a switch for each kind of marker.
- **Button clicks** (on): a quiet click when a thumb presses a button.
- **Take out and put away speed**, **Sway** and **Holding distance** (1 is normal).

## Item and batteries

The PDA runs on one battery, which lies inside it. The battery is used up only while the screen is on. `R` puts the fullest one from your pockets or rig into it.

| Battery | Screen time of a full one | Where from |
|---|---|---|
| AA | 20 minutes | Prapor, 13,000 roubles, or found in raids |
| Rechargeable | 45 minutes | Found in raids |
| GreenBat | 180 minutes | Found in raids |

In the F12 menu under **Realism**:

- **PDA type** (Real item): **Original** gives you the PDA without the item and without batteries, as in 0.9.6 and before.
- **Needs batteries** (on): off keeps the item, but it never runs out.
- **Start-up time** (2.2 seconds): how long the start-up screen stays, from 0 to 10.
- For each battery, whether the PDA accepts it, and its minutes.

Item ID: `6b2fa3d45e81c07b92f4d001`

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

- `assets/model/build_pda.py` makes the model and its textures in Blender 5.1. It is JoelHauser's PDA with a battery compartment, paint and markings of our own. The results are in `assets/model/build` (`.blend`, `.fbx`, `.png`). The model of the first versions is kept in `assets/model/original`, whose `build_tablet.py` also makes the batteries.
- `tools/sounds/make_sounds.py` makes the device's own sounds.
- The movements are calculated in code: `src/FieldTerminal/PdaPoses.cs`, `src/FieldTerminal/ArmPoser.cs` and `src/FieldTerminal.Core`. `tools/pose_preview` shows the poses in Blender without the game.

## Tests

The rules that need no game are tested automatically (195 tests, all pass for 1.1.0). The rest has to be seen in a raid:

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
- [x] The item in a special slot, pocket and rig, its battery running down, and changing each battery (1.0.0)
- [x] Task filters, movements, making way for reloads and gun checks, automatic brightness, map in theme colors, Satellite (1.0.0)
- [ ] Buying the PDA from Prapor with the battery inside (1.0.0, tested on the server, not yet in the game)
- [ ] Making way for a gun jam (1.0.0)
- [ ] Rain and snow, and wiping the screen (1.0.0)
- [ ] CloudSix and TraceSix (1.0.0)
- [x] New battery change (1.1.0)
- [x] Light with a handgun; photos and videos; weapon scopes after the camera was used (1.1.0)
- [ ] Snow on the ground after the camera was used (1.1.0)
- [ ] Map in theme colors with Dynamic Maps 1.4.0 (1.1.0)
- [x] Mouse pointer on, and nothing changed with it off (1.1.0)
- [x] Map floors, sizes of names and markers, smaller names when zoomed out (1.1.0)
- [x] Turning quickly, taking the PDA out without a stutter, switching it off (1.1.0)
- [x] Start-up time slider (1.1.0)
- [ ] Fresh install from the zip

## Credits and license

The 3D model of the device is by JoelHauser (see below), with a battery compartment, color and markings of our own. Its electronic sounds are original. The handling sounds are played from your own game installation and are not included. The map comes from Dynamic Maps by mpstark, CJ, acidphantasm and contributors, which is a separate mod.

Some code comes from the community version by [JoelHauser](https://github.com/JoelHauser/TP9M-FieldTerminal), who offered it for free use: the 3D model of the PDA, the animation of changing the battery and of turning the PDA over, the light and the photo and video camera on the back, the mouse pointer, the map floors, the choice and size of what is on the map, keeping the map ready while the PDA is away, the press that switches it off, the thumb on the buttons, the way the PDA and the hands move with turning, jumping, pressing and standing still, the idea of the task filters, rain and snow on the PDA and wiping them off, the map in theme colors, automatic brightness, the Satellite map on the PDA, making way for checks and jams of the handgun, keeping the screen bright with lighting mods, the color themes and case paints, the start-up screen, faster reading of tasks and achievements, and quick reloads.

MIT license, see [LICENSE](LICENSE).
