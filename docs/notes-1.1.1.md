## New since 1.1.0

✅ means it was tried in a raid and works. So far that was on SPT 5.0, and on SPT 4.1 only for the lines that say so. The ticked FIKA line was tried by one group. ⬜ has not been tried at all.

### Still to test

The newest first. In brackets is the build that a line came with.

**SPT 4.1 and 5.0**

- ⬜ **With Batteries Recharged:** put its rechargeable AA (NiMH) into the PDA, in the inventory and with `R`. It should run like an AA. Its other batteries and its packs should not go in. (1.2.0)
- ⬜ **A sealed pack of batteries in your backpack** should stay whole when you press `R`. (1.2.0)
- ⬜ **"Realistic battery charge" of Batteries Recharged on:** the PDA's icon should have no number, and the window you get while you hold `R` should say "?" below each battery. (1.2.0)
- ⬜ **The other PDA in a raid without a map:** play a raid with one PDA, then start one with only the other kind on a map that your map mod does not have. It should come out with one press of `J`. (1.2.0)
- ⬜ **Enter on the number pad** works like Enter everywhere on the PDA.

**SPT 5.0 only**

- ⬜ **In a FIKA group** the cassettes in the Labs stay, because only you would see the folders. The one who takes a cassette has the drive after the raid. (dev34)

**With a friend, FIKA (SPT 4.1 and 5.0)**

You and your friend both need dev25 or newer for these. A friend with dev23 or dev24 is not disturbed by it, and you see their PDA the way you did before.

- ⬜ **Both PDAs with you:** friends should see the one you have out. (dev25)

### Tested in dev26 to RC1 on SPT 5.0

**From 1.2.0-rc1, SPT 5.0 only**

- ✅ **A new character after you used a TP-9M2:** in the tutorial the TP-9M should come out with `J`, and "Listen" should play the drive. (1.2.0)

**From RC1 (SPT 4.1 and 5.0)**

- ✅ **The F12 menu is in order:** four groups, Keys, In your hands, The PDA and Realism. Everything you changed before should still be set. (RC1)
- ✅ **Keys in the camera:** the line at the bottom should stay, and come back after a photo or a video. (RC1)
- ✅ **Ray tracing (TraceSix and ReflectSix):** switch the PDA off outside in daylight. You should see your character in the glass as a soft shape, not a black one, and in snow no black patches around the flakes. (RC1)
- ✅ **Reflections and Glass wear** under Screen in the PDA's settings: at 0% reflections the page should be clean, without splotches. More wear should mean less reflection. (RC1)
- ✅ **Pistol stays out with the PDA:** switch it off in the F12 menu, take your pistol and press `J`. The pistol should go away, the PDA come up in both hands, and the pistol come back afterwards. (RC1)
- ✅ **Quick look with a rifle:** hold `J`, let go, and tap `J` again right away, a few times. The PDA should come up in both hands or go away. It should never stay up beside the rifle. (RC1)
- ✅ **`Tab` goes back one step:** out of the camera, or from a setting to the app screen. From there, and from the other pages, it puts the PDA away. Press it while you film, too: the video should be saved. (RC1)
- ✅ **Your friends' marks:** mark a place with the right `Shift` key. Your friends get a message and see it on their map with your name, and you see theirs, each in a colour of its own. You both need dev54 or newer for this one. (dev54)
- ✅ **A friend with the PDA beside their pistol:** you should see the PDA in their left hand and the pistol in their right. Let them aim, crouch, lie down and lean. (dev25)
- ✅ **A friend who runs with the PDA:** their arms should swing, with the PDA in their left hand. When they stop, it comes back up into both hands. You both need this build. (RC1)
- ✅ **A friend's PDA light:** turn it on in the dark. Your friends should see it shine, in the colour and strength you picked. It goes out for them when you turn it off or put the PDA away. (dev25)

**From dev53 to dev55 (SPT 4.1 and 5.0)**

