using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace FieldTerminal.Core;

/// <summary>
/// How one screen breaks. Nothing of it is drawn beforehand: where it is hit, how the cracks run, where the ink goes and which rows die are all chance, and a seed
/// decides the chance. Every mark has a birth, the wear (0 to 1, times 250) at which it appears, so the same screen breaks further and further.
/// The highest row comes first. Takes a moment, so not on the game's thread.
/// </summary>
internal sealed class ScreenBreak
{
    /// <summary>The glass in mm.</summary>
    private const double Wide = 168.0, High = 110.8;
    private const int CracksWide = ScreenDamage.Wide, CracksHigh = ScreenDamage.High, GlassWide = ScreenDamage.GlassWide, GlassHigh = ScreenDamage.GlassHigh, PageWide = ScreenDamage.PageWide, PageHigh = ScreenDamage.PageHigh;

    public readonly byte[] Cracks = new byte[CracksWide * CracksHigh], CrackBorn = new byte[CracksWide * CracksHigh];
    /// <summary>How a piece of glass leans to the right and down, 128: not at all, 1 up is 1/500. And when it came loose, 255: never.</summary>
    public readonly byte[] LeanRight = new byte[GlassWide * GlassHigh], LeanDown = new byte[GlassWide * GlassHigh], Loose = new byte[GlassWide * GlassHigh];
    public readonly byte[] Scratches = new byte[GlassWide * GlassHigh], ScratchBorn = new byte[GlassWide * GlassHigh];
    /// <summary>What a dot of the page becomes, one of ScreenDamage.Colours, and when, 255: never.</summary>
    public readonly byte[] Page = new byte[PageWide * PageHigh], PageBorn = new byte[PageWide * PageHigh];

    private readonly Dice _dice;
    private readonly List<Line> _lines = [];

    private readonly record struct At(double X, double Y)
    {
        public At Go(double angle, double far) => new(X + far * Math.Cos(angle), Y + far * Math.Sin(angle));
        public double To(At other) => Math.Sqrt((X - other.X) * (X - other.X) + (Y - other.Y) * (Y - other.Y));
        public double AngleTo(At other) => Math.Atan2(other.Y - Y, other.X - X);
        public bool IsOn => X > 0 && X < Wide && Y > 0 && Y < High;
    }
    private readonly record struct Line(At From, At To, double Width, double Born, double Shine);
    private sealed record Hit(At Place, double Radius, double Born);

    /// <summary>The end of a crack that still grows.</summary>
    private sealed class Tip(At at, double angle, double length, double width, int name, int forks)
    {
        public At At = at;
        public double Angle = angle, Length = length, Width = width, Bend, Gone, Glint;
        public readonly int Name = name;
        public int Forks = forks;
        public readonly List<At> Path = [at];
    }

    // Which crack runs through which place, so that one ends where it meets another.
    private const double Step = 0.3, Cell = 0.3;
    private static readonly int Columns = (int)(Wide / Cell) + 2, Rows = (int)(High / Cell) + 2;
    private readonly int[] _taken = new int[Columns * Rows];
    private int _names;
    private readonly List<Hit> _hits = [];
    private static int Place(At p) => (int)(p.Y / Cell) * Columns + (int)(p.X / Cell);

    public ScreenBreak(uint seed)
    {
        _dice = new Dice(seed);
        List<(At Place, double Radius, double Born, double Full)> ink = Shatter();
        Draw(_lines, Cracks, CrackBorn, CracksWide, CracksHigh);
        Pieces();
        Scratch();
        Rot(ink);
        for (int i = 0; i < Cracks.Length; i++) if (Cracks[i] == 0) CrackBorn[i] = 0;
        for (int i = 0; i < Scratches.Length; i++) if (Scratches[i] == 0) ScratchBorn[i] = 0;
    }

    // ------------------------------------------------------------ what happens to it

