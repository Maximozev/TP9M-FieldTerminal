using System.Globalization;
using EFT;
using EFT.InventoryLogic;
using EFT.Repairing;
using FieldTerminal.Core;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using JsonType;
using Newtonsoft.Json.Linq;

namespace FieldTerminal;

/// <summary>
/// The PDA wears with the raid hours it is carried, and Mechanic repairs it, with the game's own durability. The game only reads and saves that for items
/// whose class has it, and to the game the PDA is a plain container. So the component is added here, and read and written beside the game's own work.
/// With FIKA everyone needs this: the game cannot unpack a PDA with durability from another player otherwise.
/// </summary>
internal static class PdaWear
{
    private static readonly HashSet<string> Told = [];
    private static readonly System.Random Random = new();
    // A class of the game that has what the component asks for. Kept here, so that it is never collected. What a repair costs in durability stays zero.
    private static KnifeTemplate? _shape;
    private static IRepairableComponentTemplate Shape => (_shape ??= new KnifeTemplate { Durability = (int)PdaCondition.New, MaxDurability = (int)PdaCondition.New }).Cast<IRepairableComponentTemplate>();

    public static void Patch(Harmony harmony)
    {
        PdaInInventory.Try(harmony, typeof(ItemFactory), nameof(ItemFactory.CreateItem), null, new HarmonyMethod(typeof(PdaWear), nameof(Give)));
        PdaInInventory.Try(harmony, typeof(ItemFactory), nameof(ItemFactory.GetDiff), null, new HarmonyMethod(typeof(PdaWear), nameof(Write)));
        PdaInInventory.Try(harmony, typeof(ProfileUpdatesHandler), nameof(ProfileUpdatesHandler.ManageChangedItems), null, new HarmonyMethod(typeof(PdaWear), nameof(Repaired)));
        PdaInInventory.Try(harmony, typeof(EFT.UI.ItemUiContext), nameof(EFT.UI.ItemUiContext.OpenRepairWindow), new HarmonyMethod(typeof(PdaWear), nameof(MayOpen)), null);
    }

    private static void Tell(string what, Exception e)
    {
        if (Told.Add(what)) Plugin.Logger.LogWarning($"{what}: {e}");
    }

    /// <summary>100 is new. Null: this item does not wear.</summary>
    public static float? Of(Item? item) => item == null ? null : Part(item)?.Durability;

    /// <summary>What decides how this PDA breaks: which one it is, and what the last repair changed.</summary>
    public static string BreakId(Item? item) => item == null ? "" : PdaCondition.BreakId(item.Id, Part(item) is { } part ? PdaCondition.BreakOf(part.MaxDurability) : 0);

    /// <summary>It was carried for this long in a raid.</summary>
    public static void Carried(Item pda, float seconds)
    {
        if (Part(pda) is not { } part) return;
        float before = part.Durability, now = PdaCondition.After(before, seconds, Plugin.Settings.WearHours.Value);
        if (now == before) return;
        // As good as new: from here on it breaks in another way than the last time.
        if (before >= part.MaxDurability)
        {
            int last = PdaCondition.BreakOf(part.MaxDurability), next = 1 + Random.Next(PdaCondition.Breaks - 1);
            part.MaxDurability = PdaCondition.Most(next != last ? next : next % (PdaCondition.Breaks - 1) + 1);
            now = Math.Min(now, part.MaxDurability);
        }
        part.Durability = now;
        if (PdaCondition.Stage(now) != PdaCondition.Stage(before)) Plugin.Logger.LogInfo($"PDA condition: {PdaCondition.Words(now)}");
    }

    private static RepairableComponent? Part(Item item)
    {
        var all = item.Components;
        if (all == null) return null;
        for (int i = 0; i < all.Count; i++) if (all[i].TryCast<RepairableComponent>() is { } part) return part;
        return null;
    }

    private static void Read(Item item, UnparsedData? saved)
    {
        if (Part(item) is not { } part || saved?.JToken?.TryCast<JObject>()?["Repairable"]?.TryCast<JObject>() is not { } wear || wear["Durability"] is not { } value) return;
        part.MaxDurability = PdaCondition.Most(wear["MaxDurability"] is { } most ? PdaCondition.BreakOf((float)most) : 0);
        part.Durability = Math.Min(part.MaxDurability, PdaCondition.Read((float)value));
    }

    /// <summary>For every item that the game makes, so everything else goes at once.</summary>
    private static void Give(Item __result, string templateId, UnparsedData itemDiff)
    {
        try
        {
            if (!PdaItem.Is(templateId) || __result == null) return;
            if (Part(__result) == null) __result.Components.Add(new RepairableComponent(__result, Shape).Cast<IItemComponent>());
            Read(__result, itemDiff);
        }
        catch (Exception e) { Tell("The PDA does not wear", e); }
    }

    /// <summary>The only way out to the profile.</summary>
    private static void Write(Item item, ref UnparsedData? __result)
    {
        try
        {
            if (item == null || !PdaItem.Is(item.StringTemplateId) || Part(item) is not { } part) return;
            __result ??= new UnparsedData { JToken = new JObject() };
            if (__result.JToken?.TryCast<JObject>() is not { } all) return;
            all["Repairable"] = JObject.Parse(string.Format(CultureInfo.InvariantCulture, "{{\"Durability\":{0},\"MaxDurability\":{1}}}", part.Durability, part.MaxDurability));
        }
        catch (Exception e) { Tell("The PDA's condition is not saved", e); }
    }

    /// <summary>What the server says after a repair.</summary>
    private static void Repaired(Il2CppSystem.Collections.Generic.List<Item> stashItems, Il2CppReferenceArray<FlatItem> changedItems)
    {
        try
        {
            if (changedItems == null || stashItems == null) return;
            foreach (FlatItem changed in changedItems)
            {
                if (changed == null || !PdaItem.Is(changed._tpl.ToString())) continue;
                string id = changed._id.ToString();
                for (int i = 0; i < stashItems.Count; i++)
                    if (stashItems[i] is { } item && item.Id == id)
                    {
                        Read(item, changed.upd);
                        item.RaiseRefreshEvent(false, false);
                        Plugin.Logger.LogInfo($"PDA condition after a change by the server: {(Of(item) is { } now ? PdaCondition.Words(now) : "unknown")}");
                    }
            }
        }
        catch (Exception e) { Tell("A repaired PDA stays worn until the next start of the game", e); }
    }

    /// <summary>Only Mechanic repairs it. As long as the player does not know him the game's window has nobody to show, and cannot open.</summary>
    private static bool MayOpen(RepairController repairController, ItemContext itemContext)
    {
        try
        {
            if (itemContext?.Item is not { } item || !PdaItem.Is(item.StringTemplateId)) return true;
            var known = Il2CppSystem.Linq.Enumerable.ToList(repairController.TraderRepairers);
            for (int i = 0; i < known.Count; i++) if (known[i].Id == Mechanic) return true;
            EFT.Communications.NotificationManager.DisplayWarningNotification("Only Mechanic repairs the PDA, and you cannot trade with Mechanic yet");
            return false;
        }
        catch (Exception e)
        {
            Tell("Whether Mechanic can repair the PDA is not known", e);
            return true;
        }
    }

    private const string Mechanic = "5a7c2eca46aef81a7ca2145d";
}
