using System;
using System.Collections.Generic;
using System.Linq;
using FieldTerminal.Core;

/// <summary>The game on the drive with Falling Blocks: its rules, how the keys feel, and its picture.</summary>
internal static class BlocksTests
{
    private static void True(bool value, string what) { if (!value) throw new Exception($"not true: {what}"); }
    private static void Eq<T>(T expected, T actual, string what) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"{what}: expected {expected}, got {actual}"); }

    public static void Run(Action<string, Action> test)
    {
        test("Falling Blocks brings all seven pieces before one comes again", BringsAll);
        test("a piece of Falling Blocks turns in a circle, also beside a wall and on the ground", TurnsEverywhere);
        test("full rows of Falling Blocks light up, go out, and what is above comes down", RowsGo);
        test("the keys of Falling Blocks move at once, wait, and go on", KeysFeel);
        test("a piece of Falling Blocks can still be moved when it lies, but not forever", LiesAWhile);
        test("down is quicker, stops with the next piece, and the throw sets it at once", DownAndThrow);
        test("a turn while rows go out is for the next piece", TurnWaits);
        test("a click beside the piece moves it, on it turns it, and below throws it", Taps);
        test("Falling Blocks gets quicker, ends at the top, and remembers the best points", EndsAndRemembers);
        test("Falling Blocks waits when the player looks elsewhere", WaitsElsewhere);
        test("Falling Blocks stands any keys at any time, and its picture is right", AnyKeys);
        test("Falling Blocks plays the same with 30 and with 240 pictures a second", SameAtEveryRate);
        test("Falling Blocks costs next to nothing in a frame, and leaves nothing to tidy up", CostsNothing);
        test("Falling Blocks fits into every interface", () => { foreach ((float w, float h) in new[] { (364f, 240f), (410f, 202f), (415f, 221f), (409f, 200f), (414f, 209f), (415f, 211f) }) Fits(w, h); });
    }

    private static BlocksApp New(string text = "", int seed = 1) => New(out _, text, seed);
    private static BlocksApp New(out Func<string> saved, string text = "", int seed = 1)
    {
        string kept = text; saved = () => kept;
        var app = new BlocksApp(() => kept, t => kept = t, new Random(seed)); app.Read(); return app;
    }
    private static BlocksApp Playing(string text = "0 0 1", int seed = 1) { BlocksApp app = New(text, seed); app.Choose(); Run(app, 1.36f); Eq(GameStage.Playing, app.Stage, "plays"); return app; }
    private static void Run(BlocksApp app, float seconds, float step = 0.01f) { for (float t = 0f; t < seconds; t += step) app.Step(step); }
    private static int Filled(BlocksRound round) { int n = 0; for (int y = 0; y < BlocksRound.Rows; y++) for (int x = 0; x < BlocksRound.Columns; x++) if (round[x, y] != 0) n++; return n; }

    /// <summary>A player who looks where it leaves the fewest holes. Good enough to clear many rows.</summary>
    private static (int Turns, int X) Best(BlocksRound round)
    {
        var best = (0, round.X); double least = double.MaxValue;
        for (int turns = 0; turns < 4; turns++) for (int x = -2; x < BlocksRound.Columns; x++)
        {
            BlocksRound.Cell[] shape = Turned(round, turns); int y = 0; bool Free(int at) => shape.All(c => x + c.X is >= 0 and < BlocksRound.Columns && at + c.Y < BlocksRound.Rows && (at + c.Y < 0 || round[x + c.X, at + c.Y] == 0));
            if (!Free(0)) continue; while (Free(y + 1)) y++;
            bool At(int cx, int cy) => round[cx, cy] != 0 || shape.Any(c => x + c.X == cx && y + c.Y == cy);
            double cost = 0; int before = -1;
            for (int cx = 0; cx < BlocksRound.Columns; cx++) { int top = 0; while (top < BlocksRound.Rows && !At(cx, top)) top++; int high = BlocksRound.Rows - top; cost += 0.51 * high; for (int cy = top + 1; cy < BlocksRound.Rows; cy++) if (!At(cx, cy)) cost += 3.6; if (before >= 0) cost += 0.18 * Math.Abs(high - before); before = high; }
            for (int cy = 0; cy < BlocksRound.Rows; cy++) if (Enumerable.Range(0, BlocksRound.Columns).All(cx => At(cx, cy))) cost -= 5.8;
            if (cost < least) (least, best) = (cost, (turns, x));
        }
        return best;
    }
    private static BlocksRound.Cell[] Turned(BlocksRound round, int turns)
    {
        int size = round.Kind == 0 ? 4 : round.Kind == 1 ? 2 : 3; BlocksRound.Cell[] shape = BlocksRound.ShapeOf(round.Kind);
        for (int i = 0; i < turns; i++) shape = shape.Select(c => new BlocksRound.Cell(size - 1 - c.Y, c.X)).ToArray(); return shape;
    }
    private static void Place(BlocksRound round) { (int turns, int x) = Best(round); while (round.Turns != turns && round.Turn()) { } while (round.X != x && round.Move(Math.Sign(x - round.X))) { } while (round.Down()) { } round.Set(); }

    private static void BringsAll()
    {
        var round = new BlocksRound(new Random(3)); var seen = new List<int>();
        for (int i = 0; i < 70; i++) { seen.Add(round.Kind); Place(round); round.Clear(); True(!round.IsOver, "it goes on"); }
        for (int i = 0; i < 70; i += 7) Eq(7, seen.Skip(i).Take(7).Distinct().Count(), $"bag {i / 7}");
    }

    private static void TurnsEverywhere()
    {
        for (int seed = 0; seed < 30; seed++) for (int side = -1; side <= 1; side++)
        {
            var round = new BlocksRound(new Random(seed)); for (int i = 0; i < 6; i++) round.Down();
            while (side != 0 && round.Move(side)) { }
            for (int i = 0; i < 4; i++) { True(round.Turn(), "beside a wall"); while (side != 0 && round.Move(side)) { } }
            Eq(0, round.Turns, "a circle"); while (round.Down()) { }
            True(round.Turn(), "on the ground"); True(round.Shape.All(c => round.X + c.X is >= 0 and < BlocksRound.Columns && round.Y + c.Y < BlocksRound.Rows), "inside");
        }
    }

    private static void RowsGo()
    {
        var round = new BlocksRound(new Random(5)); int pieces = 0, gone = 0;
        while (pieces < 400 && !round.IsOver)
        {
            Place(round); pieces++; int full = round.Full;
            for (int y = 0; y < BlocksRound.Rows; y++) Eq(Enumerable.Range(0, BlocksRound.Columns).All(x => round[x, y] != 0), round.IsFull(y), "full");
            True(full == 0 || !round.HasPiece && !round.Move(1) && !round.Turn() && !round.Down(), "no piece until then");
            round.Clear(); gone += full; Eq(gone, round.Lines, "lines"); Eq(pieces * 4 - gone * 10, Filled(round), "nothing is lost");
        }
        True(gone > 100, $"{gone} rows");
    }

    private static void KeysFeel()
    {
        BlocksApp app = Playing(); int x = app.Round!.X;
        app.Hold(true, false, false); True(app.Turn(SnakeWay.Left), "goes"); Eq(x - 1, app.Round.X, "at once");
        for (int i = 0; i < 15; i++) { app.Hold(true, false, false); app.Step(0.01f); } Eq(x - 1, app.Round.X, "waits");
        for (int i = 0; i < 8; i++) { app.Hold(true, false, false); app.Step(0.01f); } Eq(x - 3, app.Round.X, "goes on");
        app.Hold(false, false, false); app.Step(0.3f); Eq(x - 3, app.Round.X, "stops");
        // The other one while the first is still down.
        app.Hold(true, false, false); app.Turn(SnakeWay.Left); app.Hold(true, true, false); int at = app.Round.X; app.Turn(SnakeWay.Right); Eq(at + 1, app.Round.X, "back"); app.Hold(true, false, false); app.Step(0.01f); Eq(at + 1, app.Round.X, "not at once");
        int turns = app.Round.Turns; if (app.Round.Kind != 1) { True(app.Turn(SnakeWay.Up), "turns"); True(app.Round.Turns != turns, "at once"); }
    }

    private static void LiesAWhile()
    {
        BlocksApp app = Playing(); app.Hold(false, false, false); while (app.Round!.Down()) { }
        Run(app, 0.4f); True(app.Turn(SnakeWay.Left), "moves"); app.Hold(false, false, false); Run(app, 0.4f); Eq(0, Filled(app.Round), "again some time"); Run(app, 0.15f); Eq(4, Filled(app.Round), "stays");
        app = Playing(); while (app.Round!.Down()) { }
        float took = 0f; int n = 0; while (Filled(app.Round) == 0 && took < 30f) { if (n++ % 20 == 0) app.Turn(n / 20 % 2 == 0 ? SnakeWay.Left : SnakeWay.Right); app.Step(0.01f); took += 0.01f; }
        True(took is > 1f and < 5f, $"not forever: {took}");
    }

    private static void DownAndThrow()
    {
        BlocksApp app = Playing(); int points = app.Points; float took = 0f; app.Hold(false, false, true); app.Turn(SnakeWay.Down);
        while (Filled(app.Round!) == 0 && took < 5f) { app.Hold(false, false, true); app.Step(0.01f); took += 0.01f; }
        True(took < 1.5f && app.Points > points + 10, $"quicker: {took}"); int y = app.Round!.Y;
        for (int i = 0; i < 30; i++) { app.Hold(false, false, true); app.Step(0.01f); } Eq(y, app.Round.Y, "the next one does not");
        app.Hold(false, false, false); app.Step(0.01f); app.Hold(false, false, true); app.Turn(SnakeWay.Down); for (int i = 0; i < 10; i++) { app.Hold(false, false, true); app.Step(0.01f); } True(app.Round.Y >= y + 2, "until it is pressed again");
        app = Playing(); points = app.Points; True(app.Throw(), "throws"); Eq(GameCue.Set, app.Step(0.01f), "stays at once"); Eq(4, Filled(app.Round!), "it lies"); True(app.Points >= points + 24, "points");
        app = Playing(); while (app.Round!.Down()) { } app.Turn(SnakeWay.Down); Eq(GameCue.Set, app.Step(0.01f), "down on the ground");
    }

    private static void TurnWaits()
    {
        for (int seed = 1; seed < 20; seed++)
        {
            BlocksApp app = Playing(seed: seed);
            for (int i = 0; i < 200 && app.Round!.Full == 0; i++) { Place(app.Round); }
            True(app.Round!.Full > 0, "full"); int next = app.Round.Next; if (next == 1) continue;
            True(app.Turn(SnakeWay.Up), "taken"); app.Step(BlocksApp.Clearing + 0.01f); Eq((next, 1), (app.Round.Kind, app.Round.Turns), "turned"); app.Turn(SnakeWay.Up); Eq(2, app.Round.Turns, "once"); return;
        }
        throw new Exception("never");
    }

    private static void Taps()
    {
        BlocksApp app = Playing(); int x = app.Round!.X; True(app.Tap(0.5f, 9f), "left"); Eq(x - 1, app.Round.X, "left"); app.Tap(9.5f, 0f); Eq(x, app.Round.X, "right");
        app = Playing(seed: Enumerable.Range(1, 50).First(s => new BlocksRound(new Random(s)).Kind != 1)); app.Tap(app.Round!.X + 1.5f, app.Round.Y + 1.5f); Eq(1, app.Round.Turns, "turns"); app.Tap(app.Round.X + 1.5f, 16f); Eq(GameCue.Set, app.Step(0.01f), "thrown");
    }

    private static void EndsAndRemembers()
    {
        BlocksApp app = New(out Func<string> saved, "50 2 0"); app.Choose(); Run(app, 1.4f); float first = app.Pace; int level = app.Level; var heard = new HashSet<GameCue>();
        for (int i = 0; i < 400_000 && app.Round!.Lines < 25 && app.Stage == GameStage.Playing; i++) { if (app.Round.HasPiece) { (int turns, int x) = Best(app.Round); while (app.Round.Turns != turns && app.Turn(SnakeWay.Up)) { } while (app.Round.X != x && app.Turn(x < app.Round.X ? SnakeWay.Left : SnakeWay.Right)) { } app.Throw(); } heard.Add(app.Step(0.02f)); }
        True(app.Pace < first && app.Level == level + 2, "quicker"); True(heard.Contains(GameCue.Eat) && heard.Contains(GameCue.Set), "heard");
        while (app.Stage == GameStage.Playing) { app.Throw(); heard.Add(app.Step(0.02f)); }
        Eq(GameStage.Over, app.Stage, "over"); True(heard.Contains(GameCue.Record) && app.IsRecord && app.Best > 1000, "a record"); Eq($"{app.Best} 2 0", saved(), "kept"); BlocksApp next = New(saved()); Eq((app.Best, BlocksSpeed.Fast, false), (next.Best, next.Speed, next.Shadow), "read");
        foreach (string bad in new[] { "", "x", "-5 9 9", "12 7", "99999999999999 1 1" }) { BlocksApp other = New(bad); True(other.Best >= 0 && (int)other.Speed is >= 0 and <= 2, bad); }
    }

    private static void WaitsElsewhere()
    {
        BlocksApp app = Playing(); BlocksRound round = app.Round!; int y = round.Y; app.Step(30f); Eq(GameStage.Paused, app.Stage, "put away"); Eq(y, round.Y, "nothing fell"); True(!app.Turn(SnakeWay.Left) && !app.Throw() && !app.Tap(1f, 1f), "no keys"); True(!app.Back(), "leaving keeps it"); app.Choose(); True(ReferenceEquals(round, app.Round), "the same"); Run(app, 1.5f); app.Step(0.02f, false); Eq(GameStage.Paused, app.Stage, "held");
    }

    private static void AnyKeys()
    {
        for (int seed = 0; seed < 40; seed++)
        {
            var random = new Random(seed); BlocksApp app = New(out Func<string> saved, seed: seed); var picture = new BlocksPicture(c => (uint)c | 0xFF000000); var fresh = new BlocksPicture(c => (uint)c | 0xFF000000); int best = 0;
            for (int i = 0; i < 4000; i++)
            {
                switch (random.Next(40)) { case 0: app.Choose(); break; case 1: app.Back(); break; case 2: app.Pause(); break; case 3: app.Pick(random.Next(-1, 4)); break; case < 16: app.Turn((SnakeWay)random.Next(4)); break; case 16: app.Tap(random.Next(10), random.Next(18)); break; case 17: app.Throw(); break; case < 24: app.Hold(random.Next(2) == 0, random.Next(2) == 0, random.Next(2) == 0); break; }
                app.Step(random.Next(300) == 0 ? 1f : (float)random.NextDouble() * 0.05f, random.Next(200) != 0);
                True(app.Lines.Count == 0 ? app.Steers : app.Picked < app.Lines.Count, "the picked line"); True(app.Best >= best && app.Heading.Title.Length > 0, "the best points"); best = app.Best;
                if (app.Round is { HasPiece: true } round) foreach (BlocksRound.Cell c in round.Shape) True(round.X + c.X is >= 0 and < BlocksRound.Columns && round.Y + c.Y < BlocksRound.Rows && (round.Y + c.Y < 0 || round[round.X + c.X, round.Y + c.Y] == 0), "in another one");
                picture.Draw(app.Round, app.Part, app.Shadow);
                if (i % 50 == 0) { fresh.Forget(); fresh.Draw(app.Round, app.Part, app.Shadow); True(fresh.Pixels.SequenceEqual(picture.Pixels), "the picture"); True(!picture.Draw(app.Round, app.Part, app.Shadow), "painted twice"); }
            }
            True(saved().Length == 0 || saved().StartsWith(app.Best + " "), saved());
        }
    }

    private static void SameAtEveryRate()
    {
        (int, int, float) Play(float step) { BlocksApp app = Playing("0 2 1", 7); float t = 0f; int moved = app.Round!.X; app.Turn(SnakeWay.Right); while (Filled(app.Round) == 0) { app.Hold(t < 0.3f, t < 0.3f, false); app.Step(step); t += step; if (moved != app.Round.X && Filled(app.Round) == 0) moved = app.Round.X; } return (moved, Filled(app.Round), t); }
        (int a, int b, float c) = Play(1f / 30f); (int d, int e, float f) = Play(1f / 240f); Eq((a, b), (d, e), "the same"); True(Math.Abs(c - f) < 0.2f, $"{c} and {f}");
    }

