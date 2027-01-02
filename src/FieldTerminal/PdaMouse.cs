using EFT;
using EFT.InputSystem;
using EFT.InventoryLogic;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace FieldTerminal;

/// <summary>
/// While the PDA has the mouse, the game does not: the view stands still and the mouse buttons and wheel do nothing.
/// Walking, leaning, jumping and every key but the one for the inventory go on as usual. Only the player's own input passes here, never a
/// bot's. The PDA is asked anew each time, so nothing can stay blocked when it goes away or fails.
/// </summary>
internal static class PdaMouse
{
    /// <summary>Nodding, which the game has on the middle mouse button. By its name, because not every version of the game has it.</summary>
    private static readonly ECommand? Nod = Enum.TryParse("Nidnod", out ECommand nod) ? nod : null;

    public static void Patch(Harmony harmony)
    {
        Try(harmony, typeof(GamePlayerOwner), nameof(GamePlayerOwner.TranslateAxes), nameof(BeforeAxes));
        Try(harmony, typeof(GamePlayerOwner), nameof(GamePlayerOwner.TranslateCommand), nameof(BeforeCommand));
        // The hideout goes on with its own flashlight when the player's part did nothing, so it needs to be asked first.
        Try(harmony, typeof(HideoutPlayerOwner), nameof(HideoutPlayerOwner.TranslateCommand), nameof(BeforeCommand));
        // In a raid this is where the inventory key arrives.
        Try(harmony, typeof(EftGamePlayerOwner), nameof(EftGamePlayerOwner.TranslateCommand), nameof(BeforeInventory));
    }

    private static void Try(Harmony harmony, Type type, string method, string prefix)
    {
        try { harmony.Patch(AccessTools.DeclaredMethod(type, method), new HarmonyMethod(typeof(PdaMouse), prefix) { priority = Priority.First }); }
        catch (Exception e) { Plugin.Logger.LogWarning($"Cannot listen to {type.Name}.{method}, the mouse or the inventory key will also reach the game: {e.Message}"); }
    }

    private static void BeforeAxes(ref Il2CppStructArray<float> axes)
    {
        try
        {
            if (axes == null || PdaController.Instance is not { KeepsView: true }) return;
            // The array is filled anew every frame. Walking and leaning stay, and so does looking around with the game's free
            // look key: only then the mouse arrives as LookX and LookY.
            if (axes.Length <= (int)EAxis.LookY) return;
            if (axes[(int)EAxis.LookX] != 0f || axes[(int)EAxis.LookY] != 0f) PdaController.Instance.LooksFreely();
            axes[(int)EAxis.TurnX] = axes[(int)EAxis.TurnY] = 0f;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Keeping the view still failed: {e}"); }
    }

    /// <summary>The hands are busy with the PDA: the inventory stays closed, and its key puts the PDA away.</summary>
    private static bool BeforeInventory(ECommand command, ref InputNode.ETranslateResult __result)
    {
        if (command != ECommand.ToggleInventory) return true;
        try
        {
            if (PdaController.Instance is not { } pda || !pda.TakesInventoryKey()) return true;
            __result = InputNode.ETranslateResult.Block;
            return false;
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Keeping the inventory closed failed: {e}");
            return true;
        }
    }

    private static bool BeforeCommand(GamePlayerOwner __instance, ECommand command, ref InputNode.ETranslateResult __result)
    {
        if (command == ECommand.ToggleInventory) return BeforeInventory(command, ref __result);
        if (command is ECommand.ChamberUnload or ECommand.UnloadMagazine or ECommand.FoldStock) return BeforeUnload(__instance, command, ref __result);
        try
        {
            if (!(command == ECommand.ExamineWeapon && PdaController.Instance is { KeepsExamine: true } || command == Nod && PdaController.Instance is { KeepsPointerKey: true } || IsButton(command) && PdaController.Instance is { HasButtons: true } || IsWheel(command) && PdaController.Instance is { UsesWheel: true } && !MagazineLoading.HasKey)) return true;
            __result = InputNode.ETranslateResult.Block;
            return false;
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Keeping a mouse button from the game failed: {e}");
            return true;
        }
    }

    /// <summary>
    /// The round out of the chamber, the magazine out, the stock folded: these keys move items instead of asking the gun, so HandRequests does not
    /// hear of them. The PDA goes down first, and then the key is pressed again. When there is nothing to take out or fold it stays.
    /// </summary>
    private static bool BeforeUnload(GamePlayerOwner owner, ECommand command, ref InputNode.ETranslateResult __result)
    {
        try
        {
            if (PdaController.Instance is not { } pda || owner.Player?.HandsController?.TryCast<Player.FirearmController>() is not { } gun || gun.Item?.TryCast<Weapon>() is not { } weapon) return true;
            string? why = command switch
            {
                ECommand.ChamberUnload => weapon.ChamberAmmoCount > 0 ? "the round in the chamber" : null,
                ECommand.UnloadMagazine => weapon.ReloadMode is Weapon.EReloadMode.ExternalMagazine or Weapon.EReloadMode.ExternalMagazineWithInternalReloadSupport && weapon.GetCurrentMagazine() != null ? "taking the magazine out" : null,
                _ => ItemManipulator.CanFold(weapon, out _) ? "the stock" : null,
            };
            if (why == null || pda.MayUseBothHands(gun, why, false, () => owner.TranslateCommand(command))) return true;
            __result = InputNode.ETranslateResult.Block;
            return false;
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Putting the PDA down first failed, letting it through: {e}");
            return true;
        }
    }

    // Only what starts something. The ends (EndShooting, EndAlternativeShooting, FinishHighThrow...) always go through,
    // so nothing that began before can stay held.
    private static bool IsButton(ECommand command) => command is
        ECommand.ToggleShooting or ECommand.ToggleAlternativeShooting or ECommand.PressAlternativeShooting
        or ECommand.TryHighThrow or ECommand.TryLowThrow;

    /// <summary>Alone: walking speed. With C: how low to walk. With R: magazine. With Alt: scope.</summary>
    private static bool IsWheel(ECommand command) => command is
        ECommand.ScrollNext or ECommand.ScrollPrevious or ECommand.NextWalkPose or ECommand.PreviousWalkPose
        or ECommand.NextMagazine or ECommand.PreviousMagazine or ECommand.ScopeZoomIn or ECommand.ScopeZoomOut;
}
