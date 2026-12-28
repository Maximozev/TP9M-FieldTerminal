namespace FieldTerminal.Core;

// Smooth blending of pose values.
public readonly record struct Pose(float X, float Y, float Z, float Pitch, float Yaw, float Roll, float HandAngle, float Grip, float Weight, float Belt)
{
    public static Pose Lerp(Pose a, Pose b, float t) => new(
        a.X + (b.X - a.X) * t,
        a.Y + (b.Y - a.Y) * t,
        a.Z + (b.Z - a.Z) * t,
        a.Pitch + (b.Pitch - a.Pitch) * t,
        a.Yaw + (b.Yaw - a.Yaw) * t,
        a.Roll + (b.Roll - a.Roll) * t,
        a.HandAngle + (b.HandAngle - a.HandAngle) * t,
        a.Grip + (b.Grip - a.Grip) * t,
        a.Weight + (b.Weight - a.Weight) * t,
        a.Belt + (b.Belt - a.Belt) * t);

    /// <summary>So much of b on top of a.</summary>
    public static Pose Add(Pose a, Pose b, float amount) => new(a.X + b.X * amount, a.Y + b.Y * amount, a.Z + b.Z * amount,
        a.Pitch + b.Pitch * amount, a.Yaw + b.Yaw * amount, a.Roll + b.Roll * amount,
        a.HandAngle + b.HandAngle * amount, a.Grip + b.Grip * amount, a.Weight + b.Weight * amount, a.Belt + b.Belt * amount);
}

// Easing used between two keys.
// Flow is a curve through all the keys: it does not stop at each one and never overshoots.
public enum Ease { Linear, In, Out, InOut, Flow, Sweep }

// State of the device animation.
public enum PosePhase { Hidden, Drawing, Holding, PuttingAway }

// One key of a pose timeline.
public readonly record struct PoseKey(float Time, Pose Pose, Ease Ease);

// A timed sequence of poses.
public sealed class PoseTimeline
{
    private readonly PoseKey[] _keys;

    public PoseTimeline(IEnumerable<PoseKey> keys)
    {
        var list = new List<PoseKey>();
        foreach (var key in keys)
        {
            if (list.Count > 0 && key.Time <= list[list.Count - 1].Time)
                throw new ArgumentException("key times must increase");
            list.Add(key);
        }
        if (list.Count == 0) throw new ArgumentException("timeline needs at least one key");
        _keys = list.ToArray();
    }

    public float Duration => _keys[_keys.Length - 1].Time;

    public Pose Sample(float time)
    {
        if (time <= _keys[0].Time) return _keys[0].Pose;
        if (time >= _keys[_keys.Length - 1].Time) return _keys[_keys.Length - 1].Pose;

        int i = 0;
        while (i + 1 < _keys.Length && _keys[i + 1].Time <= time) i++;
        PoseKey a = _keys[i];
        PoseKey b = _keys[i + 1];
        float u = (time - a.Time) / (b.Time - a.Time);
        if (b.Ease != Ease.Flow) return Pose.Lerp(a.Pose, b.Pose, EaseValue(u, b.Ease));

        return new Pose(
            Flow(i, u, p => p.X), Flow(i, u, p => p.Y), Flow(i, u, p => p.Z),
            Flow(i, u, p => p.Pitch), Flow(i, u, p => p.Yaw), Flow(i, u, p => p.Roll),
            Flow(i, u, p => p.HandAngle), Flow(i, u, p => p.Grip), Flow(i, u, p => p.Weight), Flow(i, u, p => p.Belt));
    }

    private float Flow(int i, float u, Func<Pose, float> field)
    {
        float length = _keys[i + 1].Time - _keys[i].Time, u2 = u * u, u3 = u2 * u;
        return (2f * u3 - 3f * u2 + 1f) * field(_keys[i].Pose) + (u3 - 2f * u2 + u) * length * Speed(i, field)
             + (3f * u2 - 2f * u3) * field(_keys[i + 1].Pose) + (u3 - u2) * length * Speed(i + 1, field);
    }

    // Speed at a key: 0 at the ends and where the value turns around, else between the speeds on both sides.
    private float Speed(int i, Func<Pose, float> field)
    {
        if (i == 0 || i == _keys.Length - 1) return 0f;
        float before = Slope(i - 1, field), after = Slope(i, field);
        return before * after <= 0f ? 0f : 2f * before * after / (before + after);
    }

    private float Slope(int i, Func<Pose, float> field) =>
        (field(_keys[i + 1].Pose) - field(_keys[i].Pose)) / (_keys[i + 1].Time - _keys[i].Time);

    /// <summary>One whole movement from rest to rest, as a hand makes it: speed rises and falls once, without a jerk. By JoelHauser.</summary>
    public static float Sweep(float u) => u * u * u * (10f + u * (-15f + 6f * u));

    private static float EaseValue(float u, Ease ease) => ease switch
    {
        Ease.In => u * u,
        Ease.Out => 1f - (1f - u) * (1f - u),
        Ease.InOut => u * u * (3f - 2f * u),
        Ease.Sweep => Sweep(u),
        _ => u
    };
}

// Drives the draw, hold, aim and put away poses of the device.
public sealed class PosePlayer
{
    private readonly PoseTimeline _draw;
    private readonly PoseTimeline _putAway;
    private readonly Pose _hold;
    private readonly Pose _aim;
    private readonly float _grabTime;
    private readonly float _releaseTime;
    private readonly float _aimSeconds;

