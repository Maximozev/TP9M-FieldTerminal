using System;
using System.Collections.Generic;

namespace FieldTerminal.Core.Satellite;

/// <summary>What something on the map is. Each has its own switch.</summary>
public enum SatelliteKind
{
    Me, Friend, Pmc, Scav, Sniper, Boss, Guard, Goon, Raider, Rogue, Cultist, Infected, OtherBot, Corpse,
    Extract, Transit, Airdrop, Btr, Loot, Container, QuestPlace, QuestItem, FriendQuest, Door, Switch, Mine, SniperZone, Grenade, Shot,
}

public enum ExitState { Closed, Needs, Open, Hidden }

/// <summary>Somebody or something that Satellite marks.</summary>
public sealed class MapMark
{
    public int Id;
    public SatelliteKind Kind;
    public string Name = "";
    /// <summary>Of a way to another map: the game's own word for that map, such as "bigmap".</summary>
    public string To = "";
    public float East, North, High, Facing;
    public ExitState State = ExitState.Open;
    public float Health = -1f; // 0 to 1
    public bool Moves, IsUnconscious;
}

/// <summary>Where the one is whose map this is.</summary>
public readonly record struct Standing(float East, float North, float High, float Facing, bool Indoors);

public readonly record struct MovedMark(int Id, float East, float North, float High, float Facing);

public readonly record struct ShotLine(float East, float North, float ToEast, float ToNorth);

public sealed record RaidEvent(int Number, string Kind, string Killer, string Victim, float East, float North, bool HasPlace);

/// <summary>One report. Quick ones only say who has moved.</summary>
public sealed class SatelliteReport
{
    public bool IsFull, InRaid, IsThings;
    public string Loc = "", Season = "", Raid = "";
    public Standing? Me;
    public List<MapMark> Marks = [];
    public List<MovedMark> Moved = [];
    public List<ShotLine> Shots = [];
    public List<RaidEvent> Events = [];

    /// <summary>Says of every way to another map where it goes: "TRANSIT03: The Lab". The game itself calls it only "TRANSIT03" on its sign.</summary>
    /// <param name="nameOf">The name that the player knows for the game's word for a map.</param>
    public void SayWhereTo(Func<string, string> nameOf)
    {
        foreach (MapMark m in Marks)
        {
            if (m.Kind != SatelliteKind.Transit || m.To.Length == 0) continue;
            string to = nameOf(m.To);
            m.Name = m.Name.Length == 0 ? to : to.Length == 0 ? m.Name : $"{m.Name}: {to}";
        }
    }

    private static SatelliteKind KindOf(string kind) => kind switch
    {
        "Main Player" => SatelliteKind.Me, "Friendly Player" => SatelliteKind.Friend, "Enemy Player" => SatelliteKind.Pmc, "Scav" => SatelliteKind.Scav, "Sniper" => SatelliteKind.Sniper,
        "Boss" => SatelliteKind.Boss, "Guard" => SatelliteKind.Guard, "Goon" => SatelliteKind.Goon, "Raider" => SatelliteKind.Raider, "Rogue" => SatelliteKind.Rogue, "Cultist" => SatelliteKind.Cultist,
        "Infected" => SatelliteKind.Infected, "Corpse" => SatelliteKind.Corpse, "Extract" => SatelliteKind.Extract, "Transit" => SatelliteKind.Transit, "Airdrop" => SatelliteKind.Airdrop, "BTR" => SatelliteKind.Btr,
        _ => SatelliteKind.OtherBot,
    };

    /// <summary>What comes with every message of the stream: {"sid","name","age","d":{the report}}. Null when there is none in it.</summary>
    public static SatelliteReport? Read(JsonText json)
    {
        SatelliteReport? report = null;
        if (json.Enter('{')) while (json.Next()) { if (json.Is("d")) report = One(json); else json.Skip(); }
        return report;
    }

