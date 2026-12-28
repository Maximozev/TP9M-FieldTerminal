namespace FieldTerminal.Core;

/// <summary>The rules for a PDA that is an item: where it can be used from, and how its battery runs down.</summary>
public static class PdaItem
{
    /// <summary>The item made by the server part. Never change it: it is in the profiles.</summary>
    public const string Template = "6b2fa3d45e81c07b92f4d001";

    /// <summary>What is left of a charge from 0 to <paramref name="full"/> after the screen was on for a while.</summary>
    public static float Drain(float charge, float full, float seconds, float minutes) =>
        minutes <= 0f || seconds <= 0f ? charge : Math.Clamp(charge - full * seconds / (minutes * 60f), 0f, full);

    /// <summary>Whole percent. It only says 0 when nothing is left.</summary>
    public static int Percent(float charge, float full) => charge <= 0f || full <= 0f ? 0 : Math.Clamp((int)Math.Ceiling(charge / full * 100f), 1, 100);
}
