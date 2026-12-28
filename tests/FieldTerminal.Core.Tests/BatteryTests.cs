using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using FieldTerminal.Core;

/// <summary>The movements of changing a battery and of looking the PDA over. Those of the change are JoelHauser's, like the movement.</summary>
static class BatteryTests
{
    private static void True(bool value, string what) { if (!value) throw new Exception($"not true: {what}"); }
    private static void Eq<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"expected {expected}, got {actual}"); }
    private static void Near(float expected, float actual, float by) { if (Math.Abs(expected - actual) > by) throw new Exception($"expected {expected}, got {actual}"); }

    private static readonly BatteryShape[] Shapes = [BatteryShape.Cells, BatteryShape.Green, BatteryShape.Pack];
    private static IEnumerable<(BatteryShape? Old, BatteryShape New)> Pairs => new BatteryShape?[] { null, BatteryShape.Cells, BatteryShape.Green, BatteryShape.Pack }.SelectMany(o => Shapes.Select(n => (o, n)));
    private static BatteryPart[] Parts(in ChangeState s) => [s.Old1, s.Old2, s.New1, s.New2];

    /// <summary>About where the right wrist is from the eyes, at the battery and on its way.</summary>
    private static System.Numerics.Vector3 Wrist(in ChangeState s) => System.Numerics.Vector3.Lerp(new(s.X + 0.184f, s.Y - 0.032f, s.Z + 0.257f), new(s.Arm.X, s.Arm.Y, s.Arm.Z), s.Free);

    public static void Run(Action<string, Action> test)
    {
        test("a path goes through its keys without a jump in place, speed or acceleration, and rests only where it was asked to", () =>
        {
            var p = new FlowPath().To(0f, 0f).By(0.4f, 1f).By(0.7f, 0.2f).To(1.2f, 2f).Wait(1.5f).By(1.8f, 1f).To(2.4f, 0f);
            Near(1f, p.At(0.4f), 1e-5f); Near(0.2f, p.At(0.7f), 1e-5f); Near(2f, p.At(1.35f), 1e-5f); Eq(0f, p.At(-1f)); Eq(0f, p.At(9f));
            const double H = 0.004; double Pull(double t) => (p.At((float)(t + H)) - 2.0 * p.At((float)t) + p.At((float)(t - H))) / H / H;
            foreach (float key in new[] { 0.4f, 0.7f, 1.2f, 1.5f, 1.8f }) if (Math.Abs(Pull(key - 0.005) - Pull(key + 0.005)) > 8) throw new Exception($"the acceleration jumps at {key}: {Pull(key - 0.005):F1} to {Pull(key + 0.005):F1}");
            Near(0f, (p.At(1.21f) - p.At(1.19f)) / 0.02f, 0.1f); Eq(true, Math.Abs(p.At(1.81f) - p.At(1.79f)) / 0.02f > 1f);
        });
        test("a battery change of every kind never jumps, and puts the battery in once", () =>
        {
            foreach ((BatteryShape? old, BatteryShape fresh) in Pairs)
            {
                var c = new BatteryChange(); c.Start(old, fresh); int swaps = 0, steps = 0; var heard = new List<ChangeCue>(); ChangeState last = c.Now;
                while (c.IsOn && steps++ < 2000)
                {
                    if (c.Step(1f / 120f)) { swaps++; Eq(1f, c.Now.Turn); Eq(1f, c.Now.Cover); }
                    heard.AddRange(c.Heard.Select(h => h.Cue));
                    ChangeState now = c.IsOn ? c.Now : c.At(c.Seconds);
                    System.Numerics.Vector3 moved = Wrist(now) - Wrist(last); float hand = Math.Abs(moved.X) + Math.Abs(moved.Y) + Math.Abs(moved.Z), case_ = Math.Abs(now.Look.X - last.Look.X) + Math.Abs(now.Look.Y - last.Look.Y) + Math.Abs(now.Look.Z - last.Look.Z);
                    if (hand > 0.022f || case_ > 0.009f || Math.Abs(now.Work - last.Work) > 0.035f && now.Look.Y > -0.25f || Math.Abs(now.Cover - last.Cover) > 0.08f || Math.Abs(now.Yaw - last.Yaw) + Math.Abs(now.Pitch - last.Pitch) + Math.Abs(now.Roll - last.Roll) > 3f) throw new Exception($"{old} to {fresh}: it jumped");
                    foreach ((BatteryPart x, BatteryPart y) in Parts(last).Zip(Parts(now), (x, y) => (x, y)))
                        if (x.Seen && y.Seen) { if (Math.Abs(x.X - y.X) + Math.Abs(x.Y - y.Y) + Math.Abs(x.Z - y.Z) > 0.026f) throw new Exception($"{old} to {fresh}: a battery jumped"); }
                        else if (x.Seen != y.Seen && !(now.Free >= 1f && Wrist(now).Y < -0.40f)) throw new Exception($"{old} to {fresh}: a battery came or went in view");
                    last = now;
                }
                Eq(1, swaps); Eq(1, heard.Count(h => h == ChangeCue.Swap)); Eq(1, heard.Count(h => h == ChangeCue.Shut)); Eq(true, heard.IndexOf(ChangeCue.Shut) < heard.IndexOf(ChangeCue.Close)); Eq(old == null ? 0 : old == BatteryShape.Pack ? 1 : 2, heard.Count(h => h == ChangeCue.Out)); Eq(true, c.Seconds is > 5.5f and < 9f);
                Near(0f, Math.Abs(last.Turn) + last.Work + last.Cover + Math.Abs(last.Look.X) + Math.Abs(last.Look.Y) + Math.Abs(last.Look.Z) + Math.Abs(last.Look.Pitch) + Math.Abs(last.Look.Yaw), 1e-3f);
                Eq((true, 0f, 0f, 0f), (last.New1.Seen, last.New1.Y, last.New1.Z, last.New1.Yaw)); Eq(fresh != BatteryShape.Pack, last.New2.Seen); Eq(false, last.Old1.Seen);
            }
        });
        test("a battery change is one flow: the hand is never still for longer than a press, and starts and stops softly", () =>
        {
            foreach ((BatteryShape? old, BatteryShape fresh) in Pairs)
            {
                var c = new BatteryChange(); c.Start(old, fresh); const float H = 1f / 60f; float still = 0f, longest = 0f;
                System.Numerics.Vector3 At(float t) { ChangeState s = c.At(t); return Wrist(s); }
                for (float t = 1.05f; t < c.Seconds - 0.95f; t += H) // before and after, that hand holds the case
                {
                    ChangeState a = c.At(t), b = c.At(t + H);
                    bool rests = (At(t + H) - At(t)).Length() / H < 0.008f && Math.Abs(a.Yaw - b.Yaw) / H < 6f && Math.Abs(a.Gap - b.Gap) / H < 0.3f;
                    still = rests ? still + H : 0f; longest = Math.Max(longest, still);
                    float pull = (At(t + H) - 2f * At(t) + At(t - H)).Length() / H / H; if (pull > 30f) throw new Exception($"{old} to {fresh}: a jerk at {t:F2} s, {pull:F0} m/s²");
                }
                if (longest > 0.20f) throw new Exception($"{old} to {fresh}: still for {longest:F2} s");
            }
        });
        test("the arm on its way turns and bends only as far, and as fast, as a real one", () =>
        {
            foreach ((BatteryShape? old, BatteryShape fresh) in Pairs)
            {
                var c = new BatteryChange(); c.Start(old, fresh); const float H = 1f / 120f;
                for (float t = 0f; t < c.Seconds; t += H)
                {
                    ChangeState s = c.At(t), next = c.At(t + H); if (s.Free <= 0f) continue;
                    if (s.Free > 1.0001f || s.Arm.Turn is < -75f or > 97f || s.Arm.Bend is < -45f or > 45f || Math.Abs(s.Arm.Tilt) > 20f) throw new Exception($"{old} to {fresh}: at {t:F2} s {s.Free} {s.Arm}");
                    if (Math.Abs(next.Arm.Turn - s.Arm.Turn) / H > 250f || Math.Abs(next.Arm.Bend - s.Arm.Bend) / H > 150f) throw new Exception($"{old} to {fresh}: a twist at {t:F2} s");
                }
            }
        });
        test("the PDA is turned over only out of view", () =>
        {
            foreach ((BatteryShape? old, BatteryShape fresh) in Pairs)
            {
                var c = new BatteryChange(); c.Start(old, fresh);
                for (float t = 0f; t < c.Seconds; t += 1f / 120f)
                {
                    ChangeState s = c.At(t);
                    if (s.Turn is > 0.001f and < 0.999f || s.Turn < 1f && s.Work > 0.001f) True(s.Look.Y < -0.255f, $"{old} to {fresh}: to be seen at {t:F2} s: {s.Turn} {s.Work} at {s.Look.Y}");
                    if (s.Cover > 0f) True(s.Look.Y > -0.02f && s.Turn >= 1f, $"{old} to {fresh}: not up yet at {t:F2} s");
                }
            }
        });
        test("with free look it is turned over below what the camera sees, and without it nothing changes", () =>
        {
            float most = 0f;
            foreach (float fov in new[] { 50f, 65f, 75f }) foreach (float high in new[] { -0.045f, 0f, 0.045f })
            {
                Vector3 place = new(0f, -0.032f + high + BatteryChange.Under.Y, 0.245f + BatteryChange.Under.Z); float before = -1f, edge = fov * MathF.PI / 360f;
                if (high <= 0f) True(BatteryChange.GoesBack(place, Quaternion.Identity, fov) < 3f, $"{fov}: {BatteryChange.GoesBack(place, Quaternion.Identity, fov)} degrees without free look");
                // As far as the game lets the head turn: 40 degrees to the side, 50 down. Then some.
                foreach (float side in new[] { 0f, 20f, 40f, -40f })
                {
                    before = -1f;
                    for (float down = -20f; down <= 55f; down += 1f)
                    {
                        Quaternion gaze = Quaternion.CreateFromYawPitchRoll(side * MathF.PI / 180f, down * MathF.PI / 180f, 0f); float back = BatteryChange.GoesBack(place, gaze, fov); most = Math.Max(most, back);
                        if (before >= 0f) True(Math.Abs(back - before) < 4f, $"{fov} {side} {down}: jumps from {before} to {back}"); before = back;
                        foreach (float x in new[] { -0.1175f, 0.1175f }) for (float turn = 0f; turn < 6.3f; turn += 0.3f)
                        {
                            // Every point of its edges, however it is turned over there.
                            Vector3 p = Vector3.Transform(place + new Vector3(x, 0.074f * MathF.Cos(turn), 0.074f * MathF.Sin(turn)), Quaternion.CreateFromAxisAngle(Vector3.UnitX, back * MathF.PI / 180f)), seen = Vector3.Transform(p, Quaternion.Inverse(gaze));
                            True(seen.Z < 0f || seen.Y < -seen.Z * MathF.Tan(edge), $"fov {fov}, {side} to the side, {down} down, back {back}: seen at {seen}");
                        }
                    }
                }
            }
            True(most is > 30f and < 90f, $"goes back by {most}");
            foreach ((BatteryShape? old, BatteryShape fresh) in Pairs)
            {
                var c = new BatteryChange(); c.Start(old, fresh);
                for (float t = 0f; t < c.Seconds; t += 1f / 120f) { ChangeState s = c.At(t); if (s.Turn is > 0.001f and < 0.999f) True(BatteryChange.WentBack(s.Down) > 0.99f, $"{t:F2} s: {s.Down}"); if (s.Cover > 0f) True(s.Down == 0f, "down at the battery"); }
            }
            Console.WriteLine($"  (goes back by up to {most:F0} degrees)");
        });
        test("two cells leave their places one after the other", () =>
        {
            foreach (BatteryShape old in new[] { BatteryShape.Cells, BatteryShape.Green })
            {
                var c = new BatteryChange(); c.Start(old, BatteryShape.Pack); float outer = -1f, inner = -1f;
                for (float t = 0f; t < c.Seconds; t += 1f / 240f)
                {
                    ChangeState s = c.At(t);
                    if (outer < 0f && s.Old2.Seen && s.Old2.Z < -0.004f) outer = t;
                    if (inner < 0f && s.Old1.Seen && s.Old1.Z < -0.004f) inner = t;
                }
                True(outer > 0f && inner - outer > 0.4f, $"{old}: outer at {outer:F2}, inner at {inner:F2}");
            }
        });
        test("the cover moves only under the fingertips, and nothing held goes into the case", () =>
        {
            foreach ((BatteryShape? old, BatteryShape fresh) in Pairs)
            {
                var c = new BatteryChange(); c.Start(old, fresh); ChangeState last = c.At(0f);
                for (float t = 0f; t < c.Seconds; t += 1f / 240f)
                {
                    ChangeState s = c.At(t);
                    if (s.Cover != last.Cover) { Near(0f, s.Z, 0.0015f); Near(-BatteryChange.CoverSlide * s.Cover, s.Y, 0.0015f); }
                    foreach (BatteryPart p in Parts(s)) if (p.Seen && p.Held && p.Y > -0.02f && p.Z > 0.0025f) throw new Exception($"{old} to {fresh}: a battery is {p.Z * 1000f:F1} mm too deep at {t:F2} s");
                    last = s;
                }
            }
        });
        test("interrupted before the new battery is in, the old one goes back; afterwards the change is finished", () =>
        {
            foreach (float at in new[] { 0.3f, 1.8f, 3f, 4.1f })
            {
                var c = new BatteryChange(); c.Start(BatteryShape.Green, BatteryShape.Pack); bool swapped = false; ChangeState last = default;
                for (float t = 0; t < at; t += 1f / 120f) swapped |= c.Step(1f / 120f);
                c.End(3f);
                for (int i = 0; i < 600 && c.IsOn; i++) { last = c.Now; swapped |= c.Step(1f / 120f); }
                Eq(false, swapped); Eq(false, c.IsOn); Eq((true, 0f), (last.Old1.Seen, last.Old1.Y)); Eq(false, last.New1.Seen);
            }
            var d = new BatteryChange(); d.Start(BatteryShape.Green, BatteryShape.Green); int n = 0; while (!d.Step(1f / 60f)) n++;
            d.End(3f); int rest = 0; while (d.IsOn) { Eq(false, d.Step(1f / 60f)); rest++; }
            Eq(true, rest < 70 && n > 200);
        });
        test("looking the PDA over shows the back for a moment and comes back by itself, without a jump", () =>
        {
            static float[] Moving(Pose p) => [p.X, p.Y, p.Z, p.Pitch * 0.001f, p.Yaw * 0.001f, p.Roll * 0.001f, p.HandAngle * 0.05f];
            void Go(LookOver l, ref Pose was, ref int sounds)
            {
                if (l.Step(1f / 120f) != null) sounds++;
                foreach (var (x, y) in Moving(was).Zip(Moving(l.Now))) if (Math.Abs(x - y) > 0.006f) throw new Exception($"it jumped by {Math.Abs(x - y)}");
                was = l.Now;
            }
            var c = new LookOver(); Pose at = default; int heard = 0, steps = 0; bool freed = false; c.Start(); Eq(false, c.FreesRight);
            for (int i = 0; i < 660; i++) Go(c, ref at, ref heard);
            Eq((true, 1f, true), (c.IsOn, c.Now.HandAngle, c.FreesRight));
            while (c.IsOn && steps++ < 1200) { Go(c, ref at, ref heard); freed = c.FreesRight; }
            Eq(true, steps is > 240 and < 360); Eq(2, heard); Eq(false, freed); Eq(default, c.Now);
            for (float end = 0.2f; end < 5.2f; end += 0.35f)
            {
                var e = new LookOver(); Pose was = default; e.Start(); for (float t = 0; t < end; t += 1f / 120f) Go(e, ref was, ref heard);
                e.End(1f); steps = 0; while (e.IsOn && steps++ < 600) Go(e, ref was, ref heard); True(steps < 400, $"{steps} steps");
            }
        });
        test("turning, the PDA stays behind further the faster the turn is, without a hard stop, at any frame rate", () =>
        {
            float Behind(float speed, float fps) { float a = 0f; for (int i = 0; i < fps * 2f; i++) a = ViewLag.Step(a + speed / fps, 1f / fps); return a; }
            float last = 0f; foreach (float speed in new[] { 20f, 50f, 100f, 200f, 400f, 800f, 1600f }) { float a = Behind(speed, 100f); True(a > last * 1.15f && a < 12f, $"{speed}: {a} after {last}"); last = a; }
            True(Behind(100f, 100f) is > 2f and < 4f, "a usual turn feels as before"); Near(Behind(300f, 60f), Behind(300f, 144f), 1f); Eq(5f, ViewLag.Step(5f, 0f));
        });
        test("the thumb switches the PDA off with one quick press, and it starts again next time", () =>
        {
            int Go(ScreenPower p, float seconds, bool reach = true, float starts = 2f) { int n = 0; for (int i = 0; i < seconds * 60; i++) if (p.Step(1f / 60f, reach, true, starts)) n++; return n; }
            var p = new ScreenPower(); Go(p, 4f); Eq(ScreenShows.Page, p.Shows);
            p.SwitchOff(); Eq(0, Go(p, 0.15f)); Eq(ScreenShows.Page, p.Shows); Eq(1, Go(p, 0.10f)); Eq((ScreenShows.Dark, true), (p.Shows, p.IsSwitchingOff)); Eq(0, Go(p, 1f)); Eq((ScreenShows.Dark, false, 0f), (p.Shows, p.IsSwitchingOff, p.Press));
            p.Off(); Go(p, 0.5f); Eq(ScreenShows.Page, p.Shows);
            p.SwitchOff(); Go(p, 0.05f); p.Off(); Eq(false, p.IsSwitchingOff); Go(p, 0.5f); Eq(ScreenShows.Page, p.Shows); // taken out again meanwhile
        });
        test("the start-up screen stays as long as chosen", () =>
        {
            foreach (float wanted in new[] { 0f, 0.5f, 2.2f, 10f })
            {
                var p = new ScreenPower(); int i = 0, starts = 0; while (p.Shows != ScreenShows.Page && i++ < 1200) { p.Step(1f / 60f, true, true, wanted); if (p.Shows == ScreenShows.Starting) starts++; }
                Near(wanted, starts / 60f, 0.05f);
            }
        });
    }
}
