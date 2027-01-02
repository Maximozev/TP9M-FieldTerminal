using System;
using System.Collections.Generic;

namespace FieldTerminal.Core;

/// <summary>A PDA that the player carries.</summary>
/// <param name="Source">What it has to run on. Charged too when no batteries are needed.</param>
/// <param name="Charge">What is left in its battery, or less than 0 without one.</param>
public readonly record struct CarriedOne(string Id, PdaUnit Unit, PowerSource Source, float Charge);

/// <summary>The rules for a PDA that is an item: where it can be used from, and how its battery runs down.</summary>
public static class PdaItem
{
    /// <summary>The item made by the server part. Never change it: it is in the profiles.</summary>
    public const string Template = "6b2fa3d45e81c07b92f4d001";

    /// <summary>The TP-9M2. Never change it either.</summary>
    public const string TemplateV2 = "6b2fa3d45e81c07b92f4d011";

    /// <summary>The same battery lasts this much longer in the TP-9M2.</summary>
    public const float LifeV2 = 1.5f;

    /// <summary>Which device an item is, or null: it is no PDA.</summary>
    public static PdaUnit? UnitOf(string? template) => template switch { Template => PdaUnit.FieldPda, TemplateV2 => PdaUnit.RuggedTablet, _ => null };

    public static bool Is(string? template) => UnitOf(template) != null;

    /// <summary>The name of the material of the item's case, from its bundle. Camo And Stickers keeps its camos by it.</summary>
    public static string MaterialOf(PdaUnit unit) => unit == PdaUnit.RuggedTablet ? "item_fieldterminal_v2" : "item_fieldterminal";

    /// <summary>How many times as long as in the first PDA a battery lasts.</summary>
    public static float Life(PdaUnit? unit) => unit == PdaUnit.RuggedTablet ? LifeV2 : 1f;

    /// <summary>
    /// Which of the PDAs is the one to use: the one whose number key was pressed, or else the last one used while it works. When only others work,
    /// or it is not known, the first one found that works decides about the device, and of several of that kind the fullest is taken.
    /// </summary>
    /// <param name="asked">The one that the player asked for by its number key.</param>
    /// <param name="inHands">The device that is out. It is never exchanged for another kind by itself, so without one of its kind there is none.</param>
    /// <param name="last">The one used last.</param>
    /// <returns>Its number, or -1.</returns>
    public static int Choose(IReadOnlyList<CarriedOne> carried, string? asked, PdaUnit? inHands, string? last)
    {
        int best = -1;
        bool works = false;
        for (int i = 0; i < carried.Count; i++)
        {
            if (inHands != null && carried[i].Unit != inHands) continue;
            if (asked != null && carried[i].Id == asked) return i;
            works |= carried[i].Source == PowerSource.Charged;
        }
        for (int i = 0; i < carried.Count; i++)
        {
            CarriedOne one = carried[i];
            if (inHands != null && one.Unit != inHands || works && one.Source != PowerSource.Charged) continue;
            // In the hands, one that has run down makes room for another of its kind that is worth more.
            if (one.Id == last && (works || inHands == null)) return i;
            if (best < 0 || one.Unit == carried[best].Unit && (one.Source, one.Charge).CompareTo((carried[best].Source, carried[best].Charge)) > 0) best = i;
        }
        return best;
    }

    /// <summary>What is left of a charge from 0 to <paramref name="full"/> after the screen was on for a while.</summary>
    public static float Drain(float charge, float full, float seconds, float minutes) =>
        minutes <= 0f || seconds <= 0f ? charge : Math.Clamp(charge - full * seconds / (minutes * 60f), 0f, full);

    /// <summary>The line of Flogger in the item menu.</summary>
    public const string QuickSell = "flogger.quicksell";

    /// <summary>
    /// Flogger adds what the flea market would have paid. The PDA can never be sold there, so on it that only makes the whole menu
    /// wide: "Quick sell (2 items, ~136,697 ₽, ~89,417 ₽ lost to flea locks)". What it does sell for stays.
    /// </summary>
    public static string ShortSell(string text)
    {
        if (!text.EndsWith(")", StringComparison.Ordinal)) return text;
        int cut = text.EndsWith(" lost to flea locks)", StringComparison.Ordinal) ? text.LastIndexOf(", ~", StringComparison.Ordinal) : text.LastIndexOf(", flea locked ~", StringComparison.Ordinal);
        return cut > 0 ? text.Substring(0, cut) + ")" : text;
    }

    /// <summary>Whole percent. It only says 0 when nothing is left.</summary>
    public static int Percent(float charge, float full) => charge <= 0f || full <= 0f ? 0 : Math.Clamp((int)Math.Ceiling(charge / full * 100f - 0.001f), 1, 100);
}
