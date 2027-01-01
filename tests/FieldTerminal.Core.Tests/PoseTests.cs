using System.Numerics;
using FieldTerminal.Core;

internal static class PoseTests
{
    private static Pose At(float x, float grip = 1f, float weight = 1f, float belt = 0f) =>
        new(X: x, Y: 0f, Z: 0f, Pitch: 0f, Yaw: 0f, Roll: 0f, HandAngle: 0f, Grip: grip, Weight: weight, Away: belt);

    private static void Near(float expected, float actual, float within = 0.001f)
    {
        if (float.IsNaN(actual) || Math.Abs(expected - actual) > within) throw new Exception($"expected {expected}, got {actual}");
    }

    private static void Eq<T>(T expected, T actual) { if (!Equals(expected, actual)) throw new Exception($"expected {expected}, got {actual}"); }

    private static void True(bool value, string what) { if (!value) throw new Exception($"not true: {what}"); }

    private static void Throws(Action body)
    {
        try { body(); } catch (ArgumentException) { return; }
        throw new Exception("expected an ArgumentException");
    }

    // Draw: reach for the belt (0 to 1 s), pull out (1 to 2 s). The device is grabbed at 1 s.
    private static PosePlayer Player() => new(
        draw: new PoseTimeline([new(0f, At(0f, weight: 0f), Ease.Linear), new(1f, At(-10f, belt: 1f), Ease.Linear), new(2f, At(5f), Ease.Linear)]),
        putAway: new PoseTimeline([new(0f, At(5f), Ease.Linear), new(1f, At(-10f, belt: 1f), Ease.Linear), new(1.5f, At(0f, weight: 0f), Ease.Linear)]),
        hold: At(5f), grabTime: 1f, releaseTime: 1f);

    // As the PDA itself: every movement begins and ends at rest.
    private static PosePlayer Calm()
    {
        var p = new PosePlayer(
            draw: new PoseTimeline([new(0f, At(0f, weight: 0f), Ease.Linear), new(1f, At(5f), Ease.Flow)]),
            putAway: new PoseTimeline([new(0f, At(5f), Ease.Linear), new(1f, At(-10f, belt: 1f), Ease.Flow), new(1.5f, At(0f, weight: 0f), Ease.Flow)]),
            hold: At(5f), grabTime: 0.5f, releaseTime: 1f);
        p.Draw(); Run(p, 2.5f); return p;
    }

    private static PosePlayer Holding() { var p = Player(); p.Draw(); Run(p, 2.5f); return p; }

    private static void Run(PosePlayer p, float seconds)
    {
        for (int i = 0; i < (int)Math.Round(seconds * 100f); i++) p.Update(0.01f);
    }