- ✅ **Run with the PDA:** when you sprint with the PDA in both hands, your right hand lets go and you run as usual, swinging both arms, with the PDA in your left hand. When you stop, it comes back up into both hands. While the camera is open the PDA stays up. To always keep it up: "Lower it while sprinting", under Hold in the settings.
- ✅ **A quick look tires your arms:** with a rifle in one hand your arm stamina drops fast, in about 7 seconds, faster with a heavy gun and slower when you crouch or lie down. When it is empty the PDA goes away, and you need a short rest before the next look. A pistol costs nothing.
- ✅ **Fixed:** pressing `J` and `L` quickly one after the other no longer makes your character look at their empty hands.
- ✅ **Quick look:** hold `J` and the PDA comes up in your left hand while your gun stays in the right one, also a rifle. Let go and it is gone. Aiming or firing puts it away too. A short press of `J` works as before. To switch it off: "Quick look while the key is held", under Hold in the settings.
- ✅ **Marks on the map:** press the right `Shift` key to mark the place you look at. With the mouse on the PDA it marks the point under the pointer. The mark shows how far it is, stays for 5 minutes, and each new one replaces the last. Hold the key to take it away.
- ✅ **The screen is wiped sooner:** your character now wipes off rain and snow once a fifth of the glass is covered, not half. In normal snow that is about every 45 seconds, before it was every 2 minutes. If you picked a value of your own, you keep it: "Wipe when covered", under Weather in the settings.
- ✅ **The TP-9M2 needs loyalty level 2** with Mechanic. The TP-9M, the batteries and the USB drives stay at level 1. If you have a TP-9M2 already, you keep it.

**From dev48 to dev52 (SPT 4.1 and 5.0)**

- ✅ **Thermal, white hot or black hot:** while thermal is on, the camera has a second button below "Thermal", and `PageDown` switches it too. Warm bodies are then black on white instead of white on black, as on the REAP-IR. Photos and videos show it as well, and your PDA remembers it.
- ✅ **Unknown USB drives:** a drive with Snake, Falling Blocks or the thermal camera is an unknown item until you examine your first one, also at Mechanic. The PDA does not take a drive that you have not examined, and says so. If you have one already, you have to examine it once too.
- ✅ **How far your tasks are:** every task in the list shows how much of it is done, such as "1/3" or "7/15", and "Done" in green once you have it all. The task above the map shows it too.
- ✅ **The line at the bottom says the right keys:** `Enter` opens and closes a task, and while the PDA asks about a USB drive you see the keys for Install and Later.
- ✅ **Easier to read:** the picked task in the Zone theme and the picked setting in Handheld and Console stand out more, and the tile "Mouse: off" can be seen better. Finished objectives take up less room. All of "Look" fits on one page in Command and Slate. Accent and Background say "not in use" while a colour preset is on.
- ✅ **Your PDAs are called TP-9M and TP-9M2 again:** at Mechanic, on their icons, when they start and in the settings. They are the same items, so you keep yours, with the theme, colours and case you picked.
- ✅ **New lettering on both PDAs:** the cases say ТП-9М and ТП-9М2, and below it "field terminal" in Russian.
- ✅ **Mouse or arrow keys, right among your apps:** the new tile "Mouse: off" next to Settings turns the pointer on and off. Pick it with the arrows or click it. You can move it, but not take it away.
- ✅ **Games:** with one game on a PDA, that game is among your apps as before. With more than one there is a new app, Games, with all of them inside. The left arrow goes back, first to Games and then to your apps.
- ✅ **Only firmware reboots the PDA.** Snake and Falling Blocks are ready as soon as they are downloaded. The thermal camera is firmware, so the PDA still reboots with it.
- ✅ **The USB drive comes out by itself** once it is done, as soon as both hands are free. Its light goes out when the install is finished. The key for the USB drive still pulls it out earlier.
- ✅ **The battery key with a USB drive in the PDA:** the drive comes out first, then the battery is changed.
- ✅ **The line with the keys in the camera** is no longer cut off once thermal is installed.
- ✅ **No red "No space for this item"** when you drag a USB drive onto a PDA in your inventory.
- ✅ **System update 1 and 2 are gone** from Mechanic. If you still have one, it is an "Empty USB drive" now, and you can sell it.

**From dev45 to dev47 (SPT 4.1 and 5.0): the thermal camera and Falling Blocks**

