using System;

namespace FieldTerminal.Core.Satellite;

/// <summary>What to show, in one go. Own: what the player picked one by one.</summary>
public enum SatellitePreset { Navigation, Loot, Everything, Own }
public enum SatelliteTurn { NorthUp, WithPlayer }
/// <summary>Which floor of a building is looked at.</summary>
public enum SatelliteFloor { MyFloor, FromAbove, Floor1, Floor2, Floor3, Floor4, Floor5, Floor6, Floor7, Floor8, Floor9, Floor10, Floor11, Floor12 }
public enum SatelliteWorth { Everything, From10k, From25k, From50k, From100k, From250k, From500k }
public enum SatellitePace { Calm, Normal, Smooth }

/// <summary>What else can be switched on and off.</summary>
public enum MapExtra { Trail, EdgeArrows, PlaceNames, PlayerNames, LootNames, Distances, Health, KillFeed, MyKeysOnly, WishesOnly }

/// <summary>What is on the map right now.</summary>
public sealed class SatelliteChoice
{
    public static readonly int Kinds = Enum.GetValues<SatelliteKind>().Length, Extras = Enum.GetValues<MapExtra>().Length;

    private readonly bool[] _kinds = new bool[Kinds], _extras = new bool[Extras];
    public int LeastWorth = 50000;
    public float MarkSize = 1f, NameSize = 1f;
    /// <summary>Signs and names get smaller the further the map is zoomed out.</summary>
    public bool Shrinks = true;

    public bool this[SatelliteKind kind] { get => _kinds[(int)kind]; set => _kinds[(int)kind] = value; }
    public bool this[MapExtra extra] { get => _extras[(int)extra]; set => _extras[(int)extra] = value; }
    /// <summary>Somebody wants to know what lies about. Without that the long lists are not even read.</summary>
    public bool NeedsThings => this[SatelliteKind.Loot] || this[SatelliteKind.Container] || this[SatelliteKind.QuestItem] || this[SatelliteKind.FriendQuest] || this[SatelliteKind.QuestPlace] || this[SatelliteKind.Door];

    public static bool Has(SatellitePreset preset, SatelliteKind kind)
    {
        // Where one is, with whom, and where to go. Nothing that the game does not tell anyway.
        bool way = kind is SatelliteKind.Me or SatelliteKind.Friend or SatelliteKind.Extract or SatelliteKind.Transit or SatelliteKind.Airdrop or SatelliteKind.QuestPlace or SatelliteKind.QuestItem or SatelliteKind.FriendQuest or SatelliteKind.Btr;
        return preset switch
        {
            SatellitePreset.Everything => true,
            SatellitePreset.Loot => way && kind != SatelliteKind.FriendQuest || kind is SatelliteKind.Loot or SatelliteKind.Container or SatelliteKind.Door or SatelliteKind.Corpse,
            _ => way,
        };
    }

    public static bool Has(SatellitePreset preset, MapExtra extra) => extra switch
    {
        MapExtra.EdgeArrows or MapExtra.PlaceNames or MapExtra.PlayerNames => true,
        MapExtra.LootNames => preset is SatellitePreset.Loot or SatellitePreset.Everything,
        MapExtra.Trail or MapExtra.Health or MapExtra.KillFeed or MapExtra.Distances => preset == SatellitePreset.Everything,
        MapExtra.MyKeysOnly => preset == SatellitePreset.Loot,
        _ => false,
    };

    public static int Roubles(SatelliteWorth worth) => worth switch
    {
        SatelliteWorth.Everything => 0, SatelliteWorth.From10k => 10000, SatelliteWorth.From25k => 25000, SatelliteWorth.From50k => 50000,
        SatelliteWorth.From100k => 100000, SatelliteWorth.From250k => 250000, _ => 500000,
    };

    public static string Name(SatelliteWorth worth) => worth == SatelliteWorth.Everything ? "Everything" : $"{Roubles(worth) / 1000}k or more";
    public static string Name(SatelliteTurn turn) => turn == SatelliteTurn.NorthUp ? "North up" : "With me";
    public static string Name(SatelliteFloor floor) => floor switch { SatelliteFloor.MyFloor => "The one I am on", SatelliteFloor.FromAbove => "From above", _ => $"Floor {(int)floor - 1}" };
}