    /// <summary>It is dropped again and again: at first it cracks from its rim, then it is hit, harder each time.</summary>
    private List<(At, double, double, double)> Shatter()
    {
        var ink = new List<(At, double, double, double)>();
        double late = _dice.Between(-0.04, 0.03);
        if (_dice.Chance(0.75)) Rim(0.28 + late, 0.42 + late, 1);
        else Blow(Free(10), _dice.Between(9, 16), 0.33 + late, 0.37 + late, 5 + _dice.Of(4), 0.2, false);

        At second = _dice.Chance(0.6) ? Corner(0.42 + late, 0.54 + late) : Rim(0.42 + late, 0.54 + late, 1 + _dice.Of(3));
        if (_dice.Chance(0.75)) ink.Add((second, _dice.Between(95, 175), _dice.Between(0.58, 0.68), _dice.Between(0.93, 0.99)));

        At first = Free(18);
        double born = 0.58 + late;
        Blow(first, _dice.Between(24, 42), born, born + 0.06, 9 + _dice.Of(8), 0.3, true);
        ink.Add((first, _dice.Between(100, 150), born + 0.10, 1.0));

        born = _dice.Between(0.79, 0.83);
        for (int more = 1 + _dice.Of(3); more > 0; more--, born += _dice.Between(0.035, 0.06))
        {
            At place = Free(8);
            Blow(place, _dice.Between(20, 42), born, born + 0.05, 8 + _dice.Of(7), 0.28, _dice.Chance(0.3));
            if (_dice.Chance(0.3)) ink.Add((place, _dice.Between(45, 80), born + 0.03, 1.05));
        }
        return ink;
    }

    /// <summary>A place away from the rim and from where it was hit already.</summary>
    private At Free(double rim)
    {
        At best = default;
        double most = -1;
        for (int i = 0; i < 6; i++)
        {
            var p = new At(_dice.Between(rim, Wide - rim), _dice.Between(rim, High - rim));
            double near = Math.Min(45, _hits.Count == 0 ? 45 : _hits.Min(h => h.Place.To(p)));
            if (near > most) (best, most) = (p, near);
        }
        return best;
    }

    private Tip New(At at, double angle, double length, double width, int forks) => new(at, angle, length, width, ++_names, forks);

    /// <summary>Cracks that come in from an edge, now and then all from one place.</summary>
    private At Rim(double from, double to, int count)
    {
        double along = _dice.Next() * 2 * (Wide + High), inward;
        At at;
        if (along < Wide) (at, inward) = (new(along, 0.1), Math.PI / 2);
        else if (along < 2 * Wide) (at, inward) = (new(along - Wide, High - 0.1), -Math.PI / 2);
        else if (along < 2 * Wide + High) (at, inward) = (new(0.1, along - 2 * Wide), 0);
        else (at, inward) = (new(Wide - 0.1, along - 2 * Wide - High), Math.PI);
        var tips = new List<Tip>();
        double turn = _dice.Normal() * 0.45;
        for (int i = 0; i < count; i++) tips.Add(New(at.Go(inward + Math.PI / 2, (i - count / 2) * 0.6), inward + Math.Max(-1.2, Math.Min(1.2, turn + (i - (count - 1) / 2.0) * _dice.Between(0.35, 0.7))), _dice.Between(45, 115) * (i == 0 ? 1 : 0.7), _dice.Between(0.18, 0.28), 1 + _dice.Of(3)));
        Grow(tips, from, to, 4);
        return at;
    }

    /// <summary>It fell on a corner.</summary>
    private At Corner(double from, double to)
    {
        bool right = _dice.Chance(0.5), low = _dice.Chance(0.6);
        var at = new At(right ? Wide - 0.1 : 0.1, low ? High - 0.1 : 0.1);
        double middle = at.AngleTo(new(Wide / 2, High / 2)) + _dice.Normal() * 0.08;
        var tips = new List<Tip>();
        int count = 2 + _dice.Of(4);
        for (int i = 0; i < count; i++)
        {
            double angle = middle + ((i + 0.5) / count - 0.5) * 1.35 + _dice.Normal() * 0.07;
            tips.Add(New(new(at.X, at.Y + (low ? -0.5 : 0.5) * i), angle, _dice.Between(35, 110), _dice.Between(0.2, 0.3), 1 + _dice.Of(2)));
        }
        Grow(tips, from, to, 4);
        return at;
    }

