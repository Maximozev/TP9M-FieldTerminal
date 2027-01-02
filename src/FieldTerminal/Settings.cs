using BepInEx.Configuration;
using FieldTerminal.Core;
using UnityEngine;

namespace FieldTerminal;

/// <summary>Every setting. BepInEx keeps them in BepInEx/config/com.maximozev.fieldterminal.cfg.</summary>
internal sealed class Settings(ConfigFile c)
{
    private float _saveAt = -1f;

    // What the F12 menu shows. Everything stays in the settings file, whatever it is.
    /// <summary>For everybody. Its place is in Arrange.</summary>
    private static ConfigDescription Shown(string text, AcceptableValueBase? range = null) => new(text, range, new ConfigurationManagerAttributes());
    /// <summary>Fine tuning: only with the menu's advanced settings.</summary>
    private static ConfigDescription Tuning(string text, AcceptableValueBase? range = null) => new(text, range, new ConfigurationManagerAttributes { IsAdvanced = true });
    /// <summary>Not in the menu: the PDA has it on its own pages, where the player sees what it does. Never for a key, those are only here.</summary>
    internal static ConfigDescription Inside(string text, AcceptableValueBase? range = null) => new(text, range, new ConfigurationManagerAttributes { Browsable = false });

    private static ConfigFile? _nowhere;
    /// <summary>For what only dev builds have: testing tools, and what belongs to the games and the firmware on USB drives. A release has none, so these settings are in no menu and not in the file. What a dev build wrote there stays as it is.</summary>
    private static ConfigFile OfDrives(ConfigFile c) => DriveUpdates.AreIn ? c : _nowhere ??= new ConfigFile(Path.Combine(BepInEx.Paths.CachePath, "TP9M-FieldTerminal.none"), false) { SaveOnConfigSet = false };

    /// <summary>
    /// The TP-9M2 had three other names before dev build 51, also in the names of its settings. What a player chose under the old names is read under the new ones.
    /// To be called before the settings are made.
    /// </summary>
    public static void KeepOldNames(ConfigFile file)
    {
        try
        {
            if (HarmonyLib.AccessTools.Property(typeof(ConfigFile), "OrphanedEntries")?.GetValue(file) is not Dictionary<ConfigDefinition, string> unread) return;
            foreach (string name in new[] { "PDA-7M2", "PDA-7M v2", "TP-9M v2" })    // the latest one first: it counts when a file has more
            foreach (ConfigDefinition old in unread.Keys.Where(k => k.Key.EndsWith(name, StringComparison.Ordinal)).ToArray())
            {
                var now = new ConfigDefinition(old.Section, old.Key.Replace(name, "TP-9M2"));
                if (!unread.ContainsKey(now)) unread[now] = unread[old];
                unread.Remove(old);
            }
        }
        catch (Exception e) { Plugin.Logger.LogWarning($"The settings of the TP-9M2 could not be taken over from their old names: {e.Message}"); }
    }

    /// <summary>
    /// The file is written once, shortly after the last change: pulling a slider would write it at every step. If it
    /// cannot be written, for example because it is open elsewhere, the choice still counts and is tried again.
    /// </summary>
    public void KeepSaved()
    {
        c.SaveOnConfigSet = false;
        c.SettingChanged += (_, e) =>
        {
            _saveAt = Time.unscaledTime + 0.5f;
            ConfigEntryBase set = e.ChangedSetting;
            // A colour picked while a theme is on would otherwise change nothing.
            if (Theme.Value != PdaTheme.Own && (set == Accent || set == Tone)) Theme.Value = PdaTheme.Own;
            if (Shade.Value != PdaShade.Own && (set == SecondAccent || set == SecondTone)) Shade.Value = PdaShade.Own;
            ActionLog.Goes($"setting {set.Definition.Section} / {set.Definition.Key} changed", () => $"{set.BoxedValue}");
        };
    }

    private Task? _saving;

    public void Save(bool now = false)
    {
        // On another thread: the disk can take longer than a frame may. At the end there is no other frame, so it is waited for.
        if (_saving != null)
        {
            if (!now && !_saving.IsCompleted) return;
            Saved(_saving.GetAwaiter().GetResult);
            _saving = null;
        }
        if (_saveAt < 0f || !now && Time.unscaledTime < _saveAt) return;
        _saveAt = -1f; // what is changed meanwhile sets it again
        if (now) Saved(c.Save);
        else _saving = Task.Run(c.Save);
    }

    private void Saved(Action done)
    {
        try
        {
            done();
            ActionLog.Did("settings saved");
        }
        catch (Exception e)
        {
            _saveAt = Time.unscaledTime + 10f;
            Plugin.Logger.LogWarning($"The settings could not be saved yet: {e.Message}");
        }
    }

    /// <summary>The colours of the screen now.</summary>
    public PageColours Colours => Themes.IsV2(Style) ? Themes.Page(SecondLook.Value, Shade.Value, SecondAccent.Value, SecondTone.Value) : Themes.Page(Style, Theme.Value, Accent.Value, Tone.Value);

    /// <summary>The device that is out, or lies ready. The two have different themes.</summary>
    public PdaUnit Unit = PdaUnit.FieldPda;
    public PdaStyle Style => Themes.Style(Unit, Interface.Value, SecondLook.Value);
    /// <summary>The apps have a colour each. Else they have those of the theme.</summary>
    public bool ColoursApps => Themes.IsV2(Style) ? Style == PdaStyle.Slate && Shade.Value is PdaShade.Own or PdaShade.Original : Theme.Value is PdaTheme.Own or PdaTheme.Original;
    /// <summary>Which colours are chosen, as one number for both devices: tells whether it is another choice than before.</summary>
    public int ColourChoice => Themes.IsV2(Style) ? 100 + (int)Shade.Value : (int)Theme.Value;

    /// <summary>The colours chosen for the interface that is on: each one keeps its own.</summary>
    public ConfigEntry<PdaTheme> Theme => Interface.Value switch { PdaInterface.Handheld => HandheldColours, PdaInterface.Field => FieldColours, _ => ZoneColours };
    /// <summary>The same for the themes of the TP-9M2.</summary>
    public ConfigEntry<PdaShade> Shade => SecondLook.Value switch { PdaSystem.Slate => SlateColours, PdaSystem.Console => ConsoleColours, _ => CommandColours };
    /// <summary>What the case of this device is made of. Each of the two PDAs has its own.</summary>
    public ConfigEntry<PdaCase> CaseOf(PdaUnit unit) => unit == PdaUnit.RuggedTablet ? SecondCase : Case;

