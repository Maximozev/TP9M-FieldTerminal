using FieldTerminal.Core;

internal static class RaidTests
{
    private static void Eq<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"expected {expected}, got {actual}");
    }

    private static Kill K(KillKind kind) => new(kind, "", "", 0f, false);

    private class Old { public string Show(string a, int b) => a + b; }
    private enum Kinds { Main, Mini }
    private class Base { private readonly int _hidden = 7; public int Seen => _hidden; }
    private sealed class Newer : Base
    {
        public string Show(string a, int b, bool c = false) => a + b + c;
        public string Show(int b) => "wrong" + b;
        public string Kind(Kinds kind) => kind.ToString();
    }
    private sealed class Wheel { public void Turn() { } }
    private sealed class Middle(Outer outer) { public Outer Back = outer; private readonly object _renamed = new Wheel(); public bool Used => _renamed != null; }
    private sealed class Outer { private readonly Middle _middle; public Outer() => _middle = new Middle(this); public bool Used => _middle != null; }

    public static void Run(Action<string, Action> test)
    {
        test("pages go one by one and stop at the ends", () =>
        {
            Func<PdaPage, bool> all = _ => true;
            Eq(PdaPage.Tasks, PdaPages.Beside(PdaPage.Map, 1, all)); Eq(PdaPage.Notices, PdaPages.Beside(PdaPage.Tasks, 1, all));
            Eq(PdaPage.Settings, PdaPages.Beside(PdaPage.Stats, 1, all)); Eq(PdaPage.Settings, PdaPages.Beside(PdaPage.Settings, 1, all)); Eq(PdaPage.Map, PdaPages.Beside(PdaPage.Map, -1, all));
            Eq(PdaPage.Tasks, PdaPages.Beside(PdaPage.Tasks, 0, all)); Eq(PdaPage.Map, PdaPages.After(PdaPage.Settings, all));
        });
        test("pages that are switched off are skipped", () =>
        {
            Func<PdaPage, bool> noNotices = p => p != PdaPage.Notices, two = p => p is PdaPage.Map or PdaPage.Tasks;
            Eq(PdaPage.Stats, PdaPages.Beside(PdaPage.Tasks, 1, noNotices)); Eq(PdaPage.Tasks, PdaPages.Beside(PdaPage.Stats, -1, noNotices));
            Eq(PdaPage.Stats, PdaPages.After(PdaPage.Tasks, noNotices));
            Eq(PdaPage.Tasks, PdaPages.Beside(PdaPage.Tasks, 1, two)); Eq(PdaPage.Map, PdaPages.After(PdaPage.Tasks, two));
        });
        test("what was done before the raid is no news", () =>
        {
            var n = new RaidNotices();
            Eq(false, n.IsNews("a", true)); Eq(false, n.IsNews("b", false)); n.EndFirstLook();
            Eq(false, n.IsNews("a", true)); Eq(true, n.IsNews("b", true)); Eq(false, n.IsNews("b", true));
        });
        test("an objective that is undone and done again is shown once", () =>
        {
            var n = new RaidNotices(); n.IsNews("a", false); n.EndFirstLook();
            Eq(true, n.IsNews("a", true)); Eq(false, n.IsNews("a", false)); Eq(false, n.IsNews("a", true));
        });
        test("a task that starts in the raid brings no old news, an achievement does", () =>
        {
            var n = new RaidNotices(); n.EndFirstLook();
            Eq(false, n.IsNews("objective", true)); Eq(true, n.IsNews("achievement", true, newMeansDone: true));
        });
        test("newest notice first, unread until looked at", () =>
        {
            var n = new RaidNotices();
            n.Add(new Notice(NoticeKind.Subtask, "1", "", "", "", 1f)); n.Add(new Notice(NoticeKind.Achievement, "2", "", "", "", 2f));
            Eq("2", n.All[0].Id); Eq(2, n.Unread); n.MarkRead(); Eq(0, n.Unread); Eq(2, n.All.Count);
        });
        test("time of a notice", () => { Eq("Just now", RaidNotices.Ago(59f)); Eq("1 min ago", RaidNotices.Ago(60f)); Eq("12 min ago", RaidNotices.Ago(779f)); });
        test("kinds of enemies", () =>
        {
            Eq(KillKind.Pmc, RaidStats.Kind("Bear", "pmcBEAR", false, false)); Eq(KillKind.Pmc, RaidStats.Kind("Savage", "pmcUSEC", false, false));
            Eq(KillKind.Scav, RaidStats.Kind("Savage", "assault", false, false)); Eq(KillKind.Scav, RaidStats.Kind("Savage", "cursedAssault", false, false));
            Eq(KillKind.Sniper, RaidStats.Kind("Savage", "marksman", false, false)); Eq(KillKind.Boss, RaidStats.Kind("Savage", "bossKilla", true, false));
            Eq(KillKind.Guard, RaidStats.Kind("Savage", "followerGluharAssault", false, true)); Eq(KillKind.Guard, RaidStats.Kind("Savage", "bossBoarSniper", true, false));
            Eq(KillKind.Raider, RaidStats.Kind("Savage", "pmcBot", false, false)); Eq(KillKind.Rogue, RaidStats.Kind("Savage", "exUsec", false, false));
            Eq(KillKind.Cultist, RaidStats.Kind("Savage", "sectantPriest", true, false)); Eq(KillKind.Other, RaidStats.Kind("Savage", "infectedAssault", false, false));
        });
        test("kill rows: three always, others when there are some", () =>
        {
            Eq("Scav0 Pmc0 Boss0", Row([])); Eq("Scav2 Pmc0 Boss0 Rogue1", Row([K(KillKind.Scav), K(KillKind.Rogue), K(KillKind.Scav)]));
            static string Row(Kill[] kills) => string.Join(" ", RaidStats.Rows(kills).Select(r => $"{r.Kind}{r.Count}"));
        });
        test("worth: attachments count with their weapon", () =>
        {
            Eq((900.0, "gun", 600.0), RaidStats.Worth([new("gun", "gun", 200), new("sight", "gun", 400), new("card", "card", 300)]));
            Eq((0.0, "", 0.0), RaidStats.Worth([])); Eq((0.0, "", 0.0), RaidStats.Worth([new("x", "x", 0)]));
        });
        test("the most valuable find leaves out what was brought", () =>
        {
            Valued gun = new("gun", "gun", 900), sight = new("sight", "gun", 400), rounds = new("r1", "gun", 300, "9x19", 30, true);
            var brought = new Brought([gun, sight, rounds]);
            Eq((0.0, "", 0.0), RaidStats.Worth(brought.Found([gun, sight, rounds])));
            Eq((0.0, "", 0.0), RaidStats.Worth(brought.Found([sight, gun]))); // dropped and picked up again
            Eq((0.0, "", 0.0), RaidStats.Worth(brought.Found([new("r1", "r1", 100, "9x19", 10, true), new("r2", "r2", 200, "9x19", 20, true)]))); // a split stack
            Eq((250.0, "card", 250.0), RaidStats.Worth(brought.Found([gun, sight, new("card", "card", 250)])));
            Eq((250.0, "grip", 250.0), RaidStats.Worth(brought.Found([gun, new("grip", "gun", 250)]))); // found, and put on the brought gun
            Eq((700.0, "ak", 700.0), RaidStats.Worth(brought.Found([gun, new("ak", "ak", 500), new("stock", "ak", 200)])));
            Eq((500.0, "r1", 500.0), RaidStats.Worth(brought.Found([new("r1", "r1", 800, "9x19", 80, true)]))); // found rounds joined the brought stack
        });
        test("brightness goes in tenths and stops at the ends", () =>
        {
            Eq(1.1f, ScreenLight.Step(1f, 1)); Eq(0.9f, ScreenLight.Step(1f, -1)); Eq(1.3f, ScreenLight.Step(1.25f, 1)); Eq(1.2f, ScreenLight.Step(1.25f, -1));
            Eq(3f, ScreenLight.Step(3f, 1)); Eq(0.4f, ScreenLight.Step(0.4f, -1)); Eq("Brightness 110%", ScreenLight.Text(1.1f));
            float light = 0.4f;
            for (int i = 0; i < 26; i++) light = ScreenLight.Step(light, 1);
            Eq(3f, light);
        });
        test("numbers on the stats page", () =>
        {
            Eq("1,234,567", RaidStats.Number(1234567.4)); Eq("+0", RaidStats.Change(-0.2)); Eq("-1,500", RaidStats.Change(-1500)); Eq("+20", RaidStats.Change(20));
            Eq("-", RaidStats.Accuracy(0, 0)); Eq("33%", RaidStats.Accuracy(3, 1)); Eq("100%", RaidStats.Accuracy(1, 8)); // buckshot hits more than once
            Eq("999 m", RaidStats.Distance(999)); Eq("1.5 km", RaidStats.Distance(1540));
            Eq("MP-133, 1 m, headshot", RaidStats.Details(new(KillKind.Scav, "", "MP-133", 0.3f, true))); Eq("", RaidStats.Details(K(KillKind.Scav)));
        });
        test("groups of numbers", () =>
        {
            var groups = RaidStats.Groups(new StatsPage { Kills = [new(KillKind.Boss, "", "", 86f, true)], Shots = 10, Hits = 4, Health = 440, MostHealth = 440, Seconds = 605, Weight = 31.25 });
            Eq("Kills Combat Body Looting Raid", string.Join(" ", groups.Select(g => g.Title)));
            string all = string.Join(";", groups.SelectMany(g => g.Rows).Select(r => $"{r.Name}={r.Value}")) + ";";
            foreach (string part in new[] { "Bosses=1;", "Accuracy=40%;", "Longest kill=86 m;", "Health=440 / 440;", "Time=10:05;" })
                if (!all.Contains(part)) throw new Exception($"{part} is not in {all}");
        });
        test("another mod is used by name, also when a function got more parameters", () =>
        {
            Eq("a5", LooseCall.Invoke(new Old(), "Show", "a", 5)); Eq("a5False", LooseCall.Invoke(new Newer(), "Show", "a", 5)); Eq("Mini", LooseCall.Invoke(new Newer(), "Kind", "mini"));
            Eq(7, LooseCall.Get(new Newer(), "_hidden")); Eq(true, LooseCall.Has(new Old(), "Show"));
            try { LooseCall.Invoke(new Old(), "Gone"); } catch (MissingMethodException) { return; }
            throw new Exception("a missing function has to be an error");
        });
        test("a part of another mod is found by what it can do", () =>
        {
            object? part = LooseCall.FindPart(new Outer(), p => LooseCall.Has(p, "Turn"), t => t.IsNested);
            Eq(typeof(Wheel), part?.GetType()); Eq(null, LooseCall.FindPart(new Outer(), p => LooseCall.Has(p, "Fly"), t => t.IsNested));
        });
        test("a battery runs down only while the screen is on, and never below zero", () =>
        {
            Eq(80f, PdaItem.Drain(100f, 100f, 60f, 5f)); Eq(100f, PdaItem.Drain(100f, 100f, 0f, 5f)); Eq(0f, PdaItem.Drain(1f, 100f, 60f, 5f)); Eq(50f, PdaItem.Drain(50f, 100f, 60f, 0f));
            float left = 100f; for (int i = 0; i < 60 * 150; i++) left = PdaItem.Drain(left, 100f, 1f / 60f, 5f); // two and a half minutes, frame by frame
            if (Math.Abs(left - 50f) > 0.2f) throw new Exception($"half of it should be left, not {left}");
        });
        test("the percent only says 0 when nothing is left", () =>
        {
            Eq(100, PdaItem.Percent(100f, 100f)); Eq(1, PdaItem.Percent(0.01f, 100f)); Eq(0, PdaItem.Percent(0f, 100f)); Eq(50, PdaItem.Percent(30f, 60f)); Eq(0, PdaItem.Percent(5f, 0f));
        });
        test("three batteries, each with its own time inside the range of the settings", () =>
        {
            Eq(3, Batteries.All.Count); Eq(3, Batteries.All.Select(b => b.Template).Distinct().Count());
            Eq("20 45 180", string.Join(" ", Batteries.All.Select(b => b.Minutes)));
            Eq("GreenBat", Batteries.Of("5e2aedd986f7746d404f3aa4")!.Name); Eq(true, Batteries.Of("5672cb304bdc2dc2088b456a") == null); Eq(true, Batteries.Of("5af0561e86f7745f5f3ad6ac") == null); Eq(true, Batteries.Of(null) == null);
            Eq(true, Batteries.All.All(b => (float)b.Minutes is >= Batteries.LeastMinutes and <= Batteries.MostMinutes));
        });
        test("a low battery warns once at 20 and once at 5, and again with another battery", () =>
        {
            var low = new LowBattery();
            Eq(0, low.Step(50)); Eq(0, low.Step(21)); Eq(20, low.Step(20)); Eq(0, low.Step(20)); Eq(0, low.Step(6)); Eq(5, low.Step(5)); Eq(0, low.Step(4)); Eq(0, low.Step(0));
            Eq(0, low.Step(null)); Eq(20, low.Step(15)); Eq(0, low.Step(90)); Eq(5, low.Step(3)); // straight past 20: only the more urgent one
            Eq(0, new LowBattery().Step(0));
        });
        int Presses(ScreenPower p, float seconds, bool reach = true, bool power = true, bool slow = true)
        {
            int downs = 0;
            for (int i = 0; i < (int)Math.Round(seconds * 60f); i++) if (p.Step(1f / 60f, reach, power, slow)) downs++;
            return downs;
        }
        test("the thumb turns the PDA on: slowly the first time, at once later", () =>
        {
            var p = new ScreenPower();
            Eq(0, Presses(p, 1f, reach: false)); Eq(ScreenShows.Dark, p.Shows); Eq(false, p.Uses);
            Eq(1, Presses(p, 0.5f)); Eq(ScreenShows.Starting, p.Shows); Eq(true, p.Uses);
            Eq(0, Presses(p, 3f)); Eq(ScreenShows.Page, p.Shows); Eq(0f, p.Press);
            p.Off(); Eq(ScreenShows.Dark, p.Shows); Eq(1, Presses(p, 0.5f)); Eq(ScreenShows.Page, p.Shows);
            p.Reset(); Eq(1, Presses(p, 0.5f)); Eq(ScreenShows.Starting, p.Shows);
            var q = new ScreenPower(); Presses(q, 0.5f, slow: false); Eq(ScreenShows.Page, q.Shows);
        });
        test("without power the button only shows why, and a key shows it again", () =>
        {
            var p = new ScreenPower();
            Eq(1, Presses(p, 0.5f, power: false)); Eq(ScreenShows.WhyDark, p.Shows); Eq(false, p.Uses);
            Eq(0, Presses(p, 3f, power: false)); Eq(ScreenShows.Dark, p.Shows);
            p.Ask(); Eq(1, Presses(p, 0.5f, power: false)); Eq(ScreenShows.WhyDark, p.Shows);
        });
        test("an empty battery turns the page off, and a new one starts it again", () =>
        {
            var p = new ScreenPower(); Presses(p, 4f); Eq(ScreenShows.Page, p.Shows);
            Eq(0, Presses(p, 0.1f, power: false)); Eq(ScreenShows.WhyDark, p.Shows); Presses(p, 3f, power: false); Eq(ScreenShows.Dark, p.Shows);
            Eq(1, Presses(p, 0.5f)); Eq(ScreenShows.Starting, p.Shows);
        });
        test("another battery starts the PDA again, also when it was put away meanwhile", () =>
        {
            var p = new ScreenPower(); Presses(p, 4f); p.Restart(); Eq(ScreenShows.Dark, p.Shows); Eq(1, Presses(p, 0.5f)); Eq(ScreenShows.Starting, p.Shows);
            Presses(p, 3f); p.Off(); p.Restart(); Presses(p, 0.5f); Eq(ScreenShows.Starting, p.Shows);
        });
        test("a press that was broken off starts again", () =>
        {
            var p = new ScreenPower(); Eq(0, Presses(p, 0.2f)); Eq(true, p.Press > 0f);
            Presses(p, 0.1f, reach: false); Eq(0f, p.Press); Eq(1, Presses(p, 0.5f));
        });
        test("a reaching hand goes there, takes hold and comes back in one slow movement without a jump", () =>
        {
            var hand = new ReachingHand(); Eq(true, hand.Start(Reaching.Right)); float last = 0f, seconds = 0f, most = 0f; bool held = false;
            while (hand.IsOn && seconds < 5f)
            {
                hand.Step(1f / 60f); seconds += 1f / 60f;
                if (Math.Abs(hand.Free - last) > 0.07f) throw new Exception("it jumped");
                last = hand.Free; most = Math.Max(most, last); held |= hand.Grasp >= 1f && last >= 1f;
            }
            Eq((true, 1f, 0f, 0f), (held, most, hand.Free, hand.Grasp)); Eq(true, seconds is > 1.4f and < 1.7f); Eq(Reaching.Right, hand.Hand);
        });
        test("every theme can be read, and its colors can be told apart", () =>
        {
            double Light(int rgb) { double L(int shift) { double c = (rgb >> shift & 255) / 255.0; return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4); } return 0.2126 * L(16) + 0.7152 * L(8) + 0.0722 * L(0); }
            double Contrast(int a, int b) { double x = Light(a), y = Light(b); return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05); }
            foreach (PdaTheme theme in Enum.GetValues<PdaTheme>()) foreach (PdaAccent accent in Enum.GetValues<PdaAccent>()) foreach (PdaTone tone in Enum.GetValues<PdaTone>())
            {
                PageColours c = Themes.Page(theme, accent, tone);
                Eq((theme, 12), (theme, c.All.Distinct().Count()));
                Eq((theme, accent, tone, true), (theme, accent, tone, Contrast(c.Text, c.Raised) >= 5 && Contrast(c.Soft, c.Raised) >= 3.5 && Contrast(c.Ink, c.Bone) >= 4.5));
            }
            Eq(0x0F1110, Themes.Page(PdaTheme.Standard, PdaAccent.Red, PdaTone.Navy).Ink); Eq((1f, 1f, 1f), Themes.Paint(PdaCase.Standard));
        });
        test("the settings page changes only the line that was opened", () =>
        {
            bool on = false; float size = 1.23f; var theme = PdaTheme.Standard;
            var c = new OptionCursor([PdaOption.Choice("a", "t", () => theme, v => theme = v), PdaOption.Switch("a", "s", () => on, v => on = v), PdaOption.Number("b", "n", 0.7f, 2f, 0.1f, () => size, v => size = v)]);
            Eq(false, c.Move(-1)); Eq(false, c.Change(1)); Eq(PdaTheme.Standard, theme);
            c.Press(); Eq(true, c.IsChanging); Eq(true, c.Change(-1)); Eq(PdaTheme.Own, theme); c.Change(1); Eq(PdaTheme.Standard, theme);
            Eq(true, c.Move(1)); Eq(false, c.IsChanging); c.Press(); Eq(true, on); Eq(false, c.IsChanging);
            c.Move(1); Eq(false, c.Move(1)); c.Press(); c.Change(1); Eq(1.3f, size); c.Change(-1); Eq(1.2f, size); Eq("120%", c.Picked.Value());
            for (int i = 0; i < 20; i++) c.Change(1); Eq(2f, size); Eq(false, c.Change(1)); c.Press(); Eq(false, c.IsChanging);
        });
        test("the thumb presses a key once, stays over the keys for another press, and goes back to its rest", () =>
        {
            var thumb = new PadThumb(); int Presses(float seconds, bool keep = false) { int n = 0; for (int i = 0; i < (int)(seconds * 60f); i++) if (thumb.Update(1f / 60f, keep && thumb.IsDown)) n++; return n; }
            Eq(true, thumb.IsIdle); thumb.Start(PadKey.Down); float took = 0f; while (!thumb.Update(1f / 60f) && took < 2f) took += 1f / 60f;
            Eq(true, took is > 0.15f and < 0.6f); Eq(PadKey.Down, thumb.Under); Eq(true, thumb.Depth > 0.5f);
            Eq(0, Presses(0.4f)); Eq(true, thumb.Lift > 0.9f && thumb.Push < 0.05f);
            thumb.Start(PadKey.Up); Eq(PadKey.Down, thumb.Under); Eq(1, Presses(0.4f)); Eq(PadKey.Up, thumb.Under);
            Eq(0, Presses(3f)); Eq(true, thumb.IsIdle);
            thumb.Start(PadKey.Ok); Eq(1, Presses(1f, true)); Eq(true, thumb.IsDown); Presses(0.1f); Eq(false, thumb.IsDown);
            thumb.Start(PadKey.Left); thumb.Update(0.03f); thumb.Cancel(); Eq(0, Presses(2f)); Eq(true, thumb.IsIdle);
        });
        test("a second thing on the way back is reached for with the same hand, from where it is", () =>
        {
            var hand = new ReachingHand(); hand.Start(Reaching.Right); for (int i = 0; i < 20; i++) hand.Step(1f / 60f);
            Eq(false, hand.Start(Reaching.Left)); for (int i = 0; i < 48; i++) hand.Step(1f / 60f);
            float before = hand.Free; Eq(true, before is > 0f and < 1f); Eq(true, hand.Start(Reaching.Left)); hand.Step(1f / 60f);
            Eq(Reaching.Right, hand.Hand); Eq(true, hand.Free > before && hand.Free < before + 0.07f);
        });
        test("the fullest battery goes in, of equal ones the one that lasts longer, and none that is not better", () =>
        {
            BatteryLeft aa = new(1f, 20f), half = new(0.5f, 90f), green = new(1f, 180f), empty = new(0f, 0f);
            Eq(2, Batteries.Choose(null, [aa, half, green, empty])); Eq(0, Batteries.Choose(new(0.3f, 54f), [aa, half]));
            Eq(1, Batteries.Choose(aa, [empty, half])); // less full, but it lasts longer
            Eq(-1, Batteries.Choose(green, [aa, half, green])); Eq(-1, Batteries.Choose(null, [empty])); Eq(-1, Batteries.Choose(null, []));
            Eq(3, Enum.GetValues<BatteryShape>().Count(s => Batteries.All.Any(b => b.Shape == s)));
        });
        float[] Moving(ChangeState s) => [s.Turn * 0.05f, s.Slide * 0.05f, s.Work * 0.05f, s.Look.X, s.Look.Y, s.Look.Z, s.Look.Pitch * 0.001f, s.Look.Yaw * 0.001f, s.X, s.Y, s.Z, s.Cover * BatteryChange.CoverSlide, s.Gap * 0.016f, s.Flat * 0.02f];
        IEnumerable<BatteryPart> Parts(ChangeState s) => [s.Old1, s.Old2, s.New1, s.New2];
        void Smooth(ChangeState a, ChangeState b, float most)
        {
            foreach (var (x, y) in Moving(a).Zip(Moving(b))) if (Math.Abs(x - y) > most) throw new Exception($"it jumped by {Math.Abs(x - y)}");
            foreach (var (x, y) in Parts(a).Zip(Parts(b)))
                if (x.Seen && y.Seen) { if (Math.Abs(x.X - y.X) + Math.Abs(x.Y - y.Y) + Math.Abs(x.Z - y.Z) > most * 1.8f) throw new Exception("a battery jumped"); }
                else if (x.Seen != y.Seen && Math.Min(x.Seen ? x.Y : 0f, y.Seen ? y.Y : 0f) > -0.30f) throw new Exception("a battery came or went in view");
        }
        test("a battery change takes 7 to 9.5 seconds, never jumps, and puts the battery in once, for every pair of types", () =>
        {
            foreach (BatteryShape? old in new BatteryShape?[] { null, BatteryShape.Cells, BatteryShape.Cell, BatteryShape.Pack })
                foreach (BatteryShape fresh in Enum.GetValues<BatteryShape>())
                {
                    var c = new BatteryChange(); c.Start(old, fresh); int swaps = 0, steps = 0; var heard = new List<ChangeCue>(); ChangeState last = c.Now;
                    while (c.IsOn && steps++ < 2000)
                    {
                        if (c.Step(1f / 120f)) { swaps++; Eq(1f, c.Now.Turn); Eq(1f, c.Now.Cover); }
                        heard.AddRange(c.Heard.Select(h => h.Cue));
                        ChangeState now = c.IsOn ? c.Now : c.At(c.Seconds); Smooth(last, now, 0.011f); last = now;
                    }
                    Eq(1, swaps); Eq(1, heard.Count(h => h == ChangeCue.Swap)); Eq(old != null, heard.Contains(ChangeCue.Out));
                    Eq(true, c.Seconds is > 6.5f and < 9.5f); Eq(true, Moving(last)[..8].All(v => v < 1e-4f)); Eq(0f, last.Cover);
                    BatteryPart rest = last.New1; Eq((true, 0f, 0f), (rest.Seen, rest.Y, rest.Z)); Eq(fresh == BatteryShape.Cells, last.New2.Seen); Eq(false, last.Old1.Seen);
                }
        });
        test("interrupted before the new battery is in, the old one goes back; afterwards the change is finished", () =>
        {
            foreach (float at in new[] { 0.3f, 1.8f, 3f, 4.3f })
            {
                var c = new BatteryChange(); c.Start(BatteryShape.Cell, BatteryShape.Pack); bool swapped = false; ChangeState last = default;
                for (float t = 0; t < at; t += 1f / 120f) swapped |= c.Step(1f / 120f);
                c.End(3f);
                for (int i = 0; i < 400 && c.IsOn; i++) { last = c.Now; swapped |= c.Step(1f / 120f); }
                Eq(false, swapped); Eq(false, c.IsOn); Eq((true, 0f), (last.Old1.Seen, last.Old1.Y)); Eq(false, last.New1.Seen);
            }
            var d = new BatteryChange(); d.Start(BatteryShape.Cell, BatteryShape.Cell); int n = 0; while (!d.Step(1f / 60f)) n++;
            d.End(3f); int rest = 0; while (d.IsOn) { Eq(false, d.Step(1f / 60f)); rest++; }
            Eq(true, rest < 60 && n > 200);
        });
        test("looking the PDA over shows the back for a moment, comes back by itself, and moves no battery", () =>
        {
            var c = new BatteryChange(); c.Look(); for (int i = 0; i < 330; i++) Eq(false, c.Step(1f / 60f));
            Eq((true, true, 1f, 1f, 0f), (c.IsOn, c.IsLooking, c.Now.Turn, c.Now.Work, c.Now.Cover)); Eq(false, c.IsOut || Parts(c.Now).Any(p => p.Seen));
            int back = 0, sounds = 0; while (c.IsOn && back++ < 600) { Eq(false, c.Step(1f / 60f)); sounds += c.Heard.Count(h => h.Cue == ChangeCue.TurnBack); }
            Eq(true, back is > 120 and < 180); Eq(1, sounds);
            // Ended at any moment it goes back from there, without a jump, and with the right hand on the case again.
            for (float at = 0.2f; at < 5.2f; at += 0.35f)
            {
                var e = new BatteryChange(); e.Look(); ChangeState was = e.Now;
                void Go() { e.Step(1f / 120f); ChangeState now = e.IsOn ? e.Now : default; Smooth(was with { X = now.X, Y = now.Y, Z = now.Z, Flat = now.Flat }, now, 0.006f); was = now; }
                for (float t = 0; t < at; t += 1f / 120f) Go();
                e.End(1f); int steps = 0; while (e.IsOn && steps++ < 300) Go();
                Eq(true, steps < 200);
            }
        });
        test("counters start at the raid, also when the game clears them later", () =>
        {
            var c = new SinceStart(); Eq(0.0, c.Read(5)); Eq(2.0, c.Read(7)); Eq(1.0, c.Read(1)); Eq(4.0, c.Read(4));
            var z = new SinceStart(); Eq(0.0, z.Read(0)); Eq(3.0, z.Read(3));
        });
    }
}
