# PDA durability: how to build it (research 2026-12-29)

**All of it is built:** the condition, the four patches, the server part, the setting and the damage on the screen since dev build 23, the damage on the case and the lost battery cover since dev build 24.

Verdict: the game's own durability (`RepairableComponent`) works for the PDA on both versions, with three small client patches, one guard, and some server data.
- 4.1: proven offline with the game's own classes on the game's own Mono. Not run in the game.
- 5.0: every patch target exists, is not inlined, and the code compiles against the interop. Never run. The first raid test has to be on 5.0.

Working code: `proofcli/Proof.cs` (class `Wear`, 4.1) and `compile50/Wear.cs` (5.0). Output: `out_client41.txt`, `out_server.txt`.
Rerun: `bash runcli.sh`. `low.sh` keeps it on 2 slow cores at low priority.

## Decided since

- Both tablets wear, the first PDA and the Field PDA-7M v2.
- Only Mechanic repairs them.
- The battery cover can get lost on both, from condition 45 down. A repair brings it back. Without it the change of the battery leaves out the cover.
- It wears by raid hours carried, 30 until it is worn out. Joel has not said anything against it.
- The scripts and outputs named here are in `.work/durability` on Joel's PC, not in the repo.

## What was wrong in the starting assumptions

1. **Adding the component is not enough.** `ItemDeserializer.CreateItem(Item, UnparsedData)` and `GetItemProperties(Item)` only know components that are a *member of the item's class*. `SimpleContainer` has only `Tag`. So the saved value is not read (warning "No such field or property Repairable in SimpleContainer") and not written at raid end. Proven.
2. **`excluded_id_list` does nothing.** The client reads only `excluded_category` (`GlobalConfiguration.TraderRepair.ExcludedCategories`), and the server's `RepairService` checks neither. `excluded_category` accepts a single item's id too (`ItemFilter.CheckItem` compares `TemplateId` first). Proven on 4.1. On 5.0 the class has the same members, and that it reads the same is inferred.
3. **The answer to a repair does not reach the PDA.** `ProfileUpdatesHandler.ManageChangedItems` fills the item's members from JSON, and there is none. Without patch 3 the PDA stays worn on screen until the profile is loaded again. Proven.

## Patches (client)

| # | Method | Kind | 4.1 | 5.0 (interop) |
|---|---|---|---|---|
| 1 | `EFT.ItemFactory.CreateItem` | postfix | `Item CreateItem(string itemId, string templateId, UnparsedData itemDiff)` | same |
| 2 | `EFT.ItemFactory.GetDiff` | postfix, `ref __result` | `UnparsedData GetDiff(Item item)` | same |
| 3 | `EFT.ProfileUpdatesHandler.ManageChangedItems` | postfix | `void (IEnumerable<Item> stashItems, FlatItem[] changedItems)` | `void (Il2Cpp List<Item> stashItems, Il2CppReferenceArray<FlatItem> changedItems)` |
| 4 | `EFT.UI.ItemUiContext.OpenRepairWindow` | prefix, guard | `void (RepairController repairController, ItemContext itemContext)` | same |

1. Adds `new RepairableComponent(item, shape)` for our ids, then reads `itemDiff["Repairable"]["Durability"]` itself. All callers of the item constructors go through this method: `JsonTypes.ItemConstructors` has one user. That covers profile, trader, mail, loot, clones and network descriptors.
2. Writes `Repairable` into the result. It can be null, then make one. This is the only way out to JSON: the raid-end profile (`InventoryDescriptor.OnJSONSerializing`), lost insured items, transfers and clones.
3. For changed items of ours, puts the server's value into the component.
4. With no repairer the window has `CurrentRepairer == null` and would throw. That happens when Mechanic is still locked, because `Repairers` lists only traders with `Info.Available`, and in the 5.0 data Mechanic has `unlockedByDefault: false`. Show a notification ("Mechanic is not available yet") and return false. The throw is inferred from the code.

**The template.** `SimpleContainerTemplate` need not implement `IRepairableComponentTemplate`. Use one shared `new KnifeTemplate { Durability = 100, MaxDurability = 100 }`: a game class that implements it, on both versions. On 5.0 pass `.Cast<IRepairableComponentTemplate>()`, so no class injection. Its repair losses stay 0. Keep it in a static field.

Use a set of ids, so that the Field PDA-7M v2 joins by adding its id.

## Server (`ItemSetup`)

- On the PDA's properties: `MinRepairDegradation = MaxRepairDegradation = 0`. **Required**: if they are missing, `RepairHelper` throws `InvalidOperationException`. With 0/0 Mechanic brings 42.5 to 100/100, although his quality is 0.7. With a weapon's 0.03/0.05 it became 97.7/97.7 (one run). Proven on both servers.
- `RepairCost`: 100 on 4.1, 65 on 5.0. That is about 275 roubles a point at Mechanic level 1 (factor 2.75 on 4.1, 4.2 on 5.0). Worn to 45: about 15,000. Fully worn: about 25,000.
- Do **not** set `Durability`/`MaxDurability` on the template: the 4.1 server would then put wear data on generated copies (`ItemHelper.GenerateUpdForItem`).
- Add the PDA's id to `Repair.ExcludedCategory` of every trader but Mechanic. In the stock data only Prapor, Skier and Mechanic repair. Do it once more at `OnLoadOrder.PostLoad`, for traders of other mods. The server itself does not refuse another trader; only the client's list does.
- Repair kits: nothing to do. `RepairKit.CanRepair` only accepts children of weapon, vest and armored equipment.

