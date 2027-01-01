using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using FieldTerminal.Core;
using HarmonyLib;

namespace FieldTerminal;

/// <summary>
/// The PDA as a real item, with the battery in it, as Maximozev made it. There are two, and the one that
/// is carried decides which device comes out. Only when that is chosen in the settings and the server part is installed. Otherwise everyone has a PDA that never runs out.
/// </summary>
/// <param name="held">The device that is out, or null. Asked for with every look: one without it took the other one of two for the one to use, because only that had a battery.</param>
internal sealed class CarriedPda(Player player, Func<PdaUnit?> held)
{
    // Where a battery may come from, in this order. The PDA itself works from anywhere, so also from the secure container.
    private static readonly EquipmentSlot[] ForBatteries = [EquipmentSlot.Pockets, EquipmentSlot.TacticalVest, EquipmentSlot.Backpack], Anywhere = [.. ForBatteries, EquipmentSlot.SecuredContainer];

    private Item? _pda, _battery;
    private ResourceComponent? _charge;
    private float _nextLook;
    private string _reported = "";
    private (string Id, PdaUnit Unit)? _asked; // the one whose number key was pressed, until it is in the hands

    /// <summary>Asked for each time, because the setting can change during a raid.</summary>
    public static bool IsNeeded => Plugin.Settings.IsRealItem && Plugin.Settings.Device.Value == PdaUnit.FieldPda && HasServerPart() == true;

    /// <summary>The PDA only works with a charged battery inside.</summary>
    public static bool NeedsBatteries => Plugin.Settings.NeedsBatteries.Value && IsNeeded;

    private static bool? _hasServerPart;

    /// <summary>Null until the game knows its items, which is after the login. Also shown in the settings.</summary>
    public static bool? HasServerPart()
    {
        if (_hasServerPart != null) return _hasServerPart;
        if (Singleton<ItemFactory>.Instance?.ItemTemplates is not { Count: > 0 } known) return null;
        bool found = known.ContainsKey(new MongoID(PdaItem.Template));
        _hasServerPart = found;
        Plugin.Settings.ServerPart.Value = found ? Settings.Found : Settings.Missing;
        Plugin.Logger.LogInfo($"Server part: {(found ? "installed" : "missing, so the PDA works without the item")}");
        return found;
    }

    public bool IsCarried => _pda != null;

    /// <summary>The item's own ID, which it keeps from raid to raid. Null when none is carried.</summary>
    public string? PdaId { get; private set; }

    /// <summary>How worn it is: 0 is new, 1 as worn as it gets.</summary>
    public float Wear { get; private set; }

    /// <summary>Which device it is, or null when none is carried.</summary>
    public PdaUnit? Unit => _pda == null ? null : PdaItem.UnitOf(_pda.StringTemplateId);

    /// <summary>The device that should come out next, or stay out.</summary>
    public PdaUnit? Wanted => _asked?.Unit ?? Unit;

    /// <summary>The other kind, when one of each is carried. Null: not, or it was not seen yet.</summary>
    public PdaUnit? Spare { get; private set; }
    public string SpareId { get; private set; } = "";
    /// <summary>What decides how the PDA and the other one break, see PdaWear.BreakId.</summary>
    public string BreakId { get; private set; } = "";
    public string SpareBreakId { get; private set; } = "";
    public float SpareWear { get; private set; }

    /// <summary>The device that the player used last, also before the game was started.</summary>
    public static PdaUnit? LastUnit => Plugin.Settings.IsRealItem ? PdaItem.UnitOf(Plugin.Settings.LastPda.Value.Split(' ')[0]) : null;

    /// <summary>The number key of this one was pressed.</summary>
    public void Ask(Item pda)
    {
        if (PdaItem.UnitOf(pda.StringTemplateId) is { } unit) _asked = (pda.Id, unit);
    }

    private float Lasts(string battery) => Plugin.Settings.Lasts(battery) * PdaItem.Life(Unit);

    public PowerSource Source { get; private set; }

    /// <summary>Which battery is inside, or null.</summary>
    public string? BatteryId => _battery?.Id;

    /// <summary>Whole percent of a battery that the PDA accepts, or null.</summary>
    public int? Percent => _charge == null || Source < PowerSource.Empty ? null : PdaItem.Percent(_charge.Value, _charge.MaxResource);

    /// <summary>Looks through everything the player carries, with the bags and cases in it.</summary>
    public void Look(bool now = false)
    {
        if (!now && UnityEngine.Time.time < _nextLook) return;
        PdaUnit? inHands = held();
        _nextLook = UnityEngine.Time.time + 0.5f;
        // Looking through a full backpack twice a second is not needed while the one in use works and is still there.
        Item? known = !now && (Source == PowerSource.Charged || !NeedsBatteries) && _asked == null && (inHands == null || Unit == inHands) && _pda is { } last && IsOn(player.Equipment, last) ? _pda : null;
        _pda = _battery = null;
        _charge = null;
        Source = PowerSource.None;
        var found = new List<(Item Item, Item? Battery, ResourceComponent? Charge, PowerSource Source)>();
        var carried = new List<CarriedOne>();
        bool runsOut = NeedsBatteries;
        foreach (Item item in known != null ? [known] : ItemsIn(player.Equipment, Anywhere, player.InventoryController.SearchController))
        {
            if (PdaItem.UnitOf(item.StringTemplateId) is not { } unit) continue;
            (Item? battery, ResourceComponent? charge, PowerSource source) = BatteryIn(item);
            found.Add((item, battery, charge, source));
            carried.Add(new(item.Id, unit, runsOut ? source : PowerSource.Charged, charge?.Value ?? -1f));
        }
        string[] before = Plugin.Settings.LastPda.Value.Split(' ');
        int best = PdaItem.Choose(carried, _asked?.Id, inHands, before[^1]);
        if (best >= 0)
        {
            (_pda, _battery, _charge, Source) = found[best];
            if (inHands != null && carried[best].Id != before[^1] && player.TryCast<HideoutPlayer>() == null) Plugin.Settings.LastPda.Value = $"{_pda.StringTemplateId} {_pda.Id}";
        }
        PdaId = _pda?.Id;
        BreakId = PdaWear.BreakId(_pda);
        Wear = PdaCondition.Wear(PdaWear.Of(_pda) ?? PdaCondition.New);
        if (known == null)
        {
            int spare = best < 0 ? -1 : carried.FindIndex(one => one.Unit != carried[best].Unit);
            SpareBreakId = spare < 0 ? "" : PdaWear.BreakId(found[spare].Item);
            (Spare, SpareId, SpareWear) = spare < 0 ? ((PdaUnit?)null, "", 0f) : (carried[spare].Unit, carried[spare].Id, PdaCondition.Wear(PdaWear.Of(found[spare].Item) ?? PdaCondition.New));
        }
        // Done once it is out, and forgotten when it is not carried any more.
        if (_asked is { } asked && (inHands == asked.Unit || carried.All(one => one.Id != asked.Id))) _asked = null;
        string state = _pda == null ? "not carried" : $"{(Unit == PdaUnit.RuggedTablet ? "TP-9M2 " : "")}carried, battery: {(_battery == null ? "none" : Batteries.Of(_battery.StringTemplateId)?.Name ?? "unknown")}, {Source}";
        if (state == _reported) return;
        _reported = state;
        Plugin.Logger.LogInfo($"PDA item: {state}{(_charge == null ? "" : $", {_charge.Value:F1} of {_charge.MaxResource:F0}")}");
    }

