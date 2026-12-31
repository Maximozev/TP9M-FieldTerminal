using BepInEx.Configuration;
using FieldTerminal.Core;
using FieldTerminal.Core.Satellite;

namespace FieldTerminal;

/// <summary>What the player can choose about the map of Satellite. Every kind of sign has its own switch.</summary>
internal sealed class SatelliteOptions
{
    // The sections of the file. On the page each is a tab, named without the first word.
    private const string Main = "Satellite view", People = "Satellite people", Places = "Satellite places", Loot = "Satellite loot";

    private readonly ConfigEntry<SatellitePreset> _show;
    private readonly ConfigEntry<bool>[] _kinds = new ConfigEntry<bool>[SatelliteChoice.Kinds], _extras = new ConfigEntry<bool>[SatelliteChoice.Extras];
    private readonly ConfigEntry<SatelliteWorth> _worth;
    private readonly ConfigEntry<float> _marks, _names;
    private readonly ConfigEntry<bool> _shrink;
    private readonly List<PdaOption> _options = [];

    public readonly ConfigEntry<SatelliteTurn> Turn;
    public readonly ConfigEntry<bool> ZoomIndoors;
    public readonly ConfigEntry<SatelliteFloor> Floor;
    public readonly ConfigEntry<float> Brightness, Around;
    public readonly ConfigEntry<SatellitePace> Pace;

    /// <summary>What is on the map now. Another one each time something about it is changed.</summary>
    public SatelliteChoice Choice { get; private set; } = new();
    public IReadOnlyList<PdaOption> All => _options;

