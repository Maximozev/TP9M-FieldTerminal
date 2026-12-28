using System;
using System.Collections.Generic;

namespace FieldTerminal.Core.Satellite;

// By JoelHauser.

/// <summary>Something that stays where it is during the raid.</summary>
public sealed class MapSpot
{
    public SatelliteKind Kind;
    public string Name = "";
    public float East, North, High;
    public int Worth;
    /// <summary>On the wishlist, needed for a quest, or a door one has the key for.</summary>
    public bool IsWanted;
    public bool IsFriends;
}

/// <summary>Goes through the thousands of things on a map once and keeps what the player wants to see. Done away from the game's own thread.</summary>
public static class SatelliteSpots
{
    public static MapSpot[] Pick(SatelliteChoice choice, string loc, SatellitePlaces? places, SatelliteThings? things, SatelliteQuests? quests)
    {
        var all = new List<MapSpot>();
        if (things != null && things.Loc.Length > 0 && places != null && SatelliteMapInfo.Rank(things.Loc, places.Loc, "") == 0) things = null; // still those of the last raid
        ItemInfo? Item(string id) => things != null && things.Items.TryGetValue(id, out ItemInfo? a) ? a : places != null && places.Items.TryGetValue(id, out ItemInfo? b) ? b : null;

        // What the quests are after: places, and things that can be picked up.
        var after = new Dictionary<string, (string Quest, string Friend)>();
        if (quests != null)
            foreach (SatelliteQuests.Goal goal in quests.Goals)
            {
                bool friends = goal.Friend.Length > 0;
                if (!Here(goal.Locs, loc)) continue;
                foreach (string item in goal.Items) if (!friends || !after.ContainsKey(item)) after[item] = (goal.Quest, goal.Friend);
                if (!choice[friends ? SatelliteKind.FriendQuest : SatelliteKind.QuestPlace]) continue;
                foreach (string zone in goal.Zones)
                    if (things != null && things.MoreZones.TryGetValue(zone, out var at) || places != null && places.Zones.TryGetValue(zone, out at))
                        Once(all, new MapSpot { Kind = friends ? SatelliteKind.FriendQuest : SatelliteKind.QuestPlace, Name = friends ? $"{goal.Friend}: {goal.Quest}" : goal.Quest, East = at.East, North = at.North, High = at.High, IsFriends = friends });
            }

        if (things != null)
        {
            foreach (SatelliteThings.Loose one in things.Lying)
            {
                ItemInfo? item = Item(one.Item);
                if (one.IsQuest || item is { IsQuest: true })
                {
                    // Only those one can pick up now: the ones of quests nobody has are not there for them.
                    if (!after.TryGetValue(one.Item, out var quest) || !choice[quest.Friend.Length > 0 ? SatelliteKind.FriendQuest : SatelliteKind.QuestItem]) continue;
                    all.Add(new MapSpot { Kind = SatelliteKind.QuestItem, Name = item?.Short ?? quest.Quest, East = one.East, North = one.North, High = one.High, IsWanted = true, IsFriends = quest.Friend.Length > 0 });
                    continue;
                }
                if (!choice[SatelliteKind.Loot]) continue;
                int worth = (item?.Price ?? 0) * Math.Max(1, one.Count);
                bool wished = quests != null && quests.Wishes.Contains(one.Item) || after.ContainsKey(one.Item);
                if (!wished && (choice[MapExtra.WishesOnly] || worth < choice.LeastWorth)) continue;
                all.Add(new MapSpot { Kind = SatelliteKind.Loot, Name = item?.Short ?? "", East = one.East, North = one.North, High = one.High, Worth = worth, IsWanted = wished });
            }
            if (choice[SatelliteKind.Container] && places != null)
            {
                foreach (SatellitePlaces.Box box in places.Boxes) AddBox(box);
                foreach (SatellitePlaces.Box box in things.MoreBoxes) AddBox(box);
            }
        }

        void AddBox(SatellitePlaces.Box box)
        {
            if (!things!.Inside.TryGetValue(box.Id, out List<(string Item, int Count)>? held) || held.Count == 0) return;
            int worth = 0, best = -1;
            bool wished = false;
            string name = "";
            foreach ((string id, int count) in held)
            {
                ItemInfo? item = Item(id);
                int one = (item?.Price ?? 0) * Math.Max(1, count);
                worth += one;
                bool wish = quests != null && quests.Wishes.Contains(id) || after.ContainsKey(id);
                if (one > best && (wish || !wished) || wish && !wished) (best, name) = (one, item?.Short ?? "");
                wished |= wish;
            }
            if (!wished && (choice[MapExtra.WishesOnly] || worth < choice.LeastWorth)) return;
            all.Add(new MapSpot { Kind = SatelliteKind.Container, Name = name, East = box.East, North = box.North, High = box.High, Worth = worth, IsWanted = wished });
        }

        if (places == null) return all.ToArray();
        if (choice[SatelliteKind.Door])
            foreach (SatellitePlaces.Lock door in places.Locks)
            {
                if (things != null && things.Open.Contains(door.Id)) continue;
                bool mine = quests != null && quests.Keys.ContainsKey(door.Key);
                if (!mine && choice[MapExtra.MyKeysOnly]) continue;
                all.Add(new MapSpot { Kind = SatelliteKind.Door, Name = Item(door.Key)?.Short ?? "", East = door.East, North = door.North, High = door.High, IsWanted = mine });
            }
        if (choice[SatelliteKind.Switch])
            foreach (SatellitePlaces.Lever lever in places.Switches) all.Add(new MapSpot { Kind = SatelliteKind.Switch, Name = lever.Name == "Switch" ? "" : lever.Name, East = lever.East, North = lever.North, High = lever.High });
        return all.ToArray();
    }

    private static bool Here(string[] locs, string loc)
    {
        if (locs.Length == 0) return true;
        foreach (string one in locs) if (one is "any" or "" || SatelliteMapInfo.Rank(one, loc, "") > 0) return true;
        return false;
    }

    // Several goals of a quest often send one to the same room.
    private static void Once(List<MapSpot> all, MapSpot spot)
    {
        foreach (MapSpot there in all) if (there.Kind == spot.Kind && there.Name == spot.Name && MathF.Abs(there.East - spot.East) + MathF.Abs(there.North - spot.North) < 6f) return;
        all.Add(spot);
    }
}