- ✅ **Two new looks:** the USB drives with Falling Blocks and with the thermal camera each have their own design, in your stash, in your hand and in the PDA. The first glows softly in green, the other blinks red.
- ✅ **Thermal camera:** buy the "USB drive with thermal camera" from Mechanic and install it. That PDA's camera then has a "Thermal" button at the upper right, and `PageUp` switches it too. Warm bodies glow white, up to 250 m away like the REAP-IR. Photos and videos show it as well.
- ✅ **The camera is as before** once thermal is off again, and scopes and thermal sights look the way they should after you used it.
- ✅ **Falling Blocks:** a second game, on the "USB drive with Falling Blocks" from Mechanic. The left and right arrows move, the up arrow turns, the down arrow is faster, and `PageDown` drops. With the mouse, click beside the piece, on it, or below it. It pauses and keeps your best score like Snake.
- ✅ **Snake turns at once** when you press a key, where you see its head. It is no quicker than before.
- ✅ **"Map from" is called "Map Type"** when you have that setting pinned among your apps. It opens the choice of map mod.

**From dev42 to dev44 (SPT 4.1 and 5.0): transits, the light and used drives**

- ✅ **Transits say where they go** on the map from Satellite, such as "TRANSIT03: The Lab".
- ✅ **The light goes out while you reload:** turn on the PDA's flashlight beside your pistol and reload. It goes out as the PDA goes down, and comes back once the PDA is up again. The light for videos does the same.
- ✅ **A used USB drive stays gone.** When you closed the game during a raid after installing Snake or an update, the PDA kept it and you got the drive back. Now such a drive goes away within about 10 seconds of your next raid.

**From dev40 and dev41 (SPT 4.1 and 5.0): choosing a battery**

- ✅ **Hold `R` to choose a battery:** with the PDA in both hands, hold `R` and your batteries come up as magazines do for a weapon, each with its charge below it. Turn the wheel or use the arrow keys, and let go to take one. The last place is cancel. A short press still takes the fullest battery.
- ✅ **USB drives are in there too:** pick one and it is plugged in. If another drive is in the PDA, it comes out first.
- ✅ **No more light bars** on the icon of a PDA with updates.

**From dev39 (SPT 4.1 and 5.0): Snake and random damage**

- ✅ **Snake:** buy the "USB drive with Snake" from Mechanic, plug it in and install it. That PDA then has Snake among its apps. The arrows steer, or click beside the snake. `Enter` pauses. Eat the apples, and be quick with the golden ones. You can pick the speed and turn the walls off, and your best score is kept.
- ✅ **Snake waits for you:** it pauses when you lower the PDA, put it away or open your inventory.
- ✅ **Every PDA breaks in its own way,** and after a full repair it breaks in a new way. To see it, set "Show wear" to "New, 100", then to "Damaged, 30", and do that again.

**From dev37 and dev38 (SPT 4.1 and 5.0): damage and cracked glass**

- ✅ **Cracked glass looks real:** cracks spread from where the screen was hit, fork, and end at other cracks. The pieces between them lean a little, so they catch the light one by one. Set "Show wear" to "Damaged, 30" or "Broken, 10", then move and turn near a lamp or in the sun.
- ✅ **The damage looks better.** The screen bleeds dark where it was hit and fades out at its rim, broken rows of dots come one after the other, and the cracks catch the light. On the case, broken places are real holes, paint wears off in patches, and not every PDA breaks in the same places. Try "Show wear" in the F12 menu.

**From dev36, SPT 5.0 only: the text of a recording**

- ✅ **The text of a recording** no longer runs over itself. It could happen when you opened the list in the Player before you plugged in a drive.

**From dev33 to dev35, SPT 5.0 only: the Labs, found cassettes, and the Player**

- ✅ **Downloading audio:** plug in a USB drive with a new recording. A window shows the download for about 4 seconds, then it plays. Pull the drive out before the end and nothing is saved, and you keep the drive. A recording that your PDA already has plays at once.
- ✅ **The quest The Unheard** counts both recordings from the Labs once you have left the raid.
- ✅ **More than one recording:** while the text of one is open, the right arrow goes to the next one.
- ✅ **The Labs, for the quest The Unheard:** two folders with USB drives lie where the cassettes "A.P. meeting, part 1" and "part 2" were. You need the quest and a PDA with you; without a PDA the cassettes stay. If your PDA already has a recording, its folder has no drive.
- ✅ **Cassettes you already found** and never listened to are now USB drives. Look under Tasks, "Task items on character", after the server starts and after each raid. This works for Day 35, the two A.P. meetings and the ones for BEARs and USECs. If you lose such a drive, you get it back. Other cassettes stay as they are for now.
- ✅ **More room for the list in the Player:** the play button and the bar at the top are only there while a recording plays. When nothing plays, the list has the whole page.

