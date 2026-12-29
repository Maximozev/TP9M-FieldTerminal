using System;
using System.Collections.Generic;
using FieldTerminal.Core;

/// <summary>The PDA in the hands of another player.</summary>
static class OtherTests
{
    private const PdaUnit First = PdaUnit.FieldPda, V2 = PdaUnit.RuggedTablet;
    private static void Eq<T>(T expected, T actual, string what) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"{what}: expected {expected}, got {actual}"); }

    public static void Run(Action<string, Action> test)
    {
        test("another player holds a PDA when the hands stay empty, not between two weapons", () =>
        {
            const float dt = 1f / 60f;
            var hands = new OtherHands();
            void Run(float seconds, bool empty, PdaUnit? has) { for (float t = 0f; t < seconds; t += dt) hands.Step(dt, empty, has); }
            Run(0.3f, true, First); Eq(null, hands.Unit, "between two weapons"); Run(0.1f, false, First); Run(0.3f, true, First); Eq(null, hands.Unit, "and once more");
            Run(1f, true, null); Eq(null, hands.Unit, "carries none");
            float last = 0f; bool seen = false;
            for (int i = 0; i < 90; i++)
            {
                hands.Step(dt, true, V2);
                if (hands.Up < last || hands.Up - last > 0.06f) throw new Exception($"it jumps on the way up, {last} to {hands.Up}");
                if (hands.IsSeen && !seen) { seen = true; if (hands.Up > 0.3f) throw new Exception("it appears too high up"); }
                last = hands.Up;
            }
            Eq((V2, 1f, 1f, true), (hands.Unit!.Value, hands.Up, hands.Weight, hands.IsSeen), "held up");
            Run(0.1f, true, First); Eq(V2, hands.Unit!.Value, "another one: this one goes down first"); Run(1.5f, true, First); Eq((First, 1f), (hands.Unit!.Value, hands.Up), "and then the other comes up");
            Run(0.4f, false, First); Eq((null, 0f, 0f, false), (hands.Unit, hands.Up, hands.Weight, hands.IsSeen), "the weapon is back");
        });
        test("which PDA another player has is what is carried, and without the item only who could hold a weapon has one", () =>
        {
            Eq(null, OtherHands.Has(null, true, First, true), "carries none"); Eq(V2, OtherHands.Has(V2, true, First, false), "carries the v2");
            Eq(First, OtherHands.Has(null, false, First, true), "no item needed"); Eq(null, OtherHands.Has(null, false, First, false), "nothing to put away: the hands are just empty");
        });
        test("another player holds it between the chest and the eyes, also across north", () =>
        {
            static void Near(float expected, float actual, string what) { if (MathF.Abs(((actual - expected) % 360f + 540f) % 360f - 180f) > 0.01f) throw new Exception($"{what}: expected {expected}, got {actual}"); }
            Near(90f, OtherHands.Facing(90f, 90f), "straight"); Near(106.5f, OtherHands.Facing(80f, 120.769f), "the eyes to the right"); Near(3f, OtherHands.Facing(350f, 10f), "across north"); Near(-3f, OtherHands.Facing(10f, -10f), "and back");
            Near(39f, OtherHands.Facing(0f, 150f), "never further than the arms reach");
            Near(39f, OtherHands.Facing(0f, 510f), "a whole turn more");
        });
    }
}
