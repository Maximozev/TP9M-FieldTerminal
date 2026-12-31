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

    // Every repair brings new glass and new paint, and they wear and break in another way than the ones before. Which way is a number that has to be saved with the
    // item, and all the game saves is the condition and its most. So it is in the last digits of the most: 100 less a few hundredths, which nobody sees.
    private const float Digit = 0.00004f;
    public const int Breaks = 1000;
    /// <summary>The most condition a PDA has that breaks in this way.</summary>
    /// <param name="number">0, for one that was never repaired, up to but not Breaks.</param>
    public static float Most(int number) => New - Math.Clamp(number, 0, Breaks - 1) * Digit;

    /// <summary>In which way it breaks.</summary>
    public static int BreakOf(float most) => most < Most(Breaks - 1) - Digit / 2f || !(most <= New) ? 0 : (int)Math.Round((New - most) / Digit);

    /// <summary>What decides all the damage of one PDA.</summary>
    public static string BreakId(string id, int number) => number == 0 ? id : $"{id}/{number}";

    public static WearStage Stage(float now) => now > 88f ? WearStage.New : now > 70f ? WearStage.Used : now > CoverLost ? WearStage.Worn : now > 20f ? WearStage.Damaged : WearStage.Broken;

    /// <summary>0 is new, 1 as worn as it gets. The damage pictures say at which of these each mark appears.</summary>
    public static float Wear(float now) => Math.Clamp((New - now) / (New - Least), 0f, 1f);

    /// <param name="wear">0 to 1, see Wear.</param>
    public static bool HasLostCover(float wear) => wear >= Wear(CoverLost) - 0.0001f;

    /// <summary>How well the battery cover still clicks shut: 1 on a new one, 0 on one that is about to lose it.</summary>
    /// <param name="wear">0 to 1, see Wear.</param>
    public static float CoverHolds(float wear) => float.IsNaN(wear) ? 1f : Math.Clamp(1f - wear / Wear(CoverLost), 0f, 1f);

    /// <summary>How much of the line on the icon is full. A new one is full to the end, and the lowest still shows a little.</summary>
    public static float Part(float now) => float.IsNaN(now) ? 1f : Math.Clamp(now / New, 0.03f, 1f);

    /// <summary>The line is red, at the same place as the game's.</summary>
    public static bool IsLow(float now) => now <= 15f;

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

    /// <summary>On the bar in the Inspect window.</summary>
    public static string Number(float now) => $"{(int)Math.Ceiling(now)}/{(int)New}";
}