    private float _time;
    private float _speed = 1f; // of putting away
    private float _aimAmount;
    private Pose _fadeFrom;
    private float _fadeElapsed;
    private float _fadeLength;
    private bool _fading;

    public PosePhase Phase { get; private set; }
    public Pose Current { get; private set; }
    public bool DeviceVisible { get; private set; }
    /// <summary>The left hand is at the belt and waits.</summary>
    public bool Waits { get; private set; }

    private const float GrabMargin = 0.1f;

    public PosePlayer(PoseTimeline draw, PoseTimeline putAway, Pose hold, Pose aim, float grabTime, float releaseTime, float aimSeconds)
    {
        _draw = draw;
        _putAway = putAway;
        _hold = hold;
        _aim = aim;
        _grabTime = grabTime;
        _releaseTime = releaseTime;
        _aimSeconds = aimSeconds;
        Phase = PosePhase.Hidden;
        DeviceVisible = false;
        _time = 0f;
        _aimAmount = 0f;
        _fading = false;
        Current = HiddenPose();
    }

    private Pose HiddenPose() => new(_hold.X, _hold.Y, _hold.Z, _hold.Pitch, _hold.Yaw, _hold.Roll, _hold.HandAngle, _hold.Grip, 0f, _hold.Belt);

    private static float Smooth(float s) => s * s * (3f - 2f * s);

    private Pose BasePose() => Phase switch
    {
        PosePhase.Drawing => _draw.Sample(_time),
        PosePhase.PuttingAway => _putAway.Sample(_time),
        PosePhase.Holding => Pose.Lerp(_hold, _aim, Smooth(_aimAmount)),
        _ => HiddenPose()
    };

    private void Refresh()
    {
        DeviceVisible = Phase switch
        {
            PosePhase.Drawing => _time >= _grabTime,
            PosePhase.Holding => true,
            PosePhase.PuttingAway => _time < _releaseTime,
            _ => false
        };

        Pose basePose = BasePose();
        Current = _fading ? Pose.Lerp(_fadeFrom, basePose, Smooth(_fadeElapsed / _fadeLength)) : basePose;
    }

    private void StartFade(float length)
    {
        _fadeFrom = Current;
        _fadeElapsed = 0f;
        _fadeLength = length;
        _fading = true;
    }

    private void EndFade()
    {
        _fading = false;
        _fadeElapsed = 0f;
        _fadeLength = 0f;
    }

    public void Draw()
    {
        if (Phase == PosePhase.Drawing || Phase == PosePhase.Holding) return;

        if (Phase == PosePhase.Hidden)
        {
            Phase = PosePhase.Drawing;
            _time = 0f;
            _aimAmount = 0f;
            EndFade();
        }
        else if (DeviceVisible)
        {
            Phase = PosePhase.Holding;
            _aimAmount = 0f;
            StartFade(0.35f);
        }
        else
        {
            Phase = PosePhase.Drawing;
            _time = 0f;
            _aimAmount = 0f;
            StartFade(0.25f);
        }

        Refresh();
    }

    /// <param name="speed">1 is calm. Asking again while it is on its way can only make it faster.</param>
    public void PutAway(float speed = 1f)
    {
        if (Phase == PosePhase.PuttingAway && speed > _speed) _speed = speed;
        if (Phase == PosePhase.Hidden || Phase == PosePhase.PuttingAway) return;
        _speed = speed;
        Waits = false;

        if (DeviceVisible)
        {
            Phase = PosePhase.PuttingAway;
            _time = 0f;
            StartFade(0.25f);
        }
        else
        {
            Phase = PosePhase.PuttingAway;
            _time = _releaseTime;
            StartFade(0.25f);
        }

        Refresh();
    }

    /// <param name="handsFull">The other hand still puts a weapon away: the left one waits at the belt before it takes the device.</param>
    public void Update(float deltaTime, bool aiming, bool handsFull = false)
    {
        if (_fading)
        {
            _fadeElapsed += deltaTime;
            if (_fadeElapsed >= _fadeLength) EndFade();
        }

        switch (Phase)
        {
            case PosePhase.Drawing:
                float before = _time;
                _time += deltaTime;
                Waits = handsFull && !DeviceVisible && _time > _grabTime - GrabMargin;
                if (Waits) _time = Math.Max(before, _grabTime - GrabMargin);
                if (_time >= _draw.Duration)
                {
                    Phase = PosePhase.Holding;
                    _time = 0f;
                    _aimAmount = 0f;
                }
                break;

            case PosePhase.PuttingAway:
                _time += deltaTime * _speed;
                if (_time >= _putAway.Duration) Cancel();
                break;

            case PosePhase.Holding:
                float step = _aimSeconds > 0f ? deltaTime / _aimSeconds : 1f;
                _aimAmount += aiming ? step : -step;
                if (_aimAmount > 1f) _aimAmount = 1f;
                if (_aimAmount < 0f) _aimAmount = 0f;
                break;
        }

        Refresh();
    }

    public void Cancel()
    {
        Phase = PosePhase.Hidden;
        DeviceVisible = Waits = false;
        _time = 0f;
        _aimAmount = 0f;
        EndFade();
        Current = HiddenPose();
    }
}