#if NETFRAMEWORK
    private static long Allocated() => 0;
#else
    private static long Allocated() => GC.GetAllocatedBytesForCurrentThread();
#endif

    private static void CostsNothing()
    {
        BlocksApp app = Playing(); for (int i = 0; i < 40; i++) { Place(app.Round!); app.Round!.Clear(); } var picture = new BlocksPicture(c => (uint)c); picture.Draw(app.Round, app.Part, true); picture.Forget(); picture.Draw(app.Round, 0f, true); app.Hold(true, false, true); app.Turn(SnakeWay.Up); app.Step(0.001f);
        const int frames = 600; int painted = 0; double worst = 0; long before = Allocated(); var clock = System.Diagnostics.Stopwatch.StartNew(); double last = 0;
        for (int i = 0; i < frames; i++) { app.Hold(true, false, false); if (i % 9 == 0) app.Turn(i % 2 == 0 ? SnakeWay.Up : SnakeWay.Right); app.Step(0.001f); if (picture.Draw(app.Round, app.Part, true)) painted++; double now = clock.Elapsed.TotalMilliseconds; worst = Math.Max(worst, now - last); last = now; }
        long bytes = (Allocated() - before) / frames; True(app.Stage == GameStage.Playing, "it plays"); Console.WriteLine($"      Falling Blocks: {last / frames * 1000:F1} us and {bytes} bytes in a frame, {painted} of {frames} painted, the longest {worst:F2} ms"); True(last / frames < 0.2, "too slow"); True(bytes < 16, $"{bytes} bytes");
    }

    private static void Fits(float wide, float high)
    {
        var at = new BlocksLayout(wide, high); True(at.Cell >= 10f, $"cells of {at.Cell}"); True(at.FieldY >= 3f && at.SideWide >= 90f && at.RightX + at.SideWide <= wide, "the sides"); True(GameMenu.High(3) <= at.FieldHigh, "the menu");
    }
}
