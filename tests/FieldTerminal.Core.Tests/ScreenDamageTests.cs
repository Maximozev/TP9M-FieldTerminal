using System;
using System.Collections.Generic;
using System.IO;
using FieldTerminal.Core;

/// <summary>The damage on the screen.</summary>
static class ScreenDamageTests
{
    private static void True(bool value, string what) { if (!value) throw new Exception($"not true: {what}"); }

    private static ScreenDamage Load(int set)
    {
        string at = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(at, "assets", "damage"))) at = Path.GetDirectoryName(at.TrimEnd(Path.DirectorySeparatorChar)) ?? throw new DirectoryNotFoundException("assets");
        using var file = File.OpenRead(Path.Combine(at, "assets", "damage", $"screen_{set}.bin"));
        return new ScreenDamage(file);
    }

    private static double Seen(byte[] page) { long all = 0; for (int i = 3; i < page.Length; i += 4) all += page[i]; return all / 255.0 / (page.Length / 4); }

    public static void Run(Action<string, Action> test)
    {
        test("the same PDA always has the same damage, and all looks are used", () =>
        {
            True(DamageLook.Of("66f0c1") == DamageLook.Of("66f0c1"), "the same");
            var all = new Dictionary<DamageLook, int>();
            for (int i = 0; i < 1600; i++) { DamageLook l = DamageLook.Of($"6771a{i:x8}3bc"); True(l.Set >= 0 && l.Set < DamageLook.Sets, "a set there is"); all[l] = all.TryGetValue(l, out int n) ? n + 1 : 1; }
            True(all.Count == 16, $"{all.Count} looks"); foreach (int n in all.Values) True(n > 40, $"one has only {n}");
        });
        test("a whole screen has step 0, a worn out one the last", () =>
        {
            True(ScreenDamage.StepOf(0f) == 0 && ScreenDamage.StepOf(-1f) == 0 && ScreenDamage.StepOf(float.NaN) == 0 && ScreenDamage.StepOf(1f) == ScreenDamage.Steps && ScreenDamage.StepOf(9f) == ScreenDamage.Steps, "ends");
            int last = 0; for (float w = 0f; w <= 1f; w += 0.001f) { int s = ScreenDamage.StepOf(w); True(s >= last && s - last <= 1, "one after the other"); last = s; }
        });
        test("each set gets worse and worse, and most of the page stays readable", () =>
        {
            for (int set = 0; set < DamageLook.Sets; set++)
            {
                ScreenDamage damage = Load(set); double last = -1;
                True(Seen(damage.Page(0, new(set, false, false))) == 0, "a whole one");
                foreach (int step in new[] { 15, 45, 70, 90 }) { double now = Seen(damage.Page(step, new(set, false, false))); True(now > last, $"set {set}, step {step}: {now:F4} after {last:F4}"); last = now; }
                True(last > 0.2 && last < 0.5, $"set {set}: {last:P1} covered at the end"); True(Seen(damage.Page(70, new(set, false, false))) < 0.12, "easy to read until late");
            }
        });
        test("mirrored and turned over it is the same damage", () =>
        {
            ScreenDamage damage = Load(1); const int W = ScreenDamage.Wide, H = ScreenDamage.High;
            byte[] a = damage.Page(80, new(1, false, false)), b = damage.Page(80, new(1, true, true));
            // The light always comes from the same side, so a piece that was a little bright can be a little dark there. The marks themselves are the same.
            int marks = 0;
            for (int y = 0; y < H; y += 7) for (int x = 0; x < W; x += 5)
            {
                int one = a[(y * W + x) * 4 + 3], two = b[((H - 1 - y) * W + W - 1 - x) * 4 + 3]; if (one > 128) marks++;
                True(Math.Abs(one - two) <= 0.24f * 255f + 1f, $"{x}, {y}: {one} and {two}");
            }
            True(marks > 1000, $"only {marks} marks");
        });
        test("whole glass is flat, and its pieces lean more and more ways, also mirrored and turned over", () =>
        {
            const int W = ScreenDamage.GlassWide, H = ScreenDamage.GlassHigh;
            for (int set = 0; set < DamageLook.Sets; set++)
            {
                ScreenDamage damage = Load(set); byte[] whole = damage.Relief(0, new(set, false, false)); True(whole.Length == ScreenDamage.Bytes(W, H), "length");
                for (int i = 0; i < whole.Length; i += 4) True(whole[i] == 255 && whole[i + 1] == 128 && whole[i + 2] == 255 && whole[i + 3] == 128, "not flat");
                int Ways(byte[] relief) { var ways = new HashSet<int>(); for (int y = 3; y < H; y += 6) for (int x = 3; x < W; x += 6) { int i = (y * W + x) * 4; ways.Add(relief[i + 1] << 8 | relief[i + 3]); } return ways.Count; }
                byte[] worn = damage.Relief(90, new(set, false, false)); int early = Ways(damage.Relief(50, new(set, false, false))), late = Ways(worn);
                True(late > 80 && late > early, $"set {set}: {early} ways, then {late}");
                byte[] turned = damage.Relief(90, new(set, true, true)); int off = 0, all = 0;
                for (int y = 2; y < H - 2; y += 5) for (int x = 2; x < W - 2; x += 5) for (int k = 1; k < 4; k += 2) { all++; if (Math.Abs(worn[(y * W + x) * 4 + k] + turned[((H - 1 - y) * W + W - 1 - x) * 4 + k] - 255) > 2) off++; }
                True(off == 0, $"set {set}: {off} of {all} lean the wrong way when it is turned over");
            }
        });
        test("the glass keeps its dust, and has all smaller copies", () =>
        {
            const int W = ScreenDamage.GlassWide, H = ScreenDamage.GlassHigh;
            var dust = new byte[W * H * 2]; for (int i = 0; i < dust.Length; i++) dust[i] = (byte)(i % 2 == 0 ? 40 : 90);
            ScreenDamage damage = Load(2); byte[] whole = damage.Glass(0, new(2, false, false), dust), worn = damage.Glass(90, new(2, false, false), dust);
            True(whole.Length == ScreenDamage.Bytes(W, H) && ScreenDamage.Bytes(1, 1) == 4 && ScreenDamage.Bytes(4, 2) == 32 + 8 + 4, "length");
            for (int i = 0; i < whole.Length; i += 4) True(whole[i] == 40 && whole[i + 3] == 90, "only dust");
            int marks = 0; for (int i = 0; i < W * H * 4; i += 4) { True(worn[i] >= 40 && worn[i + 3] >= 90, "less than the dust"); if (worn[i] > 60) marks++; }
            True(marks > W * H / 200, $"{marks} marks"); int end = worn.Length - 4; True(worn[end] >= 40 && worn[end + 3] >= 90, "the smallest copy");
        });
    }
}