    /// <summary>The screen was on for this long.</summary>
    public void Use(float seconds)
    {
        if (Source != PowerSource.Charged || _charge == null || _battery == null || Batteries.Of(_battery.StringTemplateId) == null) return;
        int? before = Percent;
        _charge.Value = PdaItem.Drain(_charge.Value, _charge.MaxResource, seconds, Lasts(_battery.StringTemplateId));
        if (_charge.Value <= 0f) Source = PowerSource.Empty;
        if (Percent == before) return;
        _battery.RaiseRefreshEvent(false, false); // the number on the battery in the inventory, and on the PDA
        _pda?.RaiseRefreshEvent(false, false);
        if (Percent is 0 or 5 or 20 or 50) Plugin.Logger.LogInfo($"PDA battery: {Percent}%");
    }

    /// <summary>Drives that are used up and came back. Nothing in the hideout is saved, so there they stay.</summary>
    private void RemoveSpent()
    {
        if (Plugin.Settings.SpentDrives.Value.Length == 0 || player.TryCast<HideoutPlayer>() != null) return;
        foreach (Item drive in ItemsIn(player.Equipment, Anywhere, null).Where(IsSpent).ToArray()) Remove(drive, "one that was used up before is gone again");
    }

    private float _worn; // seconds since the last time

    /// <summary>Every frame of a raid. All PDAs in the gear wear, out or not. Not in the hideout: nothing of that is saved.</summary>
    public void WearOut(float seconds)
    {
        _worn += seconds;
        if (_worn < 10f) return;
        (seconds, _worn) = (_worn, 0f);
        RemoveSpent();
        if (!(Plugin.Settings.WearHours.Value > 0f) || player.TryCast<HideoutPlayer>() != null) return;
        foreach (Item item in ItemsIn(player.Equipment, Anywhere, null)) if (PdaItem.Is(item.StringTemplateId)) PdaWear.Carried(item, seconds);
    }

    public void Report(string when)
    {
        if (_pda != null) Plugin.Logger.LogInfo($"PDA battery {when}: {(_charge == null ? "none" : $"{_charge.Value:F1} of {_charge.MaxResource:F0}")}");
    }

    /// <summary>What is inside, for the hands. A battery that is not one of the three cannot be put in.</summary>
    public BatteryShape? ShapeInside => _battery == null ? null : Batteries.Of(_battery.StringTemplateId)?.Shape ?? BatteryShape.Green;

    /// <summary>The battery from the pockets, the rig or the backpack that should go in now, or null.</summary>
    public (Item Item, BatteryShape Shape)? BestAtHand()
    {
        (List<(Item Item, BatteryShape Shape)> found, List<BatteryLeft> left, BatteryLeft? inside) = AtHand();
        int best = Batteries.Choose(inside, left);
        Plugin.Logger.LogInfo($"Batteries at hand: {string.Join(", ", left.Select((b, i) => found[i].Shape + " " + b.Part.ToString("P0")))}; inside {inside?.Part.ToString("P0") ?? "none"}, takes {(best < 0 ? "none" : (best + 1).ToString())}");
        return best < 0 ? null : found[best];
    }

    /// <summary>The PDA itself.</summary>
    public Item? Pda => _pda;

    /// <summary>What there is to choose from while the battery key is held, with its items.</summary>
    /// <param name="drives">USB drives as well.</param>
    /// <param name="plugged">This one is in the port already.</param>
    /// <param name="start">What is chosen first.</param>
    public IReadOnlyList<(Pick Pick, Item Item)> Picks(bool drives, DriveUpdate? plugged, Func<DriveUpdate, bool> installed, out int start)
    {
        (List<(Item Item, BatteryShape Shape)> found, List<BatteryLeft> left, BatteryLeft? inside) = AtHand();
        List<(Item Item, DriveUpdate What)> plugs = [];
        if (drives)
            foreach (Item item in Drives())
                if (DriveUpdates.Of(item.StringTemplateId) is { } what) plugs.Add((item, what));
        if (plugged != null && plugs.FindIndex(d => d.What == plugged) is >= 0 and var there) plugs.RemoveAt(there);
        IReadOnlyList<Pick> all = BatteryPick.List(left, [.. plugs.Select(d => d.What)], installed, Compat.BatteriesRecharged.HidesCharge);
        start = BatteryPick.Start(all, inside, left, installed);
        return [.. all.Select(p => (p, p.Drive == null ? found[p.At].Item : plugs[p.At].Item))];
    }

