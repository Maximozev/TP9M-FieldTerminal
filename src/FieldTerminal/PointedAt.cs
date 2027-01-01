using UnityEngine;

namespace FieldTerminal;

/// <summary>The place that the player looks at.</summary>
internal static class PointedAt
{
    private const float Far = 800f;

    /// <summary>Null: the sky.</summary>
    public static Vector3? Ahead(Transform eyes) => Physics.Raycast(eyes.position, eyes.forward, out RaycastHit hit, Far, SkySense.Walls) ? hit.point : null;
}
