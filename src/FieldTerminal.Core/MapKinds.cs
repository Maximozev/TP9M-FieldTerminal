using System;
using System.Collections.Generic;
using System.Linq;

namespace FieldTerminal.Core;

/// <summary>What a marker on the map of Dynamic Maps stands for.</summary>
public enum MapKind
{
    You, Teammate, Pmc, Scav, Boss, ModdedBot,
    OwnKill, FriendKill, FriendBody, BossBody, OtherBody,
    Extract, SecretExtract, Transit, Quest, LockedDoor, KeyDoor, Lever, Stash,
    Airdrop, Helicopter, Btr, Backpack, Loot, ContainerLoot,
    Other,
}

/// <param name="Group">What it belongs to.</param>
/// <param name="Name">For players.</param>
/// <param name="Text">What it is, for the description in the settings file.</param>
/// <param name="Own">The names of Dynamic Maps' own switches for it. Its versions write some in different ways. Null: it has none.</param>
public sealed record MapKindInfo(MapKind Kind, string Group, string Name, string Text, string? Own);

/// <summary>
/// The kinds of markers that Dynamic Maps 1.3.0 to 1.4.1 have. A marker says what it is with a category, and a few categories are split up by
/// their picture: doors with and without a key, loot that lies about or is inside something, airdrops and crashed helicopters. By JoelHauser.
/// </summary>
public static class MapKinds
{
    public const string People = "People", Bodies = "Bodies", Places = "Places", Things = "Things";

    public static readonly IReadOnlyList<MapKindInfo> All =
    [
        new(MapKind.You, People, "You", "you", "ShowPlayerMarker"),
        new(MapKind.Teammate, People, "Teammates", "your teammates", "ShowFriendlyPlayerMarkersInRaid"),
        new(MapKind.Pmc, People, "PMCs", "other PMCs", "ShowEnemyPlayerMarkersInRaid"),
        new(MapKind.Scav, People, "Scavs", "scavs", "ShowScavMarkersInRaid"),
        new(MapKind.Boss, People, "Bosses", "bosses and their guards", "ShowBossMarkersInRaid"),
        new(MapKind.ModdedBot, People, "Bots of other mods", "bots that other mods add", "ShowNonVanillaBotMarkersInRaid"),
        new(MapKind.OwnKill, Bodies, "Your kills", "the bodies of those you killed", "ShowKilledCorpsesInRaid"),
        new(MapKind.FriendKill, Bodies, "Kills of teammates", "the bodies of those your teammates killed", "ShowFriendlyKilledCorpsesInRaid"),
        new(MapKind.FriendBody, Bodies, "Dead teammates", "the bodies of your teammates", "ShowFriendlyCorpsesInRaid"),
        new(MapKind.BossBody, Bodies, "Other dead bosses", "bosses that somebody else killed", "ShowBossCorpsesInRaid"),
        new(MapKind.OtherBody, Bodies, "Other bodies", "all other bodies", "ShowOtherCorpsesInRaid"),
        new(MapKind.Extract, Places, "Extracts", "extracts", "ShowExtractsInRaid"),
        new(MapKind.SecretExtract, Places, "Secret extracts", "secret extracts", "ShowSecretPointsInRaid"),
        new(MapKind.Transit, Places, "Transits", "transits to other maps", "ShowTransitPointsInRaid"),
        new(MapKind.Quest, Places, "Tasks", "the places of your tasks", "ShowQuestsInRaid"),
        new(MapKind.LockedDoor, Places, "Locked doors", "locked doors", null),
        new(MapKind.KeyDoor, Places, "Doors you can open", "locked doors you have the key for with you. Dynamic Maps only tells them apart while its own Show Locked Door Status is on", null),
        new(MapKind.Lever, Places, "Switches", "switches and levers", null),
        new(MapKind.Stash, Places, "Hidden stashes", "hidden stashes", "ShowHiddenStashesInRaid"),
        new(MapKind.Other, Places, "Other markers", "markers that are nothing of the above, such as those of added maps", null),
        new(MapKind.Airdrop, Things, "Airdrops", "airdrops that have landed", "ShowAirdropsInRaid"),
        new(MapKind.Helicopter, Things, "Crashed helicopters", "crashed helicopters of the mod that adds them", "ShowHeliCrashMarker"),
        new(MapKind.Btr, Things, "BTR", "the BTR", "ShowBtrInRaid"),
        new(MapKind.Backpack, Things, "Dropped backpack", "backpacks you have dropped", "ShowDroppedBackpackInRaid"),
        new(MapKind.Loot, Things, "Wishlist loot", "things of your wishlist", "ShowWishListItemsInRaid"),
        new(MapKind.ContainerLoot, Things, "Loot in containers", "containers with something of your wishlist inside", "ShowWishListItemsInContainers"),
    ];