    /// <summary>What a chosen battery looks like, or null when it is not at hand any more.</summary>
    public BatteryShape? ShapeOf(Item battery) => ItemsCarried().Any(i => i.Pointer == battery.Pointer) ? Batteries.Of(battery.StringTemplateId)?.Shape : null;

    private (List<(Item Item, BatteryShape Shape)> Found, List<BatteryLeft> Left, BatteryLeft? Inside) AtHand()
    {
        Look(true);
        var found = new List<(Item Item, BatteryShape Shape)>();
        var left = new List<BatteryLeft>();
        foreach (Item item in ItemsCarried())
        {
            if (Batteries.Of(item.StringTemplateId) is not { } type || !Plugin.Settings.Battery[type.Template].Accepted.Value) continue;
            if (item.TryCast<BarterItem>()?.ResourceHolderComponent is not { MaxResource: > 0f } charge) continue;
            found.Add((item, type.Shape));
            left.Add(Left(type.Template, charge));
        }
        return (found, left, Source == PowerSource.Charged && _battery != null && _charge != null ? Left(_battery.StringTemplateId, _charge) : null);

        BatteryLeft Left(string template, ResourceComponent charge)
        {
            float part = charge.Value / charge.MaxResource;
            return new(part, part * Lasts(template));
        }
    }

    /// <summary>The USB drive that should go in now, from anywhere in the gear, or null. It stays there until its update is installed.</summary>
    public DriveUpdate? DriveAtHand(Func<DriveUpdate, bool> installed)
    {
        List<DriveUpdate> carried = [.. Drives().Select(i => DriveUpdates.Of(i.StringTemplateId)).OfType<DriveUpdate>()];
        int best = DriveUpdates.Choose(carried, installed);
        return best < 0 ? null : carried[best];
    }

    /// <summary>This one PDA is still somewhere in the gear.</summary>
    public bool Holds(string pda) => ItemsIn(player.Equipment, Anywhere, player.InventoryController.SearchController).Any(i => i.Id == pda);

    public bool Carries(DriveUpdate update) => Drives().Any(i => i.StringTemplateId == update.Template);

    /// <summary>This one drive was taken along.</summary>
    public bool HasDrive(string id) => Drives().Any(i => i.Id == id);

    /// <summary>Where a USB drive can be: in the gear, or for one with a recording among the task items, where the game puts its own tapes too.</summary>
    /// <remarks>One that was never examined is an unknown item, and the PDA would give away what is on it.</remarks>
    private IEnumerable<Item> Drives() => AllDrives().Where(i => IsKnown(player.InventoryController, i));

    /// <summary>There is a USB drive that has to be examined first.</summary>
    public bool HasUnknownDrive => AllDrives().Any(i => DriveUpdates.Of(i.StringTemplateId) != null && !IsKnown(player.InventoryController, i));

    internal static bool IsKnown(InventoryController owner, Item drive) => owner.Examined(drive);

    private IEnumerable<Item> AllDrives()
    {
        IEnumerable<Item> gear = ItemsIn(player.Equipment, Anywhere, player.InventoryController.SearchController).Where(i => !IsSpent(i));
        return player.InventoryController.Inventory?.QuestRaidItems is { } tasks ? gear.Concat(Contents(tasks)) : gear;
    }

    /// <summary>A PDA in the player's gear that this update is still missing in, or null.</summary>
    public Item? Without(DriveUpdate update, InstalledUpdates installed) => ItemsIn(player.Equipment, Anywhere, player.InventoryController.SearchController)
        .FirstOrDefault(i => PdaItem.Is(i.StringTemplateId) && !installed.Has(i.Id, update) && (!NeedsBatteries || BatteryIn(i).Item3 == PowerSource.Charged));

    /// <summary>Its update is installed or its recording saved: one drive of this kind is gone, through the game's own item moves. False: it is still there.</summary>
    public bool UseUp(DriveUpdate update)
    {
        if (Drives().FirstOrDefault(i => i.StringTemplateId == update.Template) is not { } drive) { Plugin.Logger.LogWarning("USB drive: it is not there any more"); return true; }
        return Remove(drive, "used up");
    }

    /// <summary>Used up before, and back because that raid was not saved. A recording is not noted down: the server part gives such drives back for a quest.</summary>
    private static bool IsSpent(Item item) => DriveUpdates.Of(item.StringTemplateId) is not (null or Recording) && new SpentDrives(Plugin.Settings.SpentDrives.Value).Has(item.Id);

    /// <summary>Through the game's own item moves. False: it is still there.</summary>
    private bool Remove(Item drive, string done)
    {
        ItemController controller = player.InventoryController;
        // Only tried here: the transaction does it.
        var remove = ItemManipulator.Remove(drive, controller, true);
        if (remove.Failed) { Plugin.Logger.LogWarning($"USB drive: the game does not remove it: {remove.Error}"); return false; }
        IOperationResult change = remove.Value.Cast<IOperationResult>();
        if (!controller.CanExecute(change)) { Plugin.Logger.LogWarning("USB drive: cannot be removed right now"); return false; }
        if (DriveUpdates.Of(drive.StringTemplateId) is not Recording)
        {
            var spent = new SpentDrives(Plugin.Settings.SpentDrives.Value);
            spent.Add(drive.Id);
            Plugin.Settings.SpentDrives.Value = spent.Text;
        }
        controller.RunNetworkTransaction(change, (Action<IResult>)(result => Plugin.Logger.LogInfo($"USB drive: {(result.Succeed ? done : $"stopped by the game: {result.Error}")}")));
        return true;
    }

