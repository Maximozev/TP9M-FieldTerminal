using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using FieldTerminal.Core;
using HarmonyLib;
using UnityEngine;

namespace FieldTerminal;

[BepInPlugin(Id, "Maximozev-FieldTerminal", "1.0.0")]
[BepInDependency(DynamicMapsId, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(SatelliteId, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("com.matsix.cloudsix", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("com.matsix.tracesix", BepInDependency.DependencyFlags.SoftDependency)]
public sealed class Plugin : BasePlugin
{
    public const string Id = "com.maximozev.fieldterminal";
    public const string DynamicMapsId = "com.mpstark.dynamicmaps", SatelliteId = "com.fums.satellite";

    internal static ManualLogSource Logger = null!;
    internal static Settings Settings = null!;

    public override void Load()
    {
        Logger = Log;
        Settings = new Settings(Config);
        // A colour picked while a theme is on would otherwise change nothing.
        Settings.Accent.SettingChanged += (_, _) => Settings.Theme.Value = PdaTheme.Own;
        Settings.Tone.SettingChanged += (_, _) => Settings.Theme.Value = PdaTheme.Own;
        PdaMap.Begin(Config);
        AddComponent<PdaController>();
        var harmony = new Harmony(Id);
        harmony.PatchAll(typeof(Plugin).Assembly);
        HandRequests.Patch(harmony);
        LightingMods.Begin(harmony);
        Logger.LogInfo($"Loaded. Map: {PdaMap.Current}");
    }
}

internal sealed class Settings(ConfigFile c)
{
    // A letter, so it works on small keyboards without an F row and on any layout.
    public readonly ConfigEntry<KeyCode> Key = c.Bind("Keys", "PDA key", KeyCode.J, "Take the PDA out or put it away.");
    public readonly ConfigEntry<KeyCode> HandsModifier = c.Bind("Keys", "Hands modifier", KeyCode.LeftControl,
        "Hold this and press the PDA key to switch between two hands and one hand with a handgun.");
    public readonly ConfigEntry<KeyCode> TabModifier = c.Bind("Keys", "Tab modifier", KeyCode.LeftAlt,
        "Hold this and press the PDA key to switch between the map and the tasks. Needs both hands on the PDA.");
    public readonly ConfigEntry<bool> InvertScroll = c.Bind("Keys", "Invert scroll", false,
        "With both hands on the PDA the mouse wheel zooms the map and scrolls the tasks. This turns the direction around.");
    public readonly ConfigEntry<KeyCode> Up = c.Bind("Keys", "Previous task", KeyCode.UpArrow, "Needs both hands on the PDA.");
    public readonly ConfigEntry<KeyCode> Down = c.Bind("Keys", "Next task", KeyCode.DownArrow, "Needs both hands on the PDA.");
    public readonly ConfigEntry<KeyCode> Left = c.Bind("Keys", "Show map", KeyCode.LeftArrow, "Needs both hands on the PDA.");
    public readonly ConfigEntry<KeyCode> Right = c.Bind("Keys", "Show tasks", KeyCode.RightArrow, "Needs both hands on the PDA.");
    public readonly ConfigEntry<KeyCode> Select = c.Bind("Keys", "Unfold task", KeyCode.Return, "Shows or hides the description and progress of the picked task.");
    public readonly ConfigEntry<KeyCode> ChangeBattery = c.Bind("Keys", "Change battery", KeyCode.R,
        "Needs both hands on the PDA. Puts the fullest battery from your pockets or rig into it. Only for the real item with batteries. With one hand, this key still reloads the handgun.");
    public readonly ConfigEntry<KeyCode> LookOver = c.Bind("Keys", "Look the PDA over", KeyCode.L, "Needs both hands on the PDA. Turns it over to show its back, and turns it back when pressed again.");
    public readonly ConfigEntry<KeyCode> Dimmer = c.Bind("Keys", "Screen darker", KeyCode.Minus, "Works while the PDA is out, with one or two hands. Hold it to go on.");
    public readonly ConfigEntry<KeyCode> Brighter = c.Bind("Keys", "Screen brighter", KeyCode.Equals, "Works while the PDA is out, with one or two hands. Hold it to go on.");
    public readonly ConfigEntry<float> Brightness = c.Bind("Screen", "PDA screen brightness", 1f,
        new ConfigDescription("1 is normal. The brightness keys change this too.", new AcceptableValueRange<float>(ScreenLight.Least, ScreenLight.Most)));
    public readonly ConfigEntry<bool> ShowTasks = c.Bind("Screen", "Show Tasks tab", true, "Off: the PDA has no Tasks tab.");
    public readonly ConfigEntry<bool> ShowNotices = c.Bind("Screen", "Show Notifications tab", true, "Off: the PDA has no Notifications tab.");
    public readonly ConfigEntry<bool> ShowStats = c.Bind("Screen", "Show Stats tab", true, "Off: the PDA has no Stats tab.");
    public readonly ConfigEntry<bool> ShowSettings = c.Bind("Screen", "Show Settings tab", true, "Off: the PDA has no Settings tab. This menu still has all of them.");
    public readonly ConfigEntry<PdaTheme> Theme = c.Bind("Look", "Theme", PdaTheme.Standard, "The colors of the screen. Own: the accent and the background below.");
    public readonly ConfigEntry<PdaAccent> Accent = c.Bind("Look", "Accent", PdaAccent.Teal, "The color of headings and of what is picked. Changing it sets the theme to Own.");
    public readonly ConfigEntry<PdaTone> Tone = c.Bind("Look", "Background", PdaTone.Charcoal, "The dark colors of the screen. Changing it sets the theme to Own.");
    public readonly ConfigEntry<PdaCase> Case = c.Bind("Look", "Case paint", PdaCase.Standard, "The paint of the device itself.");
    public readonly ConfigEntry<bool> Lines = c.Bind("Look", "Screen lines", false, "The faint rows of an older display.");
    private readonly ConfigEntry<bool> _tasksHere = c.Bind("Tasks", "Show tasks for this map", true, "On the PDA: up from the first task, then the select key."),
        _tasksAny = c.Bind("Tasks", "Show tasks for any map", true, "On the PDA: up from the first task, then the select key."),
        _tasksOther = c.Bind("Tasks", "Show tasks for other maps", true, "On the PDA: up from the first task, then the select key.");
    public ShownTasks ShownTasks => new(_tasksHere.Value, _tasksAny.Value, _tasksOther.Value);
    public void Flip(TaskPlace place)
    {
        ConfigEntry<bool> entry = place switch { TaskPlace.Here => _tasksHere, TaskPlace.Any => _tasksAny, _ => _tasksOther };
        entry.Value = !entry.Value;
    }
    public readonly ConfigEntry<bool> CanSprint = c.Bind("Sprinting", "Sprint with the PDA out", true, "Off: you cannot sprint until the PDA is away again.");
    public readonly ConfigEntry<bool> LowerInSprint = c.Bind("Sprinting", "Lower the PDA while sprinting", true,
        "On: the PDA goes down to the chest while you sprint. Off: it stays up where you can read it.");
    public readonly ConfigEntry<float> Speed = c.Bind("Handling", "Take out and put away speed", 1f,
        new ConfigDescription("1 is normal, 2 is twice as fast.", new AcceptableValueRange<float>(0.7f, 2f)));
    public readonly ConfigEntry<float> Sway = c.Bind("Handling", "Sway", 1f,
        new ConfigDescription("How much the PDA moves with your steps, turns, jumps and breath. 1 is normal, 0 is none.", new AcceptableValueRange<float>(0f, 2f)));
    public readonly ConfigEntry<bool> Weather = c.Bind("Weather", "Rain and snow", true, "Drops and snow land on the PDA when you stand under the open sky.");
    public readonly ConfigEntry<bool> Wipe = c.Bind("Weather", "Wipe the screen", true, "In rain and snow the right hand wipes the screen when it gets hard to read and you are not using the PDA. Only with both hands on it.");
    public readonly ConfigEntry<bool> AutoBrightness = c.Bind("Screen", "Automatic brightness", true, "The screen follows the light around you: brighter in the sun, dimmer inside and at night. The brightness you pick still counts on top.");
    public readonly ConfigEntry<PdaMapFrom> MapFrom = c.Bind("Map", "Map from", PdaMapFrom.DynamicMaps, "Which mod the map on the PDA comes from. Satellite needs the Satellite mod by Fums. When the chosen one is missing or does not work, the other one is used.");
    public readonly ConfigEntry<bool> MapColours = c.Bind("Look", "Map in theme colors", false, "Draws the map on the PDA in the colors of the theme. Your own map screen always keeps the map's own colors.");
    public readonly ConfigEntry<bool> Idle = c.Bind("Handling", "Idle movement", true, "Small movements of the hands while you stand and read. Sway sets how strong they are.");
    public readonly ConfigEntry<float> Distance = c.Bind("Handling", "Holding distance", 1f,
        new ConfigDescription("How far from your eyes you hold the PDA. 1 is normal, less is closer and larger. Aiming does not change.", new AcceptableValueRange<float>(0.85f, 1.15f)));
    public readonly ConfigEntry<float> Volume = c.Bind("Sound", "PDA volume", 1f,
        new ConfigDescription("Volume of the PDA and pouch sounds. 0 is off.", new AcceptableValueRange<float>(0f, 1f)));

    public const string Original = "Original", RealItem = "Real item";
    public readonly ConfigEntry<string> PdaType = c.Bind("Realism", "PDA type", RealItem,
        new ConfigDescription("Real item: you buy the PDA from Prapor and carry it in a special slot, a pocket or the rig. That needs the server part of this mod. " +
            "Original: no item and no batteries, you always have the PDA.", new AcceptableValueList<string>(Original, RealItem), At(100)));
    public readonly ConfigEntry<string> ServerPart = c.Bind("Realism", "Server part", Unknown,
        new ConfigDescription("Whether the server part of this mod was found. Without it the PDA works as Original.", null, At(99, readOnly: true)));
    public readonly ConfigEntry<bool> NeedsBatteries = c.Bind("Realism", "Needs batteries", true,
        new ConfigDescription("Only for the real item. On: the PDA runs on one battery, which you put inside it. It is used up only while the screen is on.", null, At(98)));
    public readonly IReadOnlyDictionary<string, (ConfigEntry<bool> Accepted, ConfigEntry<float> Minutes)> Battery = Batteries.All.Select((b, i) => (b.Template,
        c.Bind("Realism", $"{b.Name} - accepted", true, new ConfigDescription($"Off: the PDA does not run on this battery. One that is already inside stays there with its charge.", null, At(90 - 2 * i))),
        c.Bind("Realism", $"{b.Name} - minutes", (float)b.Minutes, new ConfigDescription("How long a full one keeps the screen on. A change keeps the percentage.",
            new AcceptableValueRange<float>(Batteries.LeastMinutes, Batteries.MostMinutes), At(89 - 2 * i))))).ToDictionary(b => b.Template, b => (b.Item2, b.Item3));
    public readonly ConfigEntry<bool> StartScreen = c.Bind("Realism", "Start-up screen", true,
        new ConfigDescription("Only with batteries. On: the PDA starts slowly the first time in a raid and after a battery change.", null, At(50)));
    public bool IsRealItem => PdaType.Value == RealItem;

    public const string Unknown = "Checked once you are in the menu", Found = "Installed", Missing = "Not installed: the PDA works as Original";

    private static ConfigurationManagerAttributes At(int order, bool readOnly = false) => new() { Order = order, ReadOnly = readOnly };

    public bool Shows(PdaPage page) => page switch { PdaPage.Tasks => ShowTasks.Value, PdaPage.Notices => ShowNotices.Value, PdaPage.Stats => ShowStats.Value, PdaPage.Settings => ShowSettings.Value, _ => true };

    public PageColours Colours => Themes.Page(Theme.Value, Accent.Value, Tone.Value);

    /// <summary>What the PDA's own settings page offers. The F12 menu has the same ones, and the keys too.</summary>
    public IReadOnlyList<PdaOption> Page()
    {
        static PdaOption Switch(string section, string name, ConfigEntry<bool> e) => PdaOption.Switch(section, name, () => e.Value, on => e.Value = on);
        static PdaOption Number(string section, string name, ConfigEntry<float> e, float least, float most, float step) => PdaOption.Number(section, name, least, most, step, () => e.Value, v => e.Value = v);
        static PdaOption Choice<T>(string section, string name, ConfigEntry<T> e, Func<T, string>? text = null) where T : struct, Enum => PdaOption.Choice(section, name, () => e.Value, v => e.Value = v, text);
        const string look = "Look", screen = "Screen", hold = "Handling", sound = "Sound", map = "Map";
        PageColours Own() => Themes.Page(PdaTheme.Own, Accent.Value, Tone.Value);
        return
        [
            Choice(look, "Theme", Theme, Themes.Name).Shown(() => [Colours.Ink, Colours.Raised, Colours.Text, Colours.Brass]),
            Choice(look, "Accent", Accent).Shown(() => [Own().Brass]), Choice(look, "Background", Tone).Shown(() => [Own().Ink, Own().Raised, Own().Edge]),
            Choice(look, "Case paint", Case), Switch(look, "Screen lines", Lines),
            Choice(map, "Map from", MapFrom, m => m == PdaMapFrom.DynamicMaps ? "Dynamic Maps" : "Satellite"), .. PdaMap.Options(map), Switch(map, "Map in theme colors", MapColours),
            Number(screen, "Brightness", Brightness, ScreenLight.Least, ScreenLight.Most, 0.1f), Switch(screen, "Automatic brightness", AutoBrightness), Switch(screen, "Tasks tab", ShowTasks), Switch(screen, "Notifications tab", ShowNotices), Switch(screen, "Stats tab", ShowStats),
            Number(hold, "Holding distance", Distance, 0.85f, 1.15f, 0.05f), Number(hold, "Sway", Sway, 0f, 2f, 0.1f), Number(hold, "Take out and put away speed", Speed, 0.7f, 2f, 0.1f),
            Switch(hold, "Sprint with the PDA out", CanSprint), Switch(hold, "Lower it while sprinting", LowerInSprint), Switch(hold, "Invert mouse wheel", InvertScroll),
            Number(sound, "Volume", Volume, 0f, 1f, 0.1f),
        ];
    }
}

/// <summary>The settings menu looks for a class with this name and these fields.</summary>
internal sealed class ConfigurationManagerAttributes
{
    public int? Order;
    public bool? ReadOnly;
}
