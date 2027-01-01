using FieldTerminal.Core;

internal static class RaidTests
{
    private static void Eq<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"expected {expected}, got {actual}");
    }

    private static Kill K(KillKind kind) => new(kind, "", "", 0f, false);

    private class Old { public string Show(string a, int b) => a + b; }
    private struct Inner { internal float Zoom; internal int Level; }
    private sealed class Holder { internal Inner State; }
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
            Eq(PdaPage.Settings, PdaPages.Beside(PdaPage.Settings, 1, all)); Eq(PdaPage.Map, PdaPages.Beside(PdaPage.Map, -1, all));
            Eq(PdaPage.Tasks, PdaPages.Beside(PdaPage.Tasks, 0, all)); Eq(PdaPage.Map, PdaPages.After(PdaPage.Settings, all));
        });
        test("pages that are switched off are skipped", () =>
        {
            Func<PdaPage, bool> noDiary = p => p != PdaPage.Notices, two = p => p is PdaPage.Map or PdaPage.Tasks;
            Eq(PdaPage.Stats, PdaPages.Beside(PdaPage.Tasks, 1, noDiary)); Eq(PdaPage.Tasks, PdaPages.Beside(PdaPage.Stats, -1, noDiary));
            Eq(PdaPage.Stats, PdaPages.After(PdaPage.Tasks, noDiary));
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
            Eq("2", n.All[0].Id); Eq(2, n.Unread()); n.MarkRead(); Eq(0, n.Unread()); Eq(2, n.All.Count);
        });
        test("news of a hidden kind stays new until that kind is shown", () =>
        {
            var n = new RaidNotices();
            n.Add(new Notice(NoticeKind.Subtask, "1", "", "", "", 1f)); n.Add(new Notice(NoticeKind.Achievement, "2", "", "", "", 2f));
            Eq(1, n.Unread(achievements: false)); n.MarkRead(achievements: false); Eq(0, n.Unread(achievements: false)); Eq(1, n.Unread());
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
        test("settings of the version before are carried over under their new names, once, and only what was changed", () =>
        {
            const string old = "## Made by BepInEx\n\n[Keys]\n\n# Default value: L\nLook the PDA over = K\nMap floor up = PageUp\nPDA key = J\n\n[Handling]\n\nSway = 2\nHolding distance = 0.85\n\n[Look]\n\nTheme = Standard\nCase paint = White\n\n[Mouse pointer]\n\nLook around = Mouse2\n\n[Mouse]\n\nLook around = Mouse1\n";
            string now = OldSettings.Carry(old, out IReadOnlyList<string> told) ?? throw new Exception("nothing was carried over");
            foreach (string part in new[] { "[Keys]\n\nInspect = K\n", "[Screen]\n\nMotion = 1.4\n", "[Screen]\n\nCloseness = 0.39\n", "Theme = Original\n", "Case paint = White\n", "Look the PDA over = K\n", "# Default value: L\n" })
                if (!now.Contains(part)) throw new Exception($"{part} is not in {now}");
            Eq(false, now.Contains("Map level up")); // never changed
            Eq(1, now.Split(new[] { "Look around = Mouse1" }, StringSplitOptions.None).Length - 1); Eq(1, now.Split(new[] { "Look around" }, StringSplitOptions.None).Length - 2); // the new name was there already
            Eq(4, told.Count); Eq(null, OldSettings.Carry(now, out _));
            string maps = OldSettings.Carry("[Satellite map]\nShow = Loot\nLeast value of loot = From100k\nBrightness of the photographs = 1.4\nMovement = Normal\n", out told) ?? "";
            Eq(3, told.Count); Eq(true, maps.Contains("[Satellite view]\n\nShow = Loot\n") && maps.Contains("[Satellite loot]\n\nLeast value = From100k\n") && maps.Contains("[Satellite view]\n\nBrightness = 1.4\n")); Eq(null, OldSettings.Carry("", out _)); Eq(null, OldSettings.Carry("[Look]\nTheme = Neon\nCase paint = Gold", out _));
        });
        test("a default that is another one now reaches those who never changed it, once", () =>
        {
            static string File(string usual, string value) => $"[Weather]\n\n## How much of the glass is covered\n# Setting type: Single\n# Default value: {usual}\n# Acceptable value range: From 0.1 to 1\nWipe at = {value}\n\n# Default value: 0.5\nWeather amount = 0.5\n";
            Eq("0.2", WipeMotion.UsualAt.ToString(System.Globalization.CultureInfo.InvariantCulture)); // the same number as in OldSettings
            Eq(File("0.5", "0.2"), OldSettings.Carry(File("0.5", "0.5"), out IReadOnlyList<string> told)); Eq(1, told.Count);
            Eq(null, OldSettings.Carry(File("0.5", "0.2"), out _)); Eq(null, OldSettings.Carry(File("0.5", "0.35"), out _)); // a choice of the player's
            Eq(null, OldSettings.Carry(File("0.2", "0.5"), out _)); // picked with the new default there
        });
        test("the page to open on", () => { Eq(PdaPage.Stats, PdaPages.First(PdaStart.LastPage, PdaPage.Stats)); Eq(PdaPage.Notices, PdaPages.First(PdaStart.Diary, PdaPage.Map)); });
        test("a number setting goes in whole steps and stops at its ends", () =>
        {
            float v = 1.23f; var o = PdaOption.Number("S", "N", 0.5f, 2f, 0.1f, () => v, x => v = x);
            o.Step(1); Eq(1.3f, v); o.Step(-1); Eq(1.2f, v); Eq("120%", o.Value()); v = 2f; Eq(false, o.Step(1)); Eq(2f, v); Eq(true, o.Step(1, true)); Eq(0.5f, v); Eq(false, o.Step(-1));
            o.To(1f); Eq(2f, v); o.To(0.5f); Eq(true, Math.Abs(v - 1.25f) < 0.06f); Eq(0f, (v = 0.5f) - 0.5f + o.Part()!.Value);
        });
        test("choices go around, switches turn over", () =>
        {
            var a = PdaAccent.Teal; var c = PdaOption.Choice("S", "A", () => a, x => a = x); c.Step(-1); Eq(PdaAccent.Lime, a); c.Step(1); Eq(PdaAccent.Teal, a); Eq("Teal", c.Value());
            bool on = false; var s = PdaOption.Switch("S", "B", () => on, x => on = x); s.Step(-1); Eq(true, on); Eq((bool?)true, s.IsOn()); Eq(false, s.To(1f));
        });
        test("the keys go through every section of the settings", () =>
        {
            bool x = false; PdaOption Line(string s) => PdaOption.Switch(s, "n", () => x, v => x = v);
            var c = new OptionCursor([Line("A"), Line("A"), Line("B")]);
            Eq("0 1", string.Join(" ", c.Shown)); c.Move(1); c.Move(1); Eq("B", c.Section); Eq("2", string.Join(" ", c.Shown)); Eq(false, c.Move(1)); Eq(true, c.Open("A")); Eq(0, c.Index); Eq(false, c.Open("A")); Eq(false, c.Open("Z")); Eq(false, c.Pick(9));
        });
        test("a value inside a value of another mod can be changed", () =>
        {
            var holder = new Holder();
            object state = LooseCall.Get(holder, "State")!;
            LooseCall.Set(state, "Zoom", 2.5f); LooseCall.Set(state, "Level", 3); LooseCall.Set(holder, "State", state);
            Eq((2.5f, 3), (holder.State.Zoom, holder.State.Level));
        });
        test("a part with another name in another version is found, and one with none of the names is an error", () =>
        {
            Eq(7, LooseCall.GetAny(new Newer(), "_gone", "_hidden")); Eq(7, LooseCall.GetAny(new Newer(), "_hidden", "_gone"));
            try { LooseCall.GetAny(new Newer(), "_gone", "_lost"); } catch (MissingMemberException) { return; }
            throw new Exception("a missing part has to be an error");
        });
        test("a part of another mod is found by what it can do", () =>
        {
            object? part = LooseCall.FindPart(new Outer(), p => LooseCall.Has(p, "Turn"), t => t.IsNested);
            Eq(typeof(Wheel), part?.GetType()); Eq(null, LooseCall.FindPart(new Outer(), p => LooseCall.Has(p, "Fly"), t => t.IsNested));
        });
        test("counters start at the raid, also when the game clears them later", () =>
        {
            var c = new SinceStart(); Eq(0.0, c.Read(5)); Eq(2.0, c.Read(7)); Eq(1.0, c.Read(1)); Eq(4.0, c.Read(4));
            var z = new SinceStart(); Eq(0.0, z.Read(0)); Eq(3.0, z.Read(3));
        });
    }
}
