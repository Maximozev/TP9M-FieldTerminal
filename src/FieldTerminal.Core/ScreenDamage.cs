using System.IO.Compression;

namespace FieldTerminal.Core;

/// <summary>Which damage a screen gets: one of the drawn sets, turned over or not. Always the same for the same PDA.</summary>
public readonly record struct DamageLook(int Set, bool Mirrored, bool Upended)
{
    public const int Sets = 4;

    public static DamageLook Of(string id)
    {
        uint hash = 2166136261; // the one of .NET is another one in every run of the game
        foreach (char c in id) hash = (hash ^ c) * 16777619;
        hash ^= hash >> 15;
        return new DamageLook((int)(hash % Sets), (hash >> 8 & 1) != 0, (hash >> 9 & 1) != 0);
    }
}

/// <summary>
/// Cracks, scratches, dead pixels and dead lines of a worn screen, as pictures for the graphics card: RGBA bytes, the lowest row first.
/// The sets are drawn by tools/damage/make_screen_damage.py. Each mark in them has the wear at which it appears.
/// </summary>
public sealed class ScreenDamage
{
    public const int Wide = 1480, High = 976, GlassWide = 1024, GlassHigh = 676;
    private const int PageWide = 740, PageHigh = 488;
    /// <summary>In this many steps it gets worse, so that the pictures are not made again all the time.</summary>
    public const int Steps = 90;

    // The same list is in the tool. The last number is how much of the page they cover.
    private static readonly byte[][] Colours =
    [
        [0, 0, 0, 255], [255, 40, 40, 255], [40, 255, 70, 255], [60, 90, 255, 255], [255, 60, 255, 255], [60, 255, 255, 255], [255, 255, 255, 255], [5, 3, 9, 255],
        [4, 4, 6, 165], [225, 62, 58, 190], [74, 205, 96, 175], [72, 98, 225, 190], [205, 74, 200, 180], [80, 205, 210, 175],
    ];
    private const int Ink = 7;
    private static readonly byte[] InkRim = [46, 20, 74];

    private readonly byte[] _cracks, _crackBorn, _leanRight, _leanDown, _loose, _scratches, _scratchBorn, _page, _pageBorn;

    /// <param name="packed">One of the files.</param>
    public ScreenDamage(Stream packed)
    {
        using var unpacked = new DeflateStream(packed, CompressionMode.Decompress);
        byte[] Next(int wide, int high)
        {
            var part = new byte[wide * high];
            unpacked.ReadExactly(part);
            for (int y = 0; y < high; y++)
            for (int x = 1, at = y * wide + 1; x < wide; x++, at++) part[at] += part[at - 1]; // only the change along the row is in the file
            return part;
        }
        (_cracks, _crackBorn) = (Next(Wide, High), Next(Wide, High));
        (_leanRight, _leanDown, _loose) = (Next(GlassWide, GlassHigh), Next(GlassWide, GlassHigh), Next(GlassWide, GlassHigh));
        (_scratches, _scratchBorn) = (Next(GlassWide, GlassHigh), Next(GlassWide, GlassHigh));
        (_page, _pageBorn) = (Next(PageWide, PageHigh), Next(PageWide, PageHigh));
    }

    /// <summary>0 for a screen without a mark.</summary>
    public static int StepOf(float wear) => wear > 0f ? (int)Math.Min(Steps, Math.Floor(wear * Steps + 0.001f)) : 0;

    /// <summary>How much of a mark is there, 0 to 1. The newest ones are still faint.</summary>
    private static float Grown(byte born, float wear) => Math.Clamp((wear - born) / 5f, 0f, 1f);

    /// <summary>What lies over the page: dead pixels cover it, cracks catch its light and have a dark side.</summary>
    public byte[] Page(int step, DamageLook look)
    {
        float wear = 250f * step / Steps;
        var made = new byte[Wide * High * 4];
        Parallel.For(0, High, row =>
        {
            int y = look.Upended ? row : High - 1 - row;
            for (int column = 0, to = row * Wide * 4; column < Wide; column++, to += 4)
            {
                int x = look.Mirrored ? Wide - 1 - column : column, at = y * Wide + x, dot = y / 2 * PageWide + x / 2;
                float light = _cracks[at] > 0 ? _cracks[at] / 255f * Grown(_crackBorn[at], wear) * 0.85f : 0f, dark = 0f;
                // Seen through the glass a crack stands beside itself.
                if (x > 1 && y > 1) { int beside = at - 2 * Wide - 2; if (_cracks[beside] > 0) dark = _cracks[beside] / 255f * Grown(_crackBorn[beside], wear) * 0.5f; }
                // Pieces that lean towards the light are a little brighter than those beside them, the others darker.
                int piece = y * GlassHigh / High * GlassWide + x * GlassWide / Wide;
                if (_loose[piece] <= wear)
                {
                    float right = (_leanRight[piece] - 128) * (look.Mirrored ? -1f : 1f), up = (128 - _leanDown[piece]) * (look.Upended ? -1f : 1f);
                    float shade = Math.Clamp((up * 0.8f - right * 0.6f) / 500f * 1.2f, -0.24f, 0.15f) * Grown(_loose[piece], wear);
                    if (shade > 0f) light = Math.Max(light, shade); else dark = Math.Max(dark, -shade);
                }
                bool dead = _pageBorn[dot] < wear;
                if (!dead && light <= 0f && dark <= 0f) continue;
                byte[] colour = Colours[_page[dot]];
                float under = dead ? colour[3] / 255f : 0f, deep = 1f;
                if (dead && _page[dot] == Ink)
                {
                    // The ink seeps in: at its rim there is little of it, and that is violet.
                    deep = Math.Min(1f, (wear - _pageBorn[dot]) / 22f);
                    under = 1f - (1f - deep) * (1f - deep);
                }
                float both = dark + under * (1f - dark), all = light + both * (1f - light);
                for (int i = 0; i < 3; i++)
                {
                    float below = (deep < 1f ? InkRim[i] + (colour[i] - InkRim[i]) * deep : colour[i]) * under * (1f - dark);
                    made[to + i] = (byte)Math.Min(255f, ((i == 2 ? 226f : 216f) * light + below * (1f - light)) / all + 0.5f);
                }
                made[to + 3] = (byte)(all * 255f + 0.5f);
            }
        });
        return made;
    }

