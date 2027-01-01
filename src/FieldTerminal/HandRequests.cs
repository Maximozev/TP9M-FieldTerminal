using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using HarmonyLib;

namespace FieldTerminal;

/// <summary>
/// Hears about healing, weapon changes, reloads and all else that takes both hands before the game starts them. The PDA then either goes away at once
/// or holds the action back for a moment, until the left hand is free.
/// </summary>
internal static class HandRequests
{
    public static void Patch(Harmony harmony)
    {
        // One by one: if a game update changes one of these, the others and the rest of the PDA still work.
        Try(harmony, typeof(Player), nameof(Player.TryProceed), nameof(BeforeTake));
        Try(harmony, typeof(Player), nameof(Player.OnMakingShot), nameof(OnShot));
        // The player's own gun has a version of each of these that starts the work without asking the general one. Both are listened to: what is asked twice for the same thing is let through.
        Try(harmony, typeof(Player.FirearmController), nameof(Player.FirearmController.ReloadMag), nameof(BeforeReloadMag));
        Try(harmony, typeof(Player.FirearmController), nameof(Player.FirearmController.QuickReloadMag), nameof(BeforeQuickReloadMag));
        Try(harmony, typeof(Player.FirearmController), nameof(Player.FirearmController.ReloadCylinderMagazine), nameof(BeforeReloadCylinder));
        Try(harmony, typeof(Player.FirearmController), nameof(Player.FirearmController.ReloadWithAmmo), nameof(BeforeReloadWithAmmo));
        Try(harmony, typeof(Player.FirearmController), nameof(Player.FirearmController.ReloadBarrels), nameof(BeforeReloadBarrels));
        Try(harmony, typeof(Player.FirearmController), nameof(Player.FirearmController.CheckAmmo), nameof(BeforeCheckAmmo));
        Try(harmony, typeof(Player.FirearmController), nameof(Player.FirearmController.CheckChamber), nameof(BeforeCheckChamber));
        Try(harmony, typeof(Player.FirearmController), nameof(Player.FirearmController.ExamineWeapon), nameof(BeforeExamine));
        Try(harmony, typeof(Player.FirearmController), nameof(Player.FirearmController.RollCylinder), nameof(BeforeRoll));
        Try(harmony, typeof(ClientFirearmController), nameof(ClientFirearmController.ReloadMag), nameof(BeforeReloadMag));
        Try(harmony, typeof(ClientFirearmController), nameof(ClientFirearmController.QuickReloadMag), nameof(BeforeQuickReloadMag));
        Try(harmony, typeof(ClientFirearmController), nameof(ClientFirearmController.ReloadCylinderMagazine), nameof(BeforeReloadCylinder));
        Try(harmony, typeof(ClientFirearmController), nameof(ClientFirearmController.ReloadWithAmmo), nameof(BeforeReloadWithAmmo));
        Try(harmony, typeof(ClientFirearmController), nameof(ClientFirearmController.ReloadBarrels), nameof(BeforeReloadBarrels));
        Try(harmony, typeof(ClientFirearmController), nameof(ClientFirearmController.CheckAmmo), nameof(BeforeCheckAmmo));
        Try(harmony, typeof(ClientFirearmController), nameof(ClientFirearmController.CheckChamber), nameof(BeforeCheckChamber));
        Try(harmony, typeof(ClientFirearmController), nameof(ClientFirearmController.ExamineWeapon), nameof(BeforeExamine));
        Try(harmony, typeof(ClientFirearmController), nameof(ClientFirearmController.RollCylinder), nameof(BeforeRoll));
    }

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

    /// <summary>A shot goes through both arms, so a video filmed with the other hand shows it.</summary>
    private static void OnShot(Player __instance)
    {
        try { PdaController.Instance?.Fired(__instance); }
        catch (Exception e) { Plugin.Logger.LogWarning($"A shot could not shake the camera: {e.Message}"); }
    }

    private static bool BeforeTake(Player __instance, Item item, Callback<IHandsController> completeCallback, bool scheduled) =>
        Ask(pda => pda.MayTake(__instance, item, () => __instance.TryProceed(item, completeCallback, scheduled)));

    private static bool Both(Player.FirearmController gun, string why, bool quick, Action start) => Ask(pda => pda.MayUseBothHands(gun, why, quick, start));

    private static bool BeforeReloadMag(Player.FirearmController __instance, Magazine magazine, ItemAddress itemAddress, Callback callback) =>
        Both(__instance, "a reload", false, () => __instance.ReloadMag(magazine, itemAddress, callback));

    private static bool BeforeQuickReloadMag(Player.FirearmController __instance, Magazine magazine, Callback callback) =>
        Both(__instance, "a quick reload", true, () => __instance.QuickReloadMag(magazine, callback));

    private static bool BeforeReloadCylinder(Player.FirearmController __instance, AmmoPack ammoPack, Callback callback, bool quickReload) =>
        Both(__instance, quickReload ? "a quick reload" : "a reload", quickReload, () => __instance.ReloadCylinderMagazine(ammoPack, callback, quickReload));

    private static bool BeforeReloadWithAmmo(Player.FirearmController __instance, AmmoPack ammoPack, Callback callback) =>
        Both(__instance, "a reload", false, () => __instance.ReloadWithAmmo(ammoPack, callback));

    private static bool BeforeReloadBarrels(Player.FirearmController __instance, AmmoPack ammoPack, ItemAddress placeToPutContainedAmmoMagazine, Callback callback) =>
        Both(__instance, "a reload", false, () => __instance.ReloadBarrels(ammoPack, placeToPutContainedAmmoMagazine, callback));

    // These say whether they have started. Held back they have not, and whoever asked goes on as if the gun had been busy.
    private static bool BeforeCheckAmmo(Player.FirearmController __instance, ref bool __result) =>
        Both(__instance, "a look into the magazine", false, () => __instance.CheckAmmo()) || (__result = false);

    private static bool BeforeCheckChamber(Player.FirearmController __instance, ref bool __result) =>
        Both(__instance, "the chamber", false, () => __instance.CheckChamber()) || (__result = false);

    private static bool BeforeExamine(Player.FirearmController __instance, ref bool __result) =>
        Both(__instance, "a look at the gun", false, () => __instance.ExamineWeapon()) || (__result = false);

    private static bool BeforeRoll(Player.FirearmController __instance, bool rollToZeroCamora) =>
        Both(__instance, "the cylinder", false, () => __instance.RollCylinder(rollToZeroCamora));
}
