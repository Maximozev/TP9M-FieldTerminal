using EFT;
using EFT.InventoryLogic;
using EFT.UI;
using FieldTerminal.Core;
using HarmonyLib;

namespace FieldTerminal;

/// <summary>
/// A drive with a recording that lies in the raid has a second line under Take. The game does the same with its own tapes for a player with its recorder:
/// LISTEN takes the thing, and then plays it.
/// </summary>
internal static class ListenLine
{
    private const string Take = "Take", Words = "LISTEN"; // the game's own names for the two, which it translates
    private static bool _told;

    public static void Patch(Harmony harmony)
    {
        if (DriveUpdates.HasRecordings) PdaInInventory.Try(harmony, typeof(InteractionContextHelper), nameof(InteractionContextHelper.GetAvailableInteractionState), null, new HarmonyMethod(typeof(ListenLine), nameof(Offer)));
    }

    private static void Offer(GamePlayerOwner owner, Item rootItem, AvailableInteractionState __result)
    {
        try
        {
            if (rootItem == null || DriveUpdates.Of(rootItem.StringTemplateId) is not Recording what || __result?.Actions is not { } lines) return;
            if (PdaController.Instance is not { } pda || owner == null || !pda.CanListen(owner.Player)) return;
            for (int i = 0; i < lines.Count; i++)
            {
                if (lines[i] is not { Disabled: false, Action: { } take } line || line.Name != Take) continue;
                string id = rootItem.Id;
                lines.Insert(i + 1, new InteractionAction { Name = Words, TargetName = line.TargetName, Action = (Action)(() => pda.Listen(what, id, take.Invoke)) });
                return;
            }
        }
        catch (Exception e)
        {
            if (!_told) Plugin.Logger.LogWarning($"A drive with a recording can only be taken, not listened to: {e}");
            _told = true;
        }
    }
}
