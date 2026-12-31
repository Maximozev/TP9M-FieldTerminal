## Everything new since 1.1.0

Three lists: only SPT 5.0, only SPT 4.1, and what both have. All of it was tried in raids on SPT 5.0, except the lines under "Please try".

# Only SPT 5.0

### Every cassette is now a USB drive

**You do not need the audio recorder any more.** All 18 audio tapes of the game are USB drives now, and your PDA plays them. Leave the recorder at Mechanic and keep the special slot free.

- **Where a cassette was,** a folder with a USB drive lies in its place. Where a folder has no room, only the drive lies there. This goes for the tutorial, Interchange, Streets, Lighthouse, Shoreline, the Labs, the Labyrinth and the icebreaker.
- **Moreman's two tapes** from the hideout come out as USB drives too, and go straight to your task items on the character.
- **Listen:** look at the drive and scroll down to "Listen". Your character takes it, gets the PDA out and plays it.
- **Or take it:** it goes to your task items. Press `F3` with the PDA in both hands, right-click it and pick "Play on PDA", drag it onto the PDA, or hold `R` and pick it.
- **Quests count it like the cassette,** when you play it in a raid with your PMC. Their texts still say "audio tape": they mean the drive.
- **Saved on your PDA:** the recording stays, and the drive is used up.
- **The Player,** a new app: all your recordings in a list, with the text and who is speaking while they play
- **Cassettes you already found** and never listened to become USB drives, in your task items.
- **No PDA with you, or a FIKA group?** Then the cassette still lies there. Take it, and it is a USB drive after the raid.
- **A PDA for everyone:** new characters start with a TP-9M in place of the audio recorder. Characters you already have get one once, unless they own a PDA.

### Changed

- Start-up time goes from 0 to 2 seconds, as on 4.1. If you had it higher, it is now 2.

### Fixed

- Rain and snow no longer gathered on the PDA
- The mod did not run on a 5.0.0 server

# Only SPT 4.1

- **Smoother:** taking the PDA out for the first time in a raid
- The USB drives, the Player and the free first PDA are not in the 4.1 version
- The last raids on 4.1 were with an older test build, so reports from there help the most

# SPT 5.0 and 4.1

### New: a second PDA, the TP-9M2

- A larger screen, arrow keys, a touch pad your thumb uses, and batteries last 50% longer in it
- Three themes of its own (Command, Slate and Console) and six colour presets of its own
- 200,000 roubles from Mechanic at loyalty level 2

### New: PDAs wear out

- A PDA you carry in raids slowly wears, about 3 points an hour. It never stops working. "Hours until worn out" in the F12 menu changes that, and 0 turns it off.
- **Screen:** scratches and dead pixels first, then cracked glass that catches the light, dead lines and dark patches
- **Case:** worn edges, scratches, dents and rust, then holes. A badly worn PDA loses its battery cover.
- Every PDA breaks in its own way
- Mechanic repairs it. Inspect the PDA to read its condition.
- "Screen damage" and "Case damage" in the F12 menu turn the looks off.

### New: in your hands

- **Quick look:** hold `J` and the PDA comes up in your left hand while your gun stays in the right one, also a rifle. Let go and it is gone. With a rifle it tires your arms fast. A pistol costs nothing.
- **Run with it:** you swing your arms as usual, with the PDA in your left hand
- **Pistol out or away:** "Pistol stays out with the PDA" in the F12 menu. Off: your pistol goes away and you hold the PDA in both hands.
- **Beside your pistol:** the arrow keys, `Enter`, `PgUp`, `PgDn` and the camera work there too
- **Choose a battery:** hold `R` and pick one with the wheel or the arrow keys. A short press still takes the fullest one.
- **New movements** for changing the battery, with a cover that clicks shut, and three for looking the PDA over (`L`), picked at random

### New: map and tasks

- **Marks on the map:** the right `Shift` key marks the place you look at, with its distance, for 5 minutes. Hold the key to take it away. With FIKA your friends see it too.
- **Transits say where they go,** such as "TRANSIT03: The Lab" (Satellite)
- **Icons and names both get smaller** when you zoom out, in Dynamic Maps and in Satellite
- **Tasks show how far you are,** such as "1/3", and "Done" in green. The task above the map shows it too.

### New: apps and camera