    /// <summary>Changes when a key that the screen names is changed.</summary>
    public int KeyState => HashCode.Combine(HandsModifier.Value, Key.Value, Select.Value, Look.Value, HashCode.Combine(Up.Value, Down.Value, Left.Value, Right.Value, Wheel.Value, WheelModifier.Value, Torch.Value, HashCode.Combine(ChangeBattery.Value, UsesPointer.Value, HasTorch.Value, Ping.Value)));

    public readonly ConfigEntry<KeyCode> Inspect = c.Bind("Keys", "Inspect", KeyCode.L, Shown("Look the PDA over from all sides. Again, or any other key of the PDA, stops it. Needs both hands on the PDA. With the left Alt key and SMOKER installed: a look at the cigarette in the lips instead."));
    public readonly ConfigEntry<bool> Glance = c.Bind("Screen", "Quick look while the key is held", true, Shown("Hold the PDA key and the PDA comes up in your left hand, with your gun in the right one, also a rifle. It goes away when you let go of the key, aim or fire. A short press takes it out as before."));
    public readonly ConfigEntry<float> High = c.Bind("Screen", "Height", 0.25f,
        Inside("How high both hands hold the PDA. 0 is low, 1 is high.", new AcceptableValueRange<float>(0f, 1f)));
    public readonly ConfigEntry<float> Motion = c.Bind("Screen", "Motion", 0.7f,
        Inside("How much the PDA and the arms move when you walk, run, turn, jump and crouch. 1 is normal, 0 is off.", new AcceptableValueRange<float>(0f, 2f)));

    public readonly ConfigEntry<bool> Idle = c.Bind("Screen", "Idle movement", true, Inside("Small shifts of the hands while you read. Motion sets how strong they are."));
    public readonly ConfigEntry<bool> Weather = c.Bind("Weather", "Rain and snow", true, Shown("Drops and snowflakes land on the PDA when you stand under the open sky."));
    public readonly ConfigEntry<float> WeatherAmount = c.Bind("Weather", "Weather amount", 1f,
        Inside("How quickly rain and snow gather on the PDA. 1 is normal, 2 is twice as much.", new AcceptableValueRange<float>(0.5f, 2f)));
    public readonly ConfigEntry<bool> WipeAlone = c.Bind("Weather", "Automatically wipe screen", true, Shown("With both hands on the PDA, the right one wipes the glass when it gets hard to read and you are not using it."));
    public readonly ConfigEntry<float> WipeAt = c.Bind("Weather", "Wipe at", WipeMotion.UsualAt,
        Inside("How much of the glass is covered before it is wiped by itself. 0.1: after the first drops. 1: only when nothing can be read any more.", new AcceptableValueRange<float>(0.1f, 1f)));
    public readonly ConfigEntry<float> WipePause = c.Bind("Weather", "Seconds between wipes", WipeMotion.UsualPause,
        Inside("At least this long passes before it is wiped by itself again. The wipe key always works.", new AcceptableValueRange<float>(5f, 120f)));

