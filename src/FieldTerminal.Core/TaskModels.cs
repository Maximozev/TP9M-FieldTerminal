namespace FieldTerminal.Core;

/// <summary>One objective of a task, already translated for display. Maps: the only maps it can be done on, or null.</summary>
public sealed record TaskObjective(string Text, double Current, double Target, bool Done, bool Optional = false,
    IReadOnlyList<string>? Maps = null);

/// <summary>An active task. LocationId is null, empty or "any" when the task is not tied to a map.</summary>
/// <param name="Stages">Ids of the tasks this one is made of: the game splits story chapters into nameless stages.</param>
public sealed record PdaTask(string Id, string Name, string? LocationId, IReadOnlyList<TaskObjective> Objectives,
    string? TraderId = null, string Description = "", IReadOnlyList<string>? Stages = null);

public enum PdaMode
{
    Hidden,
    TwoHanded,
    OneHanded,
}

/// <summary>What the player is doing this frame, as far as the PDA cares.</summary>
/// <param name="HasHandgun">A handgun is equipped and can be drawn.</param>
/// <param name="HoldingHandgun">A handgun is in the hands now.</param>
/// <param name="HoldingOtherItem">Something that is neither a handgun nor empty hands is in the hands.</param>
/// <param name="ShortAction">Reloading, clearing a jam, or a similar short hand action.</param>
/// <param name="LongAction">Healing, eating, throwing a grenade, inventory open, climbing.</param>
/// <param name="Alive">The player is alive and in a raid.</param>
public readonly record struct PlayerContext(
    bool HasHandgun,
    bool HoldingHandgun,
    bool HoldingOtherItem,
    bool ShortAction,
    bool LongAction,
    bool Alive, bool Inventory = false);
