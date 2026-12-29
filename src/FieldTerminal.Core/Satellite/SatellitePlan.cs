using System;
using System.Collections.Generic;

namespace FieldTerminal.Core.Satellite;

/// <summary>Decides what is drawn over the photographs, and where: no more than can be told apart at arm's length.</summary>
public sealed class SatellitePlan
{
    private struct Heap { public MapSpot Best; public int Count, Worth; public float East, North; public bool Wanted; }
    private readonly record struct Name(string Key, string Text, float Right, float Up, float Off, float Size, MarkInk Ink, float Alpha, int Rank);

    private readonly Dictionary<long, Heap> _heaps = [];
    private readonly List<Name> _names = [];
    private readonly List<(float X0, float Y0, float X1, float Y1)> _taken = [];
    private readonly List<(float Far, SatelliteKind Kind, string Name, float East, float North)> _far = [];
    private Sketch _to = new();
    private SatelliteView _view = new();
    private SatelliteChoice _choice = new();
    private SatelliteBuilding? _building;
    private int _floor;
    private float _halfW, _halfH, _size, _letters, _apart, _shrink = 1f;

    /// <summary>Kept free at the lower right for the buttons of the map, in units of the page.</summary>
    public float Corner = 53f, CornerHigh = 70f;
    public int MostNames = 30;
    /// <summary>Something is said at the upper left, such as the floor.</summary>
    public bool HasStatus;

    /// <param name="building">The one that is looked into, and which floor of it.</param>
    public void Draw(SatelliteScene scene, SatelliteView view, SatelliteChoice choice, SatelliteBuilding? building, int floor, Sketch to)
    {
        (_to, _view, _choice, _building, _floor) = (to, view, choice, floor > 0 ? building : null, floor);
        (_halfW, _halfH) = (view.Wide / 2f, view.High / 2f);
        // Signs grow a little with the map: small ones when a whole region is on the page.
        _apart = 13f * choice.MarkSize * Math.Clamp(0.62f + 0.24f * MathF.Log(1f + view.Scale * 1.2f), 0.7f, 1.1f);
        _shrink = choice.Shrinks ? NameShrink.Of(view.LevelNow, _shrink) : 1f;
        _size = choice.Shrinks ? 14.3f * choice.MarkSize * _shrink : _apart;
        _letters = (choice.Shrinks ? 10.5f * _shrink : 9.5f) * choice.NameSize;
        to.Clear();
        _names.Clear(); _taken.Clear(); _far.Clear();
        _taken.Add((-_halfW, -_halfH, -_halfW + 138f, 11f - _halfH)); // whose pictures these are
        if (HasStatus) _taken.Add((-_halfW, _halfH - 16f, -_halfW + 90f, _halfH));

        if (scene.Map is { } map && (choice[SatelliteKind.Mine] || choice[SatelliteKind.SniperZone])) Zones(map);
        if (_building is { } inside) Outline(inside);
        if (choice[MapExtra.Trail]) Trail(scene);
        Shots(scene);
        Spots(scene);
        // One after the other, so that people lie over things, and the player over everybody.
        foreach (MapMark mark in scene.Marks.Values) if (mark.Kind == SatelliteKind.Corpse) Mark(mark, scene);
        foreach (MapMark mark in scene.Marks.Values) if (mark.Kind is SatelliteKind.Extract or SatelliteKind.Transit or SatelliteKind.Airdrop or SatelliteKind.Btr) Mark(mark, scene);
        foreach (MapMark mark in scene.Marks.Values) if (mark.Kind is > SatelliteKind.Friend and < SatelliteKind.Corpse) Mark(mark, scene);
        foreach (MapMark mark in scene.Marks.Values) if (mark.Kind == SatelliteKind.Friend) Mark(mark, scene);
        if (choice[MapExtra.EdgeArrows]) Edges(scene);
        if (scene.Me is { } me && choice[SatelliteKind.Me])
        {
            (float x, float y) = view.At(me.East, me.North);
            float size = (choice.Shrinks ? 16.5f * _shrink : 15f) * choice.MarkSize;
            if (Sees(x, y, -2f)) { to.Sign(MarkShape.Arrow, x, y, size, MarkInk.Me, 1f, me.Facing - view.Turn); Take(x, y, size, size); }
        }
        if (choice[MapExtra.KillFeed])
            for (int i = 0; i < scene.Kills.Count; i++)
            {
                (string text, float left) = scene.Kills[scene.Kills.Count - 1 - i];
                float size = _letters * 0.9f, wide = Wide(text, size), y = _halfH - (HasStatus ? 24f : 10f) - i * size * 1.35f;
                Put(new Name("kill" + i, text, -_halfW + 8f + wide / 2f, y, 0f, size, MarkInk.Letters, Math.Clamp(left / 2f, 0f, 1f), 0), 0f, 0f, wide, size);
            }
        Names();
    }

