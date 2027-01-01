using System;
using System.Numerics;

namespace FieldTerminal.Core;

/// <summary>
/// The weapon on its way down for the PDA. How long the game takes for it depends on the weapon, so it is watched: the PDA comes up only when the
/// weapon is out of view, or has left the hands. Places are from the eyes, right, up and away from the player.
/// </summary>
public sealed class GunLeaves
{
    /// <summary>If the game never puts it away, the PDA comes after so many seconds all the same.</summary>
    public const float Longest = 2.5f;

    /// <summary>So much the hand has to sink before it counts. Some weapons are held below the view anyway.</summary>
    private const float Sinks = 0.08f;

    private float _highest = float.MinValue;

    public float Seconds { get; private set; }

    /// <summary>The way up is free. It stays so.</summary>
    public bool IsGone { get; private set; }

    public void Reset() => (_highest, Seconds, IsGone) = (float.MinValue, 0f, false);

    /// <param name="hand">The wrist that lowers it.</param>
    /// <param name="muzzle">Null: it has none.</param>
    /// <param name="fov">The camera's vertical field of view in degrees.</param>
    public void Look(Vector3 hand, Vector3? muzzle, float fov)
    {
        if (IsGone) return;
        _highest = Math.Max(_highest, hand.Y);
        float edge = (float)Math.Tan(fov * Math.PI / 360d);
        bool Below(Vector3 p) => p.Y < 0f && -p.Y > edge * p.Z;
        IsGone = _highest - hand.Y >= Sinks && Below(hand) && (muzzle is not { } end || Below(end));
    }

    /// <param name="empty">The game says that the hands hold nothing.</param>
    public void Update(bool empty, float seconds)
    {
        if (IsGone) return;
        Seconds += seconds;
        IsGone = empty || Seconds >= Longest;
    }
}
