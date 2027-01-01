using System;
using System.Collections.Generic;
using System.Linq;

namespace FieldTerminal.Core;

public enum SnakeWay { Up, Right, Down, Left }

/// <summary>One round of Snake on its field. It only knows whole steps; the time between them is for <see cref="SnakeApp"/>.</summary>
public sealed class SnakeRound
{
    /// <summary>The same on every PDA and with every interface, or the best scores could not be compared.</summary>
    public const int Columns = 24, Rows = 12;
    private const int Begins = 4, BonusAfter = 5, BonusStays = 45;

    public readonly record struct Cell(int X, int Y);

    private readonly Random _random;
    private readonly bool _walls;
    private readonly List<Cell> _body = []; // the head first
    private readonly Queue<SnakeWay> _turns = new();
    private readonly bool[] _taken = new bool[Columns * Rows]; // the same as the body: asking every part of a long one takes long
    private SnakeWay _last = SnakeWay.Right; // after the turns that wait
    private int _grows, _bonusLeft;
    private bool _spared, _plain; // the last step ate nothing and is only a step

    public SnakeRound(bool walls, Random random)
    {
        (_walls, _random) = (walls, random);
        for (int i = 0; i < Begins; i++) _body.Add(new(Columns / 3 - i, Rows / 2));
        foreach (Cell cell in _body) _taken[At(cell)] = true;
        Tail = new(Columns / 3 - Begins, Rows / 2);
        Apple = Free();
    }

    public IReadOnlyList<Cell> Body => _body;
    /// <summary>Where the tail was before the last step.</summary>
    public Cell Tail { get; private set; }
    public SnakeWay Way { get; private set; } = SnakeWay.Right;
    /// <summary>Null: there is no room for one any more.</summary>
    public Cell? Apple { get; private set; }
    /// <summary>A golden one. It goes away again.</summary>
    public Cell? Bonus { get; private set; }
    /// <summary>How much of its time is left, 1 to 0.</summary>
    public float BonusLeft => Bonus == null ? 0f : _bonusLeft / (float)BonusStays;
    public int Apples { get; private set; }
    public bool IsOver { get; private set; }
    /// <summary>The whole field is full.</summary>
    public bool IsWon => _body.Count >= Columns * Rows;

    /// <summary>Two turns can wait: whoever turns round quickly presses two keys within one step.</summary>
    public bool Turn(SnakeWay way)
    {
        if (_turns.Count >= 2 || ((int)way + (int)_last) % 2 == 0) return false;
        // It has turned towards a wall and stands: back is still where its neck is.
        if (_turns.Count == 0 && Beside(_body[0], way) == _body[1]) return false;
        _turns.Enqueue(_last = way);
        return true;
    }

    /// <summary>
    /// The head was only just leaving its cell when the key came: it is still seen there, so it turns there and not one cell further on. Not after a bite, which cannot be
    /// taken back.
    /// </summary>
    /// <returns>False: that way is not free, and the turn has to wait for the next cell.</returns>
    public bool TurnBack(SnakeWay way)
    {
        if (IsOver || !_plain || _spared || _turns.Count > 0 || ((int)way + (int)_last) % 2 == 0) return false;
        if (Beside(_body[1], way) is not { } to || _taken[At(to)] || to == Apple || to == Bonus) return false;
        _taken[At(_body[0])] = false;
        _taken[At(to)] = true;
        _body[0] = to;
        Way = _last = way;
        return true;
    }

    /// <summary>A turn waits for the next cell.</summary>
    public bool Waits => _turns.Count > 0;

    /// <summary>What a tap on the field means: towards it, along the way that is not the snake's own.</summary>
    public SnakeWay Towards(float x, float y)
    {
        Cell head = _body[0];
        return _last is SnakeWay.Left or SnakeWay.Right ? y < head.Y + 0.5f ? SnakeWay.Up : SnakeWay.Down : x < head.X + 0.5f ? SnakeWay.Left : SnakeWay.Right;
    }

    private static int At(Cell cell) => cell.Y * Columns + cell.X;