    private bool Sees(float x, float y, float margin) => MathF.Abs(x) < _halfW - margin && MathF.Abs(y) < _halfH - margin;

    /// <summary>0: like the player. Otherwise it is above (1) or below (-1), on another floor of the building that is looked into.</summary>
    private int Level(float e, float n, float high)
    {
        if (_building == null || !_building.Has(e, n)) return 0;
        int its = _building.FloorAt(e, n, high);
        return its == 0 ? high > _building.Parts[0].High ? 1 : -1 : Math.Sign(its - _floor);
    }

    // ---- Ground --------------------------------------------------------------------------------------------------------------------

    private void Zones(SatelliteMapInfo map)
    {
        foreach (SatelliteZone zone in map.Zones)
        {
            if (zone.IsOff || !_choice[zone.Kind == ZoneKind.Sniper ? SatelliteKind.SniperZone : SatelliteKind.Mine]) continue;
            (float x, float y) = _view.At(zone.East, zone.North);
            float reach = zone.Reach * 1.5f * _view.Scale;
            if (MathF.Abs(x) - reach > _halfW || MathF.Abs(y) - reach > _halfH) continue;
            bool sniper = zone.Kind == ZoneKind.Sniper;
            float[] l = zone.Line;
            if (l.Length == 8) // most are plain rectangles, and those can be filled
            {
                (float ax, float ay) = _view.At(l[0], l[1]); (float bx, float by) = _view.At(l[2], l[3]); (float cx, float cy) = _view.At(l[4], l[5]); (float dx, float dy) = _view.At(l[6], l[7]);
                _to.Area(ax, ay, bx, by, cx, cy, dx, dy, MarkInk.Danger, sniper ? 0.07f : 0.16f);
            }
            Loop(l, sniper ? 0.8f : 1.2f, MarkInk.Danger, sniper ? 0.55f : 0.9f);
            float size = MathF.Min(_size * 0.95f, reach * 0.9f);
            if (size > 5f && Sees(x, y, size / 2f)) { _to.Sign(sniper ? MarkShape.Scope : MarkShape.Mine, x, y, size, MarkInk.Danger); Take(x, y, size, size); }
        }
    }

    private void Loop(float[] l, float wide, MarkInk ink, float alpha)
    {
        (float px, float py) = _view.At(l[^2], l[^1]);
        for (int i = 0; i + 1 < l.Length; i += 2)
        {
            (float x, float y) = _view.At(l[i], l[i + 1]);
            if (MathF.Max(px, x) > -_halfW && MathF.Min(px, x) < _halfW && MathF.Max(py, y) > -_halfH && MathF.Min(py, y) < _halfH) _to.Line(px, py, x, y, wide, ink, alpha);
            (px, py) = (x, y);
        }
    }

    private void Outline(SatelliteBuilding b)
    {
        foreach (float[] loop in b.Loops) Loop(loop, 1.1f, MarkInk.Me, 0.55f);
    }

    private void Trail(SatelliteScene scene)
    {
        IReadOnlyList<(float East, float North)> all = scene.Trail;
        if (all.Count == 0 || scene.Me is not { } me) return;
        (float px, float py) = _view.At(me.East, me.North);
        for (int i = all.Count - 1; i >= 0; i--)
        {
            (float x, float y) = _view.At(all[i].East, all[i].North);
            if (MathF.Abs(x - px) + MathF.Abs(y - py) < 2.5f) continue; // far out, many steps are one point
            if (Sees(x, y, -20f) || Sees(px, py, -20f)) _to.Line(px, py, x, y, 1.4f, MarkInk.Me, 0.65f * (0.25f + 0.75f * i / all.Count));
            (px, py) = (x, y);
        }
    }

