using FieldTerminal.Core;
using UnityEngine;

namespace FieldTerminal;

/// <summary>The recordings on the PDA that is out: which one is in the player, and its sound.</summary>
internal sealed class PdaPlayer
{
    // The drive is still heard going in when a recording begins by itself.
    private const float AfterDrive = 0.9f, TriesAgain = 0.6f;

    private readonly RecordingSound _sound = new();
    private float _startsAt = -1f, _playedAt = -1f;
    private string _failed = "";

    public RecordingPlayer Deck { get; } = new();
    /// <summary>It is heard, from wherever it was.</summary>
    public Action<Recording>? Began;
    /// <summary>It plays, or is about to.</summary>
    public bool IsOn => Deck.IsPlaying || _startsAt >= 0f;

    private static InstalledUpdates Kept => new(Plugin.Settings.Recordings.Value);
    public static bool Has(string pda, Recording what) => Kept.Has(pda, what);

    /// <summary>A drive with a recording is in: the PDA keeps a copy and plays it at once.</summary>
    /// <returns>False: this game does not have the recording.</returns>
    public bool Plugged(Recording what, string pda)
    {
        if (!Load(what, pda)) return false;
        InstalledUpdates kept = Kept;
        kept.Add(pda, what);
        Plugin.Settings.Recordings.Value = kept.Text;
        _startsAt = Time.time + AfterDrive;
        return true;
    }

    /// <summary>Noted down for the PDA that the player gets to keep after the tutorial.</summary>
    public static void KeepAfterTutorial(Recording what, string profile)
    {
        InstalledUpdates kept = Kept;
        kept.Add(Recordings.Tutorial(profile), what);
        Plugin.Settings.Recordings.Value = kept.Text;
    }

    /// <summary>What was heard in the tutorial goes onto this PDA.</summary>
    public static void TakeOver(string profile, string pda)
    {
        InstalledUpdates kept = Kept;
        if (!kept.Move(Recordings.Tutorial(profile), pda)) return;
        Plugin.Settings.Recordings.Value = kept.Text;
        ActionLog.Did("player: the recordings from the tutorial are on this PDA now");
    }

    private bool Load(Recording what, string pda)
    {
        Stop();
        Deck.Clear();
        string error = "this game does not have it";
        try
        {
            if (_sound.Load(what) is { } found)
            {
                Deck.Put(what, pda, found.Length, found.Lines);
                ActionLog.Did($"player: {what.Name} is ready, {RecordingPlayer.Clock(found.Length)}, {found.Lines.Count} lines of text");
                return true;
            }
        }
        catch (Exception e) { error = e.ToString(); }
        _failed = pda + what.Id;
        Plugin.Logger.LogWarning($"The recording {what.Name} cannot be played: {error}");
        return false;
    }

    /// <summary>The page is open: what is on this PDA is ready in it.</summary>
    public void Look(string pda)
    {
        if (Deck.What != null && Deck.Pda == pda || pda.Length == 0) return;
        if (Recordings.On(pda, Kept).FirstOrDefault() is { } first && _failed != pda + first.Id) Load(first, pda);
    }

    /// <summary>Which one of how many on this PDA is in the player.</summary>
    public (int At, int Of) Place
    {
        get
        {
            if (_place.What == Deck.What && _place.Kept == Plugin.Settings.Recordings.Value) return _place.Is;
            Here = Recordings.On(Deck.Pda, Kept);
            _place = (Deck.What, Plugin.Settings.Recordings.Value, (Deck.What == null ? 0 : Here.ToList().IndexOf(Deck.What) + 1, Here.Count));
            return _place.Is;
        }
    }
    private (Recording? What, string? Kept, (int, int) Is) _place;
    /// <summary>All that are on this PDA, as Place has found them.</summary>
    public IReadOnlyList<Recording> Here { get; private set; } = [];

    /// <summary>Picked in the list: it plays. One that was stopped goes on, and one that plays is left alone.</summary>
    public bool Play(Recording what)
    {
        if (what != Deck.What && !Load(what, Deck.Pda)) return false;
        if (!IsOn) Start();
        ActionLog.Did($"player: {what.Name} picked in the list, from {RecordingPlayer.Clock(Deck.Time)}");
        return true;
    }

    /// <summary>To the next recording on this PDA. It goes on playing when the one before did.</summary>
    public bool Next()
    {
        if (Deck.What == null || Recordings.After(Recordings.On(Deck.Pda, Kept), Deck.What) is not { } next) return false;
        bool plays = IsOn;
        if (!Load(next, Deck.Pda)) return false;
        if (plays) Start();
        return true;
    }

    public bool Toggle()
    {
        if (Deck.What == null) return false;
        if (IsOn) Stop(); else Start();
        ActionLog.Did($"player: {(IsOn ? "plays" : "stopped")} at {RecordingPlayer.Clock(Deck.Time)}");
        return true;
    }

    private void Start()
    {
        _startsAt = -1f;
        if (!Deck.Play()) return;
        Sound();
        Began?.Invoke(Deck.What!);
    }

    private void Sound()
    {
        _playedAt = Time.time;
        _sound.Play(Deck.Time, Plugin.Settings.PlayerVolume.Value);
    }

    public void To(float time)
    {
        Deck.To(time);
        if (Deck.IsPlaying) Sound();
    }

    public bool Step(int side)
    {
        if (!Deck.Step(side)) return false;
        if (Deck.IsPlaying) Sound();
        return true;
    }

    /// <summary>Where it is stays.</summary>
    public void Stop()
    {
        _startsAt = -1f;
        if (Deck.Pause()) _sound.Stop();
    }

    /// <summary>Every frame of the raid.</summary>
    /// <param name="pda">The one that is out.</param>
    /// <param name="runs">It is in the hands and has power. It also plays while it is lowered.</param>
    public void Update(string pda, bool runs)
    {
        if (Deck.What == null) return;
        // One that is on its way out of the gear has no ID.
        if (!runs || pda.Length > 0 && pda != Deck.Pda)
        {
            if (IsOn) ActionLog.Did("player: stopped, the PDA is off or away");
            Stop();
            if (pda.Length > 0 && pda != Deck.Pda) { _sound.Destroy(); Deck.Clear(); }
            return;
        }
        if (_startsAt >= 0f && Time.time >= _startsAt) { Start(); ActionLog.Did($"player: plays {Deck.What.Name}"); }
        if (!Deck.IsPlaying) return;
        _sound.SetVolume(Plugin.Settings.PlayerVolume.Value);
        if (_sound.IsPlaying)
        {
            if (Deck.Heard(_sound.Time)) { _sound.Stop(); ActionLog.Did("player: over"); }
        }
        else if (Deck.Time >= Deck.Length - 0.5f) { Deck.Heard(Deck.Length); ActionLog.Did("player: over"); }
        else if (Time.time > _playedAt + TriesAgain) Sound(); // the game stopped it, as when the sound device changes
    }

    /// <summary>The raid is over.</summary>
    public void Destroy()
    {
        Stop();
        _sound.Destroy();
        Deck.Clear();
        _failed = "";
    }
}