**From dev32, SPT 5.0 only: a list in the Player**

- ✅ **All your recordings in a list:** open the Player and pick one with the mouse, or with the up and down arrows and `Enter`. It plays and its text comes up. The left arrow, or a click on the name at the top, goes back to the list while it plays on. The list grows with every recording that your PDA saves.
- ✅ **The text of a recording** shows while it plays, with who is speaking, and the up and down arrows jump from line to line. Up to dev31 the Player had no text.

**From dev31, SPT 5.0 only: drives instead of cassettes in the tutorial**

- ✅ **In the tutorial** a folder with a USB drive lies where a cassette was: the one for your side, and "Day 35". Take the drive or listen to it. Look at how the folder lies there: nothing should stick through it or float.
- ✅ **What you listened to in the tutorial** is on your own PDA afterwards. A drive that you took and never plugged in is gone, as all things from the tutorial. Since dev34 you get "Day 35" back.

**From dev30, SPT 5.0 only: take a drive with a recording, or listen to it**

- ✅ **Listen:** look at a USB drive with a recording and scroll down to "Listen". Your character takes it, gets the PDA out, plugs the drive in and it plays. If the drive from the last recording is still in the PDA, it comes out first. The line is only there when you have a PDA with you.
- ✅ **Take** puts the drive into your task items, under Tasks, "Task items on character", where the game's own tapes go too. From there you can right-click it and pick "Play on PDA", or use the key for the USB drive. You lose it when you die.
- ✅ **With an empty battery** the drive waits in the PDA. It is saved and used up only once the PDA has power.

**From dev29, SPT 5.0 only: recordings count for quests**

- ✅ **A quest that asks for a tape counts it** when your PDA plays the recording, in a raid with your PMC. The first `F4` in a raid gives you "A.P. meeting, part 1", then part 2, then "Day 35", and so on.
- ✅ **A drive with a recording is used up:** plug it in and your PDA saves the recording. When you take the drive out, it is gone. A drive with a recording that this PDA already has is not used up.

**From dev29, SPT 5.0 only: everyone gets a PDA**

- ✅ **New characters:** in the tutorial you have a TP-9M with a rechargeable battery in your special slot, in place of the audio recorder. Mechanic still has the recorder.
- ✅ **Tutorial skipped with Tutorial Tweaks:** your new character has the PDA too.
- ✅ **After the tutorial:** play it to its end. You keep a PDA.
- ✅ **Characters you already have** find one in a free special slot after the server starts, once, unless they own a PDA already. If all three slots are full, it comes by mail.

**From dev28, SPT 5.0 only: a recording for your PDA**

- ✅ **Spawn a folder in a raid:** look at a flat place close to you, such as a table, and press `F4`. An intelligence folder with a USB drive taped to it lies there. Take the drive; the folder stays. The key is only for testing, and only for when you play alone: in a FIKA group the others do not have the folder.
- ✅ **Play it:** plug the drive in as usual. The new Player opens and the recording starts. `Enter` stops it and goes on. It plays on while you look at other pages. Your PDA keeps the recording, also without the drive.
- ✅ **The Player among your apps:** you can move it, but not take it away.

**From dev24 to dev28 (SPT 4.1 and 5.0)**

- ✅ **Your weapon after the PDA:** your left hand is on the handguard as the weapon comes up. Try a rifle, one with a foregrip, and a pistol.
- ✅ **Taking the PDA out with a rifle in your hands:** it comes up only when the weapon is out of the way. Try a long rifle, a pistol and a knife. It should follow right after, without a pause.
- ✅ **Snow on metal cases** stays white. In dev23 the flakes could get rainbow colours.
- ✅ **USB sounds:** the small pop when a drive goes in is gone. The beep now comes after the sound of the plug and no longer on top of it.

**Wide right-click menu with Flogger:** Flogger 1.2.2 writes the buyer and the price into its Quick sell line, so the menu is wide for every item. To make it narrow, press F12 and turn off "Show where it goes in the menu" under Flogger.