    public static void Run(Action<string, Action> test)
    {
        test("pose lerp blends every field", () =>
        {
            var a = new Pose(0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
            var b = new Pose(2, 4, 6, 8, 10, 12, 14, 16, 18, 20);
            if (Pose.Lerp(a, b, 0.5f) != new Pose(1, 2, 3, 4, 5, 6, 7, 8, 9, 10)) throw new Exception(Pose.Lerp(a, b, 0.5f).ToString());
        });
        test("the PDA waits below until the weapon is out of view, and then comes up as always", () =>
        {
            Vector3 hand = new(0.1f, -0.15f, 0.25f), muzzle = new(0.05f, -0.08f, 0.7f); Vector3 Sunk(Vector3 p, float by) => p with { Y = p.Y - by };
            var gun = new GunLeaves(); gun.Look(hand, muzzle, 65f); gun.Update(false, 0.02f); Eq(false, gun.IsGone);
            gun.Look(Sunk(hand, 0.2f), Sunk(muzzle, 0.2f), 65f); Eq(false, gun.IsGone); // the barrel is still to be seen
            gun.Look(Sunk(hand, 0.4f), Sunk(muzzle, 0.45f), 65f); Eq(true, gun.IsGone); gun.Look(hand, muzzle, 65f); Eq(true, gun.IsGone);
            gun.Reset(); gun.Look(new(0f, -0.4f, 0.2f), null, 65f); Eq(false, gun.IsGone); gun.Update(true, 0.02f); Eq(true, gun.IsGone);
            gun.Reset(); float t = 0f; while (!gun.IsGone && t < 9f) { gun.Update(false, 0.02f); t += 0.02f; } Near(GunLeaves.Longest, t, 0.05f);
            PosePlayer waits = Player(), usual = Player(); waits.Waits = true; waits.Draw(); usual.Draw(); Run(waits, 1.7f); Eq(true, waits.IsWaiting); Near(1f, waits.Seconds); Near(-10f, waits.Current.X, 0.05f);
            waits.Waits = false; Run(usual, 1f); for (int i = 0; i < 102; i++) { waits.Update(0.01f); usual.Update(0.01f); Near(usual.Current.X, waits.Current.X, 0.15f); } Eq(PosePhase.Holding, waits.Phase);
            waits = Player(); waits.Draw(); Run(waits, 1.5f); waits.Waits = true; Run(waits, 0.7f); Eq(PosePhase.Holding, waits.Phase); // it never goes back down for it
            waits = Player(); waits.Waits = true; waits.Draw(); Run(waits, 1.5f); waits.PutAway(); Run(waits, 2f); Eq(PosePhase.Hidden, waits.Phase);
        });
        test("timeline holds its ends", () =>
        {
            var t = new PoseTimeline([new(0.5f, At(1f), Ease.Linear), new(1.5f, At(3f), Ease.Linear)]);
            Near(1f, t.Sample(-1f).X); Near(1f, t.Sample(0f).X); Near(3f, t.Sample(9f).X); Near(1.5f, t.Duration);
        });
        test("timeline linear middle", () => Near(2f, new PoseTimeline([new(0f, At(1f), Ease.Linear), new(1f, At(3f), Ease.Linear)]).Sample(0.5f).X));
        test("the ease of the key being approached is used", () =>
        {
            PoseTimeline T(Ease e) => new([new(0f, At(0f), Ease.Linear), new(1f, At(1f), e)]);
            Near(0.0625f, T(Ease.In).Sample(0.25f).X); Near(0.4375f, T(Ease.Out).Sample(0.25f).X); Near(0.15625f, T(Ease.InOut).Sample(0.25f).X);
        });
        test("timeline goes through its middle keys", () =>
        {
            var t = new PoseTimeline([new(0f, At(0f), Ease.InOut), new(1f, At(7f), Ease.InOut), new(2f, At(1f), Ease.InOut)]);
            Near(7f, t.Sample(1f).X);
        });
        test("flow passes the keys without stopping or overshooting", () =>
        {
            var t = new PoseTimeline([new(0f, At(0f), Ease.Linear), new(1f, At(4f), Ease.Flow), new(2f, At(6f), Ease.Flow), new(3f, At(6f), Ease.Flow), new(4f, At(2f), Ease.Flow)]);
            Near(0f, t.Sample(0f).X); Near(4f, t.Sample(1f).X); Near(6f, t.Sample(2f).X); Near(6f, t.Sample(2.5f).X); Near(2f, t.Sample(4f).X);
            True((t.Sample(1.01f).X - t.Sample(0.99f).X) / 0.02f > 1f, "still moving at the middle key");
            float last = 0f;
            for (float at = 0f; at <= 2f; at += 0.01f) { float x = t.Sample(at).X; True(x >= last - 0.0001f && x <= 6.0001f, $"steady at {at}"); last = x; }
        });
        test("timeline refuses no keys and keys out of order", () =>
        {
            Throws(() => _ = new PoseTimeline([]));
            Throws(() => _ = new PoseTimeline([new(1f, At(0f), Ease.Linear), new(1f, At(1f), Ease.Linear)]));
        });

        test("a sweep starts and ends at rest and has one top speed", () =>
        {
            var t = new PoseTimeline([new(0f, At(0f), Ease.Linear), new(1f, At(10f), Ease.Sweep, At(6f), 0.45f)]);
            float last = 0f, speed = 0f; int turns = 0; bool rising = true;
            for (float at = 0.01f; at < 1.001f; at += 0.01f)
            {
                float v = t.Sample(at).X - last; last += v; True(v >= -0.0001f, "never back");
                True(MathF.Abs(v - speed) < 0.03f, $"no jerk at {at}: {v - speed}"); if (v > speed + 0.0005f != rising && MathF.Abs(v - speed) > 0.0005f) { rising = !rising; turns++; } speed = v;
            }
            Near(10f, last, 0.01f); True(speed < 0.01f, "at rest"); True(turns <= 1, $"{turns} changes");
        });
        test("turning back keeps the speed for a moment instead of stopping dead", () =>
        {
            var p = Player(); p.Draw(); Run(p, 1.5f); float a = p.Current.X; p.Update(0.005f); float up = p.Current.X - a; p.PutAway(); a = p.Current.X; p.Update(0.005f);
            Near(up, p.Current.X - a, 0.02f);
        });
        test("player starts hidden with no arm weight", () =>
        {
            var p = Player();
            True(p.Phase == PosePhase.Hidden, "hidden"); True(!p.DeviceVisible, "no device"); Near(0f, p.Current.Weight);
        });
        test("draw reaches the belt before the device shows", () =>
        {
            var p = Player(); p.Draw(); Run(p, 0.9f);
            True(p.Phase == PosePhase.Drawing, "drawing"); True(!p.DeviceVisible, "device not yet"); Near(-9f, p.Current.X, 0.15f);
            Run(p, 0.2f); True(p.DeviceVisible, "device in hand");
        });
        test("draw ends in the hold", () => { var p = Holding(); True(p.Phase == PosePhase.Holding, "holding"); Run(p, 0.4f); Near(5f, p.Current.X, 0.01f); True(p.DeviceVisible, "visible"); });
        test("put away lets go at the belt and ends hidden", () =>
        {
            var p = Holding(); p.PutAway(); Run(p, 0.9f);
            True(p.DeviceVisible, "still in hand"); Run(p, 0.2f); True(!p.DeviceVisible, "let go");
            Run(p, 0.6f); True(p.Phase == PosePhase.Hidden, "hidden"); Near(0f, p.Current.Weight);
        });
        test("put away in a hurry is faster, also when it was already on its way", () =>
        {
            var p = Holding(); p.PutAway(2f); Run(p, 0.6f); True(!p.DeviceVisible, "let go"); Run(p, 0.35f); True(p.Phase == PosePhase.Hidden, "hidden");
            var q = Holding(); q.PutAway(); Run(q, 0.4f); q.PutAway(2f); Run(q, 0.4f); True(!q.DeviceVisible, "hurried along");
            var r = Holding(); r.PutAway(2f); Run(r, 2f); r.Draw(); Run(r, 4f); r.PutAway(); Run(r, 0.6f); True(r.DeviceVisible, "calm again next time");
        });
        test("draw while drawing or holding does nothing", () =>
        {
            var p = Player(); p.Draw(); Run(p, 1.5f); float x = p.Current.X; p.Draw(); p.Update(0f); Near(x, p.Current.X);
            var h = Holding(); h.Draw(); True(h.Phase == PosePhase.Holding, "holding");
        });
        test("one-handed, it goes to the belt without coming nearer to the gun", () =>
        {
            Pose P(float x, float y, float z) => At(x) with { Y = y, Z = z };
            Pose hold = P(0f, -0.085f, 0.265f), raise = P(-0.012f, -0.155f, 0.272f), join = P(-0.05f, -0.29f, 0.27f), belt = P(-0.09f, -0.47f, 0.2f), side = P(-0.085f, -0.14f, 0.34f);
            var way = new PoseTimeline([new(0f, hold, Ease.Linear), new(0.4f, raise, Ease.Flow), new(0.8f, join, Ease.Flow), new(1.25f, belt, Ease.Flow)]);
            Pose last = SidePath.At(way.Sample(0f), hold, belt, side);
            Near(side.X, last.X); Near(side.Y, last.Y); Near(side.Z, last.Z);
            for (float t = 0.01f; t <= 1.25f; t += 0.01f)
            {
                Pose p = SidePath.At(way.Sample(t), hold, belt, side);
                True(p.X <= side.X + 0.001f, $"not to the right at {t}"); True(p.Y <= last.Y + 0.0001f, $"only down at {t}");
                True(last.Y - p.Y < 0.012f, $"no jump at {t}");
                last = p;
            }
            Near(belt.X, last.X, 0.002f); Near(belt.Y, last.Y, 0.002f); Near(belt.Z, last.Z, 0.002f);
        });
        test("turning back on the way up goes on from the same height", () =>
        {
            for (float t = 0.3f; t < 3f; t += 0.1f)
            {
                var p = Player(); p.Draw(); Run(p, t);
                if (p.Phase != PosePhase.Drawing || !p.DeviceVisible) continue;
                float before = p.Current.X, highest = before;
                p.PutAway();
                for (int i = 0; i < 400 && p.DeviceVisible; i++) { p.Update(0.005f); highest = Math.Max(highest, p.Current.X); }
                True(highest <= before + 1.2f, $"from {t:F1} s it rose from {before:F2} to {highest:F2}");
            }
        });
        test("put away later: it stays where it is for that long, and then goes the same way", () =>
        {
            PosePlayer p = Calm(), usual = Calm(); p.PutAway(2f, 0.2f); usual.PutAway(2f); float hold = p.Current.X; Run(p, 0.09f); Near(hold, p.Current.X, 0.001f); Run(p, 0.01f);
            for (int i = 0; i < 30; i++) { Near(usual.Current.X, p.Current.X, 0.1f); Run(p, 0.01f); Run(usual, 0.01f); }
            var up = Player(); up.Draw(); Run(up, 0.6f); up.PutAway(1f, 0.2f); Run(up, 1.8f); True(up.Phase == PosePhase.Hidden, "stuck");
        });
        test("put away while hidden does nothing", () => { var p = Player(); p.PutAway(); True(p.Phase == PosePhase.Hidden, "hidden"); });
        test("no jump when interrupted", () =>
        {
            foreach (float at in new[] { 0.3f, 0.95f, 1.2f, 1.9f })
            {
                var p = Player(); p.Draw(); Run(p, at); float x = p.Current.X;
                p.PutAway(); p.Update(0.001f); Near(x, p.Current.X, 0.2f);
                Run(p, 0.3f); x = p.Current.X; p.Draw(); p.Update(0.001f); Near(x, p.Current.X, 0.2f);
            }
            var a = Holding(); a.PutAway(); a.Update(0.001f); Near(5f, a.Current.X, 0.2f);
        });
        test("cancelling a reach never shows the device", () =>
        {
            var p = Player(); p.Draw(); Run(p, 0.5f); p.PutAway();
            for (int i = 0; i < 200; i++) { p.Update(0.01f); True(!p.DeviceVisible, "never visible"); }
            True(p.Phase == PosePhase.Hidden, "hidden");
        });
        test("drawing again with the device still in hand goes straight to the hold", () =>
        {
            var p = Holding(); p.PutAway(); Run(p, 0.5f); p.Draw(); True(p.DeviceVisible, "kept"); Run(p, 0.5f);
            True(p.Phase == PosePhase.Holding, "holding"); Run(p, 0.4f); Near(5f, p.Current.X, 0.01f);
        });
        test("cancel hides at once", () => { var p = Holding(); p.Cancel(); True(p.Phase == PosePhase.Hidden, "hidden"); True(!p.DeviceVisible, "gone"); Near(0f, p.Current.Weight); });
    }
}