- **Apps instead of Settings:** the last page has the camera, the settings and whatever you pin there. Drag the apps into your own order and pick their size, or leave it on Automatic.
- **Mouse or arrow keys:** a tile among your apps switches between them
- **Compact settings** fit more on a page
- **0.5x zoom** for photos and videos
- **The keys for the camera** stay at the bottom of the picture
- **Calmer filming** beside your pistol. It only gets shaky in a gunfight.

### New: FIKA

- **You see your friends' PDA** in their hands, also while they run, and its light. The switch is "PDAs of other players" in the F12 menu.

### Changed

- **`Tab` goes back one step:** out of the camera, or from a setting to the app screen. From there it puts the PDA away. A video you are filming is saved.
- **Shorter F12 menu,** about half as long and in four groups: Keys, In your hands, The PDA and Realism. What is gone from it, such as themes, brightness and photo size, is in the Settings app on the PDA. Your settings stay as they are. Rarely used ones show up with "Advanced settings".
- **"PDA type" is only in the settings file now,** `BepInEx/config/com.maximozev.fieldterminal.cfg`. If you play as "Original", without the item, that stays.
- **Glass wear** takes away reflections too: clean glass mirrors the most
- Mechanic sells the PDA and the AA batteries instead of Prapor, for the same prices
- The first PDA is called TP-9M. It is the same item, so you keep yours.
- New Russian lettering on the case
- The camera's lens and its lamp are in the middle of the back, where your hands leave them free
- Rain and snow are wiped off the screen once a fifth of it is covered, not half
- The PDA's light goes out while you reload and comes back afterwards
- "Map from" is called "Map Type"
- UI Fixes' unload key (`U`) takes the battery out of the PDA
- PDAs no longer turn up at Fence, in the scav case or as rewards, where they came without a battery
- Easier to read: the picked task and setting stand out more, and the line at the bottom names the right keys
- The mouse has its switch in the Settings app and its tile, so its button in the corner is gone

### Smoother

- Taking the PDA out comes sooner, and no longer goes through your rifle
- Opening and closing the camera
- Changing the theme or the interface
- Arrow keys: the menu moves almost as soon as you press
- Walking and running: the PDA moves in time with your steps
- Automatic brightness changes gently instead of in steps
- The bar on the start-up screen fills evenly
- The mouse wheel glides through the settings and the apps
- Raid loading and long raids: the PDA does less work while it waits or is put away

### Fixed

- Your hands could stay empty after you pressed the PDA key and `Tab` together, or put the PDA away and took it out again quickly
- Healing or changing weapons right after the PDA key: the PDA came up over your hands
- Opening the inventory right after putting the PDA away: your weapon did not come up
- `J` and `L` quickly one after the other made your character look at their empty hands
- `J` while you reload, inspect or check the magazine of a pistol took your left arm off the gun
- Your left hand was not on the handguard when the weapon came back up
- Rain and snow were not wiped off while the camera was open
- A PDA dropped in the snow turned white
- With ray tracing (TraceSix and ReflectSix) there was a black shape in the middle of the glass, and snow on the PDA glowed
- "Reflections" at 0% made the screen splotchy with ReflectSix
- Metal cases had lines all over them
- The light started a little in front of the PDA, not at its lamp
- The rechargeable battery looked as if it was put in the wrong way round
- Automatic brightness made the screen as dark as at night under some roofs in daylight
- With a high screen brightness, full sun and a grey day looked the same
- The diary chime played without a PDA on you. Now you need one with a charged battery.
- The note on the empty Diary page was cut off (Field)

# Please try

- ⬜ **Both, with ray tracing (TraceSix and ReflectSix):** switch the PDA off outside in daylight. You should see yourself in the glass as a soft shape, not a black one, and snow on it should be as dark as the case.
- ⬜ **Both, Reflections and Glass wear** under Screen in the PDA's settings: at 0% reflections the page should be clean, and more wear should mean less reflection
- ⬜ **Both, the F12 menu:** four groups, Keys, In your hands, The PDA and Realism. Everything you changed before should still be set.
- ⬜ **SPT 5.0 with FIKA:** in a group the cassettes in the Labs stay. The one who takes a cassette has the drive after the raid.
- ⬜ **SPT 4.1:** everything in its list and in the shared one
- ⬜ **Both, Enter on the number pad** works like Enter everywhere on the PDA
