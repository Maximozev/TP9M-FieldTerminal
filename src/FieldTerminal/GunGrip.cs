using EFT;
using FieldTerminal.Core;
using HarmonyLib;
using UnityEngine;

namespace FieldTerminal;

/// <summary>
/// Holds the left hand at the weapon that comes back after the PDA, see GunHand. Only the game's mark for the hand is moved, and only while the game places the
/// arms, so the arm, the fingers and a foregrip are as the game does them.
/// </summary>
internal static class GunGrip
{
    private static readonly AccessTools.FieldRef<Player, Transform[]> Markers = AccessTools.FieldRefAccess<Player, Transform[]>("_markers"),
        Places = AccessTools.FieldRefAccess<Player, Transform[]>("_gripReferences"), Grips = AccessTools.FieldRefAccess<Player, Transform[]>("_ikTargets");
    private static readonly GunHand Hand = new();
    private static IntPtr _player;
    private static (Transform Mark, Vector3 At, Quaternion Turn)? _moved;
    private static bool _failed;

    public static void Patch(Harmony harmony) =>
        PdaInInventory.Try(harmony, typeof(Player), nameof(Player.VisualPass), new HarmonyMethod(typeof(GunGrip), nameof(Before)), new HarmonyMethod(typeof(GunGrip), nameof(After)));

    /// <summary>The game was asked for the weapon.</summary>
    public static void Begin(Player player)
    {
        if (_failed) return;
        _player = player.Pointer;
        Hand.Begin();
    }

    public static void End() => Hand.Reset();

    private static void Before(Player __instance)
    {
        if (!Hand.IsOn || __instance.Pointer != _player) return;
        try
        {
            Transform? mark = Markers(__instance)[0], place = Places(__instance)[0], grip = Grips(__instance)?[0];
            bool there = mark != null && place != null && grip != null && __instance.HandsController?.TryCast<Player.FirearmController>() != null;
            Hand.Step(there ? Vector3.Distance(mark!.position, place!.position) : null, Time.deltaTime);
            if (!Hand.IsOn && Hand.Seconds > 0f) ActionLog.Did($"left hand held at the weapon for {Hand.Seconds:F2} s, the game's own was up to {Hand.Furthest * 100f:F0} cm away and {(Hand.Came ? "came by itself" : "did not come")}");
            if (!there || Hand.Weight <= 0f) return;
            _moved = (mark!, mark!.localPosition, mark.localRotation);
            float weight = Mathf.SmoothStep(0f, 1f, Hand.Weight);
            mark.position = Vector3.Lerp(mark.position, place!.position, weight);
            mark.rotation = Quaternion.Slerp(mark.rotation, place.rotation, weight);
        }
        catch (Exception e) { Fail(e); }
    }

    private static void After()
    {
        if (_moved is not { } moved) return;
        _moved = null;
        try
        {
            if (moved.Mark == null) return;
            moved.Mark.localPosition = moved.At;
            moved.Mark.localRotation = moved.Turn;
        }
        catch (Exception e) { Fail(e); }
    }

    private static void Fail(Exception e)
    {
        _failed = true;
        Hand.Reset();
        Plugin.Logger.LogWarning($"The left hand comes to the weapon as the game does it: {e}");
    }
}
