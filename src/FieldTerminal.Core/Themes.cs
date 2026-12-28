using System;

namespace FieldTerminal.Core;

// The themes, accents, backgrounds and paints are JoelHauser's (white is a little bluer, for our olive case), from https://github.com/JoelHauser/TP9M-FieldTerminal.

/// <summary>All colours of the screen in one go. Standard: how this PDA has always looked. Own: the accent and the background that the player picked.</summary>
public enum PdaTheme { Standard, Zone, Phosphor, AmberTube, Hazard, Arctic, NightRed, Desert, Paper, Terminal, Handheld, Field, Own }
public enum PdaAccent { Teal, Amber, Green, Ice, Red, Bone, Orange, Yellow, Violet, Steel }
public enum PdaTone { Charcoal, Olive, Slate, Black, Navy, Umber, Pine }
public enum PdaCase { Standard, Olive, Tan, Black, Pine, Navy, Oxide, Orange, White, Gunmetal }

/// <summary>The colours of the screen, as 0xRRGGBB, the way they should be seen.</summary>
/// <param name="Ink">The ground of the page.</param>
/// <param name="Bone">What is picked. Ink is written on it.</param>
/// <param name="Brass">Headings and marks.</param>
public readonly record struct PageColours(int Ink, int Panel, int Raised, int Line, int Edge, int Bone, int Text, int Soft, int Ash, int Brass, int Green, int Rust)
{
    /// <summary>Always in this order.</summary>
    public int[] All => [Ink, Panel, Raised, Line, Edge, Bone, Text, Soft, Ash, Brass, Green, Rust];

    // For the map, see MapInk.
    public bool Light => MapInk.Light(Ink) > 0.4f;
    public int Case => Mix(Ink, 0, 0.4f);
    public int Accent => Brass;
    public int Bright => Light ? Brass : Mix(Brass, 0xFFFFFF, 0.25f);

    public static int Mix(int a, int b, float part) => Themes.Mix(a, b, part);
}

public static class Themes
{
    /// <summary>One of JoelHauser's sets, in the order he has them.</summary>
    private readonly record struct Set(int Ink, int Case, int Panel, int Raised, int Line, int Edge, int Accent, int Text, int Soft, int Ash, int Green, int Rust, bool Light = false)
    {
        // His pages light up only the name of what is picked. Here the whole line is filled, in a calmer accent.
        public PageColours Page => new(Ink, Panel, Raised, Line, Edge, Mix(Accent, Text, 0.35f), Text, Soft, Ash, Accent, Green, Rust);
    }

    public static PageColours Page(PdaTheme theme, PdaAccent accent, PdaTone tone) => theme switch
    {
        PdaTheme.Standard => new(0x0F1110, 0x181B19, 0x232724, 0x3B403B, 0x5A6059, 0xCBC7B5, 0xD6D3C5, 0xA9AB9F, 0x8D9187, 0xC6A662, 0x8AA65F, 0xC05A3F),
        PdaTheme.Own => Own(accent, tone).Page,
        _ => Ready(theme).Page,
    };

    private static Set Ready(PdaTheme theme) => theme switch
    {
        PdaTheme.Zone => new(0x14130D, 0x0D0C08, 0x1F1D14, 0x2A271B, 0x454030, 0x716848, 0xD9A441, 0xDAD0B4, 0xAEA58B, 0x8B846E, 0x8FA653, 0xC4552F),
        PdaTheme.Phosphor => new(0x07110A, 0x040A06, 0x0D1C11, 0x14291A, 0x24472D, 0x3C724A, 0x62D27A, 0xA5E3AE, 0x7DB989, 0x5C9268, 0x8BE35F, 0xD8B24A),
        PdaTheme.AmberTube => new(0x140C04, 0x0C0702, 0x211407, 0x301E0C, 0x523616, 0x865A26, 0xFFA733, 0xF2C078, 0xC4975A, 0x9A7542, 0xD9C04A, 0xE0592B),
        PdaTheme.Hazard => new(0x0E0E0D, 0x070707, 0x191918, 0x232321, 0x3D3D38, 0x69685C, 0xF2CB2E, 0xE2E0D4, 0xB1AFA2, 0x89877B, 0x9DB84C, 0xDB4C32),
        PdaTheme.Arctic => new(0x0D151C, 0x080E13, 0x15222D, 0x1E303E, 0x35505F, 0x5D8093, 0x8FD0EA, 0xDCE8EE, 0xAABDC7, 0x829AA6, 0x7FBF9B, 0xD9705E),
        PdaTheme.NightRed => new(0x120505, 0x0B0303, 0x1E0909, 0x2B0E0E, 0x4A1A19, 0x792E2B, 0xE0483C, 0xDE8B80, 0xB0655D, 0x8C4C46, 0xC98A3E, 0xF07A2A),
        PdaTheme.Desert => new(0x1B1712, 0x12100C, 0x28221A, 0x352D22, 0x544836, 0x85745A, 0xD6B37A, 0xE2D6C0, 0xB5A78E, 0x93866F, 0x9BA765, 0xC6603C),
        PdaTheme.Paper => new(0xA5A393, 0x7F7D70, 0x9B998A, 0xB5B3A3, 0x827F71, 0x5A594E, 0x134B52, 0x1C1D1A, 0x33342F, 0x45463F, 0x37591F, 0x86270F, true),
        PdaTheme.Terminal => new(0x040804, 0x020402, 0x0A140A, 0x0F1E10, 0x1F5A2A, 0x2F8A40, 0x4BE86A, 0x9BF5A8, 0x6CC97C, 0x4C9A5A, 0xB6F03C, 0xF0A83C),
        PdaTheme.Handheld => new(0xB9BAB0, 0x8D8F86, 0xA0A298, 0xACAEA4, 0x5F615A, 0xD6D7CD, 0x1B3A72, 0x121410, 0x2A2C27, 0x3F413B, 0x2A5518, 0x8A2010, true),
        PdaTheme.Field => new(0x0F1418, 0x1A2126, 0x182026, 0x232D35, 0x394852, 0x627886, 0xE8963A, 0xE4E8E7, 0xB4BEC2, 0x8B989F, 0x6DB56A, 0xE2563F),
        _ => throw new ArgumentOutOfRangeException(nameof(theme)),
    };

