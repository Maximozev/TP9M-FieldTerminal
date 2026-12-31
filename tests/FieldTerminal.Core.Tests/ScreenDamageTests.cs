using System;
using System.Collections.Generic;
using FieldTerminal.Core;

/// <summary>The damage on the screen.</summary>
static class ScreenDamageTests
{
    private static void True(bool value, string what) { if (!value) throw new Exception($"not true: {what}"); }

    private static string Id(int i) => $"6771a{i:x8}3bc";

    private static double Seen(byte[] page) { long all = 0; for (int i = 3; i < page.Length; i += 4) all += page[i]; return all / 255.0 / (page.Length / 4); }

    public static void Run(Action<string, Action> test)
    {
        test("the same PDA always breaks the same way, and no two alike", () =>
        {
            byte[] one = new ScreenDamage(Id(1)).Page(90), again = new ScreenDamage(Id(1)).Page(90);
            True(one.AsSpan().SequenceEqual(again), "the same");
            // Where the page is covered: two screens share no more than chance would give them.
            var dark = new List<bool[]>();
            for (int i = 0; i < 14; i++) { byte[] page = new ScreenDamage(i < 7 ? Id(i) : PdaCondition.BreakId(Id(0), i)).Page(90); var at = new bool[page.Length / 4]; for (int k = 0; k < at.Length; k++) at[k] = page[k * 4 + 3] > 128; dark.Add(at); }
            double most = 0;
            for (int a = 0; a < dark.Count; a++) for (int b = 0; b < a; b++) { int both = 0, any = 0; for (int k = 0; k < dark[a].Length; k += 3) { if (dark[a][k] && dark[b][k]) both++; if (dark[a][k] || dark[b][k]) any++; } most = Math.Max(most, (double)both / any); }
            True(most < 0.6, $"two share {most:P0}");
        });
        test("chance is spread evenly, and the same in every version of .NET", () =>
        {
            var dice = new Dice(7); double sum = 0, square = 0; for (int i = 0; i < 20000; i++) { double n = dice.Normal(); sum += n; square += n * n; }
            True(Math.Abs(sum / 20000) < 0.03 && Math.Abs(square / 20000 - 1) < 0.05, $"{sum / 20000}, {square / 20000}");
            dice = new Dice(Dice.Seed("66f0c1")); string first = $"{dice.Of(1000000)} {dice.Of(1000000)} {dice.Of(1000000)}"; True(first == "512607 465798 649878", first);
        });
        test("a whole screen has step 0, a worn out one the last", () =>
        {
            True(ScreenDamage.StepOf(0f) == 0 && ScreenDamage.StepOf(-1f) == 0 && ScreenDamage.StepOf(float.NaN) == 0 && ScreenDamage.StepOf(1f) == ScreenDamage.Steps && ScreenDamage.StepOf(9f) == ScreenDamage.Steps, "ends");
            int last = 0; for (float w = 0f; w <= 1f; w += 0.001f) { int s = ScreenDamage.StepOf(w); True(s >= last && s - last <= 1, "one after the other"); last = s; }
        });
        test("every screen gets worse and worse, and most of the page stays readable", () =>
        {
            var failed = new List<string>();
            System.Threading.Tasks.Parallel.For(0, 60, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
            {
                var damage = new ScreenDamage(Id(i)); double last = -1; string bad = Seen(damage.Page(0)) == 0 ? "" : "not whole at first";
                foreach (int step in new[] { 15, 45, 70, 90 }) { double now = Seen(damage.Page(step)); if (now <= last) bad += $" step {step}: {now:F4} after {last:F4}"; if (step == 70 && now > 0.13) bad += $" {now:P1} covered at 70"; last = now; }
                if (last is < 0.10 or > 0.55) bad += $" {last:P1} covered at the end";
                if (bad != "") lock (failed) failed.Add($"{i}:{bad}");
            });
            True(failed.Count == 0, string.Join("; ", failed));
        });
        test("whole glass is flat, and its pieces lean more and more ways", () =>
        {
            const int W = ScreenDamage.GlassWide, H = ScreenDamage.GlassHigh;
            for (int i = 0; i < 6; i++)
            {
                var damage = new ScreenDamage(Id(i)); byte[] whole = damage.Relief(0); True(whole.Length == ScreenDamage.Bytes(W, H), "length");
                for (int k = 0; k < whole.Length; k += 4) True(whole[k] == 255 && whole[k + 1] == 128 && whole[k + 2] == 255 && whole[k + 3] == 128, "not flat");
                int Ways(byte[] relief) { var ways = new HashSet<int>(); for (int y = 3; y < H; y += 6) for (int x = 3; x < W; x += 6) { int k = (y * W + x) * 4; ways.Add(relief[k + 1] << 8 | relief[k + 3]); } return ways.Count; }
                int early = Ways(damage.Relief(50)), late = Ways(damage.Relief(90)); True(late > 60 && late > early, $"{i}: {early} ways, then {late}");
            }
        });
        test("the glass keeps its dust, and has all smaller copies", () =>
        {
            const int W = ScreenDamage.GlassWide, H = ScreenDamage.GlassHigh;
            var dust = new byte[W * H * 2]; for (int i = 0; i < dust.Length; i++) dust[i] = (byte)(i % 2 == 0 ? 40 : 90);
            var damage = new ScreenDamage(Id(2)); byte[] whole = damage.Glass(0, dust), worn = damage.Glass(90, dust);
            True(whole.Length == ScreenDamage.Bytes(W, H) && ScreenDamage.Bytes(1, 1) == 4 && ScreenDamage.Bytes(4, 2) == 32 + 8 + 4, "length");
            for (int i = 0; i < whole.Length; i += 4) True(whole[i] == 40 && whole[i + 3] == 90, "only dust");
            int marks = 0; for (int i = 0; i < W * H * 4; i += 4) { True(worn[i] >= 40 && worn[i + 3] >= 90, "less than the dust"); if (worn[i] > 60) marks++; }
            True(marks > W * H / 200, $"{marks} marks"); int end = worn.Length - 4; True(worn[end] >= 40 && worn[end + 3] >= 90, "the smallest copy");
        });
    }
}
