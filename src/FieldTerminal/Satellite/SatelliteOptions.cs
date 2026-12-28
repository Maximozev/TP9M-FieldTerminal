using BepInEx.Configuration;
using FieldTerminal.Core.Satellite;

namespace FieldTerminal;

/// <summary>What the player can choose about the map of Satellite. All of it is in the F12 menu, only what it shows is on the PDA as well.</summary>
internal sealed class SatelliteOptions
{
    private const string Section = "Satellite map";
    private readonly ConfigEntry<SatelliteWorth> _worth;
    private readonly ConfigEntry<float> _marks, _names;

    public readonly ConfigEntry<SatellitePreset> Show;
    public readonly ConfigEntry<SatelliteTurn> Turn;
    public readonly ConfigEntry<bool> ZoomIndoors;
    public readonly ConfigEntry<SatelliteFloor> Floor;
    public readonly ConfigEntry<float> Brightness, Around;
    public readonly ConfigEntry<SatellitePace> Pace;

    /// <summary>What is on the map now. Another one each time something about it is changed.</summary>
    public SatelliteChoice Choice { get; private set; } = new();

    public SatelliteOptions(ConfigFile c)
    {
        static AcceptableValueRange<float> Range(float least, float most) => new(least, most);
        Show = c.Bind(Section, "Show", SatellitePreset.Navigation, "Navigation: you, your team, exits, transits, quests, airdrops and the BTR. Loot: also loot, containers, bodies and doors you have keys for. Everything: all of it, enemies too.");
        _worth = c.Bind(Section, "Least value of loot", SatelliteWorth.From50k, "Loot and containers worth less than this are left out. Things on your wishlist are always shown.");
        Turn = c.Bind(Section, "Which way is up", SatelliteTurn.NorthUp, "NorthUp: the map stays still and your arrow turns. WithPlayer: the map turns, and up is where you look.");
        ZoomIndoors = c.Bind(Section, "Closer indoors", true, "Zooms in when you go into a building and back out when you leave it.");
        Floor = c.Bind(Section, "Floor", SatelliteFloor.MyFloor, "Which floor of the building you are in is shown.");
        Around = c.Bind(Section, "Light around a floor", 0.6f, new ConfigDescription("How bright the rest of the map stays while a floor is shown.", Range(0.1f, 1f)));
        Brightness = c.Bind(Section, "Brightness of the photographs", 1f, new ConfigDescription("1 is normal.", Range(0.5f, 1.8f)));
        _marks = c.Bind(Section, "Size of signs", 1f, new ConfigDescription("Size of everything drawn on the map.", Range(0.6f, 1.8f)));
        _names = c.Bind(Section, "Size of names", 1f, new ConfigDescription("Size of the letters on the map.", Range(0.7f, 1.6f)));
        Pace = c.Bind(Section, "Movement", SatellitePace.Normal, "How often the map moves on: 8, 15 or 30 times a second. Fewer is easier on slow computers.");
        Show.SettingChanged += (_, _) => Read();
        _worth.SettingChanged += (_, _) => Read();
        _marks.SettingChanged += (_, _) => Read();
        _names.SettingChanged += (_, _) => Read();
        Read();
    }

    private void Read()
    {
        var now = new SatelliteChoice { LeastWorth = SatelliteChoice.Roubles(_worth.Value), MarkSize = _marks.Value, NameSize = _names.Value };
        foreach (SatelliteKind kind in Enum.GetValues<SatelliteKind>()) now[kind] = SatelliteChoice.Has(Show.Value, kind);
        foreach (MapExtra extra in Enum.GetValues<MapExtra>()) now[extra] = SatelliteChoice.Has(Show.Value, extra);
        Choice = now;
    }
}
