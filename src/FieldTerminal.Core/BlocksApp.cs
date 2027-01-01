using System;
using System.Collections.Generic;

namespace FieldTerminal.Core;

/// <summary>One round of Falling Blocks: the field, the piece that falls, and the next one. It knows no time, that is for <see cref="BlocksApp"/>.</summary>
public sealed class BlocksRound
{
    /// <summary>The same on every PDA and with every interface, or the best scores could not be compared.</summary>
    public const int Columns = 10, Rows = 18, Kinds = 7;

    public readonly record struct Cell(int X, int Y);

    /// <summary>Each kind in its four turns, inside a square of its own size.</summary>
    private static readonly int[] Size = [4, 2, 3, 3, 3, 3, 3];
    private static readonly Cell[][][] Shapes = MakeShapes();
    // Where a turn is tried when there is no room for it: beside, above, and further for the long one.
    private static readonly Cell[] Tries = [new(0, 0), new(-1, 0), new(1, 0), new(0, -1), new(-1, -1), new(1, -1), new(-2, 0), new(2, 0), new(0, -2)];

    private readonly Random _random;
    private readonly byte[] _cells = new byte[Columns * Rows]; // 0: empty, else the kind and one more
    private readonly int[] _bag = new int[Kinds];
    private readonly int[] _full = new int[4];
    private int _left; // in the bag

    public BlocksRound(Random random)
    {
        _random = random;
        Next = Draw();
        Bring();
    }

    public int Kind { get; private set; }
    public int Next { get; private set; }
    public int Turns { get; private set; }
    public int X { get; private set; }
    public int Y { get; private set; }
    public int Lines { get; private set; }
    public bool IsOver { get; private set; }
    /// <summary>So many full rows wait to be taken away. Until then there is no piece.</summary>
    public int Full { get; private set; }

    public int this[int x, int y] => _cells[y * Columns + x];
    /// <summary>The cells of the piece, from its own corner.</summary>
    public Cell[] Shape => Shapes[Kind][Turns];
    public static Cell[] ShapeOf(int kind) => Shapes[kind][0];

    public bool IsFull(int row)
    {
        for (int i = 0; i < Full; i++) if (_full[i] == row) return true;
        return false;
    }

    private static Cell[][][] MakeShapes()
    {
        Cell[][] first =
        [
            [new(0, 1), new(1, 1), new(2, 1), new(3, 1)], [new(0, 0), new(1, 0), new(0, 1), new(1, 1)], [new(1, 0), new(0, 1), new(1, 1), new(2, 1)],
            [new(1, 0), new(2, 0), new(0, 1), new(1, 1)], [new(0, 0), new(1, 0), new(1, 1), new(2, 1)], [new(0, 0), new(0, 1), new(1, 1), new(2, 1)], [new(2, 0), new(0, 1), new(1, 1), new(2, 1)],
        ];
        var all = new Cell[Kinds][][];
        for (int kind = 0; kind < Kinds; kind++)
        {
            all[kind] = [first[kind], new Cell[4], new Cell[4], new Cell[4]];
            for (int turn = 1; turn < 4; turn++) for (int i = 0; i < 4; i++) all[kind][turn][i] = new(Size[kind] - 1 - all[kind][turn - 1][i].Y, all[kind][turn - 1][i].X);
        }
        return all;
    }

    /// <summary>All seven come before one comes again, so nobody waits for the long one forever.</summary>
    private int Draw()
    {
        if (_left == 0) for (; _left < Kinds; _left++) _bag[_left] = _left;
        int which = _random.Next(_left), kind = _bag[which];
        _bag[which] = _bag[--_left];
        return kind;
    }

    private void Bring()
    {
        (Kind, Turns) = (Next, 0);
        Next = Draw();
        (X, Y) = ((Columns - Size[Kind]) / 2, Kind == 0 ? -1 : 0);
        if (Fits(0, X, Y)) return;
        Y--; // half of it above the edge: the last chance
        if (!Fits(0, X, Y)) IsOver = true;
    }