### FIKA (SPT 4.1 and 5.0)

**Everyone in the group needs dev23 or newer.** Since then PDAs have a condition, and a player with an older build can get errors when somebody has a PDA with them.

- ✅ **Look at a friend who has the PDA out with both hands.** You should see it in their hands. Before, they stood there as if they held a knife. You need this build for it, and your friend needs to carry the PDA as an item. The switch is "PDAs of other players" in the F12 menu.

### Tested in dev26 and dev27 on SPT 5.0

- ✅ **Use the PDA with your pistol up:** the arrow keys, `Enter`, `Page Up` and `Page Down`, and `Alt` + `J` for the next page now work with the PDA beside your pistol. The mouse still aims. A battery change and a USB drive still need both hands.
- ✅ **Filming with your pistol up** is calm now, also while you walk and run. It only gets shaky in a gunfight: when you shoot, get hit, or somebody shoots within 60 m. A few seconds after the last shot it calms down again. `]` opens the camera, `Enter` starts and stops a video, the up and down arrows zoom, and the right one changes to photos. It does not work with a scope on the pistol; red dots are fine.
- ✅ **0.5x zoom in the camera:** zoom out once more at 1.0x, with one hand or two, for photos and videos.
- ✅ **Condition when you inspect a PDA:** the bar and its number now show the real condition, the same as the orange line on the icon. Before, the bar always said 5/90. The green "Condition" text below is gone.
- ✅ **Arrow keys on the PDA:** the menu moves almost as soon as you press a key, together with your thumb. Hold a key down, too. In dev27 a press is no longer lost when the hand happens to let go of the PDA for a moment. Try the quests, the Apps page and the settings.
- ✅ **Changing the theme or the interface:** no short stutter any more.
- ✅ **Changing the battery, on both PDAs:** your right hand takes each battery with its fingertips, lifts it out and closes around it. The first one stays in the hand while the second one is picked up. The new ones come out of the closed hand the same way. Now and then your character taps the cover at the end.
- ✅ **The battery cover, on both PDAs:** your right hand holds the edge of the PDA and the thumb slides the cover open. In dev27 the fingers lie on the edge of the TP-9M2 too, where they hung above it, and the thumb is on the middle of the cover on both. At the end it slides it shut the same way, and it clicks into place. On a PDA in good condition it pops shut hard and loud. The more worn it is, the weaker the pop.
- ✅ **The rechargeable battery, on both PDAs:** new in dev27: your thumb and two fingers grip it and lift it out, and it no longer slides around in the hand. The new one goes in with its left end first and is laid down to the right.
- ✅ **Plugging a USB drive in and out:** there are several movements now, picked at random. Sometimes your character looks at the drive first, misses the port, or has to push twice. Try it a few times with both PDAs.

### Tested on SPT 4.1, from dev12 and dev16

- ✅ **Carry both PDAs**, put each on a number key, and switch between them. The one you used last should come out with the PDA key.
- ✅ **The diary chime:** none without a PDA on you, and one with a PDA and a charged battery

### Tested in dev24 on SPT 4.1

- ✅ **See every state at once:** press F12 and pick one under "Show wear": New, Used, Worn, Damaged or Broken. It only changes how the PDA looks, not its condition. "Real wear" goes back.
- ✅ **The case wears too:** worn edges, scratches, dents and rust, then cracks. Metal cases get dull and dented instead. Every PDA wears in its own way. Look it over with `L`, on both PDAs and with different cases. The switch is "Case damage" in the F12 menu.
- ✅ **The battery cover gets lost** at a condition of 45 and below, on both PDAs. You see the batteries in the back, and your character changes them without sliding a cover. A repair brings it back.
- ✅ **Drag a USB drive onto a PDA** in your inventory during a raid: the inventory closes, the PDA comes out and the drive goes in. With two PDAs it goes into the one you dropped it on.
- ✅ **The black and blue USB drive** flashes blue while it is plugged in, faster during the download.
- ✅ **Condition:** a PDA you carry in raids slowly wears, about 3 points an hour. Inspect it in your inventory to read its condition. It never stops working. **To see it sooner,** press F12 and turn down "Hours until worn out" (30; 0 turns it off).
- ✅ **The screen shows it:** first scratches and dead pixels, then cracks, dead lines and dark patches. Every PDA breaks in its own way. Take a worn PDA out and look at each page, in the dark too. The switch is "Screen damage" in the F12 menu.
- ✅ **It stays worn:** after the raid, and after you restart the game and the server.
- ✅ **Repair:** only Mechanic repairs it. It is back at 100 and the screen is whole again. If you cannot trade with Mechanic yet, a message says so.

