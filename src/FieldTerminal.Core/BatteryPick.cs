using System;
using System.Collections.Generic;
using System.Linq;

namespace FieldTerminal.Core;

/// <summary>One item in the window that opens while the battery key is held: a battery, or a USB drive.</summary>
/// <param name="At">Its number in the list it came from.</param>
/// <param name="Drive">Null: a battery.</param>
/// <param name="Text">What stands below the icon.</param>
/// <param name="IsLow">A battery with little left.</param>
public sealed record Pick(int At, DriveUpdate? Drive, string Text, bool IsLow);

/// <summary>What the player can choose from while the battery key is held, as the game does it with the magazines of a weapon. Behind the last item comes "cancel".</summary>
public static class BatteryPick
{
    /// <summary>One row of the game's window, with "cancel" at its end.</summary>
    public const int Most = 10;
    private const int MostDrives = 4;

    /// <summary>So long the key has to be held, in seconds. Shorter, and the fullest battery goes in at once. The wheel does not wait for it.</summary>
    public const float HoldFor = 0.25f;

    /// <summary>The fullest battery first and no empty ones, then one drive of each kind, those with something new first.</summary>
    /// <param name="hidden">The player does not see how full a battery is, see Compat.BatteriesRecharged.</param>
    public static IReadOnlyList<Pick> List(IReadOnlyList<BatteryLeft> batteries, IReadOnlyList<DriveUpdate> drives, Func<DriveUpdate, bool> installed, bool hidden = false)
    {
        Pick[] plugs = [.. drives.Select((d, i) => new Pick(i, d, d.Name, false)).GroupBy(p => p.Drive!.Template).Select(g => g.First()).OrderBy(p => installed(p.Drive!)).Take(MostDrives)];
        return
        [
            .. batteries.Select((b, i) => (Left: b, At: i)).Where(b => b.Left.Part > 0f).OrderByDescending(b => b.Left.Part).ThenByDescending(b => b.Left.Minutes).Take(Most - plugs.Length)
                .Select(b => PdaItem.Percent(b.Left.Part, 1f) is var percent && hidden ? new Pick(b.At, null, "?", false) : new Pick(b.At, null, $"{percent}%", percent <= LowBattery.Low)),
            .. plugs,
        ];
    }

    /// <summary>What is chosen when it opens: what a short press would take, or else a drive with something new, or else "cancel". Letting go at once never makes it worse.</summary>
    public static int Start(IReadOnlyList<Pick> all, BatteryLeft? inside, IReadOnlyList<BatteryLeft> batteries, Func<DriveUpdate, bool> installed)
    {
        int best = Batteries.Choose(inside, batteries);
        for (int i = 0; i < all.Count; i++) if (all[i].Drive == null && all[i].At == best) return i;
        for (int i = 0; i < all.Count; i++) if (all[i].Drive is { } drive && !installed(drive)) return i;
        return all.Count;
    }

    /// <summary>Round and round, with "cancel" as the last place.</summary>
    public static int Move(int at, int step, int count) => ((at + step) % (count + 1) + count + 1) % (count + 1);
}
