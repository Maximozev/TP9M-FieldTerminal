using EFT;
using HarmonyLib;

namespace FieldTerminal;

/// <summary>"May I sprint?" is no while the PDA is out and the player has switched that off in the settings.</summary>
[HarmonyPatch(typeof(MovementContext), nameof(MovementContext.CanSprint), MethodType.Getter)]
internal static class SprintRule
{
    private static void Postfix(MovementContext __instance, ref bool __result)
    {
        if (__result && PdaController.NoSprintFor != IntPtr.Zero && __instance.Pointer == PdaController.NoSprintFor) __result = false;
    }
}
