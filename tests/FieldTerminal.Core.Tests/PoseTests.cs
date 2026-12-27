using FieldTerminal.Core;

internal static class PoseTests
{
    private static Pose At(float x, float grip = 1f, float weight = 1f, float belt = 0f) =>
        new(X: x, Y: 0f, Z: 0f, Pitch: 0f, Yaw: 0f, Roll: 0f, HandAngle: 0f, Grip: grip, Weight: weight, Belt: belt);

    private static void Near(float expected, float actual, float within = 0.001f)
    {
        if (float.IsNaN(actual) || Math.Abs(expected - actual) > within) throw new Exception($"expected {expected}, got {actual}");
    }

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
        hold: At(5f), aim: At(9f), grabTime: 1f, releaseTime: 1f, aimSeconds: 0.5f);

    private static PosePlayer Holding() { var p = Player(); p.Draw(); Run(p, 2.5f); return p; }

    private static void Run(PosePlayer p, float seconds, bool aiming = false)
    {
        for (int i = 0; i < (int)Math.Round(seconds * 100f); i++) p.Update(0.01f, aiming);
    }

    public static void Run(Action<string, Action> test)
    {
        test("pose lerp blends every field", () =>
        {
            var a = new Pose(0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
            var b = new Pose(2, 4, 6, 8, 10, 12, 14, 16, 18, 20);
            if (Pose.Lerp(a, b, 0.5f) != new Pose(1, 2, 3, 4, 5, 6, 7, 8, 9, 10)) throw new Exception(Pose.Lerp(a, b, 0.5f).ToString());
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
        test("draw ends in the hold", () => { var p = Holding(); True(p.Phase == PosePhase.Holding, "holding"); Near(5f, p.Current.X); True(p.DeviceVisible, "visible"); });
        test("aiming blends to the aim pose and back", () =>
        {
            var p = Holding();
            Run(p, 0.25f, aiming: true); Near(7f, p.Current.X, 0.1f);
            Run(p, 0.4f, aiming: true); Near(9f, p.Current.X);
            Run(p, 0.6f); Near(5f, p.Current.X);
        });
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
        test("the hand waits at the belt while a weapon is still being put away", () =>
        {
            var p = Player(); p.Draw();
            for (int i = 0; i < 200; i++) p.Update(0.01f, false, handsFull: true);
            True(p.Phase == PosePhase.Drawing && !p.DeviceVisible && p.Waits, "waits");
            Run(p, 0.2f); True(p.DeviceVisible && !p.Waits, "takes it at once afterwards");
            var q = Player(); q.Draw(); q.Update(0.3f, false, handsFull: true); True(!q.Waits, "still on its way"); q.Cancel(); True(!q.Waits, "cancelled");
        });
        test("draw while drawing or holding does nothing", () =>
        {
            var p = Player(); p.Draw(); Run(p, 1.5f); float x = p.Current.X; p.Draw(); p.Update(0f, false); Near(x, p.Current.X);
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
        test("put away while hidden does nothing", () => { var p = Player(); p.PutAway(); True(p.Phase == PosePhase.Hidden, "hidden"); });
        test("no jump when interrupted", () =>
        {
            foreach (float at in new[] { 0.3f, 0.95f, 1.2f, 1.9f })
            {
                var p = Player(); p.Draw(); Run(p, at); float x = p.Current.X;
                p.PutAway(); p.Update(0.001f, false); Near(x, p.Current.X, 0.2f);
                Run(p, 0.3f); x = p.Current.X; p.Draw(); p.Update(0.001f, false); Near(x, p.Current.X, 0.2f);
            }
            var a = Holding(); Run(a, 1f, aiming: true); a.PutAway(); a.Update(0.001f, true); Near(9f, a.Current.X, 0.2f);
        });
        test("cancelling a reach never shows the device", () =>
        {
            var p = Player(); p.Draw(); Run(p, 0.5f); p.PutAway();
            for (int i = 0; i < 200; i++) { p.Update(0.01f, false); True(!p.DeviceVisible, "never visible"); }
            True(p.Phase == PosePhase.Hidden, "hidden");
        });
        test("drawing again with the device still in hand goes straight to the hold", () =>
        {
            var p = Holding(); p.PutAway(); Run(p, 0.5f); p.Draw(); True(p.DeviceVisible, "kept"); Run(p, 0.5f);
            True(p.Phase == PosePhase.Holding, "holding"); Near(5f, p.Current.X);
        });
        var onBelt = new Pose(-0.09f, -0.47f, 0.20f, 62f, 8f, 6f, 0f, 1f, 1f, 1f);
        test("belt: level view changes nothing", () =>
        {
            float top = BeltReach.TopAngle(onBelt, 0.235f, 0.150f, 0.022f);
            foreach (float view in new[] { 50f, 65f, 75f }) Near(0f, BeltReach.Turn(top, 0f, view));
            Near(0f, BeltReach.Turn(top, -60f, 75f)); Near(0f, BeltReach.Aside(0f));
        });
        test("belt: never in view, however far down the player looks", () =>
        {
            float top = BeltReach.TopAngle(onBelt, 0.235f, 0.150f, 0.022f);
            foreach (float view in new[] { 50f, 65f, 75f, 90f })
                for (float down = -90f; down <= 90f; down += 1f)
                    foreach (Pose p in new[] { onBelt, onBelt with { Y = -0.49f } })
                        foreach (var (_, y, z) in BeltReach.Corners(p, 0.235f, 0.150f, 0.022f))
                        {
                            float below = BeltReach.Angle(y, z) + BeltReach.Turn(top, down, view) - down; // from the middle of the picture
                            True(below > view / 2f + 4f && below < 360f - view / 2f - 4f, $"looking {down} down, view {view}: {below:F0}");
                        }
        });
        test("belt: moves back without a jump", () =>
        {
            float top = BeltReach.TopAngle(onBelt, 0.235f, 0.150f, 0.022f), before = 0f, aside = 0f;
            for (float down = 0f; down <= 90f; down += 1f)
            {
                float turn = BeltReach.Turn(top, down, 65f), left = BeltReach.Aside(turn);
                True(turn >= before && turn - before < 1.01f && left >= aside && left - aside < 0.006f, $"at {down}: {turn}, {left}");
                before = turn; aside = left;
            }
        });
        test("cancel hides at once", () => { var p = Holding(); p.Cancel(); True(p.Phase == PosePhase.Hidden, "hidden"); True(!p.DeviceVisible, "gone"); Near(0f, p.Current.Weight); });
    }
}
