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

/// <summary>Which batteries there are, how long they last and which one is taken, as Maximozev has it.</summary>
public static class Batteries
{
    public const float LeastMinutes = 0.5f, MostMinutes = 600f, LeastLife = 0.25f, MostLife = 10f;

    public static readonly IReadOnlyList<BatteryType> All =
    [
        new("5672cb124bdc2d1a0f8b4568", "AA", 20, BatteryShape.Cells),
        new("590a358486f77429692b2790", "Rechargeable", 45, BatteryShape.Pack),
        new("5e2aedd986f7746d404f3aa4", "GreenBat", 180, BatteryShape.Green),
    ];

    /// <summary>The rechargeable AA of the mod Batteries Recharged: the same size, so for the PDA it is an AA in everything.</summary>
    public const string NiMhCells = "5095364572822821c3033f4c";

    /// <summary>The sealed packs of Batteries Recharged. They are made as bags with batteries in them, but have to be opened first.</summary>
    private static readonly HashSet<string> Sealed =
    [
        "2c3cd8c960d209a50920263e", "70108fc11f472643535369c5", "f7c157e8ccd97a39689c14ea", "d05785399a0c162b5e82eb5d",
        "0acf96521acdcd77ffdfc773", "65552ba1469d188fbee6bb19", "ce6a4e1208f5ca7bd241ecae", "ce43d814c852670fefc8583a",
    ];

    public static BatteryType? Of(string? template) => template == NiMhCells ? All[0] : All.FirstOrDefault(b => b.Template == template);

    /// <summary>Nothing is taken out of this one.</summary>
    public static bool IsSealed(string? template) => template != null && Sealed.Contains(template);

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

/// <summary>How the battery on the screen changes while it is used up.</summary>
public enum PdaBatteryColours { Theme, GreenToRed, Plain }

/// <summary>What the battery on the screen looks like.</summary>
public static class BatteryLook
{
    private const int Amber = 0xE6A93A, Green = 0x5FC060, Orange = 0xE07E34;

    /// <summary>Of what is left in it, as it is to be seen.</summary>
    public static int Colour(int percent, PdaBatteryColours colours, in PageColours page) => colours switch
    {
        PdaBatteryColours.Plain => percent <= LowBattery.Low ? page.Rust : page.Text,
        PdaBatteryColours.GreenToRed => Between(percent, (10, page.Rust), (25, Orange), (45, Amber), (75, Green)),
        _ => Between(percent, (10, page.Rust), (26, Amber), (36, Amber), (44, page.Accent)),
    };

    /// <summary>On a bar of the accent's colour: as the text there, and a warning colour only where it stands out from the bar.</summary>
    public static int OnTitle(int percent, PdaBatteryColours colours, in PageColours page)
    {
        int colour = colours == PdaBatteryColours.Plain && percent > LowBattery.Low ? page.Ink : Colour(percent, colours, page with { Accent = page.Ink }), bar = page.Accent;
        // A dark red on a dark blue: a little of the text's colour makes it readable.
        int clearer = PageColours.Mix(colour, page.Ink, 0.4f);
        return StandsOut(colour, bar) ? colour : StandsOut(clearer, bar) ? clearer : page.Ink;
    }

    private static bool StandsOut(int colour, int bar) =>
        Math.Abs((colour >> 16 & 255) - (bar >> 16 & 255)) + Math.Abs((colour >> 8 & 255) - (bar >> 8 & 255)) + Math.Abs((colour & 255) - (bar & 255)) >= 200
        && Math.Abs(PageColours.Shine(colour) - PageColours.Shine(bar)) >= 0.12f;

    /// <summary>With a number on it the battery is solid: the colour of what is left, a grey for what is used up, and the number.</summary>
    public static (int Left, int Used, int Number) Solid(int percent, PdaBatteryColours colours, in PageColours page)
    {
        bool light = PageColours.Shine(page.Ink) > PageColours.Shine(page.Text);
        (int dark, int pale) = light ? (page.Text, page.Ink) : (page.Ink, page.Text);
        int left = colours == PdaBatteryColours.Plain && percent > LowBattery.Low ? pale : Colour(percent, colours, page);
        // Dark on something bright. Light on a dark grey once there is little left, or when the theme's own colour is dark.
        float shine = PageColours.Shine(left);
        return percent <= LowBattery.Low || PageColours.Shine(pale) - shine > shine - PageColours.Shine(dark) ? (left, PageColours.Mix(dark, pale, 0.36f), pale) : (left, PageColours.Mix(dark, pale, 0.66f), dark);
    }

    /// <summary>How much of it is filled, 0 to 1. The last bit stays wide enough to be seen.</summary>
    public static float Filled(int percent) => percent <= 0 ? 0f : Math.Max(0.08f, Math.Min(100, percent) / 100f);

    private static int Between(int percent, params (int At, int Colour)[] steps)
    {
        if (percent <= steps[0].At) return steps[0].Colour;
        for (int i = 1; i < steps.Length; i++)
        {
            if (percent > steps[i].At) continue;
            float part = (percent - steps[i - 1].At) / (float)(steps[i].At - steps[i - 1].At);
            return PageColours.Mix(steps[i - 1].Colour, steps[i].Colour, part);
        }
        return steps[^1].Colour;
    }
}
