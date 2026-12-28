using System;
using System.Collections.Generic;

namespace FieldTerminal.Core.Satellite;

// By JoelHauser.

/// <summary>Everything that is known about the raid at the moment. Reports go in, and the marks glide from one report to the next.</summary>
public sealed class SatelliteScene
{
    private sealed class Way { public float E0, N0, E1, N1, F0, F1, Since; }
    public sealed class Fading { public float E0, N0, E1, N1, Left, Whole; public SatelliteKind Kind; }

    private readonly Dictionary<int, Way> _ways = [];
    private readonly List<(float East, float North)> _trail = [];
    private readonly List<int> _gone = [];
    private Way? _mine;
    private float _between = 0.2f, _sinceReport;
    private int _lastEvent;
    private string _raid = "";

    public string Loc { get; private set; } = "";
    public string Season { get; private set; } = "";
    public bool InRaid { get; private set; }
    public Standing? Me { get; private set; }
    public Dictionary<int, MapMark> Marks { get; } = [];
    public MapSpot[] Spots = [];
    public SatelliteMapInfo? Map;
    public IReadOnlyList<(float East, float North)> Trail => _trail;
    public List<Fading> Shots { get; } = [];
    public List<(string Text, float Left)> Kills { get; } = [];
    public bool HasNews { get; set; }

    /// <summary>Returns true when it is another raid or another place than before.</summary>
    public bool Take(SatelliteReport r)
    {
        bool other = false;
        if (r.IsFull)
        {
            if (!r.InRaid) { bool was = InRaid; Forget(); return was; }
            if (!InRaid || r.Loc.Length > 0 && r.Loc != Loc || r.Season.Length > 0 && r.Season != Season || _raid.Length > 0 && r.Raid.Length > 0 && r.Raid != _raid) { Forget(); other = true; }
            (InRaid, Loc, Season, _raid) = (true, r.Loc, r.Season.Length > 0 ? r.Season : Season, r.Raid.Length > 0 ? r.Raid : _raid);
            _gone.Clear();
            foreach (int id in Marks.Keys) _gone.Add(id);
            foreach (MapMark mark in r.Marks)
            {
                _gone.Remove(mark.Id);
                if (Marks.TryGetValue(mark.Id, out MapMark? before) && mark.Moves) { Go(mark.Id, before, mark.East, mark.North, mark.Facing); (mark.East, mark.North, mark.Facing) = (before.East, before.North, before.Facing); }
                Marks[mark.Id] = mark;
            }
            foreach (int id in _gone) { Marks.Remove(id); _ways.Remove(id); }
        }
        else if (!InRaid) return false;
        foreach (MovedMark moved in r.Moved)
            if (Marks.TryGetValue(moved.Id, out MapMark? mark)) { Go(moved.Id, mark, moved.East, moved.North, moved.Facing); mark.High = moved.High; }
        if (r.Me is { } me) Walk(me);
        foreach (ShotLine shot in r.Shots) if (Shots.Count < 60) Shots.Add(new Fading { E0 = shot.East, N0 = shot.North, E1 = shot.ToEast, N1 = shot.ToNorth, Left = 1.2f, Whole = 1.2f, Kind = SatelliteKind.Shot });
        foreach (RaidEvent e in r.Events)
        {
            if (e.Number <= _lastEvent) continue;
            _lastEvent = e.Number;
            if (e.Kind == "grenade.blast" && e.HasPlace) Shots.Add(new Fading { E0 = e.East, N0 = e.North, Left = 4f, Whole = 4f, Kind = SatelliteKind.Grenade });
            else if (e.Kind == "kill" && !other)
            {
                Kills.Add((e.Killer.Length == 0 || e.Killer == e.Victim ? $"{e.Victim} died" : $"{e.Killer} > {e.Victim}", 12f));
                if (Kills.Count > 4) Kills.RemoveAt(0);
            }
        }
        // How long to glide: about as long as the next report takes.
        if (_sinceReport is > 0.03f and < 1.5f) _between += (_sinceReport - _between) * 0.2f;
        _sinceReport = 0f;
        // Quick reports only say who moved, and that is seen while it glides.
        HasNews |= r.IsFull || r.Events.Count > 0;
        return other;
    }