### Tested in dev23

- ✅ **Empty hands:** press the PDA key and Tab at the same time, or put the PDA away and take it out again quickly. Your weapon should always come back.
- ✅ **Drop the PDA in the snow:** it keeps its colours. Before, it turned white.
- ✅ **Drop the PDA with a USB drive in it:** the drive is seen in its port on the ground. Pick the PDA up and the drive is still in it.
- ✅ **Metal cases** look like solid metal, without the lines all over them. Copper has a new colour. Look at yours in the sun and indoors.
- ✅ **The first PDA is called "TP-9M"** on its start-up screens too.

### Tested in dev22 on SPT 5.0

- ✅ **Heal right after you press the PDA key:** the med comes out and the PDA stays away. Before, it came up over your hands. The same goes for picking another weapon.
- ✅ **Put the PDA away and press its key again while your weapon comes back:** the weapon comes up first, then the PDA comes out and stays. Press the key twice and it stays away.
- ✅ **Drop the PDA with the USB drive in it:** you can plug the drive into another PDA. Before, no drive would go in for the rest of the raid.
- ✅ **Drop the USB drive during the download:** the PDA stops and nothing is installed.
- ✅ **Long raids:** the PDA does less work while it is away. Tell us if anything on it is slow to update when you take it out: the stats, the quests or your character.
- ✅ **The second PDA is now the "TP-9M2".** Its case has Russian lettering like the first one's, and stickers on the back: look it over with `L`. Yours should still have the theme, colours and case you picked for it.
- ✅ **Your left hand while you plug a drive in or out:** the wrist stays nearly straight, no finger goes through the screen, and the thumb lies on the front. Look at it with both PDAs and with both drives.
- ✅ **Lower the PDA during the download:** the download goes on. It restarts once you look at the PDA again. Put away in your gear it still waits.
- ✅ **Put the PDA away and open your inventory right after:** your weapon should come up while the inventory is open.
- ✅ **The light on the white USB drive** flashes green while it is plugged in, faster during the download.
- ✅ **Which updates does it have?** Inspect the PDA in your inventory to read which updates it has and which are missing.
- ✅ **One drive, one PDA:** with both PDAs on you, a drive only updates the one you plug it into. The text before you install says so now.
- ✅ **The next raid:** this PDA still has the update. Another PDA needs a drive of its own.

PDAs no longer turn up at Fence, in the scav case or as rewards, where they came without a battery. The SPT 5.0 build now also runs on a 5.0.0 server. What the updates add to the PDA is not decided yet: for now the start-up screen says "System 1.1" once one is installed, and "System 1.2" with both.

### Tested in dev20 on SPT 4.1

- ✅ **Install from the inventory:** right-click a USB drive you carry in a raid and pick "Install update". The inventory closes, the PDA comes out in both hands, and the drive goes in. Try it with a rifle in your hands, with a pistol beside the PDA, and right after you put the PDA away.
- ✅ **Plugging the drive in, smoother:** your character tilts the PDA towards you, so you see the port and the drive going in. It should look like one calm movement, on both PDAs, going in and coming out.
- ✅ **USB drive, quicker:** move the mouse on the PDA and press F3 right after. Your hands should start almost at once. Before, they waited until the mouse was still.
- ✅ **Take the PDA out with a rifle in your hands:** it comes up sooner. It should not go through the rifle while that is going down. If it does, tell us which weapon.
- ✅ **Switch to your other PDA:** it should come out without a wait.
- ✅ **Apps page:** an app is only picked when the pointer is on its icon or its name, and the ring goes away when you move off it.
- ✅ **Buy one:** Mechanic sells two USB drives with updates, for 50,000 roubles each, at loyalty level 1. Take one with you, in a pocket, the rig, the backpack or the secure container.
- ✅ **Plug it in:** hold the PDA in both hands and press F3 ("USB drive" in the F12 menu). You hand the PDA to your left hand and plug the drive in with the right one. It should never cross the screen.
- ✅ **Leave it in:** use the PDA, look it over and put it away. The drive should stay in.
- ✅ **Take it out:** press F3 again. The drive is used up and gone from your gear.
- ✅ **Later, or out too early:** nothing is installed, and you keep the drive.
- ✅ **Put the PDA away during the download:** it waits, and goes on when you take the PDA out again.
- ✅ **Get interrupted:** open a door while you plug it in. The drive should end up either in the port or back in your gear.