    /// <summary>The dust on the glass with the cracks and scratches in it, for the light that falls on it. With all its smaller copies, one after the other.</summary>
    /// <param name="dust">The clean glass: how bright and how well it mirrors, two bytes for each place, the lowest row first.</param>
    public byte[] Glass(int step, DamageLook look, byte[] dust)
    {
        float wear = 250f * step / Steps;
        var made = new byte[Bytes(GlassWide, GlassHigh)];
        Parallel.For(0, GlassHigh, row =>
        {
            int y = look.Upended ? row : GlassHigh - 1 - row, crackY = y * High / GlassHigh;
            for (int column = 0, from = row * GlassWide * 2, to = row * GlassWide * 4; column < GlassWide; column++, from += 2, to += 4)
            {
                int x = look.Mirrored ? GlassWide - 1 - column : column, fine = y * GlassWide + x, at = crackY * Wide + x * Wide / GlassWide;
                float mark = 0f;
                // A pixel here covers one and a half there: without the one beside it thin cracks would be dotted.
                for (int beside = 0; beside < 3; beside++)
                {
                    int i = Math.Min(at + (beside == 0 ? 0 : beside == 1 ? 1 : Wide), _cracks.Length - 1);
                    if (_cracks[i] > 0) mark = Math.Max(mark, _cracks[i] / 255f * Grown(_crackBorn[i], wear));
                }
                if (_scratches[fine] > 0) mark = Math.Max(mark, 0.55f * _scratches[fine] / 255f * Grown(_scratchBorn[fine], wear));
                byte bright = (byte)(dust[from] + (255 - dust[from]) * mark);
                made[to] = made[to + 1] = made[to + 2] = bright;
                made[to + 3] = (byte)(dust[from + 1] + (255 - dust[from + 1]) * mark);
            }
        });
        Shrink(made, GlassWide, GlassHigh);
        return made;
    }

    /// <summary>Which way the glass faces, for the light that it mirrors: every piece leans its own way, and at a crack it falls off. With all its smaller copies.
    /// To the right is in alpha and up in green, as the game's shaders want it.</summary>
    public byte[] Relief(int step, DamageLook look)
    {
        float wear = 250f * step / Steps;
        var made = new byte[Bytes(GlassWide, GlassHigh)];
        float Crack(int x, int y)
        {
            int at = Math.Clamp(y, 0, GlassHigh - 1) * High / GlassHigh * Wide + Math.Clamp(x, 0, GlassWide - 1) * Wide / GlassWide;
            return _cracks[at] > 0 ? _cracks[at] / 255f * Grown(_crackBorn[at], wear) : 0f;
        }
        Parallel.For(0, GlassHigh, row =>
        {
            int y = look.Upended ? row : GlassHigh - 1 - row;
            for (int column = 0, to = row * GlassWide * 4; column < GlassWide; column++, to += 4)
            {
                int x = look.Mirrored ? GlassWide - 1 - column : column, at = y * GlassWide + x;
                float loose = _loose[at] <= wear ? Grown(_loose[at], wear) / 500f : 0f;
                float right = (_leanRight[at] - 128) * loose + (Crack(x + 1, y) - Crack(x - 1, y)) * 0.35f, up = (128 - _leanDown[at]) * loose + (Crack(x, y - 1) - Crack(x, y + 1)) * 0.35f;
                if (look.Mirrored) right = -right;
                if (look.Upended) up = -up;
                (made[to], made[to + 2]) = (255, 255);
                made[to + 1] = (byte)Math.Clamp(127.5f + 127.5f * up + 0.5f, 0f, 255f);
                made[to + 3] = (byte)Math.Clamp(127.5f + 127.5f * right + 0.5f, 0f, 255f);
            }
        });
        Shrink(made, GlassWide, GlassHigh);
        return made;
    }

    /// <summary>How long a picture with all its smaller copies is, down to a single pixel.</summary>
    public static int Bytes(int wide, int high)
    {
        int all = wide * high * 4;
        while (wide > 1 || high > 1) { (wide, high) = (Math.Max(1, wide / 2), Math.Max(1, high / 2)); all += wide * high * 4; }
        return all;
    }

    private static void Shrink(byte[] made, int wide, int high)
    {
        int from = 0;
        while (wide > 1 || high > 1)
        {
            int to = from + wide * high * 4, w = Math.Max(1, wide / 2), h = Math.Max(1, high / 2);
            for (int y = 0, put = to; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int a = from + (Math.Min(high - 1, y * 2) * wide + Math.Min(wide - 1, x * 2)) * 4, right = wide > 1 ? 4 : 0, down = high > 1 ? wide * 4 : 0;
                for (int i = 0; i < 4; i++, put++) made[put] = (byte)((made[a + i] + made[a + right + i] + made[a + down + i] + made[a + right + down + i] + 2) / 4);
            }
            (from, wide, high) = (to, w, h);
        }
    }
}