    /// <summary>
    /// Puts it in through the game's own item moves, as one step: the old battery goes to where the new one was. Nothing has
    /// changed when it says no.
    /// </summary>
    /// <param name="failed">Called when the game stops it afterwards.</param>
    public bool PutIn(Item battery, Action failed)
    {
        Look(true);
        if (_pda == null || !ItemsCarried().Any(i => i.Pointer == battery.Pointer)) { Plugin.Logger.LogWarning("Battery change: the PDA or the battery is gone"); return false; }
        ItemController controller = player.InventoryController;
        IOperationResult change;
        if (_battery is { } old)
        {
            var swap = ItemManipulator.Swap(battery, old.CurrentAddress, old, battery.CurrentAddress, controller, true);
            if (swap.Failed) { Plugin.Logger.LogWarning($"Battery change: the game does not swap them: {swap.Error}"); return false; }
            change = swap.Value.Cast<IOperationResult>();
        }
        else
        {
            GridItemAddress? place = null;
            foreach (EFT.InventoryLogic.Grid grid in _pda.Cast<CompoundItem>().Grids) place ??= grid.FindLocationForItem(battery);
            if (place == null) { Plugin.Logger.LogWarning("Battery change: no room in the PDA"); return false; }
            var move = ItemManipulator.Move(battery, place, controller, true);
            if (move.Failed) { Plugin.Logger.LogWarning($"Battery change: the game does not move it: {move.Error}"); return false; }
            change = move.Value.Cast<IOperationResult>();
        }
        if (!controller.CanExecute(change)) { Plugin.Logger.LogWarning("Battery change: not possible right now"); return false; }
        controller.RunNetworkTransaction(change, (Action<IResult>)(result =>
        {
            // Only now is the new one inside: some moves of the game take a moment.
            if (result.Succeed) Look(true);
            Plugin.Logger.LogInfo($"Battery change: {(result.Succeed ? $"done, {Percent}%" : $"stopped by the game: {result.Error}")}");
            if (!result.Succeed) failed();
        }));
        Look(true);
        return true;
    }

    /// <summary>The charge of the battery in a PDA, or null without one.</summary>
    internal static ResourceComponent? ChargeIn(Item pda) => BatteryIn(pda).Item2;

    private static (Item?, ResourceComponent?, PowerSource) BatteryIn(Item pda)
    {
        foreach (Item item in Contents(pda))
        {
            if (item.TryCast<BarterItem>() is not { } battery) continue;
            ResourceComponent? charge = battery.ResourceHolderComponent;
            bool accepted = Batteries.Of(item.StringTemplateId) is { } type && Plugin.Settings.Battery[type.Template].Accepted.Value;
            return (item, charge, !accepted ? PowerSource.NotAccepted : charge is { Value: > 0f } ? PowerSource.Charged : PowerSource.Empty);
        }
        return (null, null, PowerSource.None);
    }

    /// <summary>The player carries it, however deep in a bag it is.</summary>
    public static bool IsOn(InventoryEquipment equipment, Item item)
    {
        Item? at = item;
        for (int i = 0; i < 20 && at != null; i++)
        {
            at = at.CurrentAddress?.Container?.ParentItem;
            if (at != null && at.Pointer == equipment.Pointer) return true;
        }
        return false;
    }

    /// <summary>
    /// Where a battery may come from: the pockets first, then the rig, then the backpack, with the cases in them. Not what the player has
    /// not found yet in a rig or backpack of somebody else, and not what is in another PDA.
    /// </summary>
    private IEnumerable<Item> ItemsCarried() => ItemsIn(player.Equipment, ForBatteries, player.InventoryController.SearchController);

    private static IEnumerable<Item> ItemsIn(InventoryEquipment equipment, EquipmentSlot[] slots, ISearchController? search)
    {
        IEnumerable<Item> Inside(Item bag)
        {
            foreach (Item item in Contents(bag))
            {
                if (search != null && !search.IsItemKnown(item, null)) continue;
                yield return item;
                // Only bags and cases: a weapon has a lot of parts, and none of them holds anything.
                if (PdaItem.Is(item.StringTemplateId) || Batteries.IsSealed(item.StringTemplateId) || item.TryCast<CompoundItem>()?.Grids is not { Length: > 0 }) continue;
                foreach (Item deeper in Inside(item)) yield return deeper;
            }
        }
        return slots.Select(s => equipment.GetSlot(s)?.ContainedItem).OfType<Item>().SelectMany(Inside);
    }

    /// <summary>Which PDA another player has, or null.</summary>
    public static PdaUnit? Of(Player other)
    {
        if (other.Equipment is not { } worn) return null;
        var carried = new List<CarriedOne>();
        foreach (Item item in ItemsIn(worn, Anywhere, null))
        {
            if (PdaItem.UnitOf(item.StringTemplateId) is not { } unit) continue;
            (_, ResourceComponent? charge, PowerSource source) = BatteryIn(item);
            carried.Add(new(item.Id, unit, NeedsBatteries ? source : PowerSource.Charged, charge?.Value ?? -1f));
        }
        int best = PdaItem.Choose(carried, null, null, null);
        return OtherHands.Has(best < 0 ? null : carried[best].Unit, IsNeeded, Plugin.Settings.Device.Value, Weapons.Any(s => worn.GetSlot(s)?.ContainedItem != null));
    }

    private static readonly EquipmentSlot[] Weapons = [EquipmentSlot.FirstPrimaryWeapon, EquipmentSlot.SecondPrimaryWeapon, EquipmentSlot.Holster, EquipmentSlot.Scabbard];

    /// <summary>What lies directly in it, in slots and in grids.</summary>
    internal static IEnumerable<Item> Contents(Item item)
    {
        if (item.TryCast<CompoundItem>() is not { } bag) yield break;
        if (bag.Slots is { } slots)
            foreach (Slot slot in slots)
                if (slot?.ContainedItem is { } inside) yield return inside;
        if (bag.Grids is not { } grids) yield break;
        foreach (EFT.InventoryLogic.Grid grid in grids)
        {
            if (grid?.ItemCollection?.ItemsList is not { } list) continue;
            for (int i = 0; i < list.Count; i++) if (list[i] is { } inside) yield return inside;
        }
    }
}

