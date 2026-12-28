using System;
using System.Numerics;

namespace FieldTerminal.Core;

// By JoelHauser.

/// <summary>A flake that has landed, before it sinks into the snow around it. In metres on the device.</summary>
public record struct Flake(Vector3 At, Vector3 Normal, int Point, float R, float Turn, float Age, float Lasts)
{
    public readonly bool IsThere => R > 0f;
    /// <summary>How much of it is left to see, in tenths, so that it is not drawn anew all the time: it settles, and then sinks in or melts.</summary>
    public readonly int Tenths => Age >= Lasts ? 0 : Math.Clamp((int)((Lasts - Age) / (0.35f * Lasts) * 10f) + 1, 0, 10);
    public readonly float Shown => R * Tenths / 10f;
}

/// <summary>A clump that has come loose and slides.</summary>
public record struct Clump(float X, float Y, float SpeedX, float SpeedY, float R, float Turn, float Drops)
{
    public readonly bool IsThere => R > 0f;
}

/// <summary>
/// Snow on the glass and the case. Flakes land where the sky can see the surface: most of them on the top face, fewer on an upright screen. They lie, settle, and what
/// they leave grows into patches and an uneven layer, whose height is kept for every point of the relief. On the warm glass it melts away slowly. Where it gets too heavy for the
/// slope, or at a jolt, a piece breaks off and slides down as clumps that take along what is in their way; at the lower frame of the screen it piles up. A glove pushes it
/// in front of itself, and none stays on the glass behind it.
/// The heights are gone through a few rows at a time, so that no frame has much to do.
/// </summary>
public sealed class SnowCover
{
    private const float Step = 1f / 30f, Cell = Relief.Cell, CellArea = Cell * Cell * 1e6f; // mm2
    /// <summary>In millimetres. So high a point has to be before it shows, more or less: every place is a little different, and so the patches get ragged edges.</summary>
    public const float Shows = 0.44f;
    private const int Turns = 6; // so many steps to go through all rows
    private const float Deepest = 0.0042f;

    private readonly Relief _relief;
    private readonly WetGlass? _water;
    private readonly Random _random;
    private readonly float[] _depth, _edge, _grip; // in millimetres
    private readonly bool[] _open; // snow can lie there
    private readonly int _columns, _front, _glass;
    private int _row, _breaks;
    private float _falling, _time, _pushed, _seen, _fresh, _melted, _caseMelts, _gloveX, _gloveY, _wiped, _calm;
    private bool _any, _hadAny;
    private Weather _weather;
    private Glove _glove;
    private float _clears;

    public SnowCover(Relief relief, WetGlass? water = null, int seed = 0)
    {
        (_relief, _water, _random) = (relief, water, seed == 0 ? new() : new(seed));
        (_columns, _front) = (relief.Columns, relief.Front);
        (_depth, _edge, _grip, _open) = (new float[relief.Count], new float[relief.Count], new float[relief.Count], new bool[relief.Count]);
        (At, Normals) = (new Vector3[relief.Count], new Vector3[relief.Count]);
        for (int i = 0; i < relief.Count; i++)
        {
            Ground kind = relief.Kind[i];
            _open[i] = kind != Ground.Nothing;
            if (kind == Ground.Glass) _glass++;
            _edge[i] = Shows * (0.45f + 0.45f * relief.Rough[i] + 0.75f * relief.Grain[i]) * relief.Used[i];
            // Smooth glass lets go sooner than the case.
            _grip[i] = (kind == Ground.Glass ? 1.9f : 2.7f) * (0.75f + 0.6f * relief.Rough[i]);
            (At[i], Normals[i]) = (relief.Low[i], relief.Normal[i]);
        }
    }

