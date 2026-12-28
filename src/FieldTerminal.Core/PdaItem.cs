using System;

namespace FieldTerminal.Core;

/// <summary>The rules for a PDA that is an item: where it can be used from, and how its battery runs down.</summary>
public static class PdaItem
{
    /// <summary>The item made by the server part. Never change it: it is in the profiles.</summary>
    public const string Template = "6b2fa3d45e81c07b92f4d001";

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
    public static int Percent(float charge, float full) => charge <= 0f || full <= 0f ? 0 : Math.Clamp((int)Math.Ceiling(charge / full * 100f), 1, 100);
}