/// <summary>What the game does with the PDA as an item in the inventory. Each part is added by itself, so one that a game update changes takes nothing else along.</summary>
internal static class PdaInInventory
{
    private static readonly HashSet<string> Told = [];

    public static void Patch(Harmony harmony)
    {
        // Last, because other mods set the answer for all items.
        Try(harmony, typeof(InventoryController), nameof(InventoryController.IsAtBindablePlace), null, new HarmonyMethod(typeof(PdaInInventory), nameof(MayBind)) { priority = Priority.Last });
        Try(harmony, typeof(Player), nameof(Player.SetQuickSlotItem), new HarmonyMethod(typeof(PdaInInventory), nameof(NumberKey)), null);
        Try(harmony, typeof(EFT.UI.DragAndDrop.SearchableItemView), nameof(EFT.UI.DragAndDrop.SearchableItemView.Show), new HarmonyMethod(typeof(PdaInInventory), nameof(KeepInside)), null);
        Try(harmony, typeof(EFT.UI.DragAndDrop.GridItemView), nameof(EFT.UI.DragAndDrop.GridItemView.UpdateInfo), null, new HarmonyMethod(typeof(PdaInInventory), nameof(HideCharge)));
        Try(harmony, typeof(EFT.UI.DragAndDrop.GridItemView), nameof(EFT.UI.DragAndDrop.GridItemView.UpdateInfo), null, new HarmonyMethod(typeof(PdaInInventory), nameof(ShowCharge)));
        Try(harmony, typeof(EFT.Trading.Assortment), nameof(EFT.Trading.Assortment.GetSchemeForItem), null, new HarmonyMethod(typeof(PdaInInventory), nameof(KeepPrice)));
        Try(harmony, typeof(EFT.UI.DragAndDrop.TradingItemView), nameof(EFT.UI.DragAndDrop.TradingItemView.UpdateInfo), null, new HarmonyMethod(typeof(PdaInInventory), nameof(KeepLit)));
        Try(harmony, typeof(ItemViewStats), nameof(ItemViewStats.SetStaticInfo), null, new HarmonyMethod(typeof(PdaInInventory), nameof(MarkSpecial)));
        Try(harmony, typeof(EFT.UI.ItemSpecificationPanel), nameof(EFT.UI.ItemSpecificationPanel.RecreateAttributeBars), null, new HarmonyMethod(typeof(PdaInInventory), nameof(TellUpdates)));
        Try(harmony, typeof(EFT.UI.ItemUiContext), nameof(EFT.UI.ItemUiContext.GetItemContextInteractions), null, new HarmonyMethod(typeof(PdaInInventory), nameof(OfferUnload)) { priority = Priority.Last }); // Flogger has added its line by then
        Try(harmony, typeof(EFT.UI.DragAndDrop.GridItemView), nameof(EFT.UI.DragAndDrop.GridItemView.UpdateTag), null, new HarmonyMethod(typeof(PdaInInventory), nameof(NameStays)));
        Try(harmony, typeof(EFT.UI.DragAndDrop.ItemView), nameof(EFT.UI.DragAndDrop.ItemView.ProcessItem), new HarmonyMethod(typeof(PdaInInventory), nameof(PlugIn)), null);
        Try(harmony, typeof(EFT.UI.DragAndDrop.GridView), nameof(EFT.UI.DragAndDrop.GridView.HighlightItemViewPosition), null, new HarmonyMethod(typeof(PdaInInventory), nameof(GreenInGrid)) { priority = Priority.Last });
        Try(harmony, typeof(EFT.UI.DragAndDrop.SlotView), nameof(EFT.UI.DragAndDrop.SlotView.HighlightItemViewPosition), null, new HarmonyMethod(typeof(PdaInInventory), nameof(GreenInSlot)) { priority = Priority.Last });
    }

    internal static void Try(Harmony harmony, Type type, string method, HarmonyMethod? before, HarmonyMethod? after)
    {
        try { harmony.Patch(AccessTools.DeclaredMethod(type, method) ?? throw new MissingMethodException(type.Name, method), before, after); }
        catch (Exception e) { Plugin.Logger.LogWarning($"The PDA as an item works without {type.Name}.{method}: {e.Message}"); }
    }

    private static void Tell(string what, Exception e)
    {
        if (Told.Add(what)) Plugin.Logger.LogWarning($"{what}: {e}");
    }

    /// <summary>The PDA may go on a number key.</summary>
    private static void MayBind(InventoryController __instance, Item item, ref bool __result)
    {
        try
        {
            if (item == null || !PdaItem.Is(item.StringTemplateId)) return;
            __result = CarriedPda.IsNeeded && CarriedPda.IsOn(__instance.Inventory.Equipment, item);
        }
        catch (Exception e) { Tell("The PDA cannot go on a number key", e); }
    }

    /// <summary>A number key with the PDA on it takes it out or puts it away. The game itself could not hold it.</summary>
    private static bool NumberKey(Player __instance, EBoundItem quickSlot)
    {
        try
        {
            Item? item = __instance.InventoryController?.FastAccess?.GetBoundItem(quickSlot);
            if (item == null || !PdaItem.Is(item.StringTemplateId)) return true;
            PdaController.Instance?.AskByNumberKey(__instance, item);
            return false;
        }
        catch (Exception e)
        {
            Tell("Reading a number key failed", e);
            return true;
        }
    }

    private const string UnloadText = "Unload battery", InstallText = "Install", PlayText = "Play on PDA";