    /// <summary>The layer as a net over the relief, see Relief.Corners. SnowSkin makes the finer one that is drawn. Without snow it lies hidden under the surface.</summary>
    public Vector3[] At { get; }
    public Vector3[] Normals { get; }
    /// <summary>So many times the picture repeats in a metre.</summary>
    public const float Grains = 26f;
    /// <summary>The net looks different, and is complete, since this was last set to false.</summary>
    public bool Changed { get; set; }
    /// <summary>Some of the layer can be seen.</summary>
    public bool HasLayer { get; private set; }
    public Flake[] Flakes { get; } = new Flake[520];
    /// <summary>Those that look different since the last time this was cleared.</summary>
    public bool[] FlakeChanged { get; } = new bool[520];
    public Clump[] Clumps { get; } = new Clump[30];
    /// <summary>Clumps are on their way, or were until now.</summary>
    public bool Moved { get; set; }
    /// <summary>0 to 1: how much of the screen is hard to read.</summary>
    public float Cover { get; private set; }
    public bool IsClear { get; private set; } = true;
    /// <summary>0 to 1: how much water runs from the snow on the case.</summary>
    public float CaseMelts { get; private set; }

    /// <summary>In millimetres, at a point of the relief.</summary>
    public float Depth(int point) => _depth[point];
    /// <summary>A glove goes over it.</summary>
    internal bool IsWiped => _wiped > 0f || _clears > 0f;
    /// <summary>So deep it has to be there before it shows.</summary>
    internal float Edge(int point) => _edge[point];

    public void Update(in Weather weather, float seconds)
    {
        if (IsClear && (weather.Falls <= 0f || !weather.Snow)) return;
        IsClear = false;
        _time = Math.Min(_time + seconds, 3f * Step);
        for (; _time >= Step; _time -= Step) Tick(weather);
    }

    private void Tick(in Weather weather)
    {
        _weather = weather;
        if ((_wiped = MathF.Max(0f, _wiped - Step)) <= 0f) _pushed = 0f; // the glove is gone, and what it pushed with it
        if (_clears > 0f) Follow();
        _calm = MathF.Max(0f, _calm - Step);
        if (weather.Snow && weather.Falls > 0f)
        {
            // As many for every bit of the net. Many of them miss, see Land.
            _falling += weather.Falls * _relief.Count * CellArea * 0.0017f * Step;
            for (; _falling >= 1f; _falling--) Land(weather);
        }
        Settle();
        Slide();
        // While a glove goes over it every step counts.
        int rows = (_relief.Rows + Turns - 1) / (_wiped > 0f ? 3 : Turns);
        for (int k = 0; k < rows; k++)
        {
            Row(_row);
            if (++_row < _relief.Rows) continue;
            _row = 0;
            Ended();
            break;
        }
    }

    /// <summary>All rows are done.</summary>
    private void Ended()
    {
        float glass = Math.Max(1, _glass);
        Cover = Math.Clamp((_seen + _fresh) / glass / 0.80f, 0f, 1f);
        HasLayer = _any;
        // What the glass has melted becomes drops on it.
        if (_melted > 1.4f && _water != null)
        {
            for (int k = 0; k < 2 && _melted > 0.7f; k++)
            {
                int i = _random.Next(_front * _columns);
                for (int tries = 0; tries < 14 && (_relief.Kind[i] != Ground.Glass || _depth[i] < 0.05f || _depth[i] > _edge[i]); tries++) i = _random.Next(_front * _columns);
                if (_relief.Kind[i] == Ground.Glass && _depth[i] <= _edge[i]) Water(_relief.At[i].X, _relief.At[i].Y, 0.0006f + 0.0007f * _random.NextSingle());
                _melted -= 0.7f;
            }
            _melted = MathF.Min(_melted, 6f);
        }
        bool flakes = false;
        foreach (Flake f in Flakes) flakes |= f.IsThere;
        foreach (Clump c in Clumps) flakes |= c.IsThere;
        bool lies = _any || _hadAny;
        Changed |= lies;
        IsClear = !lies && !flakes && _seen <= 0f && _pushed <= 0f && _weather.Falls <= 0f && _fresh <= 0f && !_left;
        CaseMelts = IsClear ? 0f : Math.Clamp(_caseMelts / 60f, 0f, 1f);
        (_hadAny, _any, _left, _seen, _fresh, _caseMelts) = (_any, false, false, 0f, 0f, 0f);
    }

