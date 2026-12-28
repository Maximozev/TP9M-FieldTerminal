using EFT;
using EFT.InputSystem;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace FieldTerminal;

/// <summary>
/// While the pointer is on the PDA's screen the game does not get the mouse: the view stands still and the mouse buttons do nothing. Walking,
/// leaning, jumping and all keys go on as usual. Only the player's own input passes here, never a bot's. The PDA is asked anew each time, so
/// nothing can stay blocked when it goes away or fails. With the pointer switched off in the settings all of this lets everything through.
/// By JoelHauser.
/// </summary>
internal static class PdaMouse
{
    public static void Patch(Harmony harmony)
    {
        Try(harmony, typeof(GamePlayerOwner), nameof(GamePlayerOwner.TranslateAxes), nameof(BeforeAxes));
        Try(harmony, typeof(GamePlayerOwner), nameof(GamePlayerOwner.TranslateCommand), nameof(BeforeCommand));
        // The hideout goes on with its own flashlight when the player's part did nothing, so it needs to be asked first.
        Try(harmony, typeof(HideoutPlayerOwner), nameof(HideoutPlayerOwner.TranslateCommand), nameof(BeforeCommand));
    }

    private static void Try(Harmony harmony, Type type, string method, string prefix)
    {
        try { harmony.Patch(AccessTools.DeclaredMethod(type, method), new HarmonyMethod(typeof(PdaMouse), prefix) { priority = Priority.First }); }
        catch (Exception e) { Plugin.Logger.LogWarning($"Cannot listen to {type.Name}.{method}, with the pointer on the mouse will also reach the game: {e.Message}"); }
    }

    private static void BeforeAxes(ref Il2CppStructArray<float> axes)
    {
        try
        {
            if (PdaController.Instance is not { KeepsView: true } pda || axes == null || axes.Length <= (int)EAxis.LookY) return;
            // The array is filled anew every frame. Walking and leaning stay, and so does looking around with the game's free
            // look key: only then the mouse arrives as LookX and LookY.
            if (axes[(int)EAxis.LookX] != 0f || axes[(int)EAxis.LookY] != 0f) pda.LooksFreely();
            axes[(int)EAxis.TurnX] = axes[(int)EAxis.TurnY] = 0f;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Keeping the view still failed: {e}"); }
    }

    // Only what starts something. The ends (EndShooting, EndAlternativeShooting...) always go through, so nothing that began before can stay held.
    private static bool BeforeCommand(ECommand command, ref InputNode.ETranslateResult __result)
    {
        if (command is not (ECommand.ToggleShooting or ECommand.ToggleAlternativeShooting or ECommand.PressAlternativeShooting or ECommand.TryHighThrow or ECommand.TryLowThrow)) return true;
        try
        {
            if (PdaController.Instance is not { HasButtons: true }) return true;
            __result = InputNode.ETranslateResult.Block;
            return false;
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Keeping a mouse button from the game failed: {e}");
            return true;
        }
    }
}
