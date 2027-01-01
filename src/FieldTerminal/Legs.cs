using EFT;
using UnityEngine;

namespace FieldTerminal;

/// <summary>Where the player's legs are in a step. What is held in both hands sways with them.</summary>
internal static class Legs
{
    private static Player? _of;
    private static Transform? _left, _right;

    /// <summary>How far the left knee is in front of the right one, in metres. 0 when that cannot be seen.</summary>
    public static float Apart(Player player, Vector3 ahead)
    {
        if (_of != player || _left == null || _right == null)
        {
            _of = player;
            (_left, _right) = (player.PlayerBones?.LeftThigh2?.Original, player.PlayerBones?.RightThigh2?.Original);
            if (_left == null || _right == null) return 0f;
        }
        Vector3 between = _left.position - _right.position;
        float long_ = Mathf.Sqrt(ahead.x * ahead.x + ahead.z * ahead.z);
        return long_ > 0.01f ? (between.x * ahead.x + between.z * ahead.z) / long_ : 0f;
    }
}
