![Field Terminal: a PDA that switches on in your hands](https://raw.githubusercontent.com/JoelHauser/TP9M-FieldTerminal/main/docs/page/hero.webp)

# TP-9M Field Terminal

A worn, metal-cased PDA for your raids in SPT. Press `J` and your character takes it out, switches it on with a thumb and holds it up: **map, tasks, diary, stats and a camera**, while you keep walking. It is a real item that runs on batteries.

**[Download](https://github.com/JoelHauser/TP9M-FieldTerminal/releases/latest)** for SPT 4.1. This page describes that version. For SPT 5.0, [Maximozev's 1.1.0](https://github.com/Maximozev/TP9M-FieldTerminal/releases/latest) works the same way.

*Made by [Maximozev](https://github.com/Maximozev) and [JoelHauser](https://github.com/JoelHauser).*

**On this page:** [New in 1.1.0](#new-in-110) · [Install](#install) · [Keys](#keys) · [The PDA and its battery](#the-pda-and-its-battery) · [What it does](#what-it-does) · [Settings](#settings) · [Works with](#works-with) · [Problems](#if-something-does-not-work)

## New in 1.1.0

In 1.0.0 the PDA was simply there and never ran out. Now you buy it, carry it and keep it running.

| | 1.0.0 | 1.1.0 |
|---|---|---|
| Getting the PDA | You always have it | Mechanic sells it at loyalty level 1 for 100,000 roubles |
| Power | Never runs out | Batteries, or without them if you prefer |
| Changing the map level | No keys for it | `PgUp` and `PgDn` |
| The mouse | Always on the PDA | Turns your view as usual, unless you switch **Use the mouse on the PDA** on |
| Mouse wheel | Moves the PDA closer or further away | Zooms the map and scrolls. With `Alt` it moves the PDA. |
| `J` with a pistol in your hand | Puts the pistol away | Holds the PDA beside it |
| Metal cases | Blotchy in some light | Drawn anew, with a brushed surface |
| Stones in the case | Six kinds | Removed |
| Parts of the mod | Game only | Game and server |

- **Added:** a battery sign on the screen, warnings, the charge on the PDA's icon, **Unload battery** in its menu, and an animation for changing the battery
- **Added:** settings for battery life, each kind of battery, the battery sign and the start-up time
- **Added:** automatic brightness, sprinting with the PDA lowered, a setting for how fast it is taken out, names on the map that get smaller when you zoom out, and switches for the tabs, the layers list, the camera and the light
- **New sounds** for the power button, the keys, the wheel, messages and the camera
- **Smoother:** the PDA follows fast turns without a hard stop
- **Smoother:** the camera is made ready while the raid loads, and the PDA does less work in single frames
- **Fixed:** you could empty the chamber of your pistol while holding the PDA beside it
- **Fixed:** a very long task list pushed the text at the top out of the bar
- **Works with** UI Fixes and Flogger, in the PDA's icon and menu

The [release](https://github.com/JoelHauser/TP9M-FieldTerminal/releases/tag/v1.1.0) has the full list for each SPT version.

## Install

**You need:**

| | SPT 4.1 | SPT 5.0 |
|---|---|---|
| Made for | SPT 4.1.6 and 4.1.7 | SPT 5.0 (client 1.3.5.1.48982) |
| This mod | the zip that ends in `SPT4.1` | the zip that ends in `SPT5.0` |
| [Dynamic Maps](https://github.com/acidphantasm/SPT-DynamicMaps/releases), for the map | 1.3.0 or 1.3.1 | 1.4.0 or 1.4.1 |

1. Take the zip for your SPT from the [releases](https://github.com/JoelHauser/TP9M-FieldTerminal/releases). They are not interchangeable.
2. Close the game and the server.
3. Unpack the zip into your SPT folder, the one with the `BepInEx` folder in it. You should then have `BepInEx/plugins/TP9M-FieldTerminal` and `SPT_Runtime/user/mods/TP9M-FieldTerminal`.
4. Install Dynamic Maps for your SPT.
5. Buy the PDA from Mechanic, put it anywhere in your gear, go into a raid and press `J`.

**Updating from 1.0.0 or older:** unpack the zip over the old files. Your settings stay. The PDA is an item now, so buy one, or [switch that off](#no-item-no-batteries).

**Your wheel still moves the PDA after updating?** Your old setting was kept. Set **Wheel** to **Page** in the F12 menu.

**Did you download 1.1.0 for SPT 4.1 before it was replaced on 28 December 2026?** Download it again, this one is different.

**Removing it:** do this first, while the mod is still installed: take the battery out of every PDA you have, then sell or discard them. Then close the game and the server and delete `BepInEx/plugins/TP9M-FieldTerminal` and `SPT_Runtime/user/mods/TP9M-FieldTerminal`. Delete `BepInEx/config/com.maximozev.fieldterminal.cfg` too if you want the settings gone.

## Keys

| Key | What it does |
|---|---|
| `J` | Take it out, or put it away. With a pistol in your hand it opens in one hand, otherwise in two. Your weapon comes back afterwards. |
| Hold `J` | A quick look: the PDA comes up in your left hand and your gun stays in the right one, also a rifle. It goes away when you let go, aim or fire. |
| `Ctrl` + `J` | Take your pistol out beside the PDA, or put it away again |
| `R` | Change the battery. Hold it to choose one |
| `PgUp` / `PgDn` | Map one level up or down. `Enter` goes back to your own. |
| `Left` / `Right` | Previous or next page. `Alt` + `J` is the next page too. |
| `Up` / `Down` | Pick a task or a setting, or scroll. On the map: open the list of layers. You can switch that off. |
| `Enter` | Open a task, change the picked setting, or center the map on you |
| Mouse wheel | Zoom the map, or scroll |
| `Alt` + mouse wheel | Bring the PDA closer or further away. One step past the furthest lowers it. |
| Mouse | Turns your view as usual. With **Use the mouse on the PDA** on: point and click on the screen, drag the map and the sliders. |
| Hold `Enter` | On the app screen: arrange the icons. In the settings: pin the picked one to the app screen. |
| `Alt` + `Up` / `Down` | In the settings: next or previous group |
| Hold right mouse button | Turn your view while the mouse is on the PDA |
| Right `Shift` | Mark the place you look at on the map, or the one under the PDA's pointer. Hold it to take your mark away. With FIKA your friends see it on their PDA. |
| Free look key | Look around while the PDA stays where it is |
| `L` | Look the PDA over from all sides |
| `]` | Camera. Left click or `Enter`: photo, or start and stop a video. Wheel: zoom. Hold the right mouse button for the pointer. |
| `[` | Light on the back, with the pistol out |
| `-` / `=` | Screen darker or brighter |
| `Tab` | One step back: out of the camera, or from a setting to the app screen. From there, and from the other pages, it puts the PDA away. You can switch that off. |

- Most of these need both hands on the PDA. With the pistol out, `R` reloads it as usual.
- With a pistol in your hand the PDA comes up beside it. Switch off **Pistol stays out with the PDA** in the F12 menu, and the pistol goes away for it.
- The inventory stays closed until the PDA is away. `Tab` stands for the key you use for the inventory.
- You can change the keys in the F12 menu, and set one there for wiping the screen yourself.

## The PDA and its battery

![Changing the battery, and the PDA starting up again](https://raw.githubusercontent.com/JoelHauser/TP9M-FieldTerminal/main/docs/page/battery.webp)

**The PDA**

- Mechanic sells it at loyalty level 1 for 100,000 roubles, with AA batteries inside
- At loyalty level 2 he also sells the TP-9M2 for 200,000 roubles, a second PDA in a rugged case. The same battery lasts 50% longer in it. With both on you, `J` takes out the one you used last.
- It takes up one cell, weighs nothing and fits the special slots
- It works from anywhere in your gear, even your backpack or secure container
- You can put it on a number key
- It cannot be sold on the flea market

![AA batteries last 20 minutes, a rechargeable battery 45 minutes, a GreenBat 3 hours](https://raw.githubusercontent.com/JoelHauser/TP9M-FieldTerminal/main/docs/page/batteries.jpg)

**The batteries**

- **When they drain:** only while the PDA is in front of you with its screen on. Put away, lowered or in the hideout, they don't.
- **Changing:** press `R` with both hands on the PDA. Your character turns it over, opens the cover, takes the old battery out and puts in the fullest one from your pockets, rig or backpack. The old one goes where the new one was. A hard hit breaks it off.
- **Choosing one:** hold `R`. Your batteries come up with their charge below them. Turn the wheel or use the arrow keys, and let go to take one.
- **Taking one out:** right-click the PDA in your inventory and pick **Unload battery**.
- **How much is left:** the sign at the top of the screen changes colour as it drains, with a percentage if you like. The PDA's icon in your inventory shows the charge too.
- **Warnings:** at 20% and at 5%. When the battery is empty or missing, a red battery blinks on the dark screen with "Insert batteries".
- **Wear:** a PDA wears by about 3 points for each hour you carry it in raids, down to 10, its screen gets scratches, cracks and dead lines, and its case wears too. From 45 down it has lost its battery cover. It never stops working. Inspect it to read its condition. Only Mechanic repairs it.
- **Starting up:** the PDA shows its start-up screen the first time you use it in a raid and after every battery change.

### No item, no batteries?

- **The item without batteries:** press `F12`, open **Realism** and switch **Needs batteries** off.
- **Without both:** close the game, open `BepInEx/config/com.maximozev.fieldterminal.cfg` and write `PDA type = Original`. You always have the PDA, as in 1.0.0.

## What it does

### In your hands

![The front of the PDA: status light, power button, raid clock, layers, pad and keys](https://raw.githubusercontent.com/JoelHauser/TP9M-FieldTerminal/main/docs/page/device-front.jpg)

- **Ready at once:** one press and the page you left is there.
- **Real buttons:** your thumbs press the button that is for what you do, and the screen reacts when it is down.
- **Mouse, if you want it:** switch on **Use the mouse on the PDA**, and it works right on the PDA's screen while you keep walking.
- **Weight:** the PDA moves with your steps, trails when you turn and dips when you land. Standing still, the hands tap, shift their grip or rest.
- **Sprinting:** the PDA goes down to your chest and comes back up afterwards. You can switch that off.
- **As close as you like:** `Alt` and the wheel bring it nearer, further away or out of the way, and it stays like that.
- **Night vision:** the screen stays sharp with goggles on.

### Map

![The map in the three themes: Zone, Handheld and Field](https://raw.githubusercontent.com/JoelHauser/TP9M-FieldTerminal/main/docs/page/map.jpg)

- **It follows you** as you move. Zoom with the wheel. With the mouse on the PDA you can drag it.
- **Levels:** `PgUp` and `PgDn`.
- **Layers:** switch teammates, enemies, extracts, tasks, loot and more on and off.
- **Colours:** the map takes those of your theme. You can switch that off.
- **Two kinds of maps:** the drawn ones of Dynamic Maps, or photographs from above with [Satellite](https://github.com/mrfums/satellite).

### Tasks, diary and stats

![The tasks page and the diary](https://raw.githubusercontent.com/JoelHauser/TP9M-FieldTerminal/main/docs/page/pages.jpg)

- **Tasks:** all active ones, those for the current map first, with trader, description and progress. Buttons above the list show or hide tasks by map.
- **Diary:** finished objectives, finished tasks and achievements of this raid.
- **Stats:** your character with the gear you wear, its value, your most valuable find, kills, health, looting and more.

### Beside your pistol

![The light on the back of the PDA in the dark, and the PDA beside a pistol](https://raw.githubusercontent.com/JoelHauser/TP9M-FieldTerminal/main/docs/page/pistol.jpg)

- **One hand for each:** hold the PDA beside your pistol, and still shoot and aim.
- **Marks:** mark a place on the map. In a FIKA raid your friends see it with your name and how far it is, and you see theirs.
- **Makes way:** when you reload, empty the chamber, take the magazine out or fold the stock, the PDA goes down first and comes back afterwards. On a quick reload it only drops out of the way, still switched on.
- **Light:** the one on the back shines where your hand points it. This is still experimental.

### Camera

![Filming a walk down a corridor with the PDA](https://raw.githubusercontent.com/JoelHauser/TP9M-FieldTerminal/main/docs/page/video.webp)

- **Photos:** aim with the mouse and zoom with the wheel. The flash is off, on or automatic. Saved in `PDA Photos` in your SPT folder.
- **Videos:** MP4 with the sound of the game, up to five minutes each, with a stabilizer. Saved in `PDA Videos`. With the flash on, the light stays on while you film.
- **With your pistol up:** film while you walk, run and shoot. The picture shakes with every step and shot. Not with a scope on the pistol.

### Rain, snow and light

![Your PMC automatically wipes the screen](https://raw.githubusercontent.com/JoelHauser/TP9M-FieldTerminal/main/docs/page/rain.webp)

- **Rain** beads up, runs down in streaks and drips off the edge.
- **Snow** piles up, slides off when shaken and melts under a roof.
- **Hard to read?** Your character wipes the glass clean.
- **Real glass:** the sun, lamps, torches and muzzle flashes shine on the screen.

### Make it yours

![The case as issued, and in olive, tan, black, gunmetal, pine and navy](https://raw.githubusercontent.com/JoelHauser/TP9M-FieldTerminal/main/docs/page/finishes.jpg)

- **Three themes:** a worn Zone PDA, an old handheld computer and a modern field display. Each has its own layout, colours and way to start.
- **Case:** ten paints, and ten metals that mirror what is around you.
- **Colours:** ready-made ones for every theme, or your own.

## Settings

Almost everything is in the **Settings** app on the PDA's own **Apps** page. It works at once and is saved in `BepInEx/config/com.maximozev.fieldterminal.cfg`. The last page puts everything back except the keys.

| On the PDA | What you can set |
|---|---|
| **Look** | Theme, colours, case |
| **Screen** | Brightness, **Automatic brightness**, which tabs are shown, **Battery percentage**, **Battery colours**: those of your theme, green to red, or plain. The page it opens on, a 24 hour clock, key hints. |
| **Map** | Which map mod (Dynamic Maps to begin with; Automatic takes Satellite when you have it), what is shown, **Layers list**, **Map in theme colours**. Your own map screen stays as it is. |
| **Hold** | How high and how close you hold it, how much it moves, how fast it is taken out, what the wheel does, and sprinting: whether you can, and whether you swing your arms with the PDA in your left hand or keep it up |
| **Sound** | Volume, key sounds, the sound for a new diary entry |
| **Weather** | Rain and snow on or off, how quickly they gather, and when your character wipes the screen |
| **Mouse** | **Mouse on the PDA**, six pointers with size and colour, scroll direction, the `Tab` switch |
| **Camera** | On or off, flash, stabilizer, size of photos (up to 2048 x 1536) and videos (up to 1920 x 1440), 60, 90 or 120 frames per second. A video cannot have more than your game shows. |
| **Light** | On or off, strength, range, width, edge, colour, shadows, and whether it comes on by itself with the pistol |

**In the F12 menu:** four groups. **Keys**, **In your hands** (quick look, pistol, sprinting, mouse), **The PDA** (case paints, volume, and switches for the light, the camera, the weather and the **Settings** tab) and **Realism**, with everything about the item and its batteries. Each kind of battery, the start-up time and the less used keys show up when you tick **Advanced settings** at the top of the menu:

| Setting | What it does |
|---|---|
| **Needs batteries** | Off: the item works without a battery |
| **Hours until worn out** | How many hours in raids it takes until a PDA is as worn as it gets. 0: PDAs do not wear. |
| **Screen damage** | Off: the screen of a worn PDA stays whole |
| **Case damage** | Off: the case of a worn PDA stays whole and keeps its battery cover |
| **Battery life** | Makes all batteries last from a quarter to ten times as long |
| **AA**, **Rechargeable**, **GreenBat** | For each one: whether the PDA runs on it, and for how many minutes |
| **Start-up screen** | Off: the PDA is on at once |
| **Start-up time** | 2 seconds is normal, lower is quicker, 0 is at once |

## Works with

You need none of these.

| Mod | What for |
|---|---|
| [Satellite](https://github.com/mrfums/satellite/releases) 2.0.1 | Photographs from above, with the floors inside buildings. For SPT 5.0 take the zip with `spt5` in its name. The first time, take the full zip: `NoMaps` has no pictures in it. With Satellite alone the map page works too. |
| [UI Fixes](https://github.com/tyfon7/UIFixes) | Its unload key (`U`) takes the battery out when the cursor is on the PDA in your inventory. The PDA keeps its name on its icon, and a tag you give it is shown as you set it there. |
| [Flogger](https://sp-mod.com/mod/3227/flogger) by Fums | Its Quick sell line works on the PDA too. If the right-click menu gets too wide, turn off "Show where it goes in the menu" in Flogger's settings |
| [Batteries Recharged](https://github.com/OmniArcher/BatteriesRecharged) by OmniArcher | The PDA runs on its rechargeable AA (NiMH) as it does on an AA. Sealed packs stay closed until you open them yourself. With its "Realistic battery charge" on, the PDA's icon and the window for batteries do not show how full they are. |
| [Continuous Load Ammo](https://github.com/ozen-m/SPT-ContinuousLoadAmmo) | The PDA makes way when you load a magazine, and your weapon comes back afterwards |
| [Stance Overhaul](https://github.com/space-commits/spt-stance-overhaul/releases) | The pistol is held beside the PDA and goes back to its stance afterwards. SPT 4.1 only. |
| [SMOKER](https://github.com/JoelHauser/Smoker) 2.1.1 or newer | Smoke while you use the PDA, and look at the cigarette with `Alt` + `L`. 2.1.1 is not out yet. |

## If something does not work

- **`J` says you have no PDA:** buy one from Mechanic and put it in your gear, or play without the item, see [No item, no batteries?](#no-item-no-batteries)
- **The map page is empty:** install Dynamic Maps or Satellite for your SPT.
- **`R` does nothing for the battery:** you need both hands on the PDA and a fuller battery in your pockets, rig or backpack.
- **Anything else:** look in `BepInEx/LogOutput.log` for lines with `Maximozev-FieldTerminal`. Send that file along and say what you were doing.

## Build it yourself

See [docs/BUILDING.md](docs/BUILDING.md) for the build and the sources of the model, sounds and movements, and [docs/TESTING.md](docs/TESTING.md) for the tests. SPT 5.0 is on the branch [`main`](https://github.com/JoelHauser/TP9M-FieldTerminal/tree/main), SPT 4.1 on [`spt-4.1`](https://github.com/JoelHauser/TP9M-FieldTerminal/tree/spt-4.1).

## Credits and license

Made by [Maximozev](https://github.com/Maximozev) and [JoelHauser](https://github.com/JoelHauser). The devices, their textures and the electronic sounds are original. The two USB drives are made after the game's own flash drives. Its look is a nod to the S.T.A.L.K.E.R. games; nothing from them is included, and this mod has no connection to them. The handling sounds are played from your own game installation and are not included. The maps come from separate mods, which are not included: Dynamic Maps by mpstark, CJ, acidphantasm and contributors, and Satellite by Fums, whose map scans are under [CC BY-NC 4.0](https://creativecommons.org/licenses/by-nc/4.0/).

MIT license, see [LICENSE](LICENSE).
