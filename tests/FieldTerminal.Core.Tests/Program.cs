using FieldTerminal.Core;

// Plain console tests: no packages to download. Exit code 1 when anything fails.
int failed = 0, passed = 0;

void Test(string name, Action body)
{
    try { body(); passed++; Console.WriteLine($"ok    {name}"); }
    catch (Exception e) { failed++; Console.WriteLine($"FAIL  {name}: {e.Message}"); }
}

void Eq<T>(T expected, T actual)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
        throw new Exception($"expected '{expected}', got '{actual}'");
}

PdaTask Task(string name, string? location, params bool[] done) =>
    new(name, name, location, done.Select((d, i) => new TaskObjective($"o{i}", d ? 1 : 0, 1, d)).ToList());

string Names(IEnumerable<PdaTask> tasks) => string.Join(",", tasks.Select(t => t.Name));

// --- Task list -----------------------------------------------------------------------------------

Test("current map first, then any map, then other maps", () =>
    Eq("A,C,D,E,B", Names(TaskListBuilder.Build(
        [Task("A", "bigmap", false), Task("B", "Woods", false), Task("C", null, false),
         Task("D", "any", false), Task("E", "", false)], "bigmap"))));

Test("map ids ignore upper and lower case", () =>
    Eq("A", Names(TaskListBuilder.Build([Task("A", "BigMap", false)], "bigmap"))));

Test("factory day and night are the same map", () =>
    Eq("A", Names(TaskListBuilder.Build([Task("A", "factory4_day", false)], "factory4_night"))));

Test("ground zero low and high are the same map", () =>
    Eq("A", Names(TaskListBuilder.Build([Task("A", "Sandbox", false)], "Sandbox_high"))));

Test("the current map comes first, finished tasks last within it, then by name", () =>
    Eq("Z map,C done,A any,B any", Names(TaskListBuilder.Build(
        [Task("C done", "bigmap", true), Task("B any", null, false),
         Task("A any", null, false), Task("Z map", "bigmap", false)], "bigmap"))));

Test("optional objectives do not keep a task unfinished", () =>
    Eq("B,A", Names(TaskListBuilder.Build(
        [new PdaTask("A", "A", "bigmap", [new("x", 1, 1, true), new("y", 0, 1, false, Optional: true)]),
         Task("B", "bigmap", false)], "bigmap"))));

Test("a task without objectives counts as unfinished", () =>
    Eq("A,B", Names(TaskListBuilder.Build([Task("B", "bigmap", true), Task("A", "bigmap")], "bigmap"))));

Test("an unknown current map still lists every task", () =>
    Eq("B,A", Names(TaskListBuilder.Build([Task("A", "bigmap", false), Task("B", null, false)], ""))));

Test("progress text for counted objectives", () => Eq("4/7", TaskListBuilder.ProgressText(new("x", 4, 7, false))));
Test("no progress text for single step objectives", () => Eq("", TaskListBuilder.ProgressText(new("x", 0, 1, false))));
Test("progress never passes the target", () => Eq("7/7", TaskListBuilder.ProgressText(new("x", 9, 7, true))));
Test("progress never goes below zero", () => Eq("0/7", TaskListBuilder.ProgressText(new("x", -1, 7, false))));
Test("a done objective shows full progress", () => Eq("7/7", TaskListBuilder.ProgressText(new("x", 0, 7, true))));
Test("part progress is rounded down", () => Eq("4/7", TaskListBuilder.ProgressText(new("x", 4.9, 7, false))));

Test("tasks can name their map by the game's internal id", () =>
    Eq("A,B,C", Names(TaskListBuilder.Build(
        [Task("A", "5714dc692459777137212e12", false), Task("B", "any", false), Task("C", "5704e3c2d2720bac5b8b4567", false)], "TarkovStreets"))));

Test("internal ids of factory and ground zero match every version", () =>
    Eq("F,A|G,A", Names(TaskListBuilder.Build([Task("A", null, false), Task("F", "55f2d3fd4bdc2d5f408b4567", false)], "factory4_night"))
        + "|" + Names(TaskListBuilder.Build([Task("A", null, false), Task("G", "653e6760052c01c1c805532f", false)], "Sandbox_high"))));

