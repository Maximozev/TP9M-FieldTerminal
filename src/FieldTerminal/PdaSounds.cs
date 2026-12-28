using Comfort.Common;
using EFT.UI;
using FieldTerminal.Core;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace FieldTerminal;

/// <summary>
/// Belt and pouch sounds are the game's own item sounds, asked for by name. The PDA's beeps are ours
/// (tools/sounds/make_sounds.py). Only the player hears them; bots do not react.
/// </summary>
internal sealed class PdaSounds
{
    private const string Cloth = "item_cloth_generic", Pouch = "container_pouch", Plastic = "item_plastic_generic";

    private readonly Dictionary<string, AudioClip> _own = [];
    private readonly HashSet<string> _reported = [];
    private readonly List<(float At, Action Play)> _cues = [];
    private float _time;

    private readonly GameClips _game = new();

    /// <summary>Times match the keys in PdaPoses.</summary>
    /// <param name="beep">False: the beep comes with the power button instead.</param>
    public void Draw(bool beep) => Start(
        (0.10f, () => Item(Cloth, EInventorySoundType.pickup, 0.9f)),
        (0.62f, () => Game(GameClips.HeavyDraw, 0.75f)),
        (0.95f, () => Game(GameClips.Draw, 1f)),
        (1.55f, () => Item(Plastic, EInventorySoundType.pickup, 0.8f)),
        (2.10f, () => { if (beep) PowerOn(); }));

    public void PowerOn() => Own("pda_on");
    public void PowerOff() => Own("pda_off");

    /// <summary>A key under a thumb goes down.</summary>
    public void Click() { if (Plugin.Settings.Clicks.Value) Own("pda_click" + UnityEngine.Random.Range(1, 4)); }

    /// <summary>A photo is taken.</summary>
    public void Shutter() => Own("pda_shutter");

    public void PutAway(float speed, bool beep) => Start(
        (0.00f, () => { if (beep) Own("pda_off"); }),
        (0.75f / speed, () => Game(GameClips.PutAway, 1f)),
        (1.22f / speed, () => Item(Pouch, EInventorySoundType.drop, 1f)),
        (1.55f / speed, () => Item(Cloth, EInventorySoundType.drop, 0.8f)));

    /// <summary>One hand to two hands or back.</summary>
    public void ChangeHands() => Start((0f, () => Item(Plastic, EInventorySoundType.pickup, 0.7f)));

    /// <summary>One moment of a battery change. These come from the movement itself, so an interrupted one stays silent.</summary>
    public void Change(ChangeCue cue)
    {
        try
        {
            switch (cue)
            {
                case ChangeCue.Turn or ChangeCue.TurnBack: Item(Plastic, EInventorySoundType.pickup, 0.6f); break;
                case ChangeCue.Cover: Item(Plastic, EInventorySoundType.drop, 0.7f); break;
                case ChangeCue.Out: Item(Plastic, EInventorySoundType.pickup, 0.8f); break;
                case ChangeCue.Stow: Item(Pouch, EInventorySoundType.drop, 0.8f); break;
                case ChangeCue.Take: Item(Cloth, EInventorySoundType.pickup, 0.8f); break;
                case ChangeCue.Push: Item(Plastic, EInventorySoundType.drop, 0.6f); break;
                case ChangeCue.Swap: Item(Plastic, EInventorySoundType.drop, 1f); break;
                case ChangeCue.Close: Item(Plastic, EInventorySoundType.drop, 0.8f); break;
            }
        }
        catch (Exception e) { ReportOnce("change", $"A battery sound failed: {e.Message}"); }
    }

    /// <summary>The glove goes over the glass.</summary>
    public void Wipe(WipeMotion wipe, float speed) => Start( // the sounds run faster with the speed of taking the PDA out, the wiping does not
        (0.05f, () => Item(Cloth, EInventorySoundType.pickup, 0.45f)),
        (wipe.Lands * speed, () => Item(Cloth, EInventorySoundType.drop, wipe.Style == WipeStyle.Light ? 0.5f : 0.8f)),
        ((wipe.Length - 0.35f) * speed, () => Item(Plastic, EInventorySoundType.pickup, 0.40f)));

    public void Refused() => Own("pda_denied");

    public void Tab() => Own("pda_tab");

    public void Scroll() => Own("pda_scroll" + UnityEngine.Random.Range(1, 4));

    /// <summary>The hand turned back before it had the PDA.</summary>
    public void CancelReach() => Start((0f, () => Item(Cloth, EInventorySoundType.drop, 0.45f)));

    /// <summary>The PDA was on its way to the belt and comes back up.</summary>
    public void Return(bool beep) => Start(
        (0f, () => Item(Cloth, EInventorySoundType.pickup, 0.45f)),
        (0.25f, () => { if (beep) PowerOn(); }));

    public void Stop() => _cues.Clear();

    /// <summary>Reads the PDA's own sounds before the first one is needed.</summary>
    public void Prepare()
    {
        foreach (string name in new[] { "pda_on", "pda_off", "pda_tab", "pda_scroll1", "pda_scroll2", "pda_scroll3", "pda_denied", "pda_click1", "pda_click2", "pda_click3", "pda_shutter" }) _own[name] = Load(name);
    }

    public void Update(float deltaTime)
    {
        try { _game.Update(); }
        catch (Exception e) { ReportOnce("game sounds", $"Reading the game's sounds failed: {e.Message}"); }
        if (_cues.Count == 0) return;
        _time += deltaTime;
        while (_cues.Count > 0 && _cues[0].At <= _time)
        {
            Action play = _cues[0].Play;
            _cues.RemoveAt(0);
            try { play(); }
            catch (Exception e) { ReportOnce("error", $"A PDA sound failed: {e.Message}"); }
        }
    }

    private void Start(params (float, Action)[] cues)
    {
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
        ReportOnce(name, clip == null ? $"No game sound {name}, using the pouch" : $"Playing game sound {name}, {clip.length:F2} s, {clip.loadState}");
        if (clip != null) Play(clip, volume); else Item(Pouch, EInventorySoundType.open, 1f);
    }

    private void Own(string name)
    {
        if (!_own.TryGetValue(name, out AudioClip? clip) || clip == null || clip.length < 0.01f) _own[name] = clip = Load(name);
        Play(clip, 0.7f);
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
