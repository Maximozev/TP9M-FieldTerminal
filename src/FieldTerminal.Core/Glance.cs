namespace FieldTerminal.Core;

/// <summary>
/// A quick look: the PDA is there for as long as its key is held. With a long gun in the hands a short press still means both hands, so there it is only known
/// when the key comes up or stays down. With the pistol the PDA comes at once, and staying on the key makes a quick look of it.
/// </summary>
public sealed class Glance
{
    /// <summary>With a long gun: held for so long it is a quick look.</summary>
    public const float After = 0.2f;
    /// <summary>With the pistol: held for so long the PDA goes away again with the key.</summary>
    public const float Stays = 0.45f;

    public enum Does { Nothing, /* the usual press of the key, a moment late */ Press, Begin, End, /* it would begin now, but not with these arms */ Refused }

    private float _since = -1f;

    /// <summary>The PDA is out for as long as the key is down.</summary>
    public bool IsOn { get; private set; }
    /// <summary>The key is down, and it is not known yet what is meant. Until then the press does not count.</summary>
    public bool Waits { get; private set; }

    /// <param name="pressed">The key went down in this frame.</param>
    /// <param name="held">It is down.</param>
    /// <param name="longGun">A long gun is in the hands and the PDA is away, or on its way there: a second look may follow at once.</param>
    /// <param name="away">The PDA is away.</param>
    /// <param name="free">It could come out beside the gun now.</param>
    /// <param name="beside">It is out in the left hand.</param>
    /// <param name="tired">The arms cannot hold a long gun in one hand now.</param>
    public Does Step(bool pressed, bool held, bool longGun, bool away, bool free, bool beside, float now, bool tired = false)
    {
        if (IsOn)
        {
            if (held) return Does.Nothing;
            Cancel();
            return Does.End;
        }
        if (pressed)
        {
            Waits = longGun;
            _since = away || longGun ? now : -1f;
            return Does.Nothing;
        }
        if (_since < 0f) return Does.Nothing;
        float time = now - _since;
        if (!held)
        {
            bool late = Waits && time < Stays; // longer than that it was a look that never came
            Cancel();
            return late ? Does.Press : Does.Nothing;
        }
        if (Waits)
        {
            if (time < After) return Does.Nothing;
            if (tired) { Cancel(); return Does.Refused; }
            if (!free) return Does.Nothing;
            (Waits, IsOn, _since) = (false, true, -1f);
            return Does.Begin;
        }
        if (time >= Stays) (IsOn, _since) = (beside, -1f);
        return Does.Nothing;
    }

    public void Cancel() => (_since, Waits, IsOn) = (-1f, false, false);
}