    // A letter, so it works on small keyboards without an F row and on any layout.
    public readonly ConfigEntry<KeyCode> Key = c.Bind("Keys", "PDA key", KeyCode.J, Shown("Take the PDA out or put it away."));
    public readonly ConfigEntry<bool> TabCloses = c.Bind("Keys", "Inventory key closes the PDA", true,
        Inside("The game's inventory key (Tab) goes back one step on the PDA, also out of the camera, and puts it away from the main screen. Off: it only goes back."));
    public readonly ConfigEntry<bool> KeepsPistol = c.Bind("Screen", "Pistol stays out with the PDA", true, Shown("On: with a pistol in your hand the PDA comes up beside it, in your left hand. Off: the pistol goes away and you hold the PDA in both hands. The pistol comes back afterwards."));
    public readonly ConfigEntry<bool> Pinging = c.Bind("Map", "Marks on the map", true, Inside("Mark places on the map with the key for it. In a FIKA raid your friends see your mark on their PDA and you see theirs. Off: you see none, and hear of none."));
    public readonly ConfigEntry<KeyCode> Ping = c.Bind("Keys", "Mark a place", KeyCode.RightShift, Shown("Marks the place that you look at on the map, or the one under the PDA's pointer. Hold it to take your mark away. With FIKA your friends see it on their PDA. Works with one hand on the PDA too."));
    public readonly ConfigEntry<KeyCode> Wipe = c.Bind("Keys", "Wipe the screen", KeyCode.None, Shown("Wipes rain and snow off the glass. Without a key it only happens by itself, see Automatically wipe screen."));
    public readonly ConfigEntry<KeyCode> HandsModifier = c.Bind("Keys", "Hands modifier", KeyCode.LeftControl,
        Shown("Hold this and press the PDA key to switch between two hands and one hand with a handgun."));
    public readonly ConfigEntry<KeyCode> TabModifier = c.Bind("Keys", "Tab modifier", KeyCode.LeftAlt,
        Tuning("Hold this and press the PDA key for the next page. In the settings, with the keys for up and down: the next group or the one before. Needs both hands on the PDA."));
    public readonly ConfigEntry<bool> InvertScroll = c.Bind("Keys", "Invert scroll", false,
        Inside("Turns the direction around in which the mouse wheel zooms the map and scrolls the lists."));
    public readonly ConfigEntry<PdaWheel> Wheel = c.Bind("Mouse", "Wheel", PdaWheel.Page,
        Shown("What the mouse wheel does with both hands on the PDA. Distance: brings it closer to your eyes or further away. Page: zooms the map and scrolls the lists. With the wheel key held it does the other one."));
    public readonly ConfigEntry<KeyCode> WheelModifier = c.Bind("Mouse", "Wheel key", KeyCode.LeftAlt, Tuning("Hold this and the wheel does the other thing. None: it only does what is chosen."));
    public readonly ConfigEntry<bool> InvertDistance = c.Bind("Mouse", "Invert distance", false, Inside("Off: wheel up brings the PDA closer. On: wheel down does."));
    public readonly ConfigEntry<float> WheelStep = c.Bind("Mouse", "Distance step", 0.2f,
        Inside("How far one notch of the wheel moves the PDA. 0.2 is five notches from far to close.", new AcceptableValueRange<float>(0.05f, 1f)));
    public readonly ConfigEntry<float> Distance = c.Bind("Screen", "Closeness", 0f,
        Inside("How close both hands hold the PDA to your eyes. 0 is the usual distance, 1 fills the view. The wheel changes this too, and it is remembered.", new AcceptableValueRange<float>(0f, 1f)));
    public readonly ConfigEntry<bool> UsesPointer = c.Bind("Mouse", "Use the mouse on the PDA", false, Shown("On: with both hands on the PDA the mouse moves a pointer on its screen, and you only turn while you hold the look key. Off: the mouse turns you as always, and the PDA is used with its keys and the wheel."));
    public readonly ConfigEntry<KeyCode> Look = c.Bind("Mouse", "Look around", KeyCode.Mouse1, Shown("Hold this to turn the view while the mouse is on the PDA. The pointer waits where it is."));
    public readonly ConfigEntry<KeyCode> PointerKey = c.Bind("Mouse", "Mouse on or off", KeyCode.Mouse2, Shown("Switches the mouse on the PDA on and off, the same as Use the mouse on the PDA. Needs both hands on the PDA, with its screen on."));
    public readonly ConfigEntry<PdaPointer> PointerShape = c.Bind("Mouse", "Cursor", PdaPointer.Arrow, Inside("What the mouse pointer on the PDA looks like."));
    public readonly ConfigEntry<float> PointerSize = c.Bind("Mouse", "Cursor size", 1f, Inside("1 is normal.", new AcceptableValueRange<float>(0.6f, 2f)));
    public readonly ConfigEntry<PdaPointerColour> PointerColour = c.Bind("Mouse", "Cursor colour", PdaPointerColour.Light, Inside("Theme: the accent colour of the screen."));
    /// <summary>The pointer as it is chosen.</summary>
    public PagePointer Pointer => new(PointerShape.Value, PointerSize.Value, PointerColour.Value);
    public readonly ConfigEntry<bool> LayersList = c.Bind("Map", "Layers list", true, Inside("On: the keys up and down open a list on the map, to choose what is shown on it. Off: they do nothing there, and the same choices are on the PDA's settings page."));
    public readonly ConfigEntry<bool> MapButtons = c.Bind("Mouse", "Map buttons", true, Inside("Buttons on the map to move and zoom it with the mouse."));
    public readonly ConfigEntry<KeyCode> Up = c.Bind("Keys", "Previous task", KeyCode.UpArrow, Tuning("Goes up in lists. On the map: opens the list of layers. In the camera: zooms in. Works with the pistol up too."));
    public readonly ConfigEntry<KeyCode> Down = c.Bind("Keys", "Next task", KeyCode.DownArrow, Tuning("Goes down in lists. On the map: opens the list of layers. In the camera: zooms out. Works with the pistol up too."));
    public readonly ConfigEntry<KeyCode> Left = c.Bind("Keys", "Show map", KeyCode.LeftArrow, Tuning("The page before. Works with the pistol up too."));
    public readonly ConfigEntry<KeyCode> Right = c.Bind("Keys", "Show tasks", KeyCode.RightArrow, Tuning("The next page. Works with the pistol up too."));
    public readonly ConfigEntry<KeyCode> LevelUp = c.Bind("Keys", "Map level up", KeyCode.PageUp, Shown("Shows the next higher floor on the map. The key that picks things, Enter, goes back to the one you are on. Works with the pistol up too."));
    public readonly ConfigEntry<KeyCode> LevelDown = c.Bind("Keys", "Map level down", KeyCode.PageDown, Shown("Shows the next lower floor on the map. Works with the pistol up too."));
    public readonly ConfigEntry<KeyCode> Select = c.Bind("Keys", "Unfold task", KeyCode.Return, Tuning("Shows or hides the description and progress of the picked task. On the map: back to where you are, after it has been moved."));
    public readonly ConfigEntry<KeyCode> Dimmer = c.Bind("Keys", "Screen darker", KeyCode.Minus, Tuning("Works while the PDA is out, with one or two hands. Hold it to go on."));
    public readonly ConfigEntry<KeyCode> Brighter = c.Bind("Keys", "Screen brighter", KeyCode.Equals, Tuning("Works while the PDA is out, with one or two hands. Hold it to go on."));
    public readonly ConfigEntry<float> Brightness = c.Bind("Screen", "PDA screen brightness", 1f,
        Inside("1 is normal. The brightness keys change this too.", new AcceptableValueRange<float>(ScreenLight.Least, ScreenLight.Most)));
    public readonly ConfigEntry<bool> AutoBrightness = c.Bind("Screen", "Automatic brightness", true, Inside("The screen follows the light around you: brighter in the sun, dimmer inside and at night. The brightness you pick still counts on top."));
    public readonly ConfigEntry<bool> ShowTasks = c.Bind("Screen", "Show Tasks tab", true, Inside("Off: the PDA has no Tasks page."));
    public readonly ConfigEntry<bool> ShowDiary = c.Bind("Screen", "Show Diary tab", true, Inside("Off: the PDA has no Diary page, and no signal when something new is in it."));
    public readonly ConfigEntry<bool> ShowStats = c.Bind("Screen", "Show Stats tab", true, Inside("Off: the PDA has no Stats page."));
    public readonly ConfigEntry<bool> ShowSettings = c.Bind("Screen", "Show Settings tab", true, Shown("The Apps tab, with the settings in it. Most settings are only there. Off: the PDA has neither. To get it back, switch this on here."));
    /// <summary>The best points, the speed and the walls, see SnakeApp.</summary>
    public readonly ConfigEntry<string> Snake = OfDrives(c).Bind("Apps", "Snake", "", Inside("Your best score in Snake, and how you play it."));
    /// <summary>The best points, the speed and the shadow, see BlocksApp.</summary>
    public readonly ConfigEntry<string> Blocks = OfDrives(c).Bind("Apps", "Falling Blocks", "", Inside("Your best score in Falling Blocks, and how you play it."));
    /// <summary>The apps and their order, see AppBoard.</summary>
    public readonly ConfigEntry<string> AppLayout = c.Bind("Apps", "Layout", AppNames.Usual, Inside("Which apps the PDA shows, and in which order. You arrange them on the PDA itself."));
    public readonly ConfigEntry<PdaAppSize> AppSize = c.Bind("Apps", "Size of the apps", PdaAppSize.Automatic, Inside("How large the apps are. Automatic: they get smaller when you have more than fit on the page."));
    public readonly ConfigEntry<bool> CompactSettings = c.Bind("Apps", "Compact settings", false, Inside("Lower lines on the settings pages, so that more of them fit."));
    public readonly ConfigEntry<bool> Others = c.Bind("Screen", "PDAs of other players", true, Shown("Only with FIKA. On: you see the PDA in the hands of the other players while they have it out, and its light. Off: they stand there as if they held a knife."));
    public bool Shows(PdaPage page) => page switch { PdaPage.Tasks => ShowTasks.Value, PdaPage.Notices => ShowDiary.Value, PdaPage.Stats => ShowStats.Value, PdaPage.Settings => ShowSettings.Value, _ => true };
    /// <summary>Changes when a page is switched on or off.</summary>
    public int ShownPages => (ShowTasks.Value ? 1 : 0) | (ShowDiary.Value ? 2 : 0) | (ShowStats.Value ? 4 : 0) | (ShowSettings.Value ? 8 : 0);
    public readonly ConfigEntry<bool> CanSprint = c.Bind("Sprinting", "Sprint with the PDA out", true, Shown("Off: you cannot sprint until the PDA is away again."));
    public readonly ConfigEntry<bool> LowerInSprint = c.Bind("Sprinting", "Lower the PDA while sprinting", true, Shown("On: you run with the PDA in your left hand and swing your arms, and with a pistol out it goes down. Off: it stays up where you can read it."));
    public readonly ConfigEntry<float> Speed = c.Bind("Screen", "Take out and put away speed", 1f, Inside("1 is normal, 2 is twice as fast.", new AcceptableValueRange<float>(0.7f, 2f)));
    public readonly ConfigEntry<PdaStart> OpenOn = c.Bind("Screen", "Open on", PdaStart.LastPage, Inside("The page the PDA shows when it is taken out."));
    public readonly ConfigEntry<bool> LongClock = c.Bind("Screen", "24 hour clock", true, Inside("Off: 2:07 PM instead of 14:07."));
    public readonly ConfigEntry<bool> Hints = c.Bind("Screen", "Key hints", true, Inside("The keys that work right now, at the bottom of the screen."));
    public readonly ConfigEntry<float> Reflections = c.Bind("Screen", "Reflections", 1f,
        Inside("How strongly sun, lamps and torches shine on the glass. 1 is normal. 0 is off.", new AcceptableValueRange<float>(0f, 2f)));
    public readonly ConfigEntry<float> Volume = c.Bind("Sound", "PDA volume", 1f,
        Shown("Volume of the PDA and of handling it. 0 is off.", new AcceptableValueRange<float>(0f, 1f)));
    public readonly ConfigEntry<bool> KeySounds = c.Bind("Sound", "Key sounds", true, Inside("The sounds of the PDA's buttons, wheel and refusals."));
    public readonly ConfigEntry<bool> DiarySound = c.Bind("Sound", "Diary sound", true, Inside("A short signal when something new is in the diary, also while the PDA is put away."));
#if ALL_DEVICES
    public readonly ConfigEntry<PdaUnit> Device = c.Bind("Look", "Device", PdaUnit.FieldPda, Shown("The device itself. If it is out, it is put away and the new one is taken out. All of them show the same pages."));
#else
    /// <summary>The PDA that the player carries decides which device comes out. The console is shelved, see AllDevices in the project file.</summary>
    public readonly (PdaUnit Value, bool IsFixed) Device = (PdaUnit.FieldPda, true);
#endif
    public readonly ConfigEntry<PdaInterface> Interface = c.Bind("Look", "Interface", PdaInterface.Zone, Inside("How the whole screen of the first PDA looks and is laid out. The PDA restarts when you change it, and comes back to where you were."));
    public readonly ConfigEntry<PdaSystem> SecondLook = c.Bind("Look", "Interface, TP-9M2", PdaSystem.Command, Inside("How the whole screen of the TP-9M2 looks and is laid out. It has its own themes. It restarts when you change it, and comes back to where you were."));
    public readonly ConfigEntry<PdaTheme> ZoneColours = c.Bind("Look", "Theme", PdaTheme.Own, Inside("The colours of the Zone interface. Own: the accent and the background below. Original: as it was made.")),
        HandheldColours = c.Bind("Look", "Colours, Handheld", PdaTheme.Original, Inside("The colours of the Handheld interface.")),
        FieldColours = c.Bind("Look", "Colours, Field", PdaTheme.Original, Inside("The colours of the Field interface."));
    public readonly ConfigEntry<PdaAccent> Accent = c.Bind("Look", "Accent", PdaAccent.Teal, Inside("The colour of what is chosen on the screen. Changing it goes back to your own colours."));
    public readonly ConfigEntry<PdaTone> Tone = c.Bind("Look", "Background", PdaTone.Charcoal, Inside("The dark colours of the screen. Changing it goes back to your own colours."));
    public readonly ConfigEntry<PdaShade> CommandColours = c.Bind("Look", "Colours, Command", PdaShade.Original, Inside("The colours of the Command theme of the TP-9M2. Own: its accent and its background. Original: as it was made.")),
        SlateColours = c.Bind("Look", "Colours, Slate", PdaShade.Original, Inside("The colours of the Slate theme of the TP-9M2.")),
        ConsoleColours = c.Bind("Look", "Colours, Console", PdaShade.Original, Inside("The colours of the Console theme of the TP-9M2."));
    public readonly ConfigEntry<PdaAccent> SecondAccent = c.Bind("Look", "Accent, TP-9M2", PdaAccent.Amber, Inside("The colour of what is chosen on the screen of the TP-9M2. Changing it goes to your own colours."));
    public readonly ConfigEntry<PdaTone> SecondTone = c.Bind("Look", "Background, TP-9M2", PdaTone.Black, Inside("The dark colours of the screen of the TP-9M2. Changing it goes to your own colours."));
    public readonly ConfigEntry<PdaMapFrom> MapFrom = c.Bind("Map", "Map from", PdaMapFrom.DynamicMaps, Shown("Which mod the map on the PDA comes from. Automatic: Satellite when it is installed, else Dynamic Maps. You can change it during a raid. When the chosen one is missing or does not work, the other one is used."));
    public readonly ConfigEntry<bool> MapColours = c.Bind("Look", "Map in theme colours", true, Inside("Draws the map on the PDA in the colours of the theme. Off: the map's own colours. Your own map screen always keeps those."));
    public readonly ConfigEntry<PdaCase> Case = c.Bind("Look", "Case paint", PdaCase.Grey, Shown("What the case of the first PDA looks like. Gold, Silver, RoseGold, Copper, BlackChrome, Cobalt, Crimson, Jade, Violet and OilSlick are metal and mirror the light around you, the others are paint."));
    public readonly ConfigEntry<PdaCase> SecondCase = c.Bind("Look", "Case paint, TP-9M2", PdaCase.Grey, Shown("The same for the case of the TP-9M2."));
    public readonly ConfigEntry<bool> Lines = c.Bind("Look", "Screen lines", true, Inside("The faint rows of an older display."));
    public readonly ConfigEntry<float> Wear = c.Bind("Look", "Glass wear", 1f,
        Inside("Dust and finger marks that show where light falls on the glass. The more of them, the less it mirrors. 1 is normal, 0 is clean.", new AcceptableValueRange<float>(0f, 2f)));
    public readonly ConfigEntry<bool> TasksHere = c.Bind("Pages", "Tasks on this map", true, Inside("Show them on the tasks page."));
    public readonly ConfigEntry<bool> TasksAny = c.Bind("Pages", "Tasks on any map", true, Inside("Show them on the tasks page."));
    public readonly ConfigEntry<bool> TasksOther = c.Bind("Pages", "Tasks on other maps", true, Inside("Show them on the tasks page."));
    public readonly ConfigEntry<bool> DiaryObjectives = c.Bind("Pages", "Diary objectives", true, Inside("Show finished objectives in the diary."));
    public readonly ConfigEntry<bool> DiaryAchievements = c.Bind("Pages", "Diary achievements", true, Inside("Show achievements in the diary."));