    /// <summary>The menu of the right mouse button has a line to take the battery out, for a PDA of the player's own with one inside.</summary>
    private static void OfferUnload(ItemContext itemContext, EFT.UI.ContextInteractions<EItemInfoButton> __result)
    {
        try
        {
            if (__result == null || itemContext?.Item is not { } pda) return;
            bool drive = DriveUpdates.Of(pda.StringTemplateId) != null;
            if (!drive && !PdaItem.Is(pda.StringTemplateId)) return;
            ShortenSell(__result);
            if (drive) { OfferInstall(itemContext, __result); return; }
            if (!MayUnload(itemContext) || __result._dynamicInteractions is not { } lines || lines.ContainsKey(UnloadText)) return;
            UnityEngine.Sprite? sign = null;
            try { sign = EFT.Utilities.ResourcesCache.Pop<UnityEngine.Sprite>("Characteristics/Icons/Unload"); }
            catch (Exception e) { Tell("The menu's line for the battery has no picture", e); }
            lines.Add(UnloadText, new EFT.UI.DynamicContextInteraction(UnloadText, UnloadText, (Action)(() => Unload(pda)), sign, null, null));
        }
        catch (Exception e) { Tell("The PDA's menu has no line for the battery", e); }
    }

    /// <summary>A USB drive of the player's own has a line that takes the PDA out and plugs it in.</summary>
    private static void OfferInstall(ItemContext at, EFT.UI.ContextInteractions<EItemInfoButton> menu)
    {
        if (!(IsInInventory(at) || at.ViewType == EItemViewType.Quest) || OwnerOf(at.Item) is not { } owner || !CarriedPda.IsKnown(owner, at.Item) || !CarriedPda.IsNeeded || menu._dynamicInteractions is not { } lines || lines.ContainsKey(InstallText) || lines.ContainsKey(PlayText)) return;
        string template = at.Item.StringTemplateId, says = DriveUpdates.Of(template) is Recording ? PlayText : InstallText;
        UnityEngine.Sprite? sign = null;
        try { sign = EFT.Utilities.ResourcesCache.Pop<UnityEngine.Sprite>("Characteristics/Icons/Install"); }
        catch (Exception e) { Tell("The menu's line for the update has no picture", e); }
        lines.Add(says, new EFT.UI.DynamicContextInteraction(says, says, (Action)(() => Install(template)), sign, null, null));
    }

    private static void Install(string template)
    {
        try { if (DriveUpdates.Of(template) is { } update) PdaController.Instance?.AskToInstall(update); }
        catch (Exception e) { Tell("The update cannot be installed from the inventory", e); }
    }

    /// <summary>A USB drive of the player's own over a PDA of the player's own.</summary>
    private static DriveUpdate? DriveOver(ItemContext? drive, ItemContext? pda) =>
        CarriedPda.IsNeeded && drive?.Item is { } held && DriveUpdates.Of(held.StringTemplateId) is { } update && pda?.Item is { } under && PdaItem.Is(under.StringTemplateId)
            && IsInInventory(pda) && OwnerOf(held) is { } owner && CarriedPda.IsKnown(owner, held) && OwnerOf(under) != null ? update : null;

    /// <summary>A USB drive that is dropped on a PDA is plugged into it, by the player's hands. The game itself would only put it back.</summary>
    private static bool PlugIn(DragItemContext dragItemContext, UnityEngine.EventSystems.PointerEventData eventData)
    {
        try
        {
            if (dragItemContext?.Item is not { } drive || DriveUpdates.Of(drive.StringTemplateId) == null) return true;
            UnityEngine.GameObject? under = eventData?.pointerEnter;
            EFT.UI.DragAndDrop.ItemView? view = under == null ? null : under.GetComponentInParent<EFT.UI.DragAndDrop.ItemView>();
            ItemContext? at = view == null ? null : view.ItemContext;
            if (DriveOver(dragItemContext, at) is not { } update || PdaController.Instance is not { } pda) return true;
            dragItemContext.DragCancelled();
            pda.AskToInstall(update, at!.Item);
            return false;
        }
        catch (Exception e)
        {
            Tell("A USB drive cannot be dropped on a PDA", e);
            return true;
        }
    }

    /// <summary>The place under the drive is green over a PDA, not red.</summary>
    private static void GreenInGrid(EFT.UI.DragAndDrop.GridView __instance, DragItemContext itemContext, ItemContext targetItemContext)
    {
        try { if (DriveOver(itemContext, targetItemContext) != null && __instance._highlightPanel is { } panel && panel != null) panel.color = new UnityEngine.Color(0.06f, 0.38f, 0.06f, 0.57f); if (DriveOver(itemContext, targetItemContext) != null) NoRedText(); }
        catch (Exception e) { Tell("The place under a USB drive stays red", e); }
    }

    /// <summary>The game says "No space for this item" there, because it would only put the drive into the PDA.</summary>
    private static void NoRedText()
    {
        if (EFT.UI.ItemUiContext.Instance is { } inventory && inventory != null && inventory.Tooltip is { } tip && tip != null && tip.Displayed) tip.Close();
    }

    private static void GreenInSlot(EFT.UI.DragAndDrop.SlotView __instance, DragItemContext itemContext, ItemContext targetItemContext)
    {
        try
        {
            if (DriveOver(itemContext, targetItemContext) == null) return;
            NoRedText();
            foreach (UnityEngine.UI.Graphic? edge in new UnityEngine.UI.Graphic?[] { __instance._emptyBorder, __instance.FullBorder, __instance._selectedBorder }) if (edge != null) edge.color = UnityEngine.Color.green;
        }
        catch (Exception e) { Tell("The place under a USB drive stays red", e); }
    }

    private static bool IsInInventory(ItemContext at) => at.ViewType is EItemViewType.Inventory or EItemViewType.InventoryWithoutDiscard or EItemViewType.InventoryDuringMatching;

    /// <summary>In the player's own things, with a battery inside.</summary>
    private static bool MayUnload(ItemContext at) => at.Item is { } pda && PdaItem.Is(pda.StringTemplateId)
        && IsInInventory(at)
        && OwnerOf(pda) != null && CarriedPda.Contents(pda).Any();

    /// <summary>Every frame: the unload key of UI Fixes does what the line in the menu does.</summary>
    internal static void ReadKey()
    {
        if (Compat.UnloadKey.Pressed() is not { } at) return;
        try
        {
            if (!MayUnload(at)) return;
            ActionLog.Did("unload key of UI Fixes on the PDA");
            Unload(at.Item);
        }
        catch (Exception e) { Tell("The unload key of UI Fixes does not take the battery out", e); }
    }

