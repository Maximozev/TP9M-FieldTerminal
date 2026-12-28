using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using FieldTerminal.Core;
using HarmonyLib;

namespace FieldTerminal;

/// <summary>
/// The PDA as a real item, with the battery in it. Only used when that is chosen in the settings and the server part is
/// installed. Otherwise everyone has a PDA that never runs out.
/// </summary>
internal sealed class CarriedPda(Player player)
{
    private static readonly EquipmentSlot[] AtHand = [EquipmentSlot.Pockets, EquipmentSlot.TacticalVest];

    private Item? _pda, _battery;
    private ResourceComponent? _charge;
    private float _nextLook;
    private string _reported = "";

    /// <summary>Asked for each time, because the setting can change during a raid.</summary>
    public static bool IsNeeded => Plugin.Settings.IsRealItem && HasServerPart() == true;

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

    public PowerSource Source { get; private set; }

    /// <summary>Which battery is inside, or null.</summary>
    public string? BatteryId => _battery?.Id;

    /// <summary>Whole percent of a battery that the PDA accepts, or null.</summary>
    public int? Percent => _charge == null || Source < PowerSource.Empty ? null : PdaItem.Percent(_charge.Value, _charge.MaxResource);

    /// <summary>Looks at the pockets with their special slots, and at the rig.</summary>
    public void Look(bool now = false)
    {
        if (!now && UnityEngine.Time.time < _nextLook) return;
        _nextLook = UnityEngine.Time.time + 0.5f;
        _pda = _battery = null;
        _charge = null;
        Source = PowerSource.None;
        foreach (Item item in ItemsAtHand(player.Equipment))
        {
            if (item.StringTemplateId != PdaItem.Template) continue;
            (Item? battery, ResourceComponent? charge, PowerSource source) = BatteryIn(item);
            // Of two PDAs the one that works, and of two that work the fuller one.
            if (_pda != null && (source < Source || source == Source && (charge?.Value ?? -1f) <= (_charge?.Value ?? -1f))) continue;
            (_pda, _battery, _charge, Source) = (item, battery, charge, source);
        }
        string state = _pda == null ? "not carried" : $"carried, battery: {(_battery == null ? "none" : Batteries.Of(_battery.StringTemplateId)?.Name ?? "unknown")}, {Source}";
        if (state == _reported) return;
        _reported = state;
        Plugin.Logger.LogInfo($"PDA item: {state}{(_charge == null ? "" : $", {_charge.Value:F1} of {_charge.MaxResource:F0}")}");
    }

    /// <summary>The screen was on for this long.</summary>
    public void Use(float seconds)
    {
        if (Source != PowerSource.Charged || _charge == null || _battery == null || !Plugin.Settings.Battery.TryGetValue(_battery.StringTemplateId, out var chosen)) return;
        int? before = Percent;
        _charge.Value = PdaItem.Drain(_charge.Value, _charge.MaxResource, seconds, chosen.Minutes.Value);
        if (_charge.Value <= 0f) Source = PowerSource.Empty;
        if (Percent == before) return;
        _battery.RaiseRefreshEvent(false, false); // the number on the battery in the inventory
        if (Percent is 0 or 5 or 20 or 50) Plugin.Logger.LogInfo($"PDA battery: {Percent}%");
    }

    public void Report(string when)
    {
        if (_pda != null) Plugin.Logger.LogInfo($"PDA battery {when}: {(_charge == null ? "none" : $"{_charge.Value:F1} of {_charge.MaxResource:F0}")}");
    }

    /// <summary>What is inside, for the hands. A battery that is not one of the three cannot be put in.</summary>
    public BatteryShape? ShapeInside => _battery == null ? null : Batteries.Of(_battery.StringTemplateId)?.Shape ?? BatteryShape.Green;

    /// <summary>The battery from the pockets or the rig that should go in now, or null.</summary>
    public (Item Item, BatteryShape Shape)? BestAtHand()
    {
        Look(true);
        var found = new List<(Item Item, BatteryShape Shape)>();
        var left = new List<BatteryLeft>();
        foreach (Item item in ItemsAtHand(player.Equipment))
        {
            if (Batteries.Of(item.StringTemplateId) is not { } type || !Plugin.Settings.Battery[type.Template].Accepted.Value) continue;
            if (item.TryCast<BarterItem>()?.ResourceHolderComponent is not { MaxResource: > 0f } charge) continue;
            found.Add((item, type.Shape));
            left.Add(Left(type.Template, charge));
        }
        BatteryLeft? inside = Source == PowerSource.Charged && _battery != null && _charge != null ? Left(_battery.StringTemplateId, _charge) : null;
        int best = Batteries.Choose(inside, left);
        Plugin.Logger.LogInfo($"Batteries at hand: {string.Join(", ", left.Select((b, i) => found[i].Shape + " " + b.Part.ToString("P0")))}; inside {inside?.Part.ToString("P0") ?? "none"}, takes {(best < 0 ? "none" : (best + 1).ToString())}");
        return best < 0 ? null : found[best];

        static BatteryLeft Left(string template, ResourceComponent charge)
        {
            float part = charge.Value / charge.MaxResource;
            return new(part, part * Plugin.Settings.Battery[template].Minutes.Value);
        }
    }