    public readonly ConfigEntry<KeyCode> Torch = c.Bind("Keys", "PDA light", KeyCode.LeftBracket, Shown("Switches the light on the back of the tablets on and off. Only with the PDA in one hand and the pistol in the other."));
    public readonly ConfigEntry<bool> HasTorch = c.Bind("Light", "Light on the back", true, Shown("Off: the light for the pistol stays off and its key does nothing."));
    public readonly ConfigEntry<bool> TorchAlways = c.Bind("Light", "On with the pistol", false, Inside("The light comes on by itself when you hold the PDA and the pistol."));
    public readonly ConfigEntry<float> TorchPower = c.Bind("Light", "Light strength", 1f, Inside("1 is normal.", new AcceptableValueRange<float>(0.2f, 3f)));
    public readonly ConfigEntry<float> TorchRange = c.Bind("Light", "Light range", 16f, Inside("How far the light reaches, in metres.", new AcceptableValueRange<float>(4f, 40f)));
    public readonly ConfigEntry<float> TorchAngle = c.Bind("Light", "Light width", 70f, Inside("How wide the light is, in degrees.", new AcceptableValueRange<float>(20f, 120f)));
    public readonly ConfigEntry<float> TorchSoft = c.Bind("Light", "Light edge", 0.7f, Inside("How softly the light ends. 0 is a sharp edge.", new AcceptableValueRange<float>(0f, 1f)));
    public readonly ConfigEntry<PdaTorch> TorchColour = c.Bind("Light", "Light colour", PdaTorch.White, Inside("The colour of the light."));
    public readonly ConfigEntry<bool> TorchShadows = c.Bind("Light", "Light shadows", true, Inside("What stands in the light throws a shadow. Off is a little faster."));
    public TorchLook TorchLook => new(TorchColour.Value, TorchPower.Value, TorchRange.Value, TorchAngle.Value, TorchSoft.Value);
    public readonly ConfigEntry<KeyCode> CameraKey = c.Bind("Keys", "PDA camera", KeyCode.RightBracket, Shown("Opens and closes the camera on the back of the tablets. With both hands on the PDA the mouse aims it, the left button or the OK key takes the photo or the video, and the wheel zooms. Beside the pistol it films where you look, and gets shaky in a gunfight: the OK key starts and ends the video, and the arrow keys zoom and change to photos."));
    public readonly ConfigEntry<bool> HasCamera = c.Bind("Camera", "Camera on the back", true, Shown("Off: the key for the camera does nothing."));
    public readonly ConfigEntry<PdaPhotoSize> PhotoSize = c.Bind("Camera", "Photo size", PdaPhotoSize.Normal, Inside("Small: 1024 x 768. Normal: 1600 x 1200. Large: 2048 x 1536. They are saved in the folder PDA Photos beside the game."));
    public readonly ConfigEntry<PdaFlash> Flash = c.Bind("Camera", "Flash", PdaFlash.Off, Inside("The light on the back flashes when a photo is taken. For videos it shines all the time, as strong and in the colour that is set for the light. Automatic: only where it is dark. It can be seen by others."));
    public readonly ConfigEntry<PdaVideoSize> VideoSize = c.Bind("Camera", "Video size", PdaVideoSize.Normal, Inside("Small: 800 x 600. Normal: 1440 x 1080. Large: 1920 x 1440. Larger ones cost frames while a video is taken, and nothing otherwise."));
    public readonly ConfigEntry<PdaHeat> Heat = OfDrives(c).Bind("Camera", "Thermal picture", PdaHeat.WhiteHot, Inside("What is warm in the thermal picture: white or black. The camera has a button for it while thermal is on."));
    public readonly ConfigEntry<PdaSteady> Steady = c.Bind("Camera", "Video stabilizer", PdaSteady.Off, Inside("Keeps videos calm while you walk or your hands shake. The picture follows your view a little later. Strong: even calmer, and later. The viewfinder shows what the video will look like. Not while you film beside the pistol."));
    public readonly ConfigEntry<int> VideoRate = c.Bind("Camera", "Video frames per second", 60, Inside("How smooth videos are. The game has to run at least this fast for it. More is slower while a video is taken. They are saved with the sound of the game as MP4 files in the folder PDA Videos beside the game, and end by themselves after five minutes.", new AcceptableValueList<int>(60, 90, 120)));

