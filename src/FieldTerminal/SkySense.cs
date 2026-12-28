using FieldTerminal.Core;
using UnityEngine;

namespace FieldTerminal;

// By JoelHauser.

/// <summary>
/// How much of the sky the player stands under, and whether the sun reaches him: looks up in many directions, two in a frame, and to the sun. The same in both versions
/// of the game, and nothing is read back from the graphics card, which does not tell day from night: with eye adaptation the game's picture is about as dark in both.
/// </summary>
internal sealed class SkySense
{
    private const int Ways = 32, Each = 2;
    private const float Far = 60f, SunFar = 150f;
    private static readonly Vector3[] Up = Directions();

    private readonly bool[] _free = new bool[Ways];
    private int _next, _count;
    private bool _known;

    /// <summary>0: under a roof, 1: nothing above.</summary>
    public float Open => (float)_count / Ways;
    public bool Sunlit { get; private set; }

    /// <param name="sun">The way to the sun.</param>
    public void Update(Vector3 eyes, Vector3 sun)
    {
        // All at once when the PDA is taken out, so that it is right from the start.
        for (int i = _known ? Each : Ways; i > 0; i--)
        {
            bool free = !Physics.Raycast(eyes, Up[_next], Far, Walls);
            if (free != _free[_next]) (_free[_next], _count) = (free, _count + (free ? 1 : -1));
            _next = (_next + 1) % Ways;
        }
        if (!_known || _next % 8 == 0) Sunlit = sun.y > 0.01f && !Physics.Raycast(eyes, sun, SunFar, Walls);
        _known = true;
    }

    public void Rest() => _known = false;

    /// <summary>Evenly over the sky, but what is above counts more than what is low, as for light that falls on the ground.</summary>
    private static Vector3[] Directions()
    {
        var ways = new Vector3[Ways];
        for (int i = 0; i < Ways; i++)
        {
            float part = (i * 13 % Ways + 0.5f) / Ways, flat = Mathf.Sqrt(part), turn = i * 13 % Ways * 2.399963f;
            ways[i] = new Vector3(flat * Mathf.Cos(turn), Mathf.Sqrt(1f - part), flat * Mathf.Sin(turn));
        }
        return ways;
    }

    private static int _walls;
    internal static int Walls => _walls != 0 ? _walls : _walls = LayerMask.GetMask("HighPolyCollider", "LowPolyCollider", "Terrain", "DoorLowPolyCollider");
}
