using FieldTerminal.Core;

internal static class ReachTests
{
    private const float Dt = 1f / 60f;

    private static void True(bool value, string what) { if (!value) throw new Exception($"not true: {what}"); }

    /// <summary>The game's door: the left hand is out from 0.25 s, on its way back from 1.1 s, and the movement ends at 1.56 s.</summary>
    private static float Door(float t) => t < 0.25f ? t / 0.25f : t < 1.1f ? 1f : Math.Max(0f, 1f - (t - 1.1f) / 0.26f);

    private static (float From, float Until, int Changes) Play(Reach r, Func<float, bool> playing, Func<float, float> shown, float seconds, float dt = Dt)
    {
        float from = -1f, until = -1f; int changes = 0;
        for (float t = 0f; t < seconds; t += dt)
        {
            if (!r.Update(dt, playing(t), shown(t))) continue;
            changes++;
            if (r.IsOn) { if (from < 0f) from = t; } else until = t;
        }
        return (from, until, changes);
    }

    public static void Run(Action<string, Action> test)
    {
        test("reach: a door needs the hand from the first frame until it is on its way back", () =>
        {
            foreach (float dt in new[] { 1f / 20f, Dt, 1f / 200f })
            {
                var (from, until, changes) = Play(new Reach(), t => t < 1.56f, Door, 3f, dt);
                True(from == 0f && until is > 1.1f and < 1.32f && changes == 2, $"from {from}, until {until}, {changes} changes");
            }
        });
        test("reach: nothing plays, nothing happens", () => True(Play(new Reach(), _ => false, _ => 1f, 2f).Changes == 0, "it began"));
        test("reach: without knowing the arm it lasts as long as the movement", () =>
        {
            foreach (float shown in new[] { 0f, 0.3f, 1f, float.NaN })
            {
                var (_, until, changes) = Play(new Reach(), t => t < 1.5f, _ => shown, 3f);
                True(until is > 1.45f and < 1.55f && changes == 2, $"{shown}: until {until}, {changes} changes");
            }
        });
        test("reach: a wobble of the arm does not end it", () =>
            True(Play(new Reach(), t => t < 1.5f, t => 0.8f + 0.15f * MathF.Sin(t * 20f), 3f).Changes == 2, "it flickered"));
        test("reach: broken off, it ends at once", () =>
        {
            var (_, until, _) = Play(new Reach(), t => t < 0.3f, Door, 2f);
            True(until is > 0.28f and < 0.34f, $"until {until}");
        });
        test("reach: the next one before the last one has ended", () =>
        {
            var (_, until, changes) = Play(new Reach(), t => t < 3.06f, t => t < 1.5f ? Door(t) : Door(t - 1.5f), 4f);
            True(changes == 4 && until > 2.6f, $"{changes} changes, until {until}");
        });
        test("reach: stuck, it is given up, and works again once that has ended", () =>
        {
            var r = new Reach();
            var (_, until, changes) = Play(r, _ => true, _ => 1f, 20f);
            True(changes == 2 && r.GaveUp && Math.Abs(until - Reach.Longest) < 0.1f, $"until {until}, {changes} changes");
            r.Update(Dt, false, 0f);
            True(!r.GaveUp && Play(r, t => t < 1.56f, Door, 3f).Changes == 2, "the next one");
        });
        test("reach: reset forgets it", () => { var r = new Reach(); r.Update(Dt, true, 0f); r.Reset(); True(!r.IsOn && r.Update(Dt, true, 0f), "still on"); });
    }
}