    // The PDA as an item with a battery, as Maximozev made it. The names are the same as in that version, so its settings go on counting.
    public const string Original = "Original", RealItem = "Real item";
    private const string Realism = "Realism";
    public readonly ConfigEntry<KeyCode> ChangeBattery = c.Bind("Keys", "Change battery", KeyCode.R, Shown("Pressed: puts the fullest battery from your pockets, rig or backpack into the PDA. Held: shows your batteries" + (DriveUpdates.Any ? " and USB drives" : "") + ", the wheel or the arrow keys choose, letting go takes it. The old battery goes where the new one was. Needs both hands on the PDA."));
    public readonly ConfigEntry<KeyCode> StickKey = c.Bind("Keys", "USB drive", KeyCode.F3, Shown(!DriveUpdates.AreIn ? "Plugs in a USB drive with a recording. It comes out by itself when it is done, or when you press the key again. Needs both hands on the PDA." : "Plugs in a USB drive with a game or with firmware, which you buy from Mechanic, or with a recording. It comes out by itself when it is done, or when you press the key again. Needs both hands on the PDA."));
    /// <summary>Only in the file, not in the menu: Joel, 2026-12-31.</summary>
    public readonly ConfigEntry<string> PdaType = c.Bind(Realism, "PDA type", RealItem, Inside("Real item: you buy the PDA from Mechanic and carry it anywhere in your gear. That needs the server part of this mod. Original: no item and no batteries, you always have the PDA.",
        new AcceptableValueList<string>(Original, RealItem)));
    public readonly ConfigEntry<string> ServerPart = c.Bind(Realism, "Server part", Unknown, new ConfigDescription("Whether the server part of this mod was found. Without it there is no item to buy and no batteries, and you always have the PDA.", null, At(99, true)));
    public readonly ConfigEntry<bool> NeedsBatteries = c.Bind(Realism, "Needs batteries", true, new ConfigDescription("Only for the real item. On: the PDA runs on one battery, which you put inside it. It is used up only while the PDA is in front of you with its screen on.", null, At(98)));
    public readonly ConfigEntry<float> WearHours = c.Bind(Realism, "Hours until worn out", PdaCondition.UsualHours, new ConfigDescription("Only for the real item. How many hours in raids with a PDA on you it takes until that PDA is as worn as it gets. It always goes on working, and Mechanic repairs it. 0: PDAs do not wear.", new AcceptableValueRange<float>(0f, PdaCondition.MostHours), At(96)));
    public readonly ConfigEntry<bool> ScreenDamage = c.Bind(Realism, "Screen damage", true, new ConfigDescription("Only for the real item. A worn PDA gets scratches, cracks, dead pixels and dead lines on its screen. Off: the screen stays whole.", null, At(95)));
    public readonly ConfigEntry<bool> CaseDamage = c.Bind(Realism, "Case damage", true, new ConfigDescription("Only for the real item. The case of a worn PDA loses paint at its edges and gets scratches, dents, cracks and rust, and a badly worn one has lost the cover of its battery. Off: the case stays whole.", null, At(94)));
    public readonly ConfigEntry<string> ShowWear = OfDrives(c).Bind(Realism, "Show wear", PdaCondition.Real, !DriveUpdates.AreIn ? Inside("Only in dev builds.") : new ConfigDescription("Only to look at: shows both PDAs as worn as you choose here, with the screen, the case and the lost battery cover. The real condition of your PDA stays as it is. Hold the PDA while you change it. Choose \"New, 100\" and then a worn one again, and it breaks in another way each time.", new AcceptableValueList<string>(PdaCondition.Previews), At(93)));
    public readonly ConfigEntry<float> BatteryLife = c.Bind(Realism, "Battery life", 1f, new ConfigDescription("How long all batteries last. 1 is normal, 2 is twice as long, 0.5 is half as long. How long each kind lasts is in the advanced settings.", new AcceptableValueRange<float>(Batteries.LeastLife, Batteries.MostLife), At(97)));
    /// <summary>How many minutes a full one of this kind keeps the screen on, with everything the player has chosen.</summary>
    public float Lasts(string template) => Battery[Batteries.Of(template)!.Template].Minutes.Value * BatteryLife.Value;
    /// <summary>For each battery whether the PDA runs on it, and how long. Use Lasts for the latter.</summary>
    public readonly IReadOnlyDictionary<string, (ConfigEntry<bool> Accepted, ConfigEntry<float> Minutes)> Battery = Batteries.All.Select((b, i) => (b.Template,
        Accepted: c.Bind(Realism, $"{b.Name} - accepted", true, new ConfigDescription("Off: the PDA does not run on this battery. One that is already inside stays there with its charge.", null, At(90 - 2 * i, advanced: true))),
        Minutes: c.Bind(Realism, $"{b.Name} - minutes", (float)b.Minutes, new ConfigDescription("How many minutes a full one keeps the screen on, with Battery life at 1. A change keeps the percentage.", new AcceptableValueRange<float>(Batteries.LeastMinutes, Batteries.MostMinutes), At(89 - 2 * i, false, $"{b.Name} - lasts, in minutes", true)))))
        .ToDictionary(b => b.Template, b => (b.Accepted, b.Minutes));
    public readonly ConfigEntry<bool> BatteryNumber = c.Bind(Realism, "Battery percentage", false, Inside("Shows inside the battery on the screen how much is left, as a number."));
    public readonly ConfigEntry<PdaBatteryColours> BatteryColours = c.Bind(Realism, "Battery colours", PdaBatteryColours.Theme, Inside("How the battery on the screen changes while it is used up. Theme: from the colour of your theme to amber and red. GreenToRed: like a phone. Plain: the colour of the text, red when it is nearly empty."));
    public readonly ConfigEntry<bool> StartScreen = c.Bind(Realism, "Start-up screen", true, new ConfigDescription("Only with batteries. On: the PDA starts slowly the first time in a raid and after a battery change.", null, At(92)));
    public readonly ConfigEntry<float> StartSeconds = c.Bind(Realism, "Start-up time", Reboot.UsualStart, new ConfigDescription("How many seconds the start-up screen takes. Lower is quicker, 0 is at once. Only with the start-up screen on.", new AcceptableValueRange<float>(Reboot.LeastStart, Reboot.MostStart), At(91, advanced: true)));
    /// <summary>The PDA used last, its template and its own ID: that one comes out again when several are carried.</summary>
    public readonly ConfigEntry<string> LastPda = c.Bind(Realism, "Last used", "", new ConfigDescription("Kept by the mod. The PDA you used last comes out again when you carry several.", null, new ConfigurationManagerAttributes { Browsable = false }));
    /// <summary>Which PDA has which updates, see the class of the same name.</summary>
    public readonly ConfigEntry<string> SpentDrives = OfDrives(c).Bind(Realism, "Used USB drives", "", Inside("Kept by the mod. The USB drives that are used up, so that none comes back when a raid is not saved."));
    public readonly ConfigEntry<string> Updates = OfDrives(c).Bind(Realism, "Installed updates", "", new ConfigDescription("Kept by the mod. Which of your PDAs has which update from a USB drive.", null, new ConfigurationManagerAttributes { Browsable = false }));
    /// <summary>The same for the recordings from USB drives, see Recordings.</summary>
    public readonly ConfigEntry<string> Recordings = c.Bind(Realism, "Kept recordings", "", new ConfigDescription("Kept by the mod. Which of your PDAs has which recording from a USB drive.", null, new ConfigurationManagerAttributes { Browsable = false }));
    public readonly ConfigEntry<float> PlayerVolume = c.Bind("Sound", "Player volume", 0.8f, DriveUpdates.HasRecordings ? Inside("Volume of the recordings in the PDA's player. 0 is off.", new AcceptableValueRange<float>(0f, 1f)) : Inside("Only in dev builds."));
    public readonly ConfigEntry<KeyCode> SpawnKey = OfDrives(c).Bind("Keys", "Test: folder with a recording", KeyCode.F4, DriveUpdates.AreIn ? new("Only to try it out: puts a folder with a USB drive on it where you look. Take the drive and plug it into your PDA.") : Inside("Only in dev builds."));
    public bool IsRealItem => PdaType.Value == RealItem;
    public const string Unknown = "Checked once you are in the menu", Found = "Installed", Missing = "Not installed: no item and no batteries";
    private static ConfigurationManagerAttributes At(int order, bool readOnly = false, string? name = null, bool advanced = false) => new() { Order = order, ReadOnly = readOnly, DispName = name, IsAdvanced = advanced };