    public SatelliteOptions(ConfigFile c)
    {
        static AcceptableValueRange<float> Range(float least, float most) => new(least, most);
        _show = c.Bind(Main, "Show", SatellitePreset.Navigation, Settings.Inside("What is on the map. Navigation: you, your team, exits, transits, quests and airdrops. Loot: also loot, containers and doors you have keys for. Everything: all of it, enemies too. Own: what you switch on and off yourself. Changing a single switch goes to Own."));
        Turn = c.Bind(Main, "Which way is up", SatelliteTurn.NorthUp, Settings.Inside("North up: the map stays still and your arrow turns. With me: the map turns, and up is where you look."));
        ZoomIndoors = c.Bind(Main, "Closer indoors", true, Settings.Inside("Zooms in when you go into a building and back out when you leave it."));
        Floor = c.Bind(Main, "Floor", SatelliteFloor.MyFloor, Settings.Inside("Which floor of the building you are in is shown. When you are outside, a chosen floor is that of the building in the middle of the map."));
        Around = c.Bind(Main, "Light around a floor", 0.6f, Settings.Inside("How bright the rest of the map stays while a floor is shown.", Range(0.1f, 1f)));
        Brightness = c.Bind(Main, "Brightness", 1f, Settings.Inside("How bright the photographs are.", Range(0.5f, 1.8f)));
        _marks = c.Bind(Main, "Size of signs", 1f, Settings.Inside("Size of everything drawn on the map.", Range(0.6f, 1.8f)));
        _names = c.Bind(Main, "Size of names", 1f, Settings.Inside("Size of the letters on the map.", Range(0.7f, 1.6f)));
        _shrink = c.Bind(Main, "Smaller when zoomed out", true, Settings.Inside("Signs and names get smaller the further the map is zoomed out, so that they do not cover each other."));
        Pace = c.Bind(Main, "Movement", SatellitePace.Normal, Settings.Inside("How often the map moves on: 8, 15 or 30 times a second. Fewer is easier on slow computers."));
        _worth = c.Bind(Loot, "Least value", SatelliteWorth.From50k, Settings.Inside("Loot and containers worth less than this are left out. Things on your wishlist are always shown."));

        _options.Add(PdaOption.Choice(Tab(Main), "Show", () => _show.Value, v => _show.Value = v).Quick());
        _options.Add(PdaOption.Choice(Tab(Main), "Up is", () => Turn.Value, v => Turn.Value = v, SatelliteChoice.Name));
        _options.Add(PdaOption.Choice(Tab(Main), "Floor", () => Floor.Value, v => Floor.Value = v, SatelliteChoice.Name));
        Number(Main, "Light around a floor", Around, 0.1f, 1f);
        _options.Add(PdaOption.Switch(Tab(Main), "Closer indoors", () => ZoomIndoors.Value, v => ZoomIndoors.Value = v));
        Number(Main, "Brightness", Brightness, 0.5f, 1.8f);
        _options.Add(PdaOption.Switch(Tab(Main), "Smaller when zoomed out", () => _shrink.Value, v => _shrink.Value = v));
        Number(Main, "Size of signs", _marks, 0.6f, 1.8f);
        Number(Main, "Size of names", _names, 0.7f, 1.6f);
        _options.Add(PdaOption.Choice(Tab(Main), "Movement", () => Pace.Value, v => Pace.Value = v));

        Kind(People, SatelliteKind.Me, "You", "Your own arrow.");
        Extra(People, MapExtra.Trail, "Your trail", "A line where you have walked.");
        Kind(People, SatelliteKind.Friend, "Team", "The players in your group.", true);
        Kind(People, SatelliteKind.Pmc, "PMCs", "Enemy PMCs.", true);
        Kind(People, SatelliteKind.Scav, "Scavs", "Ordinary scavs.", true);
        Kind(People, SatelliteKind.Sniper, "Sniper scavs", "Scavs on the roofs.");
        Kind(People, SatelliteKind.Boss, "Bosses", "Bosses.", true);
        Kind(People, SatelliteKind.Guard, "Guards", "The followers of bosses.");
        Kind(People, SatelliteKind.Goon, "Goons", "Knight, Big Pipe and Birdeye.");
        Kind(People, SatelliteKind.Raider, "Raiders", "Raiders.");
        Kind(People, SatelliteKind.Rogue, "Rogues", "Rogues.");
        Kind(People, SatelliteKind.Cultist, "Cultists", "Cultists.");
        Kind(People, SatelliteKind.Infected, "Infected", "The infected.");
        Kind(People, SatelliteKind.OtherBot, "Everybody else", "Bots of other mods and of events.");
        Kind(People, SatelliteKind.Corpse, "Bodies", "The dead.", true);
        Extra(People, MapExtra.PlayerNames, "Names", "Names of people. Those of enemies only when zoomed in.");
        Extra(People, MapExtra.Health, "Health", "A bar with the health of everybody who is shown.");
        Kind(People, SatelliteKind.Shot, "Shots", "A short line for every shot.");
        Kind(People, SatelliteKind.Grenade, "Grenades", "Where a grenade went off.");
        Extra(People, MapExtra.KillFeed, "Kills", "A few lines about who killed whom.");

        Kind(Places, SatelliteKind.Extract, "Exits", "Exits: open, needing something, or closed.", true);
        Kind(Places, SatelliteKind.Transit, "Transits", "Ways to other maps.", true);
        Kind(Places, SatelliteKind.QuestPlace, "Quest places", "Where your quests send you.", true);
        Kind(Places, SatelliteKind.QuestItem, "Quest items", "Things your quests are after.");
        Kind(Places, SatelliteKind.FriendQuest, "Quests of the team", "Where the quests of your friends send them (Fika).");
        Kind(Places, SatelliteKind.Airdrop, "Airdrops", "Airdrops.", true);
        Kind(Places, SatelliteKind.Btr, "BTR", "The BTR.");
        Kind(Places, SatelliteKind.Door, "Locked doors", "Doors that need a key. Green: you have it.", true);
        Extra(Places, MapExtra.MyKeysOnly, "Only with my keys", "Only doors you have the key for.");
        Kind(Places, SatelliteKind.Switch, "Switches", "Power switches and levers.");
        Kind(Places, SatelliteKind.Mine, "Minefields", "Minefields and claymores.");
        Kind(Places, SatelliteKind.SniperZone, "Sniper zones", "Where the border snipers shoot.");
        Extra(Places, MapExtra.PlaceNames, "Names", "Names of exits, transits and quests.");
        Extra(Places, MapExtra.Distances, "Distances", "How far away things are, beside their names.");
        Extra(Places, MapExtra.EdgeArrows, "Arrows at the edge", "Point to exits, quests, airdrops and your team when they are off the page.");

        Kind(Loot, SatelliteKind.Loot, "Loose loot", "Things lying about.", true);
        Kind(Loot, SatelliteKind.Container, "Containers", "Containers with something worth it inside.", true);
        _options.Add(PdaOption.Choice(Tab(Loot), "Worth at least", () => _worth.Value, v => _worth.Value = v, SatelliteChoice.Name));
        Extra(Loot, MapExtra.WishesOnly, "Wishlist only", "Only what is on your wishlist or needed for a quest.");
        Extra(Loot, MapExtra.LootNames, "Names and values", "What it is and what it is worth.");

        foreach (ConfigEntryBase one in (ConfigEntryBase[])[_show, _worth, _marks, _names, _shrink, .. _kinds, .. _extras]) Watch(one);
        Read();
    }