    private bool _left; // snow that is too thin to be seen

    /// <summary>One row of the net: the snow spreads a little, melts, may come loose, and gets its shape.</summary>
    private void Row(int row)
    {
        const float dt = Turns * Step;
        bool falls = _weather.Falls > 0f, top = row >= _front;
        float warm = (falls ? 0.0011f : 0.021f) * dt, cold = (falls ? 0.0002f : 0.011f) * dt, slope = _weather.Slope;
        int first = row * _columns, up = row + 1 < _relief.Rows ? _columns : 0, down = row > 0 ? -_columns : 0;
        // How steep it is for snow on this row: on the top face it only slides forward or back.
        float steep = top ? MathF.Min(1.6f, MathF.Abs(_weather.DownZ)) : slope;
        // A jolt breaks loose what would have held.
        float grips = steep > 1.12f ? 1f / (1f + 3.2f * (steep - 1.12f)) : 1f;
        float[] depth = _depth, edges = _edge;
        for (int column = 0; column < _columns; column++)
        {
            int i = first + column;
            float d = depth[i], was = d, left = column > 0 ? depth[i - 1] : 0f, right = column + 1 < _columns ? depth[i + 1] : 0f, under = depth[i + down], over = depth[i + up];
            float around = left + right + under + over;
            if (d <= 0f && around <= 0f) { if (_hadAny) Hide(i); continue; }
            if (!_open[i]) { Hide(i); continue; }
            bool glass = _relief.Kind[i] == Ground.Glass;
            // It evens out slowly, and never flat.
            d += (around * 0.25f - d) * (0.012f + 0.010f * _relief.Grain[i]);
            d -= (glass ? warm : cold) * (0.5f + _relief.Grain[i]) * (d < 0.12f ? 0.4f : 1f);
            if (d < 0.004f) d = 0f; else _left = true;
            depth[i] = d;
            if (was > d) { if (glass) _melted += (was - d) * CellArea * 0.05f; else if (!falls) _caseMelts += (was - d) * CellArea; }

            float h = d - edges[i];
            if (h > 0f)
            {
                _any = true;
                if (glass) _seen += h < 0.2f ? h * 5f : 1f;
                if (d * steep > _grip[i] * grips && _calm <= 0f) Break(i, steep);
            }
            Shape(i, h, left - edges[i], right - edges[i], under - edges[i], over - edges[i], top);
        }
    }

    private void Hide(int i)
    {
        At[i] = _relief.Low[i];
        Normals[i] = _relief.Normal[i];
    }

    /// <summary>Above the surface it is as high as the snow; below its edge it dives under, so the line where it ends is as fine as the picture.</summary>
    private void Shape(int i, float h, float left, float right, float under, float over, bool top)
    {
        Vector3 at = _relief.At[i], n = _relief.Normal[i];
        if (h >= 0f)
        {
            float high = h * 0.001f;
            At[i] = new Vector3(at.X + n.X * high, at.Y + n.Y * high, at.Z + n.Z * high);
        }
        else
        {
            Vector3 low = _relief.Low[i];
            float t = MathF.Min(1f, -h / _edge[i]);
            At[i] = new Vector3(at.X + (low.X - at.X) * t, at.Y + (low.Y - at.Y) * t, at.Z + (low.Z - at.Z) * t);
        }
        // Softer than it is, or every flake would look like a hill in low light.
        const float per = 0.0011f / (2f * Cell);
        float x = (Floor(left) - Floor(right)) * per, y = (Floor(under) - Floor(over)) * per;
        // Up along the front, and back over the top face.
        float nx = n.X + x, ny = top ? n.Y : n.Y + y, nz = top ? n.Z + y : n.Z, length = 1f / MathF.Sqrt(nx * nx + ny * ny + nz * nz);
        Normals[i] = new Vector3(nx * length, ny * length, nz * length);

        static float Floor(float h) => h < -0.12f ? -0.12f : h;
    }

