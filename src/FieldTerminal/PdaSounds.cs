using Comfort.Common;
using EFT;
using EFT.UI;
using FieldTerminal.Core;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace FieldTerminal;

/// <summary>
/// The sounds of handling it are the game's own item sounds, asked for by name. The PDA's beeps are ours
/// (tools/sounds/make_sounds.py). Only the player hears them; bots do not react.
/// </summary>
internal sealed partial class PdaSounds
{
    private const string Cloth = "item_cloth_generic", Fabric = "container_pouch", Plastic = "item_plastic_generic";

    private readonly Dictionary<string, AudioClip> _own = [];
    private readonly HashSet<string> _reported = [];
    private readonly List<(float At, Action Play)> _cues = [];
    private float _time;

    private readonly GameClips _game = new();

    /// <summary>Times match the keys in PdaPoses.</summary>
    public void Draw() => Start(false,
        (0.02f, () => Item(Cloth, EInventorySoundType.pickup, 0.9f)),
        (0.12f, () => Game(GameClips.HeavyDraw, 0.75f)),
        (0.30f, () => Game(GameClips.Draw, 1f)),
        (0.90f, () => Item(Plastic, EInventorySoundType.pickup, 0.8f)));

    /// <param name="from">Seconds into the movement at which it starts, when the PDA was not all the way up.</param>
    public void PutAway(float speed, float from) => Start(false, new (float At, Action Play)[]
    {
        (0.55f, () => Game(_game.Has(GameClips.Stow) ? GameClips.Stow : GameClips.PutAway, 1f)),
        (0.95f, () => { if (!_game.Has(GameClips.Stow)) Item(Fabric, EInventorySoundType.drop, 1f); }),
        (1.18f, () => Item(Cloth, EInventorySoundType.drop, 0.8f)),
    }.Where(c => c.At >= from).Select(c => ((c.At - from) / speed, c.Play)).ToArray());

    /// <summary>At the moment the power button is down.</summary>
    public void SwitchOn() => Own("pda_on");

    public void SwitchOff() => Own("pda_off");

    /// <summary>One hand to two hands or back.</summary>
    public void ChangeHands() => Start(false, (0f, () =>
    {
        if (_game.Has(GameClips.Sleeve)) Game(GameClips.Sleeve, 1f); else Item(Plastic, EInventorySoundType.pickup, 0.7f);
    }));

    /// <summary>Looking it over: the case creaks when it is tilted, and the glove moves when it is turned around.</summary>
    public void Inspect(InspectMotion way)
    {
        List<(float At, Action Play)> all = [(0.05f, () => Item(Cloth, EInventorySoundType.pickup, 0.35f))];
        void Add(float at, string what, EInventorySoundType how, float loud) => all.Add((at, () => Item(what, how, loud)));
        switch (way.Way)
        {
            case InspectWay.Edges:
                Add(1.80f, Cloth, EInventorySoundType.drop, 0.40f);
                Add(3.20f, Cloth, EInventorySoundType.pickup, 0.40f);
                break;
            default:
                Add(Math.Max(0.15f, way.LetsGo - 0.15f), Plastic, EInventorySoundType.pickup, 0.30f);
                Add(way.TurnsOver, Cloth, EInventorySoundType.drop, 0.55f);
                Add(way.TurnsBack, Cloth, EInventorySoundType.pickup, 0.45f);
                Add(way.TakesHold + 0.50f, Plastic, EInventorySoundType.pickup, 0.45f);
                break;
        }
        Start(true, all.OrderBy(c => c.At).Select(c => (c.At / way.Tempo, c.Play)).ToArray());
    }

    /// <summary>The glove goes over the glass.</summary>
    public void Wipe(WipeMotion wipe) => Start(true,
        (0.05f, () => Item(Cloth, EInventorySoundType.pickup, 0.45f)),
        (wipe.Lands, () => Item(Cloth, EInventorySoundType.drop, wipe.Style == WipeStyle.Light ? 0.5f : 0.8f)),
        (wipe.Length - 0.35f, () => Item(Plastic, EInventorySoundType.pickup, 0.40f)));

    /// <summary>One moment of a battery change. These come from the movement itself, so one that is broken off stays silent.</summary>
    /// <param name="holds">How well the cover still clicks shut, 0 to 1.</param>
    public void Change(ChangeCue cue, float holds)
    {
        try
        {
            switch (cue)
            {
                case ChangeCue.Turn or ChangeCue.TurnBack: Item(Plastic, EInventorySoundType.pickup, 0.6f); break;
                case ChangeCue.Cover: Item(Plastic, EInventorySoundType.drop, 0.7f); break;
                case ChangeCue.Out: Item(Plastic, EInventorySoundType.pickup, 0.8f); break;
                case ChangeCue.Stow: Item(Cloth, EInventorySoundType.drop, 0.8f); break;
                case ChangeCue.Take: Item(Cloth, EInventorySoundType.pickup, 0.8f); break;
                case ChangeCue.Push: Item(Plastic, EInventorySoundType.drop, 0.6f); break;
                case ChangeCue.Swap: Item(Plastic, EInventorySoundType.drop, 0.7f); break;
                case ChangeCue.Tap: Item(Plastic, EInventorySoundType.drop, 0.35f); break;
                case ChangeCue.Shut: Item(Plastic, EInventorySoundType.pickup, 0.3f); break;
                case ChangeCue.Close:
                    Item(Plastic, EInventorySoundType.drop, 0.25f + 0.75f * holds);
                    if (holds > 0.4f) Item(Plastic, EInventorySoundType.pickup, 0.6f * holds); // the click of a good one
                    break;
            }
        }
        catch (Exception e) { ReportOnce("change", $"A battery sound failed: {e.Message}"); }
    }

