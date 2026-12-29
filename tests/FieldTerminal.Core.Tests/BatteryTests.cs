using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using FieldTerminal.Core;

/// <summary>The battery: what is left, which one goes in, the screen without power, and the movement of a change.</summary>
static class BatteryTests
{
    private static void True(bool value, string what) { if (!value) throw new Exception($"not true: {what}"); }
    private static void Eq<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"expected {expected}, got {actual}"); }
    private static void Near(float expected, float actual, float by) { if (Math.Abs(expected - actual) > by) throw new Exception($"expected {expected}, got {actual}"); }

    private static readonly BatteryShape[] Shapes = [BatteryShape.Cells, BatteryShape.Green, BatteryShape.Pack];
    private static IEnumerable<(BatteryShape? Old, BatteryShape New, bool Cover)> Pairs => new[] { true, false }.SelectMany(cover => new BatteryShape?[] { null, BatteryShape.Cells, BatteryShape.Green, BatteryShape.Pack }.SelectMany(o => Shapes.Select(n => (o, n, cover))));
    private static BatteryPart[] Parts(in ChangeState s) => [s.Old1, s.Old2, s.New1, s.New2];

    /// <summary>About where the right wrist is from the eyes, at the battery and on its way.</summary>
    private static System.Numerics.Vector3 Wrist(in ChangeState s) => System.Numerics.Vector3.Lerp(new(s.X + 0.184f, s.Y - 0.032f, s.Z + 0.257f), new(s.Arm.X, s.Arm.Y, s.Arm.Z), s.Free);

    public static void Run(Action<string, Action> test)
    {
        test("a battery lasts as long as its minutes, and only says 0 when nothing is left", () =>
        {
            foreach (BatteryType b in Batteries.All)
            {
                float left = 100f;
                for (int i = 0; i < b.Minutes * 60 / 2; i++) left = PdaItem.Drain(left, 100f, 1f, b.Minutes);
                Near(50f, left, 0.1f);
            }
            Eq(0f, PdaItem.Drain(1f, 100f, 1e6f, 20f)); Eq(30f, PdaItem.Drain(30f, 100f, 0f, 20f)); Eq(30f, PdaItem.Drain(30f, 100f, 1f, 0f));
            Eq(100, PdaItem.Percent(100f, 100f)); Eq(1, PdaItem.Percent(0.01f, 100f)); Eq(0, PdaItem.Percent(0f, 100f)); Eq(50, PdaItem.Percent(30f, 60f)); Eq(0, PdaItem.Percent(5f, 0f));
        });
        test("Flogger's line in the menu of the PDA is short, and keeps what it sells for", () =>
        {
            Eq("Quick sell (2 items, ~136,697 ₽)", PdaItem.ShortSell("Quick sell (2 items, ~136,697 ₽, ~89,417 ₽ lost to flea locks)"));
            Eq("Quick sell (Prapor 47,000 ₽)", PdaItem.ShortSell("Quick sell (Prapor 47,000 ₽, flea locked ~89,417 ₽)"));
            Eq("Quick sell (can't be sold)", PdaItem.ShortSell("Quick sell (can't be sold, flea locked ~89,417 ₽)"));
            foreach (string same in new[] { "", "Quick sell", "Quick sell (2 items)", "Quick sell (2 items, ~136,697 ₽)", "Quick sell (flea ~5 ₽)", "lost to flea locks)" }) Eq(same, PdaItem.ShortSell(same));
        });
        test("three batteries, each with its own look and a time inside the range of the settings", () =>
        {
            Eq(3, Batteries.All.Count); Eq(3, Batteries.All.Select(b => b.Template).Distinct().Count()); Eq(3, Batteries.All.Select(b => b.Shape).Distinct().Count());
            Eq("20 45 180", string.Join(" ", Batteries.All.Select(b => b.Minutes))); Eq("GreenBat", Batteries.Of("5e2aedd986f7746d404f3aa4")!.Name); Eq(true, Batteries.Of(null) == null);
            Eq(true, Batteries.All.All(b => b.Minutes >= Batteries.LeastMinutes && b.Minutes <= Batteries.MostMinutes));
            Eq(true, Batteries.LeastLife is > 0f and < 1f && Batteries.MostLife > 1f);
        });
        test("the fullest battery goes in, of equal ones the one that lasts longer, and none that is not better", () =>
        {
            BatteryLeft aa = new(1f, 20f), half = new(0.5f, 90f), green = new(1f, 180f), empty = new(0f, 0f);
            Eq(2, Batteries.Choose(null, [aa, half, green, empty])); Eq(0, Batteries.Choose(new(0.3f, 54f), [aa, half])); Eq(1, Batteries.Choose(aa, [empty, half]));
            Eq(-1, Batteries.Choose(green, [aa, half, green])); Eq(-1, Batteries.Choose(null, [empty])); Eq(-1, Batteries.Choose(null, []));
        });
        test("a low battery warns once at 20 and once at 5, and again with another battery", () =>
        {
            var low = new LowBattery();
            Eq(0, low.Step(50)); Eq(20, low.Step(20)); Eq(0, low.Step(20)); Eq(0, low.Step(6)); Eq(5, low.Step(5)); Eq(0, low.Step(0));
            Eq(0, low.Step(null)); Eq(20, low.Step(15)); Eq(0, low.Step(90)); Eq(5, low.Step(3));
        });
        test("without power the thumb tries once, the screen says why, and starts slowly when there is a charged battery", () =>
        {
            var power = new PowerSwitch(); var battery = new BatteryPower(); string? inside = null; bool charged = false; int presses = 0; var news = new List<PowerNews>();
            void Go(float seconds) { for (int i = 0; i < seconds * 60; i++) { if (power.Update(1f / 60f, battery.Wants(true, charged), true)) presses++; PowerNews n = battery.Step(1f / 60f, power, inside, charged); if (n != PowerNews.Nothing) news.Add(n); } }
            Go(1f); Eq(1, presses); Eq(false, power.IsLit); Eq(true, battery.SaysWhy); Go(3.5f); Eq(true, battery.SaysWhy); Go(1.5f); Eq(1, presses); Eq(false, battery.SaysWhy);
            battery.Ask(); Go(3f); Eq(2, presses);
            (inside, charged) = ("a", true); Go(2f); Eq(3, presses); Eq(true, power.IsLit); Eq(PowerNews.StartsUp, news.Last()); int n0 = news.Count; Go(3f); Eq(n0, news.Count);
            charged = false; Go(3f); Eq(PowerNews.Dies, news.Last()); Eq(false, power.IsLit); Eq(3, presses);
        });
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
            foreach ((BatteryShape? old, BatteryShape fresh, bool cover) in Pairs)
            {
                var c = new BatteryChange(); c.Start(old, fresh, cover); int swaps = 0, steps = 0; var heard = new List<ChangeCue>(); ChangeState last = c.Now;
                while (c.IsOn && steps++ < 2000)
                {
                    if (c.Step(1f / 120f)) { swaps++; Eq(1f, c.Now.Turn); Eq(cover ? 1f : 0f, c.Now.Cover); }
                    heard.AddRange(c.Heard.Select(h => h.Cue));
                    ChangeState now = c.IsOn ? c.Now : c.At(c.Seconds);
                    System.Numerics.Vector3 moved = Wrist(now) - Wrist(last); float hand = Math.Abs(moved.X) + Math.Abs(moved.Y) + Math.Abs(moved.Z), case_ = Math.Abs(now.Look.X - last.Look.X) + Math.Abs(now.Look.Y - last.Look.Y) + Math.Abs(now.Look.Z - last.Look.Z);
                    if (hand > 0.022f || case_ > 0.009f || Math.Abs(now.Work - last.Work) > 0.035f && now.Look.Y > -0.25f || Math.Abs(now.Cover - last.Cover) > 0.08f || Math.Abs(now.Yaw - last.Yaw) + Math.Abs(now.Pitch - last.Pitch) + Math.Abs(now.Roll - last.Roll) > 3f) throw new Exception($"{old} to {fresh}{(cover ? "" : ", no cover")}: it jumped");
                    foreach ((BatteryPart x, BatteryPart y) in Parts(last).Zip(Parts(now), (x, y) => (x, y)))
                        if (x.Seen && y.Seen) { if (Math.Abs(x.X - y.X) + Math.Abs(x.Y - y.Y) + Math.Abs(x.Z - y.Z) > 0.026f) throw new Exception($"{old} to {fresh}{(cover ? "" : ", no cover")}: a battery jumped"); }
                        else if (x.Seen != y.Seen && !(now.Free >= 1f && Wrist(now).Y < -0.40f)) throw new Exception($"{old} to {fresh}{(cover ? "" : ", no cover")}: a battery came or went in view");
                    last = now;
                }
                Eq(1, swaps); Eq(1, heard.Count(h => h == ChangeCue.Swap)); foreach (ChangeCue one in new[] { ChangeCue.Cover, ChangeCue.Shut, ChangeCue.Close }) Eq(cover ? 1 : 0, heard.Count(h => h == one)); if (cover) Eq(true, heard.IndexOf(ChangeCue.Shut) < heard.IndexOf(ChangeCue.Close)); Eq(old == null ? 0 : old == BatteryShape.Pack ? 1 : 2, heard.Count(h => h == ChangeCue.Out)); True(c.Seconds > (cover ? 5.5f : 3.5f) && c.Seconds < 9f, $"{c.Seconds} s");
                Near(0f, Math.Abs(last.Turn) + last.Work + last.Cover + Math.Abs(last.Look.X) + Math.Abs(last.Look.Y) + Math.Abs(last.Look.Z) + Math.Abs(last.Look.Pitch) + Math.Abs(last.Look.Yaw), 1e-3f);
                Eq((true, 0f, 0f, 0f), (last.New1.Seen, last.New1.Y, last.New1.Z, last.New1.Yaw)); Eq(fresh != BatteryShape.Pack, last.New2.Seen); Eq(false, last.Old1.Seen);
            }
        });
        test("a battery change is one flow: the hand is never still for longer than a press, and starts and stops softly", () =>
        {
            foreach ((BatteryShape? old, BatteryShape fresh, bool cover) in Pairs)
            {
                var c = new BatteryChange(); c.Start(old, fresh, cover); const float H = 1f / 60f; float still = 0f, longest = 0f;
                System.Numerics.Vector3 At(float t) { ChangeState s = c.At(t); return Wrist(s); }
                for (float t = 1.05f; t < c.Seconds - 0.95f; t += H) // before and after, that hand holds the case
                {
                    ChangeState a = c.At(t), b = c.At(t + H);
                    bool rests = (At(t + H) - At(t)).Length() / H < 0.008f && Math.Abs(a.Yaw - b.Yaw) / H < 6f && Math.Abs(a.Gap - b.Gap) / H < 0.3f;
                    still = rests ? still + H : 0f; longest = Math.Max(longest, still);
                    float pull = (At(t + H) - 2f * At(t) + At(t - H)).Length() / H / H; if (pull > 30f) throw new Exception($"{old} to {fresh}{(cover ? "" : ", no cover")}: a jerk at {t:F2} s, {pull:F0} m/s²");
                }
                if (longest > 0.20f) throw new Exception($"{old} to {fresh}{(cover ? "" : ", no cover")}: still for {longest:F2} s");
            }
        });
        test("the arm on its way turns and bends only as far, and as fast, as a real one", () =>
        {
            foreach ((BatteryShape? old, BatteryShape fresh, bool cover) in Pairs)
            {
                var c = new BatteryChange(); c.Start(old, fresh, cover); const float H = 1f / 120f;
                for (float t = 0f; t < c.Seconds; t += H)
                {
                    ChangeState s = c.At(t), next = c.At(t + H); if (s.Free <= 0f) continue;
                    if (s.Free > 1.0001f || s.Arm.Turn is < -75f or > 97f || s.Arm.Bend is < -45f or > 45f || Math.Abs(s.Arm.Tilt) > 20f) throw new Exception($"{old} to {fresh}{(cover ? "" : ", no cover")}: at {t:F2} s {s.Free} {s.Arm}");
                    if (Math.Abs(next.Arm.Turn - s.Arm.Turn) / H > 250f || Math.Abs(next.Arm.Bend - s.Arm.Bend) / H > 150f) throw new Exception($"{old} to {fresh}{(cover ? "" : ", no cover")}: a twist at {t:F2} s");
                }
            }
        });
        test("the PDA is turned over only out of view", () =>
        {
            foreach ((BatteryShape? old, BatteryShape fresh, bool cover) in Pairs)
            {
                var c = new BatteryChange(); c.Start(old, fresh, cover);
                for (float t = 0f; t < c.Seconds; t += 1f / 120f)
                {
                    ChangeState s = c.At(t);
                    if (s.Turn is > 0.001f and < 0.999f || s.Turn < 1f && s.Work > 0.001f) True(s.Look.Y < -0.255f, $"{old} to {fresh}{(cover ? "" : ", no cover")}: to be seen at {t:F2} s: {s.Turn} {s.Work} at {s.Look.Y}");
                    if (s.Cover > 0f) True(s.Look.Y > -0.02f && s.Turn >= 1f, $"{old} to {fresh}{(cover ? "" : ", no cover")}: not up yet at {t:F2} s");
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
            foreach ((BatteryShape? old, BatteryShape fresh, bool cover) in Pairs)
            {
                var c = new BatteryChange(); c.Start(old, fresh, cover);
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
            foreach ((BatteryShape? old, BatteryShape fresh, bool cover) in Pairs)
            {
                var c = new BatteryChange(); c.Start(old, fresh, cover); ChangeState last = c.At(0f);
                for (float t = 0f; t < c.Seconds; t += 1f / 240f)
                {
                    ChangeState s = c.At(t);
                    if (s.Cover != last.Cover) { Near(0f, s.Z, 0.0015f); Near(-BatteryChange.CoverSlide * s.Cover, s.Y, 0.0015f); }
                    foreach (BatteryPart p in Parts(s)) if (p.Seen && p.Held && p.Y > -0.02f && p.Z > 0.0025f) throw new Exception($"{old} to {fresh}{(cover ? "" : ", no cover")}: a battery is {p.Z * 1000f:F1} mm too deep at {t:F2} s");
                    last = s;
                }
            }
        });
        test("interrupted before the new battery is in, the old one goes back; afterwards the change is finished", () =>
        {
            foreach (bool cover in new[] { true, false }) foreach (float at in cover ? new[] { 0.3f, 1.8f, 3f, 4.1f } : new[] { 0.3f, 1.3f, 1.8f, 3f })
            {
                var c = new BatteryChange(); c.Start(BatteryShape.Green, BatteryShape.Pack, cover); bool swapped = false; ChangeState last = default;
                for (float t = 0; t < at; t += 1f / 120f) swapped |= c.Step(1f / 120f);
                c.End(3f);
                for (int i = 0; i < 600 && c.IsOn; i++) { last = c.Now; swapped |= c.Step(1f / 120f); }
                Eq(false, swapped); Eq(false, c.IsOn); Eq((true, 0f), (last.Old1.Seen, last.Old1.Y)); Eq(false, last.New1.Seen);
            }
            var d = new BatteryChange(); d.Start(BatteryShape.Green, BatteryShape.Green); int n = 0; while (!d.Step(1f / 60f)) n++;
            d.End(3f); int rest = 0; while (d.IsOn) { Eq(false, d.Step(1f / 60f)); rest++; }
            Eq(true, rest < 70 && n > 200);
        });
        test("the battery on the screen changes its colour, and its number can be read in every theme", () =>
        {
            foreach (PdaStyle ui in Enum.GetValues<PdaStyle>()) foreach (PdaTheme theme in Enum.GetValues<PdaTheme>()) foreach (PdaAccent accent in Enum.GetValues<PdaAccent>())
            {
                PageColours page = Themes.Page(ui, theme, accent, PdaTone.Charcoal);
                foreach (PdaBatteryColours colours in Enum.GetValues<PdaBatteryColours>()) for (int left = 0; left <= 100; left++)
                {
                    (int kept, int used, int number) = BatteryLook.Solid(left, colours, ui == PdaStyle.Handheld ? page with { Accent = page.Ink } : page);
                    float Away(int ground) => Math.Abs(PageColours.Shine(ground) - PageColours.Shine(number));
                    True(Away(used) > 0.24f, $"{ui} {theme} {accent} {colours} {left}: number on the grey {Away(used)}");
                    if (left > 30) True(Away(kept) > 0.20f, $"{ui} {theme} {accent} {colours} {left}: number on the charge {Away(kept)}");
                    float bar = Math.Abs(PageColours.Shine(BatteryLook.OnTitle(left, colours, page)) - PageColours.Shine(page.Accent));
                    if (ui == PdaStyle.Handheld) True(bar >= 0.12f, $"{theme} {accent} {colours} {left}: the charge on the title {bar}");
                }
                True(BatteryLook.Colour(100, PdaBatteryColours.Theme, page) == page.Accent && BatteryLook.Colour(5, PdaBatteryColours.Theme, page) == page.Rust, "theme");
            }
            True(BatteryLook.Filled(0) == 0f && BatteryLook.Filled(1) > 0.05f && BatteryLook.Filled(50) == 0.5f && BatteryLook.Filled(100) == 1f, "filled");
        });
    }
}