    /// <summary>The next cell on that way. Null: behind the wall.</summary>
    private Cell? Beside(Cell from, SnakeWay way)
    {
        (int x, int y) = (from.X + (way == SnakeWay.Right ? 1 : way == SnakeWay.Left ? -1 : 0), from.Y + (way == SnakeWay.Down ? 1 : way == SnakeWay.Up ? -1 : 0));
        return _walls && (x < 0 || y < 0 || x >= Columns || y >= Rows) ? null : new Cell((x + Columns) % Columns, (y + Rows) % Rows);
    }

    // The end of the tail moves out of the way, unless the snake grows.
    private Cell? Next(SnakeWay way) => Beside(_body[0], way) is { } to && (!_taken[At(to)] || _grows == 0 && to == _body[^1]) ? to : null;

    public GameCue Step()
    {
        if (IsOver) return GameCue.None;
        if (_turns.Count > 0) Way = _turns.Dequeue();
        if (Next(Way) is not { } to)
        {
            // One step of mercy: at the wall it stops short, and who turns in that moment lives.
            if (!_spared) { (_spared, _plain) = (true, false); return GameCue.None; }
            IsOver = true;
            return GameCue.Crash;
        }
        _spared = false;
        Tail = _body[^1];
        if (_grows > 0) _grows--; // the tail stays where it is
        else { _taken[At(Tail)] = false; _body.RemoveAt(_body.Count - 1); }
        _body.Insert(0, to);
        _taken[At(to)] = true;
        GameCue cue = GameCue.None;
        _plain = to != Apple && to != Bonus;
        if (to == Apple)
        {
            Apples++;
            _grows++;
            cue = GameCue.Eat;
            Apple = null; // it is not in the way of the next one
            Apple = Free();
            if (Apples % BonusAfter == 0 && Bonus == null) { Bonus = Free(); _bonusLeft = BonusStays; }
        }
        else if (to == Bonus) { Bonus = null; _grows += 2; cue = GameCue.Bonus; }
        else if (Bonus != null && --_bonusLeft <= 0) Bonus = null;
        Apple ??= Free(); // the golden one had the last cell
        if (IsWon) IsOver = true;
        return cue;
    }

    /// <summary>It stopped at a wall or at itself, and the next step is the end.</summary>
    public bool IsStuck => _spared;

    private Cell? Free()
    {
        bool IsFree(int i) => !_taken[i] && !(Apple is { } apple && At(apple) == i) && !(Bonus is { } bonus && At(bonus) == i);
        int free = 0;
        for (int i = 0; i < _taken.Length; i++) if (IsFree(i)) free++;
        if (free == 0) return null;
        int which = _random.Next(free);
        for (int i = 0; ; i++) if (IsFree(i) && which-- == 0) return new Cell(i % Columns, i / Columns);
    }
}

public enum SnakeSpeed { Slow, Normal, Fast }

/// <summary>Snake as an app, see GameApp: how fast it is, its rounds, and what the keys do.</summary>
public sealed class SnakeApp(Func<string> get, Action<string> set, Random? random = null) : GameApp(get, set, random)
{
    /// <summary>Up to this part of the way to the next cell the head is still seen in the one it leaves.</summary>
    public const float Late = 0.35f;
    // With a turn waiting the snake hurries to the corner, and takes the time it has won there more slowly afterwards: over a few cells it is as quick as ever.
    private const float Hurry = 3f, Rest = 0.88f;

    private float _time, _won;

    public SnakeRound? Round { get; private set; }
    public SnakeSpeed Speed { get; private set; } = SnakeSpeed.Normal;
    public bool Walls { get; private set; } = true;
    /// <summary>How far the snake is on its way to the next cell, 0 to 1.</summary>
    public float Part => Round == null ? 1f : Round.IsStuck || Stage == GameStage.Over ? 1f : Math.Clamp(_time / Pace, 0f, 1f);

