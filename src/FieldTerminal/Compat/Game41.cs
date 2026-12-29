// Everything the 4.1 client names or keeps differently from the 5.0 client, in one place. The rest of the plugin uses the
// names of 5.0. Each of these was looked up in Assembly-CSharp of SPT 4.1.6 and 4.1.7, which is the same file; tools/check41
// checks the ones that are only known by name.
global using RevolverPistol = EFT.InventoryLogic.Revolver;
global using WeatherControllerMono = EFT.Weather.WeatherController; // in 5.0 the game has a second one without a scene

using System.Reflection;
using System.Reflection.Emit;
using Comfort.Common;
using EFT;
using EFT.CameraControl;
using EFT.InventoryLogic;
using EFT.Quests;
using EFT.UI;
using EFT.Weather;
using HarmonyLib;
using TMPro;
using UnityEngine;
using NightVisionEffect = BSG.CameraEffects.NightVision;

namespace FieldTerminal.Compat;

/// <summary>A setting of the texts that 4.1 only has as yes or no.</summary>
internal enum TextWrappingModes { NoWrap, Normal }

internal static class Game41
{
    private static readonly AccessTools.FieldRef<Player, Sounds> PlayerSounds = AccessTools.FieldRefAccess<Player, Sounds>("_playerSounds");
    private static readonly AccessTools.FieldRef<Player, float> FirstPersonLeftHand = AccessTools.FieldRefAccess<Player, float>("_firstPersonLeftHand");
    private static readonly AccessTools.FieldRef<CameraImage, RenderTexture?> Picture = AccessTools.FieldRefAccess<CameraImage, RenderTexture?>("_renderTexture");
    private static readonly AccessTools.FieldRef<ItemSpecificationPanel, Item?> Shown = AccessTools.FieldRefAccess<ItemSpecificationPanel, Item?>("_item");

    extension(Player player)
    {
        public Sounds? _playerSounds => PlayerSounds(player);
        public float _firstPersonLeftHand => FirstPersonLeftHand(player);
    }

    extension(CameraImage image)
    {
        public RenderTexture? _renderTexture { set => Picture(image) = value; }
    }

    extension(ItemSpecificationPanel panel)
    {
        public Item? _item => Shown(panel);
    }

    extension(EffectsController effects)
    {
        /// <summary>In 4.1 it is the camera that knows it, not its effects.</summary>
        public NightVisionEffect? NightVision => CameraManager.Instance.NightVision;
    }

    extension(WeatherController weather)
    {
        public ToDController? _timeOfDayController => weather.TimeOfDayController;
    }

    extension(TMP_Text text)
    {
        public TextWrappingModes textWrappingMode { set => text.enableWordWrapping = value != TextWrappingModes.NoWrap; }
    }

    extension(Quest quest)
    {
        public string Name => quest.Template?.Name ?? "";
    }

    /// <summary>Only asked when a condition has nothing that counts: then it is done or not.</summary>
    public static (double, double) CalculateConditionProgress(this Quest quest, Condition condition) => (quest.IsConditionDone(condition) ? condition.value : 0, condition.value);

    public static void GetPlayerItemsNonAlloc(this Inventory inventory, List<Item> into, EPlayerItems which) => into.AddRange(inventory.GetPlayerItems(which));

    private static AccessTools.FieldRef<bool>? _ignores;

    extension(GamePlayerOwner)
    {
        /// <summary>A menu, the console or a message has the keyboard. The field has only a number for a name (bool_0), so it is found as the one that SetIgnoreInput writes.</summary>
        public static bool IgnoreInput => (_ignores ??= AccessTools.StaticFieldRefAccess<bool>(IgnoreField()))();
    }

    internal static FieldInfo IgnoreField() => PatchProcessor.ReadMethodBody(AccessTools.DeclaredMethod(typeof(GamePlayerOwner), nameof(GamePlayerOwner.SetIgnoreInput)))
        .First(line => line.Key == OpCodes.Stsfld).Value as FieldInfo ?? throw new MissingFieldException(nameof(GamePlayerOwner), "the one SetIgnoreInput writes");
}
