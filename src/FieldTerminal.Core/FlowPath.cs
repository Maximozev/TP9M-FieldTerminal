using System;
using System.Collections.Generic;

namespace FieldTerminal.Core;

/// <summary>
/// One number over time that goes through its keys in one movement: place, speed and acceleration never jump. It only comes
/// to rest at a key that asks for it, and at the first and the last one. By JoelHauser.
/// </summary>
public sealed class FlowPath
{
    private readonly List<(float Time, float Value, bool Rests)> _keys = [];
    private float[]? _speed, _pull;

    /// <summary>On the way: passes through here as fast as the way before and after it makes it.</summary>
    public FlowPath By(float time, float value) => Add(time, value, false);

    /// <summary>Comes to rest here.</summary>
    public FlowPath To(float time, float value) => Add(time, value, true);

    /// <summary>Where it is after the last key.</summary>
    public float Last => _keys.Count == 0 ? 0f : _keys[^1].Value;

    /// <summary>Stays as it is until then.</summary>
    public FlowPath Wait(float time) => To(time, Last);

    private FlowPath Add(float time, float value, bool rests)
    {
        if (_keys.Count > 0 && time <= _keys[^1].Time) throw new ArgumentException($"a key at {time:F2} s after one at {_keys[^1].Time:F2} s");
        _keys.Add((time, value, rests));
        _speed = null;
        return this;
    }

    public float At(float time)
    {
        if (_keys.Count == 0) return 0f;
        if (time <= _keys[0].Time) return _keys[0].Value;
        if (time >= _keys[^1].Time) return Last;
        if (_speed == null) Solve();
        int i = 0;
        while (time > _keys[i + 1].Time) i++;
        float h = _keys[i + 1].Time - _keys[i].Time, t = (time - _keys[i].Time) / h;
        float v0 = _speed![i] * h, v1 = _speed[i + 1] * h, a0 = _pull![i] * h * h, a1 = _pull[i + 1] * h * h, way = _keys[i + 1].Value - _keys[i].Value;
        // The curve of the fifth degree with this place, speed and acceleration at both ends.
        float c = way - v0 - a0 / 2f, d = v1 - v0 - a0, e = a1 - a0;
        float t2 = t * t, t3 = t2 * t;
        return _keys[i].Value + v0 * t + a0 / 2f * t2 + t3 * (10f * c - 4f * d + e / 2f + t * (-15f * c + 7f * d - e + t * (6f * c - 3f * d + e / 2f)));
    }

    /// <summary>The speeds with which the acceleration is the same on both sides of every key.</summary>
    private void Solve()
    {
        int n = _keys.Count;
        float[] speed = new float[n], pull = new float[n];
        bool Rests(int i) => i == 0 || i == n - 1 || _keys[i].Rests;
        float H(int i) => _keys[i + 1].Time - _keys[i].Time;
        float Way(int i) => (_keys[i + 1].Value - _keys[i].Value) / H(i);
        for (int round = 0; round < 40; round++)
            for (int i = 1; i < n - 1; i++)
                if (!Rests(i)) speed[i] = (3f * (Way(i - 1) / H(i - 1) + Way(i) / H(i)) - speed[i - 1] / H(i - 1) - speed[i + 1] / H(i)) / (2f / H(i - 1) + 2f / H(i));
        for (int i = 1; i < n - 1; i++)
            if (!Rests(i)) pull[i] = (2f * speed[i - 1] + 4f * speed[i] - 6f * Way(i - 1)) / H(i - 1);
        (_speed, _pull) = (speed, pull);
    }
}
