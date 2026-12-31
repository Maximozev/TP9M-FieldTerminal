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
        test("what a player tells about the PDA arrives as it was sent, and nothing broken is taken", () =>
        {
            const string who = "66f0c1d2e84b0012ab34cd56"; var light = new TorchLook(PdaTorch.Red, 1f, 16f, 70f, 0.7f);
            foreach (HeldHow how in new[] { HeldHow.Away, HeldHow.Both, HeldHow.Beside }) foreach (PdaUnit unit in new[] { First, V2 }) foreach (TorchLook? lit in new TorchLook?[] { null, light }) foreach (bool runs in new[] { false, true })
            {
                byte[] sent = new PdaNews(who, how, unit, lit, runs).Bytes(), at = [9, 9, .. sent, 7, 7, 7];
                foreach (int more in new[] { 0, 3 })
                {
                    PdaNews got = PdaNews.Read(at, 2, sent.Length + more) ?? throw new Exception("not read");
                    Eq(runs, got.Runs, "runs"); Eq((who, how, unit, lit != null), (got.Who, got.Hands, got.Unit, got.Light != null), "arrives");
                    if (got.Light is { } l && (l.Colour != PdaTorch.Red || Math.Abs(l.Power - 1f) > 0.01f || Math.Abs(l.Range - 16f) > 0.1f || Math.Abs(l.Angle - 70f) > 0.3f || Math.Abs(l.Soft - 0.7f) > 0.01f)) throw new Exception($"another light: {l}");
                }
                for (int n = 0; n < sent.Length - 1; n++) Eq(null, PdaNews.Read(sent, 0, n), $"cut off after {n}"); Eq(null, PdaNews.Read(sent, 0, sent.Length - 1)!.Value.Runs, "from an older build");
            }
            var dice = new Random(5); byte[] good = new PdaNews(who, HeldHow.Beside, V2, light).Bytes();
            for (int i = 0; i < 200000; i++)
            {
                var bad = (byte[])good.Clone(); for (int k = 0; k < 3; k++) bad[dice.Next(bad.Length)] = (byte)dice.Next(256);
                if (PdaNews.Read(bad, dice.Next(-2, 4), dice.Next(60)) is not { } got) continue;
                if (got.Hands > HeldHow.Beside || got.Unit is not (First or V2) || got.Who.Length is 0 or > 48 || got.Light is { } l && (l.Power is < 0.2f or > 3f || l.Range is < 4f or > 40f || l.Angle is < 20f or > 120f || l.Soft is < 0f or > 1f)) throw new Exception($"taken: {got}");
            }
        });
        test("a player tells every change at once, but not in every frame, and says it again for those who come later", () =>
        {
            var tells = new NewsToTell(); var both = new PdaNews("a", HeldHow.Both, First, null); PdaNews beside = both with { Hands = HeldHow.Beside }, away = both with { Hands = HeldHow.Away };
            int Sent(PdaNews what, float from, float to) { int n = 0; for (float t = from; t < to; t += 1f / 60f) if (tells.IsDue(what, t)) n++; return n; }
            Eq(0, Sent(away, 0f, 20f), "never had it out"); Eq(4, Sent(both, 20f, 30f), "10 s"); Eq(1, Sent(beside, 30f, 30.5f), "beside the pistol"); Eq(1, Sent(away, 31f, 60f), "away is said once");
            int quick = 0; for (int i = 0; i < 60; i++) if (tells.IsDue(i % 2 == 0 ? both : beside, 70f + i / 60f)) quick++; if (quick is < 5 or > 11) throw new Exception($"{quick} in a second");
        });
        test("what the others said lasts as long as they go on saying it, and that it is away stays", () =>
        {
            var heard = new NewsHeard(); var beside = new PdaNews("a", HeldHow.Beside, V2, null); heard.Hear(beside, 5f);
            Eq(beside, heard.Of("a", 14f)!.Value, "still true"); Eq(null, heard.Of("a", 15.1f), "too old"); Eq(null, heard.Of("b", 5f), "another one"); Eq(null, heard.Of(null, 5f), "nobody");
            heard.Hear(beside with { Hands = HeldHow.Away }, 20f); Eq(HeldHow.Away, heard.Of("a", 900f)!.Value.Hands, "away"); heard.Forget(); Eq(null, heard.Of("a", 900f), "the next raid");
            for (int i = 0; i < 5000; i++) heard.Hear(beside with { Who = "x" + i }, 1f); Eq(null, heard.Of("x4999", 1f), "fills the memory");
        });
        test("beside the pistol another player holds it in the left hand, and it goes there and back in one movement", () =>
        {
            const float dt = 1f / 60f; var hands = new OtherHands(); (float X, float Y, float Z, float Pitch, float Yaw, float Roll) last = default; bool had = false; float right = 0f;
            void Run(float seconds, bool empty, HeldHow? told)
            {
                for (float t = 0f; t < seconds; t += dt)
                {
                    hands.Step(dt, empty, V2, told); var now = OtherHands.Place(hands.Up, 0f, hands.Side);
                    if (had && hands.IsSeen && Math.Abs(now.X - last.X) + Math.Abs(now.Y - last.Y) + Math.Abs(now.Z - last.Z) > 0.03f) throw new Exception($"it jumps from {last} to {now}");
                    if (had && Math.Abs(hands.RightWeight - right) > 0.2f) throw new Exception("the right arm jumps"); (last, right, had) = (now, hands.RightWeight, true);
                }
            }
            Run(1f, false, null); Eq(null, hands.Unit, "with a pistol, and nothing was said"); Run(1f, false, HeldHow.Both); Eq(null, hands.Unit, "the weapon is still there");
            Run(1f, false, HeldHow.Beside); Eq((V2, 1f, 1f, 0f), (hands.Unit!.Value, hands.Up, hands.Side, hands.RightWeight), "beside the pistol"); if (last.X > -0.1f || last.Yaw > -30f) throw new Exception($"not on the left: {last}");
            Run(1f, true, HeldHow.Both); Eq((1f, 0f, 1f), (hands.Up, hands.Side, hands.RightWeight), "in both hands"); Run(1f, false, HeldHow.Beside); Eq(1f, hands.Side, "back again");
            Run(0.1f, false, HeldHow.Away); Eq(1f, hands.Side, "it goes down where it is"); Run(1f, false, HeldHow.Away); Eq(null, hands.Unit, "gone"); Run(3f, true, HeldHow.Away); Eq(null, hands.Unit, "empty hands, but it is away");
            foreach (float prone in new[] { 0f, 1f }) for (float up = 0f; up <= 1f; up += 0.25f) { var a = OtherHands.Place(up, prone); var b = OtherHands.Place(up, prone, 0f); Eq((0f, a.Y, a.Z, a.Pitch, 0f, 0f), b, "both hands as before"); }
        });
        test("another player who sprints lets the arms swing with it, and beside the pistol it only sinks", () =>
        {
            const float dt = 1f / 60f; var hands = new OtherHands(); float left = 0f; bool had = false;
            void Run(float seconds, HeldHow told, bool runs) { for (float t = 0f; t < seconds; t += dt) { hands.Step(dt, told == HeldHow.Both, V2, told, runs); if (hands.Weight >= 1f && had && Math.Abs(hands.LeftWeight - left) > 0.12f) throw new Exception($"the left arm jumps, {left} to {hands.LeftWeight}"); (left, had) = (hands.LeftWeight, hands.Weight >= 1f); } }
            Run(1f, HeldHow.Both, false); Eq((1f, 1f), (hands.LeftWeight, hands.RightWeight), "stands"); Run(0.5f, HeldHow.Both, true); Eq((0f, 0f, 1f, true), (hands.LeftWeight, hands.RightWeight, hands.Weight, hands.IsSeen), "runs, and it is still in the hand");
            Run(0.6f, HeldHow.Both, false); Eq((1f, 1f), (hands.LeftWeight, hands.RightWeight), "stops"); Run(1f, HeldHow.Beside, true); Eq((1f, 0f, true), (hands.LeftWeight, hands.RightWeight, hands.Height < 0.5f), "beside the pistol");
            Run(0.6f, HeldHow.Beside, false); Eq(1f, hands.Height, "up again"); Run(0.2f, HeldHow.Both, true); Run(1f, HeldHow.Away, true); Eq((null, 0f, false), (hands.Unit, hands.Run, hands.IsSeen), "away in a run");
        });
        test("which PDA another player has is what is carried, and without the item only who could hold a weapon has one", () =>
        {
            Eq(null, OtherHands.Has(null, true, First, true), "carries none"); Eq(V2, OtherHands.Has(V2, true, First, false), "carries the TP-9M2");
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