    private static SatelliteReport? One(JsonText json)
    {
        var r = new SatelliteReport();
        string kind = "";
        if (!json.Enter('{')) return null;
        while (json.Next())
        {
            if (json.Is("t")) kind = json.Text();
            else if (json.Is("raid")) r.InRaid = json.Flag();
            else if (json.Is("loc")) r.Loc = json.Text();
            else if (json.Is("sea")) r.Season = json.Text();
            else if (json.Is("rid")) r.Raid = json.Text();
            else if (json.Is("me")) r.Me = Me_(json);
            else if (json.Is("markers")) { if (json.Enter('[')) while (json.Next()) if (Mark(json) is { } mark) r.Marks.Add(mark); }
            else if (json.Is("m")) { if (json.Enter('[')) while (json.Next()) r.Moved.Add(Move(json)); }
            else if (json.Is("sh")) { if (json.Enter('[')) while (json.Next()) ReadShots(json, r.Shots); }
            else if (json.Is("ev")) { if (json.Enter('[')) while (json.Next()) r.Events.Add(Event_(json)); }
            else json.Skip();
        }
        r.IsFull = kind == "full";
        r.IsThings = kind == "things";
        if (kind == "idle") r.IsFull = !r.InRaid; // nobody was looking yet; the next one tells more
        else if (kind == "fast") r.InRaid = true;
        return r.IsFull || kind is "fast" or "things" ? r : null;
    }

    private static Standing? Me_(JsonText json)
    {
        float e = 0, n = 0, h = 0, facing = 0, indoors = 0;
        int count = 0;
        if (json.Enter('['))
            for (; json.Next(); count++)
            {
                float v = json.Float();
                if (count == 0) e = v; else if (count == 1) n = v; else if (count == 2) h = v; else if (count == 3) facing = v; else if (count == 4) indoors = v;
            }
        return count < 4 ? null : new Standing(e, n, h, facing, indoors != 0);
    }

    private static MovedMark Move(JsonText json)
    {
        int id = 0;
        float e = 0, n = 0, h = 0, facing = 0;
        if (json.Enter('['))
            for (int i = 0; json.Next(); i++)
            {
                float v = json.Float();
                if (i == 0) id = (int)v; else if (i == 1) e = v; else if (i == 2) n = v; else if (i == 3) h = v; else if (i == 4) facing = v;
            }
        return new MovedMark(id, e, n, h, facing);
    }

    private static MapMark? Mark(JsonText json)
    {
        var m = new MapMark();
        if (!json.Enter('{')) return null;
        string was = "";
        int exit = -1;
        while (json.Next())
        {
            if (json.Is("id")) m.Id = json.Int();
            else if (json.Is("c")) m.Kind = KindOf(json.Text());
            else if (json.Is("t")) m.Name = json.Text();
            else if (json.Is("p")) (m.East, m.North, m.High) = json.Spot();
            else if (json.Is("r")) m.Facing = json.Float();
            else if (json.Is("dyn")) m.Moves = json.Flag();
            else if (json.Is("st")) exit = json.Int();
            else if (json.Is("to")) m.To = json.Text();
            else if (json.Is("was")) was = json.Text();
            else if (json.Is("dn")) m.IsUnconscious = json.Flag();
            else if (json.Is("hp")) { (float now, float whole, _) = json.Spot(); if (whole > 0) m.Health = Math.Clamp(now / whole, 0f, 1f); }
            else json.Skip();
        }
        if (exit >= 0) m.State = exit switch { 0 => ExitState.Closed, 1 => ExitState.Needs, 3 => ExitState.Hidden, _ => ExitState.Open };
        if (m.Kind == SatelliteKind.Corpse && m.Name.Length == 0) m.Name = was;
        return m;
    }

    private static void ReadShots(JsonText json, List<ShotLine> to)
    {
        if (!json.Enter('[')) return;
        float a = 0, b = 0, c = 0;
        for (int i = 0; json.Next(); i++)
        {
            if (i == 0) { json.Skip(); continue; } // who it was
            float v = json.Float();
            switch ((i - 1) % 4) { case 0: a = v; break; case 1: b = v; break; case 2: c = v; break; default: to.Add(new ShotLine(a, b, c, v)); break; }
        }
    }

    private static RaidEvent Event_(JsonText json)
    {
        int number = 0;
        string kind = "", name = "", killer = "";
        float e = 0, n = 0;
        bool has = false, self = false;
        if (json.Enter('{'))
            while (json.Next())
            {
                if (json.Is("n")) number = json.Int();
                else if (json.Is("k")) kind = json.Text();
                else if (json.Is("nm")) name = json.Text();
                else if (json.Is("d"))
                {
                    if (!json.Enter('{')) continue;
                    while (json.Next())
                    {
                        if (json.Is("kn")) killer = json.Text();
                        else if (json.Is("self")) self = json.Flag();
                        else if (json.Is("at")) { (e, n, _) = json.Spot(); has = true; }
                        else json.Skip();
                    }
                }
                else json.Skip();
            }
        return new RaidEvent(number, kind, self ? name : killer, name, e, n, has);
    }
}

/// <summary>What Satellite says about an item.</summary>
public sealed record ItemInfo(string Name, string Short, int Price, bool IsQuest);

