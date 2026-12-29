using UnityEngine;

namespace FieldTerminal;

/// <summary>For the log: how long each frame took right after something happened, and what was done in it. So a stutter shows what it belongs to.</summary>
internal sealed class FrameWatch
{
    private const int Frames = 24;
    private readonly List<string> _seen = [];
    private string _what = "", _did = "";
    private int _left, _tidied;

    public bool IsOn => _left > 0;

    public void Begin(string what)
    {
        if (_left > 0) Tell();
        (_what, _did, _left, _tidied) = (what, "", Frames, GC.CollectionCount(0));
        _seen.Clear();
    }

    /// <summary>Done in this frame. Its length is known in the next one.</summary>
    public void Mark(string did) { if (_left > 0 && !_did.Contains(did)) _did += " " + did; }

    /// <summary>Once in every frame, before anything is done in it.</summary>
    public void Step()
    {
        if (_left <= 0) return;
        _seen.Add($"{Time.unscaledDeltaTime * 1000f:F0}{(_did.Length > 0 ? $" ({_did.Trim()})" : "")}");
        _did = "";
        if (--_left == 0) Tell();
    }

    private void Tell()
    {
        _left = 0;
        int tidied = GC.CollectionCount(0) - _tidied;
        Plugin.Logger.LogInfo($"The camera {_what}, frames in ms: {string.Join(", ", _seen)}{(tidied > 0 ? $"; memory tidied up {tidied} times" : "")}");
    }
}
