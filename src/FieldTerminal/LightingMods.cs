using BepInEx.Unity.IL2CPP;
using EFT;
using EFT.CameraControl;
using HarmonyLib;
using RenderStackStructure.Core;
using RenderStackStructure.ImageEffects.AutoexposureStructure;
using UnityEngine;
using UnityEngine.Rendering;

namespace FieldTerminal;

/// <summary>
/// Mods that change how the game handles light. Nothing in here does anything when none of them is installed.
/// CloudSix has its own eye adaptation, which makes the whole picture darker or brighter, so the screen goes the other way by as much.
/// TraceSix takes the own light of everything held in the hands away. The page is drawn after that, but the drops on the glass, which
/// show the page, would turn black.
/// </summary>
internal static class LightingMods
{
    private static bool _cloudSix, _traceSix;
    private static Material? _compose;
    private static int _seen = -10;

    public static void Begin(Harmony harmony)
    {
        _cloudSix = Has("com.matsix.cloudsix");
        _traceSix = Has("com.matsix.tracesix");
        if (_traceSix) Plugin.Logger.LogInfo("TraceSix found: drops on the screen keep their light");
        if (!_cloudSix) return;
        try { harmony.Patch(AccessTools.DeclaredMethod(typeof(Autoexposure), nameof(Autoexposure.Render)), postfix: new HarmonyMethod(typeof(LightingMods), nameof(AfterExposure))); }
        catch (Exception e) { Plugin.Logger.LogWarning($"The screen does not follow the eye adaptation of CloudSix: {e.Message}"); return; }
        Plugin.Logger.LogInfo("CloudSix found: the screen evens out its eye adaptation");
    }

    private static bool Has(string id) => IL2CPPChainloader.Instance.Plugins.ContainsKey(id);

    // Scopes have a camera of their own.
    private static void AfterExposure(Autoexposure __instance, ImageEffectContext context)
    {
        if (!CameraManager.Exist || context.Camera != CameraManager.Instance.Camera) return;
        (_compose, _seen) = (__instance._composeMaterial, Time.frameCount);
    }

    /// <summary>How strongly CloudSix brightens the view. Null: it does not, or is not there.</summary>
    public static float? Exposure
    {
        get
        {
            if (!_cloudSix || Time.frameCount - _seen > 2 || _compose == null) return null;
            return Core.ScreenLight.Exposure(_compose.GetFloat(Autoexposure.ExposureLowerLimitId), _compose.GetFloat(Autoexposure.ExposureUpperLimitId));
        }
    }

    // ---- The drops -------------------------------------------------------------------------------------------------------------

    // The game marks hands and what they hold in the picture, and TraceSix goes by that mark. It is taken off the drops just before.
    // Only the mark is written, no color and no depth. The idea and the way it is done are JoelHauser's (GlassPasses).
    private const CameraEvent BeforeLight = CameraEvent.AfterReflections; // after the game's snow, and TraceSix comes at BeforeLighting
    private const float TowardEye = 0.998f; // a hair closer along the line of sight, or its own depth would hide parts of it

    private static CommandBuffer? _buffer;
    private static Material? _unmark;
    private static Camera? _camera;

    /// <summary>Every frame, once the PDA is in its place.</summary>
    public static void Unmark(IEnumerable<(Mesh Mesh, Matrix4x4 Place)> drops)
    {
        if (!_traceSix) return;
        try
        {
            Camera? camera = CameraManager.Exist ? CameraManager.Instance.Camera : null;
            if (camera == null || camera.actualRenderingPath != RenderingPath.DeferredShading) { Leave(); return; }
            _buffer ??= new CommandBuffer { name = "FieldTerminal drops" };
            _buffer.Clear();
            Vector3 eye = camera.transform.position;
            bool any = false;
            foreach ((Mesh mesh, Matrix4x4 place) in drops)
            {
                if (!any) _buffer.SetRenderTarget(BuiltinRenderTextureType.GBuffer0, BuiltinRenderTextureType.CameraTarget);
                any = true;
                _buffer.DrawMesh(mesh, Closer(place, eye), _unmark ??= Make(), 0, 0);
            }
            if (!any) { Leave(); return; }
            if (_camera == camera) return;
            Leave();
            camera.AddCommandBuffer(BeforeLight, _buffer);
            _camera = camera;
        }
        catch (Exception e)
        {
            _traceSix = false;
            Leave();
            Plugin.Logger.LogWarning($"Drops on the screen can look black with TraceSix: {e}");
        }
    }

    /// <summary>The PDA is away, or nothing is on it.</summary>
    public static void Leave()
    {
        if (_camera != null && _buffer != null) _camera.RemoveCommandBuffer(BeforeLight, _buffer);
        _camera = null;
    }

    private static Matrix4x4 Closer(Matrix4x4 m, Vector3 eye)
    {
        const float s = TowardEye, rest = 1f - TowardEye;
        (m.m00, m.m01, m.m02, m.m03) = (m.m00 * s, m.m01 * s, m.m02 * s, m.m03 * s + eye.x * rest);
        (m.m10, m.m11, m.m12, m.m13) = (m.m10 * s, m.m11 * s, m.m12 * s, m.m13 * s + eye.y * rest);
        (m.m20, m.m21, m.m22, m.m23) = (m.m20 * s, m.m21 * s, m.m22 * s, m.m23 * s + eye.z * rest);
        return m;
    }

    private static Material Make()
    {
        // The only shader of the engine that lets a material say what mark and which colors it writes.
        Shader shader = Shader.Find("UI/Default") ?? throw new InvalidOperationException("no UI/Default");
        var material = new Material(shader) { name = "FieldTerminal no mark", hideFlags = HideFlags.DontUnloadUnusedAsset };
        material.SetInt("_Stencil", 0);
        material.SetInt("_StencilComp", (int)CompareFunction.Always);
        material.SetInt("_StencilOp", (int)StencilOp.Replace);
        material.SetInt("_StencilReadMask", 255);
        material.SetInt("_StencilWriteMask", 3); // the other bits are the engine's
        material.SetInt("_ColorMask", 0);
        material.SetInt("unity_GUIZTestMode", (int)CompareFunction.LessEqual); // on this material only
        return material;
    }
}