    /// <summary>Hit from the front: cracks run out from there, others go from one to the next, and in the middle the glass is crushed.</summary>
    /// <param name="runsOn">Later the same cracks go further.</param>
    private void Blow(At p, double radius, double from, double to, int rays, double width, bool runsOn)
    {
        _hits.Add(new(p, radius, from));
        double start = _dice.Between(0, 6.283);
        // A blow from the side sends its cracks further to one side.
        double pushed = _dice.Between(0, 6.283), push = _dice.Between(0, 0.45);
        var every = new List<Tip>();
        for (int i = 0; i < rays; i++)
        {
            double a = start + 2 * Math.PI * i / rays + _dice.Normal() * 1.5 / rays;
            double length = radius * Math.Max(0.35, Math.Min(1.8, Math.Exp(-0.25 + 0.45 * _dice.Normal()))) * (1 + push * Math.Cos(a - pushed));
            every.Add(New(p.Go(a, 0.9), a, length, width * _dice.Between(0.7, 1.2), _dice.Of(3)));
        }
        List<Tip> ended = Grow(every, from, to, 1.5);
        for (int i = (int)(radius * 0.9); i > 0; i--)
        {
            // Hairs out of the crushed middle.
            double a = _dice.Between(0, 6.283), r = _dice.Between(0.3, 1.6), far = r + _dice.Long(radius * 0.045);
            At middle = p.Go(a + _dice.Normal() * 0.03, (r + far) / 2);
            _lines.Add(new(p.Go(a, r), middle, _dice.Between(0.05, 0.13), from + 0.01, _dice.Between(0.4, 1)));
            _lines.Add(new(middle, p.Go(a + _dice.Normal() * 0.05, far), _dice.Between(0.04, 0.08), from + 0.02, _dice.Between(0.3, 0.7)));
        }
        Rings(p, every, radius, from + 0.4 * (to - from), to + 0.02, width);
        if (!runsOn || ended.Count == 0) return;
        foreach (Tip t in ended) (t.Length, t.Gone, t.Forks, t.Width) = (_dice.Between(30, 95), 0, 1 + _dice.Of(2), t.Width * 0.62);
        Grow(ended, to + 0.08, to + 0.17, 0);
    }

    // ------------------------------------------------------------ how glass breaks

    /// <summary>All of them grow at the same time, bend a little, fork, and end where they meet another one. Gives back those that just stopped.</summary>
    /// <param name="free">So far from its start a crack does not mind the others.</param>
    private List<Tip> Grow(List<Tip> start, double from, double to, double free)
    {
        double most = start.Max(t => t.Length);
        var tips = new List<Tip>(start);
        var ended = new List<Tip>();
        while (tips.Count > 0)
        {
            foreach (Tip t in tips.ToArray())
            {
                // Straight for a while, with a hint of a curve, then a small sharp turn.
                if (_dice.Chance(Step / 9)) { t.Angle += _dice.Normal() * 0.13; t.Bend = _dice.Normal() * 0.006; }
                t.Angle += t.Bend * Step;
                At next = t.At.Go(t.Angle, Step);
                t.Gone += Step;
                double share = Math.Min(1, t.Gone / t.Length), born = from + (to - from) * Math.Min(1, t.Gone / most);
                bool off = !next.IsOn;
                int other = off ? 0 : _taken[Place(next)];
                bool met = other != 0 && other != t.Name && t.Gone > free;
                // Which way a crack stands decides how much light it throws back, and that changes slowly along it.
                t.Glint = 0.93 * t.Glint + _dice.Normal() * 0.14;
                double shine = Math.Max(0.38, Math.Min(1, 0.74 + 0.20 * Math.Cos(2 * t.Angle + 0.9) + 0.55 * t.Glint));
                _lines.Add(new(t.At, next, t.Width * (1 - 0.66 * Math.Pow(share, 0.8)) * _dice.Between(0.8, 1.2), born, shine));
                if (t.Width > 0.1 && _dice.Chance(0.07 * (1 - share))) // a flat chip at its side
                    _lines.Add(new(t.At, t.At.Go(t.Angle + _dice.Side() * _dice.Between(0.25, 0.7), _dice.Between(0.35, 1.3)), _dice.Between(0.05, 0.16), Math.Min(1, born + 0.02), _dice.Between(0.35, 0.8)));
                if (!off && other == 0) _taken[Place(next)] = t.Name;
                t.At = next;
                t.Path.Add(next);
                if (off || met || share >= 1)
                {
                    tips.Remove(t);
                    if (!off && !met) ended.Add(t);
                }
                else if (t.Forks > 0 && share is > 0.15 and < 0.8 && _dice.Chance(t.Forks * Step / (0.65 * t.Length)))
                {
                    t.Forks--;
                    double lean = _dice.Between(0.22, 0.5) * _dice.Side();
                    // Clear of the one it leaves.
                    Tip branch = New(next.Go(t.Angle + lean, 1.5 * Step), t.Angle + lean, (t.Length - t.Gone) * _dice.Between(0.5, 1), t.Width * (1 - 0.72 * Math.Pow(share, 0.7)) * 0.85, Math.Max(0, t.Forks - 1));
                    _lines.Add(new(next, branch.At, branch.Width, born, shine));
                    t.Angle -= lean * 0.35;
                    if (branch.At.IsOn) tips.Add(branch);
                }
            }
        }
        return ended;
    }