    private void Shots(SatelliteScene scene)
    {
        foreach (SatelliteScene.Fading one in scene.Shots)
        {
            if (!_choice[one.Kind]) continue;
            (float x, float y) = _view.At(one.E0, one.N0);
            float left = one.Left / one.Whole;
            if (one.Kind == SatelliteKind.Grenade)
            {
                if (Sees(x, y, 0f)) _to.Sign(MarkShape.Burst, x, y, _size * 1.2f, MarkInk.Danger, left);
                continue;
            }
            (float tx, float ty) = _view.At(one.E1, one.N1);
            if (Sees(x, y, -40f) || Sees(tx, ty, -40f)) _to.Line(x, y, tx, ty, 0.9f, MarkInk.Needs, 0.8f * left);
        }
    }

    // ---- Things --------------------------------------------------------------------------------------------------------------------

    private void Spots(SatelliteScene scene)
    {
        _heaps.Clear();
        // Things closer together than a sign become one. The squares lie on the ground and only change with the zoom, so nothing jumps while the map moves.
        float metres = MathF.Pow(2f, MathF.Ceiling(MathF.Log(_apart * (_view.Scale < 0.85f ? 1.9f : 1.25f) / _view.Scale) / 0.6931472f * 2f) / 2f);
        bool far = _view.Scale < 0.85f;
        foreach (MapSpot spot in scene.Spots)
        {
            (float x, float y) = _view.At(spot.East, spot.North);
            if (spot.Kind is SatelliteKind.QuestPlace or SatelliteKind.FriendQuest or SatelliteKind.QuestItem)
            {
                if (!Sees(x, y, _size * 0.3f)) { if (!spot.IsFriends) Far(scene, SatelliteKind.QuestPlace, spot.Name, spot.East, spot.North); continue; }
                int level = Level(spot.East, spot.North, spot.High);
                bool item = spot.Kind == SatelliteKind.QuestItem;
                Sign(item ? MarkShape.QuestItem : MarkShape.Quest, x, y, _size * (spot.IsFriends ? 0.9f : 1.1f), spot.IsFriends ? MarkInk.Friend : MarkInk.Quest, level);
                if (_choice[item ? MapExtra.LootNames : MapExtra.PlaceNames] || item) Say("q" + spot.East + spot.Name, Cut(spot.Name), x, y, _size, spot.IsFriends ? MarkInk.Friend : MarkInk.Quest, level == 0 ? 1f : 0.8f, spot.IsFriends ? 5 : 2);
                continue;
            }
            // From far away doors and switches are only specks between everything else.
            if (far && spot.Kind is SatelliteKind.Door or SatelliteKind.Switch && !spot.IsWanted || !Sees(x, y, -_size)) continue;
            int group = spot.Kind is SatelliteKind.Loot or SatelliteKind.Container ? 0 : (int)spot.Kind;
            long key = ((long)(int)MathF.Floor(spot.East / metres) << 32) ^ ((long)((int)MathF.Floor(spot.North / metres) & 0xFFFFFF) << 6) ^ (uint)group;
            if (!_heaps.TryGetValue(key, out Heap heap)) heap = new Heap { Best = spot, East = spot.East, North = spot.North };
            else if (spot.IsWanted && !heap.Best.IsWanted || spot.IsWanted == heap.Best.IsWanted && spot.Worth > heap.Best.Worth) (heap.Best, heap.East, heap.North) = (spot, spot.East, spot.North);
            heap.Count++;
            heap.Worth += spot.Worth;
            heap.Wanted |= spot.IsWanted;
            _heaps[key] = heap;
        }
        foreach (KeyValuePair<long, Heap> one in _heaps)
        {
            Heap heap = one.Value;
            MapSpot spot = heap.Best;
            (float x, float y) = _view.At(heap.East, heap.North);
            int level = Level(spot.East, spot.North, spot.High);
            (MarkShape shape, MarkInk ink, float size) = spot.Kind switch
            {
                SatelliteKind.Container => (MarkShape.Crate, Rich(heap), _size * 0.72f),
                SatelliteKind.Door => (MarkShape.Lock, heap.Wanted ? MarkInk.Exit : MarkInk.Shut, _size * 0.8f),
                SatelliteKind.Switch => (MarkShape.Lever, MarkInk.Needs, _size * 0.85f),
                _ => (MarkShape.Gem, Rich(heap), _size * 0.68f),
            };
            if (far) size *= 0.85f;
            if (heap.Count > 1) size *= 1.15f;
            Sign(shape, x, y, size, ink, level);
            if (!_choice[MapExtra.LootNames] || far) continue;
            string text = heap.Worth > 0 ? $"{spot.Name} {Short(heap.Worth)}" : spot.Name;
            if (heap.Count > 1 && spot.Kind is SatelliteKind.Loot or SatelliteKind.Container) text += $" +{heap.Count - 1}";
            Say("s" + one.Key, text, x, y, size, ink, level == 0 ? 0.95f : 0.7f, spot.IsWanted ? 6 : heap.Worth >= 200000 ? 7 : 9, 0.85f);
        }
    }

