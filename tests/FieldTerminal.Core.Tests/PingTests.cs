using System;
using System.Collections.Generic;
using System.Linq;
using FieldTerminal.Core;

/// <summary>The quick look while the key is held, and the marks on the map.</summary>
static class PingTests
{
    private static void Eq<T>(T expected, T actual, string what) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"{what}: expected {expected}, got {actual}"); }

    public static void Run(Action<string, Action> test)
    {
        // Holds the key for so long, and says what came of it.
        static string Hold(float seconds, bool longGun, bool away = true, Func<float, bool>? free = null)
        {
            var look = new Glance(); var got = new List<string>();
            bool began = !longGun && away;
            for (int i = 0; i < 200; i++)
            {
                float now = 5f + i / 60f; bool held = i / 60f < seconds;
                Glance.Does does = look.Step(i == 0, held || i == 0, longGun && !began, away && (i == 0 || !began), free?.Invoke(i / 60f) ?? true, began, now);
                if (does == Glance.Does.Begin) began = true;
                if (does == Glance.Does.End) began = false;
                if (does != Glance.Does.Nothing) got.Add($"{does}");
            }
            if (look.IsOn || look.Waits) got.Add("left over");
            return string.Join(" ", got);
        }
        test("a quick look: with a long gun a short press is the old one, a held key is a look", () =>
        {
            Eq("Press", Hold(0.1f, true), "short"); Eq("Press", Hold(0f, true), "one frame"); Eq("Begin End", Hold(0.3f, true), "held"); Eq("Begin End", Hold(2f, true), "long");
            Eq("", Hold(0.1f, false), "pistol, short"); Eq("", Hold(0.4f, false), "pistol, a slow press"); Eq("End", Hold(1f, false), "pistol, held"); Eq("", Hold(1f, false, away: false), "putting it away");
        });
        test("a quick look: it waits until it can, and a look that never came is no press", () =>
        {
            Eq("Begin End", Hold(2f, true, free: t => t > 1f), "later"); Eq("", Hold(2f, true, free: _ => false), "never"); Eq("Press", Hold(0.15f, true, free: _ => false), "a press all the same");
            Eq("Begin End", Hold(1f, true, away: false, free: t => t > 0.4f), "while the last one goes away"); Eq("Press", Hold(0.1f, true, away: false), "a press while it goes away");
        });
        test("a quick look with tired arms is refused once, a short press is not", () =>
        {
            var look = new Glance(); var got = new List<Glance.Does>();
            for (int i = 0; i < 120; i++) if (look.Step(i == 0, i < 100, true, true, true, false, i / 60f, tired: i < 50) is var does && does != Glance.Does.Nothing) got.Add(does);
            Eq("Refused", string.Join(" ", got), "held"); got.Clear();
            for (int i = 0; i < 60; i++) if (look.Step(i == 0, i < 5, true, true, true, false, 9f + i / 60f, tired: true) is var does && does != Glance.Does.Nothing) got.Add(does);
            Eq("Press", string.Join(" ", got), "short");
        });
        test("a gun in one hand: heavier is harder, crouching and lying help, nonsense does no harm", () =>
        {
            float smg = 80f / ArmStrain.PerSecond(2.5f, false, false), rifle = 80f / ArmStrain.PerSecond(4f, false, false), heavy = 80f / ArmStrain.PerSecond(9f, false, false);
            if (!(rifle is > 6.5f and < 7.5f && smg > rifle && heavy < rifle && heavy > 4f)) throw new Exception($"{smg} {rifle} {heavy} s");
            if (!(ArmStrain.PerSecond(4f, true, false) < ArmStrain.PerSecond(4f, false, false) && ArmStrain.PerSecond(4f, false, true) < ArmStrain.PerSecond(4f, true, false))) throw new Exception("the pose");
            foreach (float bad in new[] { 0f, -3f, float.NaN, float.PositiveInfinity }) if (ArmStrain.PerSecond(bad, false, false) is not (> 5f and < 20f)) throw new Exception($"{bad} kg");
        });
        test("a mark on the map: told and read, cut off, broken", () =>
        {
            const string who = "64f0c1d2e3a4b5c6d7e8f901";
            foreach (bool there in new[] { true, false })
            {
                var mark = new PdaPing(who, 200, there, -123.5f, 4.25f, 987f);
                byte[] sent = mark.Bytes(), at = [9, 9, .. sent, 7, 7, 7];
                for (int more = 0; more < 4; more++) Eq(mark, PdaPing.Read(at, 2, sent.Length + more), $"{more} more");
                for (int n = 0; n < sent.Length; n++) Eq(null, PdaPing.Read(sent, 0, n), $"cut off after {n}");
                Eq(null, PdaNews.Read(sent, 0, sent.Length), "an older build takes it for something else");
            }
            Eq(null, PdaPing.Read(new PdaNews(who, HeldHow.Both, PdaUnit.FieldPda, null).Bytes(), 0, 30), "the other news");
            foreach (float bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, 1e9f, -1e9f }) { byte[] b = new PdaPing(who, 1, true, 0f, bad, 0f).Bytes(); Eq(null, PdaPing.Read(b, 0, b.Length), $"{bad}"); }
            var dice = new Random(5); byte[] good = new PdaPing(who, 1, true, 1f, 2f, 3f).Bytes();
            for (int i = 0; i < 20000; i++)
            {
                byte[] bad = (byte[])good.Clone(); for (int k = dice.Next(1, 5); k > 0; k--) bad[dice.Next(bad.Length)] = (byte)dice.Next(256);
                if (PdaPing.Read(bad, dice.Next(-2, 4), dice.Next(60)) is not { } got) continue;
                if (got.Who.Any(c => c is < '!' or > '~') || !(Math.Abs(got.X) < 10001f && Math.Abs(got.Y) < 10001f && Math.Abs(got.Z) < 10001f)) throw new Exception($"believed {got}");
            }
        });
        test("the marks of a raid: one for each player, new only once, gone after a while", () =>
        {
            var board = new PingBoard(); int Count() => board.Others.Count();
            var a = new PdaPing("a", 1, true, 1f, 0f, 2f);
            Eq(true, board.Hear(a, 0f), "new"); Eq(false, board.Hear(a, 10f), "told again"); Eq(true, board.Hear(a with { Number = 2, X = 5f }, 12f), "another place"); Eq(1, Count(), "one each"); Eq(5f, board.Others.Single().X, "the newer one");
            Eq(true, board.Hear(a with { Who = "b" }, 12f), "b"); Eq(false, board.Hear(a with { Number = 2, IsThere = false }, 13f), "taken back"); Eq(1, Count(), "still there"); Eq(false, board.Hear(a with { Who = "c", IsThere = false }, 13f), "never seen, taken back");
            board.Step(12f + PingBoard.Lost - 1f); Eq(1, Count(), "gone too early"); board.Step(12f + PingBoard.Lost + 1f); Eq(0, Count(), "who left");
            // Told on and on, it still ends, and does not come back.
            board.Forget(); board.Hear(a, 100f);
            for (float t = 100f; t < 100f + PingBoard.Lasts + 60f; t += 10f) { board.Hear(a, t); board.Step(t); if (t > 101f + PingBoard.Lasts) Eq(0, Count(), $"at {t}"); }
            for (int i = 0; i < 500; i++) board.Hear(a with { Who = "x" + i }, 500f); if (Count() > 100) throw new Exception($"{Count()} marks");
        });
        test("the player's own mark: told again every ten seconds, taken back at its end", () =>
        {
            var board = new PingBoard(); Eq(null, board.TakeBack(), "none"); PdaPing own = board.Put("me", 1f, 2f, 3f, 0f); int told = 0; bool back = false;
            for (float t = 0f; t < PingBoard.Lasts + 30f; t += 0.5f) if (board.Step(t) is { } again) { if (again.IsThere) { told++; Eq(own, again, "the same"); } else back = true; }
            if (told is < 27 or > 30 || !back || board.Own != null) throw new Exception($"told {told} times, taken back {back}");
            PdaPing next = board.Put("me", 1f, 2f, 3f, 400f); if (next.Number == own.Number) throw new Exception("the same number"); board.Forget(); Eq(null, board.Own, "after the raid"); if (board.Put("me", 0f, 0f, 0f, 1f).Number == next.Number) throw new Exception("the same number in the next raid");
            for (int i = 0; i < 600; i++) board.Put("me", 0f, 0f, 0f, 1f);
        });
        test("sprinting with the PDA: the arm swings and comes back without a jump, at any frame rate, and keeps the case off the face", () =>
        {
            foreach (float dt in new[] { 1f / 20f, 1f / 60f, 1f / 144f })
            {
                var swing = new RunSwing(); float was = 0f; int changes = 0;
                for (float t = 0f; t < 6f; t += dt) { if (swing.Update(t is > 1f and < 3f or > 3.2f and < 4f, dt)) changes++; if (Math.Abs(swing.Now - was) > 5f * dt) throw new Exception($"jumps at {t}"); was = swing.Now; if (t is > 1.5f and < 2.9f && was < 1f) throw new Exception($"{was} at {t}"); }
                Eq(4, changes, "begins and ends"); Eq(0f, swing.Now, "not back");
            }
            foreach (DeviceUnit unit in new[] { DeviceUnit.Pda, DeviceUnit.Rugged })
            {
                var swing = new RunSwing(); swing.Update(true, 1f); float last = 0f, side = unit.Width / 2f;
                Eq(0f, RunSwing.Away(side, 0f, 0f, unit), "at the edge"); Eq(0f, swing.Keeps(side + RunSwing.Near + 0.001f, 0f, 0f, unit), "far");
                for (float away = RunSwing.Near; away > 0f; away -= 0.005f) { float keeps = swing.Keeps(side + away, 0f, 0f, unit); if (keeps < last || keeps - last > 0.12f) throw new Exception($"{keeps} after {last}"); last = keeps; }
                Eq(1f, last, "in the face"); if (swing.Closest > 0.01f) throw new Exception("closest"); swing.Update(false, 9f); Eq(0f, swing.Keeps(0f, 0f, 0f, unit), "after the run"); swing.Update(true, 0.1f); if (swing.Closest < 1f) throw new Exception("closest of the last run");
            }
        });
        test("a mark outside of the page is at its edge, on the way there", () =>
        {
            Eq((10f, -20f, false), PingBoard.OnPage(10f, -20f, 100f, 50f), "inside"); Eq((100f, 25f, true), PingBoard.OnPage(200f, 50f, 100f, 50f), "to the right"); Eq((0f, -50f, true), PingBoard.OnPage(0f, -500f, 100f, 50f), "below");
            Eq("0 m", PingBoard.Away(0.2f), "here"); Eq("994 m", PingBoard.Away(994.4f), "near"); Eq("1.0 km", PingBoard.Away(995f), "a kilometre"); Eq("1.3 km", PingBoard.Away(1260f), "far");
        });
    }
}