### Tested in dev19 on SPT 5.0

- ✅ **Install it:** the PDA asks "Install" or "Later", with the mouse, or with the arrow keys and OK. Then it downloads, reboots and says that the update is installed.
- ✅ **Its own themes:** Command, Slate and Console, under Look in the Settings app. They are only on the TP-9M2, and the themes of the first PDA are only on that one. Try each of them on every page, and look at their start-up screens.
- ✅ **Its own colours:** under Look you can now also pick Colours, Accent and Background for the TP-9M2. Ember, Cobalt, Rosewood, Graphite, Brass and Ultraviolet are only on the TP-9M2. Each of its themes keeps the colours you picked for it.
- ✅ **A case for each PDA:** pick a metal on one of them. The other one should keep its own. The TP-9M2 starts with the grey case, so pick yours again there.
- ✅ **Switch between the two PDAs:** each should keep its own theme, colours and case.

### Tested in dev16 on SPT 5.0

- ✅ **Battery with both PDAs on you:** take out the one without a battery and load one. The other PDA should stay away.
- ✅ **Your mini map (Dynamic Maps):** turn it off and switch between the PDAs. It should not show up for a moment any more. Also hide and show it with its key while a PDA is out.
- ✅ **USB port:** both have one on the top edge.
- ✅ **Zoom out in Dynamic Maps and in Satellite:** icons and names should both get smaller, the further out the smaller. The switch is "Smaller when zoomed out" in the map settings.

### Tested in dev15

**TP-9M2 (SPT 4.1 and 5.0, ticked on 4.1)**

- ✅ **Buy it from Mechanic** for 200,000 roubles and look at it in your inventory. Its name should be on the case.
- ✅ **Take it out in a raid without the first PDA on you**, go through the pages and open the camera. It does all that the first one does, and the same battery lasts 50% longer.
- ✅ **Holding it:** no fingers should stick out above the tablet. Look it over with `L` a few times: your forefinger should not cross the next one.
- ✅ **Larger screen:** it goes almost to the keys on the right.
- ✅ **Keys:** the four keys have plain arrows and lean to their side when you press them.
- ✅ **Touch pad above the keys:** with the mouse on, your thumb should glide over it, tap it for clicks, go along while you drag the map, and swipe for scrolling, zooming and going back.
- ✅ **Change its battery** in the raid, and take the battery out in your stash with "Unload battery" in its menu.

**Map (SPT 4.1 and 5.0, ticked on 4.1)**

- ✅ **Smaller names while zoomed out:** switch it on in the map settings and zoom out. The names should start to shrink soon, and get smaller than before.

### Tested on SPT 4.1 too

These work on SPT 5.0, and on 4.1 too:

- ✅ **The mouse wheel in the Settings app**, with the cursor on a setting
- ✅ **UI Fixes' unload key (`U`)** on a PDA with a battery in it

### Tested in dev11 on SPT 5.0

- ✅ **Turn the mouse wheel in the Settings app** with the cursor on a setting, for example in Screen. The page should glide, and the setting under the cursor should be the highlighted one.
- ✅ **Move the cursor over the settings while you turn the wheel.** The highlight should not jump back and forth.
- ✅ **With UI Fixes:** put the cursor on a PDA with a battery in your stash and press UI Fixes' unload key (`U`). The battery should land beside it.
- ✅ **Finish a task objective in a raid without a PDA on you.** There should be no chime. With a PDA and a charged battery it should still play.

### 29 December 2026

**Smoother**