Test("any-map tasks sort by where their open objectives are", () =>
    Eq("Z here,M free,A there", Names(TaskListBuilder.Build(
        [new PdaTask("1", "A there", "any", [new("x", 0, 5, false, Maps: ["Woods"])]),
         new PdaTask("2", "M free", "any", [new("x", 0, 5, false), new("y", 1, 1, true, Maps: ["bigmap"])]),
         new PdaTask("3", "Z here", "any", [new("x", 0, 5, false, Maps: ["Woods", "bigmap"])])], "bigmap"))));

Test("nameless story stages join their chapter, empty ones go", () =>
{
    var tasks = TaskListBuilder.Build(
        [new PdaTask("tour", "Tour", "any", [], Stages: ["s1", "s2"]),
         new PdaTask("s1", "", "any", [new("Talk to Therapist", 0, 1, false)]),
         new PdaTask("s2", " ", "5704e3c2d2720bac5b8b4567", [new("Find the plane", 0, 1, false)]),
         new PdaTask("s3", "", "bigmap", [new("Lonely step", 0, 1, false)]),
         new PdaTask("s4", "", "any", [])], "Woods");
    Eq("Tour,Lonely step", Names(tasks));
    Eq("Talk to Therapist,Find the plane", string.Join(",", tasks[0].Objectives.Select(o => o.Text)));
});

Test("objectives show their count, or that they are done", () =>
{
    TaskObjective kills = new("Kill", 2, 5, false);
    Eq("2 / 5", TaskPage.Count(kills, 2)); Eq("1 / 5", TaskPage.Count(kills, 1.7)); Eq("5 / 5", TaskPage.Count(kills, 9));
    Eq<float?>(0.4f, TaskPage.Part(kills, 2));
    Eq("Done", TaskPage.Count(kills with { Done = true }, 5)); Eq<float?>(null, TaskPage.Part(kills with { Done = true }, 5));
    Eq("", TaskPage.Count(new("Visit", 0, 1, false), 0)); Eq<float?>(null, TaskPage.Part(new("Visit", 0, 1, false), 0));
    Eq("0 / 400000", TaskPage.Count(new("Collect", 0, 400000, false), 0));
});

Test("markup and line breaks in game texts do not reach the page", () =>
{
    Eq("Big", TaskPage.Title(new PdaTask("A", "<size=900>Big</size>", null, [])));
    Eq("one two a ( b", TaskPage.Plain("one\n<b>two</b> a < b"));
    Eq("", TaskPage.Plain(null));
});

// --- Gun and tablet ------------------------------------------------------------------------------

Test("a gun beside the tablet does not move it", () =>
    Eq(0f, new GunClearance().Shift([(0.2f, -0.18f, 0.34f)], -0.155f, -0.185f, 0.34f, 0.016f)));

Test("a gun swinging in front moves the tablet clear of it, and it stays clear between strides", () =>
{
    var c = new GunClearance();
    float shift = c.Shift([(-0.04f, -0.18f, 0.34f)], -0.155f, -0.185f, 0.34f, 0f);
    if (-0.155f + shift + GunClearance.HalfWidth > -0.04f - 0.029f) throw new Exception($"still touches: {shift}");
    Eq(shift, c.Shift([], -0.155f, -0.185f, 0.34f, 0f));
    if (c.Shift([], -0.155f, -0.185f, 0.34f, 1f) <= shift) throw new Exception("never comes back");
    c.Reset(); Eq(0f, c.Shift([], -0.155f, -0.185f, 0.34f, 0f));
});

Test("a gun out of view, below the tablet or too far across is handled", () =>
{
    var c = new GunClearance();
    Eq(0f, c.Shift([(-0.1f, -0.1f, 0.02f), (-0.1f, -0.1f, -0.3f), (-0.1f, -0.6f, 0.34f)], -0.155f, -0.185f, 0.34f, 0f));
    Eq(-0.05f, c.Shift([(-0.9f, -0.18f, 0.34f)], -0.155f, -0.185f, 0.34f, 0f));
});