    private static MarkInk Rich(in Heap heap) => heap.Wanted ? MarkInk.Quest : heap.Worth >= 100000 ? MarkInk.Rich : MarkInk.Loot;
    public static string Short(int worth) => worth >= 1000000 ? $"{worth / 100000 / 10}.{worth / 100000 % 10}M" : worth >= 1000 ? $"{(worth + 500) / 1000}k" : worth.ToString();

    private void Sign(MarkShape shape, float x, float y, float size, MarkInk ink, int level, float alpha = 1f, float turn = 0f)
    {
        _to.Sign(shape, x, y, size, ink, level == 0 ? alpha : alpha * 0.7f, turn);
        if (level != 0) _to.Sign(level > 0 ? MarkShape.Up : MarkShape.Down, x + size * 0.55f, y + (level > 0 ? 1 : -1) * size * 0.35f, size * 0.42f, MarkInk.Letters, 0.9f);
        Take(x, y, size, size);
    }

    // ---- People and places ----------------------------------------------------------------------------------------------------------

    private void Mark(MapMark m, SatelliteScene scene)
    {
        if (!_choice[m.Kind] || m.State == ExitState.Hidden) return;
        (float x, float y) = _view.At(m.East, m.North);
        if (!Sees(x, y, _size * 0.3f))
        {
            if (m.Kind is SatelliteKind.Friend or SatelliteKind.Airdrop || m.Kind is SatelliteKind.Extract or SatelliteKind.Transit && m.State != ExitState.Closed) Far(scene, m.Kind, m.Name, m.East, m.North);
            return;
        }
        int level = Level(m.East, m.North, m.High);
        (MarkShape shape, MarkInk ink, float size, int rank) = m.Kind switch
        {
            SatelliteKind.Friend => (MarkShape.Person, MarkInk.Friend, 1.05f, 1),
            SatelliteKind.Pmc => (MarkShape.Hostile, MarkInk.Enemy, 1f, 3),
            SatelliteKind.Boss => (MarkShape.Boss, MarkInk.Boss, 1.2f, 3),
            SatelliteKind.Goon => (MarkShape.Hostile, MarkInk.Boss, 1.05f, 3),
            SatelliteKind.Guard or SatelliteKind.Cultist or SatelliteKind.Raider or SatelliteKind.Rogue => (MarkShape.Hostile, MarkInk.Boss, 0.85f, 6),
            SatelliteKind.Sniper => (MarkShape.Scope, MarkInk.Bot, 0.9f, 6),
            SatelliteKind.Corpse => (MarkShape.Cross, MarkInk.Shut, 0.65f, 8),
            SatelliteKind.Extract => m.State switch { ExitState.Open => (MarkShape.Exit, MarkInk.Exit, 1.05f, 2), ExitState.Needs => (MarkShape.Exit, MarkInk.Needs, 1.05f, 2), _ => (MarkShape.ExitShut, MarkInk.Shut, 0.75f, 7) },
            SatelliteKind.Transit => (MarkShape.Transit, m.State == ExitState.Closed ? MarkInk.Shut : MarkInk.Transit, 1f, 4),
            SatelliteKind.Airdrop => (MarkShape.Drop, MarkInk.Rich, 1.15f, 2),
            SatelliteKind.Btr => (MarkShape.Car, MarkInk.Letters, 1.1f, 5),
            _ => (MarkShape.Hostile, MarkInk.Bot, 0.8f, 7),
        };
        size *= _size;
        bool person = m.Kind < SatelliteKind.Corpse, bar = _choice[MapExtra.Health] && person && m.Health >= 0f && _view.Scale > 0.7f;
        Sign(shape, x, y, size, ink, level, m.IsUnconscious ? 0.6f : 1f, person && shape != MarkShape.Boss && shape != MarkShape.Scope ? m.Facing - _view.Turn : 0f);
        if (bar)
        {
            float half = size * 0.6f, under = y - size * 0.78f;
            _to.Line(x - half - 0.5f, under, x + half + 0.5f, under, 2.6f, MarkInk.Shade, 0.85f);
            _to.Line(x - half, under, x - half + 2f * half * m.Health, under, 1.6f, m.Health > 0.35f ? MarkInk.Exit : MarkInk.Danger, 1f);
        }
        // From far away only the names that show the way.
        if (person ? !_choice[MapExtra.PlayerNames] || m.Kind != SatelliteKind.Friend && _view.Scale < 0.8f : !_choice[MapExtra.PlaceNames] || m.Kind == SatelliteKind.Corpse && _view.Scale < 1.6f) return;
        string text = Cut(m.Name);
        if (m.State == ExitState.Closed && m.Kind == SatelliteKind.Extract && _view.Scale < 0.8f) return;
        if (_choice[MapExtra.Distances] && scene.Me is { } me) text += $" {Metres(me, m.East, m.North)}";
        Say("m" + m.Id, text, x, y, bar ? size * 1.45f : size, ink, level == 0 ? 1f : 0.8f, rank, person ? 0.92f : 1f);
    }