    /// <summary>
    /// The groups and the lines of the F12 menu, from top to bottom. Only what is seen there: in the file each setting keeps its section and its name, or players would
    /// lose what they chose. "Realism" is in order by itself, see At. The menu shows the groups in the order in which the first of each is made above.
    /// </summary>
    public void Arrange()
    {
        static void Group(string group, params (ConfigEntryBase Entry, string? Name)[] lines)
        {
            for (int i = 0; i < lines.Length; i++)
                if (lines[i].Entry.Description.Tags.OfType<ConfigurationManagerAttributes>().FirstOrDefault() is { } place)
                    (place.Category, place.Order, place.DispName) = (group, lines.Length - i, lines[i].Name);
        }
        Group("Keys",
            (Key, null), (HandsModifier, "One or two hands (hold, then PDA key)"), (Inspect, null), (ChangeBattery, null), (StickKey, null), (Torch, null), (CameraKey, null),
            (Ping, null), (LevelUp, null), (LevelDown, null), (Wipe, null), (PointerKey, "Mouse on the PDA, on or off"), (Look, "Look around (hold, with the mouse on the PDA)"),
            (Up, "Up"), (Down, "Down"), (Left, "Page before"), (Right, "Next page"), (Select, "OK"), (TabModifier, "Next page (hold, then PDA key)"),
            (WheelModifier, "Wheel does the other thing (hold)"), (Dimmer, null), (Brighter, null), (SpawnKey, null));
        Group("In your hands",
            (Glance, null), (KeepsPistol, null), (CanSprint, null), (LowerInSprint, null), (UsesPointer, null), (Wheel, "Mouse wheel"));
        Group("The PDA",
            (Case, null), (SecondCase, null), (MapFrom, null), (Volume, null), (ShowSettings, null), (HasTorch, null), (HasCamera, null), (Weather, null), (WipeAlone, null), (Others, null));
    }

