using FieldTerminal.Core;

/// <summary>The task filters, and the movements of JoelHauser with his own tests for them.</summary>
static class MotionTests
{
    private const float Dt = 1f / 60f;
    private static void True(bool ok, string why) { if (!ok) throw new Exception(why); }
    private static void Same<T>(T expected, T actual) => Eq(expected, actual);
    private static void Eq<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"expected {expected}, got {actual}"); }

    public static void Run(Action<string, Action> test)
    {
        test("the filters pick where a task can be done, and the keys lead to them and back", () =>
        {
            PdaTask[] tasks = [new("here", "a", "bigmap", []), new("any", "b", "any", []), new("other", "c", "Woods", [])];
            Eq("here,any,other", string.Join(',', ShownTasks.All.Of(tasks, "bigmap").Select(t => t.Id)));
            Eq("here,other", string.Join(',', new ShownTasks(true, false, true).Of(tasks, "bigmap").Select(t => t.Id)));
            Eq(0, new ShownTasks(false, false, false).Of(tasks, "bigmap").Count);
            var f = new FilterCursor();
            Eq(false, f.Move(1, true, 3)); Eq(false, f.Move(-1, false, 3)); Eq(false, f.Pick(1)); Eq(false, f.IsOn);
            Eq(true, f.Move(-1, true, 3)); Eq(true, f.IsOn); Eq(false, f.Pick(-1)); Eq(true, f.Pick(1)); Eq(TaskPlace.Any, f.Place); Eq(true, f.Pick(1)); Eq(false, f.Pick(1)); Eq(TaskPlace.Other, f.Place);
            Eq(true, f.Move(-1, true, 3)); Eq(true, f.IsOn); Eq(true, f.Move(1, true, 0)); Eq(true, f.IsOn); // nothing below to go to
            Eq(true, f.Move(1, true, 3)); Eq(false, f.IsOn); f.Move(-1, true, 3); Eq(TaskPlace.Other, f.Place); f.Leave(); Eq(false, f.IsOn);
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
        test("the right hand comes from beside the case and closes last", () =>
        {
            {
                (float X, float Y, float Z) from = HandJoin.Beside(0f); float before = 1f;
                for (float t = 0f; t <= 1f; t += 0.01f) { float x = HandJoin.Beside(t).X; True(x <= before + 1e-6f && (HandJoin.Reach(t) > 0.99f || HandJoin.Low(t) > 0.70f && x > 0.99f * from.X) && (HandJoin.Grip(t) < 0.01f || x < 0.90f * from.X && HandJoin.Low(t) < 0.35f), $"at {t}"); before = x; }
                True(HandJoin.Beside(1f) == (0f, 0f, 0f), "ends on the case");
            }
            True(HandJoin.Grip(1f) == 1f && HandJoin.Reach(1f) == 1f && HandJoin.Low(1f) == 0f && HandJoin.Low(0f) == 1f, "ends on the case");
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
            True(most > 0.45f && p.X < -0.35f && p.Lift > 0.95f, $"{most} {p.X}"); float t = 0f; p.Start(PadKey.Left); while (!p.Update(Dt)) t += Dt; True(t < 0.32f, $"took {t}"); p.Stroll(null); for (int i = 0; i < 400; i++) p.Update(Dt); True(p.IsIdle, "at rest");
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
        test("the hand beside the gun turns without a jolt, at any frame rate", () =>
        {
            foreach (float speed in new[] { 60f, 120f, 200f, 350f, -120f, -200f })
            {
                float end = 0f;
                foreach (int rate in new[] { 30, 60, 144 })
                {
                    var trail = new TurnTrail();
                    float before = 0f, slip = 0f, most = 0f, dt = 1f / rate;
                    for (float t = 0f; t < 3f; t += dt)
                    {
                        float view = t < 1f ? speed : 0f;
                        trail.Update(view, 0f, dt);
                        float world = (trail.Yaw - before) / dt + view; // the hand's own speed
                        if (t > 0f && MathF.Abs(speed) <= 200f && rate == 60) most = MathF.Max(most, MathF.Abs(world - slip) / dt);
                        (before, slip) = (trail.Yaw, world);
                        True(trail.Yaw <= TurnTrail.Right * 1.26f && trail.Yaw >= -TurnTrail.Left * 1.26f, $"{speed}: {trail.Yaw} degrees off");
                        if (rate == 60 && MathF.Abs(t - 1.1f) < dt / 2f) end = trail.Yaw;
                    }
                    True(MathF.Abs(trail.Yaw) < 0.05f, $"does not come to rest, {trail.Yaw}");
                    True(most < 3400f, $"{speed}: a jolt of {most} degrees/s2");
                }
                True(MathF.Sign(end) == MathF.Sign(speed), $"{speed}: it stops dead, {end}");
            }
        });
        test("the colours of the maps stand for the right things, also a little off", () =>
        {
            Same(MapPart.Ground, MapInk.PartOf(0x1F5054));
            Same(MapPart.Rock, MapInk.PartOf(0xDDD6B6));
            Same(MapPart.Water, MapInk.PartOf(0x4B6A97));
            Same(MapPart.Danger, MapInk.PartOf(0xF30000));
            Same(MapPart.Wall, MapInk.PartOf(0x050502));
            Same(MapPart.Water, MapInk.PartOf(0x337BCC));
            Same(MapPart.Other, MapInk.PartOf(0x8C737C));
        });
        test("on paper water is bluer than the ground, whatever the accent is", () =>
        {
            int Blue(int rgb) => (rgb & 255) - (rgb >> 16 & 255);
            foreach (PdaTheme look in Enum.GetValues<PdaTheme>())
            {
                PageColours page = Themes.Page(look, default, default); var ink = new MapInk(page);
                if (page.Light) True(Blue(ink.Land(0x4A6B96)) > Blue(ink.Land(0x1F5054)) + 20, $"{look}: {ink.Land(0x4A6B96):X6} on {ink.Land(0x1F5054):X6}");
            }
        });
        test("roads, water, buildings and minefields can be told from the ground with every theme", () =>
        {
            foreach ((string name, PageColours page) in Pages())
            {
                var ink = new MapInk(page);
                int ground = ink.Land(0x1F5054);
                foreach ((string what, int rgb, int least) in new[] { ("road", 0x888888, 110), ("water", 0x4A6B96, 24), ("building", 0x1A2632, 60), ("floor", 0x70777F, 60), ("mines", 0xFF0000, 100), ("stairs", 0xFFD700, 100), ("rock", 0xDCD5B6, 40), ("forest", 0x144043, 10) })
                    True(Far(ground, ink.Land(rgb)) >= least, $"{name}: {what} {ink.Land(rgb):X6} on {ground:X6}, {Far(ground, ink.Land(rgb))}");
                True(Far(ink.Land(0x70777F), ink.Land(0x000000)) >= 90, $"{name}: walls on a floor");
            }
        });
        test("markers can be seen on the ground, and open, closed and unknown are not the same", () =>
        {
            foreach ((string name, PageColours page) in Pages())
            {
                var ink = new MapInk(page);
                int ground = ink.Land(0x1F5054), open = ink.Marker(0x00FF00), closed = ink.Marker(0xFF0000), other = ink.Marker(0xFFEB03);
                foreach (int marker in new[] { open, closed, other, ink.Marker(0xFFFFFF), ink.Marker(0x1A9999) })
                    True(Math.Abs(MapInk.Light(marker) - MapInk.Light(ground)) > 0.2f, $"{name}: {marker:X6} on {ground:X6}");
                True(Far(open, closed) > 60 && Far(closed, other) > 60 && Far(open, other) > 40, $"{name}: {open:X6} {closed:X6} {other:X6}");
            }
        });
        test("eye adaptation of a mod is evened out, with and without automatic brightness, and nothing changes without one", () =>
        {
            float Seen(bool on, float? exposure) { var glow = new ScreenGlow(); glow.Update(on, -3f, exposure, 0.5f, 1.8f, 1f); return glow.Now * (exposure ?? ScreenLight.Usual); }
            True(Math.Abs(Seen(false, null) - ScreenLight.Usual) < 0.01f, "nothing changes");
            foreach (bool on in new[] { false, true }) foreach (float exposure in new[] { 0.5f, 0.7f, 1.4f }) True(Math.Abs(Seen(on, exposure) / Seen(on, null) - 1f) < 0.02f, $"{on}, {exposure}: {Seen(on, exposure)}");
        });
        test("the light around the player: sun, shade, clouds, dusk, night, rooms", () =>
        {
            float sun = Surroundings.Stops(0.7f, 0f, 1f, true, false), shade = Surroundings.Stops(0.7f, 0f, 0.6f, false, false), grey = Surroundings.Stops(0.7f, 1f, 1f, false, false), dusk = Surroundings.Stops(0f, 0f, 1f, false, false),
                night = Surroundings.Stops(-0.5f, 0f, 1f, false, false), window = Surroundings.Stops(0.7f, 0f, 0.2f, false, true), room = Surroundings.Stops(0.7f, 0f, 0f, false, true), dark = Surroundings.Stops(-0.5f, 0f, 0f, false, true);
            float[] order = [sun, shade, window, room]; for (int i = 1; i < order.Length; i++) True(order[i] < order[i - 1] - 0.3f, $"{i}: {string.Join(" ", order)}");
            True(grey < sun - 0.8f && grey > window && dusk < shade && night < dusk && dark >= room - 0.01f, $"{dusk} {night} {dark}");
            True(ScreenGlow.Part(sun) > 0.98f && ScreenGlow.Part(night) < 0.02f && ScreenGlow.Part(room) is > 0.1f and < 0.4f, "from one end of the screen's range to the other");
            for (float s = -1f, before = -99f; s <= 1f; s += 0.01f) { float now = Surroundings.Stops(s, 0.3f, 1f, false, false); True(now >= before - 0.04f && now - before < (before < -90f ? 999f : 1.2f), $"{s}: {before} to {now}"); before = now; }
        });
    }

    private static IEnumerable<(string Name, PageColours Page)> Pages()
    {
        foreach (PdaTheme theme in Enum.GetValues<PdaTheme>()) if (theme != PdaTheme.Own) yield return (theme.ToString(), Themes.Page(theme, default, default));
        foreach (PdaAccent accent in Enum.GetValues<PdaAccent>()) foreach (PdaTone tone in Enum.GetValues<PdaTone>()) yield return ($"{accent} on {tone}", Themes.Page(PdaTheme.Own, accent, tone));
    }

    private static int Far(int a, int b) => Math.Abs((a >> 16 & 255) - (b >> 16 & 255)) + Math.Abs((a >> 8 & 255) - (b >> 8 & 255)) + Math.Abs((a & 255) - (b & 255));
}