    private void Land(in Weather weather)
    {
        int i = _random.Next(_relief.Count);
        // What looks up to the sky catches all of it, an upright screen a quarter, blown against it.
        if (!_open[i] || weather.Way != default && _random.NextSingle() > 0.27f - 0.95f * Vector3.Dot(_relief.Normal[i], weather.Way)) return;
        if (_relief.Kind[i] == Ground.Glass && _water is { IsHeld: true }) return; // just wiped
        Vector3 at = _relief.At[i] + new Vector3((_random.NextSingle() - 0.5f) * Cell, i < _front * _columns ? (_random.NextSingle() - 0.5f) * Cell : 0f, 0f);
        float r = (0.80f + 0.30f * MathF.Min(1f, weather.Falls)) * (0.0006f + 0.0012f * _random.NextSingle());
        // On the glass some do not hold and drift down to the frame.
        if (_relief.Kind[i] == Ground.Glass && weather.Slope > 0.25f && _random.NextSingle() < 0.08f * weather.Slope)
        {
            i = Downhill(i, weather);
            at = _relief.At[i];
        }
        Splat(i, 1.9f, 0.10f + 0.40f * r * 1000f);
        int free = -1;
        float oldest = -1f;
        for (int k = 0; k < Flakes.Length; k++)
        {
            if (!Flakes[k].IsThere) { free = k; break; }
            if (Flakes[k].Age / Flakes[k].Lasts > oldest) (free, oldest) = (k, Flakes[k].Age / Flakes[k].Lasts);
        }
        Flakes[free] = new Flake(at, _relief.Normal[i], i, r, _random.NextSingle(), 0f, 12f + 16f * _random.NextSingle());
        FlakeChanged[free] = true;
    }

    /// <summary>The last point of the glass on the way down.</summary>
    private int Downhill(int i, in Weather weather)
    {
        float slope = MathF.Max(0.01f, MathF.Sqrt(weather.DownX * weather.DownX + weather.DownY * weather.DownY)), x = _relief.At[i].X, y = _relief.At[i].Y;
        for (int k = 0; k < 120; k++)
        {
            x += weather.DownX / slope * Cell;
            y += weather.DownY / slope * Cell;
            int next = _relief.Nearest(x, y);
            if (next < 0 || _relief.Kind[next] != Ground.Glass) break;
            i = next;
        }
        return i;
    }

    /// <summary>Puts a small heap down.</summary>
    /// <param name="reach">In points of the net.</param>
    /// <param name="high">In millimetres, in its middle.</param>
    private void Splat(int point, float reach, float high)
    {
        int column = point % _columns, row = point / _columns, far = (int)MathF.Ceiling(reach);
        bool top = row >= _front;
        for (int r = Math.Max(0, row - far); r <= Math.Min(_relief.Rows - 1, row + far); r++)
        for (int c = Math.Max(0, column - far); c <= Math.Min(_columns - 1, column + far); c++)
        {
            int i = r * _columns + c;
            float away = ((r - row) * (r - row) + (c - column) * (c - column)) / (reach * reach);
            if (away >= 1f || !_open[i]) continue;
            // Nothing piles up without end: the higher it is, the less stays.
            float most = top ? 5.5f : 3.4f;
            _depth[i] += high * (1f - away) * (0.65f + 0.7f * _relief.Grain[i]) * MathF.Max(0f, 1f - _depth[i] / most);
        }
    }

