using EFT.CameraControl;
using UnityEngine;
using UnityEngine.Rendering;

namespace FieldTerminal;

/// <summary>
/// What is done to the glass and the drops between the game's own steps of drawing. The game marks hands and what they hold
/// in the picture, and others go by that mark, so the glass needs two different ones:
/// - The snow of winter falls on everything without the mark of the hands. The case has it, but the shader of the glass and
///   the drops cannot give one, and in 4.1 (Unity 2022) drawing them wipes out that of the case behind them. So they get it
///   back when all surfaces are drawn, just before the snow.
/// - From then on they must not have it. The page is light that the glass gives by itself, as a monitor on a wall does. Lighting
///   mods take the light of its own away from everything marked as held: TraceSix paints it black before the lamps (or dims
///   it to the light around it). Without a mark they leave it alone, whatever they are called and however they are set.
/// Snow and drops on the case do not glow. They keep the mark and are lit as the case and the hands are, or they would stay
/// bright on a case that such a mod makes darker.
/// Only the mark is written there, no colour and no depth. The game's own lighting does not ask for it.
/// The third thing is the player's own dark shape in the glass, see GlassShadow. It takes the shine away for lamps too, but
/// only where he stands between them and the glass.
/// It sits on the PDA itself, so it works while that is out.
/// </summary>
internal sealed class GlassPasses(IntPtr pointer) : MonoBehaviour(pointer)
{
    private const int Hands = 2, MarkBits = 3; // what the case has as _StencilType; the other bits are the engine's
    private const float TowardEye = 0.998f; // a hair closer along the line of sight, or its own depth would hide parts of it
    private const CameraEvent BeforeSnow = CameraEvent.AfterGBuffer; // the snow comes at BeforeReflections, in 5.0 too (its asset RenderingOrder says so)
    private const CameraEvent BeforeLight = CameraEvent.AfterReflections; // TraceSix clears at BeforeLighting

    private static bool _told;

    private readonly List<(MeshRenderer Renderer, MeshFilter Filter, bool Glows)> _wet = [];
    private CommandBuffer? _snow, _light;
    private Material? _hands, _none, _dark;
    private Camera? _camera;
    private bool _winter;
    private float _nextLook;
    private Camera.CameraCallback? _before; // 5.0: only the very delegate that was added can be taken out again

    public GlassShadow? Shadow { get; set; }

    private void OnEnable()
    {
        _nextLook = 0f;
        _before ??= (Camera.CameraCallback)(Action<Camera>)BeforeDrawing;
        Camera.onPreCull = Il2CppSystem.Delegate.Combine(Camera.onPreCull, _before)?.Cast<Camera.CameraCallback>();
    }

    private void OnDisable()
    {
        if (_before != null) Camera.onPreCull = Il2CppSystem.Delegate.Remove(Camera.onPreCull, _before)?.Cast<Camera.CameraCallback>();
        Leave();
    }

    private void OnDestroy()
    {
        _snow?.Release();
        _light?.Release();
        foreach (Material? material in (Material?[])[_hands, _none, _dark]) if (material != null) Destroy(material);
    }

    private void Leave()
    {
        if (_camera != null && _snow != null && _winter) _camera.RemoveCommandBuffer(BeforeSnow, _snow);
        if (_camera != null && _light != null) _camera.RemoveCommandBuffer(BeforeLight, _light);
        _camera = null;
        _winter = false;
    }