    private static void ShortenSell(EFT.UI.ContextInteractions<EItemInfoButton> menu)
    {
        try
        {
            if (menu._dynamicInteractions is not { } lines) return;
            EFT.UI.DynamicContextInteraction? sell = null;
            foreach (var line in lines) if (line.Value?.Id == PdaItem.QuickSell) sell = line.Value;
            if (sell == null) return;
            string text = PdaItem.ShortSell(sell.Key);
            if (text == sell.Key || lines.ContainsKey(text)) return;
            var instead = new EFT.UI.DynamicContextInteraction(sell.Id, text, sell._callback, sell.Icon, null, null);
            lines.Remove(sell.Key);
            lines.Add(text, instead);
        }
        catch (Exception e) { Tell("Flogger's line in the PDA's menu stays long", e); }
    }

    // Icons of the PDA in the inventory whose tag was looked at just now, and until which frame to watch them.
    private static readonly List<(EFT.UI.DragAndDrop.GridItemView View, int Until)> Named = [];

    /// <summary>
    /// UI Fixes makes room for a tag on small containers and hides their name for that, two frames after this, and also when there is no tag.
    /// So the PDA lost its name whenever a battery went in or out. With a real tag it does as the player has chosen there.
    /// </summary>
    private static void NameStays(EFT.UI.DragAndDrop.GridItemView __instance)
    {
        try
        {
            if (__instance.Item is { } item && PdaItem.Is(item.StringTemplateId)) Named.Add((__instance, UnityEngine.Time.frameCount + 5));
        }
        catch (Exception e) { Tell("The PDA's name may be missing on its icon", e); }
    }

    /// <summary>Every frame, after everything that waits for the next frame and before it is drawn.</summary>
    internal static void KeepNames()
    {
        if (Named.Count == 0) return;
        try
        {
            for (int i = Named.Count - 1; i >= 0; i--)
            {
                (EFT.UI.DragAndDrop.GridItemView view, int until) = Named[i];
                // The game uses these again for other items.
                if (view == null || UnityEngine.Time.frameCount > until || view.Item is not { } item || !PdaItem.Is(item.StringTemplateId)) { Named.RemoveAt(i); continue; }
                if (view._tagColor is { } tag && tag != null && tag.gameObject.activeSelf || view.IsBeingExamined.Value) continue;
                if (view.Caption is not { } name || name == null || name.gameObject.activeSelf) continue;
                name.gameObject.SetActive(true);
                if (Told.Add("name")) Plugin.Logger.LogInfo("The PDA keeps its name on its icon");
            }
        }
        catch (Exception e)
        {
            Named.Clear();
            Tell("The PDA's name may be missing on its icon", e);
        }
    }

    /// <summary>The player's own things only: not those in a body, at a trader or on the flea market.</summary>
    private static InventoryController? OwnerOf(Item item)
    {
        if (item.Owner?.TryCast<InventoryController>() is not { } owner) return null;
        Player? player = Singleton<GameWorld>.Instance?.MainPlayer;
        return player == null || player.InventoryController is { } own && own.ID == owner.ID ? owner : null;
    }

    /// <summary>Beside the PDA if that lies in a grid, or else in the backpack, the rig, the pockets or the stash.</summary>
    private static void Unload(Item pda)
    {
        try
        {
            if (OwnerOf(pda) is not { } owner || CarriedPda.Contents(pda).FirstOrDefault() is not { } battery) return;
            foreach (EFT.InventoryLogic.Grid grid in Places(pda, owner))
            {
                if (grid.FindLocationForItem(battery) is not { } place) continue;
                var move = ItemManipulator.Move(battery, place, owner, true);
                if (move.Failed) continue;
                IOperationResult change = move.Value.Cast<IOperationResult>();
                if (!owner.CanExecute(change)) continue;
                string sound = battery.ItemSound;
                owner.RunNetworkTransaction(change, (Action<IResult>)(result =>
                {
                    ActionLog.Did($"battery taken out in the inventory, {(result.Succeed ? "done" : $"stopped by the game: {result.Error}")}");
                    if (result.Succeed) Singleton<EFT.UI.GUISounds>.Instance?.PlayItemSound(sound, EFT.UI.EInventorySoundType.drop, false);
                }));
                return;
            }
            ActionLog.Did("battery not taken out, there is no room for it");
            EFT.Communications.NotificationManager.DisplayWarningNotification("No room for the battery");
        }
        catch (Exception e) { Tell("The battery could not be taken out", e); }
    }

    private static IEnumerable<EFT.InventoryLogic.Grid> Places(Item pda, InventoryController owner)
    {
        if (pda.CurrentAddress?.TryCast<GridItemAddress>()?.Grid is { } beside) yield return beside;
        foreach (EquipmentSlot slot in new[] { EquipmentSlot.Backpack, EquipmentSlot.TacticalVest, EquipmentSlot.Pockets })
            if (owner.Inventory.Equipment.GetSlot(slot)?.ContainedItem?.TryCast<CompoundItem>()?.Grids is { } grids)
                foreach (EFT.InventoryLogic.Grid grid in grids) yield return grid;
        if (owner.Inventory.Stash?.Grids is { } stash)
            foreach (EFT.InventoryLogic.Grid grid in stash) yield return grid;
    }

    /// <summary>
    /// On the trader screen the game gives no price to a container with something in it, and then it cannot be bought. The PDA is sold with its battery inside.
    /// </summary>
    private static void KeepPrice(EFT.Trading.Assortment __instance, Item item, ref EFT.BarterScheme? __result)
    {
        try
        {
            if (__result != null || item == null || !PdaItem.Is(item.StringTemplateId)) return;
            if (__instance._schemes is not { } prices || !prices.TryGetValue(item.Id, out EFT.BarterScheme price)) return;
            __result = price;
            if (Told.Add("price")) Plugin.Logger.LogInfo("The PDA has its price on the trader screen");
        }
        catch (Exception e) { Tell("The PDA has no price on the trader screen", e); }
    }