    private static string Metres(Standing me, float e, float n)
    {
        float far = MathF.Sqrt((me.East - e) * (me.East - e) + (me.North - n) * (me.North - n));
        // In steps: a number that never stands still cannot be read.
        return far < 100f ? $"{(int)(far / 5f + 0.5f) * 5} m" : $"{(int)(far / 10f + 0.5f) * 10} m";
    }

    // ---- What lies beyond the edge ---------------------------------------------------------------------------------------------------

    private void Far(SatelliteScene scene, SatelliteKind kind, string name, float e, float n)
    {
        if (!_choice[MapExtra.EdgeArrows]) return;
        (float fromE, float fromN) = scene.Me is { } me && !_view.IsMoved ? (me.East, me.North) : (_view.East, _view.North);
        _far.Add((MathF.Sqrt((e - fromE) * (e - fromE) + (n - fromN) * (n - fromN)), kind, name, e, n));
    }

    private void Edges(SatelliteScene scene)
    {
        _far.Sort((a, b) => a.Far.CompareTo(b.Far));
        int exits = 0, quests = 0, transits = 0;
        float inset = 8f, size = _size * 0.95f;
        foreach ((float far, SatelliteKind kind, string name, float e, float n) in _far)
        {
            // The nearest ones do. Everybody of the team and every airdrop has one.
            if (kind == SatelliteKind.Extract && ++exits > 3 || kind == SatelliteKind.QuestPlace && ++quests > 3 || kind == SatelliteKind.Transit && ++transits > 1) continue;
            (float x, float y) = _view.At(e, n);
            float w = _halfW - inset, h = _halfH - inset, part = MathF.Min(w / MathF.Max(MathF.Abs(x), 0.01f), h / MathF.Max(MathF.Abs(y), 0.01f)), turn = MathF.Atan2(x, y) * 180f / MathF.PI;
            (x, y) = (x * part, y * part);
            if (x > _halfW - Corner && y < CornerHigh - _halfH) (x, y) = _halfW - x - Corner > y + _halfH - CornerHigh ? (MathF.Min(x, _halfW - Corner - 4f), y) : (x, CornerHigh + 4f - _halfH);
            if (IsTaken(x - size * 0.6f, y - size * 0.6f, x + size * 0.6f, y + size * 0.6f)) continue;
            MarkInk ink = kind switch { SatelliteKind.Friend => MarkInk.Friend, SatelliteKind.Extract => MarkInk.Exit, SatelliteKind.Transit => MarkInk.Transit, SatelliteKind.Airdrop => MarkInk.Rich, _ => MarkInk.Quest };
            _to.Sign(MarkShape.Edge, x, y, size, ink, 1f, turn);
            Take(x, y, size, size);
            string text = scene.Me is { } me ? $"{Cut(name)} {Metres(me, e, n)}" : Cut(name);
            float letters = _letters * 0.88f, wide = Wide(text, letters);
            // Beside it, towards the middle of the page.
            float dx = MathF.Abs(x) >= w - 0.5f ? -Math.Sign(x) * (wide / 2f + size * 0.7f) : 0f, dy = dx != 0f ? 0f : -Math.Sign(y) * (size * 0.6f + letters * 0.7f);
            float lx = Math.Clamp(x + dx, -_halfW + wide / 2f + 3f, _halfW - wide / 2f - 3f), ly = y + dy;
            if (lx + wide / 2f > _halfW - Corner && ly - letters / 2f < CornerHigh - _halfH) lx = _halfW - Corner - wide / 2f - 3f;
            Put(new Name($"e{(int)kind}{name}{(int)e}", text, lx, ly, 0f, letters, ink, 0.95f, 0), 0f, 0f, wide, letters);
        }
    }