    /// <summary>The flakes get older, and sink into the layer or melt.</summary>
    private void Settle()
    {
        // A jolt throws some of them off.
        float shaken = MathF.Max(0f, _weather.Slope - 1.15f) * 0.12f;
        for (int k = 0; k < Flakes.Length; k++)
        {
            ref Flake f = ref Flakes[k];
            if (!f.IsThere) continue;
            if (shaken > 0f && _random.NextSingle() < shaken)
            {
                if (f.Point < _front * _columns) Loose(f.At.X, f.At.Y, f.R, 0f, 0f);
                (f, FlakeChanged[k]) = (default, true);
                continue;
            }
            int tenths = f.Tenths;
            f.Age += Step;
            if (f.Tenths != tenths) FlakeChanged[k] = true;
            bool glass = _relief.Kind[f.Point] == Ground.Glass;
            if (glass && _row == 0) _fresh += f.R * f.R * 2.6f / (Cell * Cell);
            if (f.Age < f.Lasts) continue;
            // A lonely one on the glass melts. It leaves a drop.
            if (glass && _depth[f.Point] < _edge[f.Point])
            {
                if (_random.NextSingle() < 0.45f) Water(f.At.X, f.At.Y, f.R * 0.6f);
            }
            else Splat(f.Point, 1.6f, 0.10f);
            f = default;
            FlakeChanged[k] = true;
        }
    }

    private void Water(float x, float y, float r)
    {
        if (_water == null || _water.IsHeld) return;
        (x, y) = (x - _relief.Screen.X, y - _relief.Screen.Y);
        if (MathF.Abs(x) < _relief.Screen.Width / 2f - r && MathF.Abs(y) < _relief.Screen.Height / 2f - r) _water.Put(x, y, r);
    }

    /// <summary>A piece comes loose.</summary>
    private void Break(int point, float steep)
    {
        if (++_breaks % 2 == 0) return;
        int column = point % _columns, row = point / _columns;
        float reach = (steep > 1.2f ? 3f : 2f) + 2.4f * _random.NextSingle(), volume = 0f;
        for (int r = Math.Max(0, row - 5); r <= Math.Min(_relief.Rows - 1, row + 5); r++)
        for (int c = Math.Max(0, column - 5); c <= Math.Min(_columns - 1, column + 5); c++)
        {
            int i = r * _columns + c;
            float away = MathF.Sqrt((r - row) * (r - row) * 1.5f + (c - column) * (c - column) * 0.7f) / (reach * (0.75f + 0.5f * _relief.Grain[i]));
            if (away >= 1f) continue;
            float takes = _depth[i] * 0.92f;
            _depth[i] -= takes;
            volume += takes * CellArea;
        }
        // What slides holds together in a few lumps of different size.
        int lumps = volume > 45f ? 3 : volume > 18f ? 2 : 1;
        Vector3 at = _relief.At[point];
        for (int k = 0; k < lumps; k++)
        {
            float share = volume / lumps * (0.7f + 0.6f * _random.NextSingle());
            Loose(at.X + (_random.NextSingle() - 0.5f) * reach * Cell * (lumps > 1 ? 1.6f : 0.4f), at.Y + (_random.NextSingle() - 0.5f) * reach * Cell, Radius(share), 0f, 0f);
        }
        // The rest holds on for a moment longer. When it is shaken hard, much goes at once.
        _calm = steep > 1.2f ? 0.02f : 0.35f + 0.9f * _random.NextSingle();
    }

    /// <summary>A lump is about as high as half its radius. In metres, from cubic millimetres and back.</summary>
    private static float Radius(float volume) => Math.Clamp(MathF.Cbrt(volume * 0.95f) * 0.001f, 0.0014f, Deepest);
    private static float Volume(float radius) => radius * radius * radius * 1e9f / 0.95f;

    private void Loose(float x, float y, float r, float speedX, float speedY)
    {
        for (int k = 0; k < Clumps.Length; k++)
        {
            if (Clumps[k].IsThere) continue;
            Clumps[k] = new Clump(x, y, speedX, speedY, r, _random.NextSingle(), 0f);
            Moved = true;
            return;
        }
    }