    private static Set Own(PdaAccent accent, PdaTone tone)
    {
        int chosen = accent switch
        {
            PdaAccent.Amber => 0xD7A24C, PdaAccent.Green => 0x8FB562, PdaAccent.Ice => 0x7DAFD4, PdaAccent.Red => 0xD0695A, PdaAccent.Bone => 0xC9BD98,
            PdaAccent.Orange => 0xDB8142, PdaAccent.Yellow => 0xD8C64F, PdaAccent.Violet => 0xA58BCB, PdaAccent.Steel => 0xA3B1B9, _ => 0x5DB3A8,
        };
        (int ink, int frame, int panel, int raised, int line, int edge) = tone switch
        {
            PdaTone.Olive => (0x13150F, 0x0C0E0A, 0x1D2017, 0x25291E, 0x3E4233, 0x656A54),
            PdaTone.Slate => (0x10141A, 0x0A0D12, 0x1A2029, 0x222A35, 0x37414F, 0x5C6A7C),
            PdaTone.Black => (0x070808, 0x030404, 0x101212, 0x181B1B, 0x2D3131, 0x505656),
            PdaTone.Navy => (0x0C1020, 0x070A15, 0x151B31, 0x1D2541, 0x313C5E, 0x55638F),
            PdaTone.Umber => (0x18120E, 0x100C09, 0x241B15, 0x30251D, 0x4C3C30, 0x7A624F),
            PdaTone.Pine => (0x0B1512, 0x070E0C, 0x13211C, 0x1A2D27, 0x2D4840, 0x4E7468),
            _ => (0x121415, 0x0B0C0D, 0x1C1F20, 0x25292A, 0x3A3F41, 0x5E6567),
        };
        return new Set(ink, frame, panel, raised, line, edge, chosen, 0xD3D3CB, 0xA8A9A3, 0x868983, 0x7FA35C, 0xC0523C);
    }

    /// <summary>What the picture of the case is multiplied with.</summary>
    public static (float Red, float Green, float Blue) Paint(PdaCase paint) => paint switch
    {
        PdaCase.Olive => (0.80f, 0.86f, 0.58f), PdaCase.Tan => (1.20f, 1.00f, 0.72f), PdaCase.Black => (0.45f, 0.45f, 0.46f),
        PdaCase.Pine => (0.46f, 0.68f, 0.52f), PdaCase.Navy => (0.48f, 0.60f, 0.88f), PdaCase.Oxide => (1.02f, 0.48f, 0.40f),
        PdaCase.Orange => (1.65f, 0.80f, 0.30f), PdaCase.White => (1.72f, 1.70f, 1.90f), PdaCase.Gunmetal => (0.68f, 0.73f, 0.80f), _ => (1f, 1f, 1f),
    };

    public static string Name(PdaTheme theme) => theme switch { PdaTheme.Own => "Own colors", PdaTheme.AmberTube => "Amber tube", PdaTheme.NightRed => "Night red", _ => theme.ToString() };

    internal static int Mix(int a, int b, float part)
    {
        int Byte(int shift) => (int)MathF.Round((a >> shift & 255) + ((b >> shift & 255) - (a >> shift & 255)) * part) << shift;
        return Byte(16) | Byte(8) | Byte(0);
    }
}