    /// <summary>The line that has a place of its own on top of the settings.</summary>
    public const string PointerLine = "Mouse on the PDA";
    /// <summary>The section of the settings page for the map.</summary>
    public const string Map = "Map";
    /// <summary>And for what only some devices have.</summary>
    public const string Lamp = "Light", Lens = "Camera";

    /// <summary>What the PDA's own settings page offers. The file has the same settings. The F12 menu has the keys, what the PDA cannot offer, and a few that are looked for there.</summary>
    /// <param name="reset">What the last line shows, and what it does.</param>
    public IReadOnlyList<PdaOption> Page(Func<string> reset, Action press, Action camera)
    {
        static PdaOption Switch(string section, string name, ConfigEntry<bool> e) => PdaOption.Switch(section, name, () => e.Value, on => e.Value = on);
        static PdaOption Number(string section, string name, ConfigEntry<float> e, float least, float most, float step) => PdaOption.Number(section, name, least, most, step, () => e.Value, v => e.Value = v);
        static PdaOption Choice<T>(string section, string name, ConfigEntry<T> e, Func<T, string>? text = null) where T : struct, Enum => PdaOption.Choice(section, name, () => e.Value, v => e.Value = v, text);
        const string look = "Look", screen = "Screen", hold = "Hold", sound = "Sound", weather = "Weather", mouse = "Mouse", light = Lamp, lens = Lens;
        return
        [
#if ALL_DEVICES
            Choice(look, "Device", Device, d => d switch { PdaUnit.RuggedTablet => "TP-9M2", PdaUnit.HandheldConsole => "Handheld console", _ => "TP-9M" }),
#endif
            .. (PdaOption[])(Themes.IsV2(Style) ? [Choice(look, "Theme", SecondLook), PdaOption.Choice(look, "Colours", () => Shade.Value, v => Shade.Value = v, Themes.Name), Choice(look, "Accent", SecondAccent).Noted(() => Shade.Value == PdaShade.Own ? "" : "not in use"), Choice(look, "Background", SecondTone).Noted(() => Shade.Value == PdaShade.Own ? "" : "not in use")]
                : [Choice(look, "Theme", Interface), PdaOption.Choice(look, "Colours", () => Theme.Value, v => Theme.Value = v, Themes.Name), Choice(look, "Accent", Accent).Noted(() => Theme.Value == PdaTheme.Own ? "" : "not in use"), Choice(look, "Background", Tone).Noted(() => Theme.Value == PdaTheme.Own ? "" : "not in use")]),
            Choice(look, "Case", CaseOf(Unit), p => Themes.Words(p.ToString())), Switch(look, "Screen lines", Lines),
            Number(screen, "Brightness", Brightness, ScreenLight.Least, ScreenLight.Most, 0.1f), Switch(screen, "Automatic brightness", AutoBrightness), Number(screen, "Reflections", Reflections, 0f, 2f, 0.1f), Number(screen, "Glass wear", Wear, 0f, 2f, 0.1f),
            Choice(screen, "Open on", OpenOn, p => p == PdaStart.LastPage ? "Last page" : p.ToString()), Switch(screen, "24 hour clock", LongClock), Switch(screen, "Key hints", Hints), Choice(screen, "App size", AppSize), Switch(screen, "Compact settings", CompactSettings), Switch(screen, "Tasks tab", ShowTasks), Switch(screen, "Diary tab", ShowDiary), Switch(screen, "Stats tab", ShowStats),
            Switch(screen, "Battery percentage", BatteryNumber), Choice(screen, "Battery colours", BatteryColours, b => Themes.Words(b.ToString())),
            Number(hold, "Height", High, 0f, 1f, 0.05f), Number(hold, "Closeness", Distance, 0f, 1f, 0.05f), Number(hold, "Motion", Motion, 0f, 2f, 0.1f), Switch(hold, "Idle movement", Idle), Switch(hold, "Quick look while the key is held", Glance), Switch(hold, "Pistol stays out", KeepsPistol), Number(hold, "Take out and put away speed", Speed, 0.7f, 2f, 0.1f),
            Switch(hold, "Sprint with the PDA out", CanSprint), Switch(hold, "Lower it while sprinting", LowerInSprint),
            Choice(hold, "Wheel moves", Wheel, w => w == PdaWheel.Distance ? "The PDA" : "The page"), Number(hold, "Wheel step", WheelStep, 0.05f, 1f, 0.05f),
            Number(sound, "Volume", Volume, 0f, 1f, 0.05f), Switch(sound, "Key sounds", KeySounds), Switch(sound, "Diary sound", DiarySound), .. (PdaOption[])(DriveUpdates.HasRecordings ? [Number(sound, "Player volume", PlayerVolume, 0f, 1f, 0.05f)] : []),
            Switch(weather, "Rain and snow", Weather), Number(weather, "Weather amount", WeatherAmount, 0.5f, 2f, 0.1f), Switch(weather, "Automatically wipe screen", WipeAlone), Number(weather, "Wipe when covered", WipeAt, 0.1f, 1f, 0.05f), PdaOption.Number(weather, "Least time between wipes", 5f, 120f, 5f, () => WipePause.Value, v => WipePause.Value = v, v => $"{v:0} s"),
            Switch(light, "Light on the back", HasTorch), Switch(light, "On with the pistol", TorchAlways), Number(light, "Strength", TorchPower, 0.2f, 3f, 0.1f), PdaOption.Number(light, "Range", 4f, 40f, 2f, () => TorchRange.Value, v => TorchRange.Value = v, v => $"{v:0} m"), PdaOption.Number(light, "Width", 20f, 120f, 5f, () => TorchAngle.Value, v => TorchAngle.Value = v, v => $"{v:0}°"),
            Number(light, "Soft edge", TorchSoft, 0f, 1f, 0.1f), Choice(light, "Colour", TorchColour), Switch(light, "Shadows", TorchShadows),
            PdaOption.Button(lens, "Photo or video", () => "Open", camera).Apart(), Choice(lens, "Photo size", PhotoSize, s => s switch { PdaPhotoSize.Small => "1024 x 768", PdaPhotoSize.Large => "2048 x 1536", _ => "1600 x 1200" }), Choice(lens, "Flash", Flash), Choice(lens, "Video size", VideoSize, s => s switch { PdaVideoSize.Small => "800 x 600", PdaVideoSize.Large => "1920 x 1440", _ => "1440 x 1080" }), Choice(lens, "Video stabilizer", Steady), PdaOption.Number(lens, "Video frames per second", 60f, 120f, 30f, () => VideoRate.Value, v => VideoRate.Value = v < 75f ? 60 : v < 105f ? 90 : 120, v => $"{v:0}"),
            Switch(mouse, PointerLine, UsesPointer).Apart(), Choice(mouse, "Cursor", PointerShape), Number(mouse, "Cursor size", PointerSize, 0.6f, 2f, 0.1f), Choice(mouse, "Cursor colour", PointerColour, p => p == PdaPointerColour.Theme ? "As the theme" : p.ToString()),
            Switch(mouse, "Invert scroll", InvertScroll), Switch(mouse, "Invert closeness", InvertDistance), Switch(mouse, "Tab closes the PDA", TabCloses),
            // Its first group is about any map, the others come from the mod that makes the map.
            Choice("General", "Map from", MapFrom, m => m == PdaMapFrom.DynamicMaps ? "Dynamic Maps" : m.ToString()).Noted(() => PdaMap.Note).In(Map), Switch("General", "Map in theme colours", MapColours).In(Map), Switch("General", "Map buttons", MapButtons).In(Map), Switch("General", "Layers list", LayersList).In(Map), Switch("General", "Marks", Pinging).In(Map),
            .. PdaMap.Options.Select(o => o.In(Map)),
            PdaOption.Button("Reset", "All settings on these pages", reset, press),
        ];
    }