    /// <summary>Seconds for one cell. It gets quicker with every apple, up to a limit.</summary>
    public float Pace => (Speed switch { SnakeSpeed.Slow => 0.21f, SnakeSpeed.Fast => 0.105f, _ => 0.15f }) / (1f + 0.6f * Math.Min(1f, (Round?.Apples ?? 0) / 40f));
    private int Worth => (Speed switch { SnakeSpeed.Slow => 5, SnakeSpeed.Fast => 15, _ => 10 }) + (Walls ? 0 : Speed == SnakeSpeed.Slow ? -1 : Speed == SnakeSpeed.Fast ? -3 : -2);

    protected override string Name => "Snake";
    protected override string Aim => "Eat the apples";
    protected override string First => $"Speed: {Speed}";
    protected override string Second => $"Walls: {(Walls ? "On" : "Off")}";
    protected override string Kept => $"{(int)Speed} {(Walls ? 1 : 0)}";
    public override int Switches => (int)Speed * 2 + (Walls ? 1 : 0);
    protected override void Keep(int first, int second) => (Speed, Walls) = (first is >= 0 and <= 2 ? (SnakeSpeed)first : SnakeSpeed.Normal, second != 0);
    protected override void Change(int line) { if (line == 1) Speed = (SnakeSpeed)(((int)Speed + 1) % 3); else Walls = !Walls; }
    protected override void Begin() => (Round, _time, _won) = (new SnakeRound(Walls, Chance), 0f, 0f);
    protected override void Drop() => Round = null;
    protected override bool IsWon => Round is { IsWon: true };

    public override bool Turn(SnakeWay way) => Steers && (Stage == GameStage.Playing && _time < Pace * Late && Round!.TurnBack(way) || Round!.Turn(way));

    /// <summary>A tap on the field, in cells from its upper left corner.</summary>
    public bool Tap(float x, float y) => Steers && Turn(Round!.Towards(x, y));

    protected override GameCue Play(float seconds)
    {
        if (Round!.Waits && !Round.IsStuck)
        {
            float more = Math.Min(seconds * (Hurry - 1f), Math.Max(0f, Pace - _time - seconds));
            (_time, _won) = (_time + more, Math.Min(_won + more, Pace));
        }
        else if (_won > 0f)
        {
            float less = Math.Min(seconds * (1f - Rest), _won);
            (_time, _won) = (_time - less, _won - less);
        }
        _time += seconds;
        var heard = GameCue.None;
        while (_time >= Pace && Stage == GameStage.Playing)
        {
            _time -= Pace;
            float left = Round!.BonusLeft;
            GameCue cue = Round.Step();
            if (cue == GameCue.Eat) Points += Worth;
            else if (cue == GameCue.Bonus) Points += Worth * (2 + (int)(left * 4f));
            if (cue != GameCue.None) heard = cue;
            if (Round.IsOver) heard = End() is GameCue.Record ? GameCue.Record : heard;
        }
        return heard;
    }
}

public enum SnakeInk { Ground, Checks, Wall, Body, Belly, Eye, Pupil, Tongue, Apple, Leaf, Shine, Gold }

/// <summary>One part of the picture: a disc, a box with straight sides, or a row of spots. In cells, from the upper left corner of the field.</summary>
public readonly record struct SnakePart(bool Round, float X, float Y, float Wide, float High, SnakeInk Ink, int Spots = 0);

/// <summary>Lays out the picture of a round: only discs, boxes and rows of spots, so that the screen can draw it sharp in every size, and the snake glides from cell to cell.
/// A straight piece of the snake is one box, however long it is: hundreds of parts would cost the game time.</summary>
public static class SnakePicture
{
    private const float Thick = 0.78f, Spot = 0.34f;
    /// <summary>How wide a spot in a row is, as a part of its cell.</summary>
    public const float SpotWide = Thick * Spot;

    /// <summary>What does not move.</summary>
    public static void Field(List<SnakePart> to)
    {
        to.Add(new(false, 0f, 0f, SnakeRound.Columns, SnakeRound.Rows, SnakeInk.Ground));
        // Every other column a little lighter, and nothing more: a chessboard is 144 boxes and tires the eyes.
        for (int x = 0; x < SnakeRound.Columns; x += 2) to.Add(new(false, x, 0f, 1f, SnakeRound.Rows, SnakeInk.Checks));
    }

