using System;
using System.Collections.Generic;
using System.Linq;
using FieldTerminal.Core;

/// <summary>The game on the drive with Snake: its rules, its menus, and its picture.</summary>
internal static class SnakeTests
{
    private static class Assert
    {
        public static void True(bool value, string what = "") { if (!value) throw new Exception($"not true: {what}"); }
        public static void False(bool value) => True(!value, "should be false");
        public static void Equal<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"expected {expected}, got {actual}"); }
    }

    public static void Run(Action<string, Action> test)
    {
        test("a whole round of Snake can be won, and nothing ever lies on the snake", () => { AWholeRoundCanBeWon(1); AWholeRoundCanBeWon(2); AWholeRoundCanBeWon(3); });
        test("the snake cannot turn into its own neck, and two turns can wait", () => { ItCannotTurnIntoItsOwnNeck(); });
        test("a turn of the snake comes at the corner where its head is seen, late or early", () => ATurnComesAtOnce());
        test("Snake is as quick with many turns as without", () => TurnsDoNotMakeItQuicker());
        test("at the wall the snake has one step to turn", () => { AtTheWallThereIsOneStepToTurn(); });
        test("without walls the snake comes out on the other side", () => { WithoutWallsItComesOutOnTheOtherSide(); });
        test("a tap on the field steers the snake towards it", () => { ATapSteersTowardsIt(); });
        test("Snake counts down, plays, and remembers the best points", () => { ItCountsDownThenPlaysThenRemembersTheBest(); });
        test("after a crash the keys of Snake wait a moment", () => { AfterACrashTheKeysWaitAMoment(); });
        test("Snake waits when the player looks elsewhere", () => { ItWaitsWhenThePlayerLooksElsewhere(); });
        test("speed and walls of Snake are kept", () => { TheSwitchesAreKept(); });
        test("Snake gets quicker, but not too quick", () => { ItGetsQuickerButNotTooQuick(); });
        test("the snake glides without a jump", () => { TheHeadGlidesWithoutAJump(true); TheHeadGlidesWithoutAJump(false); });
        test("the snake is seen where it is, also while it grows, turns and goes over the edge, and has few parts", () => { ItCoversWhereItIs(true); ItCoversWhereItIs(false); });
        test("a snake that stands at a wall cannot turn into its neck", () => WhoStandsAtAWallCannotTurnBack());
        test("Snake stands any keys at any time", () => AnyKeysAtAnyTime());
        test("Snake costs next to nothing in a frame, and leaves nothing to tidy up", () => ItCostsNothing());
        test("Snake fits into every interface", () => { ItFitsIntoEveryInterface(364f, 240f); ItFitsIntoEveryInterface(410f, 202f); ItFitsIntoEveryInterface(415f, 221f); ItFitsIntoEveryInterface(409f, 200f); ItFitsIntoEveryInterface(414f, 209f); ItFitsIntoEveryInterface(415f, 211f); });
    }

    private static SnakeApp New(out Func<string> saved, string text = "", int seed = 1)
    {
        string kept = text;
        saved = () => kept;
        var app = new SnakeApp(() => kept, t => kept = t, new Random(seed));
        app.Read();
        return app;
    }

    private static void Run(SnakeApp app, float seconds) { for (float t = 0f; t < seconds; t += 0.02f) app.Step(0.02f); }

    private static SnakeApp Playing(int seed = 1) { SnakeApp app = New(out _, seed: seed); app.Choose(); Run(app, 1.4f); return app; }

    /// <summary>Goes over the whole field again and again, so it gets every apple without ever meeting itself.</summary>
    private static SnakeWay Tour(SnakeRound.Cell at)
    {
        if (at.X == 0) return at.Y == 0 ? SnakeWay.Right : SnakeWay.Up;
        if (at.Y % 2 == 0) return at.X < SnakeRound.Columns - 1 ? SnakeWay.Right : SnakeWay.Down;
        return at.X > 1 || at.Y == SnakeRound.Rows - 1 ? SnakeWay.Left : SnakeWay.Down;
    }

    private static (SnakeRound?, SnakeRound.Cell) _steered;

    private static void Steer(SnakeRound round)
    {
        if (_steered == (round, round.Body[0])) return; // once in each cell
        _steered = (round, round.Body[0]);
        SnakeWay to = Tour(round.Body[0]);
        if (to == round.Way) return;
        if (!round.Turn(to)) round.Turn(to is SnakeWay.Up or SnakeWay.Down ? SnakeWay.Right : round.Body[0].Y > 0 ? SnakeWay.Up : SnakeWay.Down);
    }

    private static void AWholeRoundCanBeWon(int seed)
    {
        var round = new SnakeRound(true, new Random(seed));
        int bonus = 0, longest = 0;
        for (int i = 0; i < 200_000 && !round.IsOver; i++)
        {
            Steer(round);
            if (round.Step() == GameCue.Bonus) bonus++;
            Assert.True(round.Body.Count >= longest, "it got shorter");
            longest = round.Body.Count;
            Assert.Equal(longest, round.Body.Distinct().Count());
            if (round.Apple is { } apple) Assert.True(!round.Body.Contains(apple), "it lies on the snake");
            if (round.Bonus is { } gold) { Assert.True(!round.Body.Contains(gold), "it lies on the snake"); Assert.True(round.Apple != gold, "both on one cell"); }
        }
        Assert.True(round.IsWon, $"{round.Body.Count} cells");
        Assert.True(round.Apple == null);
        Assert.True(bonus > 0);
    }

    private static void ItCannotTurnIntoItsOwnNeck()
    {
        var round = new SnakeRound(true, new Random(1));
        Assert.False(round.Turn(SnakeWay.Left));
        Assert.True(round.Turn(SnakeWay.Up));
        Assert.False(round.Turn(SnakeWay.Down)); // after the turn that waits
        Assert.True(round.Turn(SnakeWay.Left));
        Assert.False(round.Turn(SnakeWay.Down)); // two wait already
        SnakeRound.Cell from = round.Body[0];
        round.Step(); round.Step();
        Assert.Equal(new SnakeRound.Cell(from.X - 1, from.Y - 1), round.Body[0]);
    }

    /// <summary>Just after a step.</summary>
    private static SnakeApp Stepped(out SnakeRound.Cell head)
    {
        SnakeApp app = Playing();
        SnakeRound.Cell was = app.Round!.Body[0];
        while (app.Round.Body[0] == was) app.Step(0.002f);
        head = app.Round.Body[0];
        return app;
    }

    private static void ATurnComesAtOnce()
    {
        // Late: the head has only just left the cell before.
        SnakeApp app = Stepped(out SnakeRound.Cell head);
        app.Step(app.Pace * 0.2f);
        Assert.True(app.Turn(SnakeWay.Up), "late");
        Assert.Equal(new SnakeRound.Cell(head.X - 1, head.Y - 1), app.Round!.Body[0]);
        Assert.Equal(app.Round.Body.Count, app.Round.Body.Distinct().Count());
        Assert.False(app.Turn(SnakeWay.Down));
        // Early: it hurries to the next one and turns there.
        app = Stepped(out head);
        app.Step(app.Pace * 0.5f);
        Assert.True(app.Turn(SnakeWay.Up), "early");
        Assert.Equal(head, app.Round!.Body[0]);
        float took = 0f;
        while (app.Round.Body[0] == head) { app.Step(0.002f); took += 0.002f; }
        Assert.Equal(new SnakeRound.Cell(head.X, head.Y - 1), app.Round.Body[0]);
        Assert.True(took < app.Pace * 0.2f, $"it took {took}");
        // Round and back with two quick keys.
        Assert.True(app.Turn(SnakeWay.Left), "back");
        // An apple is not given back.
        for (int seed = 1; seed < 4; seed++)
        {
            app = Playing(seed);
            for (int i = 0; i < 20_000 && app.Round!.Apples == 0; i++) { Steer(app.Round); app.Step(0.01f); }
            int apples = app.Round!.Apples, length = app.Round.Body.Count;
            head = app.Round.Body[0];
            foreach (SnakeWay way in (SnakeWay[])[SnakeWay.Up, SnakeWay.Right, SnakeWay.Down, SnakeWay.Left]) app.Round.TurnBack(way);
            Assert.Equal((1, apples, length, head), (1, app.Round.Apples, app.Round.Body.Count, app.Round.Body[0]));
        }
    }

    private static void TurnsDoNotMakeItQuicker()
    {
        int Cells(bool turns)
        {
            SnakeApp app = New(out _, "0 1 0");
            app.Choose(); Run(app, 1.4f);
            int cells = 0, frame = 0;
            SnakeRound.Cell last = app.Round!.Body[0];
            for (float t = 0f; t < 6f && app.Round.Apples == 0; t += 0.01f, frame++)
            {
                if (turns && frame % 60 == 40) app.Turn(app.Round.Way is SnakeWay.Right ? SnakeWay.Down : SnakeWay.Right);
                app.Step(0.01f);
                if (app.Round.Body[0] != last) { if (Math.Abs(app.Round.Body[0].X - last.X) + Math.Abs(app.Round.Body[0].Y - last.Y) != 2) cells++; last = app.Round.Body[0]; }
            }
            return (int)(cells * 600f / frame);
        }
        int straight = Cells(false), winding = Cells(true);
        Assert.True(Math.Abs(straight - winding) <= 2, $"{straight} cells, with turns {winding}");
    }

    private static void AtTheWallThereIsOneStepToTurn()
    {
        foreach (bool turns in new[] { true, false })
        {
            var round = new SnakeRound(true, new Random(1));
            while (round.Body[0].X < SnakeRound.Columns - 1) round.Step();
            Assert.Equal(GameCue.None, round.Step());
            Assert.True(round.IsStuck);
            if (turns) round.Turn(SnakeWay.Up);
            Assert.Equal(turns ? GameCue.None : GameCue.Crash, round.Step() == GameCue.Crash ? GameCue.Crash : GameCue.None);
            Assert.Equal(!turns, round.IsOver);
        }
    }

    private static void WithoutWallsItComesOutOnTheOtherSide()
    {
        var round = new SnakeRound(false, new Random(1));
        while (round.Body[0].X < SnakeRound.Columns - 1) round.Step();
        round.Step();
        Assert.Equal(new SnakeRound.Cell(0, SnakeRound.Rows / 2), round.Body[0]);
        Assert.False(round.IsOver);
    }

    private static void ATapSteersTowardsIt()
    {
        var round = new SnakeRound(true, new Random(1));
        Assert.Equal(SnakeWay.Up, round.Towards(20f, 1f));
        Assert.Equal(SnakeWay.Down, round.Towards(20f, 11f));
        round.Turn(SnakeWay.Up);
        Assert.Equal(SnakeWay.Left, round.Towards(1f, 1f));
        Assert.Equal(SnakeWay.Right, round.Towards(23f, 1f));
    }

    private static void ItCountsDownThenPlaysThenRemembersTheBest()
    {
        SnakeApp app = New(out Func<string> saved);
        Assert.Equal(GameStage.Menu, app.Stage);
        app.Choose();
        Assert.Equal((GameStage.Ready, 3), (app.Stage, app.Left));
        Run(app, 0.5f);
        Assert.Equal(2, app.Left);
        Run(app, 1f);
        Assert.Equal(GameStage.Playing, app.Stage);
        var heard = new HashSet<GameCue>();
        for (int i = 0; i < 20_000 && app.Round!.Apples < 6; i++) { Steer(app.Round); heard.Add(app.Step(0.02f)); }
        Assert.True(heard.Contains(GameCue.Eat), "GameCue.Eat");
        for (int i = 0; i < 20_000 && app.Stage == GameStage.Playing; i++) heard.Add(app.Step(0.02f)); // straight into the wall
        Assert.Equal(GameStage.Over, app.Stage);
        Assert.True(heard.Contains(GameCue.Record), "GameCue.Record");
        Assert.True(app.IsRecord);
        Assert.True(app.Best >= 60);
        SnakeApp next = New(out _, saved());
        Assert.Equal(app.Best, next.Best);
    }

    private static void AfterACrashTheKeysWaitAMoment()
    {
        SnakeApp app = Playing();
        for (int i = 0; i < 2000 && app.Stage == GameStage.Playing; i++) app.Step(0.02f);
        Assert.Equal(GameStage.Over, app.Stage);
        Assert.False(app.Pick(1));
        app.Choose();
        Assert.True(app.Back());
        Assert.Equal(GameStage.Over, app.Stage);
        Run(app, 0.8f);
        Assert.True(app.Back());
        Assert.Equal(GameStage.Menu, app.Stage);
        Assert.False(app.Back());
    }

    private static void ItWaitsWhenThePlayerLooksElsewhere()
    {
        SnakeApp app = Playing();
        SnakeRound round = app.Round!;
        SnakeRound.Cell head = round.Body[0];
        app.Step(30f); // it was put away
        Assert.Equal(GameStage.Paused, app.Stage);
        Assert.Equal(head, round.Body[0]);
        Assert.False(app.Back()); // leaving the app keeps the game
        app.Choose();
        Assert.Equal(GameStage.Ready, app.Stage);
        Assert.True(ReferenceEquals(round, app.Round));
        Run(app, 1.5f);
        app.Step(0.02f, held: false);
        Assert.Equal(GameStage.Paused, app.Stage);
    }

    private static void TheSwitchesAreKept()
    {
        SnakeApp app = New(out Func<string> saved, "120 1 1");
        app.Pick(1); app.Choose();
        app.Pick(2); app.Choose();
        Assert.Equal("120 2 0", saved());
        Assert.Equal((SnakeSpeed.Fast, false), (app.Speed, app.Walls));
        foreach (string bad in new[] { "", "x", "-5 9 9", "12 7", "99999999999999 1 1" }) { SnakeApp other = New(out _, bad); Assert.True(other.Best >= 0); Assert.True((int)other.Speed is >= 0 and <= 2); }
    }

    private static void ItGetsQuickerButNotTooQuick()
    {
        SnakeApp app = New(out _, "0 2 1");
        app.Choose(); Run(app, 1.4f);
        float first = app.Pace;
        for (int i = 0; i < 400_000 && app.Round!.Apples < 45 && app.Stage == GameStage.Playing; i++) { Steer(app.Round); app.Step(0.01f); }
        Assert.True(app.Pace < first);
        Assert.True(app.Pace > 0.06f);
    }

    private static void TheHeadGlidesWithoutAJump(bool walls)
    {
        var round = new SnakeRound(walls, new Random(4));
        (float X, float Y)? last = null;
        for (int i = 0; i < 400; i++)
        {
            Steer(round);
            round.Step();
            for (float part = 0f; part <= 1f; part += 0.25f)
            {
                var parts = new List<SnakePart>();
                SnakePicture.Draw(round, part, 0f, false, parts);
                Assert.True(parts.All(p => p.Wide > 0f && p.High > 0f && (!p.Round || p.Wide <= 1.1f)), "a part");
                SnakePart head = parts.Last(p => p.Ink == SnakeInk.Body && p.Wide > 0.9f);
                if (last is { } was) Assert.True(Math.Abs(head.X - was.X) + Math.Abs(head.Y - was.Y) < 0.5f, $"step {i}, part {part}");
                last = (head.X, head.Y);
            }
        }
    }

    private static void ItFitsIntoEveryInterface(float wide, float high)
    {
        var at = new SnakeLayout(wide, high);
        Assert.True(at.Cell >= 13.5f);
        Assert.True(at.FieldX >= 4f && at.FieldY >= SnakeLayout.Head && at.FieldY + at.FieldHigh <= high - 4f);
        Assert.True(GameMenu.High(3) <= at.FieldHigh && GameMenu.Wide <= at.FieldWide);
    }

    /// <summary>Where the snake covers the field, as a picture of four points for each cell.</summary>
    private static (int Count, float Area) Cover(SnakeRound round, float part)
    {
        var parts = new List<SnakePart>(); SnakePicture.Draw(round, part, 0f, false, parts);
        int seen = 0;
        for (int y = 0; y < SnakeRound.Rows * 8; y++) for (int x = 0; x < SnakeRound.Columns * 8; x++)
        {
            float px = (x + 0.5f) / 8f, py = (y + 0.5f) / 8f;
            foreach (SnakePart p in parts)
            {
                if (p.Ink != SnakeInk.Body || px < p.X || py < p.Y || px >= p.X + p.Wide || py >= p.Y + p.High) continue;
                float dx = px - p.X - p.Wide / 2f, dy = py - p.Y - p.High / 2f;
                if (!p.Round || dx * dx + dy * dy <= p.Wide * p.Wide / 4f) { seen++; break; }
            }
        }
        return (parts.Count, seen / 64f);
    }

    private static void ItCoversWhereItIs(bool walls)
    {
        var round = new SnakeRound(walls, new Random(6)); float last = -1f;
        // With walls all over the field, first short and then long, and without them like stairs, over both edges.
        for (int i = 0, seen = 0; seen < 500 && !round.IsOver; i++)
        {
            if (walls) Steer(round); else if (i % 7 == 0) round.Turn(SnakeWay.Down); else if (i % 7 == 1) round.Turn(SnakeWay.Right);
            round.Step();
            if (walls && i > 150 && round.Body.Count < 60) { last = -1f; continue; }
            seen++;
            foreach (float part in new[] { 0f, 0.5f, 0.999f })
            {
                (int count, float area) = Cover(round, part);
                Assert.True(last < 0f || Math.Abs(area - last) < 0.75f, $"step {i} part {part}: covers {last} and then {area} cells"); // nothing jumps, blinks or is missing
                Assert.True(count < 60 + 6 * SnakeRound.Rows, $"{count} parts for {round.Body.Count} cells");
                Assert.True(area > 0.62f * (round.Body.Count - 3), $"step {i}: only {area} cells are covered of {round.Body.Count}");
                last = area;
            }
        }
        Assert.True(!round.IsOver && (!walls || round.Body.Count >= 60), "it grew");
    }

    private static void WhoStandsAtAWallCannotTurnBack()
    {
        var round = new SnakeRound(true, new Random(1)); round.Turn(SnakeWay.Up);
        while (round.Body[0].Y > 0) round.Step();
        round.Turn(SnakeWay.Right); round.Step(); round.Turn(SnakeWay.Up); round.Step();
        Assert.True(round.IsStuck); Assert.False(round.Turn(SnakeWay.Left)); Assert.True(round.Turn(SnakeWay.Right)); round.Step(); Assert.False(round.IsOver);
    }

    /// <summary>Anything can be pressed at any time: it never breaks, and never loses the best points.</summary>
    private static void AnyKeysAtAnyTime()
    {
        for (int seed = 0; seed < 60; seed++)
        {
            var random = new Random(seed); SnakeApp app = New(out Func<string> saved, seed: seed); int best = 0;
            var parts = new List<SnakePart>();
            for (int i = 0; i < 6000; i++)
            {
                switch (random.Next(30)) { case 0: app.Choose(); break; case 1: app.Back(); break; case 2: app.Pause(); break; case 3: app.Pick(random.Next(-1, 4)); break; case < 12: app.Turn((SnakeWay)random.Next(4)); break; case 12: app.Tap(random.Next(24), random.Next(12)); break; }
                app.Step(random.Next(200) == 0 ? 1f : (float)random.NextDouble() * 0.05f, random.Next(100) != 0);
                Assert.True(app.Lines.Count == 0 ? app.Steers : app.Picked < app.Lines.Count, "the picked line"); Assert.True(app.Best >= best, "the best points"); best = app.Best; Assert.True(app.Heading.Title.Length > 0);
                if (app.Round is not { } round) { Assert.Equal(GameStage.Menu, app.Stage); continue; }
                Assert.Equal(round.Body.Count, round.Body.Distinct().Count());
                for (int k = 1; k < round.Body.Count; k++) { int dx = Math.Abs(round.Body[k].X - round.Body[k - 1].X), dy = Math.Abs(round.Body[k].Y - round.Body[k - 1].Y); Assert.True((dx is 1 or SnakeRound.Columns - 1 && dy == 0) || (dy is 1 or SnakeRound.Rows - 1 && dx == 0), "torn"); }
                parts.Clear(); SnakePicture.Draw(round, app.Part, i, app.Stage == GameStage.Over, parts); Assert.True(parts.All(p => p.Wide > 0f && p.High > 0f));
            }
            Assert.True(saved().Length == 0 || saved().StartsWith(app.Best + " "), saved());
        }
    }

    // .NET Framework cannot say it; the same code is measured with the other one.