    private void Slide()
    {
        for (int k = 0; k < Clumps.Length; k++)
        {
            ref Clump c = ref Clumps[k];
            if (!c.IsThere) continue;
            Moved = true;
            if (c.Drops > 0f) // it is over the edge, and falls
            {
                c.Drops += Step;
                c.SpeedX += _weather.DownX * 9.81f * Step;
                c.SpeedY += _weather.DownY * 9.81f * Step;
                (c.X, c.Y) = (c.X + c.SpeedX * Step, c.Y + c.SpeedY * Step);
                if (c.Drops > 0.2f) c = default;
                continue;
            }
            float slope = _weather.Slope;
            // It creeps first and gets faster, each one in its own way; when it is level again it stops.
            float pull = 0.42f + 0.30f * c.Turn, holds = (0.16f + 0.10f * MathF.Sin(c.Turn * 40f + (c.X + c.Y) * 260f)) * Step;
            c.SpeedX += _weather.DownX * pull * Step;
            c.SpeedY += _weather.DownY * pull * Step;
            float speed = MathF.Sqrt(c.SpeedX * c.SpeedX + c.SpeedY * c.SpeedY);
            float left = MathF.Min(0.30f, MathF.Max(0f, speed - holds)) / MathF.Max(1e-5f, speed);
            (c.SpeedX, c.SpeedY) = (c.SpeedX * left, c.SpeedY * left);
            int was = _relief.Nearest(c.X, c.Y);
            (c.X, c.Y) = (c.X + c.SpeedX * Step, c.Y + c.SpeedY * Step);
            int now = _relief.Nearest(c.X, c.Y);
            if (now < 0 || _relief.At[now].Y > c.Y + 2f * Cell || _relief.At[now].Y < c.Y - 2f * Cell || MathF.Abs(_relief.At[now].X - c.X) > 2f * Cell) { c.Drops = Step; continue; }
            bool rim = was >= 0 && _relief.Kind[was] == Ground.Glass && _relief.Kind[now] != Ground.Glass;
            // The frame stands out over the glass: much of it stays there, until the heap is as high as the frame.
            if (rim && slope < 1.25f && _depth[was] < 2.6f || speed * left < 0.004f && slope < 0.35f)
            {
                Heap(was >= 0 ? was : now, Volume(c.R));
                c = default;
                continue;
            }
            Gather(ref c, now);
        }
    }

    /// <summary>Snow comes to rest here, wider than high.</summary>
    private void Heap(int point, float volume)
    {
        for (int k = 0; k < 4; k++)
        {
            int column = Math.Clamp(point % _columns + _random.Next(9) - 4, 0, _columns - 1), i = point / _columns * _columns + column;
            Splat(_open[i] ? i : point, 2.4f, volume / 4f / (CellArea * 9f));
        }
    }

    /// <summary>It takes along what is in its way, and gets bigger. Thin traces stay.</summary>
    private void Gather(ref Clump c, int point)
    {
        int column = point % _columns, row = point / _columns, far = (int)(c.R / Cell) + 1;
        float reach = c.R / Cell * 0.95f, volume = 0f;
        for (int r = Math.Max(0, row - far); r <= Math.Min(_front - 1, row + far); r++)
        for (int k = Math.Max(0, column - far); k <= Math.Min(_columns - 1, column + far); k++)
        {
            int i = r * _columns + k;
            if ((r - row) * (r - row) + (k - column) * (k - column) > reach * reach) continue;
            float takes = (_depth[i] - _edge[i] * 0.8f * _relief.Grain[i]) * 0.6f;
            if (takes <= 0f) continue;
            _depth[i] -= takes;
            volume += takes * CellArea;
        }
        for (int k = 0; k < Flakes.Length; k++)
            if (Flakes[k].IsThere && Flakes[k].Point < _front * _columns && (Flakes[k].At.X - c.X) * (Flakes[k].At.X - c.X) + (Flakes[k].At.Y - c.Y) * (Flakes[k].At.Y - c.Y) < c.R * c.R) (Flakes[k], FlakeChanged[k]) = (default, true);
        // Wet snow leaves water on the glass.
        if (_relief.Kind[point] == Ground.Glass && _random.NextSingle() < 0.05f) Water(c.X + (_random.NextSingle() - 0.5f) * c.R, c.Y, 0.0004f + 0.0004f * _random.NextSingle());
        if (volume > 0f) c.R = Radius(Volume(c.R) + volume * 0.8f);
    }

