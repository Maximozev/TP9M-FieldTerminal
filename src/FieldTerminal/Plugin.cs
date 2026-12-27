using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using FieldTerminal.Core;
using HarmonyLib;
using UnityEngine;

namespace FieldTerminal;

[BepInPlugin(Id, "Maximozev-FieldTerminal", "0.9.6")]
[BepInDependency(DynamicMapsId, BepInDependency.DependencyFlags.SoftDependency)]
public sealed class Plugin : BasePlugin
{
    public const string Id = "com.maximozev.fieldterminal";
    public const string DynamicMapsId = "com.mpstark.dynamicmaps";

    internal static ManualLogSource Logger = null!;
    internal static Settings Settings = null!;
    internal static bool HasDynamicMaps;

    public override void Load()
    {
        Logger = Log;
        Settings = new Settings(Config);
        HasDynamicMaps = IL2CPPChainloader.Instance.Plugins.ContainsKey(DynamicMapsId);
        AddComponent<PdaController>();
        var harmony = new Harmony(Id);
        harmony.PatchAll(typeof(Plugin).Assembly);
        HandRequests.Patch(harmony);
        Logger.LogInfo($"Loaded. Dynamic Maps found: {HasDynamicMaps}");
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
    public readonly ConfigEntry<KeyCode> Dimmer = c.Bind("Keys", "Screen darker", KeyCode.Minus, "Works while the PDA is out, with one or two hands. Hold it to go on.");
    public readonly ConfigEntry<KeyCode> Brighter = c.Bind("Keys", "Screen brighter", KeyCode.Equals, "Works while the PDA is out, with one or two hands. Hold it to go on.");
    public readonly ConfigEntry<float> Brightness = c.Bind("Screen", "PDA screen brightness", 1f,
        new ConfigDescription("1 is normal. The brightness keys change this too.", new AcceptableValueRange<float>(ScreenLight.Least, ScreenLight.Most)));
    public readonly ConfigEntry<bool> ShowNotices = c.Bind("Screen", "Show Notifications tab", true, "Off: the PDA has no Notifications tab.");
    public readonly ConfigEntry<bool> ShowStats = c.Bind("Screen", "Show Stats tab", true, "Off: the PDA has no Stats tab.");
    public readonly ConfigEntry<bool> CanSprint = c.Bind("Sprinting", "Sprint with the PDA out", true, "Off: you cannot sprint until the PDA is away again.");
    public readonly ConfigEntry<bool> LowerInSprint = c.Bind("Sprinting", "Lower the PDA while sprinting", true,
        "On: the PDA goes down to the chest while you sprint. Off: it stays up where you can read it.");
    public readonly ConfigEntry<float> Speed = c.Bind("Handling", "Take out and put away speed", 1f,
        new ConfigDescription("1 is normal, 2 is twice as fast.", new AcceptableValueRange<float>(0.7f, 2f)));
    public readonly ConfigEntry<float> Sway = c.Bind("Handling", "Sway", 1f,
        new ConfigDescription("How much the PDA moves with your steps and breath. 1 is normal, 0 is none.", new AcceptableValueRange<float>(0f, 2f)));
    public readonly ConfigEntry<float> Distance = c.Bind("Handling", "Holding distance", 1f,
        new ConfigDescription("How far from your eyes you hold the PDA. 1 is normal, less is closer and larger. Aiming does not change.", new AcceptableValueRange<float>(0.85f, 1.15f)));
    public readonly ConfigEntry<float> Volume = c.Bind("Sound", "PDA volume", 1f,
        new ConfigDescription("Volume of the PDA and pouch sounds. 0 is off.", new AcceptableValueRange<float>(0f, 1f)));

    public bool Shows(PdaPage page) => page switch { PdaPage.Notices => ShowNotices.Value, PdaPage.Stats => ShowStats.Value, _ => true };
}
