namespace FieldTerminal.Core;

/// <summary>The colour of what is chosen. New ones go to the end: the settings file has the names.</summary>
public enum PdaAccent { Teal, Amber, Green, Ice, Red, Bone, Orange, Yellow, Violet, Steel, Gold, Rose, Aqua, Lime }
public enum PdaTone { Charcoal, Olive, Slate, Black, Navy, Umber, Pine }
public enum PdaCase { Grey, Olive, Tan, Black, Pine, Navy, Oxide, Orange, White, Gunmetal, Gold, Silver, RoseGold, Copper, BlackChrome, Cobalt, Crimson, Jade, Violet, OilSlick }
/// <summary>How the whole screen is built: where everything is, its shapes and its letters. Changing it restarts the PDA.</summary>
public enum PdaInterface { Zone, Handheld, Field }
/// <summary>The themes of the PDA-7M2. It has a system of its own: none of these are on the first PDA, and none of the first one's here. New ones go to the end.</summary>
public enum PdaSystem { Command, Slate, Console }
/// <summary>The colours of the PDA-7M2, also only there. Original: those its theme was made with. Own: the accent and the background that the player picked for it. New ones go to the end.</summary>
public enum PdaShade { Original, Own, Ember, Cobalt, Rosewood, Graphite, Brass, Ultraviolet }
/// <summary>Those of both devices: first the ones of the first PDA, then the ones of the PDA-7M2, each in its own order.</summary>
public enum PdaStyle { Zone, Handheld, Field, Command, Slate, Console }
/// <summary>All colours in one go. Own: the accent and the background that the player picked. Original: those the interface was made with.</summary>
public enum PdaTheme { Own, Zone, Phosphor, AmberTube, Hazard, Arctic, NightRed, Desert, Paper, Original, BlackGold, Platinum, Neon }

/// <summary>The colours of a page, as 0xRRGGBB, the way they should be seen.</summary>
/// <param name="Ink">The ground of the page.</param>
/// <param name="Case">The frame around it.</param>
/// <param name="Light">Dark text on a light page.</param>
public readonly record struct PageColours(int Ink, int Case, int Panel, int Raised, int Line, int Edge, int Accent, int Text, int Soft, int Ash, int Green, int Rust, bool Light = false)
{
    public int Picked => Mix(Raised, Accent, 0.24f);
    public int Bright => Mix(Accent, Light ? 0x000000 : 0xFFFFFF, 0.3f);

    /// <summary>All of them, each once: when the colours change, every part of the page is found again by its old one.</summary>
    public int[] All => [Ink, Case, Panel, Raised, Picked, Line, Edge, Bright, Text, Soft, Ash, Accent, Green, Rust];

    /// <summary>How bright a colour is, 0 to 1.</summary>
    public static float Shine(int c) => ((c >> 16 & 255) * 0.30f + (c >> 8 & 255) * 0.59f + (c & 255) * 0.11f) / 255f;

    public static int Mix(int a, int b, float part)
    {
        int Byte(int shift) => (int)System.MathF.Round((a >> shift & 255) + ((b >> shift & 255) - (a >> shift & 255)) * part) << shift;
        return Byte(16) | Byte(8) | Byte(0);
    }
}

public static class Themes
{
    /// <summary>What the screen of this device looks like, from what is chosen for each of the two.</summary>
    public static PdaStyle Style(PdaUnit unit, PdaInterface first, PdaSystem second) => unit == PdaUnit.RuggedTablet ? PdaStyle.Command + (int)second : PdaStyle.Zone + (int)first;
    public static bool IsV2(PdaStyle style) => style >= PdaStyle.Command;

    /// <summary>The page of the PDA-7M2. The frame of Slate always looks the same as its page, whatever the colours.</summary>
    public static PageColours Page(PdaSystem look, PdaShade shade, PdaAccent accent, PdaTone tone)
    {
        if (shade == PdaShade.Original) return Page(PdaStyle.Command + (int)look, PdaTheme.Original, accent, tone);
        PageColours page = shade switch
        {
            PdaShade.Ember => new(0x120D0B, 0x0B0807, 0x1D1512, 0x291E19, 0x463329, 0x7A5947, 0xFF8A4C, 0xF0E3DB, 0xC0AA9D, 0x97826F, 0x9DB86A, 0xE5483A),
            PdaShade.Cobalt => new(0x0A101C, 0x060A13, 0x121B2D, 0x1A263E, 0x2D4168, 0x4C6BA3, 0x6BA8FF, 0xE1E9F7, 0xA9B8D3, 0x7F90AF, 0x72BF93, 0xEB6A58),
            PdaShade.Rosewood => new(0x160C10, 0x0E070A, 0x23141A, 0x311C24, 0x54303D, 0x8C5265, 0xF590AC, 0xF4E1E7, 0xC9A6B1, 0x9F7D88, 0xA3B56C, 0xF0623C),
            PdaShade.Graphite => new(0x101112, 0x09090A, 0x1A1B1D, 0x252729, 0x414447, 0x74787C, 0xEDEFF0, 0xE2E4E5, 0xB3B6B8, 0x8B8E91, 0x93B883, 0xDB6451),
            PdaShade.Brass => new(0x0F100E, 0x090908, 0x1A1A16, 0x26261F, 0x454334, 0x7D7757, 0xE3B55A, 0xEAE6D8, 0xB9B4A0, 0x918C78, 0x9CB565, 0xD65F3C),
            PdaShade.Ultraviolet => new(0x0E0A17, 0x08050F, 0x191227, 0x241A39, 0x42305F, 0x7053A0, 0xBE8CFF, 0xEAE2F7, 0xBAABD3, 0x9080AC, 0x6FC4A0, 0xFF6F61),
            _ => Own(accent, tone),
        };
        return look == PdaSystem.Slate ? page with { Case = page.Ink ^ 1 } : page;
    }