/// <summary>Where a place keeps its containers, doors and switches. The same in every raid.</summary>
public sealed class SatellitePlaces
{
    public readonly record struct Box(string Id, string Item, float East, float North, float High);
    public readonly record struct Lock(string Id, string Key, float East, float North, float High);
    public readonly record struct Lever(string Id, string Name, bool IsOn, float East, float North, float High);

    public string Loc = "";
    public List<Box> Boxes = [];
    public List<Lock> Locks = [];
    public List<Lever> Switches = [];
    public Dictionary<string, (float East, float North, float High)> Zones = [];
    public Dictionary<string, ItemInfo> Items = [];

    public static SatellitePlaces? Read(JsonText json)
    {
        var all = new SatellitePlaces();
        bool none = false;
        if (json.Enter('{'))
            while (json.Next())
            {
                if (json.Is("loc")) all.Loc = json.Text();
                else if (json.Is("none")) none = json.Flag();
                else if (json.Is("boxes")) ReadBoxes(json, all.Boxes);
                else if (json.Is("zones")) ReadZones(json, all.Zones);
                else if (json.Is("names")) ReadItems(json, all.Items);
                else if (json.Is("locks"))
                {
                    if (json.Enter('['))
                        while (json.Next()) { (string id, string key, _, _, (float e, float n, float h)) = Thing(json, "key"); if (key.Length > 0) all.Locks.Add(new Lock(id, key, e, n, h)); }
                }
                else if (json.Is("switches"))
                {
                    if (json.Enter('['))
                        while (json.Next()) { (string id, string kind, string name, bool on, (float e, float n, float h)) = Thing(json, "t"); if (kind == "Switch" && id.IndexOf("Light", StringComparison.OrdinalIgnoreCase) < 0) all.Switches.Add(new Lever(id, name, on, e, n, h)); }
                }
                else json.Skip();
            }
        return none ? null : all;
    }

    private static (string Id, string Word, string Name, bool On, (float, float, float) At) Thing(JsonText json, string word)
    {
        string id = "", said = "", name = "";
        bool on = false;
        (float, float, float) at = default;
        if (json.Enter('{'))
            while (json.Next())
            {
                if (json.Is("id")) id = json.Text();
                else if (json.Is(word)) said = json.Text();
                else if (json.Is("nm")) name = json.Text();
                else if (json.Is("on")) on = json.Flag();
                else if (json.Is("p")) at = json.Spot();
                else json.Skip();
            }
        return (id, said, name, on, at);
    }

    internal static void ReadBoxes(JsonText json, List<Box> to)
    {
        if (json.Enter('[')) while (json.Next()) { (string id, string item, _, _, (float e, float n, float h)) = Thing(json, "tpl"); to.Add(new Box(id, item, e, n, h)); }
    }

    internal static void ReadZones(JsonText json, Dictionary<string, (float, float, float)> to)
    {
        if (json.Enter('[')) while (json.Next()) { (string id, _, _, _, (float, float, float) at) = Thing(json, "id"); if (id.Length > 0) to[id] = at; }
    }

    internal static void ReadItems(JsonText json, Dictionary<string, ItemInfo> to)
    {
        if (!json.Enter('{')) return;
        while (json.Next())
        {
            string item = json.Name(), name = "", brief = "";
            int price = 0;
            bool quest = false;
            if (!json.Enter('{')) continue;
            while (json.Next())
            {
                if (json.Is("n")) name = json.Text();
                else if (json.Is("s")) brief = json.Text();
                else if (json.Is("p")) price = json.Int();
                else if (json.Is("q")) quest = json.Flag();
                else json.Skip();
            }
            to[item] = new ItemInfo(name, brief.Length > 0 ? brief : name, price, quest);
        }
    }
}

/// <summary>What lies about in this raid.</summary>
public sealed class SatelliteThings
{
    public readonly record struct Loose(string Id, string Item, float East, float North, float High, int Count, bool IsQuest);

    public string Loc = "";
    public List<Loose> Lying = [];
    public Dictionary<string, List<(string Item, int Count)>> Inside = [];
    public HashSet<string> Open = [];
    public List<SatellitePlaces.Box> MoreBoxes = [];
    public Dictionary<string, (float East, float North, float High)> MoreZones = [];
    public Dictionary<string, ItemInfo> Items = [];