    /// <summary>One moment of plugging the USB stick in or pulling it out, from the movement itself as well.</summary>
    public void Stick(StickCue cue)
    {
        try
        {
            switch (cue)
            {
                case StickCue.Turn: Item(Plastic, EInventorySoundType.pickup, 0.5f); break;
                case StickCue.Leave: Item(Plastic, EInventorySoundType.pickup, 0.35f); break;
                case StickCue.Take: Item(Cloth, EInventorySoundType.pickup, 0.8f); break;
                // Real ones, see tools/sounds/cut_usb.py. Nothing else sounds with them: a second knock beside them made them wrong.
                case StickCue.Rub: Ours("pda_usb_rub"); break;
                // The last click is 0.2 s later, when it is all the way in, and 0.14 s later when it comes out.
                case StickCue.Touch: Ours($"pda_usb_in{Take()}"); break;
                case StickCue.Out: Ours($"pda_usb_out{Take()}"); break;
                case StickCue.Stow: Item(Cloth, EInventorySoundType.drop, 0.8f); break;
                case StickCue.Hold: Item(Plastic, EInventorySoundType.drop, 0.3f); break;
            }
        }
        catch (Exception e) { ReportOnce("stick", $"A sound of the USB stick failed: {e.Message}"); }
    }

    private bool _second;

    /// <summary>There are two of each, one after the other.</summary>
    private int Take() => (_second = !_second) ? 1 : 2;

    /// <summary>Reads our own sounds, so that the first press does not have to.</summary>
    public void Prepare()
    {
        foreach (string name in (string[])["pda_on", "pda_off", "pda_click1", "pda_click2", "pda_click3", "pda_scroll1", "pda_scroll2", "pda_scroll3", "pda_denied", "pda_message", "pda_shutter", "pda_snake_eat", "pda_snake_bonus", "pda_snake_crash", "pda_snake_record", "pda_usb_in1", "pda_usb_in2", "pda_usb_out1", "pda_usb_out2", "pda_usb_rub", "pda_usb_ask", "pda_usb_load", "pda_usb_done"])
        {
            if (!DriveUpdates.AreIn && (name.StartsWith("pda_usb") || name.StartsWith("pda_snake"))) continue; // not in a release
            try { if (!_own.ContainsKey(name)) _own[name] = Load(name); }
            catch (Exception e) { ReportOnce("error", $"A PDA sound failed: {e.Message}"); }
        }
        foreach (string name in (string[])[GameClips.HeavyDraw, GameClips.Draw, GameClips.PutAway, GameClips.Stow, GameClips.Sleeve]) _game.Get(name);
    }

    public void Refused() => Own("pda_denied");

    /// <summary>The pad goes down: arrows, OK and mouse clicks alike.</summary>
    public void Pad() => Own($"pda_click{Next()}");

    /// <summary>One step of the wheel, or of a key that is held down.</summary>
    public void Scroll() => Own($"pda_scroll{Next()}");

    private int _turn;

    /// <summary>There are three of each, or many in a row sound like a machine. Never the same twice.</summary>
    private int Next() => 1 + (_turn = (_turn + UnityEngine.Random.Range(1, 3)) % 3);

    /// <summary>A photo is taken.</summary>
    public void Shutter() => Own("pda_shutter");

    /// <summary>An update from a USB drive: its window is there, it is being loaded, it is ready.</summary>
    public void Update(UpdateStage stage)
    {
        if (stage is UpdateStage.Ask or UpdateStage.Known) Own("pda_usb_ask");
        else if (stage == UpdateStage.Loads) Own("pda_usb_load");
        else if (stage is UpdateStage.Restarts or UpdateStage.Done) Own("pda_usb_done");
        else if (stage == UpdateStage.Stopped) Refused();
    }

    /// <summary>In a game: an apple or full rows, a golden one or four rows, a piece that lies, the end, and the end with a new best.</summary>
    public void Game(GameCue cue)
    {
        if (cue == GameCue.Set) Scroll();
        else if (cue != GameCue.None) Own(cue switch { GameCue.Eat => "pda_snake_eat", GameCue.Bonus => "pda_snake_bonus", GameCue.Record => "pda_snake_record", _ => "pda_snake_crash" });
    }