    private bool Fits(int turns, int x, int y)
    {
        foreach (Cell cell in Shapes[Kind][turns])
        {
            (int cx, int cy) = (x + cell.X, y + cell.Y);
            if (cx < 0 || cx >= Columns || cy >= Rows || cy >= 0 && _cells[cy * Columns + cx] != 0) return false;
        }
        return true;
    }

    /// <summary>There is a piece that can be moved.</summary>
    public bool HasPiece => !IsOver && Full == 0;
    public bool Lies => HasPiece && !Fits(Turns, X, Y + 1);

    public bool Move(int side)
    {
        if (!HasPiece || !Fits(Turns, X + side, Y)) return false;
        X += side;
        return true;
    }

    /// <summary>One row down. False: it lies on something.</summary>
    public bool Down()
    {
        if (!HasPiece || !Fits(Turns, X, Y + 1)) return false;
        Y++;
        return true;
    }

    public bool Turn()
    {
        if (!HasPiece) return false;
        int turns = (Turns + 1) % 4;
        foreach (Cell by in Tries)
        {
            if (Math.Abs(by.X) + Math.Abs(by.Y) > 1 && by.X * by.Y == 0 && Kind != 0 || !Fits(turns, X + by.X, Y + by.Y)) continue;
            (Turns, X, Y) = (turns, X + by.X, Y + by.Y);
            return true;
        }
        return false;
    }

    /// <summary>In which row it would come to lie.</summary>
    public int Lowest
    {
        get
        {
            int y = Y;
            while (Fits(Turns, X, y + 1)) y++;
            return y;
        }
    }

    /// <summary>The piece stays where it is, and the next one comes, unless there are full rows: they wait for <see cref="Clear"/>.</summary>
    public void Set()
    {
        if (!HasPiece) return;
        foreach (Cell cell in Shape)
        {
            if (Y + cell.Y < 0) { IsOver = true; continue; }
            _cells[(Y + cell.Y) * Columns + X + cell.X] = (byte)(Kind + 1);
        }
        for (int y = 0; y < Rows; y++) if (Array.IndexOf(_cells, (byte)0, y * Columns, Columns) < 0) _full[Full++] = y;
        if (Full > 0) IsOver = false; // it was saved
        else if (!IsOver) Bring();
    }

    public void Clear()
    {
        if (Full == 0) return;
        for (int i = 0; i < Full; i++)
        {
            Array.Copy(_cells, 0, _cells, Columns, _full[i] * Columns); // from the top, so those below keep their places
            Array.Clear(_cells, 0, Columns);
        }
        Lines += Full;
        Full = 0;
        Bring();
    }
}

public enum BlocksSpeed { Slow, Normal, Fast }

/// <summary>Falling Blocks as an app, see GameApp: how fast they fall, and what the keys do.</summary>
public sealed class BlocksApp(Func<string> get, Action<string> set, Random? random = null) : GameApp(get, set, random)
{
    /// <summary>A key that is held moves the piece at once, then after this time again and again.</summary>
    public const float Waits = 0.17f, Again = 0.045f;
    /// <summary>So long it lies before it stays. Each move begins this anew, but only so often.</summary>
    public const float Lies = 0.5f;
    public const float Clearing = 0.26f;
    private const int MostMoves = 15;
    private static readonly int[] Worth = [0, 100, 300, 500, 800];

    private float _fall, _lies, _clears, _held;
    private int _side, _moves, _deepest;
    private bool _down, _wasDown, _turns;

    public BlocksRound? Round { get; private set; }
    public BlocksSpeed Speed { get; private set; } = BlocksSpeed.Normal;
    /// <summary>Where the piece will lie is shown.</summary>
    public bool Shadow { get; private set; } = true;

    public int Level => (Speed switch { BlocksSpeed.Slow => 1, BlocksSpeed.Fast => 7, _ => 3 }) + (Round?.Lines ?? 0) / 10;
    /// <summary>Seconds for one row.</summary>
    public float Pace => Math.Max(0.05f, 0.75f * MathF.Pow(0.84f, Level - 1));
    /// <summary>How far the full rows are on their way out, 0 to 1.</summary>
    public float Part => Math.Clamp(_clears / Clearing, 0f, 1f);