Test("the running sway is there, never jumps, and stops when standing", () =>
{
    var s = new StrideSway();
    float dt = 0.01f, x = 0f, y = 0f, most = 0f, fastest = 0f;
    for (int i = 0; i < 1500; i++)
    {
        // Arms that jerk: the game's own arms move in steps like this.
        float arms = 0.2f * MathF.Sign(MathF.Sin(i * dt * 2f * MathF.PI * 1.25f));
        float step = i % 50 == 0 ? 0.03f : dt; // now and then a slow frame
        s.Update(i < 1000 ? 1f : 0f, arms, step);
        fastest = Math.Max(fastest, MathF.Sqrt((s.X - x) * (s.X - x) + (s.Y - y) * (s.Y - y)) / step);
        (x, y) = (s.X, s.Y);
        if (i is > 300 and < 1000) most = Math.Max(most, Math.Abs(x));
    }
    if (most < 0.003f) throw new Exception($"hardly moves: {most}");
    if (fastest > 0.30f) throw new Exception($"jumps, at {fastest} m/s");
    if (Math.Abs(x) + Math.Abs(y) > 0.0005f) throw new Exception("still moves while standing");
});

// --- Picking tasks --------------------------------------------------------------------------------

TaskCursor Cursor(params float[] heights)
{
    var c = new TaskCursor { View = 100f };
    c.SetTasks(heights.Select((_, i) => $"t{i}").ToList());
    c.SetHeights(heights);
    return c;
}

Test("down and up move through the tasks and stop at the ends", () =>
{
    var c = Cursor(40, 40, 40);
    Eq(false, c.Move(-1));
    Eq(true, c.Move(1)); Eq(true, c.Move(1)); Eq(false, c.Move(1));
    Eq("t2", c.Selected); Eq(20f, c.Scroll);
    c.Move(-1); c.Move(-1);
    Eq("t0", c.Selected); Eq(0f, c.Scroll);
});

Test("a long unfolded task is scrolled through before the next one", () =>
{
    var c = Cursor(40, 40);
    c.Toggle(); c.SetHeights([220, 40]); c.Reveal();
    Eq("t0", c.Opened); Eq(0f, c.Scroll);
    c.Move(1); c.Move(1); Eq("t0", c.Selected); Eq(120f, c.Scroll);
    c.Move(1); Eq("t1", c.Selected); Eq(160f, c.Scroll);
});

Test("enter folds the task again", () => { var c = Cursor(40); c.Toggle(); c.Toggle(); Eq<string?>(null, c.Opened); });

Test("the picked and unfolded task stay the same when the list changes", () =>
{
    var c = Cursor(40, 40, 40);
    c.Move(1); c.Toggle();
    c.SetTasks(["new", "t0", "t1"]);
    Eq("t1", c.Selected); Eq("t1", c.Opened);
    c.SetTasks(["t0"]);
    Eq("t0", c.Selected); Eq<string?>(null, c.Opened);
});

Test("an empty list can be used safely", () =>
{
    var c = Cursor();
    Eq(false, c.Move(1)); Eq(false, c.Toggle()); Eq(false, c.ScrollBy(10)); c.Reveal();
    Eq<string?>(null, c.Selected);
});

// --- State machine -------------------------------------------------------------------------------

var idle = new PlayerContext(HasHandgun: true, HoldingHandgun: false, HoldingOtherItem: false,
    ShortAction: false, LongAction: false, Alive: true);
var gun = idle with { HoldingHandgun = true };

PdaStateMachine TwoHanded() { var m = new PdaStateMachine(); m.ToggleDraw(idle); return m; }
PdaStateMachine OneHanded() { var m = TwoHanded(); m.ToggleHands(idle); m.Tick(gun, 0.1f); return m; }

