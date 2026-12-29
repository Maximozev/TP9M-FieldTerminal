# READ FIRST: how we work together

Two people make this mod, each with their own Claude. Claude does the git work and explains it in plain words.

## The three rules

1. **All new work goes into `dev`.** Something big or risky gets its own branch, made from `dev` and merged back into `dev`.
2. **Get the latest before you start. Push to `dev` when you stop**, and only if it builds and the tests pass.
3. **Nobody changes `main` or `spt-4.1` until release day.** Those two are what players have.

| | Being worked on | Released |
|---|---|---|
| **SPT 5.0** | `dev` | `main` |
| **SPT 4.1** | `dev-4.1` | `spt-4.1` |

You both work in `dev`. Claude copies finished changes from there to `dev-4.1`, so that SPT 4.1 can be tried as well.

Tell each other what you are working on, so you are not both changing the same thing.

## What you can say to Claude

| You say | Claude does |
|---|---|
| "Start on the PDA" | Gets the latest `dev` and says what the other person changed |
| "Add this" or "fix this" | Makes the change on `dev`, builds it and runs the tests |
| "Save it" | Gets the latest again, checks that both people's changes work together, and pushes to `dev` |
| "What changed?" | Sums up the other person's new work in plain words |
| "Release it" | Follows the release steps below |

## Claude: flag it when a rule is about to be broken

This holds for both people. Check the branch and `git fetch` before the first change of a session and again before every push.

**Stop before doing it, and ask, when someone is about to:**

- commit, merge or push to `main` or `spt-4.1` outside a release
- merge a 5.0 branch (`dev`, `main`) into a 4.1 branch (`dev-4.1`, `spt-4.1`), or the other way round. Never do this: the two versions have different code. Copy single commits with `git cherry-pick -x`.
- force-push, or delete or rewrite anything already pushed on any of the four branches
- push something that does not build, or fails its tests
- push without having the other person's latest work
- settle a conflict by throwing away the other person's change. Show both sides and ask which one to keep, or how to join them.
- publish a release without the zips for both SPT versions, or before both were tried in the game

**How to flag it:** say which rule it is, what could go wrong, and the right way to do it, in one or two plain sentences. Offer to do it the right way. Go on with the original request only if the person still says yes after that, except for the one marked "never".

Example: "Hold on, this would go straight into `main`, which is what players download. Shall I put it into `dev` instead?"

If a rule was already broken, say so and suggest a repair. Do not repair it by rewriting history.

## Dev builds and patch notes