    /// <summary>A glove lies here. It pushes the snow in front of itself. On the glass nothing stays behind it, see Follow.</summary>
    /// <param name="glove">In metres from the middle of the device.</param>
    public void Wipe(in Glove glove)
    {
        if (IsClear) return;
        // Which way it goes. The first time nobody knows, and all wipes go to the left.
        float middleX = (glove.HeelX + glove.TipX) / 2f, middleY = (glove.HeelY + glove.TipY) / 2f, wayX = middleX - _gloveX, wayY = middleY - _gloveY, way = MathF.Sqrt(wayX * wayX + wayY * wayY);
        if (_wiped <= 0f || way < 1e-5f || way > 0.05f) (wayX, wayY, way) = (-1f, 0f, 1f);
        (wayX, wayY, _gloveX, _gloveY, _wiped, _glove, _clears) = (wayX / way, wayY / way, middleX, middleY, 0.3f, glove, 0.45f);

        float volume = 0f, reach = glove.Reach;
        int left = Math.Max(0, (int)((MathF.Min(glove.HeelX, glove.TipX) - reach - _relief.Left) / Cell)), right = Math.Min(_columns - 1, (int)((MathF.Max(glove.HeelX, glove.TipX) + reach - _relief.Left) / Cell) + 1);
        int low = Math.Max(0, (int)((MathF.Min(glove.HeelY, glove.TipY) - reach - _relief.Bottom) / Cell)), high = Math.Min(_front - 1, (int)((MathF.Max(glove.HeelY, glove.TipY) + reach - _relief.Bottom) / Cell) + 1);
        for (int row = low; row <= high; row++)
        for (int column = left; column <= right; column++)
        {
            int i = row * _columns + column;
            float d = _depth[i];
            if (d <= 0f || !glove.Covers(_relief.Left + column * Cell, _relief.Bottom + row * Cell)) continue;
            _depth[i] = 0f;
            volume += d * CellArea;
        }
        for (int k = 0; k < Flakes.Length; k++) if (Flakes[k].IsThere && glove.Covers(Flakes[k].At.X, Flakes[k].At.Y)) (Flakes[k], FlakeChanged[k]) = (default, true);
        for (int k = 0; k < Clumps.Length; k++) if (Clumps[k].IsThere && glove.Covers(Clumps[k].X, Clumps[k].Y)) (Clumps[k], Moved) = (default, true);

        _pushed += volume * 0.8f;
        if (_pushed < 3f) return;
        // The side of the hand that goes ahead: straight out from the line between heel and fingertips.
        float wide = glove.TipX - glove.HeelX, tall = glove.TipY - glove.HeelY, length = MathF.Max(1e-5f, MathF.Sqrt(wide * wide + tall * tall));
        (float aheadX, float aheadY) = (-tall / length, wide / length);
        if (aheadX * wayX + aheadY * wayY < 0f) (aheadX, aheadY) = (-aheadX, -aheadY);
        // A ridge at the front edge of the hand. What is too much for it falls off.
        float share = MathF.Min(_pushed, 60f) * 0.5f;
        for (int k = 0; k < 9; k++)
        {
            float along = (k + _random.NextSingle()) / 9f, ahead = reach + Cell * (0.8f + 1.2f * _random.NextSingle());
            int i = _relief.Nearest(glove.HeelX + (glove.TipX - glove.HeelX) * along + aheadX * ahead, glove.HeelY + (glove.TipY - glove.HeelY) * along + aheadY * ahead);
            if (i >= 0 && _open[i] && _depth[i] < 2.6f) Splat(i, 1.8f, share / 9f / (CellArea * 2.6f));
        }
        _pushed = MathF.Max(0f, _pushed - 2f * share);
    }