    private static readonly Dictionary<string, MapKind> ByCategory = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Main Player"] = MapKind.You, ["Friendly Player"] = MapKind.Teammate, ["Enemy Player"] = MapKind.Pmc, ["Scav"] = MapKind.Scav, ["Boss"] = MapKind.Boss, ["Non-Vanilla Bot"] = MapKind.ModdedBot,
        ["Killed Corpse"] = MapKind.OwnKill, ["Killed Boss Corpse"] = MapKind.OwnKill, ["Friendly Killed Corpse"] = MapKind.FriendKill, ["Friendly Killed Boss Corpse"] = MapKind.FriendKill,
        ["Friendly Corpse"] = MapKind.FriendBody, ["Boss Corpse"] = MapKind.BossBody, ["Other Corpse"] = MapKind.OtherBody,
        ["Extract"] = MapKind.Extract, ["Secret"] = MapKind.SecretExtract, ["Transit"] = MapKind.Transit, ["Quest"] = MapKind.Quest,
        ["LockedDoor"] = MapKind.LockedDoor, ["Locked Door"] = MapKind.LockedDoor, ["Locked"] = MapKind.LockedDoor, ["Switch"] = MapKind.Lever, ["Hidden Stash"] = MapKind.Stash,
        ["Airdrop"] = MapKind.Airdrop, ["BTR"] = MapKind.Btr, ["Backpack"] = MapKind.Backpack, ["Loot"] = MapKind.Loot,
    };

    /// <summary>Which categories are known, for the check against the releases of Dynamic Maps.</summary>
    public static IEnumerable<string> Categories => ByCategory.Keys;

    /// <param name="picture">The file of its picture, if it has one.</param>
    public static MapKind Of(string? category, string? picture)
    {
        if (category == null || !ByCategory.TryGetValue(category, out MapKind kind)) return MapKind.Other;
        bool Shows(string file) => picture != null && picture.EndsWith(file, StringComparison.OrdinalIgnoreCase);
        return kind switch
        {
            MapKind.LockedDoor when Shows("door_with_key.png") => MapKind.KeyDoor,
            MapKind.Airdrop when Shows("helicopter.png") => MapKind.Helicopter,
            MapKind.Loot when Shows("container.png") => MapKind.ContainerLoot,
            _ => kind,
        };
    }

    /// <summary>The picture of these can change while they are on the map, for example when a key is found.</summary>
    public static bool CanChange(MapKind kind) => kind is MapKind.LockedDoor or MapKind.KeyDoor;
}

/// <summary>
/// The names on the map keep their size on the screen, so zoomed out they lie over each other. This makes them smaller there, in steps,
/// because each size means writing all of them again.
/// </summary>
public static class NameShrink
{
    private const float Full = 0.55f, Least = 0.55f, Step = 0.05f;

    /// <param name="zoom">0 is all the way out, 1 all the way in. Null: not known.</param>
    /// <param name="before">The size they have now: it only changes once the zoom is clearly past the next step.</param>
    public static float Of(float? zoom, float before = 1f)
    {
        if (zoom is not { } level) return before;
        float exact = Least + (1f - Least) * Math.Clamp(level / Full, 0f, 1f);
        if (exact >= 1f) return 1f;
        if (Math.Abs(exact - before) < Step * 0.75f) return before;
        return MathF.Round(exact / Step) * Step;
    }
}