    /// <summary>Those of the PDA-7M2 as they were made, one set of colours each.</summary>
    public static PageColours Page(PdaStyle style, PdaTheme theme, PdaAccent accent, PdaTone tone) => style switch
    {
        // Olive cloth and a printed map sheet.
        PdaStyle.Command => new(0x12140E, 0x1B1E15, 0x20241A, 0x2B3022, 0x474D38, 0x7D8466, 0xDCCB7A, 0xE8E6D3, 0xB9B9A1, 0x93947C, 0x9BBE62, 0xD9583A),
        // The frame looks the same as the page: everything lies on one pane of dark glass.
        PdaStyle.Slate => new(0x10131A, 0x10131B, 0x1A1F2B, 0x232938, 0x38415A, 0x5E6A8C, 0x8F9BFF, 0xECEFF7, 0xB4BCCF, 0x8690A8, 0x62C28E, 0xF0705E),
        PdaStyle.Console => new(0x030506, 0x050809, 0x0B1114, 0x131C20, 0x24343A, 0x46636C, 0x4CCBE0, 0xD6E6E8, 0x9DB4B8, 0x748B90, 0x6FCB7A, 0xEE6A4A),
        _ => Page((PdaInterface)style, theme, accent, tone),
    };

    public static PageColours Page(PdaInterface look, PdaTheme theme, PdaAccent accent, PdaTone tone) => theme != PdaTheme.Original ? Page(theme, accent, tone) : look switch
    {
        // Grey plastic, a pale page and a dark blue title, as such things looked when they were new.
        PdaInterface.Handheld => new(0xB9BAB0, 0x8D8F86, 0xA0A298, 0xACAEA4, 0x5F615A, 0xD6D7CD, 0x1B3A72, 0x121410, 0x2A2C27, 0x3F413B, 0x2A5518, 0x8A2010, true),
        PdaInterface.Field => new(0x0F1418, 0x1A2126, 0x182026, 0x232D35, 0x394852, 0x627886, 0xE8963A, 0xE4E8E7, 0xB4BEC2, 0x8B989F, 0x6DB56A, 0xE2563F),
        _ => Own(PdaAccent.Teal, PdaTone.Charcoal),
    };