    /// <summary>From one crack to the next one, straight or a little outwards: inwards it would look like a spider's web.</summary>
    private void Rings(At p, List<Tip> rays, double radius, double from, double to, double width)
    {
        static bool Along(Tip ray, At p, double r, out At found)
        {
            foreach (At q in ray.Path) if (p.To(q) >= r) { found = q; return true; }
            found = default;
            return false;
        }
        List<Tip> way = [.. rays.OrderBy(t => p.AngleTo(t.Path[Math.Min(6, t.Path.Count - 1)]))];
        foreach (double share in new[] { 0.07, 0.13, 0.22, 0.34, 0.5, 0.7 })
        for (int i = 0; i < way.Count; i++)
        {
            double r = radius * share;
            if (_dice.Next() > 0.86 - 0.95 * share) continue;
            Tip one = way[i], two = way[(i + 1) % way.Count];
            if (!Along(one, p, r * _dice.Between(0.68, 1.35), out At a) || !Along(two, p, r * _dice.Between(0.68, 1.35), out At b)) continue;
            double ra = p.To(a), rb = p.To(b), start = p.AngleTo(a), turn = p.AngleTo(b) - start;
            turn -= 2 * Math.PI * Math.Floor((turn + Math.PI) / (2 * Math.PI));
            double wide = Math.Abs(turn);
            if (wide is > 1.3 or < 1e-4) continue;
            int n = Math.Max(3, (int)(wide * r / Step)), own = ++_names;
            double sag = (_dice.Of(3) switch { 0 => -0.02, 1 => 0.02, _ => 0.05 }) * _dice.Between(0.3, 1), glint = _dice.Between(0.45, 1), kink = _dice.Between(0.3, 0.7), off = _dice.Normal() * 0.07;
            At before = a;
            for (int k = 1; k <= n; k++)
            {
                double f = (double)k / n, chord = ra * rb * Math.Sin(wide) / Math.Max(1e-6, ra * Math.Sin(wide * f) + rb * Math.Sin(wide * (1 - f)));
                At here = p.Go(start + turn * f, chord * (1 + sag * 4 * f * (1 - f) + off * Math.Min(f / kink, (1 - f) / (1 - kink))));
                if (!here.IsOn) break;
                int other = _taken[Place(here)];
                _lines.Add(new(before, here, width * 0.62 * _dice.Between(0.8, 1.2), from + (to - from) * share, glint * _dice.Between(0.8, 1.1)));
                if (other != 0 && other != own && other != one.Name && k > 2 && k < n - 1) break;
                if (other == 0) _taken[Place(here)] = own;
                before = here;
            }
        }
    }

