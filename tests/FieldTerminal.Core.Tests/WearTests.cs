using System;
using FieldTerminal.Core;

/// <summary>How the PDA wears.</summary>
static class WearTests
{
    private static void True(bool value, string what) { if (!value) throw new Exception($"not true: {what}"); }

    public static void Run(Action<string, Action> test)
    {
        test("the line on the icon is as long as the condition, and red when the game's is", () => True(PdaCondition.Part(100f) == 1f && PdaCondition.Part(62f) == 0.62f && PdaCondition.Part(0f) > 0f && PdaCondition.Part(float.NaN) == 1f && PdaCondition.IsLow(15f) && !PdaCondition.IsLow(16f), "wrong"));
        test("a PDA wears evenly down to 10 and stays there", () =>
        {
            float now = PdaCondition.New; int steps = 0;
            while (now > PdaCondition.Least && steps < 20000) { float next = PdaCondition.After(now, 10f, 30f); True(next < now, "always less"); now = next; steps++; }
            True(Math.Abs(steps * 10f / 3600f - 30f) < 0.3f, $"{steps * 10f / 3600f} hours"); True(now == PdaCondition.Least && PdaCondition.After(now, 1e6f, 1f) == PdaCondition.Least, "the lowest");
            True(Math.Abs(PdaCondition.After(100f, 3600f, 30f) - 97f) < 0.001f, "three points an hour");
        });
        test("it does not wear when that is off, and never gets better by itself", () =>
        {
            foreach (float hours in new[] { 0f, -1f, float.NaN }) True(PdaCondition.After(60f, 3600f, hours) == 60f, "off");
            True(PdaCondition.After(60f, 0f, 30f) == 60f && PdaCondition.After(60f, -5f, 30f) == 60f && PdaCondition.After(4f, 100f, 30f) == 4f, "nothing to add");
        });
        test("what a profile says is read, and a repair makes it new", () =>
        {
            True(PdaCondition.Read(99.9999f) == 100f && PdaCondition.Read(150f) == 100f && PdaCondition.Read(float.NaN) == 100f && PdaCondition.Read(-3f) == 0f && PdaCondition.Read(61.25f) == 61.25f, "read");
        });
        test("each stage comes once, in order", () =>
        {
            WearStage last = WearStage.New; float wear = -1f;
            for (float now = 100f; now >= 0f; now -= 0.25f) { WearStage s = PdaCondition.Stage(now); True(s >= last && s - last <= 1, $"{last} to {s}"); last = s; float w = PdaCondition.Wear(now); True(w >= wear && w is >= 0f and <= 1f, "wear"); wear = w; }
            True(last == WearStage.Broken && PdaCondition.Wear(10f) == 1f && PdaCondition.Wear(100f) == 0f && PdaCondition.Words(100f) == "New, 100 of 100" && PdaCondition.Words(44.2f) == "Damaged, 45 of 100", PdaCondition.Words(44.2f));
        });
    }
}