## Repair window

`ItemInteractionButtons` gives Repair for any item with the component (proven), not in a raid (`ItemContextInteractionsSwitcher.IsActive`). `RepairWindow.CreateRepairStrategy` picks `DefaultRepairStrategy` (no armor holder). The methods a trader repair uses have no weapon/armor check; those (`RepairController.HasRepairBonus`) are only reached for kits. `BuffComponent` may be missing. It will probably say "Repair will take out 0 to 0 points of maximum durability": harmless.
At durability 1 or less the game calls an item broken, so stop at 10. The slider can leave 99.9999: treat 99.5 and more as new.

## Wear

**Recommended: raid time carried.** 3 points for each hour in a raid with the PDA anywhere on the player, out or put away.

| Stage | Durability | Raid hours | Raids of 30 min |
|---|---|---|---|
| New | above 88 | 0 to 4 | 0 to 8 |
| 1 light | 88 | 4 | 8 |
| 2 worn | 70 | 10 | 20 |
| 3 damaged | 45 | 18 | 37 |
| 4 wrecked | 20 | 27 | 53 |
| lowest | 10 | 30 | 60 |

It never stops working. One setting: raid hours until worn out (30, 0 = off). The hours are a judgement, not from data.

Why not real time owned, the literal reading of "how long the player has had it": it also runs while nobody plays, so a PDA is wrecked after a holiday, and it needs a date of purchase that the game does not keep. **This is the user's choice, ask.**

Where: the client during the raid, about every 10 s, for each carried PDA. Raid end saves it.
- Survived: saved. Died: the server first takes the client's inventory, then removes what is lost (`SetInventory`, then `DeleteInventory`), so a PDA that is kept keeps its wear. Insured ones go back through `GetDiff` too; that the return keeps it is inferred.
- Crash: that raid's wear is lost, like everything else of the raid.
- Never wear it outside a raid: the server would not know, and repairing an item without `Repairable` in the profile throws there (`NullReferenceException`, proven). The profile is not damaged by that, inferred.
- Not in the hideout. Refresh the icon only when a whole point changes.

## Old profiles, missing or old client part

- PDAs bought before: no `Repairable`, become 100/100 (proven). The first raid end writes it.
- Client part missing or old: the value is ignored with a warning, no error. In the stash it stays saved. A carried PDA comes back from the raid without it and is new again.
- The server keeps `Repairable` as a normal, typed part of `Upd`. No profile fixer of either version touches it.
- **Fika: every player needs the same version.** The game sends the component by itself, but a player without patch 1 gets a `NullReferenceException` while the item is unpacked (proven on 4.1). Fika is in none of the installs, so nothing about Fika itself was tested.

## Traps on 5.0

- Do not patch `DefaultRepairStrategy.CanRepair`, `DefaultRepairStrategy.GetDegradationValues` or `ProfileUpdatesHandler.ApplyStashChanges`: they are inlined. The four targets above are not (`InlinedInto` is absent).
- Find the component by going through `item.Components` with `TryCast`, not with `is`.
- `Components.Add` needs `.Cast<IItemComponent>()`.
- Write numbers into JSON with the invariant culture, or a comma breaks it.
- `ManageChangedItems` has other parameter types on each version.
- No icalls and no class injection are needed.
- Patch 1 runs for every item in the game: compare the id first, and catch everything.

## If patching fails on 5.0

Keep a list in the server part: PDA id to points. The client tells it the raid time carried and asks for it at the start; a "Repair at Mechanic" line in the PDA's menu (the mod already adds lines there) calls a route that takes the money. No durability bar and no repair window, and an id that changes loses its wear. Only as a fallback.

## Test in the game, in this order

1. 5.0: old PDA shows 100/100. One raid, then restart: the value is still there.
2. Repair: only Mechanic is listed, back to 100/100 at once, and after a restart.
3. Mechanic locked: message instead of a broken window.
4. Die with it in a special slot. Lose an insured one and get it back.
5. The battery's number on the icon is unchanged. The game writes durability on icons only for armor.
6. The same on 4.1. Fika only with somebody who has it.

## Lost battery cover (Joel, 2026-12-29)
- Both tablets: from stage 3 (condition 45) the cover is gone, until Mechanic repairs it. The cover is a mesh of its own ("Cover", `BatteryBay`), so it is hidden, not modelled anew.
- The batteries then have to be seen all the time (now only during a change): `BatteryBay.Show/Close` hides them when closed. Show the battery that is really in the item, and an empty slot without one.
- `BatteryChange`: a way without `_opens.._opened` and `_closes.._closed` (cover swipe and push, and the cues Cover and Shut/Close). The hand goes straight to the battery and leaves after the last push. New sequence for tests, Hands timing and the simulation.
- `ArmPoser` left fingers and all inspects (`Look`, `Snap`, `Edges`) see the open slot: check that no finger goes into it. Snow and rain on the back: the slot stays free.
- Item icon stays with the cover. The damage video gets this as a type of its own.