    // ---- Names ---------------------------------------------------------------------------------------------------------------------

    /// <summary>About how wide a text is. The letters of the page are not asked: that takes the game far longer, and a little room is wanted anyway.</summary>
    private static float Wide(string text, float size)
    {
        float all = 0.3f;
        foreach (char c in text) all += c is 'i' or 'l' or 'I' or 'j' or '.' or ',' or ' ' or '(' or ')' or '\'' or '1' or 't' or 'f' or 'r' ? 0.34f : c is 'm' or 'w' or 'M' or 'W' ? 0.80f : c is >= 'A' and <= 'Z' or > '~' ? 0.63f : 0.52f;
        return all * size;
    }

    private static string Cut(string name) => name.Length <= 28 ? name : name.Substring(0, 26).TrimEnd(' ', '(', ',') + "..";

    private void Say(string key, string text, float x, float y, float sign, MarkInk ink, float alpha, int rank, float size = 1f)
    {
        if (text.Length == 0) return;
        _names.Add(new Name(key, text, x, y, sign, _letters * size, ink, alpha, rank));
    }

    private void Take(float x, float y, float wide, float high) => _taken.Add((x - wide / 2f, y - high / 2f, x + wide / 2f, y + high / 2f));

    private bool IsTaken(float x0, float y0, float x1, float y1)
    {
        foreach ((float a, float b, float c, float d) in _taken) if (x0 < c && x1 > a && y0 < d && y1 > b) return true;
        return false;
    }

    private bool Put(in Name name, float dx, float dy, float wide, float high)
    {
        float x = name.Right + dx, y = name.Up + dy, x0 = x - wide / 2f - 1f, x1 = x + wide / 2f + 1f, y0 = y - high * 0.55f, y1 = y + high * 0.55f;
        if (x0 < -_halfW + 1f || x1 > _halfW - 1f || y0 < -_halfH + 1f || y1 > _halfH - 1f || x1 > _halfW - Corner && y0 < CornerHigh - _halfH || IsTaken(x0, y0, x1, y1)) return false;
        _taken.Add((x0, y0, x1, y1));
        _to.Labels.Add(new MarkLabel(name.Key, name.Text, x, y, name.Size, name.Ink, name.Alpha));
        return true;
    }

    /// <summary>The important ones first, each where there is room beside its sign. One that has no room is left out.</summary>
    private void Names()
    {
        _names.Sort((a, b) => a.Rank != b.Rank ? a.Rank.CompareTo(b.Rank) : string.CompareOrdinal(a.Key, b.Key));
        foreach (Name name in _names)
        {
            if (_to.Labels.Count >= MostNames) return;
            float wide = Wide(name.Text, name.Size), side = name.Off * 0.6f + wide / 2f + 1f, over = name.Off * 0.55f + name.Size * 0.62f;
            _ = Put(name, 0f, -over, wide, name.Size) || Put(name, 0f, over, wide, name.Size) || Put(name, side, 0f, wide, name.Size) || Put(name, -side, 0f, wide, name.Size);
        }
    }
}