    /// <summary>
    /// Puts it in through the game's own item moves, as one step: the old battery goes to where the new one was. Nothing has
    /// changed when it says no.
    /// </summary>
    /// <param name="failed">Called when the game stops it afterwards.</param>
    public bool PutIn(Item battery, Action failed)
    {
        Look(true);
        if (_pda == null || !IsAtHand(player.Equipment, battery)) { Plugin.Logger.LogWarning("Battery change: the PDA or the battery is gone"); return false; }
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
            Plugin.Logger.LogInfo($"Battery change: {(result.Succeed ? "done" : $"stopped by the game: {result.Error}")}");
            if (!result.Succeed) failed();
        }));
        Look(true);
        return true;
    }

    private static (Item?, ResourceComponent?, PowerSource) BatteryIn(Item pda)
    {
        foreach (Item item in Contents(pda))
        {
            if (item.TryCast<BarterItem>() is not { } battery) continue;
            ResourceComponent? charge = battery.ResourceHolderComponent;
            bool accepted = Plugin.Settings.Battery.TryGetValue(item.StringTemplateId, out var chosen) && chosen.Accepted.Value;
            return (item, charge, !accepted ? PowerSource.NotAccepted : charge is { Value: > 0f } ? PowerSource.Charged : PowerSource.Empty);
        }
        return (null, null, PowerSource.None);
    }

    public static bool IsAtHand(InventoryEquipment equipment, Item item) => ItemsAtHand(equipment).Any(i => i.Pointer == item.Pointer);

    private static IEnumerable<Item> ItemsAtHand(InventoryEquipment equipment) =>
        AtHand.Select(s => equipment.GetSlot(s)?.ContainedItem).OfType<Item>().SelectMany(Contents);

    /// <summary>What lies directly in it, in slots and in grids.</summary>
    private static IEnumerable<Item> Contents(Item item)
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

/// <summary>The PDA may go on a number key. Runs last, because other mods set the answer for all items.</summary>
[HarmonyPatch(typeof(InventoryController), nameof(InventoryController.IsAtBindablePlace))]
internal static class BindRule
{
    private static bool _failed;

    [HarmonyPriority(Priority.Last)]
    private static void Postfix(InventoryController __instance, Item item, ref bool __result)
    {
        try
        {
            if (item == null || item.StringTemplateId != PdaItem.Template) return;
            __result = CarriedPda.IsNeeded && CarriedPda.IsAtHand(__instance.Inventory.Equipment, item);
        }
        catch (Exception e)
        {
            if (!_failed) Plugin.Logger.LogWarning($"The PDA cannot go on a number key: {e}");
            _failed = true;
        }
    }
}

/// <summary>A number key with the PDA on it takes it out or puts it away. The game itself could not hold it.</summary>
[HarmonyPatch(typeof(Player), nameof(Player.SetQuickSlotItem))]
internal static class NumberKey
{
    private static bool _failed;

    private static bool Prefix(Player __instance, EBoundItem quickSlot)
    {
        try
        {
            Item? item = __instance.InventoryController?.FastAccess?.GetBoundItem(quickSlot);
            if (item == null || item.StringTemplateId != PdaItem.Template) return true;
            Plugin.Logger.LogInfo($"Number key for the PDA: {quickSlot}");
            PdaController.Instance?.AskByNumberKey(__instance);
            return false;
        }
        catch (Exception e)
        {
            if (!_failed) Plugin.Logger.LogWarning($"Reading a number key failed: {e}");
            _failed = true;
            return true;
        }
    }
}

/// <summary>
/// The game draws what is in a container beside its slot, as it does for a rig. A special slot is its own holder for that, so
/// the battery covered the next slot. Only the grid is left empty and switched off here. The holder is the slot itself and has
/// to stay on. The game asks whether the grid was filled before it uses it, also when the PDA is taken out again.
/// </summary>
[HarmonyPatch(typeof(EFT.UI.DragAndDrop.SearchableItemView), nameof(EFT.UI.DragAndDrop.SearchableItemView.ShowContents))]
internal static class NoBatteryBesideSlot
{
    private static bool _said, _failed;

    private static bool Prefix(EFT.UI.DragAndDrop.SearchableItemView __instance)
    {
        try
        {
            if (__instance._item is not { } item || item.StringTemplateId != PdaItem.Template) return true;
            // Without a slot it is a window or a panel, and there the battery has to be seen.
            var slot = __instance.GetComponent<EFT.UI.DragAndDrop.SearchableSlotView>();
            if (slot == null) return true;
            var grid = __instance._containedGridsView;
            if (grid == null || grid.gameObject.Pointer == __instance.gameObject.Pointer) return true;
            grid.gameObject.SetActive(false);
            if (!_said) Plugin.Logger.LogInfo($"PDA in slot {slot.Slot?.ID}: grid {grid.gameObject.name} off, slot shown {slot.gameObject.activeSelf}");
            _said = true;
            return false;
        }
        catch (Exception e)
        {
            if (!_failed) Plugin.Logger.LogWarning($"The PDA's battery could not be hidden beside its slot: {e}");
            _failed = true;
            return true;
        }
    }
}

/// <summary>
/// The server part gives the three batteries a charge for everyone, and the game writes it on them. Without batteries in
/// use it means nothing, so it is left out and the items look as they always did.
/// </summary>
[HarmonyPatch(typeof(EFT.UI.DragAndDrop.GridItemView), nameof(EFT.UI.DragAndDrop.GridItemView.UpdateInfo))]
internal static class NoChargeWithoutUse
{
    private static bool _failed;

    private static void Postfix(EFT.UI.DragAndDrop.GridItemView __instance)
    {
        try
        {
            if (_failed || CarriedPda.HasServerPart() != true || CarriedPda.NeedsBatteries) return;
            if (__instance.Item?.TryCast<BarterItem>() is not { ResourceHolderComponent: not null } item || Batteries.Of(item.StringTemplateId) == null) return;
            if (__instance.ItemValue is { } label && label != null) label.text = "";
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"The charge on batteries stays visible: {e}");
            _failed = true;
        }
    }
}