Test("starts hidden", () => { var m = new PdaStateMachine(); Eq(PdaMode.Hidden, m.Mode); Eq(false, m.Visible); });
Test("draw opens two-handed", () => { var m = TwoHanded(); Eq(PdaMode.TwoHanded, m.Mode); Eq(true, m.Visible); });
Test("draw with a handgun out is one-handed", () => { var m = new PdaStateMachine(); m.ToggleDraw(gun); Eq(PdaMode.OneHanded, m.Mode); m.Tick(gun, 5f); Eq(PdaMode.OneHanded, m.Mode); });
Test("draw with a rifle out is two-handed", () => { var m = new PdaStateMachine(); m.ToggleDraw(idle with { HoldingOtherItem = true }); Eq(PdaMode.TwoHanded, m.Mode); });
Test("draw again puts it away", () => { var m = TwoHanded(); m.ToggleDraw(idle); Eq(PdaMode.Hidden, m.Mode); });
Test("draw puts it away from one-handed too", () => { var m = OneHanded(); m.ToggleDraw(gun); Eq(PdaMode.Hidden, m.Mode); });
Test("cannot draw while dead", () => { var m = new PdaStateMachine(); m.ToggleDraw(idle with { Alive = false }); Eq(PdaMode.Hidden, m.Mode); });
Test("cannot draw during a long action", () => { var m = new PdaStateMachine(); m.ToggleDraw(idle with { LongAction = true }); Eq(PdaMode.Hidden, m.Mode); });
Test("hands key does nothing while hidden", () => { var m = new PdaStateMachine(); m.ToggleHands(idle); Eq(PdaMode.Hidden, m.Mode); });
Test("hands key goes one-handed with a handgun", () => Eq(PdaMode.OneHanded, OneHanded().Mode));
Test("hands key goes back to two-handed", () => { var m = OneHanded(); m.ToggleHands(gun); Eq(PdaMode.TwoHanded, m.Mode); });

Test("without a handgun it stays two-handed and says why", () =>
{
    var m = TwoHanded();
    m.ToggleHands(idle with { HasHandgun = false });
    Eq(PdaMode.TwoHanded, m.Mode);
    Eq("No handgun equipped", m.Message);
    m.Tick(idle, 2.9f);
    Eq("No handgun equipped", m.Message);
    m.Tick(idle, 0.2f);
    Eq("", m.Message);
});

Test("empty hands while the handgun is being drawn is fine", () =>
{
    var m = TwoHanded();
    m.ToggleHands(idle);
    m.Tick(idle, 1.0f);
    Eq(PdaMode.OneHanded, m.Mode);
});

Test("one-handed falls back to two-handed if the handgun never arrives", () =>
{
    var m = TwoHanded();
    m.ToggleHands(idle);
    m.Tick(idle, 3.1f);
    Eq(PdaMode.TwoHanded, m.Mode);
});

Test("losing the handgun later falls back to two-handed", () =>
{
    var m = OneHanded();
    m.Tick(idle with { HasHandgun = false }, 0.1f);
    Eq(PdaMode.TwoHanded, m.Mode);
});

Test("a short action hides the PDA and it comes back", () =>
{
    var m = OneHanded();
    m.Tick(gun with { ShortAction = true }, 0.1f);
    Eq(false, m.Visible);
    Eq(PdaMode.OneHanded, m.Mode);
    m.Tick(gun, 0.1f);
    Eq(true, m.Visible);
});

Test("a long action closes the PDA", () =>
{
    var m = OneHanded();
    m.Tick(gun with { LongAction = true }, 0.1f);
    Eq(PdaMode.Hidden, m.Mode);
    m.Tick(gun, 0.1f);
    Eq(false, m.Visible);
});

Test("switching to another weapon closes the PDA", () =>
{
    var m = OneHanded();
    m.Tick(idle with { HoldingOtherItem = true }, 0.1f);
    Eq(PdaMode.Hidden, m.Mode);
});

Test("a weapon still being put away does not close a fresh two-handed PDA", () =>
{
    var m = new PdaStateMachine();
    var rifle = idle with { HoldingOtherItem = true };
    m.ToggleDraw(rifle);
    m.Tick(rifle, 1.0f);
    Eq(PdaMode.TwoHanded, m.Mode);
    m.Tick(idle, 0.1f);
    m.Tick(rifle, 0.1f);
    Eq(PdaMode.Hidden, m.Mode);
});