    /// <summary>Back to how it came. The keys stay as they are.</summary>
    public void Reset()
    {
        foreach (ConfigEntryBase e in new ConfigEntryBase[]
        {
#if ALL_DEVICES
            Device,
#endif
            Accent, Tone, SecondAccent, SecondTone, Interface, SecondLook, ZoneColours, HandheldColours, FieldColours, CommandColours, SlateColours, ConsoleColours, MapColours, Case, SecondCase, Lines, Wear, Brightness, AutoBrightness, ShowTasks, ShowDiary, ShowStats, ShowSettings, CanSprint, LowerInSprint, Speed, Reflections, OpenOn, LongClock, Hints, BatteryNumber, BatteryColours, Volume, KeySounds, DiarySound, PlayerVolume, Wheel, WheelStep, InvertDistance, Distance, High, Motion, Idle, Glance, KeepsPistol, Pinging, Weather, WeatherAmount, WipeAlone, WipeAt, WipePause, TabCloses, InvertScroll, MapButtons, LayersList, UsesPointer, PointerShape, PointerSize, PointerColour,
            HasTorch, TorchAlways, TorchPower, TorchRange, TorchAngle, TorchSoft, TorchColour, TorchShadows, HasCamera, PhotoSize, Flash, VideoSize, VideoRate, Steady, Heat,
            TasksHere, TasksAny, TasksOther, DiaryObjectives, DiaryAchievements, AppLayout, AppSize, CompactSettings,
        }) e.BoxedValue = e.DefaultValue;
        MapFrom.Value = (PdaMapFrom)MapFrom.DefaultValue;
        PdaMap.Reset();
    }
}

/// <summary>The F12 menu looks for a class of this name and reads its fields.</summary>
internal sealed class ConfigurationManagerAttributes
{
    public bool? IsAdvanced;
    public bool? Browsable;
    public bool? ReadOnly;
    public int? Order;
    public string? Category; // null: the section in the file
    public string? DispName; // null: as it is called in the file
}