    private void BeforeDrawing(Camera camera)
    {
        try
        {
            if (!CameraManager.Exist || camera != CameraManager.Instance.Camera) return;
            if (camera.actualRenderingPath != RenderingPath.DeferredShading) { Leave(); return; }
            Ready();
            // The same question as the game's, see SnowWetRenderer.
            bool winter = Seasons.Controller is { } seasons && seasons.Status != ESeasonStatus.Summer;
            if (_camera != camera || _winter != winter)
            {
                Leave();
                if (winter) camera.AddCommandBuffer(BeforeSnow, _snow);
                camera.AddCommandBuffer(BeforeLight, _light);
                (_camera, _winter) = (camera, winter);
            }
            if (Time.unscaledTime >= _nextLook) Look();

            Vector3 eye = camera.transform.position;
            _snow!.Clear();
            if (winter) Mark(_snow, eye, _hands!);
            _light!.Clear();
            bool mirrors = Mark(_light, eye, _none!, true);
            Mark(_light, eye, _hands!, false); // after it: they lie on the glass
            if (!mirrors || Shadow?.Mesh is not { } shape || shape == null || Shadow.Glass is not { } glass || glass == null) return;
            _light.SetRenderTarget(BuiltinRenderTextureType.GBuffer1, BuiltinRenderTextureType.CameraTarget); // how strongly everything mirrors
            _light.DrawMesh(shape, Closer(glass.localToWorldMatrix, eye), _dark, 0, 0);
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"Winter snow can lie on the PDA's glass, and lighting mods can darken its page: {e}");
            enabled = false;
        }
    }

    private bool Mark(CommandBuffer buffer, Vector3 eye, Material mark, bool? glows = null)
    {
        bool any = false;
        foreach ((MeshRenderer renderer, MeshFilter filter, bool lights) in _wet)
        {
            if (glows is { } only && only != lights) continue;
            if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy || filter.sharedMesh is not { } mesh || mesh == null) continue;
            if (!any) buffer.SetRenderTarget(BuiltinRenderTextureType.GBuffer0, BuiltinRenderTextureType.CameraTarget);
            any = true;
            buffer.DrawMesh(mesh, Closer(renderer.localToWorldMatrix, eye), mark, 0, 0);
        }
        return any;
    }

    /// <summary>The same place, moved toward the eye. 5.0: written out, because every product of the game's matrices is a call into the game.</summary>
    private static Matrix4x4 Closer(Matrix4x4 m, Vector3 eye)
    {
        const float s = TowardEye, rest = 1f - TowardEye;
        (m.m00, m.m01, m.m02, m.m03) = (m.m00 * s, m.m01 * s, m.m02 * s, m.m03 * s + eye.x * rest);
        (m.m10, m.m11, m.m12, m.m13) = (m.m10 * s, m.m11 * s, m.m12 * s, m.m13 * s + eye.y * rest);
        (m.m20, m.m21, m.m22, m.m23) = (m.m20 * s, m.m21 * s, m.m22 * s, m.m23 * s + eye.z * rest);
        return m;
    }

    /// <summary>The glass and what lies on it: everything that is drawn after the case, see Glass.</summary>
    private void Look()
    {
        _nextLook = Time.unscaledTime + 1f;
        _wet.Clear();
        foreach (MeshRenderer renderer in GetComponentsInChildren<MeshRenderer>(true))
            if (renderer.sharedMaterial is { } material && material != null && material.renderQueue is Glass.Queue or Glass.WaterQueue or Glass.LitQueue && renderer.GetComponent<MeshFilter>() is { } filter && filter != null) _wet.Add((renderer, filter, material.renderQueue != Glass.LitQueue));
        if (_told || _wet.Count == 0) return;
        _told = true;
        Plugin.Logger.LogInfo($"Glass: {_wet.Count(w => w.Glows)} parts are lit as a screen and {_wet.Count(w => !w.Glows)} as something held{(_winter ? ", and the game's snow is kept off them" : "")}");
    }

    private void Ready()
    {
        if (_light != null) return;
        // The only shader of the engine that lets a material say what mark and which colours it writes.
        Shader shader = Shader.Find("UI/Default") ?? throw new InvalidOperationException("no UI/Default");
        Material Make(string name, int mark, int bits, int colours)
        {
            var material = new Material(shader) { name = "FieldTerminal " + name, hideFlags = HideFlags.DontUnloadUnusedAsset };
            material.SetInt("_Stencil", mark);
            material.SetInt("_StencilComp", (int)CompareFunction.Always);
            material.SetInt("_StencilOp", (int)(bits == 0 ? StencilOp.Keep : StencilOp.Replace));
            material.SetInt("_StencilReadMask", 255);
            material.SetInt("_StencilWriteMask", bits);
            material.SetInt("_ColorMask", colours);
            material.SetInt("unity_GUIZTestMode", (int)CompareFunction.LessEqual); // on this material only: the game's floating texts read the global one
            return material;
        }
        _hands = Make("mark", Hands, MarkBits, 0);
        _none = Make("no mark", 0, MarkBits, 0);
        // Not the alpha: that is how smooth the glass is.
        _dark = Make("shadow", 0, 0, (int)(ColorWriteMask.Red | ColorWriteMask.Green | ColorWriteMask.Blue));
        _snow = new CommandBuffer { name = "FieldTerminal snow guard" };
        _light = new CommandBuffer { name = "FieldTerminal glass" };
    }
}
