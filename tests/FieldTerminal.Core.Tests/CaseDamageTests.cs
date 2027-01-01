using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using FieldTerminal.Core;

/// <summary>The damage on the case, and the cover of the battery that gets lost.</summary>
static class CaseDamageTests
{
    private const int Picture = 5592320, Gloss = 699008; // 2048 points down to 64, and 1024 to 64

    private static void True(bool value, string what) { if (!value) throw new Exception($"not true: {what}"); }

    private static CaseDamage Load(string name)
    {
        string at = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(at, "assets", "damage"))) at = Path.GetDirectoryName(at.TrimEnd(Path.DirectorySeparatorChar)) ?? throw new DirectoryNotFoundException("assets");
        using var file = File.OpenRead(Path.Combine(at, "assets", "damage", $"case_{name}.bin"));
        return new CaseDamage(file);
    }

    // A plain dark case: every block the same.
    private static byte[] Blocks(int bytes, int size, Vector4 colour)
    {
        var one = new byte[size]; var texel = new Vector4[16];
        for (int i = 0; i < 16; i++) texel[i] = colour;
        FinishPaint.Write(one, 0, size, texel);
        var all = new byte[bytes];
        for (int i = 0; i < bytes; i++) all[i] = one[i % size];
        return all;
    }

    private static (byte[] Picture, byte[] Relief, byte[] Gloss) Made(CaseDamage damage, CaseDamage.Look look)
    {
        byte[] picture = Blocks(Picture, 16, new(0.1f, 0.1f, 0.1f, 0.1f)), relief = Blocks(Picture, 16, new(1f, 0.5f, 1f, 0.5f)), gloss = Blocks(Gloss, 8, new(0.3f, 0.3f, 0.3f, 1f));
        damage.Put(picture, relief, false, gloss, look);
        return (picture, relief, gloss);
    }

    private static int Changed(byte[] a, byte[] b, int size)
    {
        int n = 0;
        for (int at = 0; at < a.Length; at += size) for (int i = 0; i < size; i++) if (a[at + i] != b[at + i]) { n++; break; }
        return n;
    }

    public static void Run(Action<string, Action> test)
    {
        test("the case gets worse in steps, and a new one has nothing", () =>
        {
            True(CaseDamage.Step(0f) == 0 && CaseDamage.Step(-1f) == 0 && CaseDamage.Step(float.NaN) is >= 0 and <= CaseDamage.Steps && CaseDamage.Step(1f) == CaseDamage.Steps && CaseDamage.Step(9f) == CaseDamage.Steps, "ends");
            int last = 0; for (float w = 0f; w <= 1f; w += 0.001f) { int s = CaseDamage.Step(w); True(s >= last && s - last <= 1, $"one after the other at {w}"); last = s; }
        });
        foreach (string name in new[] { "pda", "rugged" })
        {
            string device = name;
            test($"every case ({device}) has cracks of its own, also after a repair", () =>
            {
                // On white paint only cracks and holes are nearly black.
                CaseDamage damage = Load(device); var texel = new Vector4[16]; var all = new List<HashSet<int>>();
                foreach (string id in new[] { "6771a1", "6771a2", "6771a3", PdaCondition.BreakId("6771a1", 1), PdaCondition.BreakId("6771a1", 2), PdaCondition.BreakId("6771a1", 700) })
                {
                    byte[] picture = Blocks(Picture, 16, new(0.95f, 0.95f, 0.95f, 0.1f)); damage.Put(picture, Blocks(Picture, 16, new(1f, 0.5f, 1f, 0.5f)), false, Blocks(Gloss, 8, new(0.3f, 0.3f, 0.3f, 1f)), new(Vector3.One, false, CaseDamage.Seed(id), CaseDamage.Steps));
                    var dark = new HashSet<int>(); for (int b = 0; b < 512 * 512; b++) { FinishPaint.Read(picture, b * 16, 16, texel); if (texel.Any(t => t.X < 0.12f)) dark.Add(b); }
                    True(dark.Count > 150, $"{id}: only {dark.Count} blocks with a crack"); all.Add(dark);
                }
                for (int a = 0; a < all.Count; a++) for (int b = 0; b < a; b++) { double share = (double)all[a].Count(all[b].Contains) / Math.Min(all[a].Count, all[b].Count); True(share < 0.35, $"{a} and {b} share {share:P0} of their cracks"); }
            });
        }
        foreach (string name in new[] { "pda", "rugged" })
        {
            string device = name;
            test($"the damage of the case ({device}) grows, differs from PDA to PDA, and leaves the rest alone", () =>
            {
                CaseDamage damage = Load(device); int seed = CaseDamage.Seed("66f0c1");
                CaseDamage.Look At(int step, int of, bool metal = false) => new(Vector3.One, metal, of, step);
                var whole = Made(damage, At(0, seed)); byte[] clean = Blocks(Picture, 16, new(0.1f, 0.1f, 0.1f, 0.1f));
                True(whole.Picture.SequenceEqual(clean), "a new one is changed");
                int last = 0;
                foreach (int step in new[] { 6, 14, 22, 30 })
                {
                    var worn = Made(damage, At(step, seed)); int now = Changed(worn.Picture, clean, 16);
                    True(now > last, $"step {step}: {now} blocks after {last}"); last = now;
                    True(Changed(worn.Relief, whole.Relief, 16) > 0 && Changed(worn.Gloss, whole.Gloss, 8) > 0, $"step {step}: no relief or gloss");
                }
                True(last < clean.Length / 16 * 0.6, $"{last} of {clean.Length / 16} blocks at the end");
                var again = Made(damage, At(20, seed)); var same = Made(damage, At(20, seed)); var other = Made(damage, At(20, CaseDamage.Seed("66f0c2")));
                True(again.Picture.SequenceEqual(same.Picture) && again.Relief.SequenceEqual(same.Relief) && again.Gloss.SequenceEqual(same.Gloss), "not the same twice");
                True(Changed(again.Picture, other.Picture, 16) > 200, "two PDAs have the same marks");
            });
        }
        test("a file that is not one says so", () =>
        {
            bool said = false;
            try { _ = new CaseDamage(new MemoryStream(new byte[40])); } catch (Exception e) when (e is InvalidDataException or ArgumentException or IndexOutOfRangeException) { said = true; }
            True(said, "taken");
        });
        test("the cover of the battery is lost from 45 down, and every look in the settings can be chosen", () =>
        {
            True(!PdaCondition.HasLostCover(0f) && !PdaCondition.HasLostCover(PdaCondition.Wear(46f)) && PdaCondition.HasLostCover(PdaCondition.Wear(45f)) && PdaCondition.HasLostCover(1f), "the cover");
            True(PdaCondition.Previews[0] == PdaCondition.Real && PdaCondition.Preview(PdaCondition.Real) == null && PdaCondition.Preview("something else") == null, "the real one");
            float last = -1f; int without = 0;
            foreach (string look in PdaCondition.Previews.Skip(1))
            {
                float wear = PdaCondition.Preview(look) ?? throw new Exception($"no {look}"); True(wear > last, $"{look} is not worse"); last = wear;
                True(look.StartsWith(PdaCondition.Stage(PdaCondition.New - wear * (PdaCondition.New - PdaCondition.Least)).ToString()), $"{look}: another stage"); if (PdaCondition.HasLostCover(wear)) without++;
            }
            True(without == 3 && last == 1f, $"{without} without the cover, the last is {last}");
        });
    }
}