    protected override string Name => "Falling Blocks";
    protected override string Aim => "Fill whole rows";
    protected override string First => $"Speed: {Speed}";
    protected override string Second => $"Shadow: {(Shadow ? "On" : "Off")}";
    protected override string Kept => $"{(int)Speed} {(Shadow ? 1 : 0)}";
    public override int Switches => (int)Speed * 2 + (Shadow ? 1 : 0);
    protected override void Keep(int first, int second) => (Speed, Shadow) = (first is >= 0 and <= 2 ? (BlocksSpeed)first : BlocksSpeed.Normal, second != 0);
    protected override void Change(int line) { if (line == 1) Speed = (BlocksSpeed)(((int)Speed + 1) % 3); else Shadow = !Shadow; }
    protected override void Drop() => Round = null;
    protected override bool IsWon => false;

    protected override void Begin()
    {
        Round = new BlocksRound(Chance);
        (_clears, _side, _down, _wasDown, _turns) = (0f, 0, false, true, false);
        Fresh();
    }

    private void Fresh() => (_fall, _lies, _moves, _deepest) = (0f, 0f, 0, Round!.Y);

    /// <summary>It happens at once, not with the next row.</summary>
    public override bool Turn(SnakeWay way)
    {
        if (Stage != GameStage.Playing) return false;
        if (way is SnakeWay.Left or SnakeWay.Right)
        {
            (_side, _held) = (way == SnakeWay.Left ? -1 : 1, 0f);
            return Moved(Round!.Move(_side));
        }
        // A turn that comes while rows go out is for the next piece.
        if (Round!.Full > 0) { _turns |= way == SnakeWay.Up; return way == SnakeWay.Up; }
        if (way == SnakeWay.Up) return Moved(Round.Turn());
        _wasDown = false;
        if (Round.Lies) _lies = Lies; // who presses it then means that
        else FallsOne();
        return true;
    }

    private bool Moved(bool did)
    {
        if (did && _moves < MostMoves) { _moves++; _lies = 0f; }
        return did;
    }

    private void FallsOne()
    {
        if (!Round!.Down()) return;
        _fall = 0f;
        Points++;
        Deeper();
    }

    private void Deeper()
    {
        if (Round!.Y <= _deepest) return;
        (_deepest, _lies, _moves) = (Round.Y, 0f, 0);
    }

    /// <summary>Which keys are down, in every frame.</summary>
    public override void Hold(bool left, bool right, bool down)
    {
        if (_side < 0 && !left || _side > 0 && !right) (_side, _held) = (left ? -1 : right ? 1 : 0, 0f);
        if (!down) _wasDown = false;
        _down = down;
    }

    /// <summary>All the way down, and there it stays.</summary>
    public override bool Throw()
    {
        if (Stage != GameStage.Playing || !Round!.HasPiece) return false;
        while (Round.Down()) Points += 2;
        (_lies, _moves) = (Lies, MostMoves);
        return true;
    }

    /// <summary>A click on the field, in cells from its upper left corner: beside the piece moves it, on it turns it, and well below it throws it down.</summary>
    public bool Tap(float x, float y)
    {
        if (Stage != GameStage.Playing || !Round!.HasPiece) return false;
        (int from, int to, int below) = (99, -1, -9);
        foreach (BlocksRound.Cell cell in Round.Shape) (from, to, below) = (Math.Min(from, Round.X + cell.X), Math.Max(to, Round.X + cell.X), Math.Max(below, Round.Y + cell.Y));
        return x < from ? Tapped(-1) : x >= to + 1 ? Tapped(1) : y > below + 3 ? Throw() : Turn(SnakeWay.Up);
    }

    /// <summary>The button is still down: one cell towards the pointer.</summary>
    public void Follow(float x)
    {
        if (Stage != GameStage.Playing || !Round!.HasPiece) return;
        (int from, int to) = (99, -1);
        foreach (BlocksRound.Cell cell in Round.Shape) (from, to) = (Math.Min(from, Round.X + cell.X), Math.Max(to, Round.X + cell.X));
        if (x < from) Tapped(-1);
        else if (x >= to + 1) Tapped(1);
    }

