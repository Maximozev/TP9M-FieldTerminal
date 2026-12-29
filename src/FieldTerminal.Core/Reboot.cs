using System;

namespace FieldTerminal.Core;

public enum BootStage { None, Closing, Dark, Loading, Opening }

/// <summary>
/// The PDA restarts with another interface: the old page closes, it is dark for a moment, the new one loads and opens. The page is
/// changed while it is dark, so nobody sees it being built, and a slow frame there never skips a part.
/// </summary>
public sealed class Reboot
{
    public const float Closing = 0.30f, Dark = 0.35f, Loading = 1.90f, Opening = 0.30f;

    /// <summary>How long a start-up may take, all of it, in seconds. Players can make it quicker than usual, down to none, but not slower.</summary>
    public const float LeastStart = 0f, UsualStart = 2f, MostStart = UsualStart;

    private float _time, _loading = Loading, _opening = Opening;
    public BootStage Stage { get; private set; }
    public bool IsOn => Stage != BootStage.None;
    /// <summary>How far this stage has come, 0 to 1.</summary>
    public float Part => Stage == BootStage.None ? 0f : Math.Clamp(_time / Length(Stage), 0f, 1f);

    /// <summary>
    /// How full the bar of the start-up screen is, 0 to 1, with every interface. Quicker in the middle, but it never stops and never
    /// jumps, and it is full a moment before the page opens.
    /// </summary>
    public static float Bar(float part)
    {
        float t = Math.Clamp((part - 0.06f) / 0.86f, 0f, 1f);
        return 0.5f * t + 0.5f * t * t * (3f - 2f * t);
    }

    public void Start()
    {
        if (IsOn) return;
        (_loading, _opening) = (Loading, Opening);
        Enter(BootStage.Closing);
    }

    /// <summary>It was off, so nothing closes: it only loads and opens.</summary>
    /// <param name="seconds">Until the page is there. 0: it is there at once.</param>
    public void StartUp(float seconds)
    {
        if (IsOn) return;
        float all = Math.Clamp(seconds, LeastStart, MostStart);
        if (all < 0.05f) return; // shorter than anybody sees
        _opening = Math.Min(Opening, all * 0.25f);
        _loading = all - _opening;
        Enter(BootStage.Loading);
    }

    public void End() => Enter(BootStage.None);

    /// <summary>Returns true in the step in which it has just become dark: the time to change the page.</summary>
    public bool Update(float seconds)
    {
        if (!IsOn) return false;
        // A frame that takes long holds the bar up for a moment, or it would skip ahead.
        _time += Math.Min(seconds, Stage == BootStage.Loading ? 0.05f : 0.1f);
        if (_time < Length(Stage)) return false;
        Enter(Stage == BootStage.Opening ? BootStage.None : Stage + 1);
        return Stage == BootStage.Dark;
    }

    private float Length(BootStage stage) => stage switch { BootStage.Closing => Closing, BootStage.Dark => Dark, BootStage.Loading => _loading, _ => _opening };

    private void Enter(BootStage stage) => (Stage, _time) = (stage, 0f);
}