    /// <param name="part">How far it is on the way to where it is, 0 to 1.</param>
    /// <param name="time">For what moves by itself.</param>
    /// <param name="crashed">Its eyes are shut.</param>
    public static void Draw(SnakeRound round, float part, float time, bool crashed, List<SnakePart> to)
    {
        if (round.Apple is { } apple) Fruit(apple, SnakeInk.Apple, 1f + 0.05f * MathF.Sin(time * 4f), to);
        // The golden one blinks once it is about to go.
        if (round.Bonus is { } gold && (round.BonusLeft > 0.3f || time % 0.3f < 0.18f)) Fruit(gold, SnakeInk.Gold, 1.08f + 0.10f * MathF.Sin(time * 7f), to);

        IReadOnlyList<SnakeRound.Cell> body = round.Body;
        int n = body.Count;
        // The middle of the body, from the head to the tail. The head comes out of the neck, and the tail goes on to the cell that it follows.
        for (int i = n - 1; i >= 1;)
        {
            int run = 1;
            (float, float) way = Way(body[i], body[i - 1]);
            // Over the edge of the field, along the thin end and at the neck each piece is one of its own.
            if (n - i >= 4 && !Jumps(body[i], body[i - 1])) while (i - run > 1 && !Jumps(body[i - run], body[i - run - 1]) && Way(body[i - run], body[i - run - 1]) == way) run++;
            if (i - run == 0 && run > 1) run--;
            Link(body[i], body[i - 1], i - 1 == 0 ? part : run, 0f, Slim(i, n), to);
            i -= run;
        }
        // The end that is leaving. When the snake grew in this step the tail stays where it is.
        if (round.Tail != body[^1]) Link(round.Tail, body[^1], 1f, part, Slim(n, n), to);

        for (int i = n - 1; i >= 1;)
        {
            int run = 1;
            if (n - i >= 4)
            {
                bool across = i > 1 && body[i].Y == body[i - 1].Y;
                while (i - run >= 1 && !Jumps(body[i - run + 1], body[i - run]) && (across ? body[i - run].Y == body[i].Y : body[i - run].X == body[i].X)) run++;
            }
            SnakeRound.Cell a = body[i], b = body[i - run + 1];
            if (run == 1) Disc(a.X + 0.5f, a.Y + 0.5f, Slim(i, n) * Spot, SnakeInk.Belly, to);
            else to.Add(new(false, Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X) + 1, Math.Abs(a.Y - b.Y) + 1, SnakeInk.Belly, run));
            i -= run;
        }

