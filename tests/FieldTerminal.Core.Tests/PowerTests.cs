using FieldTerminal.Core;

internal static class PowerTests
{
    private const float Dt = 0.01f;

    private static void True(bool value, string what) { if (!value) throw new Exception($"not true: {what}"); }
    private static void Same<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"expected {expected}, got {actual}"); }

    /// <summary>Runs until the button is down. Returns the seconds it took, or -1.</summary>
    private static float UntilDown(ButtonPress p, float most = 3f, bool keep = false)
    {
        for (float t = Dt; t <= most; t += Dt) if (p.Update(Dt, keep)) return t;
        return -1f;
    }

    private static int Run(PowerSwitch p, float seconds, bool wanted, bool inReach = true, float speed = 1f)
    {
        int presses = 0;
        for (int i = 0; i < (int)MathF.Round(seconds / Dt); i++) if (p.Update(Dt, wanted, inReach, speed)) presses++;
        return presses;
    }

    private static float Turn(Pose p) => MathF.Sqrt(p.Pitch * p.Pitch + p.Yaw * p.Yaw + p.Roll * p.Roll);
    private static float Place(Pose p) => MathF.Sqrt(p.X * p.X + p.Y * p.Y + p.Z * p.Z);
    private static float LengthOf(InspectWay way) { var m = new InspectMotion(3); m.Start(way); return m.Length * 0.92f; }

    public static void Run(Action<string, Action> test)
    {
        test("turning, the PDA stays behind further the faster the turn is, without a hard stop, at any frame rate", () =>
        {
            float Behind(float speed, float fps) { float a = 0f; for (int i = 0; i < fps * 2f; i++) a = ViewLag.Step(a + speed / fps, 1f / fps); return a; }
            float last = 0f; foreach (float speed in new[] { 20f, 50f, 100f, 200f, 400f, 800f, 1600f }) { float a = Behind(speed, 100f); True(a > last * 1.15f && a < 12f, $"{speed}: {a} after {last}"); last = a; }
            True(Behind(100f, 100f) is > 2f and < 4f, "a usual turn feels as before"); True(MathF.Abs(Behind(300f, 60f) - Behind(300f, 144f)) < 1f && ViewLag.Step(5f, 0f) == 5f, "the same at any frame rate");
        });
        test("every key of every device is pressed for something", () =>
        {
            foreach (PdaUnit kind in Enum.GetValues(typeof(PdaUnit)))
            {
                DeviceUnit unit = DeviceUnit.Of(kind);
                var used = new HashSet<int>();
                foreach (Deed deed in Enum.GetValues(typeof(Deed))) used.Add(unit.Button(deed).Key);
                for (int i = 0; i < unit.Keys.Count; i++) True(used.Contains(i), $"{kind}: {unit.Keys[i].Part}");
                foreach (DeviceKey key in unit.Keys) True(key.Over.Length is 1 or 5 && key.On.Length == key.Over.Length && key.Left == key.X < 0f, $"{kind}: {key.Part}");
            }
            DeviceUnit console = DeviceUnit.Of(PdaUnit.HandheldConsole);
            Same("TouchRight", console.Keys[console.Steers].Part);
            Same("Cross", console.Keys[console.Button(Deed.Left).Key].Part); Same(ThumbSpot.Left, console.Button(Deed.Left).Spot);
            Same("KeyMenu", DeviceUnit.Pda.Keys[DeviceUnit.Pda.Button(Deed.Settings).Key].Part);
        });
        test("the thumb goes to a key beside the pad and presses only that", () =>
        {
            var p = new PadThumb(); p.Use(3, -1); p.Start(ThumbSpot.Ok, 1);
            float t = 0f; while (!p.Update(Dt) && t < 1f) t += Dt;
            True(t < 0.35f, $"down after {t}"); Same(1f, p.At(1)); True(p.AtPad < 0.001f && p.At(0) == 0f && p.Depth > 0.6f, "only that one");
            // From there to the pad and to another key: smooth, and nothing is pressed on the way.
            p.Start(ThumbSpot.Up); float at = p.At(1), other = 0f, down = -1f;
            for (int i = 0; i < 300; i++)
            {
                if (i == 60) p.Start(ThumbSpot.Ok, 2);
                if (p.Update(Dt) && down < 0f) { down = i; True(p.AtPad > 0.94f, "on the pad"); }
                True(MathF.Abs(p.At(1) - at) < 0.12f && MathF.Abs(p.At(2) - other) < 0.12f, $"smooth at {i}"); (at, other) = (p.At(1), p.At(2));
                True(p.Depth < 0.05f || p.AtPad > 0.9f || p.At(1) > 0.9f || p.At(2) > 0.9f, $"up between the keys at {i}");
            }
            True(down is > 0f and < 45f, $"pad after {down}"); True(p.IsIdle, "at rest");
        });
        test("the mouse takes the thumb to what it steers on", () =>
        {
            var p = new PadThumb(); p.Use(3, 2); p.Steer(1f, 0f); for (int i = 0; i < 40; i++) p.Update(Dt);
            True(p.At(2) > 0.99f && p.X > 0.3f, "over the touch pad"); p.Start(ThumbSpot.Ok, 0); p.Steer(1f, 0f); Same(0, p.Key);
            for (int i = 0; i < 40; i++) p.Update(Dt, true); True(p.IsDown && p.At(0) > 0.99f, "a press goes first"); p.Steer(0f, 0f); p.Update(Dt); Same(0, p.Key);
        });
        test("on the TP-9M2 the arrows and OK are keys, and the rest is done on its touch pad", () =>
        {
            DeviceUnit v2 = DeviceUnit.Rugged; Same("Touch", v2.Keys[v2.Steers].Part); Same(v2.Steers, v2.Swipes);
            foreach (Deed deed in Enum.GetValues(typeof(Deed))) Same(deed is Deed.Ok or Deed.Up or Deed.Down or Deed.Left or Deed.Right ? -1 : v2.Swipes, v2.Button(deed).Key);
            Same(ThumbSpot.Up, v2.Button(Deed.ScrollUp).Spot); Same(ThumbSpot.Left, v2.Button(Deed.Back).Spot); Same(ThumbSpot.Ok, v2.Button(Deed.Camera).Spot);
        });
        test("a swipe lands on the other side, counts at once, and crosses the touch pad before it lifts", () =>
        {
            foreach (var (spot, x, y) in new[] { (ThumbSpot.Up, 0f, 1f), (ThumbSpot.Down, 0f, -1f), (ThumbSpot.Left, -1f, 0f), (ThumbSpot.Right, 1f, 0f) })
            {
                var p = new PadThumb(); p.Use(1, 0, 0); p.Start(spot, 0); int downs = 0; float at = 0f, from = 0f, to = -1f;
                for (int i = 1; i <= 120; i++) { if (p.Update(Dt)) { downs++; at = i * Dt; from = p.X * x + p.Y * y; } if (p.IsDown) to = p.X * x + p.Y * y; }
                True(downs == 1 && at < 0.5f, $"{spot}: {downs} at {at}"); True(from < -0.5f && to > 0.6f, $"{spot} from {from} to {to}");
                for (int i = 0; i < 300; i++) p.Update(Dt); True(p.IsIdle, "at rest");
            }
        });
        test("held on the touch pad the thumb goes along with the mouse, and a tap stays where it is", () =>
        {
            var p = new PadThumb(); p.Use(1, 0, 0); p.StartHere(); while (!p.Update(Dt, true)) { }
            True(MathF.Abs(p.X) < 0.01f, "a tap"); for (int i = 0; i < 40; i++) { p.Steer(3f, 0f); p.Update(Dt, true); } True(p.IsDown && p.X > 0.4f, $"dragged to {p.X}");
            p.Steer(0f, 0f); for (int i = 0; i < 300; i++) p.Update(Dt); True(p.IsIdle && !p.IsDown, "at rest");
        });
        test("swipes one after the other never jump", () =>
        {
            var r = new Random(7); var p = new PadThumb(); p.Use(1, 0, 0); float[] last = new float[4], speed = new float[4];
            for (int i = 0; i < 20000; i++)
            {
                if (r.Next(60) == 0) p.Start((ThumbSpot)r.Next(1, 6), r.Next(3) == 0 ? -1 : 0); if (r.Next(200) == 0) p.Cancel(); if (r.Next(20) == 0) p.Steer((float)r.NextDouble() * 8f - 4f, (float)r.NextDouble() * 8f - 4f);
                p.Update(0.004f, r.Next(3) == 0); float[] now = [p.X, p.Y, p.Lift, p.Push];
                for (int k = 0; k < 4; k++) { float v = (now[k] - last[k]) / 0.004f; True(MathF.Abs(v) < 22f && MathF.Abs(v - speed[k]) < 6.5f, $"value {k} at speed {v} after {speed[k]}"); last[k] = now[k]; speed[k] = v; }
            }
        });
        test("a press reaches, goes down once and comes back to rest", () =>
        {
            var p = new ButtonPress(); p.Start(ThumbSpot.Ok);
            float t = UntilDown(p); True(t is > 0.2f and < 0.3f, $"down after {t}");
            True(p.Press >= 1f && p.Hover >= 1f && p.Depth >= 1f, "all the way down");
            True(UntilDown(p) < 0f, "only once"); True(p.IsIdle && p.Hover == 0f && p.Press == 0f, "at rest again");
        });
        test("the thumb and the button never jump", () =>
        {
            var p = new ButtonPress(); float h = 0f, d = 0f; ThumbSpot spot = p.Spot;
            for (int i = 0; i < 600; i++)
            {
                if (i == 0) p.Start(ThumbSpot.Left); if (i == 27) p.Start(ThumbSpot.Up); if (i == 60) p.Start(ThumbSpot.Down); if (i == 63) p.Cancel(); if (i == 200) p.Start(ThumbSpot.Right); if (i == 222) p.Cancel();
                p.Update(Dt);
                True(MathF.Abs(p.Hover - h) < 0.1f && MathF.Abs(p.Press - d) < 0.25f, $"smooth at {i}");
                if (p.Spot != spot) { True(p.Press < 0.001f, $"changes button only when up, at {i}"); spot = p.Spot; }
                h = p.Hover; d = p.Press;
            }
            True(p.IsIdle, "at rest");
        });
        test("the next press is quicker while the thumb is still over the pad", () =>
        {
            var p = new ButtonPress(); p.Start(ThumbSpot.Down); float first = UntilDown(p); p.Start(ThumbSpot.Down); float second = UntilDown(p);
            True(second > 0f && second < first, $"{second} is less than {first}");
        });
        test("a held key keeps the button down", () =>
        {
            var p = new ButtonPress(); p.Start(ThumbSpot.Down); UntilDown(p, keep: true);
            for (int i = 0; i < 100; i++) p.Update(Dt, true); True(p.IsDown, "still down"); p.Update(Dt); True(!p.IsDown, "let go");
        });
        test("a cancelled press never arrives", () =>
        {
            var p = new ButtonPress(); p.Start(ThumbSpot.Ok); for (int i = 0; i < 20; i++) p.Update(Dt); p.Cancel(); True(UntilDown(p) < 0f, "no press"); True(p.IsIdle, "at rest");
        });

        test("taking the PDA out presses the button once and starts the screen", () =>
        {
            var p = new PowerSwitch();
            True(Run(p, 1f, true, inReach: false) == 0 && p.State == ScreenState.Dark, "dark until the thumb can reach");
            True(Run(p, 0.3f, true) == 1 && p.State == ScreenState.Starting, "starting"); Run(p, PowerSwitch.StartSeconds, true); True(p.State == ScreenState.On, "on");
            True(Run(p, 5f, true) == 0 && p.State == ScreenState.On && p.Thumb.IsIdle, "stays on, thumb at rest");
        });
        test("putting it away presses once and the screen goes dark", () =>
        {
            var p = new PowerSwitch(); Run(p, 3f, true); True(Run(p, 0.35f, false) == 1 && p.State == ScreenState.Stopping, "stopping"); Run(p, 0.5f, false); True(p.State == ScreenState.Dark, "dark");
            True(Run(p, 3f, false) == 0, "no more presses");
        });
        test("turning back before the button is down leaves the screen as it was", () =>
        {
            var off = new PowerSwitch(); Run(off, 0.15f, true); True(Run(off, 2f, false) == 0 && off.State == ScreenState.Dark, "never lit");
            var on = new PowerSwitch(); Run(on, 3f, true); Run(on, 0.15f, false); True(Run(on, 2f, true) == 0 && on.State == ScreenState.On, "never dark");
        });
        test("turning back after the button was down presses it again", () =>
        {
            var p = new PowerSwitch(); Run(p, 3f, true); Run(p, 0.4f, false); True(!p.IsLit, "off"); True(Run(p, 3f, true) == 1 && p.State == ScreenState.On, "on again");
            var q = new PowerSwitch(); Run(q, 0.3f, true); True(q.State == ScreenState.Starting, "starting"); True(Run(q, 1f, false) == 1 && q.State == ScreenState.Dark, "off while it starts");
        });
        test("any quick changes of mind end in the state that is wanted", () =>
        {
            var r = new Random(5);
            for (int n = 0; n < 300; n++)
            {
                var p = new PowerSwitch(); bool wanted = false;
                for (int k = 0; k < 12; k++) { wanted = r.Next(2) == 0; Run(p, (float)r.NextDouble() * 0.9f, wanted, r.Next(4) > 0); }
                Run(p, 4f, wanted); True(p.State == (wanted ? ScreenState.On : ScreenState.Dark), $"run {n}"); True(p.Thumb.IsIdle, "thumb at rest");
            }
        });
        test("in a hurry the press is faster", () =>
        {
            var p = new PowerSwitch(); Run(p, 3f, true); True(Run(p, 0.16f, false, speed: 1.9f) == 1, "pressed");
        });
        test("a screen that stayed on is on at once, without a press", () => { var p = new PowerSwitch(); p.StayOn(); True(Run(p, 3f, true) == 0 && p.State == ScreenState.On, "on"); True(Run(p, 1f, false) == 1 && p.State == ScreenState.Dark, "off as always"); });
        test("the screen is ready almost as soon as the button is down", () => { var p = new PowerSwitch(); Run(p, ButtonPress.Reach + ButtonPress.Down + 0.17f, true); True(p.State == ScreenState.On, "on"); });
        test("the screen is dark before the PDA reaches the belt", () =>
        {
            foreach (float speed in new[] { 1f, 1.9f })
            {
                var p = new PowerSwitch(); Run(p, 3f, true); Run(p, DeviceTimes.Release / speed - 0.01f, false, speed: speed); True(p.State == ScreenState.Dark, $"dark at speed {speed}");
            }
        });
        test("the button is pressed while the PDA comes up, not after", () =>
            True(DeviceTimes.PowerFrom + ButtonPress.Reach + ButtonPress.Down < DeviceTimes.Drawn, "on before it has settled"));

        test("the pad goes down once for a press, calmly but not late", () =>
        {
            foreach (var spot in new[] { ThumbSpot.Ok, ThumbSpot.Up, ThumbSpot.Down, ThumbSpot.Left, ThumbSpot.Right })
            {
                var p = new PadThumb(); p.Start(spot); int downs = 0; float first = 0f, second = 0f;
                for (int i = 1; i <= 100; i++) if (p.Update(Dt)) { downs++; first = i * Dt; }
                True(downs == 1 && first is > 0.25f and < 0.5f, $"{spot}: {downs} at {first}");
                p.Start(spot); for (int i = 1; i <= 100 && second == 0f; i++) if (p.Update(Dt)) second = i * Dt;
                True(second is > 0.08f and < 0.36f && second < first, $"{spot} again after {second}");
                for (int i = 0; i < 400; i++) p.Update(Dt); True(p.IsIdle, "at rest");
            }
        });
        test("a key is answered at once: the thumb is there within a tenth of a second, and sooner when it is still over that arrow", () =>
        {
            foreach ((int keys, int key) in new[] { (0, -1), (8, 2) })
            foreach (var spot in new[] { ThumbSpot.Ok, ThumbSpot.Up, ThumbSpot.Down, ThumbSpot.Left, ThumbSpot.Right })
            {
                var p = new PadThumb(); p.Use(keys, -1);
                float Takes() { p.Start(spot, key, true); for (int i = 1; i < 60; i++) if (p.Update(Dt)) return i * Dt; return 9f; }
                float first = Takes(); True(first is > 0.05f and < 0.1f, $"{spot}: {first}");
                foreach (float wait in new[] { 0.1f, 0.3f, 0.8f }) { for (float t = 0f; t < wait; t += Dt) p.Update(Dt); float again = Takes(); True(again < 0.07f, $"{spot} again after {wait}: {again}"); }
                for (int i = 0; i < 400; i++) True(!p.Update(Dt), "a press too many"); True(p.IsIdle, "at rest");
            }
        });
        test("the thumb never jumps or jerks", () =>
        {
            var r = new Random(4); var p = new PadThumb(); float[] last = new float[4], speed = new float[4];
            for (int i = 0; i < 20000; i++)
            {
                if (r.Next(40) == 0) p.Start((ThumbSpot)r.Next(1, 6)); if (r.Next(150) == 0) p.Cancel(); if (r.Next(20) == 0) p.Steer((float)r.NextDouble() * 8f - 4f, (float)r.NextDouble() * 8f - 4f);
                p.Update(0.004f, r.Next(3) == 0);
                float[] now = [p.X, p.Y, p.Lift, p.Push];
                for (int k = 0; k < 4; k++)
                {
                    float v = (now[k] - last[k]) / 0.004f;
                    True(MathF.Abs(v) < 22f, $"value {k} at speed {v}"); True(MathF.Abs(v - speed[k]) < 6.5f, $"value {k} changes its speed by {v - speed[k]}");
                    last[k] = now[k]; speed[k] = v;
                }
            }
        });
        test("the pad does the same at any frame rate", () =>
        {
            float At(float dt) { var p = new PadThumb(); p.Start(ThumbSpot.Left); for (int i = 1; i < 1000; i++) if (p.Update(dt)) return i * dt; return -1f; }
            True(MathF.Abs(At(1f / 240f) - At(1f / 30f)) < 0.045f, $"{At(1f / 240f)} and {At(1f / 30f)}");
        });
        test("a held key keeps the pad down, a cancelled press never arrives", () =>
        {
            var p = new PadThumb(); p.Start(ThumbSpot.Down); for (int i = 0; i < 200; i++) p.Update(Dt, true); True(p.IsDown && p.Depth > 0.95f, "down"); for (int i = 0; i < 20; i++) p.Update(Dt); True(!p.IsDown && p.Depth == 0f, "let go");
            var q = new PadThumb(); q.Start(ThumbSpot.Ok); for (int i = 0; i < 20; i++) q.Update(Dt); q.Cancel(); for (int i = 0; i < 300; i++) True(!q.Update(Dt), "no press"); True(q.IsIdle, "at rest");
        });
        test("the mouse leans the thumb its way without pressing, and it comes back", () =>
        {
            var p = new PadThumb(); for (int i = 0; i < 100; i++) { p.Steer(3f, -3f); True(!p.Update(Dt), "no press"); } True(p.X > 0.3f && p.Y < -0.3f && p.Lift > 0.95f && p.Depth == 0f, $"{p.X} {p.Y} {p.Lift} {p.Depth}");
            p.Steer(0f, 0f); for (int i = 0; i < 400; i++) p.Update(Dt); True(p.IsIdle && MathF.Abs(p.X) < 0.01f, "at rest");
        });
        test("a click presses where the thumb is, and sooner than from its rest", () =>
        {
            var p = new PadThumb(); for (int i = 0; i < 100; i++) { p.Steer(3f, 0f); p.Update(Dt); } float x = p.X, t = 0f; p.StartHere(); while (!p.Update(Dt)) t += Dt;
            True(t < 0.16f, $"took {t}"); True(MathF.Abs(p.X - x) < 0.1f, $"moved from {x} to {p.X}");
        });
        test("the pointer stays on the screen and leans the thumb", () =>
        {
            var p = new ScreenPointer(400f, 280f); for (int i = 0; i < 50; i++) p.Move(40f, 0f, Dt); True(p.X == 397f && p.MovedX == 0f && p.LeanX > 1f && p.LeanY == 0f, $"{p.X} {p.LeanX}");
            float y = p.Y; p.Move(0f, 5f, Dt); True(p.Y == y - 5f, "up is up"); for (int i = 0; i < 100; i++) p.Move(0f, 0f, Dt); True(p.LeanX == 0f && p.LeanY == 0f, "at rest");
        });
        test("the PDA comes closer without a jerk, at any frame rate, and stops where the wheel wants it", () =>
        {
            float At(float dt) { var d = new HoldDistance(); for (int i = 0; i < 0.3f / dt; i++) d.Update(1f, dt); return d.Now; }
            True(MathF.Abs(At(1f / 240f) - At(1f / 30f)) < 0.02f, $"{At(1f / 240f)} and {At(1f / 30f)}");
            var p = new HoldDistance(); float last = 0f, speed = 0f, want = 0f; var r = new Random(2);
            for (int i = 0; i < 5000; i++)
            {
                if (r.Next(30) == 0) want = HoldDistance.Turned(want, r.Next(2) * 2 - 1, 0.2f);
                p.Update(want, 0.004f); float v = (p.Now - last) / 0.004f;
                True(p.Now is >= 0f and <= 1f && MathF.Abs(v - speed) < 0.6f, $"speed {speed} to {v}"); (last, speed) = (p.Now, v);
            }
            for (int i = 0; i < 1000; i++) p.Update(want, 0.004f); True(MathF.Abs(p.Now - want) < 0.001f, $"{p.Now} instead of {want}");
        });
        test("the wheel reaches both ends in even steps and goes no further", () =>
        {
            float w = 0f; for (int i = 0; i < 5; i++) { float n = HoldDistance.Turned(w, 1f, 0.2f); True(n > w, "closer"); w = n; }
            True(w == 1f && HoldDistance.Turned(w, 3f, 0.2f) == 1f && HoldDistance.Turned(0f, -1f, 0.2f) == 0f, $"{w}");
        });
        test("an idle screen is hardly drawn, a live one 30 times a second, and what the player does at once", () =>
        {
            foreach (float dt in new[] { 1f / 240f, 1f / 100f, 1f / 60f })
            {
                int Count(bool changed, bool live) { var r = new ScreenRefresh(); r.Step(false, false, dt); int n = 0; for (float t = 0f; t < 10f; t += dt) if (r.Step(changed, live, dt)) n++; return n; }
                True(Count(false, false) <= 20, $"idle {Count(false, false)}"); True(Count(false, true) is > 280 and < 305, $"live {Count(false, true)}");
                True(Count(true, false) is > 585 and < 755, $"moving {Count(true, false)}");
            }
            var q = new ScreenRefresh(); q.Step(false, false, 0.01f); for (int i = 0; i < 20; i++) q.Step(false, false, 0.01f); True(q.Step(true, false, 0.01f), "at once after a rest");
        });
        test("the last change always gets drawn, also when it comes between two pictures", () =>
        {
            var r = new ScreenRefresh(); r.Step(true, false, 0.004f); r.Step(true, false, 0.004f); bool drawn = false; for (int i = 0; i < 4; i++) drawn |= r.Step(false, false, 0.004f); True(drawn && r.IsFresh, "drawn");
        });
        test("tasks read again are the same until something in them changes", () =>
        {
            PdaTask T(double now, string map = "woods", string stage = "s") => new("1", "Name", "any", [new TaskObjective("Do it", now, 5, false, Maps: [map])], "trader", "Text", [stage]);
            True(TaskListBuilder.Same([T(1)], [T(1)]), "same"); True(!TaskListBuilder.Same([T(1)], [T(2)]), "progress"); True(!TaskListBuilder.Same([T(1)], [T(1, "customs")]), "map");
            True(!TaskListBuilder.Same([T(1)], [T(1, stage: "x")]), "stage"); True(!TaskListBuilder.Same([T(1)], []) && TaskListBuilder.Same([], []), "count");
        });
        test("turning leaves the PDA behind, it swings once past the middle and comes to rest, at any frame rate", () =>
        {
            (float Most, float Past, float End) Run(float dt)
            {
                var s = new TurnSway(); float most = 0f, past = 0f;
                for (float t = 0f; t < 3f; t += dt) { s.Update(t < 0.5f ? 180f : 0f, 0f, 0f, dt); most = MathF.Min(most, s.X); past = MathF.Max(past, s.X); }
                return (most, past, s.X);
            }
            var a = Run(1f / 240f); var b = Run(1f / 40f);
            True(a.Most is < -0.012f and > -0.03f && a.Past is > 0.0005f and < 0.006f && MathF.Abs(a.End) < 0.0002f, $"{a}"); True(MathF.Abs(a.Most - b.Most) < 0.0015f, $"{a} and {b}");
            var wild = new TurnSway(); var r = new Random(3); for (int i = 0; i < 20000; i++) { wild.Update(r.Next(-4000, 4000), r.Next(-4000, 4000), r.Next(-9, 9), 0.016f); True(MathF.Abs(wild.X) < 0.045f && MathF.Abs(wild.Roll) < 10f, $"{wild.X}"); }
        });
        test("walking is seen in the PDA, standing calms it, and nothing throws it out of view", () =>
        {
            const float dt = 1f / 60f; var c = new CarryMotion(); float low = 9f, high = -9f, aside = 0f, rest = 0f, back = 0f, on = 0f; Pose last = default;
            for (int i = 0; i < 900; i++)
            {
                bool walks = i is >= 120 and < 540; c.Update(new(0f, 0f, 0f, walks ? 3f : 0f, 0f, walks ? 0.75f : 0f, 0f, 0f), dt); Pose p = c.Now;
                if (i is > 240 and < 540) (low, high, aside) = (MathF.Min(low, p.Y), MathF.Max(high, p.Y), MathF.Max(aside, MathF.Abs(p.X)));
                if (i is >= 120 and < 160) back = MathF.Min(back, p.Z); if (i is >= 540 and < 580) on = MathF.Max(on, p.Z); if (i > 780) rest = MathF.Max(rest, MathF.Abs(p.X) + MathF.Abs(p.Y));
                if (i > 0) True(MathF.Abs(p.Y - last.Y) / dt < 0.35f && MathF.Abs(p.Roll - last.Roll) / dt < 40f, $"jumps at {i}"); last = p;
            }
            True(high - low > 0.012f && aside > 0.007f, $"walk {high - low} and {aside}"); True(back < -0.005f && on > 0.005f, $"setting off {back}, stopping {on}"); True(rest < 0.005f, $"standing {rest}");
            var r = new Random(5); for (int i = 0; i < 20000; i++) { c.Update(new(r.Next(-4000, 4000), r.Next(-4000, 4000), r.Next(-9, 9), r.Next(-9, 9), r.Next(-60, 60), 1f, 1f, r.NextSingle()), 0.016f); Pose p = c.Now; True(MathF.Abs(p.X) < 0.07f && MathF.Abs(p.Y) < 0.14f && MathF.Abs(p.Z) < 0.06f, $"{p}"); }
        });
        test("the pointer crosses the view as fast as the game's aim", () =>
        {
            // 20 steps of the mouse at a sensitivity of 0.4 turn the view by one degree.
            float unit = 0.0004f, far = ScreenPointer.PerAxis(0.4f, 0.25f, unit) * unit; True(MathF.Abs(MathF.Atan(far / 0.25f) * 180f / MathF.PI - 1f) < 0.001f, $"{far}");
            float near = ScreenPointer.PerAxis(0.4f, 0.125f, unit) * unit; True(MathF.Abs(near * 2f - far) < 1e-6f, "closer"); True(MathF.Abs(ScreenPointer.PerAxis(0.8f, 0.25f, unit) * unit - far * 2f) < 1e-6f, "faster"); True(ScreenPointer.PerAxis(1f, 1f, 0f) == 0f, "no size");
        });
        test("the right hand comes from beside the case and closes last", () =>
        {
            foreach (PdaUnit unit in Enum.GetValues<PdaUnit>())
            {
                (float X, float Y, float Z) from = DeviceUnit.Of(unit).JoinsFrom; float before = 1f;
                for (float t = 0f; t <= 1f; t += 0.01f) { float x = HandJoin.Beside(t, from).X; True(x <= before + 1e-6f && (HandJoin.Reach(t) > 0.99f || HandJoin.Low(t) > 0.70f && x > 0.99f * from.X) && (HandJoin.Grip(t) < 0.01f || x < 0.90f * from.X && HandJoin.Low(t) < 0.35f), $"{unit} at {t}"); before = x; }
                True(HandJoin.Beside(1f, from) == (0f, 0f, 0f), "ends on the case");
            }
            True(HandJoin.Grip(1f) == 1f && HandJoin.Reach(1f) == 1f && HandJoin.Low(1f) == 0f && HandJoin.Low(0f) == 1f, "ends on the case");
        });
        foreach (PdaUnit unit in Enum.GetValues<PdaUnit>()) test($"looking the {DeviceUnit.Of(unit).Name} over starts and ends at the hold, and moves smoothly", () =>
        {
            var m = new InspectMotion { Room = DeviceUnit.Of(unit).Room }; m.Start(InspectWay.Plain); Pose last = default, speed = default; bool freed = false; float most = 0f;
            for (int i = 0; m.IsOn; i++)
            {
                m.Update(0.004f); Pose v = Pose.Add(default, Pose.Add(m.Now, last, -1f), 250f); freed |= m.FreesRight; most = MathF.Max(most, MathF.Abs(m.Now.Yaw));
                True(MathF.Abs(v.Yaw) < 420f && MathF.Abs(v.Yaw - speed.Yaw) < 16f && MathF.Abs(v.X - speed.X) < 0.01f && MathF.Abs(v.Z - speed.Z) < 0.01f, $"at {i * 0.004f}: {v.Yaw} after {speed.Yaw}"); (last, speed) = (m.Now, v); True(i < 3000, "ends");
            }
            True(freed && most is > 80f and < 110f && m.Amount == 0f && m.Now == default, $"{most}");
        });
        test("looking it over can be broken off anywhere without a jump", () =>
        {
            foreach (InspectWay way in Enum.GetValues<InspectWay>()) for (float at = 0.1f, all = LengthOf(way); at < all; at += 0.25f)
            {
                var m = new InspectMotion(3); m.Start(way); for (float t = 0f; t < at; t += 0.004f) m.Update(0.004f); float yaw = m.Now.Yaw, taken = 0f; m.End(); True(!m.FreesRight && !m.IsRunning, "over");
                while (m.IsOn) { m.Update(0.004f); True(MathF.Abs(m.Now.Yaw - yaw) < 4f, $"jumps from {yaw} to {m.Now.Yaw}"); yaw = m.Now.Yaw; taken += 0.004f; }
                True(taken < 0.72f, $"took {taken}");
            }
        });
        foreach (DeviceUnit unit in new[] { DeviceUnit.Pda, DeviceUnit.Rugged }) foreach (InspectWay way in new[] { InspectWay.Look, InspectWay.Snap, InspectWay.Edges }) test($"looking the {unit.Name} over ({way}) flows: no jerk, no dead stop, and it ends at the hold", () =>
        {
            for (int seed = 0; seed < 40; seed++)
            {
                var m = new InspectMotion(seed); m.Use(unit); m.Start(way); Pose last = default, speed = default; bool freed = false; float still = 0f, longest = 0f, low = 0f, over = 0f, lowBefore = 0f, end = m.Length;
                for (float t = 0f; m.IsOn; t += 0.004f)
                {
                    m.Update(0.004f); Pose v = Pose.Add(default, Pose.Add(m.Now, last, -1f), 250f); freed |= m.FreesRight; low = MathF.Max(low, m.Low); over = MathF.Max(over, m.Now.HandAngle);
                    True(Turn(v) < (way == InspectWay.Snap ? 460f : 260f) && Turn(Pose.Add(v, speed, -1f)) < (way == InspectWay.Snap ? 9f : 3f) && Place(v) < 0.35f && Place(Pose.Add(v, speed, -1f)) < 0.01f, $"{seed} at {t}: {v} after {speed}");
                    True(MathF.Abs(m.Low - lowBefore) < 0.02f, "the hand jumps along the case"); True(m.Low <= 0f || !m.IsOn || m.FreesRight || m.Low < 0.02f, $"{seed} at {t}: the left hand is low with the right one there ({m.Low})");
                    bool rests = Turn(v) < 0.4f && t > 0.3f && t < end * 0.88f; still = rests ? still + 0.004f : 0f; longest = MathF.Max(longest, still); (last, speed, lowBefore) = (m.Now, v, m.Low);
                }
                True(longest < 0.25f, $"{seed}: stands still for {longest}"); True(m.Now == default && m.Low == 0f && m.Amount == 0f, "ends at the hold");
                True(way == InspectWay.Edges ? !freed && low == 0f && over == 0f : freed && low > 0.99f && over > 0.99f, $"{freed} {low} {over}");
            }
        });
        test("looking the PDA over: every way is as likely, whatever came before, and never twice the same", () =>
        {
            const int all = 9000; var m = new InspectMotion(5) { Varied = true }; var turns = new HashSet<float>(); var after = new int[4, 4]; int before = 0;
            for (int i = 0; i < all; i++)
            {
                m.Start(); after[before, (int)m.Way]++; before = (int)m.Way;
                if (i < 60) { for (int k = 0; k < 200; k++) m.Update(0.01f); turns.Add(m.Now.Yaw); }
                m.Reset();
            }
            Same(60, turns.Count); Same(4, Enum.GetValues<InspectWay>().Length);
            for (int a = 1; a < 4; a++) { Same(0, after[a, 0]); for (int b = 1; b < 4; b++) True(after[a, b] is > all / 9 - 150 and < all / 9 + 150, $"{(InspectWay)b} after {(InspectWay)a}: {after[a, b]} of {all}"); }
            var other = new InspectMotion(5); for (int i = 0; i < 5; i++) { other.Start(); Same(InspectWay.Plain, other.Way); other.Reset(); }
            True(DeviceUnit.Pda.LowGrip != null && DeviceUnit.Rugged.LowGrip != null && DeviceUnit.Console.LowGrip == null, "both PDAs have a lower grip");
            other.Use(DeviceUnit.Rugged); var seen = new HashSet<InspectWay>(); for (int i = 0; i < 60; i++) { other.Start(); seen.Add(other.Way); other.Reset(); }
            Same(3, seen.Count); True(!seen.Contains(InspectWay.Plain), "the TP-9M2 has the same three ways");
        });
        test("idle hands move a little, smoothly, and rest while the player works", () =>
        {
            var m = new IdleMotion(7); Pose last = default, speed = default; float most = 0f, loose = 0f; int still = 0;
            for (int i = 0; i < 60 * 60; i++)
            {
                m.Update(1f / 60f, false); Pose v = Pose.Add(default, Pose.Add(m.Now, last, -1f), 60f);
                True(MathF.Abs(m.Now.X) < 0.01f && MathF.Abs(m.Now.Y) < 0.022f && MathF.Abs(m.Now.Z) < 0.03f && MathF.Abs(m.Now.Yaw) < 9f && MathF.Abs(m.Now.Roll) < 5f && MathF.Abs(m.Now.Pitch) < 5.5f, $"far: {m.Now}");
                True(MathF.Abs(v.Yaw - speed.Yaw) < 1.5f && MathF.Abs(v.X - speed.X) < 0.004f, $"jumps at {i}"); True(m.LeftLoose <= 0f || m.RightLoose <= 0f, "both hands let go");
                most = MathF.Max(most, MathF.Abs(m.Now.Yaw)); loose = MathF.Max(loose, MathF.Max(m.LeftLoose, m.RightLoose)); if (v == default) still++; (last, speed) = (m.Now, v);
            }
            True(most > 0.8f && loose > 0.9f && still > 600, $"{most} {loose} {still}");
            for (int i = 0; i < 120; i++) m.Update(1f / 60f, true); True(MathF.Abs(m.Now.Yaw) < 0.01f && MathF.Abs(m.Now.X) < 0.0001f, "rests"); m.Reset(); Same(default, m.Now);
        });
        test("idle moments come by themselves, each kind, never the same twice in a row, and none that needs the hand that is not there", () =>
        {
            foreach (bool both in new[] { true, false })
            {
                var m = new IdleMotion(5); var seen = new List<IdleMoment>(); IdleMoment? last = null; float since = 0f, least = 99f, most = 0f; Pose at = default, speed = default; float tap = 0f;
                for (int i = 0; i < 240 * 900; i++)
                {
                    m.Update(1f / 240f, false, false, both); Pose v = Pose.Add(default, Pose.Add(m.Now, at, -1f), 240f), a = Pose.Add(default, Pose.Add(v, speed, -1f), 240f); (at, speed) = (m.Now, v); since += 1f / 240f;
                    True(MathF.Abs(a.Yaw) < 60f && MathF.Abs(a.Pitch) < 60f && MathF.Abs(a.Z) < 0.25f && MathF.Abs(a.Y) < 0.25f && MathF.Abs(m.Tapping - tap) < 0.09f, $"a jerk in {m.Moment}: {a}"); tap = m.Tapping;
                    if (m.Moment != last) { if (m.Moment is { } one) { True(seen.Count == 0 || seen[^1] != one, $"twice {one}"); seen.Add(one); if (seen.Count > 1) { least = MathF.Min(least, since); most = MathF.Max(most, since); } } since = 0f; last = m.Moment; }
                }
                Same(both ? 6 : 3, seen.Distinct().Count()); True(both || !seen.Any(s => s is IdleMoment.LetGo or IdleMoment.Closer or IdleMoment.Stroll), "needs both hands"); True(least > 6.5f && most < 21f, $"{least} to {most} s apart");
            }
        });
        test("an idle moment ends at once when the player does something, without a jump, and gives the hand back", () =>
        {
            foreach (IdleMoment moment in Enum.GetValues<IdleMoment>()) for (float when = 0.1f; when < 3f; when += 0.3f)
            {
                var m = new IdleMotion(3); m.Start(moment); for (float t = 0f; t < when && m.Moment != null; t += 0.004f) m.Update(0.004f, false); if (m.Moment == null) continue;
                Pose last = m.Now; for (int i = 0; i < 125; i++) { m.Update(0.004f, false, true); True(!m.FreesRight && m.Strolls == null, "keeps the hand"); True(MathF.Abs(m.Now.Yaw - last.Yaw) < 0.16f && MathF.Abs(m.Now.Z - last.Z) < 0.0006f && MathF.Abs(m.Now.Y - last.Y) < 0.0005f, $"{moment} jumps after {when}"); last = m.Now; }
                True(m.Moment == null && m.Tapping == 0f, $"{moment} goes on");
            }
        });
        test("a strolling thumb never presses, and a press begins where it is", () =>
        {
            var p = new PadThumb(); float most = 0f; for (int i = 0; i < 300; i++) { p.Stroll(i < 150 ? (0.5f, 0.3f) : (-0.4f, 0.5f)); True(!p.Update(Dt), "pressed"); most = MathF.Max(most, p.X); True(p.Depth == 0f && p.Push < 0.01f, "touches"); }
            True(most > 0.45f && p.X < -0.35f && p.Lift > 0.95f, $"{most} {p.X}"); float t = 0f; p.Start(ThumbSpot.Left); while (!p.Update(Dt)) t += Dt; True(t < 0.32f, $"took {t}"); p.Stroll(null); for (int i = 0; i < 400; i++) p.Update(Dt); True(p.IsIdle, "at rest");
        });
        test("the PDA gives way where it is pressed, swings back and rests, at any frame rate", () =>
        {
            (float, float, float, float) Of(float x, float y, float dt) { var f = new PressFeel(2); f.Press(x, y); float push = 0f, pitch = 0f, yaw = 0f, back = 0f; for (int i = 0; i < 0.5f / dt; i++) { f.Update(dt); push = MathF.Max(push, f.Push); back = MathF.Min(back, f.Push); if (MathF.Abs(f.Pitch) > MathF.Abs(pitch)) pitch = f.Pitch; if (MathF.Abs(f.Yaw) > MathF.Abs(yaw)) yaw = f.Yaw; } True(MathF.Abs(f.Push) < 0.00005f && MathF.Abs(f.Yaw) < 0.02f, "rests"); return (push, pitch, yaw, back); }
            foreach (float dt in new[] { 1f / 30f, 1f / 60f, 1f / 240f })
            {
                (float push, float pitch, float yaw, float back) = Of(1f, 1f, dt); True(push is > 0.0010f and < 0.004f && pitch is > 0.4f and < 2.5f && yaw is < -0.5f and > -2.5f && back < 0f && back > -0.4f * push, $"{dt}: {push} {pitch} {yaw} {back}");
                True(Of(-1f, 0f, dt).Item3 > 0.5f && Of(1f, -1f, dt).Item2 < -0.4f, "the other side");
            }
        });
        foreach (PdaUnit unit in Enum.GetValues<PdaUnit>()) foreach (WipeStyle style in Enum.GetValues<WipeStyle>())
            test($"wiping, {unit}, {style}: one smooth sweep from right to left, turning out of view before and after it", () =>
            {
                const float Dt = 1f / 480f;
                foreach ((float pace, float higher) in new[] { (1f, 0f), (0.95f, -0.003f), (1.05f, 0.003f) })
                {
                    var m = new WipeMotion(1); m.Use(unit); Pose start = m.Now, last = start, speed = default, push = default; Glove? first = null, glove = null; m.Start(style, pace, higher); last = m.Now; True(m.IsOn && m.Wiped == null && m.Style == style, "starts dry");
                    float length = m.Length; int n = 0; True(length is > 2.4f and < 3.6f, $"{length} s"); True(m.Lands < m.Lifts && m.Lifts < length, "in this order");
                    for (; m.IsOn; n++)
                    {
                        m.Update(Dt); Pose now = m.IsOn ? m.Now : last, v = Pose.Add(default, Pose.Add(now, last, -1f), 1f / Dt), a = Pose.Add(default, Pose.Add(v, speed, -1f), 1f / Dt), jolt = Pose.Add(a, push, -1f);
                        // Neither speed nor push jumps, from letting go to taking hold.
                        True(MathF.Abs(v.X) + MathF.Abs(v.Y) + MathF.Abs(v.Z) < 1.8f, $"{v} at {m.Seconds}"); True(MathF.Abs(a.X) < 14f && MathF.Abs(a.Y) < 14f && MathF.Abs(a.Z) < 14f, $"{a} at {m.Seconds}");
                        True(MathF.Abs(jolt.X) < 1.5f && MathF.Abs(jolt.Y) < 1.5f && MathF.Abs(jolt.Z) < 1.5f, $"jolt {jolt} at {m.Seconds}"); True(MathF.Abs(v.HandAngle) < 5f && MathF.Abs(a.HandAngle) < 45f && MathF.Abs(v.Away) < 105f, $"turns {v} at {m.Seconds}");
                        if (m.Wiped is { } on)
                        {
                            if (glove is { } was) True(was.TipX - on.TipX > -0.0001f, $"goes back at {m.Seconds}");
                            True(on.TipY > on.HeelY + 0.08f, "the fingers point up"); True(now.HandAngle > 0.95f && now.Z < -0.05f, $"flat on the glass at {m.Seconds}"); first ??= on; glove = on;
                        }
                        // It turns over below the case, not in front of the player, and comes and goes below it.
                        True(now.HandAngle is < 0.15f or > 0.75f || now.Y < -0.15f, $"turns in view at {m.Seconds}"); True(now.Y < 0f, "above the case");
                        (last, speed, push) = (now, v, a); True(n < 5000, "ends");
                    }
                    True(first!.Value.TipX - glove!.Value.TipX > 0.08f, $"{first} to {glove}"); Same(start, m.Now); True(m.Wiped == null, "over");
                }
            });
        test("it never wipes the same way twice in a row, and the light way only when little is on the glass", () =>
        {
            var m = new WipeMotion(4); WipeStyle? last = null; var seen = new HashSet<WipeStyle>(); var lengths = new HashSet<float>();
            for (int i = 0; i < 300; i++) { float cover = i % 2 == 0 ? 0.3f : 0.9f; m.Start(cover); True(m.Style != last, $"twice {last}"); True(cover < 0.5f || m.Style != WipeStyle.Light, "light on a wet glass"); last = m.Style; seen.Add(m.Style); lengths.Add(m.Length); m.Reset(); }
            True(seen.Count == 3 && lengths.Count > 100, $"{seen.Count} ways, {lengths.Count} lengths");
            string Order(int seed) { var w = new WipeMotion(seed); return string.Concat(Enumerable.Range(0, 20).Select(_ => { w.Start(0.3f); string name = $"{w.Style}{w.Length}"; w.Reset(); return name; })); }
            Same(Order(7), Order(7)); True(Order(7) != Order(8), "always the same");
        });
        test("the PDA is offered to the glove without a jump, and goes back when it is interrupted", () =>
        {
            foreach (WipeStyle style in Enum.GetValues<WipeStyle>())
            {
                var m = new WipeMotion(1); Same(default, m.Give); m.Start(style); Pose last = m.Give; float most = 0f;
                void Step(Action go) { go(); Pose now = m.Give; True(MathF.Abs(now.Yaw - last.Yaw) < 0.3f && MathF.Abs(now.Pitch - last.Pitch) < 0.2f && MathF.Abs(now.Z - last.Z) < 0.0008f && MathF.Abs(now.X - last.X) < 0.0006f, $"jumps at {m.Seconds}"); most = MathF.Max(most, m.Offered); last = now; }
                while (m.IsOn) Step(() => m.Update(0.004f)); True(most > 0.99f, "never offered"); Same(default, m.Give);
                m.Start(style); while (m.Seconds < m.Lands + 0.25f) Step(() => m.Update(0.004f)); True(m.Offered > 0.9f, "offered"); for (int i = 0; i < 100; i++) Step(() => m.Interrupt(0.004f)); True(m.Offered == 0f && m.IsOn, "goes back"); m.Reset(); Same(default, m.Give);
            }
        });
        test("each way clears the middle of the glass, and only where the glove goes", () =>
        {
            foreach (PdaUnit unit in Enum.GetValues<PdaUnit>()) foreach (WipeStyle style in Enum.GetValues<WipeStyle>())
            {
                Area s = DeviceUnit.Of(unit).Screen; float wide = s.Width / 0.168f, high = s.Height / 0.1108f;
                var g = new WetGlass(90, s.Width / 2f, s.Height / 2f, 3); for (int i = 0; i < 1200; i++) g.Update(new Weather(1f, false, 0f, -0.95f), 1f / 30f);
                float wet = g.Cover; var m = new WipeMotion(1); m.Use(unit); var hands = new List<Glove>(); m.Start(style); while (m.IsOn) { m.Update(1f / 30f); if (m.Wiped?.Moved(-s.X, -s.Y) is { } now) { hands.Add(now); g.Wipe(now); } }
                bool Under(Bead b) => hands.Any(h => h.Covers(b.X, b.Y)); True(g.Beads.Where(b => b.IsThere && Under(b)).All(b => b.R < 0.0009f), "left some"); True(g.Beads.Any(b => b.R > 0.001f && !Under(b)), "took drops it never touched"); True(g.Mist.All(m => m.R <= 0f || !hands[^1].Covers(m.X, m.Y)), "left mist");
                for (float x = -0.03f; x <= 0.041f; x += 0.01f) for (float y = -0.02f; y <= 0.041f; y += 0.01f) True(hands.Any(h => h.Covers(x * wide, y * high)), $"{unit} {style} misses {x:F2}, {y:F2}");
                g.Update(new Weather(0f, false, 0f, -1f), 1f / 30f); True(g.Cover < 0.45f * wet, $"{unit} {style}: {wet} to {g.Cover}");
            }
        });
        test("it is wiped when it is wet and the hands are free, and not again at once", () =>
        {
            True(WipeMotion.IsDue(0.6f, 2f, 60f), "wet"); True(!WipeMotion.IsDue(0.1f, 9f, 60f), "a few drops"); True(WipeMotion.IsDue(0.2f, 2f, 60f), "a fifth is enough"); True(!WipeMotion.IsDue(0.6f, 1f, 60f), "in use"); True(WipeMotion.IsDue(0.9f, 1f, 60f), "very wet"); True(!WipeMotion.IsDue(1f, 9f, 10f), "just wiped"); True(WipeMotion.IsDue(0.16f, 2f, 100f) && !WipeMotion.IsDue(0.14f, 9f, 1000f), "a light rain, after a while");
            True(WipeMotion.IsDue(0.12f, 2f, 6f, 0.1f, 5f) && !WipeMotion.IsDue(0.12f, 2f, 4f, 0.1f, 5f), "as often as it gets"); True(!WipeMotion.IsDue(0.7f, 9f, 200f, 1f, 120f) && WipeMotion.IsDue(1f, 2f, 121f, 1f, 120f), "as seldom as it gets");
        });
        test("rain wets the glass, runs down, can be wiped, and dries", () =>
        {
            var g = new WetGlass(90, 0.084f, 0.0554f, 3); True(g.IsDry, "dry"); g.Update(new Weather(0f, false, 0f, -1f), 1f); True(g.IsDry, "stays dry"); bool ran = false;
            for (int i = 0; i < 1200; i++)
            {
                var was = (Bead[])g.Beads.Clone(); g.Update(new Weather(1f, false, 0f, -0.95f), 1f / 30f);
                for (int k = 0; k < was.Length; k++) { Bead b = g.Beads[k]; if (b.Speed > 0f && was[k].Speed > 0f && was[k].Turn == b.Turn) { ran = true; True(b.Y <= was[k].Y + 0.004f, "runs up"); } True(!b.IsThere || MathF.Abs(b.X) <= 0.084f && MathF.Abs(b.Y) <= 0.0554f && b.R < 0.0037f, "off the glass"); }
            }
            True(ran && g.Cover > 0.25f, $"{ran} {g.Cover}"); float wet = g.Cover; g.Wipe(new Glove(-0.05f, -0.1f, -0.05f, 0.1f, 0.05f)); True(g.Beads.Where(b => b.X < 0f).All(b => b.R < 0.0009f) && g.Beads.Any(b => b.X > 0f && b.R > 0.001f), "half of it"); g.Wipe(new Glove(-0.1f, 0f, 0.1f, 0f, 0.1f));
            g.Update(new Weather(0f, false, 0f, -1f), 1f / 30f); True(g.Cover < 0.05f, $"{g.Cover} from {wet}"); for (int i = 0; i < 30 * 120 && !g.IsDry; i++) g.Update(new Weather(0f, false, 0f, -1f), 1f / 30f); True(g.IsDry && g.Beads.All(b => !b.IsThere), "dries");
        });
        test("a slow frame does not rain more than a second's worth at once", () => { var g = new WetGlass(90, 0.084f, 0.0554f, 3); g.Update(new Weather(1f, false, 0f, -1f), 20f); True(g.Beads.Count(b => b.IsThere) < 10, "too many"); });
        test("water runs where it is tilted, and a jolt is felt", () =>
        {
            float Drift(float x, float y) { var g = new WetGlass(90, 0.084f, 0.0554f, 3); float sum = 0f; for (int i = 0; i < 1500; i++) { var was = (Bead[])g.Beads.Clone(); g.Update(new Weather(1f, false, x, y), 1f / 30f); for (int k = 0; k < was.Length; k++) if (was[k].Speed > 0f && g.Beads[k].Turn == was[k].Turn) sum += g.Beads[k].X - was[k].X; } return sum; }
            True(Drift(0.9f, -0.2f) > 0.02f && Drift(-0.9f, -0.2f) < -0.02f, "sideways"); True(Drift(0f, 0f) == 0f, "flat");
            var h = new Shake(); System.Numerics.Vector3 pull = default; for (int i = 0; i < 120; i++) pull = h.Update(new(i * 0.05f, 0f, 0f), 1f / 60f); True(MathF.Abs(pull.X) < 0.02f && pull.Y == -1f, $"even walk: {pull}");
            float most = 0f; for (int i = 0; i < 30; i++) most = MathF.Max(most, h.Update(new(5.95f, 0f, 0f), 1f / 60f).X); True(most is > 0.5f and < 1.5f, $"sudden stop: {most}"); Same(-System.Numerics.Vector3.UnitY, h.Update(new(500f, 0f, 0f), 1f / 60f));
        });
        test("the case gets wet and dries", () =>
        {
            var c = new WetCase(60, 3); for (int i = 0; i < 1800; i++) c.Update(new Weather(1f, false, 0f, -1f), 1f / 30f); True(c.Wet > 0.9f && c.Spots.Count(s => s > 0f) > 30, $"{c.Wet}");
            for (int i = 0; i < 30 * 150 && !c.IsDry; i++) c.Update(new Weather(0f, false, 0f, -1f), 1f / 30f); True(c.IsDry && c.Wet == 0f && c.Spots.All(s => s == 0f), "dries");
        });
        test("every theme and every pair of colours has 14 different colours and text that can be read", () =>
        {
            float Light(int c) { float P(int s) { float v = (c >> s & 255) / 255f; return v <= 0.04045f ? v / 12.92f : MathF.Pow((v + 0.055f) / 1.055f, 2.4f); } return 0.2126f * P(16) + 0.7152f * P(8) + 0.0722f * P(0); }
            float Contrast(int a, int b) { float x = Light(a) + 0.05f, y = Light(b) + 0.05f; return MathF.Max(x, y) / MathF.Min(x, y); }
            foreach (var theme in Enum.GetValues<PdaTheme>()) foreach (var accent in Enum.GetValues<PdaAccent>()) foreach (var tone in Enum.GetValues<PdaTone>())
            {
                var p = Themes.Page(theme, accent, tone); string at = $"{theme} {accent} {tone}"; Same(14, p.All.Distinct().Count());
                foreach (int ground in (int[])[p.Ink, p.Panel, p.Raised, p.Picked]) True(Contrast(p.Text, ground) > 4.5f, $"{at}: text {Contrast(p.Text, ground)} on {ground:X}");
                True(Contrast(p.Soft, p.Panel) > 4f, $"{at}: soft {Contrast(p.Soft, p.Panel)}"); True(Contrast(p.Accent, p.Ink) > 3f, $"{at}: accent {Contrast(p.Accent, p.Ink)}"); True(Contrast(p.Ash, p.Ink) > 3f, $"{at}: ash {Contrast(p.Ash, p.Ink)}");
            }
            True(Enum.GetValues<PdaCase>().Select(Themes.Paint).Distinct().Count() == Enum.GetValues<PdaCase>().Length && Enum.GetValues<PdaTheme>().Select(Themes.Name).Distinct().Count() == Enum.GetValues<PdaTheme>().Length, "names and paints differ");
        });
        test("a clicked task is picked, a wrong one is not", () =>
        {
            var c = new TaskCursor { View = 50f }; c.SetTasks(["a", "b", "c"]); c.SetHeights([40f, 40f, 40f]); True(c.Pick(2) && c.Selected == "c" && c.Scroll == 0f, "picked, not scrolled"); True(!c.Pick(3) && !c.Pick(-1) && c.Selected == "c", "nothing else");
        });
    }
}
