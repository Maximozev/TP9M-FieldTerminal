using HarmonyLib;
using UnityEngine;
#if !NETFRAMEWORK
using BepInEx.Unity.IL2CPP;
using EFT.CameraControl;
using RenderStackStructure.Core;
using RenderStackStructure.ImageEffects.AutoexposureStructure;
#endif

namespace FieldTerminal.Compat;

/// <summary>
/// CloudSix has its own eye adaptation, which makes the whole picture darker or brighter. This tells by how much, so that the screen can go the other way.
/// Without CloudSix nothing here does anything.
/// </summary>
internal static class EyeLight
{
#if NETFRAMEWORK
    private static Camera? _camera;
    private static PrismEffects? _effects;
    private static float _next;

    public static void Begin(Harmony harmony) { }

    /// <summary>How strongly the view is brightened. Null: it is not, or nobody can tell.</summary>
    public static float? Exposure(Camera camera)
    {
        // The camera, and what is on it, changes only between raids.
        if (_camera != camera || _effects == null && Time.time >= _next) (_camera, _effects, _next) = (camera, camera.GetComponent<PrismEffects>(), Time.time + 2f);
        return _effects != null && _effects.useExposure ? Core.ScreenLight.Exposure(_effects.exposureLowerLimit, _effects.exposureUpperLimit) : null;
    }
#else
    private static Material? _compose;
    private static int _seen = -10;
    private static bool _on;

    public static void Begin(Harmony harmony)
    {
        if (!IL2CPPChainloader.Instance.Plugins.ContainsKey("com.matsix.cloudsix")) return;
        try { harmony.Patch(AccessTools.DeclaredMethod(typeof(Autoexposure), nameof(Autoexposure.Render)), postfix: new HarmonyMethod(typeof(EyeLight), nameof(AfterExposure))); }
        catch (Exception e) { Plugin.Logger.LogWarning($"The screen does not follow the eye adaptation of CloudSix: {e.Message}"); return; }
        _on = true;
        Plugin.Logger.LogInfo("CloudSix found: the screen evens out its eye adaptation");
    }

    // Scopes have a camera of their own.
    private static void AfterExposure(Autoexposure __instance, ImageEffectContext context)
    {
        if (!CameraManager.Exist || context.Camera != CameraManager.Instance.Camera) return;
        (_compose, _seen) = (__instance._composeMaterial, Time.frameCount);
    }

    /// <summary>How strongly the view is brightened. Null: it is not, or nobody can tell.</summary>
    public static float? Exposure(Camera camera) => !_on || Time.frameCount - _seen > 2 || _compose == null ? null
        : Core.ScreenLight.Exposure(_compose.GetFloat(Autoexposure.ExposureLowerLimitId), _compose.GetFloat(Autoexposure.ExposureUpperLimitId));
#endif
}