    private static string Tab(string section) => char.ToUpperInvariant(section["Satellite ".Length]) + section.Substring("Satellite ".Length + 1);

    private void Watch(ConfigEntryBase one)
    {
        switch (one)
        {
            case ConfigEntry<bool> e: e.SettingChanged += (_, _) => Read(); break;
            case ConfigEntry<float> e: e.SettingChanged += (_, _) => Read(); break;
            case ConfigEntry<SatelliteWorth> e: e.SettingChanged += (_, _) => Read(); break;
            case ConfigEntry<SatellitePreset> e: e.SettingChanged += (_, _) => Read(); break;
        }
    }

    private void Read()
    {
        if (_isCopying) return;
        var now = new SatelliteChoice { LeastWorth = SatelliteChoice.Roubles(_worth.Value), MarkSize = _marks.Value, NameSize = _names.Value, Shrinks = _shrink.Value };
        for (int i = 0; i < _kinds.Length; i++) now[(SatelliteKind)i] = Has((SatelliteKind)i);
        for (int i = 0; i < _extras.Length; i++) now[(MapExtra)i] = Has((MapExtra)i);
        Choice = now;
    }

    private bool Has(SatelliteKind kind) => _show.Value == SatellitePreset.Own ? _kinds[(int)kind].Value : SatelliteChoice.Has(_show.Value, kind);
    private bool Has(MapExtra extra) => _show.Value == SatellitePreset.Own ? _extras[(int)extra].Value : SatelliteChoice.Has(_show.Value, extra);

    private bool _isCopying;

    /// <summary>One switch of a ready-made choice was touched: from there on it is the player's own, with everything else as it was.</summary>
    private void Own(Action change)
    {
        _isCopying = true;
        try
        {
            if (_show.Value != SatellitePreset.Own)
            {
                for (int i = 0; i < _kinds.Length; i++) _kinds[i].Value = SatelliteChoice.Has(_show.Value, (SatelliteKind)i);
                for (int i = 0; i < _extras.Length; i++) _extras[i].Value = SatelliteChoice.Has(_show.Value, (MapExtra)i);
                _show.Value = SatellitePreset.Own;
            }
            change();
        }
        finally { _isCopying = false; }
        Read();
    }

    private ConfigFile File => _show.ConfigFile;

    private void Kind(string section, SatelliteKind kind, string name, string text, bool quick = false)
    {
        ConfigEntry<bool> e = _kinds[(int)kind] = File.Bind(section, name, SatelliteChoice.Has(SatellitePreset.Navigation, kind), Settings.Inside(text + " Only used when Show is set to Own."));
        _options.Add(PdaOption.Switch(Tab(section), name, () => Has(kind), on => Own(() => e.Value = on)).Quick(quick));
    }

    private void Extra(string section, MapExtra extra, string name, string text, bool quick = false)
    {
        ConfigEntry<bool> e = _extras[(int)extra] = File.Bind(section, name, SatelliteChoice.Has(SatellitePreset.Navigation, extra), Settings.Inside(text + " Only used when Show is set to Own."));
        _options.Add(PdaOption.Switch(Tab(section), name, () => Has(extra), on => Own(() => e.Value = on)).Quick(quick));
    }

    private void Number(string section, string name, ConfigEntry<float> e, float least, float most) => _options.Add(PdaOption.Number(Tab(section), name, least, most, 0.1f, () => e.Value, v => e.Value = v));
}
