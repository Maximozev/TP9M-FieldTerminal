using FieldTerminal.Core;

// Plain console tests: no packages to download. Exit code 1 when anything fails.
int failed = 0, passed = 0;
DriveUpdates.AreIn = true; // also in a build for a release, or the tests of the drives have none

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

Test("a row says how far its task is", () =>
{
    static string P(params TaskObjective[] o) => TaskPage.Progress(new PdaTask("1", "T", "any", o));
    TaskObjective kills = new("Kill", 7.9, 15, false), visit = new("Visit", 0, 1, false), done = new("Find", 1, 1, true);
    Eq("", P()); Eq("", P(visit)); Eq("7/15", P(kills)); Eq("1/3", P(done, visit, kills)); Eq("Done", P(done, done));
    Eq("Done", P(done, visit with { Optional = true })); Eq("7/15", P(kills, visit with { Optional = true })); Eq("0/2", P(visit with { Optional = true }, kills with { Optional = true }));
    Eq("99%", P(new TaskObjective("Collect", 399999, 400000, false))); Eq("15/15", P(kills with { Current = 99 }));
});

Test("markup and line breaks in game texts do not reach the page", () =>
{
    Eq("Big", TaskPage.Title(new PdaTask("A", "<size=900>Big</size>", null, [])));
    Eq("one two a ( b", TaskPage.Plain("one\n<b>two</b> a < b"));
    Eq("", TaskPage.Plain(null));
});

// --- Gun and tablet ------------------------------------------------------------------------------

var pdaAt = new System.Numerics.Vector3(-0.087f, -0.125f, 0.328f);
var pdaSize = new System.Numerics.Vector3(0.235f, 0.146f, 0.022f);
var level = System.Numerics.Quaternion.Identity;
GunClearance.Ball[] Gun(float x, float y = -0.13f, float z = 0.33f) => [new(new(x, y, z), 0.03f)];

Test("a gun with room beside the PDA, far below it or behind the eyes does not move it", () =>
{
    var c = new GunClearance();
    foreach (var gun in new[] { Gun(0.12f), Gun(-0.05f, -0.35f), Gun(-0.05f, -0.13f, -0.3f), Gun(-0.05f, -0.13f, 0.6f) })
        for (int i = 0; i < 100; i++) Eq(0f, c.Update(gun, 1, pdaAt, level, pdaSize, true, 1f, 0.016f));
});

Test("a gun in the way moves the PDA clear of it, never in a jump, and it comes back only when nobody walks", () =>
{
    var c = new GunClearance(); float was = 0f, speed = 0f, most = 0f;
    for (int i = 0; i < 90; i++)
    {
        float now = c.Update(Gun(0.03f), 1, pdaAt, level, pdaSize, true, 1f, 1f / 60f), v = (now - was) * 60f;
        most = Math.Max(most, Math.Abs(v - speed) * 60f); (was, speed) = (now, v);
    }
    if (GunClearance.Missing(Gun(0.03f)[0], pdaAt with { X = pdaAt.X + was }, level, pdaSize) > 0.002f) throw new Exception($"still too close: {was}");
    if (most > 12f) throw new Exception($"jumps, {most} m/s2");
    for (int i = 0; i < 300; i++) c.Update(Gun(0.2f), 1, pdaAt, level, pdaSize, true, 1f, 1f / 60f);
    if (Math.Abs(c.Now - was) > 0.003f) throw new Exception($"did not stay: {c.Now}, {was}");
    for (int i = 0; i < 600; i++) c.Update(Gun(0.2f), 1, pdaAt, level, pdaSize, false, 1f, 1f / 60f);
    if (c.Now < -0.002f) throw new Exception($"never comes back: {c.Now}");
});

Test("a gun that swings with every step does not make the PDA swing", () =>
{
    var c = new GunClearance(); float least = 9f, most = -9f;
    for (int i = 0; i < 900; i++)
    {
        float now = c.Update(Gun(0.05f + 0.03f * MathF.Sin(i / 60f * 6f)), 1, pdaAt, level, pdaSize, true, 1f, 1f / 60f);
        if (i > 240) { least = Math.Min(least, now); most = Math.Max(most, now); }
    }
    if (most - least > 0.003f || most > -0.02f) throw new Exception($"from {least} to {most}");
});

Test("a gun far in the way moves the PDA only so far, and one that does not count not at all", () =>
{
    var c = new GunClearance();
    for (int i = 0; i < 300; i++) c.Update(Gun(-0.9f), 1, pdaAt, level, pdaSize, true, 1f, 1f / 60f);
    if (c.Now < -GunClearance.Most - 0.001f || c.Now > -GunClearance.Most + 0.005f) throw new Exception($"{c.Now}");
    c.Reset();
    for (int i = 0; i < 100; i++) Eq(0f, c.Update(Gun(0f), 1, pdaAt, level, pdaSize, true, 0f, 1f / 60f));
});