- ✅ **Start-up screen:** the progress bar fills smoothly in every interface instead of skipping ahead
- ✅ **Walking and running:** the PDA moves gently in time with your steps instead of gliding along
- ✅ **Opening and closing the camera:** less stutter
- ✅ **Apps page:** with the cursor on, the mouse wheel moves the whole page smoothly instead of going from icon to icon
- ✅ **Ring around the apps:** it fades from one icon to the next. With Smooth Motion or frame generation, icons could seem to melt together when the cursor went over them quickly.
- ✅ **Compact settings:** no more short stutter when you switch it

**Fixed**

- ✅ **Rain and snow (SPT 5.0):** nothing gathered on the PDA any more. Now it gets wet and snowed on again.
- ✅ Your character did not wipe rain and snow off the screen while the camera was open. Now they do, but not while a video is being filmed.
- ✅ The light started a little in front of the PDA. It now comes out of its lamp.
- ✅ **Dragging apps quickly:** the app and its name were drawn over the others. Now the others slide out of the way, and the name comes back when you let go. Hold an app at the top or bottom edge to reach more rows.
- ✅ **Mouse wheel in the settings and map layers:** with the cursor on, the highlight jumped back and forth. Now the page moves, and what is under the cursor stays highlighted.
- ✅ **Diary chime:** it played for every finished objective even when you had no PDA with you. Now you need to carry one with a charged battery.
- ✅ **Cut-off text:** the note on the empty Diary page was wider than the page in the Field interface. Such notes now go on in the next line.

**Changed**

- ✅ **UI Fixes:** its unload key (`U`) now takes the battery out of the PDA in your inventory
- ✅ **Apps instead of Settings:** the last page is now a screen of round app icons. The Camera app opens the camera at once, and the Settings app has all the settings.
- ✅ **Your own app screen:** pin any setting or group of settings to it, move the icons around, take them off again, and choose their size. The icons have their own colors, or shades of your color theme.
- ✅ **Mouse on the PDA:** its switch is now at the top of the Settings app
- ✅ **Moving apps (tried on SPT 4.1):** drag an app with the mouse to move it. You no longer have to press Edit first. Hold it still to take apps away. The white ring follows your cursor.
- ✅ **Compact settings:** a new switch in the Settings app, under Screen, that fits more settings on the page
- ✅ **Camera (tried on SPT 4.1):** the cursor starts in the middle of the picture when the camera opens
- ✅ **Fewer lines in the settings (tried on SPT 4.1):** "Camera on the back", "Photo or video" and "Mouse on the PDA" are gone from the pages, and so is the Mouse button in the corner. The camera has its app, and the mouse its switch at the top of the Settings app.
- ✅ **Mechanic sells the PDA and its AA batteries** instead of Prapor, for the same prices.
- ✅ **Size of the apps:** the new "Automatic" makes the icons smaller when you pin more than 10. You can still pick a size yourself.
- ✅ **Settings and map layers:** the highlighted line follows your cursor
- ✅ **Looking the PDA over (`L`, tried on SPT 4.1):** three different movements instead of one, picked at random, and never quite the same twice. Your hand holds the field PDA lower, so the camera and the lettering stay free. The other two devices are as before.

### 28 December 2026

**Smoother**

- ✅ **Taking the PDA out for the first time (SPT 4.1):** the PDA gets itself ready while the raid loads, to avoid a stutter at that moment
- ✅ **Raid loading:** the PDA does less work while it waits for the map
- ✅ **Automatic brightness:** the screen gets brighter and dimmer smoothly instead of in steps, with less work for the game

**Fixed**

- ✅ The rechargeable battery looked as if it was put in the wrong way round, with its contacts facing out. They are at its ends now, where the PDA's contacts are.
- ✅ Pressing `J` while you reload, inspect or check the magazine of a pistol took your left arm off the gun. The PDA now waits until your hand is free.
- ✅ Automatic brightness made the screen as dark as at night under some roofs in daylight.
- ✅ With a high screen brightness, automatic brightness looked the same in full sun and on a grey day.

**Changed**

- ✅ **Camera:** the lens and its lamp are now in the middle of the back, at the top, where your hands leave them free.
- ✅ **Start-up time (SPT 5.0):** goes from 0 to 2 seconds, as in the SPT 4.1 version. If you had it higher, it is now 2.
- ✅ **Night vision:** automatic brightness dims the screen while your goggles are on.