        SnakeRound.Cell neck = n > 1 ? body[1] : body[0];
        (float dx, float dy) = Way(neck, body[0]);
        if (dx == 0f && dy == 0f) dx = 1f;
        float hx = neck.X + 0.5f + dx * part, hy = neck.Y + 0.5f + dy * part;
        (hx, hy) = (Around(hx, SnakeRound.Columns), Around(hy, SnakeRound.Rows));
        // The tongue comes out now and then.
        float lick = crashed ? 0f : MathF.Max(0f, MathF.Sin(time * 2.1f) - 0.8f) * 2f;
        if (lick > 0f) Disc(hx + dx * (0.42f + lick * 0.5f), hy + dy * (0.42f + lick * 0.5f), 0.16f, SnakeInk.Tongue, to);
        if (lick > 0f) Bar(hx + dx * 0.4f, hy + dy * 0.4f, dx, dy, lick * 0.5f, 0.09f, SnakeInk.Tongue, to);
        Disc(hx, hy, 0.98f, SnakeInk.Body, to);
        Disc(hx + dx * 0.16f, hy + dy * 0.16f, 0.80f, SnakeInk.Body, to);
        for (int side = -1; side <= 1; side += 2)
        {
            float ex = hx + dx * 0.10f - dy * 0.25f * side, ey = hy + dy * 0.10f + dx * 0.25f * side;
            if (crashed) { Bar(ex - dx * 0.10f, ey - dy * 0.10f, dx, dy, 0.20f, 0.07f, SnakeInk.Pupil, to); continue; }
            Disc(ex, ey, 0.30f, SnakeInk.Eye, to);
            Disc(ex + dx * 0.06f, ey + dy * 0.06f, 0.16f, SnakeInk.Pupil, to);
        }
    }

    /// <summary>It gets thinner over its last four cells.</summary>
    private static float Slim(int at, int of) => Thick * (0.52f + 0.48f * Math.Min(1f, (of - at) / 4f));

    private static float Around(float v, int all) => v < 0f ? v + all : v >= all ? v - all : v;

    private static bool Jumps(SnakeRound.Cell a, SnakeRound.Cell b) => Math.Abs(a.X - b.X) > 1 || Math.Abs(a.Y - b.Y) > 1;

    /// <summary>From one cell to the one beside it, also over the edge of the field.</summary>
    private static (float, float) Way(SnakeRound.Cell from, SnakeRound.Cell to)
    {
        static float One(int d, int all) => d > 1 ? d - all : d < -1 ? d + all : d;
        return (One(to.X - from.X, SnakeRound.Columns), One(to.Y - from.Y, SnakeRound.Rows));
    }

    /// <summary>A piece of the body between the middles of two cells, or only from one part of the way to another.</summary>
    private static void Link(SnakeRound.Cell from, SnakeRound.Cell on, float upTo, float since, float thick, List<SnakePart> to)
    {
        (float dx, float dy) = Way(from, on);
        void Lay(float x, float y)
        {
            Disc(x + dx * since, y + dy * since, thick, SnakeInk.Body, to);
            Bar(x + dx * since, y + dy * since, dx, dy, upTo - since, thick, SnakeInk.Body, to);
        }
        Lay(from.X + 0.5f, from.Y + 0.5f);
        // Over the edge: the other half comes in on the other side. What is beside the field is not seen.
        if (Jumps(from, on)) Lay(on.X + 0.5f - dx, on.Y + 0.5f - dy);
    }

    private static void Disc(float x, float y, float wide, SnakeInk ink, List<SnakePart> to) => to.Add(new(true, x - wide / 2f, y - wide / 2f, wide, wide, ink));

    private static void Bar(float x, float y, float dx, float dy, float length, float thick, SnakeInk ink, List<SnakePart> to)
    {
        if (length < 0.001f) return;
        float ex = x + dx * length, ey = y + dy * length, hx = dy != 0f ? thick / 2f : 0f, hy = dx != 0f ? thick / 2f : 0f;
        to.Add(new(false, Math.Min(x, ex) - hx, Math.Min(y, ey) - hy, Math.Abs(ex - x) + 2f * hx, Math.Abs(ey - y) + 2f * hy, ink));
    }

    private static void Fruit(SnakeRound.Cell at, SnakeInk ink, float size, List<SnakePart> to)
    {
        float x = at.X + 0.5f, y = at.Y + 0.55f;
        Disc(x - 0.13f * size, y, 0.58f * size, ink, to);
        Disc(x + 0.13f * size, y, 0.58f * size, ink, to);
        to.Add(new(false, x - 0.04f, y - 0.50f * size, 0.08f, 0.26f, SnakeInk.Leaf));
        Disc(x + 0.15f, y - 0.38f * size, 0.20f, SnakeInk.Leaf, to);
        Disc(x - 0.20f * size, y - 0.12f * size, 0.13f, SnakeInk.Shine, to);
    }
}

/// <summary>Where everything is in a window of this size, in units of the page. The field has the same cells in all of them.</summary>
public readonly record struct SnakeLayout(float Wide, float High)
{
    public const float Head = 26f, Edge = 6f;

    public float Cell => MathF.Floor(2f * Math.Min((Wide - 2f * Edge) / SnakeRound.Columns, (High - Head - Edge) / SnakeRound.Rows)) / 2f;
    public float FieldWide => Cell * SnakeRound.Columns;
    public float FieldHigh => Cell * SnakeRound.Rows;
    public float FieldX => (Wide - FieldWide) / 2f;
    public float FieldY => Head + (High - Head - Edge - FieldHigh) / 2f;
}