- The version number stays the same until the release. Only the build number in the zip's name goes up: `1.1.1-dev1`, `1.1.1-dev2`.
- Every dev build is made for both SPT versions.
- Every dev build that is made is posted, so no number is skipped, when a person says so. It is a pre-release on this repo with both zips, never "Latest". Its title is only the build, such as `1.1.1-dev4`, its tag `v1.1.1-dev4`, and the warning that it is a test build stays at the top of its text.
- Every line in the notes has a box, empty at first (`- ⬜`). Tick it (`- ✅`; GitHub's own checkboxes are hard to see and cannot be coloured) only when a person reports that it worked in a raid, never because the tests pass. The sentence above the list says on which SPT versions the ticked lines were tried. A line for one SPT version is only ticked after a raid on that one. For a release every line has to be tried on both.
- If it failed, or was changed again after its tick, the box is empty again. After every report, update the notes file and the text of the newest dev build's post together. Ticks carry over to the next dev build.
- Only the newest dev build is listed. Once the new one is up and its downloads work, delete the post and the tag of the dev build before it, never those of a real release. Keep its zips on your own computer.
- `docs/notes-<version>.md` on `dev` holds the patch notes for both versions. Whoever changes something that players notice adds it there in the same go. Compare with the last release, not with the last dev build, and say so when it is for one SPT version only.
- The notes are split by the day a change was made, newest day first, and inside a day by Smoother, Fixed and Changed. A line that is changed again moves to that day. For the release the days are joined into one list again.

## Release steps

1. Both people agree that `dev` and `dev-4.1` are ready.
2. Merge `dev` into `main` with a normal merge, not a squash.
3. Check that `dev-4.1` has every change that belongs in SPT 4.1. Copy what is missing with `git cherry-pick -x` and adapt what is different there. Then merge `dev-4.1` into `spt-4.1`, also with a normal merge.
4. Same version number on both. Build the 5.0 zip from `main` and the 4.1 zip from `spt-4.1`.
5. Try both in the game.
6. Say which boxes in the notes are still empty, and ask before going on. Then take the boxes and the line about them out of the notes for the release.
7. Publish one release on this repo, tagged on `main`, with both zips and one set of notes. Publish only when a person says so.

A bug that only SPT 4.1 has is fixed in `dev-4.1`, and goes out with the next release.

---

# TP-9M Field Terminal (PDA)

SPT 5.0 client mod (BepInEx 6 IL2CPP, .NET 10, Harmony) with a small server mod. A Zone-style PDA, made by two people together. Players read `README.md`; this file is for whoever works on the code.

## Where we left off (2026-12-29)

Read this first when you pick the work up again, and keep it current: change it with every build and every decision.

| Dev build | For | What is new in it | Where it is | Tried |
|---|---|---|---|---|
| 11 | 4.1, 5.0 | wheel in the settings, unload key of UI Fixes, no chime without a PDA | pushed; its post is gone since build 14 is up | all good on 5.0, not on 4.1 |
| 12 | 5.0 | the TP-9M v2 | pushed, not posted | taken out and looked over; its hold was wrong, see 13 |
| 13 | 5.0 | new hold, larger screen, arrows and touch pad of the v2, names on the map | pushed (`027ebeb`), not posted | no |
| 14 | 4.1, 5.0 | the PDA of other players with FIKA; on 4.1 also the names on the map | pushed (`4a7ccd0`, 4.1 `ce3d1eb`); its post is gone since build 15 is up | no |
| 15 | 4.1, 5.0 | the TP-9M v2 on 4.1 too, so both versions hold the same; 5.0 is as in 14 | pushed (`f1b5078`, 4.1 `a02d817`); its post is gone since build 16 is up | the v2 on 4.1: all good but carrying both, see 16 |
| 16 | 4.1, 5.0 | the v2's own themes, USB ports on both models, the empty PDA keeps its place while it is loaded, no flash of the mini map, markers shrink on both maps | pushed (`8f703dd`, 4.1 `d88ac6a`); its post is gone since build 17 is up | on 5.0: battery, mini map, USB ports and zooming out are good; the case was shared and the v2 had too little under Look, see 17 |
| 17 | 4.1, 5.0 | a case for each PDA; colours, accent and background for the v2 | pushed (`8e3335b`, 4.1 `c216128`); its post is gone since build 19 is up | with build 19, on 5.0: all good |
| 18 | 4.1, 5.0 | the USB stick's first movement | never pushed or posted | the right hand went across the screen, see 19 |
| 19 | 4.1, 5.0 | the USB movement made anew, two flash drives; second version: Mechanic sells them, with updates | only the first version was pushed by itself (`a580648`, 4.1 `778e8ca`), the second came with build 20; its post is gone since build 20 is up | on 5.0: installing an update is good, the rest of the USB drives is not ticked; the hands began too late, see 20 |
| 20 | 4.1, 5.0 | the hands answer a key sooner, apps react only under the pointer, normal menu for the USB drives; second version: smoother USB movement with the PDA tilted to the player, "Install update" in that menu | pushed (`bca4d5a`, 4.1 `7274807`); its post is gone since build 21 is up | on 4.1: all good but the left hand while plugging in, see 21 |
| 21 | 4.1, 5.0 | the v2 is the Field PDA-7M v2, Russian lettering and stickers on it; left hand's hold for the USB drive; download goes on while lowered; weapon back with the inventory open; arrows on the icon; 2K pictures | pushed (`bcd2fb2`, 4.1 `e4a456e`); its post is gone since build 22 is up | no |
| 22 | 4.1, 5.0 | review: five bugs around the USB drive, the PDA key and meds; server part for every 5.0; less work while the PDA is away; clean-up | pushed (`c748428`, 4.1 `65cecfa`); its post is gone since build 23 is up | on 5.0: all good but what 23 fixes |
| 23 | 4.1, 5.0 | condition and screen damage, repaired by Mechanic only; weapon always comes back; no snow on a dropped PDA, and its drive is seen; solid metals; coloured name for the updates | **posted**, `v1.1.1-dev23`, the only dev post; pushed | no |

What to try is at the top of `docs/notes-1.1.1.md`. Tick a box only when a person says it worked in a raid, and tick it in the newest post too.

**Same content, same number:** Joel wants both versions level (2026-12-29).

**The diary chime on 5.0:** done. On 2026-12-29 (dev build 12, Ground Zero) Joel heard only the game's own sound without a PDA on him, and the chime with it when he had one. Near the truck of Big Customer on Customs (build 11) nothing was logged; why is not known.

**A freeze to keep in mind:** on 2026-12-29 (dev build 12, 5.0) the game hung once as a raid on Ground Zero started. The hooks of four of the game's methods called themselves without end, most of all `Player.ExecuteLocalSceneIkBatch`. The PDA hooked none of them then; Smoker and ScopeHandjob name that method. It has not come back, and the cause is not known. **Since build 14 the PDA hooks that method too, but only with FIKA installed.** If a FIKA player reports a freeze at the start of a raid, look there first.

**Being worked on:**

1. **Field PDA-7M v2**, the rugged tablet as a second item (200,000 at Mechanic, batteries last 1.5 times as long). It was called "TP-9M v2" up to build 20. The first one stays "Field PDA-7M".
   - It is in `dev` since 2026-12-29 (Joel's wish), in dev builds 12 to 14 for 5.0, and in build 15 for 4.1 too. The first entry under "State" has the details, and "To test in dev23" in `docs/notes-1.1.1.md` what to try.
   - **It has its own themes** (Joel's wish, 2026-12-29): `PdaSystem` Command, Slate, Console, with colours of its own (`PdaShade`). The first PDA has `PdaInterface` and `PdaTheme`. Neither device offers the other's. `PdaStyle` is all six, `Settings.Style` picks by the device that is out (`Settings.Unit`), and `Skin` holds the layout. The page is made anew when the device changes, out of sight (`PdaScreen.Fit`).
   - **USB ports** on the top edge of both (`assets/model/usb.py`, "usb" in layout.json), and updates on flash drives, see build 19 under "State". What the updates do is for Joel to decide.
   - Next: a raid with dev build 23 on each version.
   - Look at these with the v2 in the game: taking it out and holding it, the change of the battery, looking it over, rain and snow, the camera, and both PDAs carried at once.
2. **Durability**, for both tablets: they wear with the raid hours they are carried, and only Mechanic repairs them. The plan with the patches, the numbers and the traps is `docs/durability-plan.md`.
   - In build 23: the condition, the repair and the damage on the screen. It needs a raid on each version, and a restart to see that the condition is kept.
   - **Next: damage on the case** (scratches, dents, worn edges), in the pictures of both cases and in the metals (`DeviceFinish`).
   - **Then the lost battery cover, on both tablets**, from condition 45 down. The change of the battery then has to leave out sliding the cover off and on.
   - Every kind of damage is in a video on Joel's PC (`.work/damage/PDA-damage.mp4`). It is good enough: Joel does not want it made again.
3. **4K pictures**: decided, both PDAs have 2K (Joel, 2026-12-29). The 4K trial of the first one stays in `.work/pda4k` on his PC.
4. **USB drives stay in dev builds only** until Joel says otherwise: a release needs a switch that leaves them out. Not built yet.

**FIKA, half done:** a player reported on 2026-12-29 that friends see somebody who has the PDA out in the knife pose with empty hands. Build 14 shows the PDA in their hands (`OtherPlayers`, both versions). None of Joel's installs has FIKA, so only somebody with a FIKA group can try it. One did on 2026-12-29, on SPT 5.0.1 with a build before 17: with both hands it works, but beside the pistol neither the PDA nor its light is seen. **Next:** the PDA beside the pistol, and its light, for others. Both need a message between the players, which must not trouble those without this build. The entry in "State" says how it works.

**Joel still has to say:** what each of the two USB updates does (nothing is made up without a word from Joel), and whether their price (50,000) and their names ("System update 1" and "2") stay. In a raid with build 20: whether the PDA comes up too close to a rifle that is still going down, and with which one.

**Tylevo's idea** (another modder, 2026-12-29): a shared framework for devices in the raid, with apps by anyone. Nothing to do until Tylevo's draft of the API is there.

**Left open on purpose:** support for the mod Batteries Recharged, and automatic brightness for lamps in a room. Do not start on them unless a person asks.

## State

- **1.1.1, dev build 23** (2026-12-29, 4.1 and 5.0 alike; zips `-dev23-` in `dist`, installed for Joel; pushed, posted as `v1.1.1-dev23`, the only dev post; not run in a raid): the first half of the durability, and what Joel found while playing build 22. 363 tests, 454 runs in each simulation (`Main43.cs` has the new ones; build 22 fails 14 of them) and all checks pass. Both servers were started with it.
  - **Condition:** the PDA has the game's own `RepairableComponent` (`PdaWear`), because its class has none: four patches add it, read it, write it and guard the repair window. `CarriedPda.WearOut` wears every carried PDA in a raid, `PdaCondition` has the numbers, `Settings.WearHours` the 30 hours. The server part lets only Mechanic repair it (`RepairSetup`). **FIKA: everyone needs the same build,** without the first patch an item with a condition throws while it is unpacked.
  - **Screen damage:** four drawn sets (`tools/damage/make_screen_damage.py` to `assets/damage`), each mirrored and turned over, so 16 looks, picked by the PDA's ID (`DamageLook`). `ScreenDamage` makes the picture over the page and the glass, `ScreenCracks` does that in the background and only when it got worse (90 steps). It lies under the rows of keys and is hidden while the screen is dark; the cracks in the glass stay.
  - **Empty hands:** the weapon was asked back while the game still changed hands, and the game loses that. The next time the PDA came out nothing was held, so nothing was given back for good. `Hands.Restore` waits for `ProcessStatus`, `Hands.Empty` remembers the last weapon when nothing is held, and `CheckWeapon` asks again, up to five times, until something is in the hands.
  - **White on the ground:** the game's snow covers everything whose material has `_StencilType` 0. The game's items have 1, so ours do too (`make_item_bundle.py`, checked by `check_item_bundle.py`). Any new item bundle needs it.
  - **Drive in a dropped PDA:** `DroppedStick` puts one on the thing on the ground and takes it off again: the game uses that object once more for the next PDA.
  - **Metals:** solid, without the brushed lines (the second channel of the sheen is not read any more), and a new copper.
  - **Updated or not:** the name on the icon is amber with one update and green with both (`MarkUpdated`, on `GridItemView.UpdateInfo`). Joel found the arrows out of place.
  - **The wide right-click menu is Flogger 1.2.2,** for every item: it writes buyer and price into its line. "Show where it goes in the menu" in its settings turns that off. Nothing to do here.
- **1.1.1, dev build 22** (2026-12-29, 4.1 and 5.0 alike; zips `-dev22-` in `dist`, pushed, its post is gone since build 23 is up; played on 5.0 by Joel: all good but what build 23 fixes): build 21 after a review of both versions for bugs, speed and code nobody uses. 354 tests, 397 runs in each simulation (`Main42.cs` has the new ones; build 21 fails 14 of them) and all checks pass. Both servers were started with it.
  - **The drive belongs to one PDA** (`_stickPda`, `StickIsHere`), not to a kind of PDA. When that PDA is gone it is free again (`ForgetLostStick`). Dropped during the download, the update stops (`UpdateFlow.Lost`; `NeedsDrive` is false once it is installed, because the drive is used up then). Not in the hideout: the shooting range works with copies of all items, with other IDs.
  - **A med or weapon asked for just after the PDA key wins** (`MayTake` while the PDA is not out yet).
  - **The PDA key while the weapon comes back waits for it** (`WeaponComes`, `_keyWaits`), or the game brings the weapon up over the PDA.
  - **Server:** 5.0 is built against the packages of 5.0.0 like 4.1 against 4.1.0, and `tools/package.py` refuses anything else: made against 5.0.1, a 5.0.0 server would not have loaded it. PDAs are on the lists of what is never a reward or loot. An error while the items are made does not stop the server any more.
  - **Less work while it is away:** the copy of the player on the character page stands still (`CharacterView.Stand`), the stats count every 10 s after the first minute and at once when they are shown. The report line in the log comes every 30 s.
  - No time was measured in the game for any of this.
- **1.1.1, dev build 21** (2026-12-29, 4.1 and 5.0 alike; zips `-dev21-` in `dist`; pushed, its post is gone since build 22 is up; not run in a raid): all of build 20, and what Joel found in it. 353 tests, 370 runs in each simulation and all checks pass.
  - **The second PDA is the "Field PDA-7M v2"** (Joel, 2026-12-29; "TP-9M v2" was his mistake), short "PDA-7M v2" on the screen and in the settings. The case says "ПДА-7М v2" with Russian lettering and stickers (`build_rugged.py`). The four settings with the old name are read under the new one (`Settings.KeepOldNames`). The letters are drawn with Arial: Blender's own font fills Р, Ь and Я with holes.
  - **The left hand's hold while a drive goes in** (`Cradle*` in `Units.cs`, `Tilted`, `InTheAir`): the v2's numbers were made from the first PDA's grip, so the fingers went 13 mm through the front. The wrist now bends 32 degrees at most (it was 53). `StickTests` keeps fingertips behind the case and the thumb on its front. The tools in `.work/stick` read the mod's own numbers now, not a copy.
  - **Lowered, the download goes on** (`UpdateFlow.Step` with `runs`); the restart waits until it is seen. Put away it waits, as Joel ticked.
  - **The weapon comes back with the inventory open** (`Hands.MayRestore`), but not while climbing or loading a magazine.
  - **Updated or not:** a green arrow for each update on the icon (a coloured name since build 23) and a text in the Inspect window (`TellUpdates`). The white drive's light flashes (`DriveLight`, `pda_usb_key_light.mesh` from `make_usb_light.py`).
  - **2K pictures on both PDAs** (Joel). The v2 had 4K.
  - USB drives stay in dev builds only until Joel says otherwise. The switch for a release without them is not built yet.
- **1.1.1, dev build 20, second version** (2026-12-29, 4.1 and 5.0 alike; zips `-dev20-` in `dist`, installed in Joel's three installs, pushed, posted in place of the first version under the same name `v1.1.1-dev20` (Joel's wish), its post is gone since build 21 is up; Joel played it on 4.1 and ticked all but "The next raid" and "Both PDAs, both drives"): all of the first version, and two wishes of Joel's. 352 tests, 368 runs in each simulation and all checks pass.
  - **USB movement** (`StickMotion.cs`): the port edge tilts towards the eyes, the tablet never stands quite still, and the drive finds the port and goes in without a stop. In 4.6 s, out 4.2 s. The left hand's hold for it is `Cradle`, `CradleThumb` and `CradleElbow` in `Units.cs`.
  - **"Install update"** in the right-click menu of a USB drive (`CarriedPda.OfferInstall`, `PdaController.AskToInstall` and `UpdateInstall`): closes the inventory, takes the PDA out in both hands, plugs that drive in. While it waits, the weapon is not given back, or the PDA would go away again. It gives up after 8 s.
- **1.1.1, dev build 20, first version** (2026-12-29, 4.1 and 5.0 alike; zips `-dev20-first-` in `dist`, pushed; its zips in the post were replaced by the second version, the tag still points to this one; not run in a raid): all of build 19, and three things Joel saw in it. 351 tests, 351 runs in each simulation and all checks pass.
  - **The hands answer a key sooner** (Joel). The USB key waited until the thumb was home from the pointer, 2.5 s after the last move and forever while the mouse moved; now `HandsAreAsked` calls the thumb back, as it always did for the battery. Measured in the simulation from the key to something visible: USB 2.47 to 0.35 s after a move (0.18 to 0.13 without), PDA in view with a rifle 1.00 to 0.68 s, the other PDA about 2 to 0.72 s. The test `Quick40` keeps it so.
  - Taking out: `DeviceTimes.LetsGo` (was 0.28 s), `Grab`, `PowerFrom` and `Drawn` are earlier, with the poses and sounds. How the weapon goes down is the game's own, so whether the PDA comes too close to it can only be seen in a raid.
  - Who carries both PDAs has the second model loaded all the time (`CarriedPda.Spare`, `PdaController.Spare`), for no wait when changing.
  - **Apps page:** an app is picked and opened only on its round sign or its name (`ScreenButton.Shape`, `AppsView.IsOn`), no longer in its whole cell. With the pointer the ring is only on the app under it (`RingShows`); the keys bring it back.
  - **The menu of the USB drives was as wide as the PDA's once was:** Flogger's line with the flea price. `ShortenSell` is now for the drives too. Every new item that cannot go to the flea market needs this.
- **1.1.1, dev build 19, second version** (2026-12-29, not released, 4.1 and 5.0 alike): 351 tests, 349 runs in each simulation and all checks pass. A copy of each server with only this mod sells both drives. Installed in Joel's three installs. Joel played it on 5.0 and ticked installing an update, the v2's themes and colours, a case for each PDA and switching between the two. Pushed with build 20. Its post is gone, build 20 took its place; the first zips are `-dev19-first-` in `dist`.
  - **Updates from USB drives** (Joel's wish): Mechanic sells two, the PDA asks once one is plugged in, downloads for 12 s, says "Rebooting", reboots, and has it. **What the updates do is not decided.** So far only the start-up screen tells: "System 1.x". Whatever comes asks `InstalledUpdates.Has`. Names, sizes and prices (50,000) are placeholders of ours.
  - `DriveUpdates.cs` (Core) has all rules: `DriveUpdates` (one update for each `UsbDrive`, with the item's ID), `InstalledUpdates` (which PDA has which, by the item's own ID, kept in the hidden setting "Installed updates"; without items by the kind of device), and `UpdateFlow` (Ask, Loads, Restarts, Done, and Known, Stopped). It only goes on while the player sees the lit screen. `UpdateView` is the box over the page, `PdaController.UpdateUpdate` moves it on.
  - **The drive is used up once its update is installed** (Joel's word), by `CarriedPda.UseUp` with the game's own removal. With Later, or pulled out too early, it stays.
  - An insured PDA that comes back by mail has a new ID, so it needs its updates again.
  - The drives are the game's own flash drives with new IDs (`ItemSetup.Drives`). They are of a kind that turns up as loot, so they are on two of the server's lists against that. The key is F3 (`Settings.StickKey`): neither the game nor Joel's mods use it. U is the knife.
- **1.1.1, dev build 19, first version** (2026-12-29, not released, 4.1 and 5.0 alike): 341 tests, 335 runs in each simulation and all checks pass. Installed in Joel's three installs. **Not run in a raid yet.**
  - **The USB stick's movement, made anew** (Joel's wishes; build 18 had the right hand across the screen). Both hands turn the tablet, the left one goes around to its lower edge with the thumb on the front and has it alone, and the right one comes from the side. A key plugs it in and pulls it out, see the second version.
  - **Two drives, `UsbDrive` Key and Slider,** the only ones for the upgrades: the game's Secure Flash drive and Sliderkey, made larger and sharper.
  - `StickMotion` is the movement, `ArmPoser.HoldCradle` the left hand (`DeviceUnit.Cradle`), `ArmPoser.Plug` the right one (`Sticks`, one hold for each drive), `UsbStick` (in `DeviceModel.cs`) what is drawn, `DeviceUnit.Usb` the port. `_stickIn` in `PdaController` is the tablet it is in, for this raid only. `HandsWork` is true during this and a battery change.
  - With the stick in, the battery cannot be changed, because the stick would be in the hand's way.
  - Models: `tools/model/make_usb_key.py` and `make_usb_slider.py` (with `usb_parts.py`, `slider_shape.py`), then `pack_textures.py`, all on `dev`. They start from the game's own picture `flash_card_d` and, for the Slider, the game's mesh, neither of which is in this repo. Measured with `.work/stick/meas.sh`, drawn with `film2.sh`: nothing of the right hand is before the page, the left one is at most 5 mm in the case, and the joints are inside their limits but for the right wrist's short ends out of view. Friends in FIKA do not see the stick.
- **1.1.1, dev build 18** (2026-12-29): the first movement of the USB stick, with a stick drawn by us. Installed in Joel's three installs, never posted or committed, replaced by 19.
- **1.1.1, dev build 17** (2026-12-29, not released, 4.1 and 5.0 alike): 332 tests, 326 runs in each simulation and all checks pass. Installed in Joel's three installs. **Not run in a raid yet.**
  - Each PDA has a case of its own (`Settings.CaseOf`): "Case paint" is the first one's, "Case paint, PDA-7M v2" the other's. Before, a metal on one was on both.
  - The v2 has Colours, Accent and Background under Look as well (`PdaShade`, `Settings.Shade`, one choice for each theme). Its sets are only on the v2.
- **1.1.1, dev build 16** (2026-12-29, not released, 4.1 and 5.0 alike): 331 tests, 325 runs in each simulation and all checks pass. Installed in Joel's three installs. **Not run in a raid yet.**
  - Battery: `CarriedPda` asks which PDA is in the hands each time it looks (`held`). Before, loading an empty one looked without knowing that, and the charged one came out instead.
  - Mini map: `IMapSource.Rest(comesBack)`. While the PDAs are changed the map stays ours for up to 4 s, and Dynamic Maps' own mini map only comes back if the player had it on (its End key counts too).
  - Zooming out: icons shrink with the names on both maps (`NameShrink`), switch "Smaller when zoomed out".
  - The v2 has its own three themes (`PdaSystem`: Command, Slate, Console), and the first PDA keeps its own.
  - USB ports on the top edge of both models (`assets/model/usb.py`). Nothing uses them yet. Both models, their pictures and both item bundles are new; each version's bundles are made from its own game.
- **The PDA of other players, FIKA** (2026-12-29, dev build 14, 5.0 and 4.1): `OtherPlayers` (hands, model, hooks) and `OtherHands` in Core (the rules, tested). **Never run with FIKA**, only in the simulation (`.work/run23/Main36.cs`).
  - Nothing is sent. FIKA tells the others only that the hands are empty, so each computer works it out: a human player (`GroupId` is "Fika") with empty hands for 0.35 s who carries a PDA item. A message of our own would throw an error for every player who does not have this build, and on headless hosts.
  - What cannot be known: the page, whether the screen is on, and with both PDAs carried which one is out (`PdaItem.Choose` decides without "last used"). A friend with the PDA type "Original" is only seen with it by those who play as "Original" too.
  - The arms are set after the game's: on 5.0 after `Player.ExecuteLocalSceneIkBatch` and `EndLocalSceneIkLateUpdate`, on 4.1 after `LateUpdate` of FIKA's own `ObservedPlayer`, found by name. After the camera once more, but only when the game has moved them since. `ArmPoser` takes the device as a third argument for hands that are not the player's own.
  - The hold is measured with `tools/hand_preview`: 30 cm in front of the shoulders, 12 cm below, tilted 30 degrees.
  - Only patched with FIKA installed, never on a headless host. FIKA's licence (CC BY-NC-SA) does not go with ours: its source was read, nothing is copied.
- **Field PDA-7M v2** (2026-12-29, merged into `dev` after build 11, on 4.1 since build 15): the rugged device as an item of its own, at Mechanic beside the first for 200,000. In the files it is still "Rugged".
  - Name: "Field PDA-7M v2" (Joel, since build 21), on the case "ПДА-7М v2". Its IDs (`PdaItem.TemplateV2`, `ItemSetup.Pdas`) are in profiles like those of the first: never change them. A battery lasts `PdaItem.LifeV2` (1.5) times as long.
  - The item that is carried decides which device comes out (`PdaItem.Choose`): the one used last, or the only one with a usable battery, else the one found first. The hidden setting "Last used" remembers it. With the PDA type "Original" it is always the first. The console stays out of the DLL.
  - Hands: `DeviceUnit.Rugged` has its own `LowGrip`, `LookElbow` and `ChangeElbow`, and `InspectMotion.Shape.Rugged` its own `Look`, `Snap` and `Edges`. The poses of the first PDA twist the forearm too far on this one. `Shape.Pda` holds the first one's numbers: they are approved, leave them.
  - Dev build 13 (2026-12-29): the screen is 176.75 mm wide (it was 157.5), the power button and the keys are 10 mm lower so that the thumbs reach them from the new hold. `fit_grip.py` has rules for this device: no finger above the edge as the player sees it, none across another, none that touches the other hand's; `fit_low.py` fits the inspects with the same rules. `Aside` is 0: 26.5 degrees of it was the crossed forefinger.
  - The touch pad is `Touch` in `units.json`, `DeviceUnit.Swipes` and `Steers`. `PadThumb` swipes, taps and drags on it; the arrows and OK are keys (`DeviceUnit.Button`), and a key leans by `KeyTilt`. It has no part of its own in the mesh.
  - The compartment has the size and place of the first one's (`SLOT`), so the change of the battery and the batteries fit both.
  - Making the model: `tools/model/make_v2.py` does it all (three bakes, pictures, bundle, check) and goes on where it was stopped. It refuses to run beside the game. No `split_keys.py`: its keys are parts already. The 4K pictures and the bundle here are from a run at 4096 on 2026-12-29, with the battery compartment and the new name. After a change to `build_rugged.py` give it a new `--work` folder, or it keeps the old bakes.
  - The 4.1 bundle is made from the 4.1 game: `make_item_bundle.py --game <a 4.1 install> --device rugged` in the `dev-4.1` tree. A bundle of the other version does not load. A 4.1 server with only this mod sells both PDAs (2026-12-29).
  - `kit.py`: `under()` cuts out what lies under something else, `pack()` puts all that nobody sees into one small tile, and above 2048 `fine_bake` works in quarters, because a picture of 8192 takes about 15 GB.
- **1.1.1, dev build 11** (2026-12-29, not released, 4.1 and 5.0 alike): the wheel in the settings, the unload key of UI Fixes, no chime without a PDA. 312 tests, 292 runs in each simulation and all checks pass. **Not run in a raid yet.**
  - The wheel moves the page of the settings and of the map's layers, not the picked line (`SettingsView.Roll`, `LayersView.Roll`, `OptionCursor.Scroll`). Before, the wheel moved the line and the pointer took it back at once, so it jumped. While the page glides the pointer picks again what is under it (`PdaScreen.PointAgain`); the trembling of the hands does not count as moving the mouse (`Trembles`).
  - `Compat/UnloadKey.cs` reads the key of UI Fixes by reflection (`UIFixes.Settings.UnloadKeyBind`), so that mod is not needed. `CarriedPda.MayUnload` decides, `PdaInInventory.ReadKey` does it.
  - The diary chime played for every finished objective, with or without a PDA (a player's report). `PdaController.CanSignal`: only with a PDA and a charged battery, or when no item is needed.
- **1.1.1, dev build 10** (2026-12-29, not released, 4.1 and 5.0 alike): Mechanic sells the PDA and the AA batteries instead of Prapor, for the same prices. The rest is build 9. Joel played it and all seven steps of the list were good, rain and snow on 5.0 too.
- **1.1.1, dev build 9** (2026-12-29, not released, 4.1 and 5.0 alike): the picked line of the settings and of the map's layers follows the pointer, the apps page glides, sizes itself and has a ring that fades, rain and snow are back on 5.0. 312 tests, 291 runs in each simulation and all checks pass. Played as build 10.
  - Weather: in 5.0 `RainController` is an empty shell, its static values never change, so nothing ever fell on the PDA. `Compat/Falling.cs` has the live source of each version: `PrecipitationController` (rain and snow are two numbers there) and a ray upwards in 5.0, `RainController` in 4.1. The log now says "snow falls, 40%, but the PDA is under a roof".
  - `AppsView`: `_first` is the row the page goes to, `_seen` where it is now. An app keeps its cell while the page glides (place modulo the number of cells), and `Dress` only writes what `Look` says is different. Only `To` brings the picked app into view, not the pointer, or the page would run away from the wheel.
  - The ring fades (`RingFades`). Some drivers have Smooth Motion or frame generation, which draws pictures between the game's own and takes a jump for a movement. A recording of the game does not show those.
  - Compact settings no longer make the page anew (33 ms on 5.0): `SettingsView.Arrange` gives the same ten rows other heights.
  - The size of the apps has a new name in the file ("Size of the apps"), so that "Automatic" also reaches those who had the old default written down.
  - `SettingsView` does it with `ScreenButton.Points`, as the apps do, but not while a bar is pulled (`_pulled`): the pointer may leave its line then. The tasks stay as they were on purpose, because the picked task is also the one above the map.
- **1.1.1, dev build 8** (2026-12-29, not released, 4.1 and 5.0 alike): notes on empty pages wrap, apps slide out of the way. 311 tests, 287 runs in each simulation and all checks pass. **Not run in a raid yet.**
  - `PdaScreen.Note` is for sentences in the middle of a page: it goes on in the next line. `Text` never wraps, and the game's letters are wider than those of the preview, so a long line that fits there can be cut off in the game.
  - `AppsView._drawn` holds where each app is drawn, by its ID, since a cell shows another app after a move. Apps slide only while they are moved; an opened or scrolled page is just there.
- **1.1.1, dev build 7** (2026-12-29, not released, 4.1 and 5.0 alike): less bounce, apps by drag and drop, compact settings, the camera opens in steps. 311 tests, 287 runs in each simulation and all checks pass. Played on 4.1: the first opening of the camera has one frame of 62 ms when it joins, all others are clean.
  - Joel on dev build 6 (5.0): start-up bar, apps, pinning, mouse switch and the light are good. The camera still froze the game for 0.2 s when it opened, with only 2 to 18 ms of it in the PDA's own work: something in the game or another mod answers when the camera joins the drawing. So it now joins 3 frames after its page is there, draws 3 frames later, and stays joined while both hands are on the PDA (`BackCamera.GiveBack`). `FrameWatch` logs 24 frames after each step ("The camera opened, frames in ms: ... (joins) ... (draws)"): look there first for what freezes.
  - `PdaOption.Apart()`: can be an app but is no line on the settings page (the camera, the mouse switch). Joel wants no second way to them there, and no Mouse button in the corner.
  - A `ScreenButton` can be carried (`Carry`, `Release`): apps open when the mouse lets go. The ring follows the pointer only when it moves (`Points`), or a page that opens under a resting pointer would take the picked line away from the keys.
- **1.1.1, dev build 6** (2026-12-29, not released, 4.1 and 5.0 alike): the apps page, the sway in step with the legs, the start-up screen. 311 tests, 284 runs in each simulation and all checks pass. Played on 5.0.
  - `Apps.cs` (rules) and `AppsView.cs` (page) took the place of the settings tab. Joel's design: the camera app goes straight to the camera, one settings app has the rest, any setting can be pinned, the player arranges it. Round icons: own colours with the themes Own and Original, shades of the accent with one sign colour with the others. The icons are drawn by `tools/screen/make_apps.py`; the order in `apps.png` is that of `AppSign`. The layout is text in the setting `AppLayout`.
  - `StrideSway` is locked to the legs (`Legs.Apart`, from the thigh bones). Its own guessed rhythm drifted against the steps, which looked like gliding. In dev build 6 it was also higher (13.5 mm) with a sharp drop: "too bouncy" (Joel, 5.0). Since then half as high and rounder; keep it that way. The log line says how many steps a second it sees.
  - The light begins at the glass of the lamp. A test compares `Unit.Lamp` with the `Flash` part of the real mesh.
  - Opening and closing the camera took 0.1 s each: `FindObjectsOfType` over the whole map (4.1), all `InjectionPoint`s (5.0). `SecondView` remembers them now. Never search the scene while the PDA is out.
  - The bar of every interface follows `Reboot.Bar`: no steps, no stops. Zone skipped on purpose before, and Joel did not like it. The screen is drawn in every frame while it starts, and a long frame holds the bar up instead of moving it ahead.
- **1.1.1, dev build 5** (2026-12-28, not released, 4.1 and 5.0 alike): looking the field PDA over. 293 tests, 280 runs in each simulation and all checks pass. A first version of it was played on 4.1: no stutter at the first pull-out, `Snap` and `Edges` seen and good. `Look` was seen in a raid on 4.1 too, and Joel likes all three.
  - Only the field PDA: `DeviceUnit.LowGrip` is null for the other two, which keep `InspectWay.Plain` as it was (their hands leave the lens free). `Look` (turns it over, tilts it slowly, turns back), `Snap` (a flick of the wrist and back) and `Edges` (both hands stay on it) are equally likely every time, so the same one can come twice in a row: Joel's choice.
  - Joel wants these to feel like the game's own: simple, calm, polished. Tried and turned down, do not bring back: a close look at the lens, throwing it up, clapping on it, other tricks in the hands. It never spins in the air or between the fingers.
  - `LowGrip`: the left hand 25 mm up the back instead of 70, found by `tools/hand_preview/fit_low.py`. It goes there while the right hand is off, one finger after the other (`ArmPoser.HoldLow`), and is back before the right one returns.
  - So that it does not look mechanical: movements overlap (`Move`), the turn trails the arm by 0.1 s, the hands never stand still (`Drift`), and speed and angles vary each time. The tests check that nothing jumps and nothing stops.
- **1.1.1, dev build 4** (2026-12-28, not released, 4.1 and 5.0 alike): the camera in the middle of the back, contacts of the rechargeable pack. Played on 5.0 and good; not yet on 4.1.
  - The camera and its lamp sit in the middle, at the top edge (`LENS`, `TORCH`, `LENS_SIZE` in `build_pda.py`, `Lens`/`Lamp` in `Units.cs`). Lower is not free: the middle fingers of both hands meet at x 0, y 0.047, and the battery cover slides up to y 0.028. Between the forefingers there are 37 mm at that height. The module is 8% smaller to fit under the rubber.
  - The pack had contacts beside its label, so with the label up they looked out of the PDA ("installed the wrong way", a player). They are only at its ends now, where the compartment has its own; the label side shows + and -. Shape and size are the same, so the hands are too.
  - After a change to the case: `build_pda.py` three times (nothing, `finish`, `metal`; the output folder has to be a full path), then `split_keys.py`, `pack_textures.py`, `pack_mask.py`, `pack_metal.py`, and `make_item_bundle.py` for each version of the game.
- **1.1.1, dev build 3** (2026-12-28, not released, 4.1 and 5.0 alike): automatic brightness. 289 tests, 279 runs in each simulation and all checks pass. **Not run in a raid yet.**
  - The glass carries it now (`Glass.Shine`, `_EmissionPower` times `RoomLight.Now`), as it did up to 351df75, so the page is not drawn again: from sun to dark 39 frames of drawing became none. The picked brightness stays on the page. With reflections off the glass has no light of its own, there the page still follows, in even steps (`ScreenGlow.Stepped`). Drops and mist show the page too and go along (`Glass.Light`).
  - Under a roof that the game takes for outside it was as dark as at night (50%), now about 85% by day (`Surroundings.Sides`). Night vision halves the screen (`ScreenGlow`, `NightFocus.Night`), a guess that has to be seen in a raid. With a high picked brightness, sun and a grey day were cut off at the same level, now they are pressed together (`ScreenGlow.Fit`).
  - Not done: lamps. A lit and a dark room are the same (68%), and brighter than a night outside. Joel left that out for now.
  - The log line "light around the player" also says how much sky, inside or outside, and night vision.
- **1.1.1, dev build 2** (2026-12-28, not released): performance. 285 tests, 278 runs in each simulation and all checks pass. **Not run in a raid yet**, so what it gains in the game is not measured.
  - Before, from raid logs of 1.1.0 (the PDA's own work, worst frame): first time out 23 ms on 4.1 and 4.6 ms on 5.0, opening a page 8 to 57 ms on 4.1 and 10 ms on 5.0, just holding it 2 ms on 4.1 and 0.8 ms on 5.0.
  - 4.1: `FirstRuns` left out every class with static setup at the start (Mono would run that too early). Those were 96 classes with 971 methods, `PdaController`, `ArmPoser` and `PdaScreen` among them, all compiled in the frame in which the PDA first came out. `Wake` now does them while the raid loads. On the game's own Mono outside the game: 104 ms over 31 frames, the longest 5.5 ms.
  - Both: while the raid loads the map of Dynamic Maps was looked for in every other frame, each time through all of its classes and everything that is loaded. Now twice a second, and the classes only once.
  - Both: the report in the log also has the usual work in a frame, and "Getting ready" says how many looks the map took and how long the camera takes to join (98 to 123 ms, cause not known yet: look at the next log).
- **1.1.1, dev build 1** (2026-12-28, not released). Branches `dev` (5.0) and `dev-4.1` (4.1, made from `spt-4.1`). 285 tests, 277 runs in each simulation and all checks pass. **Not run in a raid yet.**
  - `J` during a pistol reload, inspection or magazine check took the left arm off the gun for 0.4 s. The PDA now starts below (`TakeOut`: `_lowered` 1 while `_rules.Visible` is false) and comes up when the hand is free. In both versions.
  - "Start-up time" goes from 0 to 2 s in 5.0 too, it was 0 to 10. A higher value a player saved becomes 2.
- **1.1.0** (2026-12-28, 4.1 and 5.0). Installed in all three installs. Joel tries each build in the game; the fifth one (one cell at a time) works, the sixth's grip is good, the seventh (turned over out of view) has **not been run yet**. 279 tests, both simulations (262 runs) and all checks pass. Released on GitHub, with the UI Fixes and Flogger fix put into the same release (not seen in the game yet).
  - The PDA as an item with a battery, from Maximozev's 1.0.0 (427b5d2, 36db40e): `src/FieldTerminal.Server` (PDA and AA batteries at Mechanic level 1), `CarriedPda`, `Batteries`, `BatteryPower`. Never change the item IDs: they are in players' profiles. The item is made from our own model: `python -I tools/item/make_item_bundle.py --game <install> --unitypy <UnityPy>`; run it again when the model or its pictures change.
  - The battery is used up only while the PDA is in front of the player with its screen on. Lowered, turned over, away or in the hideout: nothing.
  - Its sounds are the game's own plastic and cloth ones, as in Max's original. Joel had the sounds made for it taken out again on 2026-12-28: do not bring them back.
  - How the PDA is held during the change (Joel, 2026-12-28): with its back up it lies in the left hand as always, thumb on the back, nothing over the battery. He likes that. He did NOT like the case rolling between the fingertips: never spin it in view. Both hands take it down out of view (`Under`, the way of putting it away), it is turned over there (`Turn`, `ArmPoser.PutOver`), and the left one brings it up. Tried and dropped: tipping it over with firm hands (wrists past their limits), handing it over from the right hand (elbow beside the eyes, fingers in the case). Checks: `.work/bat2/chk.sh`; the 12 mm it reports around the turn is out of view.
  - The message on the dark screen stays until the back is up and fades at its end; the two glasses are not changed over while the screen is dark (`PlaceGlass`), that was suspected of flickering at every blink. Seen as "glitches out for a second" by Joel, cause not proven.
  - The change (`BatteryChange`) is our own: one path (`FlowPath`) for the hand that never stops short. The cover is a part of `pda.mesh`. Two cells come out one after the other (Joel's wish), as they go in. On its way the right arm is free (`FreeArm`, `ChangeState.Free`): the wrist from the eyes and the hand against its forearm, so a wrist is never bent further than a real one. At the battery the hand goes by its fingertips; `ArmPoser.Mix` blends the two in the joints. Held batteries are drawn from the real palm (`ArmPoser.Carry`). After changing a path run `.work/bat2/joints.py Cells Cells` (limits), `meas.py` (clipping), `arm/cmp.py` (the real `ArmPoser` against the Python copy) and `go.sh` (pictures).
  - `PdaInInventory`: the game drew the PDA's inside beside it when it lay in a slot, over the next one. `SearchableItemView.Show` is left out for it there.
  - "Cannot buy the PDA" (seen in 4.1.X): the game gives no price to a container with something in it (`HandoverExtensions.IsExchangeable`, asked by `Assortment.GetSchemeForItem`), and ours is sold with its battery inside. The flea market does not ask. `PdaInInventory.KeepPrice` gives it back, for our item only. The server was right all along, so a purchase sent to the server proves nothing about the trader screen.
  - With free look the player can look at the place where it is turned over (Joel saw it flip there). `BatteryChange.GoesBack` turns the hands back around the eyes, below what the camera sees; without free look it is 0. Seen from there with `GAZE=45 RENDER=render_gaze.py .work/bat2/go.sh`.
  - The batteries are drawn by `tools/model/make_batteries.py` (labels, ends, contacts; no real brands). Their outer sizes are what the hands are fitted to: do not change them. The label's middle is on +z with -y up, which is what the player reads.
  - Battery key: the change waits up to 4 s for the hands, longer while the PDA comes out, starts or is wiped, and says "Your hands are busy" when it gives up. While it waits the mouse and the thumbs are let go (`BatteryIsAsked`): moving the mouse keeps the thumb over the pad, and so the change never began (Joel, 2026-12-28).
  - Works with UI Fixes and Flogger (Joel, 2026-12-28), without touching them: UI Fixes hides the name of one-cell containers two frames after `UpdateTag`, so `NameStays`/`KeepNames` (LateUpdate) show it again when there is no tag. Flogger's menu line says what the flea would have paid; `PdaItem.ShortSell` cuts that off on the PDA only, keeping its id and what it does.
  - Map level keys (PgUp/PgDn, F12 "Keys"): `IMapSource.ChangeLevel`. Dynamic Maps: the PDA's own following view keeps following on the picked floor (`_levelTimer` put off, `KeepLevel`), and so does the large view once the map was dragged; 1.3.0 has no such timer, there the map stays where it is. Test: `.work/levels/run.sh` in the 5.0 tree. Satellite: `_picked` and `FloorSteps`. OK follows again.
  - "Battery life" (F12, Realism, 0.25 to 10) multiplies the minutes of every battery. Always ask `Settings.Lasts`, never `Minutes` directly.
  - Performance pass 2026-12-28: our own garbage is 24 bytes a frame while away and under 1 kB at rest on any page (`ONLY=33` in `.work/run23`). The camera is made and joined once while the raid loads (`BackCamera.Warm`), a metal case is handed over one picture a frame, and the log line says "while memory was tidied up" when a garbage collection fell into our own work. Unproven: that this was behind the 177 ms (map) and 56 ms (settings) frames on 4.1.
  - "Start-up time" (F12, Realism, 0 to 2 s, default 2) is the length of the start-up screen, `Reboot.StartUp`. Joel wants it only to go quicker, never slower than 2 s; 0 skips it. A restart for another interface keeps its own time.
  - Batteries come from the pockets, the rig and the backpack, with the cases in them (`CarriedPda.ItemsCarried`), but not what the player has not searched yet (`ISearchController.IsItemKnown`) nor what is in another PDA. The PDA itself works from anywhere in the gear, also the backpack and the secure container (Joel, 2026-12-28): never bring back a message about where to carry it. Its icon in the inventory shows the charge of the battery inside ("73/100", `ShowCharge`), as the game does on the battery.
  - "Unload battery" in the menu of the right mouse button: `PdaInInventory.OfferUnload` adds one of the game's own dynamic lines, `Unload` moves the battery. The sign on the dark screen blinks (`PowerView.Blink`).
  - Grey on the trader screen although it had its price (seen in 4.1.X): `TradingItemView.SetContainerCanvasGroup` dims every container with contents; `KeepLit` undoes it for the trader's. The sign SPEC goes by the class `SpecItem`; `MarkSpecial` sets it. Not by patching `ItemViewFactory.GetSpecialIcon`: 5.0 has that inlined.
  - It is listed under Special equipment in the handbook. Its parent stays a simple container: the game makes the room for the battery from that.
  - Battery sign (`BatterySign`, `BatteryLook`): a frame with a bar, or with "Battery percentage" a solid one with the number on it. "Battery colours": Theme, GreenToRed, Plain. It belongs to the clock: beside it in the corner (on the rail below it), a thin line, 27 to 30 units wide (`Skin.Battery`), the number on it. At 22 units Joel could not read it. Pictures for the screen are read without mipmaps (`ReadTexture(..., mips: false)`): the battery's had them, and in 4.1.X only its bar and its number were to be seen, never the frame. The preview cannot show that. `PdaScreen.FitTabs` shares the room by the measured widths, because the game's letters are about 19% wider than the preview's (`WIDER=1.19`, "many" in `.work/ui_bat`). The first one was 15 high with thick lines after the tabs, and looked out of place. `Skin.Of(kind, sign)` makes the room; the previews are `.work/ui_bat` ("battery").
  - Metals: they were made from the paint's pictures, and every dimple and stain of the paint became a blotch in a mirror. Now they have their own relief and sheen (brushed lines, dark corners): `build_pda.py -- <folder> 2048 metal`, then `tools/model/pack_metal.py <folder> assets/model/build`. Two channels each in BC5 and the gloss in BC4, because the ordinary formats have 31 steps. Add `cpu` to bake beside a running game. The shelved devices have none and use the paint's relief at a tenth.
- **1.0.0** (2026-12-27, 4.1 and 5.0). Installed in all three installs, zips in `dist`. **Not run in a raid yet.** 262 tests, both simulations (231 runs) and all checks pass. Committed and pushed to the fork, not released.
  - Only the Field PDA ships. The rugged tablet and the console are shelved: their files and the `Device` setting are built in with `-p:AllDevices=true` (`ALL_DEVICES`). The simulations define it, so the shelved code stays tested. The DLL went from 20 MB to 9 MB.
  - Black shade and sand-coloured snow in the camera (5.0, seen in a screenshot): TraceSix replaces the light of the sky and only gives it to the player's camera and the scope's. `Compat/BouncedLight` asks for it with `TraceSixApi.AttachTo` / `Detach` (same in TraceSix 1.2.3 and 2.0.0), only after the camera has drawn twice: TraceSix knows a camera of the game's list from its first `Cull` on. The snow of Seasons Restored was there all along. In the log: "The camera has the light of TraceSix".
  - The setting is called "Video frames per second" now. Say frames per second, not pictures a second.
  - Mod page: `MOD-PAGE.md` and `docs/page` (made with `.work/page/prep.py`, `build.py`, `pack.py`). It shows and names no other mod that is not needed or worked with: nothing of SMOKER. The links work once `docs/page` is on `main` of the fork.
- **0.32.0** (2026-12-27, 4.1 and 5.0). Installed in all three installs. **Not run in a raid yet.** 262 tests, both simulations (231 runs) and all checks pass. Not committed.
  - Video stabilizer (`SteadyView` in Core, setting `Steady`: Off, On, Strong; only in video mode, the viewfinder shows it too). Turning: two low-passes in a row whose rate grows with how far the view has got ahead. The lens keeps its place at the hands (smoothed in the view's own frame), only the height of the eyes is smoothed in the world, by 6 cm at most: any farther and the case is in the picture.
  - Flash in video mode is a steady light (`BackCamera.Shines`, `Darkroom.Shines`): the lamp of `BackLight` with the settings of the light, aimed where the lens looks. It ends with the flash setting, photo mode or the camera. The key light (`Torch`) still needs the pistol out.
- **0.31.0** (2026-12-27, 4.1 and 5.0). Installed in all three installs. **Not run in a raid yet.** 260 tests, both simulations (229 runs) and all checks pass. Not committed.
  - Continuous Load Ammo (`MagazineLoading`, found by type name, 1.2.0 and the author's unreleased 5.0 branch `dev-spt5.0`): its `LoadMagazine`/`LoadMagazineAsync` wait until the PDA is away (`PdaController.MayLoad`). It stops as soon as anything comes into the hands, so `Hands.LoadsMagazine` (the game's `_loadProcess` outside the inventory) holds the weapon back until 2 s after the last magazine. With empty hands 1.2.0 finds no caliber: a postfix gives it that of the stowed weapon. While its key is held the wheel is not the PDA's. `.work/cla_hook` tests the hooks with real Harmony.
  - Black sky in 4.1 (0.30.0, seen in a video): CloudSix sets `forceRenderingOff` on the game's dome (`TOD_Components.AtmosphereRenderer`) and hangs its sky on `FPS Camera` and `BaseOpticCamera(Clone)` only. The black also pulled the exposure up, so the ground was washed out. `Compat/CloudSky` (4.1 only) puts our camera in `DynamicClouds.opticCam` and calls `VolCloudRenderer.SetupCloudCommandBuffer` itself, both on opening and on closing: CloudSix cannot take its buffer off a camera that is gone, and scopes would lose their sky. Without those members the game's own dome is shown while our camera draws. In the log: "The camera draws the world: sky CloudSix's, ...". 5.0 is not affected, its CloudSix goes by the kind of camera.
- **0.30.0** (2026-12-27, 4.1 and 5.0). Run in one raid in 4.1.X (Customs): the camera draws the world, only the sky was black. 260 tests, both simulations (218 runs) and all checks pass. Not committed.
  - Installed in all three installs.
  - Black camera in 4.1 (0.29.0, with TraceSix, ReflectSix, CloudSix and FogSix installed): the log said "picture is empty", which is true for broken numbers (NaN) as well as for real black. **Cause not proven**, but 0.30.0 drew the world in a raid at the first step, without a repair: the switch-off at the end of the frame very likely fixed it. Suspects then: FogSix and ReflectSix patch `TOD_Scattering.OnRenderImageNormalMode`, take our camera for the player's own (it has no `OpticComponentUpdater`) and keep a history for each camera; and we switched the camera off in `onPostRender`, before its image passes. Now `LensEnd` switches it off at the end of the frame, and `BackCamera.Repair` makes the camera anew with one thing less (`SecondView.Steps`) each time the picture stays empty, down to a plain camera. What worked stays until the game is closed. `PlainMist` runs a reverse-patched copy of the game's method, past other mods' patches. In the log: "The camera's picture is empty, n% of it are broken numbers. On the camera: ...", then "The camera has a picture, <what it does without>": that names the culprit.
  - Metal cases and more colours: `Finishes.cs` in Core, `DeviceFinish`, `T_*.mask` beside the meshes ("finish" mode of `kit.py`). Stones set into the case were removed in 1.1.0 (Joel: silly); do not bring them back. A metal is baked into the case's own pictures, and `_Cube` mirrors a made-up room as bright as `RoomLight.Stops`. 5.0 has no `Cubemap.SetPixels`: `Keep` fills a cube `RenderTexture` with `Graphics.CopyTexture`.
  - F12 menu: `Tuning` = advanced only, `Inside` = hidden because the PDA has it on its pages. Never hide a key.
  - Gone by request: the dirt that fell on the glass (`GlassDust`). `WipeStyle.Light` stays, light rain uses it. Shelved by request, it did not work well: automatic brightness. A copy is in `.work/shelved/auto-brightness`, and it is in git up to 351df75 (4.1: 424a396). It is back since 1.1.0 (9c27ba4), with a wider range; see 1.1.1, dev build 3.
- **0.29.0** (2026-12-27, 4.1 and 5.0): a pistol with an empty chamber is loaded after the PDA is down; the camera draws larger and scales down, bigger photos and videos. Installed in all three installs, run once in 4.1.X: the camera was black. Not committed.
- **0.28.0** (2026-12-27, 4.1 and 5.0). **Not run in a raid yet.** 254 tests, both simulations (208 runs) and all checks pass. Not committed.
  - Snow gone after closing the camera (5.0): while our camera takes the scope camera's place in `RenderStack._renderers`, Seasons Restored releases its CommandBuffer, adds it again when the scope is back, gets an ArgumentNullException and switches all its snow off. `Compat/SecondView` takes the buffers off the scope camera before it leaves the list (`Loosen`) and puts the ones that are still alive back (`Fasten`).
  - The Dossier theme (paper) is gone, by request: do not bring it back. The colour set `PdaTheme.Paper` stays. A config with it falls back to Zone.
  - Thumbs: every action says what it does (`Deed`, on `ScreenButton.Does` and `PdaController.Press`), and `DeviceUnit.Button` knows which key that is on each device. The keys beside the pad are moving parts now (`tools/model/split_keys.py` cut them out of the meshes; run it again after building a mesh). Poses: "keys" in `units.json`, solved by `fit_keys.py` into `keys.json`, written by `write_units.py` into `Units.Keys.cs`, checked by `check_keys.py`. `PadThumb` has a weight for each key. The console has a left `PadThumb` too (cross, left touch pad); when the left hand is busy, the stick does the same. The hand slides along the edge for far keys, and `ArmPoser.Slid` keeps the PDA in place meanwhile.
  - Videos: MP4 (`Mp4File`, Media Foundation through raw function tables, H.264 on the graphics card if it can, AAC) with the sound of this process only (`GameSound`, WASAPI process loopback, Windows 10 2004 or later). At most `FilmMaker.Longest` = 300 s. No MP4 possible: AVI without sound as before; no sound possible: MP4 without. A warning in the log says which.
  - Trap: Stopwatch in Unity's Mono counts from another zero than QueryPerformanceCounter, which the sound's times use. `FilmMaker.Now` is the one clock for both. `.work/monohost` runs a net472 program on the game's own Mono, `.work/tone` films beeps with it.
- **0.27.1** (2026-12-27, 4.1 and 5.0). Review of the whole code. Installed in all three installs. **Not run in a raid yet.** Committed and pushed; the GitHub release is still 0.27.0. 250 tests, both simulations (208 runs) and all checks pass.
  - `Glass.Destroy` forgets `_latest`: with reflections at 0, a change of interface or device left `Glass.Match` with a destroyed material.
  - `FilmMaker.Wait` has one time limit for all its threads (closing the game took up to four times as long). The unused aim part of `PosePlayer` is gone; one `SkySense.Walls` for all rays.
- **0.27.0** (2026-12-27, 4.1 and 5.0). **Not run in a raid yet.** Installed in all three installs. Committed and pushed together with 0.23.1 to 0.26.1, and the first GitHub release. 251 tests, both simulations (208 runs) and all checks pass.
  - Idle: `IdleMotion` has seven moments, dealt like shuffled cards. `GlassDust`: dirt falls now and then and is brushed off (`WipeStyle.Light`). `PressFeel`: what a press does to the case.
  - Taken out while looking down it comes from below the view (`PdaPoses.HangsBack`).
  - Video: `FilmPicture` (JPEG), `FilmFile` (AVI), `FilmMaker` (threads, `FilmPace`), `Compat/FilmReader`. 5.0 has no AsyncGPUReadback, so `Compat/CardCopy` copies on the render thread with Direct3D 11. 800 x 600, no sound, folder `PDA Videos`. The live picture is always 60 a second; the setting is for videos only.
  - SMOKER: `SmokerLink` finds `Smoker.Client.TabletLink` (2.1.1) by name. `UpdateSmoke`: the right hand takes the PDA to `PdaPoses.Smoking` (vault mechanism), the left arm waits out of view (`_smokeArm`), then SMOKER's own gesture poses it through `ArmPoser.Lay`. Smoker never drops the cigarette for the PDA. `Alt` + `L` asks for a look; by itself only after 4 s without use and 45 s after the last.
    Measured in `.work/smk`: `e.py` (all holds, gestures, throws, two gloves, three devices: nothing nearer than 23 mm), `arm/` (the real code of both mods on a bone chain: 0.00 mm off the cigarette). `gen.py` cuts Smoker's methods out by name.
    The simulation has a stand-in for Smoker in `.work/smfake`; keep its rules like `ArmedSmoke.Tablet.cs`.
- **0.26.1** (2026-12-27, 4.1 and 5.0). **Not run in a raid yet.** From Joel's raid with 0.26.0:
  - Camera: `Compat/SecondView` puts our camera in the scope camera's place while it is open. 4.1: `TOD_Scattering` for the sky, the scope's `GPUInstancerManager`s for plants, `DistantShadow` buffers; `OpticCameraManager.Camera` is lent only while it draws. 5.0: registered in `RenderStack` as the optic camera, the scope's Snow and HiZ entries saved and put back. `BackCamera` keeps one camera for the raid (`Wake`, `Rest`). Log: "The camera draws the world: ...".
  - Photos: `Darkroom.Exposure(bytes)` protects bright parts, `Written` turns the film curve's linear light into file values. Flash: `PhotoFlash`, `PdaFlash`.
  - Brightness: `SkySense` (32 rays up, one to the sun, no reading back) + `Surroundings.Stops`, the same in both versions. `LightMeter` is gone: with it 4.1 read about -6 stops by day, like night. Exposure is evened out only when it is known (both `PrismEffects` limits the same, CloudSix), around 0.9.
  - Reload: `ClientFirearmController` has its own reload methods that do not call the base, so `HandRequests` patches both.
  - Turning beside the pistol: `TurnTrail`. Half the jolt when the view stops, 1.7 instead of 4.7 thousand degrees/s2 at 120 degrees/s.
  - Putting away beside the pistol: `GunClearance` frees the whole way down first, and `IsBesideGun` stays true until the PDA is below the gun, or Stance Overhaul takes the pistol back through it.
  - Taken out it comes up at the usual distance first (`HoldDistance.Comes`). Inspection: the hands are on animator layer 1 in 4.1 and 0 in 5.0.
- **0.26.0** (2026-12-27, 4.1 and 5.0). **Not run in a raid yet.** Installed in `H:\5PT`, `H:\SPT4.1.X` and `H:\SPT4.1.X FIKA`. 243 tests, all checks and both simulations (100 runs) pass.
  - Pistol out: `GunClearance` keeps the device 2.5 cm clear of the gun and calm while strafing (it takes the gun's resting place, not its sway). Actions that need both hands go through `HandRequests` and `PdaController.MayUseBothHands`: a reload switches it off and lowers it first; a quick reload drops it at once with the screen on (`PowerSwitch.StayOn`). It comes back by itself. Taking the round out of the chamber, the magazine out and folding the stock start from the key as item moves, no gun method is called: `PdaMouse.BeforeUnload` catches those three keys and presses them again once the PDA is down, and `Hands.NeedsBoth` knows their operations.
  - Camera: `Compat/WorldCamera`, a camera of our own with 50 degrees of view, replaces the borrowed scope camera (another mod may switch that one off). The light shines from the case (`Beam`), not from the head. The console shows no camera or light options.
  - Water: `Runoff` takes the drops that leave the glass over the case to the lower rim, where they hang, stretch and fall. Nothing pools (`WetGlass.Near`). Smears and streaks have no colour of their own; `Glass.Match` gives them the look of the glass, so they only bend the page and the light.
  - Put away from close to the eyes: it goes back first and then down (`StepsBack`, `HoldDistance.Back`); the setting is not touched.
  - Taking it out while examining the weapon: `Hands.StopInspecting` ends the operation as the game does on a trigger pull and fades the arms to the idle state, or the weapon would stay up for the whole 3.3 s. Only for ExamineWeapon.
  - A click beside the layers list closes it and still does its own thing.
  - Look at in a raid: the camera picture (cannot be tested offline), the arms when the examining is broken off, drops at the rim, the film after a wipe.
- **0.25.0** (2026-12-27, 4.1 and 5.0). **Not run in a raid yet.** Installed in `H:\5PT`, `H:\SPT4.1.X` and `H:\SPT4.1.X FIKA`. 236 tests, all checks and both simulations (69 runs) pass.
  - Brightness follows the real light: replaced in 0.26.1, see there. `ScreenGlow`, `RoomLight`; "Action: light around the player" in the log every 20 s.
  - Camera on the back of both tablets (`BackCamera`, now `Compat/WorldCamera`, `Compat/PictureReader`, `CameraView`, `Darkroom`); photos in `<SPT>\PDA Photos`. Key `]`, both hands. Light on the back (`BackLight`), key `[`, only with the pistol out. The console has neither.
  - First take-out: Dynamic Maps stays open but at rest while the PDA is away (`IMapSource.Rest`), instead of loading its maps again each time; 5.0 uses the game's classes ahead while the raid loads (`FirstRuns.Wake`: 257 classes, 591 functions); every page is shown once during the warm-up. The 10 s log line names what the longest frame went into (`WorkWatch.Note`).
  - Blurry model in 4.1: textures made at startup were cut to a quarter by the quality level the game starts with (`Compat/FullSize`).
  - Doors and pickups show the hand (`Reach`), round trails (`WetStreak`), choice of pointer, no "Pages" group in the settings.
  - Look at: the log lines above, scopes after using the camera, the picture's brightness, the light's strength.
- **0.24.0** (2026-12-27, 4.1 and 5.0): automatic brightness (`ScreenGlow` in Core, `RoomLight`): inside 75%, outside 110%, eased, divided by the exposure that eye adaptation sets (CloudSix writes both `PrismEffects` limits each frame, 0.5 is its usual value; its code is GPL-3 and was only read). One `_EmissionPower` a frame at most, no page redraw. Settings "Wipe when covered" and "Least time between wipes". Rain: finer drops with uneven outlines, a drop that sits swells until it lets go, a running one leaves a wet streak (`Smear`, lasts longer than `Streaks`). Snow: `SnowSkin` draws a net twice as fine as the one that is calculated, frayed at the edges, over several frames, with a relief picture. The Terminal theme is replaced by **Dossier** (paper case file, index tabs on the right); an old setting "Terminal" falls back to Zone. Water on paper maps is blue. 221 tests, all checks and both simulations (41 runs) pass. **Not run in a raid yet.** Look at: brightness when going in and out, with CloudSix at night; how fast drops grow; the snow's edges; the Dossier in the game's font. Installed in `H:\5PT`, `H:\SPT4.1.X` and `H:\SPT4.1.X FIKA` (2026-12-27). Uncommitted.
- **0.23.1** (2026-12-27, 4.1 and 5.0): the right hand lets go calmly (`HandJoin.Low`): it comes off beside the case and sinks out of view before the game's pose takes over. Before, that blend happened in view (3.5 m/s, 800 degrees a second; now 1.5 and 220). Names on both maps have a hairline edge (`Palette.NameEdge`, `NameGrow`) instead of a thick one that hid half of each letter. The PDA always comes out in both hands and the handgun is put away, until the player asks for both (`ToggleDraw`; changing the device keeps it). The wipe is one swing: the hand is already going left when it touches, is quickest in the middle and never stops on the way; off the glass the fingers hang a little bent. 4.1 only: Stance Overhaul (`Compat/StanceOverhaul.cs`). 218 tests, all checks and both simulations pass. The handgun asked for while it is still being put away comes back after that (`_gunAgain`). Installed 2026-12-27 in `H:\SPT4.1.X`, `H:\SPT4.1.X FIKA` and `H:\5PT`. **Not run in a raid.**
- **0.23.0** (2026-12-27, 4.1 and 5.0): the map comes from Satellite or Dynamic Maps (`PdaMap`), with choices for what is on it and a list of layers; rain and snow can be seen and build up; TraceSix no longer blanks the page; the sun in the glass is hidden behind the head. 198 tests pass. Two reviews of the new code are worked in. Installed 2026-12-27 in `H:\5PT` (the 4.1 build in `H:\SPT4.1.X` and `H:\SPT4.1.X FIKA`). Played in `H:\SPT4.1.X`: the Satellite map works. Look at: the first connection to Satellite, "Satellite: line closed" in the log (its time in a frame), how much snow and rain there is, "the PDA's own work" while it snows.
- **0.22.1** (2026-12-27): review of the whole code, nothing new for the player. Everything that a raid leaves behind is cleared in one place (`Leave`), an error while putting the PDA away no longer repeats, a PDA that the game destroys gives the weapon back, theme changes no longer tint pictures, the map gets its own colours back at once. Speed: `PlainMath` (vector maths without calls into the game, for `PdaController`, `ArmPoser`, `PdaPoses`), `FirstRuns` in `WorkWatch.cs` (compiles the mod's methods ahead), long lists and the map in steps. 163 tests pass, `.work/run` 27 runs 0 wrong, all interop checks pass, every page and movement is the same as before. **Not run in a raid yet.** Look in the log for "Compiled ahead", "the game took" (whose time the switch to one hand is) and the longest work in one frame.
- 0.22.0 (2026-12-27): the map of Dynamic Maps is drawn in the colours of the theme (setting "Map in theme colours", on). `MapInk` (Core) gives every kind of ground its colour, `MapPaint` recolours the live map and gives the colours back when it is shown elsewhere. 169 tests pass, all interop checks pass. Installed in `H:\5PT` on 2026-12-27. **Not run in a raid yet.** Look at: names on the map with every theme, the first seconds after taking it out, the player's own map screen (must look as always), changing floors.
- 0.21.0 (2026-12-27): three devices to choose from (setting "Device": Field PDA, Rugged tablet, Handheld console). Changing it while one is out puts that away and takes the new one out, on the same page. Each device has its own model, grip, thumbs and wipes. 166 tests pass, all interop checks pass. Played on Woods 2026-12-27 without exceptions from the mod: all devices, all themes, one hand. Not covered: rain and snow, putting it away with the key, extracting. Longest work in one frame: 34 ms changing colours, 26 ms first time out, 21 ms new pages and one hand.
- 0.20.0 (2026-12-27, installed for a few hours, never played as far as known): four interfaces (Zone, Terminal, Handheld, Field, since 0.24.0 Dossier instead of Terminal; players see "Theme") with a restart animation that comes back to the same page and line, a lowered hold one wheel notch below the furthest, a new wipe in three variations.
- 0.19.0 was played, without exceptions from the mod. The user found the wipe poor (it came from behind the tablet, and not in one sweep); 0.20.0 replaces it.
- Look at first in a raid: changing the device (also from the F12 menu, and interrupted), the restart with the map open (`DynamicMapsBridge.Refit`), the font of the Handheld theme, the wipe, turning with the mouse while it is lowered, one-handed mode (never tried in a raid).
- 0.17.0 was played: inspect clipped and bent joints oddly, first pull-out had a frame spike. Both are addressed in 0.19.0. 0.18.0 was never installed.
- SPT 4.1: branch `spt-4.1`, worktree `H:\SPTMods\TP9M-FieldTerminal-4.1`, same version number. Its CLAUDE.md says how it differs and how to bring changes over.
- **GitHub release:** v0.27.0 on the fork, a pre-release for Maximozev and testers to try. One post with both zips, `-SPT5.0` and `-SPT4.1`; the tag is on `main`, the 4.1 source is the branch `spt-4.1`.
- The smoking part needs SMOKER 2.1.1, which is committed locally only (branches `cigars` for 4.1 and `cigars-5.0` for 5.0; any newer SMOKER must contain those commits). Release it before announcing that feature.
  - The contract, checked against the installed 2.1.1 DLLs of all three installs: assembly `Smoker.Client`, public static class `Smoker.Client.TabletLink` with `int Step(int holds, bool free)`, `string Look()`, `string ToLips()`, `bool Palm(float[12] from, float[14] to)`, `void Fingers()`. Answers of `Step`: 1 smoking, 2 due, 4 asked, 8 busy, 16 homeward.
  - Nothing here depends on SMOKER's version number. As long as those names, parameters and numbers stay, a SMOKER update needs no change here. Without them the cigarette stays in the lips while the PDA is out (log: "SMOKER is different from what was expected").

## Rules

- Branches, pushing and releases: see "READ FIRST" at the top. Commits, pushes, releases and pull requests only when asked.
- Keep the GUID `com.maximozev.fieldterminal` and the folder `BepInEx/plugins/TP9M-FieldTerminal`: it replaces the original in place.
- The version is in `Directory.Build.props` and `src/FieldTerminal/Plugin.cs`; the README names it too, with the number of tests.
- No README in the release zip. Player-facing text is short.
- Nothing from the S.T.A.L.K.E.R. games, and no meshes or sounds from Tarkov, in the repo. They stay in `.work/`, which is ignored.

## Design decisions

- The design of the PDA is liked: refine it (worn, vanilla, not futuristic), never replace it.
- All devices show the same interface; only the case and the hands differ. No brand names, logos or parts of real products on them.
- The mouse is always on the PDA's screen while it is out; there is no setting for that. Holding the right mouse button turns the view, the free look key looks around. Walking keeps working. The inventory stays closed.
- It is just pulled out and put away: no belt or pouch, in words or sounds.
- Animations are calm and natural: no flips or flourishes, not fast. The exception, by request: looking the PDA over (`InspectMotion`) has a quick flick of the wrist, `Snap`.
- The wipe is one sweep, right to left, with the hand in front of the tablet all the time, never from behind it. A wipe clears the whole glass (the user's wish): what the glove's edge has passed goes, up to the frame, and nothing new lands for 1.5 s after it. Behind the glove `WetGlass.Smears` leaves clear, thin films that narrow and are gone within about half a second. A wipe that is broken off half way clears only that half. `.work/smearsee` draws it.
- Lowered, as much of the case's upper edge stays in view with every device (`PdaPoses.Lowered` takes its height).
- After the wipe the right hand drops straight down out of view; on the console it must not drift along the lower edge.
- The mouse turns the view only while the PDA is lowered or the look button is held.
- Drops and snow are dynamic (tilt, jolts, wind, how hard it falls), never a fixed overlay.
- Every action in and out of the PDA is logged through `ActionLog`. Do the same for new ones.

## Code

- `src/FieldTerminal.Core`: rules and movements without the game, unit tested. `InspectMotion`, `IdleMotion`, `WipeMotion`, `WetGlass` (drops, flakes, the case), `Shake` (what the water feels), `Themes`, `Reboot` (the stages of the restart), `DeviceUnit` (everything that differs between devices), `UnitSwap` (when one is changed for another).
- `src/FieldTerminal`: the game side. `PdaController` runs everything, `ArmPoser` places the arms, `PdaPoses` has the poses, `PdaScreen` and the pages draw the screen, `DeviceModel` loads a device's mesh and textures a little each frame, `Skin` says where everything is in each interface, `BootView` draws the restart, `DeviceWeather` hands the weather to the game (`Weathering`, `SnowCover`, `WeatherLook` in Core make it), `Glass` the materials, `GlassPasses` what is done to the glass between the game's steps of drawing, `PdaMap` is the only way to the map, `Settings` the options, `WorkWatch` the timings in the log.

Another device: a model script like `assets/model/build_console.py`, textures through `tools/model/pack_textures.py`, an entry in `tools/hand_preview/units.json`, then `fit_grip.py`, `fit_index.py`, `fit_thumbs.py` (one at a time, they all write `units.json`), the wipes, `write_units.py`, and a description in `Units.cs`. `Units.Hands.cs` and `WipeWays.cs` are generated.

Satellite (`src/FieldTerminal/Satellite`, `Core/Satellite`): our own client for the pages its server part serves at `/satellite/` (`api/maps`, `api/places`, `api/things`, the stream `api/stream`, picture tiles). `SatelliteLink` listens on a thread, `SatelliteWorker` opens and colours pictures on another, `SatellitePlan` decides what is drawn. The tiles are WebP; `Vp8Picture` is our own reader, written from RFC 6386. Satellite is CC BY-NC 4.0: never copy its code, lists or pictures, never ship them, and keep its credit on the map.

Traps:

- The glass has the mark of the hands only between `AfterGBuffer` and the snow (`GlassPasses`). After that it must be 0, or TraceSix's pass OBJCLEAR blanks the page. In Unity 2022 a surface whose shader sets no stencil also wipes the case's mark.
- The sky mirrored in the glass does not know the player: `HeadShade` and `GlassShadow` hide the sun behind him.
- Meshes have to run clockwise seen from outside: the game's shaders leave out the back. All drops and flakes were invisible because of that until 0.23.0. A test checks it.
- Snow and drops on the case use the shader of the case, not that of the glass, which glows.
- Markers of Dynamic Maps are hidden with a see-through group only (`MapMarks`), never switched off: the player's own map shows the same ones.
- A map that Satellite does not have fails for that raid only, or the page would go back and forth between two maps.
- The map on the PDA is the player's own map, moved over. Whatever is changed on it has to be given back. Its drawings are meshes with a colour per point; all maps use the same few colours (`MapInk.Legend`).
- The game squashes the arms in depth (`RibcageScaleCurrent`, 0.80 at a field of view of 65). `ArmPoser` works in the collarbone's space with `TransformPoint`/`TransformVector`; one average scale puts the hands inside the case.
- The page has to lie in front of the case's own glass (`DeviceUnit.Front`), or the screen is black.
- The elbow is a hinge. Do not turn it sideways to reach a place.
- `Hidden/Snowy` paints snow on everything whose stencil & 3 is 0. The case uses `_StencilType` 2; the glass is in render queue 2010, water and flakes in 2011, and `GlassPasses` finds them by that.
- The 14 colours of a theme must all differ: a change of theme finds each part of the page by its old colour. A test checks it, and that the text can be read.
- Weather: `RainController.IsCameraUnderRain`, `Intensity`, `FallingVectorV3`; in winter it is snow.
- `LookX`/`LookY` are only above zero while the game's free look key is held.
- BepInEx overwrites `LogOutput.log` at every launch: copy a raid's log first.

## Build and check

```
dotnet run -c Release --project tests/FieldTerminal.Core.Tests
dotnet build -c Release src/FieldTerminal/FieldTerminal.csproj -p:GameDir="H:\5PT" -p:DeployToSpt=false
python tools/package.py
```

Before installing, also run `jitcheck`, `patchsig.cs`, `icallcheck.cs` and `ptrtrap.cs` from `SPTStudy/tools` on the built DLL. Install only with the game and the server closed, after backing up the files that are replaced and the settings file.

## Animations: measure, do not judge by eye

Local only, in `.work/` (it needs the game's glove mesh):

- `NOPIC=1 bash .work/seqs.sh 64 two one look wipe snow idle walk mouse` plays the mod's own code outside the game, then `python .work/measure.py sq_two sq_look ...` lists joint angles, hands in the case and speeds. `!!` is past what a real joint can do.
- Known and out of view: with the PDA scrolled closest the left forearm turns 108 degrees; walking and turning reaches 103 for a moment.
- `.work/fit3go.sh` (`wipefit3.py`) fits the wipes, `.work/putwipes3.py` writes them into `WipeMotion.cs` and, through `units.json`, `WipeWays.cs`, in both trees. `.work/wipeseq` plays the mod's own wipes and `.work/wipesee.py <Pda|Rugged|Console> <way>` measures them: speed of the fingers, joints, hands in the case.
- Previews of the real screen code: `.work/uimap` (with the map in the theme's colours: `bin/Ui.exe looks 740 looks` draws every interface and the restarts) and `.work/ui_devices` (plays the sequences; `seqs.sh` and `wipeseqs.sh` build it and write into `.work/ui` and `.work/uiw`, which are only output folders now). `measure.py`, `par.py`, `clip.sh` and the like read those recordings, so play the sequence first.
- `.work/checks.sh <dll>`: the four interop checks.
- `.work/par.py`, `.work/par2.py`: rendered stills. `.work/clip.sh`: the clips in `docs/forge`.
- `tools/hand_preview/measure.py <Device> .work/thumbs.json <runs>` measures the other devices; `PDA_UNIT` picks the device in the preview, `sequence.py` and `wipefit.py`.
- `.work/stills.sh <Device> <name> <width> <samples> eye hold near low one` renders the holds. It works in `.work/dev`, the copy in which 0.21.0 was made (with its built previews): bring the sources there up to date first.
- `.work/run` (`dotnet build -c Release .work/run`, then `bin/Run.exe`) runs the real `PdaController` against a stand-in for the game and changes devices in every interrupted way.

`tools/hand_preview` repeats the C# arm solver and the drops in Python: change both together.