Test("a gun comes to rest wherever it is held, and walking with it does not change that", () =>
{
    foreach (float x in new[] { 0.045f, 0.111f, 0.148f, 0.202f })
    {
        var g = new GunRest();
        for (int i = 0; i < 24; i++) g.Update(new(x + 0.3f - i * 0.0125f, -0.2f, 0.25f), true, 1f / 60f);
        Eq(0f, g.Now);
        for (int i = 0; i < 90; i++) g.Update(new(x, -0.2f, 0.25f), true, 1f / 60f);
        Eq(1f, g.Now);
        for (int i = 0; i < 300; i++) g.Update(new(x + 0.06f * MathF.Sin(i / 10f), -0.2f, 0.25f), true, 1f / 60f);
        Eq(1f, g.Now);
        for (int i = 0; i < 30; i++) g.Update(new(x, -0.2f, 0.25f), false, 1f / 60f);
        Eq(0f, g.Now);
    }
    var restless = new GunRest();
    for (int i = 0; i < 180; i++) restless.Update(new(0.1f + 0.15f * MathF.Sin(i / 6f), -0.2f, 0.25f), true, 1f / 60f);
    Eq(1f, restless.Now);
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
    if (most < 0.009f) throw new Exception($"hardly moves: {most}");
    if (fastest > 0.40f) throw new Exception($"jumps, at {fastest} m/s");
    if (Math.Abs(x) + Math.Abs(y) > 0.0005f) throw new Exception("still moves while standing");
});

foreach (float beat in new[] { 0.65f, 0.85f, 1.1f, 1.45f })
foreach (float fps in new[] { 30f, 60f, 144f })
Test($"the sway keeps time with legs that go at {beat * 2f:F1} steps a second, at {fps:F0} fps", () =>
{
    var s = new StrideSway(); float dt = 1f / fps, effort = beat > 1.2f ? 1f : 0.75f, worst = 0f; double sum = 0, legsAll = 0, own = 0;
    for (int i = 0; i < 12 * fps; i++)
    {
        float t = i * dt, legs = 0.22f * MathF.Sin(2f * MathF.PI * beat * t + 2f);
        s.Update(effort, legs, dt);
        if (t < 4f) continue;
        worst = Math.Max(worst, Math.Abs(s.Off));
        // To the side it goes with the speed of the legs: over the right foot while the left leg goes ahead.
        double speed = Math.Cos(2f * MathF.PI * beat * t + 2f); sum += speed * s.X; legsAll += speed * speed; own += s.X * s.X;
    }
    double goes = sum / Math.Sqrt(legsAll * own);
    if (goes < 0.97 || worst > 0.12f || Math.Abs(s.Steps - beat * 2f) > 0.08f) throw new Exception($"together {goes:F3}, beside them {worst:F2}, steps {s.Steps:F2}");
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
Test("draw with a handgun out comes out beside it, and from both hands the player can go back to it", () =>
{
    var m = new PdaStateMachine(); m.ToggleDraw(gun); Eq(PdaMode.OneHanded, m.Mode); m.Tick(gun, 5f); Eq(PdaMode.OneHanded, m.Mode); m.ToggleHands(gun); Eq(PdaMode.TwoHanded, m.Mode);
    for (int i = 0; i < 10; i++) m.Tick(gun, 0.1f); // it is still on its way
    Eq(PdaMode.TwoHanded, m.Mode); m.Tick(idle, 5f); Eq(PdaMode.TwoHanded, m.Mode);
    m.ToggleHands(idle); m.Tick(gun, 0.1f); Eq(PdaMode.OneHanded, m.Mode); m.Tick(gun, 5f); Eq(PdaMode.OneHanded, m.Mode);
});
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

Test("death closes the PDA", () => { var m = OneHanded(); m.Tick(gun with { Alive = false }, 0.1f); Eq(PdaMode.Hidden, m.Mode); });
Test("reset clears everything", () => { var m = OneHanded(); m.Reset(); Eq(PdaMode.Hidden, m.Mode); Eq("", m.Message); Eq(false, m.Visible); });

PoseTests.Run(Test);
PowerTests.Run(Test);
WeatherTests.Run(Test);
RaidTests.Run(Test);
LookTests.Run(Test);
FinishTests.Run(Test);
ShadeTests.Run(Test);
MapChoiceTests.Run(Test);
AppTests.Run(Test);
SnakeTests.Run(Test);
BlocksTests.Run(Test);
GunHandTests.Run(Test);
RecordingTests.Run(Test);
SatelliteTests.Run(Test);
MapTests.Run(Test);
UnitTests.Run(Test);
ReachTests.Run(Test);
CameraTests.Run(Test);
BatteryTests.Run(Test);
BatteryPickTests.Run(Test);
StickTests.Run(Test);
UpdateTests.Run(Test);
WearTests.Run(Test);
ScreenDamageTests.Run(Test);
CaseDamageTests.Run(Test);
StickerTests.Run(Test);
OtherTests.Run(Test);
PingTests.Run(Test);
CarriedTests.Run(Test);

Console.WriteLine($"{passed} passed, {failed} failed");
return failed == 0 ? 0 : 1;
