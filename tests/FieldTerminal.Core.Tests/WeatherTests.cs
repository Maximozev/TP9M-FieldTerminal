using System.Diagnostics;
using System.Numerics;
using FieldTerminal.Core;

/// <summary>What rain and snow do to the PDA, with its real shape. JoelHauser's own tests.</summary>
internal static class WeatherTests
{
    private const float Dt = 1f / 30f;
    private static void True(bool ok, string message) { if (!ok) throw new Exception(message); }

    private static Relief Measure()
    {
        string root = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(root, "assets", "model"))) root = Path.GetDirectoryName(root.TrimEnd('\\', '/')) ?? throw new Exception("no assets");
        using var reader = new BinaryReader(File.OpenRead(Path.Combine(root, "assets", "model", "build", "pda_body.mesh")));
        var points = new float[reader.ReadInt32() * 8];
        var corners = new int[reader.ReadInt32()];
        for (int i = 0; i < points.Length; i++) points[i] = reader.ReadSingle();
        for (int i = 0; i < corners.Length; i++) corners[i] = reader.ReadUInt16();
        return new Relief(points, corners, default, DeviceUnit.Pda);
    }

    /// <param name="back">How far the PDA leans back from upright, in degrees.</param>
    private static Weather Falling(float falls, bool snow, float back = 20f, float by = 1f)
    {
        var down = new Vector3(0f, -MathF.Cos(back * MathF.PI / 180f), MathF.Sin(back * MathF.PI / 180f));
        return new Weather(falls, snow, down.X * by, down.Y * by, down.Z * by, down);
    }

    private static void Run(Weathering w, Weather weather, float seconds) { for (float t = 0f; t < seconds; t += Dt) w.Update(weather, Dt); }
    private static float Snow(Weathering w, Func<int, bool> where) { float sum = 0f; for (int i = 0; i < w.Relief.Count; i++) if (where(i)) sum += w.Snow.Depth(i); return sum; }
    private static int Clockwise(Vector3[] at, Vector3[] normals, int[] corners, ref int wrong)
    {
        int seen = 0;
        for (int i = 0; i < corners.Length; i += 3)
        {
            Vector3 a = at[corners[i]], face = Vector3.Cross(at[corners[i + 1]] - a, at[corners[i + 2]] - a);
            if (face.Length() < 1e-12f) continue;
            seen++;
            if (Vector3.Dot(face, normals[corners[i]] + normals[corners[i + 1]] + normals[corners[i + 2]]) <= 0f) wrong++;
        }
        return seen;
    }

    public static void Run(Action<string, Action> test)
    {
        Relief pda = Measure();
        Weathering Made(int seed = 5) => new(pda, WeatherLook.OnGlass, seed);
        bool Glass(int i) => pda.Kind[i] == Ground.Glass;
        bool Lower(int i) => Glass(i) && pda.At[i].Y < pda.Screen.Y - pda.Screen.Height / 2f + 0.008f;

        test("weather: every drop, flake, glint and the layer face the player, or the game does not draw them", () =>
        {
            foreach (bool snow in new[] { false, true })
            {
                Weathering w = Made(); var look = new WeatherLook(w, DeviceUnit.Pda); Run(w, Falling(1f, snow), 40f); look.Draw(Vector2.UnitY);
                foreach (Shapes s in new Shapes[] { look.Drops, look.Mist, look.Marks, look.Beads, look.Flakes, look.Smears, look.Streaks })
                {
                    int wrong = 0, seen = Clockwise(s.At, s.Normals, s.Corners(), ref wrong);
                    True(wrong <= seen / 200, $"{wrong} of {seen} are seen from behind"); True(seen > 0 == s.Count > 0, "count");
                }
                int bad = 0, all = snow ? Clockwise(w.Snow.At, w.Snow.Normals, pda.Corners(), ref bad) : 0; True(bad <= all / 25, $"layer: {bad} of {all}");
                if (snow)
                {
                    // The finer net that is drawn: complete after a few frames, seen from outside, on the surface, and gone when the snow is.
                    var skin = new SnowSkin(w.Snow, pda); w.Snow.Changed = true; int calls = 1; while (!skin.Step()) calls++; True(calls is > 1 and < 12, $"{calls} frames");
                    int turned = 0, small = Clockwise(skin.At, skin.Normals, skin.Corners(), ref turned); True(small > 0 && turned <= small / 25, $"skin: {turned} of {small}");
                    True(skin.Corners().Length == 4 * pda.Corners().Length && skin.Corners().Max() < skin.At.Length, "corners");
                    True(skin.At.All(p => MathF.Abs(p.X + p.Y + p.Z) < 1f) && skin.Normals.All(n => MathF.Abs(n.Length() - 1f) < 0.01f), "broken points");
                    float High(Vector3[] net) => net.Min(p => p.Z); True(MathF.Abs(High(skin.At) - High(w.Snow.At)) < 0.0004f, "another height");
                }
                True(snow ? look.Flakes.Count > 100 && w.Snow.HasLayer : look.Drops.Count > 60 && look.Mist.Count > 200 && look.Beads.Count > 60, "nothing there");
                if (snow) { var skin = new SnowSkin(w.Snow, pda); w.Snow.Clear(); while (!skin.Step()) { } True(skin.At.SequenceEqual(new SnowSkin(w.Snow, pda).At), "the skin stays"); }
            }
        });
        test("rain beads up and runs down: a drop that sits swells until it lets go, and leaves a wet streak that fades", () =>
        {
            var one = new WetGlass(90, 0.084f, 0.0554f, 3); int runs = 0, films = 0; float[] speed = new float[90]; one.Put(0f, 0.03f, 0.0010f);
            for (int i = 0; i < 240; i++) one.Update(new Weather(0.3f, false, 0f, -0.93f), 1f / 30f); True(one.Beads.Any(b => b.R > 0.00102f && MathF.Abs(b.X) < 0.003f && MathF.Abs(b.Y - 0.03f) < 0.003f), "it does not swell"); one.Clear();
            for (int i = 0; i < 5400; i++) { one.Update(new Weather(0.7f, false, 0f, -0.93f), 1f / 30f); for (int k = 0; k < 90; k++) { if (one.Beads[k].Speed > 0f && speed[k] <= 0f) runs++; speed[k] = one.Beads[k].Speed; } films = Math.Max(films, one.Streaks.Max(s => s.Count)); }
            True(runs > 40, $"{runs} runs in three minutes"); True(films > 15, $"{films} points");
            for (int i = 0; i < 900; i++) one.Update(new Weather(0f, false, 0f, -0.93f), 1f / 30f); True(!one.Streaks.Any(s => s.IsThere), "the streaks stay");
        });
        foreach (DeviceUnit unit in new[] { DeviceUnit.Pda }) foreach (WipeStyle style in Enum.GetValues<WipeStyle>()) foreach (bool snow in new[] { false, true })
            test($"wiping {(snow ? "snow" : "rain")}, {unit}, {style}: smears that fade, and then nothing is left on the glass", () =>
            {
                Relief r = Measure(); var w = new Weathering(r, WeatherLook.OnGlass, 5); var look = new WeatherLook(w, unit); Weather falls = Falling(1f, snow); Run(w, falls, 60f); True(w.Cover > 0.2f, "not wet");
                var m = new WipeMotion(1); m.Start(style); int most = 0, wrong = 0, seen = 0; float lifted = 0f, widest = 0f, corner = -1f; Smear[] before = [];
                for (int i = 0; i < 400 && lifted < 1.4f; i++)
                {
                    // It goes on falling all the time.
                    m.Update(Dt); if (m.Wiped is { } g) w.Wipe(g); else if (m.Seconds > m.Lifts || !m.IsOn) lifted += Dt;
                    w.Update(falls, Dt); look.Draw(Vector2.UnitY); if (look.Smears.Count > most) { most = look.Smears.Count; seen = Clockwise(look.Smears.At, look.Smears.Normals, look.Smears.Corners(), ref wrong); }
                    Smear[] now = w.Glass.Smears; for (int k = 0; k < before.Length; k++) if (before[k].IsThere && now[k].IsThere && now[k].X == before[k].X) True(now[k].Left <= before[k].Left && before[k].Left - now[k].Left < 0.12f, "blinks"); before = (Smear[])now.Clone();
                    foreach (Smear s in now) if (s.IsThere) { widest = MathF.Max(widest, s.Wide); corner = MathF.Max(corner, MathF.Max(MathF.Abs(s.X) - r.Screen.Width / 2f, MathF.Abs(s.Y) - r.Screen.Height / 2f)); }
                    if (lifted is > 0.55f and < 0.7f) { True(!w.Glass.Beads.Any(b => b.IsThere) && !w.Glass.Mist.Any(d => d.R > 0f), $"{w.Glass.Beads.Count(b => b.IsThere)} drops and {w.Glass.Mist.Count(d => d.R > 0f)} droplets stay"); float snowLeft = Snow(w, i => r.Kind[i] == Ground.Glass && w.Snow.Depth(i) > SnowCover.Shows); True(snowLeft < 6f, $"{snowLeft} mm of snow stay"); }
                }
                True(most > 60 && wrong == 0 && seen > 1000, $"{most} smears, {wrong} of {seen} from behind"); True(corner < 0f && widest is > 0.0005f and < 0.0021f, $"{corner} {widest}"); True(look.Smears.Count == 0, $"{look.Smears.Count} smears stay"); True(look.Streaks.Count == 0, $"{look.Streaks.Count} streaks stay");
                Run(w, falls, 30f); True(w.Cover > 0.05f, "never wet again");
            });
        test("a wipe that stops half way leaves the rest wet, and dry glass is not smeared", () =>
        {
            Weathering w = Made(); Run(w, Falling(1f, false), 60f); var m = new WipeMotion(1); m.Start(WipeStyle.Sweep); while (m.Seconds < m.Lands + 0.06f) { m.Update(Dt); if (m.Wiped is { } g) w.Wipe(g); w.Update(Falling(1f, false), Dt); }
            Run(w, Falling(0f, false), 1f); True(w.Glass.Beads.Any(b => b.IsThere && b.X < -0.03f), "all gone"); True(!w.Glass.Beads.Any(b => b.IsThere && b.X > 0.05f && b.R > 0.0007f), "the right side stays wet");
            Weathering dry = Made(); m.Reset(); m.Start(WipeStyle.Sweep); while (m.IsOn) { m.Update(Dt); if (m.Wiped is { } g) dry.Wipe(g); dry.Update(Falling(0f, false), Dt); True(!dry.Glass.Smears.Any(s => s.IsThere), "smears on dry glass"); }
        });
        test("weather: a drop shows the page upside down", () =>
        {
            var s = new ShapeList(1, 8, 2); s.Dome(0, Vector3.Zero, -Vector3.UnitZ, 0.001f, 1f, 0.5f, Vector2.UnitY, new(0.5f, 0.5f), new(6f, 9f), 2.6f);
            for (int i = 1; i < s.At.Length; i++) True(s.At[i].X * (s.Places[i].X - 0.5f) <= 1e-9f && s.At[i].Y * (s.Places[i].Y - 0.5f) <= 1e-9f && s.At[i].Z <= 0f, $"point {i}");
        });
        foreach (DeviceUnit unit in new[] { DeviceUnit.Pda })
            test($"weather, {unit}: the net fits the case and hides under it without snow", () =>
            {
                Relief r = Measure(); DeviceUnit u = unit; int glass = r.Kind.Count(k => k == Ground.Glass), top = 0; float expected = u.Screen.Width * u.Screen.Height / (Relief.Cell * Relief.Cell);
                True(MathF.Abs(glass - expected) < 0.06f * expected, $"{glass} of {expected}"); True(r.Count < 65000 && r.Spots.Count > 120, $"{r.Count} {r.Spots.Count}");
                for (int i = 0; i < r.Count; i++)
                {
                    if (r.Kind[i] == Ground.Nothing) continue;
                    if (i >= r.Front * r.Columns) { top++; True(r.Low[i].Y < r.At[i].Y - 0.0009f, "top sticks out"); }
                    else True(r.Low[i].Z > r.At[i].Z + 0.0009f, $"front sticks out at {r.At[i]}");
                    True(MathF.Abs(r.Normal[i].Length() - 1f) < 0.01f, "normal");
                }
                True(top > 300, $"{top} on the top face");
            });
        test("snow: it builds up, in minutes when it is light and in about a minute when it is hard", () =>
        {
            float Until(float falls, float cover) { Weathering w = Made(); for (float t = 0f; t < 900f; t += Dt) { w.Update(Falling(falls, true), Dt); if (w.Cover >= cover) return t; } return 900f; }
            float hard = Until(1f, 0.5f), light = Until(0.35f, 0.38f); True(hard is > 35f and < 75f, $"hard {hard} s"); True(light is > 120f, $"light {light} s");
            Weathering w = Made(); float last = 0f; for (int i = 0; i < 6; i++) { Run(w, Falling(1f, true), 15f); float now = Snow(w, _ => true); True(now > last, "gets less"); last = now; }
        });
        test("snow: most lies on the top face, and it gathers at the lower edge of the glass", () =>
        {
            Weathering w = Made(); Run(w, Falling(1f, true), 45f); int front = pda.Front * pda.Columns;
            float Mean(Func<int, bool> of) => Snow(w, of) / Enumerable.Range(0, pda.Count).Count(of);
            float top = Mean(i => i >= front && pda.Kind[i] == Ground.Case), glass = Mean(Glass), low = Mean(Lower); True(top > 1.5f * glass, $"top {top}, glass {glass}"); True(low > 1.6f * glass, $"low {low}, glass {glass}");
        });
        test("snow: nothing falls on a glass that looks down, and more on one that looks up", () =>
        {
            float On(float back) { Weathering w = Made(); Run(w, Falling(1f, true, back), 20f); return Snow(w, Glass); }
            float under = On(-60f), upright = On(0f), flat = On(80f); True(under == 0f, $"under {under}"); True(flat > 1.6f * upright, $"{flat} {upright}");
        });
        test("snow: it holds while it is held still, and slides off in clumps when it is shaken", () =>
        {
            Weathering w = Made(); Run(w, Falling(1f, true, 60f), 60f); Weather still = Falling(0.0001f, true, 60f); float before = Snow(w, Glass); Run(w, still, 1f); float calm = Snow(w, Glass); True(calm > 0.97f * before, $"{before} to {calm}");
            Weather jolt = still with { DownX = 0.5f, DownY = -1.5f }; int most = 0; float lowest = 0f; for (int i = 0; i < 45; i++) { w.Update(jolt, Dt); most = Math.Max(most, w.Snow.Clumps.Count(c => c.IsThere)); foreach (Clump c in w.Snow.Clumps) if (c.IsThere) lowest = MathF.Min(lowest, c.SpeedY); }
            float after = Snow(w, Glass); True(after < 0.8f * calm, $"{calm} to {after}"); True(most > 5 && lowest < -0.02f, $"{most} clumps, {lowest}");
            Run(w, still, 6f); True(w.Snow.Clumps.Count(c => c.IsThere) < 4, "clumps stay on their way");
        });
        test("snow: under a roof it melts, leaves drops, and then it is dry", () =>
        {
            Weathering w = Made(); Run(w, Falling(1f, true), 45f); float cover = w.Cover; Run(w, Falling(0f, true), 25f); True(w.Snow.Cover < 0.6f * cover, $"{cover} to {w.Snow.Cover}"); True(w.Glass.Beads.Count(b => b.IsThere) > 5, "no water"); True(w.Case.Wet > 0f, "the case stays dry");
            Run(w, Falling(0f, true), 400f); True(w.IsClear && w.Cover == 0f && !w.Snow.HasLayer, $"{w.Glass.IsDry} {w.Case.IsDry} {w.Snow.IsClear}");
        });
        test("snow: a wipe clears the glass where the glove goes, and pushes a ridge to the left", () =>
        {
            foreach (WipeStyle style in Enum.GetValues<WipeStyle>())
            {
                Weathering w = Made(); Weather still = Falling(0f, true); Run(w, Falling(1f, true), 60f); float cover = w.Cover; var hands = new List<Glove>(); var m = new WipeMotion(1); m.Start(style);
                float[] was = Enumerable.Range(0, pda.Count).Select(w.Snow.Depth).ToArray();
                while (m.IsOn) { m.Update(Dt); if (m.Wiped is { } g) { hands.Add(g); w.Wipe(g); } w.Update(still, Dt); }
                bool Under(int i) => Glass(i) && hands.Any(h => h.Covers(pda.At[i].X, pda.At[i].Y)); float before = Enumerable.Range(0, pda.Count).Where(Under).Sum(i => was[i]), after = Snow(w, Under);
                True(after < 0.25f * before, $"{style}: {before} to {after}"); True(w.Cover < 0.62f * cover, $"{style}: {cover} to {w.Cover}");
                True(Enumerable.Range(0, pda.Count).Any(i => pda.Kind[i] != Ground.Nothing && !Under(i) && pda.At[i].X < 0f && w.Snow.Depth(i) > was[i] + 0.25f), $"{style}: no ridge, {Enumerable.Range(0, pda.Count).Where(i => pda.Kind[i] != Ground.Nothing && !Under(i) && pda.At[i].X < 0f).Max(i => w.Snow.Depth(i) - was[i])}");
                Run(w, still, 450f); True(w.IsClear, $"{style}: never dry again");
            }
        });
        test("rain: droplets fill the space between the drops, and it gets wetter the harder it falls", () =>
        {
            Weathering w = Made(); Run(w, Falling(1f, false), 60f); True(w.Glass.Mist.Count(m => m.R > 0f) > w.Glass.Mist.Length / 2, "no mist");
            float C(float falls) { Weathering v = Made(); Run(v, Falling(falls, false), 60f); return v.Cover; }
            float hard = C(1f), light = C(0.25f); True(hard > 0.38f && light < 0.30f, $"{hard} {light}");
        });
        foreach (DeviceUnit unit in new[] { DeviceUnit.Pda })
            test($"rain, {unit}: nothing pools at the lower edge, it runs over the case and drips off", () =>
            {
                Relief r = Measure(); var w = new Weathering(r, WeatherLook.OnGlass, 5); var look = new WeatherLook(w, unit); float low = -r.Screen.Height / 2f, rim = r.Bottom; int edge = 0, above = 0, fell = 0, times = 0, ran = 0; float longest = 0f, jump = 0f; var was = new Runner[Runoff.Most];
                Run(w, Falling(1f, false), 60f);
                for (float t = 0f; t < 90f; t += Dt)
                {
                    w.Update(Falling(1f, false), Dt); look.Draw(Vector2.UnitY); times++;
                    foreach (Bead b in w.Glass.Beads) if (b.IsThere && b.R > 0.0012f) { if (b.Y < low + 0.005f) edge++; else if (b.Y < low + 0.025f) above++; }
                    for (int i = 0; i < Runoff.Most; i++)
                    {
                        Runner now = w.Off.Runners[i], before = was[i]; was[i] = now; if (!now.IsThere || before.Turn != now.Turn) continue;
                        if (now.Is == RunnerIs.Falling) { if (before.Is != RunnerIs.Falling) { fell++; True(now.At.Y < rim + 0.02f, $"lets go in the middle of the case, {now.At}"); } continue; }
                        ran++; jump = MathF.Max(jump, Vector3.Distance(now.At, before.At)); if (now.Is == RunnerIs.Hanging) longest = MathF.Max(longest, now.Age);
                        if (now.Is == RunnerIs.Running && r.Nearest(now.At.X, now.At.Y) is >= 0 and var at && r.Kind[at] == Ground.Case) True(MathF.Abs(now.At.Z - r.At[at].Z) < 0.003f, $"off the case by {now.At.Z - r.At[at].Z}");
                    }
                }
                True(edge < above / 3, $"{edge / (float)times:F1} at the edge, {above / (float)times:F1} in the four strips above it"); True(fell > 8 && ran > 100, $"{fell} fell"); True(longest < 1.3f, $"hangs for {longest} s"); True(jump < 0.006f, $"jumps by {jump}");
                Run(w, Falling(0f, false), 400f); True(w.IsClear && look.Runners.Count < 20, "never dry");
            });
        test("weather: put away it is clear at once, also half way through", () =>
        {
            foreach (bool snow in new[] { false, true }) { Weathering w = Made(); var look = new WeatherLook(w, DeviceUnit.Pda); Run(w, Falling(1f, snow), 41.3f); look.Draw(Vector2.UnitY); w.Clear(); look.Draw(Vector2.UnitY); True(w.IsClear && w.Cover == 0f && look.Drops.Count + look.Mist.Count + look.Marks.Count + look.Runners.Count + look.Skies.Count + look.Beads.Count + look.Flakes.Count == 0, "something stays"); True(w.Snow.At.SequenceEqual(pda.Low), "the layer stays"); }
        });
        test("weather: it costs little, and makes no garbage", () =>
        {
            foreach (bool snow in new[] { false, true })
            {
                Weathering w = Made(); var look = new WeatherLook(w, DeviceUnit.Pda); Weather hard = Falling(2f, snow); Run(w, hard, 20f); look.Draw(Vector2.UnitY); GC.Collect(); int garbage = GC.CollectionCount(0); long start = Stopwatch.GetTimestamp();
                for (int i = 0; i < 6000; i++) { w.Update(hard, 1f / 100f); look.Draw(Vector2.UnitY); }
                double each = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency / 6000; True(each < 0.25, $"{each:F3} ms a frame"); True(GC.CollectionCount(0) == garbage, "garbage");
            }
        });
        foreach (DeviceUnit unit in new[] { DeviceUnit.Pda }) foreach (WipeStyle style in Enum.GetValues<WipeStyle>())
            test($"wiping, {style}: one smooth sweep from right to left, turning out of view before and after it", () =>
            {
                const float Dt = 1f / 480f;
                foreach ((float pace, float higher) in new[] { (1f, 0f), (0.95f, -0.003f), (1.05f, 0.003f) })
                {
                    var m = new WipeMotion(1); Pose start = m.Now, last = start, speed = default, push = default; Glove? first = null, glove = null; m.Start(style, pace, higher); last = m.Now; True(m.IsOn && m.Wiped == null && m.Style == style, "starts dry");
                    float length = m.Length; int n = 0; True(length is > 2.4f and < 3.6f, $"{length} s"); True(m.Lands < m.Lifts && m.Lifts < length, "in this order");
                    for (; m.IsOn; n++)
                    {
                        m.Update(Dt); Pose now = m.IsOn ? m.Now : last, v = Pose.Add(default, Pose.Add(now, last, -1f), 1f / Dt), a = Pose.Add(default, Pose.Add(v, speed, -1f), 1f / Dt), jolt = Pose.Add(a, push, -1f);
                        // Neither speed nor push jumps, from letting go to taking hold.
                        True(MathF.Abs(v.X) + MathF.Abs(v.Y) + MathF.Abs(v.Z) < 1.8f, $"{v} at {m.Seconds}"); True(MathF.Abs(a.X) < 14f && MathF.Abs(a.Y) < 14f && MathF.Abs(a.Z) < 14f, $"{a} at {m.Seconds}");
                        True(MathF.Abs(jolt.X) < 1.5f && MathF.Abs(jolt.Y) < 1.5f && MathF.Abs(jolt.Z) < 1.5f, $"jolt {jolt} at {m.Seconds}"); True(MathF.Abs(v.HandAngle) < 5f && MathF.Abs(a.HandAngle) < 45f && MathF.Abs(v.Belt) < 105f, $"turns {v} at {m.Seconds}");
                        if (m.Wiped is { } on)
                        {
                            if (glove is { } was) True(was.TipX - on.TipX > -0.0001f, $"goes back at {m.Seconds}");
                            True(on.TipY > on.HeelY + 0.08f, "the fingers point up"); True(now.HandAngle > 0.95f && now.Z < -0.05f, $"flat on the glass at {m.Seconds}"); first ??= on; glove = on;
                        }
                        // It turns over below the case, not in front of the player, and comes and goes below it.
                        True(now.HandAngle is < 0.15f or > 0.75f || now.Y < -0.15f, $"turns in view at {m.Seconds}"); True(now.Y < 0f, "above the case");
                        (last, speed, push) = (now, v, a); True(n < 5000, "ends");
                    }
                    True(first!.Value.TipX - glove!.Value.TipX > 0.08f, $"{first} to {glove}"); Eq(start, m.Now); True(m.Wiped == null, "over");
                }
            });
        test("it never wipes the same way twice in a row, and the light way only when little is on the glass", () =>
        {
            var m = new WipeMotion(4); WipeStyle? last = null; var seen = new HashSet<WipeStyle>(); var lengths = new HashSet<float>();
            for (int i = 0; i < 300; i++) { float cover = i % 2 == 0 ? 0.3f : 0.9f; m.Start(cover); True(m.Style != last, $"twice {last}"); True(cover < 0.5f || m.Style != WipeStyle.Light, "light on a wet glass"); last = m.Style; seen.Add(m.Style); lengths.Add(m.Length); m.Reset(); }
            True(seen.Count == 3 && lengths.Count > 100, $"{seen.Count} ways, {lengths.Count} lengths");
            string Order(int seed) { var w = new WipeMotion(seed); return string.Concat(Enumerable.Range(0, 20).Select(_ => { w.Start(0.3f); string name = $"{w.Style}{w.Length}"; w.Reset(); return name; })); }
            Eq(Order(7), Order(7)); True(Order(7) != Order(8), "always the same");
        });
        test("the PDA is offered to the glove without a jump, and goes back when it is interrupted", () =>
        {
            foreach (WipeStyle style in Enum.GetValues<WipeStyle>())
            {
                var m = new WipeMotion(1); Eq(default, m.Give); m.Start(style); Pose last = m.Give; float most = 0f;
                void Step(Action go) { go(); Pose now = m.Give; True(MathF.Abs(now.Yaw - last.Yaw) < 0.3f && MathF.Abs(now.Pitch - last.Pitch) < 0.2f && MathF.Abs(now.Z - last.Z) < 0.0008f && MathF.Abs(now.X - last.X) < 0.0006f, $"jumps at {m.Seconds}"); most = MathF.Max(most, m.Offered); last = now; }
                while (m.IsOn) Step(() => m.Update(0.004f)); True(most > 0.99f, "never offered"); Eq(default, m.Give);
                m.Start(style); while (m.Seconds < m.Lands + 0.25f) Step(() => m.Update(0.004f)); True(m.Offered > 0.9f, "offered"); for (int i = 0; i < 100; i++) Step(() => m.Interrupt(0.004f)); True(m.Offered == 0f && m.IsOn, "goes back"); m.Reset(); Eq(default, m.Give);
            }
        });
        test("each way clears the middle of the glass, and only where the glove goes", () =>
        {
            foreach (DeviceUnit unit in new[] { DeviceUnit.Pda }) foreach (WipeStyle style in Enum.GetValues<WipeStyle>())
            {
                Area s = unit.Screen; float wide = s.Width / 0.168f, high = s.Height / 0.1108f;
                var g = new WetGlass(90, s.Width / 2f, s.Height / 2f, 3); for (int i = 0; i < 1200; i++) g.Update(new Weather(1f, false, 0f, -0.95f), 1f / 30f);
                float wet = g.Cover; var m = new WipeMotion(1); var hands = new List<Glove>(); m.Start(style); while (m.IsOn) { m.Update(1f / 30f); if (m.Wiped?.Moved(-s.X, -s.Y) is { } now) { hands.Add(now); g.Wipe(now); } }
                bool Under(Bead b) => hands.Any(h => h.Covers(b.X, b.Y)); True(g.Beads.Where(b => b.IsThere && Under(b)).All(b => b.R < 0.0009f), "left some"); True(g.Beads.Any(b => b.R > 0.001f && !Under(b)), "took drops it never touched"); True(g.Mist.All(m => m.R <= 0f || !hands[^1].Covers(m.X, m.Y)), "left mist");
                for (float x = -0.03f; x <= 0.041f; x += 0.01f) for (float y = -0.02f; y <= 0.041f; y += 0.01f) True(hands.Any(h => h.Covers(x * wide, y * high)), $"{unit} {style} misses {x:F2}, {y:F2}");
                g.Update(new Weather(0f, false, 0f, -1f), 1f / 30f); True(g.Cover < 0.45f * wet, $"{unit} {style}: {wet} to {g.Cover}");
            }
        });
        test("it is wiped when it is wet and the hands are free, and not again at once", () =>
        {
            True(WipeMotion.IsDue(0.6f, 2f, 60f, true), "wet"); True(!WipeMotion.IsDue(0.3f, 9f, 60f, true), "a few drops"); True(!WipeMotion.IsDue(0.6f, 1f, 60f, true), "in use"); True(WipeMotion.IsDue(0.9f, 1f, 60f, true), "very wet"); True(!WipeMotion.IsDue(1f, 9f, 10f, true), "just wiped");
            True(WipeMotion.IsDue(0.4f, 2f, 100f, true) && !WipeMotion.IsDue(0.3f, 9f, 1000f, true), "a light rain, after a while"); True(!WipeMotion.IsDue(1f, 60f, 1000f, false) && !WipeMotion.IsDue(0f, 60f, 1000f, false) && !WipeMotion.IsDue(0f, 60f, 1000f, true), "in dry weather, or with a clean screen");
        });
    }

    private static void Eq<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"expected {expected}, got {actual}"); }
}
