namespace FieldTerminal.Core;

public enum WearStage { New, Used, Worn, Damaged, Broken }

/// <summary>How worn a PDA is: 100 is new, and it never gets below 10. The game calls an item with 1 or less broken, and a PDA always works.</summary>
public static class PdaCondition
{
    public const float New = 100f, Least = 10f, UsualHours = 30f, MostHours = 300f;
    /// <summary>From here down the cover of the battery is gone.</summary>
    public const float CoverLost = 45f;

    /// <param name="seconds">In a raid, with the PDA anywhere in the gear.</param>
    /// <param name="hours">Raid hours from new to the lowest. 0: it does not wear.</param>
    public static float After(float now, float seconds, float hours) =>
        !(hours > 0f) || !(seconds > 0f) || now <= Least ? now : Math.Max(Least, now - (New - Least) * seconds / (hours * 3600f));

    /// <summary>What is read from a profile, whatever is in there. A repair can leave a little less than the whole.</summary>
    public static float Read(float saved) => float.IsNaN(saved) || saved >= 99.5f ? New : Math.Max(0f, saved);

    public static WearStage Stage(float now) => now > 88f ? WearStage.New : now > 70f ? WearStage.Used : now > CoverLost ? WearStage.Worn : now > 20f ? WearStage.Damaged : WearStage.Broken;

    /// <summary>0 is new, 1 as worn as it gets. The damage pictures say at which of these each mark appears.</summary>
    public static float Wear(float now) => Math.Clamp((New - now) / (New - Least), 0f, 1f);

    /// <param name="wear">0 to 1, see Wear.</param>
    public static bool HasLostCover(float wear) => wear >= Wear(CoverLost) - 0.0001f;

    public const string Real = "Real wear";
    private static readonly (string Name, float Condition)[] Looks = [("New, 100", 100f), ("Used, 80", 80f), ("Worn, 60", 60f), ("Damaged, 45", 45f), ("Damaged, 30", 30f), ("Broken, 10", 10f)];
    /// <summary>To look at in the settings.</summary>
    public static string[] Previews => [Real, .. Looks.Select(l => l.Name)];

    /// <summary>The wear of one of these, 0 to 1. Null: the real one.</summary>
    public static float? Preview(string name)
    {
        foreach ((string look, float condition) in Looks) if (look == name) return Wear(condition);
        return null;
    }

    public static string Words(float now) => $"{Stage(now)}, {(int)Math.Ceiling(now)} of 100";
}