Test("a weapon that never goes away closes the PDA", () =>
{
    var m = new PdaStateMachine();
    var rifle = idle with { HoldingOtherItem = true };
    m.ToggleDraw(rifle);
    m.Tick(rifle, 3.1f);
    Eq(PdaMode.Hidden, m.Mode);
});

Test("going one-handed while a rifle is still being put away keeps the PDA out", () =>
{
    var m = new PdaStateMachine();
    var rifle = idle with { HoldingOtherItem = true };
    m.ToggleDraw(rifle);
    m.ToggleHands(rifle);
    m.Tick(rifle, 1.0f);
    Eq(PdaMode.OneHanded, m.Mode);
    m.Tick(rifle, 2.1f);
    Eq(PdaMode.Hidden, m.Mode);
});

Test("a handgun drawn by the player from two-handed switches to one-handed", () =>
{
    var m = TwoHanded();
    m.Tick(idle, 0.1f);
    m.Tick(gun, 0.1f);
    Eq(PdaMode.OneHanded, m.Mode);
});

Test("the PDA comes back after the inventory or a container, in the same hands", () =>
{
    var open = new[] { (idle, PdaMode.TwoHanded), (gun, PdaMode.OneHanded) };
    foreach ((PlayerContext hands, PdaMode mode) in open)
    {
        var m = mode == PdaMode.TwoHanded ? TwoHanded() : OneHanded();
        var bag = hands with { LongAction = true, Inventory = true };
        m.Tick(bag, 0.1f); Eq(PdaMode.Hidden, m.Mode); Eq(true, m.ComesBack);
        for (int i = 0; i < 100; i++) m.Tick(bag, 0.1f);
        Eq(PdaMode.Hidden, m.Mode);
        m.Tick(hands, 0.1f); Eq(mode, m.Mode); Eq(true, m.Visible); Eq(false, m.ComesBack);
        // The player closed it: it stays away.
        m.ToggleDraw(hands); m.Tick(bag, 0.1f); m.Tick(hands, 0.1f); Eq(PdaMode.Hidden, m.Mode);
    }
});

Test("the PDA stays away when something else is in the hands after the inventory, after climbing and after death", () =>
{
    var bag = idle with { LongAction = true, Inventory = true };
    var m = TwoHanded(); m.Tick(bag, 0.1f); m.Tick(idle with { HoldingOtherItem = true }, 0.1f); Eq(PdaMode.Hidden, m.Mode); m.Tick(idle, 0.1f); Eq(PdaMode.Hidden, m.Mode);
    m = TwoHanded(); m.Tick(idle with { LongAction = true }, 0.1f); m.Tick(idle, 0.1f); Eq(PdaMode.Hidden, m.Mode);
    m = TwoHanded(); m.Tick(bag, 0.1f); m.Tick(idle with { Alive = false }, 0.1f); m.Tick(idle, 0.1f); Eq(PdaMode.Hidden, m.Mode);
    m = TwoHanded(); m.Tick(bag, 0.1f); m.Reset(); m.Tick(idle, 0.1f); Eq(PdaMode.Hidden, m.Mode);
});

Test("death closes the PDA", () => { var m = OneHanded(); m.Tick(gun with { Alive = false }, 0.1f); Eq(PdaMode.Hidden, m.Mode); });
Test("reset clears everything", () => { var m = OneHanded(); m.Reset(); Eq(PdaMode.Hidden, m.Mode); Eq("", m.Message); Eq(false, m.Visible); });

PoseTests.Run(Test);
RaidTests.Run(Test);
BatteryTests.Run(Test);
MapTests.Run(Test);
CameraTests.Run(Test);
MotionTests.Run(Test);
WeatherTests.Run(Test);
SatelliteTests.Run(Test);

Console.WriteLine($"{passed} passed, {failed} failed");
return failed == 0 ? 0 : 1;
