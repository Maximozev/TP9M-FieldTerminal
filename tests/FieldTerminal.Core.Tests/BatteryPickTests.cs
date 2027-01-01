using System;
using System.Collections.Generic;
using System.Linq;
using FieldTerminal.Core;

/// <summary>What is chosen from while the battery key is held.</summary>
static class BatteryPickTests
{
    private static void True(bool value, string what) { if (!value) throw new Exception($"not true: {what}"); }
    private static void Same<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"expected {expected}, got {actual}"); }

    public static void Run(Action<string, Action> test)
    {
        DriveUpdate one = DriveUpdates.Snake, two = DriveUpdates.Blocks;
        BatteryLeft B(float part, float minutes = 20f) => new(part, part * minutes);
        string Words(IReadOnlyList<Pick> all) => string.Join(" ", all.Select(p => p.Text));

        test("the window for batteries: the fullest first, no empty ones, then one drive of each kind with the new ones first", () =>
        {
            var all = BatteryPick.List([B(0.6f), B(0f), B(0.95f), B(0.123f), B(0.004f)], [one, two, one], u => u == one);
            Same($"95% 60% 13% 1% {two.Name} {one.Name}", Words(all));
            Same("2 0 3 4 1 0", string.Join(" ", all.Select(p => p.At)));
            Same("False False True True False False", string.Join(" ", all.Select(p => p.IsLow)));
            Same(0, BatteryPick.List([B(0f)], [], _ => false).Count);
            for (int i = 1; i <= 100; i++) Same($"{i}%", BatteryPick.List([B(i / 100f)], [], _ => false)[0].Text);
        });
        test("with the charge hidden the window only says ?, and chooses the same", () =>
        {
            BatteryLeft[] left = [B(0.1f), B(0f), B(0.95f)];
            var all = BatteryPick.List(left, [one], _ => false, true);
            Same($"? ? {one.Name}", Words(all)); Same("2 0 0", string.Join(" ", all.Select(p => p.At))); True(all.All(p => !p.IsLow), "not red");
            Same(0, BatteryPick.Start(all, null, left, _ => false));
        });
        test("many batteries leave room for the drives and for cancel in one row", () =>
        {
            var all = BatteryPick.List([.. Enumerable.Range(1, 30).Select(i => B(i / 30f))], [one, two], _ => false);
            Same(BatteryPick.Most, all.Count); Same(2, all.Count(p => p.Drive != null)); Same("100%", all[0].Text);
        });
        test("it starts at what a short press takes, else at a new drive, else at cancel", () =>
        {
            BatteryLeft[] left = [B(0.6f), B(0.95f)];
            int Start(BatteryLeft? inside, BatteryLeft[] at, DriveUpdate[] drives, bool known) => BatteryPick.Start(BatteryPick.List(at, drives, _ => known), inside, at, _ => known);
            Same(0, Start(B(0.3f), left, [one], false)); Same(0, Start(null, left, [], false));
            Same(2, Start(B(1f), left, [one], false)); Same(3, Start(B(1f), left, [one], true)); Same(2, Start(B(1f), left, [], false));
            // Fuller, but another one: the same as with a press, whatever the order is.
            for (int seed = 0; seed < 300; seed++)
            {
                var chance = new Random(seed);
                BatteryLeft[] some = [.. Enumerable.Range(0, chance.Next(1, 7)).Select(_ => B(chance.Next(0, 5) / 4f, chance.Next(2) == 0 ? 20 : 180))];
                BatteryLeft? inside = chance.Next(3) == 0 ? null : B(chance.Next(1, 5) / 4f, chance.Next(2) == 0 ? 20 : 180);
                var all = BatteryPick.List(some, [], _ => false);
                int at = BatteryPick.Start(all, inside, some, _ => false), best = Batteries.Choose(inside, some);
                Same(best, at == all.Count ? -1 : all[at].At);
            }
        });
        test("the choice goes round, with cancel as the last place", () =>
        {
            Same(1, BatteryPick.Move(0, 1, 2)); Same(2, BatteryPick.Move(1, 1, 2)); Same(0, BatteryPick.Move(2, 1, 2)); Same(2, BatteryPick.Move(0, -1, 2));
        });
        test("a key with its own time, and one that is forgotten", () =>
        {
            var key = new HoldKey(0.25f); key.Step(true, true, 0f); True(key.Waits, "waits");
            Same(HoldKey.Does.Nothing, key.Step(false, true, 0.2f)); Same(HoldKey.Does.Held, key.Step(false, true, 0.26f)); True(!key.Waits, "done");
            key.Step(true, true, 1f); key.Forget(); Same(HoldKey.Does.Nothing, key.Step(false, false, 1.1f));
        });
    }
}
