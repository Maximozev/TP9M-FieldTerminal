namespace FieldTerminal.Core;

// Smooth blending of pose values.
public readonly record struct Pose(float X, float Y, float Z, float Pitch, float Yaw, float Roll, float HandAngle, float Grip, float Weight, float Away)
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
        a.Away + (b.Away - a.Away) * t);

    /// <summary>a + b * t, for every value.</summary>
    public static Pose Add(Pose a, Pose b, float t) => new(a.X + b.X * t, a.Y + b.Y * t, a.Z + b.Z * t, a.Pitch + b.Pitch * t, a.Yaw + b.Yaw * t,
        a.Roll + b.Roll * t, a.HandAngle + b.HandAngle * t, a.Grip + b.Grip * t, a.Weight + b.Weight * t, a.Away + b.Away * t);
}

// Easing used between two keys.
// Flow is a curve through all the keys: it does not stop at each one and never overshoots.
// Sweep is one whole movement from rest to rest, as a hand makes it: speed rises and falls once, without a jerk anywhere.
public enum Ease { Linear, In, Out, InOut, Flow, Sweep }

// State of the device animation.
public enum PosePhase { Hidden, Drawing, Holding, PuttingAway }

// One key of a pose timeline.
// Via: a sweep bends towards this pose on its way. Early: above 0 it is quick at first and settles for longer.
public readonly record struct PoseKey(float Time, Pose Pose, Ease Ease, Pose? Via = null, float Early = 0f);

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
        if (b.Ease == Ease.Sweep)
        {
            float v = u + b.Early * u * (1f - u), s = v * v * v * (10f + v * (-15f + 6f * v));
            return b.Via is { } via ? Pose.Lerp(Pose.Lerp(a.Pose, via, s), Pose.Lerp(via, b.Pose, s), s) : Pose.Lerp(a.Pose, b.Pose, s);
        }
        if (b.Ease != Ease.Flow) return Pose.Lerp(a.Pose, b.Pose, EaseValue(u, b.Ease));

        return new Pose(
            Flow(i, u, p => p.X), Flow(i, u, p => p.Y), Flow(i, u, p => p.Z),
            Flow(i, u, p => p.Pitch), Flow(i, u, p => p.Yaw), Flow(i, u, p => p.Roll),
            Flow(i, u, p => p.HandAngle), Flow(i, u, p => p.Grip), Flow(i, u, p => p.Weight), Flow(i, u, p => p.Away));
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

    private static float EaseValue(float u, Ease ease) => ease switch
    {
        Ease.In => u * u,
        Ease.Out => 1f - (1f - u) * (1f - u),
        Ease.InOut => u * u * (3f - 2f * u),
        _ => u
    };
}

// Drives the draw, hold and put away poses of the device.
public sealed class PosePlayer
{
    private readonly PoseTimeline _draw;
    private readonly PoseTimeline _putAway;
    private readonly Pose _hold;
    private readonly float _grabTime;
    private readonly float _releaseTime;

    private float _time;
    private float _speed = 1f; // of putting away

    // After a change of plans the device keeps its speed and glides over to the new way: this is how far off that way
    // it was, and how quickly it was leaving it.
    private const float Settle = 14f;
    private Pose _off, _offSpeed, _speedNow;
    private float _offTime;
    private bool _gliding;

    public PosePhase Phase { get; private set; }
    public Pose Current { get; private set; }
    public bool DeviceVisible { get; private set; }

    /// <summary>On its way out it stays below, in the hand, for as long as this is set. Once it is coming up this changes nothing.</summary>
    public bool Waits { get; set; }

    public bool IsWaiting => Waits && Phase == PosePhase.Drawing && _time == _grabTime;

    /// <summary>Seconds into taking out or putting away.</summary>
    public float Seconds => _time;

    public PosePlayer(PoseTimeline draw, PoseTimeline putAway, Pose hold, float grabTime, float releaseTime)
    {
        _draw = draw;
        _putAway = putAway;
        _hold = hold;
        _grabTime = grabTime;
        _releaseTime = releaseTime;
        Phase = PosePhase.Hidden;
        DeviceVisible = false;
        _time = 0f;
        _gliding = false;
        Current = HiddenPose();
    }

    private Pose HiddenPose() => new(_hold.X, _hold.Y, _hold.Z, _hold.Pitch, _hold.Yaw, _hold.Roll, _hold.HandAngle, _hold.Grip, 0f, _hold.Away);