    public static PageColours Page(PdaTheme theme, PdaAccent accent, PdaTone tone) => theme switch
    {
        PdaTheme.Zone => new(0x14130D, 0x0D0C08, 0x1F1D14, 0x2A271B, 0x454030, 0x716848, 0xD9A441, 0xDAD0B4, 0xAEA58B, 0x8B846E, 0x8FA653, 0xC4552F),
        PdaTheme.Phosphor => new(0x07110A, 0x040A06, 0x0D1C11, 0x14291A, 0x24472D, 0x3C724A, 0x62D27A, 0xA5E3AE, 0x7DB989, 0x5C9268, 0x8BE35F, 0xD8B24A),
        PdaTheme.AmberTube => new(0x140C04, 0x0C0702, 0x211407, 0x301E0C, 0x523616, 0x865A26, 0xFFA733, 0xF2C078, 0xC4975A, 0x9A7542, 0xD9C04A, 0xE0592B),
        PdaTheme.Hazard => new(0x0E0E0D, 0x070707, 0x191918, 0x232321, 0x3D3D38, 0x69685C, 0xF2CB2E, 0xE2E0D4, 0xB1AFA2, 0x89877B, 0x9DB84C, 0xDB4C32),
        PdaTheme.Arctic => new(0x0D151C, 0x080E13, 0x15222D, 0x1E303E, 0x35505F, 0x5D8093, 0x8FD0EA, 0xDCE8EE, 0xAABDC7, 0x829AA6, 0x7FBF9B, 0xD9705E),
        // Red light keeps the eyes used to the dark.
        PdaTheme.NightRed => new(0x120505, 0x0B0303, 0x1E0909, 0x2B0E0E, 0x4A1A19, 0x792E2B, 0xE0483C, 0xDE8B80, 0xB0655D, 0x8C4C46, 0xC98A3E, 0xF07A2A),
        PdaTheme.Desert => new(0x1B1712, 0x12100C, 0x28221A, 0x352D22, 0x544836, 0x85745A, 0xD6B37A, 0xE2D6C0, 0xB5A78E, 0x93866F, 0x9BA765, 0xC6603C),
        // Made for the cases of gold, of silver, and of coloured metal.
        PdaTheme.BlackGold => new(0x0C0A07, 0x060504, 0x171309, 0x231D0F, 0x4A3C1C, 0x8A7236, 0xEBC668, 0xF0E4C4, 0xBFAF86, 0x978962, 0xA3B35A, 0xD0583A),
        PdaTheme.Platinum => new(0x101214, 0x08090A, 0x1A1D20, 0x262A2E, 0x454B51, 0x7C858D, 0xDCE4EA, 0xEEF1F3, 0xB6BDC3, 0x8F979E, 0x8CC29A, 0xDA6A5A),
        PdaTheme.Neon => new(0x0B0914, 0x05040B, 0x151027, 0x20183A, 0x3D2C66, 0x6E4FAE, 0xF062C8, 0xE6DDF7, 0xB3A4D2, 0x8D7FAE, 0x4FE0C0, 0xFF7A5A),
        PdaTheme.Paper => new(0xA5A393, 0x7F7D70, 0x9B998A, 0xB5B3A3, 0x827F71, 0x5A594E, 0x134B52, 0x1C1D1A, 0x33342F, 0x45463F, 0x37591F, 0x86270F, true),
        _ => Own(accent, tone),
    };

    private static PageColours Own(PdaAccent accent, PdaTone tone)
    {
        int chosen = accent switch
        {
            PdaAccent.Amber => 0xD7A24C, PdaAccent.Green => 0x8FB562, PdaAccent.Ice => 0x7DAFD4, PdaAccent.Red => 0xD0695A, PdaAccent.Bone => 0xC9BD98,
            PdaAccent.Orange => 0xDB8142, PdaAccent.Yellow => 0xD8C64F, PdaAccent.Violet => 0xA58BCB, PdaAccent.Steel => 0xA3B1B9,
            PdaAccent.Gold => 0xE8C25A, PdaAccent.Rose => 0xE58FA6, PdaAccent.Aqua => 0x4FD0E0, PdaAccent.Lime => 0xB4DC4A, _ => 0x5DB3A8,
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
        return new PageColours(ink, frame, panel, raised, line, edge, chosen, 0xD3D3CB, 0xA8A9A3, 0x868983, 0x7FA35C, 0xC0523C);
    }

    /// <summary>What the picture of the case is multiplied with. It is a mid grey, so more than 1 is lighter.</summary>
    public static (float Red, float Green, float Blue) Paint(PdaCase paint) => paint switch
    {
        PdaCase.Olive => (0.80f, 0.86f, 0.58f), PdaCase.Tan => (1.20f, 1.00f, 0.72f), PdaCase.Black => (0.45f, 0.45f, 0.46f),
        PdaCase.Pine => (0.46f, 0.68f, 0.52f), PdaCase.Navy => (0.48f, 0.60f, 0.88f), PdaCase.Oxide => (1.02f, 0.48f, 0.40f),
        PdaCase.Orange => (1.65f, 0.80f, 0.30f), PdaCase.White => (1.75f, 1.75f, 1.68f), PdaCase.Gunmetal => (0.68f, 0.73f, 0.80f),
        // Until its metal is made, and where the game's shader is missing.
        _ => Finish.Of(paint) is { } metal ? (metal.Tint.X * 1.7f, metal.Tint.Y * 1.7f, metal.Tint.Z * (metal.Rainbow ? 2f : 1.7f)) : (1f, 1f, 1f),
    };

    /// <summary>As it is written: a space before each capital letter.</summary>
    public static string Words(string name) => string.Concat(name.Select((c, i) => i > 0 && char.IsUpper(c) ? " " + char.ToLowerInvariant(c) : c.ToString()));

    public static string Name(PdaTheme theme) => theme switch { PdaTheme.Own => "Own colours", PdaTheme.AmberTube => "Amber tube", PdaTheme.NightRed => "Night red", PdaTheme.BlackGold => "Black and gold", _ => theme.ToString() };
    public static string Name(PdaShade shade) => shade == PdaShade.Own ? "Own colours" : shade.ToString();
}