#if NETFRAMEWORK
    private static long Allocated() => 0;
#else
    private static long Allocated() => GC.GetAllocatedBytesForCurrentThread();
#endif

    private static void ItCostsNothing()
    {
        SnakeApp app = New(out _, "0 2 1"); app.Choose(); Run(app, 1.4f);
        for (int i = 0; i < 400_000 && app.Round!.Body.Count < 150 && app.Stage == GameStage.Playing; i++) { Steer(app.Round); app.Step(0.01f); }
        Assert.True(app.Stage == GameStage.Playing, "it plays"); var parts = new List<SnakePart>(512); SnakePicture.Draw(app.Round!, 0.5f, 0f, false, parts); parts.Clear();
        long before = Allocated(); var clock = System.Diagnostics.Stopwatch.StartNew(); const int frames = 5000;
        for (int i = 0; i < frames; i++) { Steer(app.Round!); app.Step(0.007f); parts.Clear(); SnakePicture.Draw(app.Round!, app.Part, i * 0.007f, false, parts); }
        double each = clock.Elapsed.TotalMilliseconds / frames; long bytes = (Allocated() - before) / frames;
        Assert.True(app.Stage == GameStage.Playing, "it still plays"); Console.WriteLine($"      Snake of {app.Round!.Body.Count} cells: {each * 1000:F1} us and {bytes} bytes in a frame, {parts.Count} parts");
        Assert.True(each < 0.2, $"{each} ms"); Assert.True(bytes < 16, $"{bytes} bytes");
    }
}