    private void Walk(Standing me)
    {
        if (Me is not { } now || MathF.Abs(now.East - me.East) + MathF.Abs(now.North - me.North) > 60f)
        {
            Me = me;
            _mine = null;
            _trail.Clear();
        }
        else
        {
            _mine ??= new Way();
            (_mine.E0, _mine.N0, _mine.F0, _mine.E1, _mine.N1, _mine.F1, _mine.Since) = (now.East, now.North, now.Facing, me.East, me.North, me.Facing, 0f);
            Me = me with { East = now.East, North = now.North, Facing = now.Facing };
        }
        if (_trail.Count > 0 && MathF.Abs(_trail[^1].East - me.East) + MathF.Abs(_trail[^1].North - me.North) < 4f) return;
        _trail.Add((me.East, me.North));
        if (_trail.Count > 240) _trail.RemoveAt(0);
    }

    private void Go(int id, MapMark mark, float e, float n, float facing)
    {
        if (MathF.Abs(mark.East - e) + MathF.Abs(mark.North - n) > 60f) { (mark.East, mark.North, mark.Facing) = (e, n, facing); _ways.Remove(id); return; }
        if (!_ways.TryGetValue(id, out Way? way)) _ways[id] = way = new Way();
        (way.E0, way.N0, way.F0, way.E1, way.N1, way.F1, way.Since) = (mark.East, mark.North, mark.Facing, e, n, facing, 0f);
    }

    /// <summary>Lets everything glide on. Returns true when something has moved.</summary>
    public bool Step(float deltaTime)
    {
        _sinceReport += deltaTime;
        bool moved = false;
        _gone.Clear();
        foreach (KeyValuePair<int, Way> one in _ways)
        {
            if (!Marks.TryGetValue(one.Key, out MapMark? mark)) { _gone.Add(one.Key); continue; }
            Way way = one.Value;
            way.Since += deltaTime;
            float part = Math.Clamp(way.Since / _between, 0f, 1f), turn = SatelliteView.Degrees(way.F1 - way.F0);
            if (MathF.Abs(way.E1 - way.E0) + MathF.Abs(way.N1 - way.N0) > 0.02f || MathF.Abs(turn) > 0.5f) moved = true;
            (mark.East, mark.North, mark.Facing) = (way.E0 + (way.E1 - way.E0) * part, way.N0 + (way.N1 - way.N0) * part, way.F0 + turn * part);
            if (part >= 1f) _gone.Add(one.Key);
        }
        foreach (int id in _gone) _ways.Remove(id);
        if (_mine is { } mine && Me is { } me)
        {
            mine.Since += deltaTime;
            float part = Math.Clamp(mine.Since / _between, 0f, 1f), turn = SatelliteView.Degrees(mine.F1 - mine.F0);
            if (MathF.Abs(mine.E1 - mine.E0) + MathF.Abs(mine.N1 - mine.N0) > 0.02f || MathF.Abs(turn) > 0.5f) moved = true;
            Me = me with { East = mine.E0 + (mine.E1 - mine.E0) * part, North = mine.N0 + (mine.N1 - mine.N0) * part, Facing = mine.F0 + turn * part };
            if (part >= 1f) _mine = null;
        }
        for (int i = Shots.Count - 1; i >= 0; i--) { moved = true; if ((Shots[i].Left -= deltaTime) <= 0f) Shots.RemoveAt(i); }
        for (int i = Kills.Count - 1; i >= 0; i--)
        {
            Kills[i] = (Kills[i].Text, Kills[i].Left - deltaTime);
            if (Kills[i].Left <= 0f) { Kills.RemoveAt(i); moved = true; }
        }
        return moved;
    }

    public void Forget()
    {
        Marks.Clear(); _ways.Clear(); _trail.Clear(); Shots.Clear(); Kills.Clear();
        (Me, _mine, InRaid, Loc, Season, _raid, Spots, Map, _lastEvent, HasNews) = (null, null, false, "", "", "", [], null, 0, true);
    }
}
