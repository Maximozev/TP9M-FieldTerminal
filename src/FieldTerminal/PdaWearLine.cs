using EFT.InventoryLogic;
using EFT.UI;
using EFT.UI.DragAndDrop;
using FieldTerminal.Core;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace FieldTerminal;

/// <summary>
/// The PDA's condition as the game shows it on weapons: a thin orange line. In the Inspect window it is a copy of the game's own, on the icon
/// a smaller one of ours along the lower edge.
/// </summary>
internal static class PdaWearLine
{
    private const string Name = "PDA condition";
    private const float Thick = 2f, Edge = 2f;
    private static readonly Color Orange = new(0.84f, 0.52f, 0.15f, 1f), Red = new(0.77f, 0.10f, 0.08f, 1f), Empty = new(0f, 0f, 0f, 0.65f);
    private static readonly HashSet<string> Told = [];
    // The game uses its icons again for other items, so a line is hidden there. By the number of the icon, so other items cost next to nothing.
    private static readonly Dictionary<int, (RectTransform All, RectTransform Full, Image Colour)> Lines = [];
    private static readonly Dictionary<int, CharacteristicPanel> Panels = [];

    private static readonly System.Reflection.FieldInfo? Tooltip = AccessTools.Field(typeof(ItemSpecificationPanel), "_secondaryTooltip");

    public static void Patch(Harmony harmony)
    {
        PdaInInventory.Try(harmony, typeof(GridItemView), nameof(GridItemView.UpdateInfo), null, new HarmonyMethod(typeof(PdaWearLine), nameof(OnIcon)));
        PdaInInventory.Try(harmony, typeof(ItemSpecificationPanel), nameof(ItemSpecificationPanel.RecreateAttributeBars), null, new HarmonyMethod(typeof(PdaWearLine), nameof(InWindow)));
    }

    private static void Tell(string what, Exception e)
    {
        if (Told.Add(what)) Plugin.Logger.LogWarning($"{what}: {e}");
    }

    private static float? Shown(Item? item) => item != null && PdaItem.Is(item.StringTemplateId) && CarriedPda.IsNeeded ? PdaWear.Of(item) : null;

    private static void OnIcon(GridItemView __instance)
    {
        try
        {
            int id = __instance.GetInstanceID();
            bool has = Lines.TryGetValue(id, out var line) && line.All != null;
            float? now = Shown(__instance.Item);
            if (now is not { } condition || !__instance.Examined || !__instance.IsSearched)
            {
                if (has) line.All!.gameObject.SetActive(false);
                return;
            }
            if (!has) Lines[id] = line = Make(__instance.transform);
            float part = PdaCondition.Part(condition);
            line.Full.anchorMax = new Vector2(part, 1f);
            line.Colour.color = PdaCondition.IsLow(condition) ? Red : Orange;
            line.All!.SetAsLastSibling();
            line.All!.gameObject.SetActive(true);
            if (Told.Add("icon")) Plugin.Logger.LogInfo($"The PDA's icon shows its condition: {PdaCondition.Words(condition)}");
        }
        catch (Exception e) { Tell("The PDA's icon does not show its condition", e); }
    }

    private static (RectTransform, RectTransform, Image) Make(Transform icon)
    {
        // Icons that are gone, of a closed inventory.
        foreach (int old in Lines.Where(l => l.Value.All == null).Select(l => l.Key).ToArray()) Lines.Remove(old);
        (RectTransform all, _) = Bar(Name, icon, Empty);
        (all.anchorMin, all.anchorMax, all.pivot) = (new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f));
        (all.offsetMin, all.offsetMax) = (new Vector2(Edge, Edge - 1f), new Vector2(-Edge, Edge - 1f + Thick));
        (RectTransform full, Image colour) = Bar("Full", all, Orange);
        (full.anchorMin, full.anchorMax, full.offsetMin, full.offsetMax) = (Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        return (all, full, colour);
    }

    private static (RectTransform, Image) Bar(string name, Transform parent, Color colour)
    {
        var made = new GameObject(name) { layer = parent.gameObject.layer };
        var place = made.AddComponent<RectTransform>();
        place.SetParent(parent, false);
        // Never in the way of a layout, nor of the mouse.
        made.AddComponent<LayoutElement>().ignoreLayout = true;
        var picture = made.AddComponent<Image>();
        (picture.color, picture.raycastTarget) = (colour, false);
        return (place, picture);
    }

    /// <summary>The game makes this line for weapons only, in a part of the window that other items do not have. So the PDA gets a copy where the lines of other items are.</summary>
    private static void InWindow(ItemSpecificationPanel __instance)
    {
        try
        {
            int id = __instance.GetInstanceID();
            bool has = Panels.TryGetValue(id, out CharacteristicPanel? panel) && panel != null;
            if (Shown(__instance._item) is not { } condition || !__instance.Examined || Attribute(__instance._item) is not { } durability)
            {
                if (has) panel!.gameObject.SetActive(false);
                return;
            }
            if (!has)
            {
                foreach (int old in Panels.Where(p => p.Value == null).Select(p => p.Key).ToArray()) Panels.Remove(old);
                if (__instance._charDurability is not { } own || own == null || __instance._charPanelContainer is not { } list || list == null) return;
                panel = UnityEngine.Object.Instantiate(own.gameObject, list.transform, false).GetComponent<CharacteristicPanel>();
                panel.gameObject.name = Name;
                float height = own.GetComponent<RectTransform>().rect.height;
                var room = panel.GetComponent<LayoutElement>();
                if (room == null) room = panel.gameObject.AddComponent<LayoutElement>();
                room.ignoreLayout = false;
                if (room.minHeight <= 0f) room.minHeight = height > 4f ? height : 26f;
                Panels[id] = panel;
            }
            __instance._charPanelContainer.gameObject.SetActive(true);
            panel!.gameObject.SetActive(true);
            panel.Show(durability, (SimpleTooltip?)Tooltip?.GetValue(__instance), true, (int)PdaCondition.New);
            // Show only writes the name. The bar and the number are filled by this, as the game does it for a weapon.
            panel.CompareWith(null);
            if (panel.ValueText is { } number && number != null) number.text = PdaCondition.Number(condition);
            if (Told.Add("window")) Plugin.Logger.LogInfo($"The PDA's window shows its condition: {PdaCondition.Words(condition)}, {panel.GetComponent<RectTransform>().rect.size}");
        }
        catch (Exception e) { Tell("The PDA's window does not show its condition", e); }
    }

    /// <summary>The durability part brings it along.</summary>
    private static ItemAttribute? Attribute(Item item)
    {
        var all = item.Attributes;
        for (int i = 0; all != null && i < all.Count; i++) if (all[i]?.Id?.ToString() == nameof(EItemAttributeId.Durability)) return all[i];
        return null;
    }
}