    /// <summary>Something new in the diary.</summary>
    public void Entry() => Own("pda_message");

    /// <summary>In a raid the game has two more sounds ready.</summary>
    public void Listen(Player player)
    {
        try { _game.Listen(player); }
        catch (Exception e) { ReportOnce("raid sounds", $"Reading the raid's sounds failed: {e.Message}"); }
    }

    /// <summary>The hand turned back before it had the PDA.</summary>
    public void CancelReach() => Start(false, (0f, () => Item(Cloth, EInventorySoundType.drop, 0.45f)));

    /// <summary>The PDA was on its way down and comes back up.</summary>
    public void Return() => Start(false, (0f, () => Item(Cloth, EInventorySoundType.pickup, 0.45f)));

    public void Stop() => _cues.Clear();

    /// <summary>Looking it over or wiping was broken off: what is still to come of its sounds must not be heard.</summary>
    public void BreakOff() { if (_breaks) Stop(); }

    private bool _breaks; // the sounds under way belong to something that can be broken off

    /// <param name="speed">How fast it is taken out and put away. Looking it over and wiping keep their time.</param>
    public void Update(float deltaTime, float speed)
    {
        try { _game.Update(); }
        catch (Exception e) { ReportOnce("game sounds", $"Reading the game's sounds failed: {e.Message}"); }
        if (_cues.Count == 0) return;
        _time += deltaTime * (_breaks ? 1f : speed);
        while (_cues.Count > 0 && _cues[0].At <= _time)
        {
            Action play = _cues[0].Play;
            _cues.RemoveAt(0);
            try { play(); }
            catch (Exception e) { ReportOnce("error", $"A PDA sound failed: {e.Message}"); }
        }
    }

    private void Start(bool breaks, params (float, Action)[] cues)
    {
        _breaks = breaks;
        _cues.Clear();
        _cues.AddRange(cues);
        _time = 0f;
    }

    private void Item(string group, EInventorySoundType type, float volume)
    {
        GUISounds? sounds = Singleton<GUISounds>.Instance;
        AudioClip? clip = sounds?.GetItemClip(group, type);
        if (clip == null) clip = sounds?.GetItemClip(group, EInventorySoundType.pickup);
        ReportOnce($"{group} {type}", clip == null ? $"No game sound for {group} {type}" : $"Sound {group} {type}: {clip.name}, {clip.length:F2} s");
        if (clip != null) Play(clip, volume);
    }

    private void Game(string name, float volume)
    {
        AudioClip? clip = _game.Get(name);
        ReportOnce(name, clip == null ? $"No game sound {name}, using plain fabric" : $"Playing game sound {name}, {clip.length:F2} s, {clip.loadState}");
        if (clip != null) Play(clip, volume); else Item(Fabric, EInventorySoundType.open, 1f);
    }

    private void Own(string name)
    {
        if (!(name == "pda_message" ? Plugin.Settings.DiarySound : Plugin.Settings.KeySounds).Value) return;
        Ours(name);
    }

    /// <summary>Without asking the settings for the PDA's beeps: a battery is heard like anything else in the hands.</summary>
    private void Ours(string name)
    {
        try
        {
            if (!_own.TryGetValue(name, out AudioClip? clip) || clip == null || clip.length < 0.01f) _own[name] = clip = Load(name);
            Play(clip, 1f); // the files have the right level already
        }
        catch (Exception e) { ReportOnce("error", $"A PDA sound failed: {e.Message}"); }
    }

    private static void Play(AudioClip clip, float volume)
    {
        volume *= Plugin.Settings.Volume.Value;
        if (volume > 0f) Singleton<BetterAudio>.Instance?.PlayNonspatial(clip, BetterAudio.AudioSourceGroupType.Nonspatial, 0f, volume);
    }

    /// <summary>Reads one of our own 16-bit mono files, which are stored inside the plugin.</summary>
    private static AudioClip Load(string name)
    {
        using Stream stream = typeof(PdaSounds).Assembly.GetManifestResourceStream(name + ".wav")
            ?? throw new FileNotFoundException($"{name}.wav is not in the plugin");
        using var reader = new BinaryReader(stream);
        reader.ReadBytes(24);
        int rate = reader.ReadInt32();
        reader.ReadBytes(12);
        int count = reader.ReadInt32() / 2;
        var samples = new float[count];
        for (int i = 0; i < count; i++) samples[i] = reader.ReadInt16() / 32768f;

        AudioClip clip = AudioClip.Create(name, count, 1, rate, false);
        clip.hideFlags = HideFlags.DontUnloadUnusedAsset;
        clip.SetData(new Il2CppStructArray<float>(samples), 0);
        return clip;
    }

    private void ReportOnce(string key, string message)
    {
        if (_reported.Add(key)) Plugin.Logger.LogInfo(message);
    }
}