    private Pose BasePose() => Phase switch
    {
        PosePhase.Drawing => _draw.Sample(_time),
        PosePhase.PuttingAway => _putAway.Sample(_time),
        PosePhase.Holding => _hold,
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

        Pose way = BasePose();
        if (_gliding)
        {
            float left = MathF.Exp(-Settle * _offTime);
            way = Pose.Add(Pose.Add(way, _off, (1f + Settle * _offTime) * left), _offSpeed, _offTime * left);
            way = way with { Grip = Math.Clamp(way.Grip, 0f, 1f), Weight = Math.Clamp(way.Weight, 0f, 1f), Away = Math.Clamp(way.Away, 0f, 1f) };
        }
        Current = way;
    }

    /// <summary>To be called when the phase has just changed: goes on from where the device is, as fast as it was moving.</summary>
    private void Glide()
    {
        const float step = 0.01f;
        Pose way = BasePose();
        float before = _time;
        if (Phase is PosePhase.Drawing or PosePhase.PuttingAway) _time += step * (Phase == PosePhase.PuttingAway ? _speed : 1f);
        Pose waySpeed = Pose.Add(BasePose(), way, -1f);
        _time = before;
        _off = Pose.Add(Current, way, -1f);
        _offSpeed = Pose.Add(_speedNow, waySpeed, -1f / step);
        _offTime = 0f;
        _gliding = true;
    }

    private void EndGlide() => _gliding = false;

    public void Draw()
    {
        if (Phase == PosePhase.Drawing || Phase == PosePhase.Holding) return;

        if (Phase == PosePhase.Hidden)
        {
            Phase = PosePhase.Drawing;
            _time = 0f;
            EndGlide();
        }
        else if (DeviceVisible)
        {
            Phase = PosePhase.Holding;
            Glide();
        }
        else
        {
            Phase = PosePhase.Drawing;
            _time = 0f;
            Glide();
        }

        Refresh();
    }

    /// <param name="speed">1 is calm. Asking again while it is on its way can only make it faster.</param>
    /// <param name="after">So many seconds it stays where it is first, at this speed: held close to the eyes it has to go back before it goes down.</param>
    public void PutAway(float speed = 1f, float after = 0f)
    {
        if (Phase == PosePhase.PuttingAway && speed > _speed) _speed = speed;
        if (Phase == PosePhase.Hidden || Phase == PosePhase.PuttingAway) return;
        _speed = speed;

        if (DeviceVisible)
        {
            // Turning back on the way up goes on from the same height, not from in front of the eyes.
            _time = Phase == PosePhase.Drawing ? Nearest() : 0f;
            if (_time < DeviceTimes.Lower) _time -= after;
            Phase = PosePhase.PuttingAway;
            Glide();
        }
        else
        {
            Phase = PosePhase.PuttingAway;
            _time = _releaseTime;
            Glide();
        }

        Refresh();
    }

    /// <summary>The time in putting away, before the hand lets go, at which the device is closest to where it is now.</summary>
    private float Nearest()
    {
        float best = 0f, least = float.MaxValue;
        for (float t = 0f; t < _releaseTime; t += 0.02f)
        {
            Pose p = _putAway.Sample(t);
            float x = p.X - Current.X, y = p.Y - Current.Y, z = p.Z - Current.Z, turn = (p.Pitch - Current.Pitch) / 200f, over = (p.Yaw - Current.Yaw) / 600f, away = x * x + y * y + z * z + turn * turn + over * over;
            if (away >= least) continue;
            least = away;
            best = t;
        }
        return best;
    }

    public void Update(float deltaTime)
    {
        Pose last = Current;
        if (_gliding)
        {
            _offTime += deltaTime;
            if (_offTime * Settle > 9f) EndGlide();
        }

        switch (Phase)
        {
            case PosePhase.Drawing:
                _time = Waits && _time <= _grabTime ? Math.Min(_time + deltaTime, _grabTime) : _time + deltaTime;
                if (_time >= _draw.Duration)
                {
                    Phase = PosePhase.Holding;
                    _time = 0f;
                }
                break;

            case PosePhase.PuttingAway:
                _time += deltaTime * _speed;
                if (_time >= _putAway.Duration) Cancel();
                break;
        }

        Refresh();
        if (deltaTime > 0.0001f) _speedNow = Pose.Add(default, Pose.Add(Current, last, -1f), 1f / deltaTime);
    }

    public void Cancel()
    {
        Phase = PosePhase.Hidden;
        DeviceVisible = false;
        _time = 0f;
        EndGlide();
        _speedNow = default;
        Current = HiddenPose();
    }
}
