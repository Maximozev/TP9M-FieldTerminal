using EFT.InventoryLogic;
using EFT.UI;
using FieldTerminal.Core;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
#if NETFRAMEWORK
using BepInEx.Bootstrap;
using BepInEx.Configuration;
#else
using BepInEx.Unity.IL2CPP;
using BepInEx.Unity.IL2CPP.Configuration;
using BepInEx.Configuration;
#endif

namespace FieldTerminal.Compat;

/// <summary>
/// The key of UI Fixes that unloads what is under the cursor. It asks the menu of the item for the game's own lines, and "Unload battery" is none of
/// them, so for the PDA this looks at the key itself. It is the player's key there, also after it was changed.
/// </summary>
internal static class UnloadKey
{
    private const string Id = "com.tyfon.uifixes";
    private static bool _looked, _failed;
    private static ConfigEntry<KeyboardShortcut>? _key;

    /// <summary>Every frame. The item under the cursor for which the key was pressed just now, or null.</summary>
    public static ItemContext? Pressed()
    {
        if (_failed) return null;
        try
        {
            if (!_looked) Find();
            if (_key == null || !_key.Value.IsDown()) return null;
            // As UI Fixes does it: not while something is dragged or a name is typed. A text field that it locked for its keys does not count.
            ItemUiContext screen = ItemUiContext.Instance;
            if (screen == null || !screen.isActiveAndEnabled || LooseCall.Get(screen, "_dragItemContext") != null || Types()) return null;
            return screen.CurrentItemContext;
        }
        catch (Exception e)
        {
            _failed = true;
            Plugin.Logger.LogWarning($"The unload key of UI Fixes does not take the battery out: {e}");
            return null;
        }
    }

    private static void Find()
    {
        _looked = true;
#if NETFRAMEWORK
        if (!Chainloader.PluginInfos.TryGetValue(Id, out var mod)) return;
#else
        if (!IL2CPPChainloader.Instance.Plugins.TryGetValue(Id, out var mod)) return;
#endif
        _key = AccessTools.Property(mod.Instance.GetType().Assembly.GetType("UIFixes.Settings"), "UnloadKeyBind")?.GetValue(null) as ConfigEntry<KeyboardShortcut>;
        if (_key == null) Plugin.Logger.LogWarning($"UI Fixes has no unload key that is known here, so it does not take the battery out of the PDA");
        else Plugin.Logger.LogInfo($"UI Fixes found: its unload key ({_key.Value}) takes the battery out of the PDA");
    }

    private static bool Types()
    {
        EventSystem events = EventSystem.current;
        GameObject? at = events == null ? null : events.currentSelectedGameObject;
        if (at == null || !at.activeInHierarchy) return false;
        var field = at.GetComponent<TMP_InputField>();
        return field != null && !field.readOnly;
    }
}