    /// <summary>The trader screen also greys out every container with something in it, whatever its price is. Not the player's own ones: those really cannot be sold like that.</summary>
    private static void KeepLit(EFT.UI.DragAndDrop.TradingItemView __instance)
    {
        try
        {
            if (__instance.Item is not { } item || !PdaItem.Is(item.StringTemplateId) || item.Owner?.OwnerType != EOwnerType.Trader || __instance.IsTransparent) return;
            if (__instance.CanvasGroup is not { } look || look == null) return;
            look.alpha = 1f;
            look.interactable = true;
        }
        catch (Exception e) { Tell("The PDA stays grey on the trader screen", e); }
    }

    /// <summary>The sign SPEC on the item. The game goes by the kind of item, and to it the PDA is a container.</summary>
    private static void MarkSpecial(ItemViewStats __instance, Item item, bool examined, bool __runOriginal)
    {
        try
        {
            // UI Fixes leaves all signs out on some flea market offers, and skips the game's own work for that.
            if (!__runOriginal || !examined || item == null || !PdaItem.Is(item.StringTemplateId)) return;
            if (__instance._specialIcon is not { } sign || sign == null) return;
            UnityEngine.Sprite picture = EFT.Utilities.ResourcesCache.Pop<UnityEngine.Sprite>("Special Icons/icon_special_item");
            if (picture == null) return;
            sign.sprite = picture;
            // As the game does it for its own special items.
            var room = sign.GetComponent<UnityEngine.UI.LayoutElement>();
            if (room == null) room = sign.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
            UnityEngine.Vector2 size = picture.textureRect.size;
            (room.minWidth, room.preferredWidth, room.minHeight, room.preferredHeight) = (size.x, size.x, size.y, size.y);
            sign.SetNativeSize();
            sign.gameObject.SetActive(true);
        }
        catch (Exception e) { Tell("The PDA is not marked as special", e); }
    }

    private const string SystemFrom = "\n\n<color=#8fd16a>Installed</color>\n";

    /// <summary>The window that Inspect opens says at the end of the description what is installed on this PDA. How worn it is, the bar above says.</summary>
    private static void TellUpdates(EFT.UI.ItemSpecificationPanel __instance)
    {
        try
        {
            if (!DriveUpdates.AreIn || __instance._item is not { } item || !PdaItem.Is(item.StringTemplateId) || !CarriedPda.IsNeeded || !__instance.Examined) return;
            if (__instance._itemLabels is not { } labels || labels == null || labels._description is not { } about || about == null) return;
            string text = about.text ?? "";
            int from = text.IndexOf(SystemFrom, StringComparison.Ordinal); // the game comes here more than once
            labels.SetDescriptionText((from < 0 ? text : text.Substring(0, from)) + SystemFrom + new InstalledUpdates(Plugin.Settings.Updates.Value).About(item.Id));
        }
        catch (Exception e) { Tell("The PDA's window does not say which updates it has", e); }
    }

    /// <summary>
    /// Beside a slot the game draws what is in the container that lies in it, as for a rig. The PDA takes up one cell, so its battery lay half over it and over
    /// the next slot. In a slot nothing of its inside is made at all, so nothing can show it again after the PDA was dragged. In a window of
    /// its own the battery is there as ever.
    /// </summary>
    private static bool KeepInside(EFT.UI.DragAndDrop.SearchableItemView __instance, CompoundItem compoundItem)
    {
        try
        {
            if (compoundItem == null || !PdaItem.Is(compoundItem.StringTemplateId)) return true;
            if (__instance.GetComponentInParent<EFT.UI.DragAndDrop.SearchableSlotView>(true) == null) return true;
            // This object is often the slot itself, so it has to be on, as after the game's own work.
            __instance.gameObject.SetActive(true);
            if (Told.Add("inside")) Plugin.Logger.LogInfo("The PDA is in a slot, its battery stays inside");
            return false;
        }
        catch (Exception e)
        {
            Tell("The PDA's battery could not be hidden beside its slot", e);
            return true;
        }
    }

    /// <summary>The PDA's own icon shows the charge of the battery inside, as the game writes it on the battery itself. The game does this again whenever a battery goes in or out.</summary>
    private static void ShowCharge(EFT.UI.DragAndDrop.GridItemView __instance)
    {
        try
        {
            if (__instance.Item is not { } item || !PdaItem.Is(item.StringTemplateId) || !CarriedPda.NeedsBatteries || Compat.BatteriesRecharged.HidesCharge) return;
            if (!__instance.IsSearched || !__instance.Examined || CarriedPda.ChargeIn(item) is not { MaxResource: > 0f } charge) return;
            __instance.UpdateItemValue($"<color=#dadabc>{(int)charge.Value}/{charge.MaxResource:F0}</color>");
            __instance.SetValueVisibility(true);
            if (Told.Add("charge")) Plugin.Logger.LogInfo($"The PDA's icon shows its battery: {(int)charge.Value}/{charge.MaxResource:F0}");
        }
        catch (Exception e) { Tell("The PDA's icon does not show its battery", e); }
    }

    /// <summary>
    /// The server part gives the three batteries a charge for everyone, and the game writes it on them. Without batteries in
    /// use it means nothing, so it is left out and the items look as they always did. With Batteries Recharged it means something, and that mod writes it.
    /// </summary>
    private static void HideCharge(EFT.UI.DragAndDrop.GridItemView __instance)
    {
        try
        {
            if (CarriedPda.HasServerPart() != true || CarriedPda.NeedsBatteries || Compat.BatteriesRecharged.IsThere) return;
            if (__instance.Item?.TryCast<BarterItem>() is not { ResourceHolderComponent: not null } item || Batteries.Of(item.StringTemplateId) == null) return;
            if (__instance.ItemValue is { } label && label != null) label.text = "";
        }
        catch (Exception e) { Tell("The charge on batteries stays visible", e); }
    }
}