    private static byte Born(double wear) => (byte)Math.Max(1, Math.Min(250, wear * 250));

    private static void Draw(List<Line> lines, byte[] mark, byte[] born, int wide, int high)
    {
        for (int i = 0; i < born.Length; i++) born[i] = 255;
        double scale = wide / Wide;
        foreach (Line l in lines)
        {
            double ax = l.From.X * scale - 0.5, ay = l.From.Y * scale - 0.5, bx = l.To.X * scale - 0.5, by = l.To.Y * scale - 0.5;
            // One that is thinner than a pixel is a faint one of a pixel's width.
            double half = Math.Max(l.Width, 0.045) * scale / 2, faint = Math.Min(1, 2 * half), reach = Math.Max(half, 0.5) + 0.5, light = Math.Max(0, Math.Min(255, (110 + l.Width * 500) * l.Shine)) * faint;
            double dx = bx - ax, dy = by - ay, long2 = Math.Max(1e-9, dx * dx + dy * dy);
            byte t = Born(l.Born);
            int x0 = Math.Max(0, (int)Math.Ceiling(Math.Min(ax, bx) - reach)), x1 = Math.Min(wide - 1, (int)Math.Floor(Math.Max(ax, bx) + reach)), y0 = Math.Max(0, (int)Math.Ceiling(Math.Min(ay, by) - reach)), y1 = Math.Min(high - 1, (int)Math.Floor(Math.Max(ay, by) + reach));
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                double f = Math.Max(0, Math.Min(1, ((x - ax) * dx + (y - ay) * dy) / long2)), ox = x - ax - f * dx, oy = y - ay - f * dy, here = light * Math.Min(1, reach - Math.Sqrt(ox * ox + oy * oy));
                if (here < 1) continue;
                int at = y * wide + x;
                if (here > mark[at]) mark[at] = (byte)here;
                if (t < born[at]) born[at] = t;
            }
        }
    }

    // ------------------------------------------------------------ the pieces between the cracks

    private void Pieces()
    {
        const int w = CracksWide, h = CracksHigh;
        var line = new bool[w * h];
        for (int i = 0; i < line.Length; i++) line[i] = Cracks[i] > 26;
        foreach (Hit hit in _hits) Crush(hit, line);
        // Every piece gets a number, then what lies under a crack goes to the piece beside it.
        var piece = new int[w * h];
        var queue = new int[w * h];
        int pieces = 0;
        for (int first = 0; first < piece.Length; first++)
        {
            if (line[first] || piece[first] != 0) continue;
            int read = 0, write = 0;
            piece[first] = ++pieces;
            queue[write++] = first;
            while (read < write)
            {
                int at = queue[read++], x = at % w;
                if (x > 0 && !line[at - 1] && piece[at - 1] == 0) { piece[at - 1] = pieces; queue[write++] = at - 1; }
                if (x < w - 1 && !line[at + 1] && piece[at + 1] == 0) { piece[at + 1] = pieces; queue[write++] = at + 1; }
                if (at >= w && !line[at - w] && piece[at - w] == 0) { piece[at - w] = pieces; queue[write++] = at - w; }
                if (at < w * (h - 1) && !line[at + w] && piece[at + w] == 0) { piece[at + w] = pieces; queue[write++] = at + w; }
            }
        }
        int begin = 0, end = 0;
        for (int at = 0; at < piece.Length; at++) if (piece[at] != 0) queue[end++] = at;
        while (begin < end)
        {
            int at = queue[begin++], x = at % w, own = piece[at];
            if (x > 0 && piece[at - 1] == 0) { piece[at - 1] = own; queue[end++] = at - 1; }
            if (x < w - 1 && piece[at + 1] == 0) { piece[at + 1] = own; queue[end++] = at + 1; }
            if (at >= w && piece[at - w] == 0) { piece[at - w] = own; queue[end++] = at - w; }
            if (at < w * (h - 1) && piece[at + w] == 0) { piece[at + w] = own; queue[end++] = at + w; }
        }
        // It is loose when nearly the last crack around it is there.
        var size = new int[pieces + 1];
        var (sumX, sumY) = (new double[pieces + 1], new double[pieces + 1]);
        var births = new int[pieces + 1][];
        for (int at = 0; at < piece.Length; at++)
        {
            int own = piece[at];
            size[own]++; sumX[own] += at % w; sumY[own] += at / w;
            if (line[at] && CrackBorn[at] < 255) (births[own] ??= new int[251])[CrackBorn[at]]++;
        }
        var (right, down, when) = (new byte[pieces + 1], new byte[pieces + 1], new byte[pieces + 1]);
        const double pixel = Wide / w * (High / h);
        for (int own = 0; own <= pieces; own++)
        {
            (right[own], down[own], when[own]) = (128, 128, 255);
            if (births[own] is not { } of) continue;
            int all = of.Sum(), t = 0;
            for (int seen = of[0]; seen < 0.93 * all && t < 250; ) seen += of[++t];
            when[own] = (byte)Math.Min(250, t + 2);
            var middle = new At(sumX[own] / size[own] * Wide / w, sumY[own] / size[own] * High / h);
            double away = _hits.Min(hit => hit.Place.To(middle)), steep = (0.016 + 0.125 * Math.Exp(-away / 13)) * Math.Max(0.12, Math.Min(1, 1.25 - size[own] * pixel / 2600));
            byte Lean() => (byte)Math.Max(1, Math.Min(255, Math.Round(128 + _dice.Normal() * steep * 500)));
            (right[own], down[own]) = (Lean(), Lean());
        }
        for (int y = 0, to = 0; y < GlassHigh; y++)
        for (int x = 0; x < GlassWide; x++, to++)
        {
            int own = piece[(int)((y + 0.5) * h / GlassHigh) * w + (int)((x + 0.5) * w / GlassWide)];
            (LeanRight[to], LeanDown[to], Loose[to]) = (right[own], down[own], when[own]);
        }
    }

    /// <summary>Where it was hit there are many small grains, the smallest in the middle.</summary>
    private void Crush(Hit hit, bool[] line)
    {
        const int w = CracksWide, h = CracksHigh;
        int count = 85 + _dice.Of(50);
        double size = Math.Min(1, 0.45 + hit.Radius / 60) * _dice.Between(1.8, 2.7), flat = _dice.Between(0.75, 1.3);
        var grains = new (At Place, bool Whole, double White, double Seam)[count];
        for (int i = 0; i < count; i++)
        {
            double a = _dice.Between(0, 6.283), r = size * 1.3 * Math.Pow(_dice.Next(), 0.8);
            At g = new(hit.Place.X + r * Math.Cos(a) * flat, hit.Place.Y + r * Math.Sin(a) / flat);
            grains[i] = (g, r < size * _dice.Between(0.62, 1.1), _dice.Between(0.08, 0.8), _dice.Next());
        }
        int x0 = Math.Max(0, (int)((hit.Place.X - 6) / Wide * w)), x1 = Math.Min(w, (int)((hit.Place.X + 6) / Wide * w)), y0 = Math.Max(0, (int)((hit.Place.Y - 6) / High * h)), y1 = Math.Min(h, (int)((hit.Place.Y + 6) / High * h));
        for (int y = y0; y < y1; y++)
        for (int x = x0; x < x1; x++)
        {
            var here = new At((x + 0.5) / w * Wide, (y + 0.5) / h * High);
            double away = here.To(hit.Place), near = 1e9, second = 1e9;
            if (away > 2 * size) continue;
            int own = 0, beside = 0;
            for (int i = 0; i < count; i++)
            {
                double d = here.To(grains[i].Place);
                if (d < near) (second, beside, near, own) = (near, own, d, i);
                else if (d < second) (second, beside) = (d, i);
            }
            if (!grains[own].Whole) continue;
            bool seam = second - near < 0.09;
            double light = seam ? 130 + 120 * grains[beside].Seam : grains[own].White * Math.Max(0.15, Math.Min(1, 1.2 - 0.8 * away / size)) * 255;
            int at = y * w + x;
            if (light > Cracks[at]) Cracks[at] = (byte)Math.Min(255, light);
            CrackBorn[at] = Math.Min(CrackBorn[at], Born(hit.Born + 0.012 * away));
            line[at] |= seam;
        }
    }

    private void Scratch()
    {
        var lines = new List<Line>();
        double way = _dice.Between(0, Math.PI); // most come from the same movement, into the pouch and out
        for (int i = 60 + _dice.Of(50); i > 0; i--)
        {
            var p = new At(_dice.Between(0, Wide), _dice.Between(0, High));
            double a = way + _dice.Normal() * 0.7, l = _dice.Long(6), t = _dice.Between(0.06, 0.8), bend = _dice.Normal() * 0.1;
            for (int k = 0; k < 3; k++) { At next = p.Go(a + bend * k, l / 3); lines.Add(new(p, next, _dice.Between(0.03, 0.1), t, 1)); p = next; }
        }
        Draw(lines, Scratches, ScratchBorn, GlassWide, GlassHigh);
    }

    // ------------------------------------------------------------ the page under the glass

    private void Rot(List<(At Place, double Radius, double Born, double Full)> spills)
    {
        const int w = PageWide, h = PageHigh;
        for (int i = 0; i < PageBorn.Length; i++) PageBorn[i] = 255;
        // The ink runs out of the broken places, in tongues.
        var ink = new bool[w * h];
        float[] far = Noise(75), mid = Noise(30), near = Noise(10);
        foreach ((At place, double radius, double born, double full) in spills)
        {
            double cx = place.X / Wide * w, cy = place.Y / High * h, flat = _dice.Between(0.75, 1.35), tongues = _dice.Between(0.14, 0.27);
            for (int y = 0, at = 0; y < h; y++)
            for (int x = 0; x < w; x++, at++)
            {
                double ox = (x - cx) * flat, oy = (y - cy) / flat, away = Math.Sqrt(ox * ox + oy * oy) / radius;
                if (away > 2.5) continue;
                away += (tongues * far[at] + 0.07 * mid[at] + 0.012 * near[at]) * Math.Min(1, away * 2);
                double t = born + (full - born) * Math.Max(0, away);
                if (t < 0.995 && t * 250 < PageBorn[at]) { Page[at] = ScreenDamage.Ink; PageBorn[at] = (byte)(t * 250); }
                if (away < 0.8) ink[at] = true;
            }
        }
        void Put(int x, int y, int kind, double t) // the mark that comes first stays
        {
            if (x < 0 || y < 0 || x >= w || y >= h || PageBorn[y * w + x] <= (int)(t * 250)) return;
            (Page[y * w + x], PageBorn[y * w + x]) = ((byte)kind, Born(t));
        }
        // A row that is broken lights up all along or goes out. It is cut where the ink is, or ends on its way.
        void Row(int at, int kind, double t, bool down, bool fromFar, double share)
        {
            int length = down ? h : w, across = down ? w : h, most = (int)(share * length);
            if (at < 0 || at >= across) return;
            for (int i = 0; i < most; i++)
            {
                int k = fromFar ? length - 1 - i : i, x = down ? at : k, y = down ? k : at;
                if (ink[y * w + x]) return;
                Put(x, y, kind, t);
            }
        }
        for (int i = 110 + _dice.Of(80); i > 0; i--)
        {
            int x = _dice.Of(w - 3), y = _dice.Of(h - 3), size = _dice.Of(3) == 0 ? 2 : 1, kind = _dice.Chance(0.8) ? 0 : 1 + _dice.Of(6);
            double t = _dice.Between(0.2, 0.85);
            if (!ink[y * w + x]) for (int k = 0; k < size * size; k++) Put(x + k % size, y + k / size, kind, t);
        }
        for (int i = 1 + _dice.Of(3); i > 0; i--)
        {
            // Close together in the middle, a few further out.
            double cx = _dice.Between(30, w - 30), cy = _dice.Between(30, h - 30), t = _dice.Between(0.38, 0.62);
            for (int n = 35 + _dice.Of(45); n > 0; n--)
            {
                double spread = _dice.Of(3) switch { 0 => 3, 1 => 5, _ => 11 };
                int x = (int)(cx + _dice.Normal() * spread), y = (int)(cy + _dice.Normal() * spread), size = _dice.Of(3) == 0 ? 2 : 1;
                double born = t + _dice.Between(0, 0.15);
                for (int k = 0; k < size * size; k++) Put(x + k % size, y + k / size, 0, born);
            }
        }
        for (int i = 7 + _dice.Of(7); i > 0; i--)
        {
            bool down = _dice.Chance(0.65), fromFar = _dice.Chance(0.5);
            int at = _dice.Of(down ? w : h), size, kind;
            double t = _dice.Between(0.38, 0.8), share = _dice.Chance(0.6) ? 1 : _dice.Between(0.35, 0.9);
            (size, kind) = _dice.Next() switch { < 0.35 => (1 + _dice.Of(2), 0), < 0.55 => (3, ScreenDamage.Dim), _ => (1, ScreenDamage.Dim + 1 + _dice.Of(5)) };
            for (int k = 0; k < size; k++) Row(at + k, kind, t, down, fromFar, share);
            // Often the one beside it goes too, in another colour.
            if (_dice.Chance(0.3)) Row(at + size + 1, ScreenDamage.Dim + 1 + _dice.Of(5), t + _dice.Between(0, 0.08), down, fromFar, share);
        }
        // Whole bundles of rows go, one after the other and from the middle out: most of them dark, some only dim, few in a colour.
        for (int i = 1 + _dice.Of(3); i > 0; i--)
        {
            bool down = _dice.Chance(0.5);
            int size = 30 + _dice.Of(55), at = _dice.Of((down ? w : h) - size);
            double from = _dice.Between(0.80, 0.90), to = Math.Min(0.99, from + _dice.Between(0.08, 0.13));
            for (int k = 0; k < size; k++)
            {
                double outer = Math.Abs(2 * (k + 0.5) / size - 1);
                if (_dice.Chance(0.12 + 0.62 * Math.Pow(outer, 4))) continue;
                int kind = _dice.Next() switch { < 0.665 => 0, < 0.965 => ScreenDamage.Dim, < 0.98 => ScreenDamage.Dim + 3, < 0.99 => ScreenDamage.Dim + 4, _ => ScreenDamage.Dim + 2 };
                double t = from + (to - from) * Math.Min(1, 0.75 * outer + 0.35 * _dice.Next());
                for (int n = 0; n < (down ? h : w); n++) Put(down ? at + k : n, down ? n : at + k, kind, t);
            }
        }
    }

    /// <summary>Soft hills around 0 with a spread of about 1, so many dots from one to the next.</summary>
    private float[] Noise(int cell)
    {
        int across = PageWide / cell + 5, up = PageHigh / cell + 5;
        var knots = new double[across * up];
        for (int i = 0; i < knots.Length; i++) knots[i] = _dice.Normal();
        var made = new float[PageWide * PageHigh];
        // Four knots each way, or the grid is to be seen.
        static void Weights(double f, double[] to) => (to[0], to[1], to[2], to[3]) = ((1 - f) * (1 - f) * (1 - f) / 6, (3 * f * f * f - 6 * f * f + 4) / 6, (-3 * f * f * f + 3 * f * f + 3 * f + 1) / 6, f * f * f / 6);
        double[] wx = new double[4], wy = new double[4];
        for (int y = 0, at = 0; y < PageHigh; y++)
        {
            int ky = y / cell;
            Weights((double)(y % cell) / cell, wy);
            for (int x = 0; x < PageWide; x++, at++)
            {
                int kx = x / cell;
                Weights((double)(x % cell) / cell, wx);
                double sum = 0;
                for (int j = 0; j < 4; j++) for (int i = 0; i < 4; i++) sum += knots[(ky + j) * across + kx + i] * wx[i] * wy[j];
                made[at] = (float)(sum * 2.1);
            }
        }
        return made;
    }
}