    /// <summary>What lies on the glass behind the front edge of the glove goes within a few steps. When the hand has lifted, so does the ridge that it pushed.</summary>
    private void Follow()
    {
        _clears -= Step;
        bool lifted = _clears < 0.38f;
        if (lifted)
        {
            // It did not get far enough to have pushed all of it off.
            if (_glove.HeelX - (_glove.HeelY - _relief.Screen.Y) * (_glove.TipX - _glove.HeelX) / MathF.Max(0.01f, _glove.TipY - _glove.HeelY) > _relief.Screen.X + 0.04f * _relief.Screen.Width) { _clears = 0f; return; }
            _glove = _glove.Moved(-0.55f * Step, -0.30f * Step);
        }
        for (int i = 0; i < _front * _columns; i++)
            if (_depth[i] > 0f && _relief.Kind[i] == Ground.Glass && _glove.HasPassed(_relief.At[i].X, _relief.At[i].Y)) _depth[i] = _depth[i] < 0.12f ? 0f : _depth[i] * 0.62f;
        for (int k = 0; k < Flakes.Length; k++)
            if (Flakes[k].IsThere && _relief.Kind[Flakes[k].Point] == Ground.Glass && _glove.HasPassed(Flakes[k].At.X, Flakes[k].At.Y)) (Flakes[k], FlakeChanged[k]) = (default, true);
    }

    public void Clear()
    {
        if (IsClear && !HasLayer) return;
        _clears = 0f;
        Array.Clear(_depth, 0, _depth.Length);
        Array.Clear(Flakes, 0, Flakes.Length);
        Array.Clear(Clumps, 0, Clumps.Length);
        for (int i = 0; i < At.Length; i++) Hide(i);
        (_row, _falling, _pushed, _seen, _fresh, _melted, _caseMelts, _wiped, _any, _hadAny, _left) = (0, 0f, 0f, 0f, 0f, 0f, 0f, 0f, false, false, false);
        (Cover, CaseMelts, IsClear, HasLayer, Changed, Moved) = (0f, 0f, true, false, true, true);
        for (int i = 0; i < FlakeChanged.Length; i++) FlakeChanged[i] = true;
    }
}

/// <summary>Everything that the weather leaves on a device: water on the glass and the case, and snow over both.</summary>
public sealed class Weathering
{
    private readonly Area _screen;

    public Weathering(Relief relief, int drops, int seed = 0)
    {
        _screen = relief.Screen;
        (Relief, Glass, Case) = (relief, new WetGlass(drops, _screen.Width / 2f, _screen.Height / 2f, seed), new WetCase(Math.Max(1, relief.Spots.Count), seed));
        Snow = new SnowCover(relief, Glass, seed);
        Off = new Runoff(relief, Glass, Case, seed);
    }

    public Relief Relief { get; }
    public WetGlass Glass { get; }
    public WetCase Case { get; }
    public SnowCover Snow { get; }
    /// <summary>What drips off.</summary>
    public Runoff Off { get; }

    /// <summary>0 to 1: how much of the screen is hard to read.</summary>
    public float Cover => Math.Min(1f, Glass.Cover + Snow.Cover);
    public bool IsClear => Glass.IsDry && Case.IsDry && Snow.IsClear && Off.IsClear;

    public void Update(in Weather weather, float seconds)
    {
        Snow.Update(weather, seconds);
        Weather caught = weather with { Falls = weather.Falls * weather.Caught(-Vector3.UnitZ) };
        Glass.Update(caught, seconds);
        Case.Update(caught, seconds, Snow.CaseMelts);
        Off.Update(caught, seconds);
    }

    /// <param name="glove">In metres from the middle of the device.</param>
    public void Wipe(in Glove glove)
    {
        Glass.Wipe(glove.Moved(-_screen.X, -_screen.Y), Snow.Cover);
        Snow.Wipe(glove);
    }

    public void Clear()
    {
        Glass.Clear();
        Case.Clear();
        Off.Clear();
        Snow.Clear();
    }
}