    public static SatelliteThings Read(JsonText json)
    {
        var all = new SatelliteThings();
        if (json.Enter('{'))
            while (json.Next())
            {
                if (json.Is("loc")) all.Loc = json.Text();
                else if (json.Is("loose")) { if (json.Enter('[')) while (json.Next()) all.Lying.Add(One(json)); }
                else if (json.Is("inside"))
                {
                    if (!json.Enter('{')) continue;
                    while (json.Next())
                    {
                        string box = json.Name();
                        List<(string, int)> held = all.Inside[box] = [];
                        if (!json.Enter('[')) continue;
                        while (json.Next())
                        {
                            string item = "";
                            int count = 1;
                            if (json.Enter('[')) for (int i = 0; json.Next(); i++) { if (i == 0) item = json.Text(); else if (i == 1) count = json.Int(); else json.Skip(); }
                            held.Add((item, count));
                        }
                    }
                }
                else if (json.Is("open")) { if (json.Enter('[')) while (json.Next()) all.Open.Add(json.Text()); }
                else if (json.Is("more"))
                {
                    if (!json.Enter('{')) continue;
                    while (json.Next()) { if (json.Is("boxes")) SatellitePlaces.ReadBoxes(json, all.MoreBoxes); else if (json.Is("zones")) SatellitePlaces.ReadZones(json, all.MoreZones); else json.Skip(); }
                }
                else if (json.Is("names")) SatellitePlaces.ReadItems(json, all.Items);
                else json.Skip();
            }
        return all;
    }

    private static Loose One(JsonText json)
    {
        string id = "", item = "";
        float e = 0, n = 0, h = 0;
        int count = 1;
        bool quest = false;
        if (json.Enter('['))
            for (int i = 0; json.Next(); i++)
                switch (i)
                {
                    case 0: id = json.Text(); break;
                    case 1: item = json.Text(); break;
                    case 2: e = json.Float(); break;
                    case 3: n = json.Float(); break;
                    case 4: h = json.Float(); break;
                    case 5: count = json.Int(); break;
                    case 6: quest = json.Flag(); break;
                    default: json.Skip(); break;
                }
        return new Loose(id, item, e, n, h, count, quest);
    }
}

/// <summary>What the player and their friends are after.</summary>
public sealed class SatelliteQuests
{
    public sealed class Goal { public string Quest = "", Friend = ""; public string[] Zones = [], Items = [], Locs = []; }

    public List<Goal> Goals = [];
    public HashSet<string> Wishes = [];
    /// <summary>The keys the player has. True: carried.</summary>
    public Dictionary<string, bool> Keys = [];

    public static SatelliteQuests Read(JsonText json)
    {
        var all = new SatelliteQuests();
        if (json.Enter('{'))
            while (json.Next())
            {
                if (json.Is("quests")) all.ReadQuests(json, "");
                else if (json.Is("wish")) { if (json.Enter('[')) while (json.Next()) all.Wishes.Add(json.Text()); }
                else if (json.Is("keys")) { if (json.Enter('{')) while (json.Next()) { string key = json.Name(); all.Keys[key] = json.Int() == 1; } }
                else if (json.Is("friends"))
                {
                    if (json.Enter('['))
                        while (json.Next())
                        {
                            string name = "";
                            int from = all.Goals.Count;
                            if (json.Enter('{')) while (json.Next()) { if (json.Is("name")) name = json.Text(); else if (json.Is("quests")) all.ReadQuests(json, "?"); else json.Skip(); }
                            for (int i = from; i < all.Goals.Count; i++) all.Goals[i].Friend = name.Length > 0 ? name : "?";
                        }
                }
                else json.Skip();
            }
        return all;
    }

    private void ReadQuests(JsonText json, string friend)
    {
        if (!json.Enter('[')) return;
        while (json.Next())
        {
            string name = "", loc = "";
            int from = Goals.Count;
            if (json.Enter('{'))
                while (json.Next())
                {
                    if (json.Is("name")) name = json.Text();
                    else if (json.Is("loc")) loc = json.Text();
                    else if (json.Is("goals"))
                    {
                        if (!json.Enter('[')) continue;
                        while (json.Next())
                        {
                            var goal = new Goal { Friend = friend };
                            if (json.Enter('{'))
                                while (json.Next())
                                {
                                    if (json.Is("zones")) goal.Zones = json.Texts();
                                    else if (json.Is("items")) goal.Items = json.Texts();
                                    else if (json.Is("locs")) goal.Locs = json.Texts();
                                    else json.Skip();
                                }
                            Goals.Add(goal);
                        }
                    }
                    else json.Skip();
                }
            for (int i = from; i < Goals.Count; i++) { Goals[i].Quest = name; if (loc.Length > 0 && Goals[i].Locs.Length == 0) Goals[i].Locs = [loc]; }
        }
    }
}
