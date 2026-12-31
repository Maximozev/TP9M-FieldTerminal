using System;
using System.IO;
using System.Numerics;
using FieldTerminal.Core;

/// <summary>The sticker on the back of the PDAs.</summary>
static class StickerTests
{
    private const int Picture = 5592320, Gloss = 699008; // 2048 points down to 64, and 1024 to 64

    private static void True(bool value, string what) { if (!value) throw new Exception($"not true: {what}"); }

    private static Stream Asset(string name)
    {
        string at = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(at, "assets", "damage"))) at = Path.GetDirectoryName(at.TrimEnd(Path.DirectorySeparatorChar)) ?? throw new DirectoryNotFoundException("assets");
        return File.OpenRead(Path.Combine(at, "assets", "damage", name));
    }

    private static byte[] Blocks(int bytes, int size, Vector4 colour)
    {
        var one = new byte[size]; var texel = new Vector4[16];
        for (int i = 0; i < 16; i++) texel[i] = colour;
        FinishPaint.Write(one, 0, size, texel);
        var all = new byte[bytes];
        for (int i = 0; i < bytes; i++) all[i] = one[i % size];
        return all;
    }

    private static int Changed(byte[] a, byte[] b)
    {
        int n = 0;
        for (int at = 0; at < 2048 * 2048; at += 16) for (int i = 0; i < 16; i++) if (a[at + i] != b[at + i]) { n++; break; }
        return n;
    }

    /// <summary>Nothing else on the plain case is as yellow as the duck.</summary>
    private static int Yellow(byte[] picture)
    {
        var texel = new Vector4[16]; int n = 0;
        for (int block = 0; block < 2048 * 2048; block += 16) { FinishPaint.Read(picture, block, 16, texel); foreach (Vector4 c in texel) if (c.X > 0.3f && c.Y > 0.24f && c.Z < 0.6f * c.Y) n++; }
        return n;
    }

    public static void Run(Action<string, Action> test)
    {
        test("a dark paint goes into the picture, and together with what is left it is as dark as before", () =>
        {
            foreach (PdaCase paint in (PdaCase[])Enum.GetValues(typeof(PdaCase)))
            {
                (float r, float g, float b) = Themes.Paint(paint);
                byte[] picture = Blocks(1600, 16, new(0.5f, 0.6f, 0.7f, 0.3f));
                Vector3 left = CaseSticker.Darken(picture, new Vector3(r, g, b));
                var texel = new Vector4[16]; FinishPaint.Read(picture, 0, 16, texel);
                True(left.X >= 0.85f && left.Y >= 0.85f && left.Z >= 0.85f, $"{paint}: the sticker would be dark");
                True(Math.Abs(texel[0].X * left.X - 0.5f * r) < 0.04f && Math.Abs(texel[0].Y * left.Y - 0.6f * g) < 0.04f && Math.Abs(texel[0].Z * left.Z - 0.7f * b) < 0.05f && Math.Abs(texel[0].W - 0.3f) < 0.01f, $"{paint}: another colour");
            }
        });
        foreach (string name in new[] { "pda", "rugged" })
        {
            string device = name;
            test($"the sticker ({device}) is on a new case, tears on each in another way and never grows back", () =>
            {
                using Stream case_ = Asset($"case_{device}.bin"), print = Asset("sticker.bin");
                var damage = new CaseDamage(case_); var sticker = new CaseSticker(print);
                CaseSticker.Spot spot = CaseSticker.On(device == "pda" ? PdaUnit.FieldPda : PdaUnit.RuggedTablet)!.Value;
                byte[] Stuck(int seed, int step, bool metal = false)
                {
                    byte[] picture = Blocks(Picture, 16, new(0.1f, 0.1f, 0.1f, 0.1f)), relief = Blocks(Picture, 16, new(1f, 0.5f, 1f, 0.5f)), gloss = Blocks(Gloss, 8, new(0.3f, 0.3f, 0.3f, 1f));
                    damage.Stick(sticker, spot, picture, relief, metal, gloss, new(Vector3.One, metal, seed, step));
                    return picture;
                }
                byte[] fresh = Stuck(1, 0);
                int first = Yellow(fresh), last = first, blocks = Changed(Blocks(Picture, 16, new(0.1f, 0.1f, 0.1f, 0.1f)), fresh);
                True(first > 1500, $"only {first} yellow points");
                True(blocks is > 400 and < 3000, $"{blocks} blocks are changed");
                for (int step = 5; step <= CaseDamage.Steps; step += 5) { int now = Yellow(Stuck(1, step)); True(now <= last * 1.03f, $"it grows from {last} to {now} at {step}"); last = now; }
                True(last < first * 0.7f, $"{last} of {first} are left at the end");
                True(Changed(Stuck(1, 15), Stuck(2, 15)) > 100, "two PDAs have the same tears");
                True(Changed(Stuck(1, 15), Stuck(1, 15)) == 0, "the same PDA has other tears");
                Stuck(3, 20, true);
            });
        }
    }
}
