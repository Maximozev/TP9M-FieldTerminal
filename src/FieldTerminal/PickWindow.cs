using EFT.InventoryLogic;
using EFT.UI;
using EFT.UI.DragAndDrop;
using FieldTerminal.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FieldTerminal;

/// <summary>
/// The window with batteries and USB drives while the battery key is held. It is a copy of the one that the game shows for magazines, so it looks and
/// behaves the same. Of our own are only the words below the icons.
/// </summary>
internal sealed class PickWindow
{
    private const float Below = 3f, Wide = 62f, OneLine = 18f, TwoLines = 32f;
    private static readonly Color Plate = new(0f, 0f, 0f, 0.7f), Bright = new(0.855f, 0.855f, 0.737f, 1f), Red = new(0.88f, 0.25f, 0.2f, 1f);

    private readonly List<(RectTransform Words, RectTransform Icon)> _words = [];
    private AmmoSelector? _window;
    private InventoryScreenQuickAccessPanel? _bar;
    private BoundItemView? _slot;

    public bool IsOpen { get; private set; }

    /// <summary>Which one is chosen. The number of items: "cancel".</summary>
    public int At { get; private set; }

    /// <param name="pda">The window hangs at the quick slot of this one, or in the middle of that place.</param>
    /// <returns>False: the game does not have its window ready.</returns>
    public bool Open(IReadOnlyList<(Pick Pick, Item Item)> all, int start, InventoryController owner, Item? pda)
    {
        Close();
        try
        {
            if (CommonUI.Instance?.EftBattleUIScreen is not { } screen || screen == null || screen.transform.parent is not { } canvas || canvas == null) return false;
            var bar = screen.GetComponentInChildren<InventoryScreenQuickAccessPanel>(true);
            if (bar == null || bar.ammoSelector == null) return false;
            float size = canvas.lossyScale.x;
            // Below the middle of the bar when the PDA has no key, or the bar is not there, as in the hideout.
            var at = new Vector2(Screen.width / 2f - all.Count * 33f * size, Screen.height - 57f * size);
            if (bar.gameObject.activeInHierarchy)
            {
                _bar = bar;
                if (pda != null) _slot = SlotOf(bar, owner, pda);
                if (_slot != null) at = _slot.transform.position;
            }
            // Under the canvas itself: hidden quick slots would hide it too, and it hears none of the game's keys there.
            GameObject made = UnityEngine.Object.Instantiate(bar.ammoSelector.gameObject, canvas, false);
            made.name = "PDA batteries";
            _window = made.GetComponent<AmmoSelector>();
            _window.transform.SetAsLastSibling();
            _window.ShowAcceptableMags(Listed(all), owner, at, null);
            var icons = made.GetComponentsInChildren<GridItemView>(false);
            for (int i = 0; i < all.Count && i < icons.Length; i++) AddWords(icons[i], all[i].Pick);
            LayoutRebuilder.ForceRebuildLayoutImmediate(made.GetComponent<RectTransform>());
            _window.SelectedMagIndex = At = start;
            IsOpen = true;
            if (_bar != null) _bar.SetVisibility(true);
            if (_slot != null) _slot.ShowArrow(true);
            Follow();
            return true;
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"The window for batteries does not open: {e}");
            Close();
            return false;
        }
    }

    public void Choose(int at)
    {
        At = at;
        if (_window != null) _window.SelectedMagIndex = at;
    }

    /// <summary>Every frame: the words stay below their icons, wherever the game puts those.</summary>
    public void Follow()
    {
        foreach ((RectTransform words, RectTransform icon) in _words)
        {
            if (words == null || icon == null) continue;
            Rect room = icon.rect;
            words.position = icon.TransformPoint(new Vector3(room.center.x, room.yMin - Below, 0f));
        }
    }

    public void Close()
    {
        if (!IsOpen && _window == null) return;
        IsOpen = false;
        try
        {
            if (_slot != null) _slot.ShowArrow(false);
            if (_bar != null) _bar.SetVisibility(false);
            // Gives the icons back to the game, which uses them again.
            if (_window != null) _window.Close();
        }
        catch (Exception e) { Plugin.Logger.LogWarning($"The window for batteries does not close properly: {e}"); }
        if (_window != null) UnityEngine.Object.Destroy(_window.gameObject);
        _words.Clear();
        (_window, _bar, _slot) = (null, null, null);
    }

    private static BoundItemView? SlotOf(InventoryScreenQuickAccessPanel bar, InventoryController owner, Item pda)
    {
        foreach (BoundItemView slot in bar.GetComponentsInChildren<BoundItemView>(false))
            if (owner.FastAccess?.GetBoundItem(slot.BoundIndex)?.Id == pda.Id) return slot;
        return null;
    }

    private void AddWords(GridItemView icon, Pick pick)
    {
        // Its "57/100" would say the same once more, in the middle of the icon.
        TextMeshProUGUI own = icon.ItemValue;
        if (pick.Drive == null) own.gameObject.SetActive(false);
        var plate = new GameObject("Words") { layer = icon.gameObject.layer };
        var place = plate.AddComponent<RectTransform>();
        place.SetParent(_window!.transform, false);
        plate.AddComponent<LayoutElement>().ignoreLayout = true;
        (place.anchorMin, place.anchorMax, place.pivot) = (new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0.5f, 1f));
        place.sizeDelta = new Vector2(Wide, pick.Text.Length > 9 ? TwoLines : OneLine);
        var back = plate.AddComponent<Image>();
        (back.color, back.raycastTarget) = (Plate, false);
        var held = new GameObject("Text") { layer = plate.layer };
        var room = held.AddComponent<RectTransform>();
        room.SetParent(place, false);
        (room.anchorMin, room.anchorMax, room.offsetMin, room.offsetMax) = (Vector2.zero, Vector2.one, new Vector2(2f, 1f), new Vector2(-2f, -1f));
        var text = held.AddComponent<TextMeshProUGUI>();
        (text.font, text.raycastTarget, text.alignment) = (own.font, false, TextAlignmentOptions.Center);
        (text.enableAutoSizing, text.fontSizeMin, text.fontSizeMax) = (true, 8f, 14f);
        text.color = pick.IsLow ? Red : Bright;
        text.text = pick.Text;
        _words.Add((place, icon.GetComponent<RectTransform>()));
    }

    private static Il2CppSystem.Collections.Generic.IEnumerable<Item> Listed(IReadOnlyList<(Pick Pick, Item Item)> all)
    {
        var list = new Il2CppSystem.Collections.Generic.List<Item>();
        foreach ((_, Item item) in all) list.Add(item);
        return list.Cast<Il2CppSystem.Collections.Generic.IEnumerable<Item>>();
    }
}
