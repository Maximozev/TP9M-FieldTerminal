using System;

namespace FieldTerminal.Core.Satellite;

/// <summary>Up and down through a building by hand. Above its highest floor lies the view from above, which is 0 as everywhere else. By JoelHauser.</summary>
public static class FloorSteps
{
    /// <param name="floors">Lowest first.</param>
    /// <param name="now">The one that is shown.</param>
    /// <returns>The same one at either end.</returns>
    public static int Step(int[] floors, int now, int by)
    {
        int at = Array.IndexOf(floors, now), to = Math.Clamp((at < 0 ? floors.Length : at) + by, 0, floors.Length);
        return to == floors.Length ? 0 : floors[to];
    }

    /// <param name="ground">The one that one walks into from outside. 0: not known.</param>
    public static string Name(int[] floors, int ground, int floor)
    {
        int at = Array.IndexOf(floors, floor);
        if (at < 0) return "From above";
        int lowest = Math.Max(0, Array.IndexOf(floors, ground));
        at -= lowest;
        return at < 0 ? at == -1 && lowest == 1 ? "Basement" : $"Basement {-at}" : at == 0 ? "Ground floor" : $"Floor {at + 1}";
    }
}