    private bool Tapped(int side)
    {
        _side = 0; // the mouse holds nothing
        return Moved(Round!.Move(side));
    }

    protected override GameCue Play(float seconds)
    {
        BlocksRound round = Round!;
        if (_side != 0) _held += seconds;
        if (round.Full > 0)
        {
            _clears += seconds;
            if (_clears < Clearing) return GameCue.None;
            _clears = 0f;
            round.Clear();
            Fresh();
            if (round.IsOver) return End();
            if (_turns) round.Turn();
            _turns = false;
            return GameCue.None;
        }
        for (; _side != 0 && _held >= Waits; _held -= Again) if (!Moved(round.Move(_side))) { _held = Math.Min(_held, Waits); break; }

        bool quick = _down && !_wasDown;
        float pace = quick ? Math.Min(Again, Pace) : Pace;
        _fall += seconds;
        while (_fall >= pace && round.Down())
        {
            _fall -= pace;
            if (quick) Points++;
            Deeper();
        }
        if (!round.Lies) return GameCue.None;
        _fall = 0f;
        _lies += seconds;
        if (_lies < Lies) return GameCue.None;

        int level = Level;
        round.Set();
        // The next one does not fall on, only because the key is still down.
        _wasDown = _down;
        if (round.IsOver) return End();
        if (round.Full == 0) { Fresh(); return GameCue.Set; }
        Points += Worth[round.Full] * level;
        return round.Full == 4 ? GameCue.Bonus : GameCue.Eat;
    }
}

/// <summary>
/// The picture of a round, made of small tiles in one texture: the field, and below it the next piece. The screen draws all of it as one, and only the tiles that are
/// different are painted.
/// </summary>
public sealed class BlocksPicture
{
    /// <summary>Of one tile, and of all.</summary>
    public const int Tile = 16, Wide = BlocksRound.Columns * Tile, High = (BlocksRound.Rows + 2) * Tile;
    private const int Even = 0, Odd = 1, First = 2, Ghost = First + BlocksRound.Kinds, Bright = Ghost + BlocksRound.Kinds, Clear = Bright + 1, All = Clear + 1, None = 255;
    // Quiet colours, as printed on paper.
    private static readonly int[] Inks = [0x58B7C9, 0xE6C14A, 0xA873C4, 0x74B65A, 0xD9574E, 0x5B80CF, 0xE28B45];

    private readonly uint[][] _tiles = new uint[All][];
    private readonly byte[] _drawn = new byte[BlocksRound.Columns * (BlocksRound.Rows + 2)], _now = new byte[BlocksRound.Columns * (BlocksRound.Rows + 2)];

    /// <summary>RGBA, the lowest row first.</summary>
    public uint[] Pixels { get; } = new uint[Wide * High];

    /// <param name="seen">From a colour as RRGGBB to what the screen needs for it.</param>
    public BlocksPicture(Func<int, uint> seen)
    {
        const int ground = 0x151A22, other = 0x191F28;
        _tiles[Even] = Make((_, _) => seen(ground));
        _tiles[Odd] = Make((_, _) => seen(other));
        _tiles[Clear] = new uint[Tile * Tile]; // around the next piece the page is seen
        _tiles[Bright] = Make((_, _) => seen(0xF2F4EE));
        for (int i = 0; i < BlocksRound.Kinds; i++)
        {
            int ink = Inks[i];
            uint gap = seen(0x10141A), light = seen(Mix(ink, 0xFFFFFF, 0.38f)), dark = seen(Mix(ink, 0x000000, 0.34f)), full = seen(ink), faint = seen(Mix(ground, ink, 0.55f)), inside = seen(Mix(ground, ink, 0.13f));
            _tiles[First + i] = Make((x, y) => x == Tile - 1 || y == Tile - 1 ? gap : y < 2 || x < 2 ? light : y >= Tile - 3 || x >= Tile - 3 ? dark : full);
            _tiles[Ghost + i] = Make((x, y) => x == Tile - 1 || y == Tile - 1 ? gap : x < 2 || y < 2 || x >= Tile - 3 || y >= Tile - 3 ? faint : inside);
        }
        Forget();
    }

