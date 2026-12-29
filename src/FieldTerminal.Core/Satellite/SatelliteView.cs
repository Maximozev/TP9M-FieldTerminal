using System;

namespace FieldTerminal.Core.Satellite;

/// <summary>Which part of the map is on the page: its middle, how large, and how it is turned. Everything glides.</summary>
public sealed class SatelliteView
{
    public const float NotchFactor = 1.22f;
    /// <summary>How much of the way is seen by default, in metres across.</summary>
    private const float FirstSpan = 260f, IndoorSpan = 105f, LeastSpan = 45f;

    private float _wanted, _east, _north, _turn, _focusE, _focusN;
    private float _west, _south, _mapEast, _mapNorth;
    private float _drawnE, _drawnN, _drawnScale = 1f, _drawnTurn;
    private bool _indoors, _isNew;
    private float _outside; // the zoom before going in

    public float Wide { get; private set; } = 400f;
    public float High { get; private set; } = 200f;
    /// <summary>Units of the page for a metre.</summary>
    public float Scale { get; private set; }
    public float East => _east;
    public float North => _north;
    /// <summary>What points up, in degrees clockwise from north.</summary>
    public float Turn => _turn;
    public bool IsMoved { get; private set; }
    public float Least { get; private set; } = 0.1f;
    public float Most { get; private set; } = 9f;
    public float Wanted => _wanted;
    public bool IsZooming => MathF.Abs(Scale / _wanted - 1f) > 0.002f;
    /// <summary>Like Level, but where the zoom is on its way there.</summary>
    public float LevelNow => Scale <= 0f ? Level : Math.Clamp(MathF.Log(Scale / Least) / MathF.Log(Most / Least), 0f, 1f);
    public float Level => Math.Clamp(MathF.Log(_wanted / Least) / MathF.Log(Most / Least), 0f, 1f);

    public void Resize(float wide, float high)
    {
        (Wide, High) = (MathF.Max(20f, wide), MathF.Max(20f, high));
        Range();
    }

    /// <summary>Another map: from the start again, with the zoom kept.</summary>
    public void Open(float west, float south, float east, float north)
    {
        (_west, _south, _mapEast, _mapNorth) = (west, south, east, north);
        (_east, _north) = ((west + east) / 2f, (south + north) / 2f);
        (_indoors, IsMoved, _isNew) = (false, false, true);
        if (_outside > 0f) (_wanted, _outside) = (_outside, 0f); // the last raid ended in a building
        Range();
    }

    private void Range()
    {
        float wide = MathF.Max(1f, _mapEast - _west), high = MathF.Max(1f, _mapNorth - _south);
        Most = Wide / LeastSpan;
        Least = MathF.Min(MathF.Min(Wide / wide, High / high), Most / 3f);
        if (_wanted <= 0f) _wanted = Wide / FirstSpan;
        _wanted = Math.Clamp(_wanted, Least, Most);
        Scale = Scale <= 0f ? _wanted : Math.Clamp(Scale, Least, Most);
    }

    public bool Zoom(float notches, float right, float up) => To(_wanted * MathF.Pow(NotchFactor, notches), right, up);
    public bool ZoomTo(float level) => To(Least * MathF.Pow(Most / Least, Math.Clamp(level, 0f, 1f)), 0f, 0f);

    private bool To(float wanted, float right, float up)
    {
        float before = _wanted;
        _wanted = Math.Clamp(wanted, Least, Most);
        _outside = 0f; // the player's own choice: nothing to go back to
        if (IsMoved) (_focusE, _focusN) = Under(right, up);
        return MathF.Abs(before - _wanted) > before * 0.0001f;
    }

    /// <summary>Closer in a building, and back again outside, unless the player zooms.</summary>
    public void Enter(bool indoors, bool zooms)
    {
        if (indoors == _indoors) return;
        _indoors = indoors;
        if (indoors)
        {
            float near = Math.Clamp(Wide / IndoorSpan, Least, Most);
            if (!zooms || IsMoved || _wanted >= near) return;
            (_outside, _wanted) = (_wanted, near);
        }
        else if (_outside > 0f)
        {
            if (!IsMoved) _wanted = Math.Clamp(_outside, Least, Most);
            _outside = 0f;
        }
    }

    /// <summary>What lies at a point of the page, from its middle.</summary>
    public (float East, float North) Under(float right, float up)
    {
        (float sin, float cos) = Sides();
        return (_east + (right * cos + up * sin) / Scale, _north + (up * cos - right * sin) / Scale);
    }

    /// <summary>Where a place is on the page, from its middle.</summary>
    public (float Right, float Up) At(float east, float north)
    {
        (float sin, float cos) = Sides();
        float e = (east - _east) * Scale, n = (north - _north) * Scale;
        return (e * cos - n * sin, e * sin + n * cos);
    }

    private (float Sin, float Cos) Sides() => (MathF.Sin(_turn * MathF.PI / 180f), MathF.Cos(_turn * MathF.PI / 180f));

    public void Pan(float right, float up)
    {
        if (!IsMoved) { IsMoved = true; (_focusE, _focusN) = (_east, _north); }
        (float e, float n) = Under(-right, -up);
        float toE = Math.Clamp(e, _west, _mapEast), toN = Math.Clamp(n, _south, _mapNorth);
        _focusE += toE - _east;
        _focusN += toN - _north;
        (_east, _north) = (toE, toN);
    }

    public bool Follow()
    {
        if (!IsMoved) return false;
        IsMoved = false;
        return true;
    }

    /// <summary>Glides on. Returns true when that can be seen, compared with what was drawn last.</summary>
    /// <param name="turn">What should point up.</param>
    public bool Step(float deltaTime, Standing? me, float turn)
    {
        float scale = Scale;
        float part = 1f - MathF.Exp(-14f * deltaTime);
        Scale = IsZooming ? Scale + (_wanted - Scale) * part : _wanted;
        float away = Degrees(turn - _turn);
        _turn = MathF.Abs(away) < 0.3f ? turn : _turn + away * part;
        if (IsMoved)
        {
            if (scale != Scale && scale > 0f)
            {
                _east = Math.Clamp(_focusE + (_east - _focusE) * (scale / Scale), _west, _mapEast);
                _north = Math.Clamp(_focusN + (_north - _focusN) * (scale / Scale), _south, _mapNorth);
            }
        }
        else if (me is { } at)
        {
            float farE = at.East - _east, farN = at.North - _north;
            // Back to the player in one glide. While following it stays right on them.
            float follow = _isNew || MathF.Abs(farE) + MathF.Abs(farN) < 8f / Scale ? 1f : part;
            _east += farE * follow;
            _north += farN * follow;
            _isNew = false;
        }
        const float little = 0.15f; // of a unit of the page: half a pixel
        return MathF.Abs(_east - _drawnE) * Scale > little || MathF.Abs(_north - _drawnN) * Scale > little || MathF.Abs(Scale / _drawnScale - 1f) > 0.0005f || MathF.Abs(Degrees(_turn - _drawnTurn)) > 0.1f;
    }

    public void Drawn() => (_drawnE, _drawnN, _drawnScale, _drawnTurn) = (_east, _north, Scale, _turn);

    public static float Degrees(float d) => ((d + 180f) % 360f + 360f) % 360f - 180f;
}
