using EFT;
using EFT.InventoryLogic;
using FieldTerminal.Core;

namespace FieldTerminal;

/// <summary>
/// Tells the game that a recording was heard, so that the quests which ask for the tape count it. The game does the same in the moment its own recorder begins:
/// it notes the tape as completed in the profile, the quests listen to that, and the server gets it with the end of the raid. Nothing can be taken back by it.
/// </summary>
internal static class HeardTape
{
    /// <returns>What the player has to know, or null.</returns>
    public static string? Began(Recording what, Player player, bool hideout)
    {
        try
        {
            Profile profile = player.Profile;
            var tape = new MongoID(what.Tape);
            var known = profile.Cast<IInventoryProfileInfo>();
            if (InventoryProfileInfoExtensions.IsCompletableItemCompleted(known, tape))
            {
                ActionLog.Did($"tape {what.Name}: the game has it as heard already");
                return null;
            }
            // Outside of a raid the server would not hear of it, and a scav has a profile of its own.
            if (hideout || player.Side == EPlayerSide.Savage)
            {
                ActionLog.Did($"tape {what.Name}: not noted, {(hideout ? "this is the hideout" : "this is a scav")}");
                return what.ForQuest ? "Quests only count it in a raid with your PMC" : null;
            }
            profile.SetCompletableItemValue(tape, true, false);
            ActionLog.Did($"tape {what.Name}: {(InventoryProfileInfoExtensions.IsCompletableItemCompleted(known, tape) ? "noted as heard" : "the game did not take it as heard")}");
        }
        catch (Exception e) { Plugin.Logger.LogError($"The recording {what.Name} does not count for quests: {e}"); }
        return null;
    }
}
