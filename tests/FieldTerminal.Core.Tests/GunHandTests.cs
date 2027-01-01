using System;
using FieldTerminal.Core;

/// <summary>The left hand at a weapon that comes back after the PDA.</summary>
internal static class GunHandTests
{
    private const float Frame = 1f / 60f;
    private static void True(bool value, string what) { if (!value) throw new Exception($"not true: {what}"); }

    /// <summary>A weapon whose own left hand comes at one time and leaves again at another. Returns how far the hand that is seen was off at most, after the first 0.12 s.</summary>
    private static float Most(GunHand hand, float comes, float leaves, out float jump)
    {
        float most = 0f, last = -1f;
        jump = 0f;
        hand.Begin();
        for (float t = 0f; t < 6f; t += Frame)
        {
            float own = t < comes ? 0.4f * Math.Min(1f, (comes - t) / 0.3f) : t >= leaves ? 0.3f * Math.Min(1f, (t - leaves) / 0.3f) : 0f;
            hand.Step(own, Frame);
            float weight = hand.Weight * hand.Weight * (3f - 2f * hand.Weight), seen = own * (1f - weight);
            if (t > 0.12f && t < comes + 0.05f) most = Math.Max(most, seen);
            if (last >= 0f && t > 0.12f) jump = Math.Max(jump, Math.Abs(seen - last));
            last = seen;
        }
        return most;
    }

    public static void Run(Action<string, Action> test)
    {
        test("the left hand is on the weapon from the start and is let go once the game's own is there", () =>
        {
            foreach (float comes in new[] { 0.3f, 0.8f, 1.6f, 2.5f })
            {
                var hand = new GunHand();
                float most = Most(hand, comes, 99f, out float jump);
                True(most < 0.005f, $"{comes}: {most * 100f:F1} cm off");
                True(jump < 0.02f, $"{comes}: jumps {jump * 100f:F1} cm");
                True(!hand.IsOn && hand.Came, $"{comes}: still held");
            }
        });
        test("afterwards the game has the hand again, and a weapon whose hand never comes is let go of", () =>
        {
            var hand = new GunHand();
            Most(hand, 0.6f, 1.6f, out float jump);
            True(jump < 0.03f && !hand.IsOn, $"{jump}");
            hand = new GunHand();
            Most(hand, 99f, 99f, out jump);
            True(!hand.IsOn && !hand.Came && jump < 0.06f, $"never: {jump}");
        });
        test("the left hand waits for a weapon that is still loading, but not for ever", () =>
        {
            var hand = new GunHand();
            hand.Step(0.1f, Frame);
            True(!hand.IsOn && hand.Weight == 0f, "not asked for");
            hand.Begin();
            for (int i = 0; i < 120; i++) hand.Step(null, Frame);
            True(hand.IsOn && hand.Weight == 0f, "loading");
            hand.Step(0f, Frame);
            for (int i = 0; i < 30; i++) hand.Step(0.4f, Frame);
            True(hand.IsOn && hand.Weight == 1f, "its first pose counted");
            hand.Step(null, Frame);
            True(!hand.IsOn, "taken away again");
            hand.Begin();
            for (int i = 0; i < 400; i++) hand.Step(null, Frame);
            True(!hand.IsOn, "no weapon");
        });
    }
}
