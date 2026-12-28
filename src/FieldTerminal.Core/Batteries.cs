using System;
using System.Collections.Generic;
using System.Linq;

namespace FieldTerminal.Core;

/// <summary>A battery of the game that the PDA can run on.</summary>
/// <param name="Minutes">How long a full one keeps the screen on, unless the player chooses something else.</param>
public sealed record BatteryType(string Template, string Name, int Minutes, BatteryShape Shape);

/// <summary>What it looks like in the hand: two AA cells, two green ones of the same size, or a flat pack.</summary>
public enum BatteryShape { Cells, Green, Pack }

/// <summary>How full a battery is, 0 to 1, and how long it keeps the screen on from now.</summary>
public readonly record struct BatteryLeft(float Part, float Minutes);

public static class Batteries
{
    public const float LeastMinutes = 0.5f, MostMinutes = 600f;

    public static readonly IReadOnlyList<BatteryType> All =
    [
        new("5672cb124bdc2d1a0f8b4568", "AA", 20, BatteryShape.Cells),
        new("590a358486f77429692b2790", "Rechargeable", 45, BatteryShape.Pack),
        new("5e2aedd986f7746d404f3aa4", "GreenBat", 180, BatteryShape.Green),
    ];

    public static BatteryType? Of(string? template) => All.FirstOrDefault(b => b.Template == template);

    /// <summary>
    /// Which of the batteries at hand goes in: the fullest one, and of equally full ones the one that lasts longer. -1: none is
    /// worth it, because all are empty or the one inside is as full and lasts as long.
    /// </summary>
    public static int Choose(BatteryLeft? inside, IReadOnlyList<BatteryLeft> atHand)
    {
        int best = -1;
        for (int i = 0; i < atHand.Count; i++)
        {
            BatteryLeft b = atHand[i];
            if (b.Part <= 0f || inside is { } now && b.Part <= now.Part && b.Minutes <= now.Minutes) continue;
            if (best < 0 || b.Part > atHand[best].Part || b.Part == atHand[best].Part && b.Minutes > atHand[best].Minutes) best = i;
        }
        return best;
    }
}

/// <summary>What the PDA has to run on, from worst to best.</summary>
public enum PowerSource { None, NotAccepted, Empty, Charged }

/// <summary>Says once when a battery gets low, and once more when it is nearly empty.</summary>
public sealed class LowBattery
{
    public const int Low = 20, Nearly = 5;

    private int _last = 100;

    /// <summary>The limit that was just reached, or 0. Null: there is no battery that counts.</summary>
    public int Step(int? percent)
    {
        if (percent is not { } now) { _last = 100; return 0; }
        int before = _last;
        _last = now;
        if (now <= 0) return 0; // that is not a warning any more
        return now <= Nearly && before > Nearly ? Nearly : now <= Low && before > Low ? Low : 0;
    }
}