    private static uint[] Make(Func<int, int, uint> at)
    {
        var tile = new uint[Tile * Tile];
        for (int y = 0; y < Tile; y++) for (int x = 0; x < Tile; x++) tile[(Tile - 1 - y) * Tile + x] = at(x, y);
        return tile;
    }

    private static int Mix(int a, int b, float t)
    {
        int One(int by) => (int)((a >> by & 255) + ((b >> by & 255) - (a >> by & 255)) * t + 0.5f);
        return One(16) << 16 | One(8) << 8 | One(0);
    }

    /// <summary>The next time all of it is painted.</summary>
    public void Forget() { for (int i = 0; i < _drawn.Length; i++) _drawn[i] = None; }

    /// <summary>How wide and high the next piece is, in tiles. It is in the upper left corner of the two rows below the field.</summary>
    public static (int Wide, int High) NextSize(int kind) => kind switch { 0 => (4, 1), 1 => (2, 2), _ => (3, 2) };

    /// <returns>True: something is different.</returns>
    public bool Draw(BlocksRound? round, float part, bool shadow)
    {
        const int columns = BlocksRound.Columns, rows = BlocksRound.Rows;
        float gone = part * (columns / 2f + 1f);
        for (int y = 0; y < rows + 2; y++)
        {
            bool full = round != null && y < rows && round.IsFull(y);
            for (int x = 0; x < columns; x++)
            {
                int there = round == null || y >= rows ? 0 : round[x, y];
                // A full row lights up and goes out from its middle.
                if (full) there = Math.Abs(x - (columns - 1) / 2f) < gone ? 0 : Bright - First + 1;
                _now[y * columns + x] = (byte)(there > 0 ? First + there - 1 : y < rows ? x % 2 : Clear);
            }
        }
        if (round != null)
        {
            if (round.HasPiece)
            {
                if (shadow) Lay(round.Shape, round.X, round.Lowest, Ghost + round.Kind);
                Lay(round.Shape, round.X, round.Y, First + round.Kind);
            }
            Lay(BlocksRound.ShapeOf(round.Next), 0, round.Next == 0 ? rows - 1 : rows, First + round.Next);
        }
        bool changed = false;
        for (int i = 0; i < _now.Length; i++)
        {
            if (_now[i] == _drawn[i]) continue;
            _drawn[i] = _now[i];
            changed = true;
            uint[] tile = _tiles[_now[i]];
            int to = (rows + 1 - i / columns) * Tile * Wide + i % columns * Tile;
            for (int line = 0; line < Tile; line++) Array.Copy(tile, line * Tile, Pixels, to + line * Wide, Tile);
        }
        return changed;
    }

    private void Lay(BlocksRound.Cell[] shape, int x, int y, int tile)
    {
        foreach (BlocksRound.Cell cell in shape) if (y + cell.Y >= 0) _now[(y + cell.Y) * BlocksRound.Columns + x + cell.X] = (byte)tile;
    }
}

/// <summary>Where everything is in a window of this size, in units of the page: the field as high as the window, the points on its left and the next piece on its right.</summary>
public readonly record struct BlocksLayout(float Wide, float High)
{
    public const float Edge = 5f, Gap = 14f;

    public float Cell => MathF.Floor(2f * (High - 2f * Edge) / BlocksRound.Rows) / 2f;
    public float FieldWide => Cell * BlocksRound.Columns;
    public float FieldHigh => Cell * BlocksRound.Rows;
    public float FieldX => (Wide - FieldWide) / 2f;
    public float FieldY => (High - FieldHigh) / 2f;
    /// <summary>Beside the field, on each side.</summary>
    public float SideWide => FieldX - 2f * Gap;
    public float RightX => FieldX + FieldWide + Gap;
}
