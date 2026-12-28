using Comfort.Common;
using EFT;
using EFT.Interactive;
using EFT.InventoryLogic;
using HarmonyLib;

namespace FieldTerminal;

/// <summary>
/// Hears about healing, weapon changes and reloads before the game starts them. The PDA then either goes away at once
/// or holds the action back for a moment, until the left hand is free.
/// </summary>
internal static class HandRequests
{
    public static void Patch(Harmony harmony)
    {
        // One by one: if a game update changes one of these, the others and the rest of the PDA still work.
        Try(harmony, typeof(Player), nameof(Player.TryProceed), nameof(BeforeTake));
        // The game's own player has a version of each of these that does not always come past the general one. What is asked twice for the same thing is let through.
        foreach (Type gun in (Type[])[typeof(Player.FirearmController), typeof(ClientFirearmController)])
        {
            Try(harmony, gun, nameof(Player.FirearmController.ReloadMag), nameof(BeforeReloadMag));
            Try(harmony, gun, nameof(Player.FirearmController.QuickReloadMag), nameof(BeforeQuickReloadMag));
            Try(harmony, gun, nameof(Player.FirearmController.ReloadCylinderMagazine), nameof(BeforeReloadCylinder));
            Try(harmony, gun, nameof(Player.FirearmController.ReloadWithAmmo), nameof(BeforeReloadWithAmmo));
            Try(harmony, gun, nameof(Player.FirearmController.ReloadBarrels), nameof(BeforeReloadBarrels));
            Try(harmony, gun, nameof(Player.FirearmController.CheckAmmo), nameof(BeforeCheckAmmo));
            Try(harmony, gun, nameof(Player.FirearmController.CheckChamber), nameof(BeforeCheckChamber));
            Try(harmony, gun, nameof(Player.FirearmController.ExamineWeapon), nameof(BeforeExamine));
            Try(harmony, gun, nameof(Player.FirearmController.RollCylinder), nameof(BeforeRoll));
        }
        Try(harmony, typeof(MovementContext), nameof(MovementContext.StartInteraction), nameof(BeforeInteract));
        Try(harmony, typeof(MovementState), nameof(MovementState.ExecuteDoorInteraction), nameof(BeforeDoor));
        Try(harmony, typeof(IdlePlayerState), nameof(IdlePlayerState.Pickup), nameof(BeforePickup));
    }

    // Doors, containers, bodies and switches come past one of these two, for bots as well: most of them past the second one.
    private static bool BeforeInteract(MovementContext __instance, WorldInteractiveObject interactive, InteractionResult interactionResult, Il2CppSystem.Action callback) =>
        Ask(pda => __instance._player is not { } player || pda.MayInteract(player, interactive, () => __instance.StartInteraction(interactive, interactionResult, callback)));

    private static bool BeforeDoor(MovementState __instance, WorldInteractiveObject interactive, InteractionResult interactionResult, Il2CppSystem.Action callback, Player user) =>
        Ask(pda => __instance.MovementContext?._player is not { } player || pda.MayInteract(player, interactive, () => player.CurrentManagedState.ExecuteDoorInteraction(interactive, interactionResult, callback, user)));

    private static bool BeforePickup(IdlePlayerState __instance, bool enabled, Il2CppSystem.Action action) =>
        !enabled || Ask(pda => __instance.MovementContext?._player is not { } player || pda.MayInteract(player, null, () => player.CurrentManagedState.Pickup(true, action)));

    private static void Try(Harmony harmony, Type type, string method, string prefix)
    {
        try { harmony.Patch(AccessTools.DeclaredMethod(type, method), new HarmonyMethod(typeof(HandRequests), prefix)); }
        catch (Exception e) { Plugin.Logger.LogWarning($"Cannot listen to {method}, the PDA will react a little later: {e.Message}"); }
    }

    /// <summary>False: the game must not start it now, because the PDA starts it itself in a moment.</summary>
    private static bool Ask(Func<PdaController, bool> ask)
    {
        try { return PdaController.Instance is not { } pda || ask(pda); }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Checking a hand action failed, letting it through: {e}");
            return true;
        }
    }

    private static bool BeforeTake(Player __instance, Item item, Callback<IHandsController> completeCallback, bool scheduled) =>
        Ask(pda => pda.MayTake(__instance, item, () => __instance.TryProceed(item, completeCallback, scheduled)));

    private static bool BeforeReloadMag(Player.FirearmController __instance, Magazine magazine, ItemAddress itemAddress, Callback callback) =>
        Ask(pda => pda.MayUseBothHands(__instance, "a reload", () => __instance.ReloadMag(magazine, itemAddress, callback)));

    private static bool BeforeQuickReloadMag(Player.FirearmController __instance, Magazine magazine, Callback callback) =>
        Ask(pda => pda.MayUseBothHands(__instance, "a reload", () => __instance.QuickReloadMag(magazine, callback)));

    private static bool BeforeReloadCylinder(Player.FirearmController __instance, AmmoPack ammoPack, Callback callback, bool quickReload) =>
        Ask(pda => pda.MayUseBothHands(__instance, "a reload", () => __instance.ReloadCylinderMagazine(ammoPack, callback, quickReload)));

    private static bool BeforeReloadWithAmmo(Player.FirearmController __instance, AmmoPack ammoPack, Callback callback) =>
        Ask(pda => pda.MayUseBothHands(__instance, "a reload", () => __instance.ReloadWithAmmo(ammoPack, callback)));

    private static bool BeforeReloadBarrels(Player.FirearmController __instance, AmmoPack ammoPack, ItemAddress placeToPutContainedAmmoMagazine, Callback callback) =>
        Ask(pda => pda.MayUseBothHands(__instance, "a reload", () => __instance.ReloadBarrels(ammoPack, placeToPutContainedAmmoMagazine, callback)));

    // These say whether they have started. Held back they have not, and whoever asked goes on as if the gun had been busy.
    private static bool BeforeCheckAmmo(Player.FirearmController __instance, ref bool __result) =>
        Ask(pda => pda.MayUseBothHands(__instance, "a look into the magazine", () => __instance.CheckAmmo())) || (__result = false);

    private static bool BeforeCheckChamber(Player.FirearmController __instance, ref bool __result) =>
        Ask(pda => pda.MayUseBothHands(__instance, "the chamber", () => __instance.CheckChamber())) || (__result = false);

    private static bool BeforeExamine(Player.FirearmController __instance, ref bool __result) =>
        Ask(pda => pda.MayUseBothHands(__instance, "a look at the gun", () => __instance.ExamineWeapon())) || (__result = false);

    private static bool BeforeRoll(Player.FirearmController __instance, bool rollToZeroCamora) =>
        Ask(pda => pda.MayUseBothHands(__instance, "the cylinder", () => __instance.RollCylinder(rollToZeroCamora)));
}
