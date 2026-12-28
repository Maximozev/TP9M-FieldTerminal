using UnityEngine;
using Camera = UnityEngine.Camera;
using RenderStackStructure.Core;
using RenderStackStructure.HiZGpuCullingStructure;
using RenderStackStructure.SnowStructure;

namespace FieldTerminal.Compat;

/// <summary>
/// The game draws the sky, the light from all sides, grass, bushes and distant shadows for two cameras only: the player's own and that of a scope. While the PDA's camera
/// is open the PDA is in both hands, so no scope can be looked through, and the PDA's camera takes the scope's place. Closing it puts everything back as it was.
/// By JoelHauser.</summary>
/// <param name="without">What it does without, a place in Steps.</param>
internal sealed class SecondView(Camera camera, int without)
{
    private bool _in;
    private readonly BouncedLight _light = new(camera);

    private RenderStack? _stack;
    private CameraRenderer? _own, _scopes;
    // Two parts of the game keep one entry for each kind of camera, and a second of that kind would throw out the first.
    private RenderStackStructure.SnowStructure.SnowRenderer? _ownSnow, _scopeSnow;
    private HiZGpuCullingRenderer? _ownHidden, _scopeHidden;
    private Snow? _snow;
    private HiZGpuCulling? _hidden;

    /// <summary>When a picture stays empty the camera tries these one after the other.</summary>
    public static readonly string[] Steps = ["", "as new", "without the game's own renderer"];

    /// <returns>What has been joined, for the log.</returns>
    public string Enter()
    {
        if (_in) return "still there";
        if (without >= 2) return "only what every camera sees";
        if (!RenderStackInstance.IsInitialized || RenderStackInstance.Instance is not { } stack) return "the game's renderer is not there";
        RenderStackStructure.Data.CameraType kind = RenderStackDataContainer.Instance.OpticCamera;
        if (stack.FindRenderer(kind) is not { } scopes) return "the game has no camera for scopes";
        if (_own != null && (_stack == null || _stack.Pointer != stack.Pointer)) _own = null; // of a raid before, gone with it
        (_stack, _scopes) = (stack, scopes);
        _light.Enter();
        (_snow, _hidden) = (null, null);
        foreach (IFeature feature in stack._features._features)
        {
            _snow ??= feature.TryCast<Snow>();
            _hidden ??= feature.TryCast<HiZGpuCulling>();
        }
        (_scopeSnow, _scopeHidden) = Take(kind);
        Loosen(scopes);
        stack._renderers.Remove(scopes);
        try
        {
            if (_own == null)
            {
                stack.RegisterCamera(new RenderStackStructure.Data.CameraInfo(camera, kind, new RenderToTexturePresenter(camera, camera.targetTexture).Cast<IPresenter>()));
                _own = stack.FindRenderer(kind);
                if (_own != null) _own._imageEffects._imageEffects.Clear(); // the bent picture, dark edge and colour fringes of a scope
            }
            else
            {
                Fasten(_own);
                stack._renderers.Add(_own);
                Put(kind, _ownSnow, _ownHidden);
            }
            _in = _own != null;
        }
        finally
        {
            if (!_in)
            {
                Take(kind);
                Fasten(scopes);
                stack._renderers.Add(scopes);
                Put(kind, _scopeSnow, _scopeHidden);
            }
            stack.CamerasChangedField?.Invoke();
        }
        return _in ? $"{_own!._renderers.Count} parts of the game's renderer" : "the game did not take it";
    }

    private (RenderStackStructure.SnowStructure.SnowRenderer?, HiZGpuCullingRenderer?) Take(RenderStackStructure.Data.CameraType kind)
    {
        RenderStackStructure.SnowStructure.SnowRenderer? snow = null;
        HiZGpuCullingRenderer? hidden = null;
        if (_snow != null && _snow._renderers.ContainsKey(kind)) { snow = _snow._renderers[kind]; _snow._renderers.Remove(kind); }
        if (_hidden != null && _hidden._renderers.ContainsKey(kind)) { hidden = _hidden._renderers[kind]; _hidden._renderers.Remove(kind); }
        return (snow, hidden);
    }

    private void Put(RenderStackStructure.Data.CameraType kind, RenderStackStructure.SnowStructure.SnowRenderer? snow, HiZGpuCullingRenderer? hidden)
    {
        if (snow != null) _snow!._renderers[kind] = snow;
        if (hidden != null) _hidden!._renderers[kind] = hidden;
    }

    // Other mods hang work of their own on a camera and look at the game's list to see whether it is still there. Seasons Restored throws its snow for a
    // camera away as soon as that is off the list, but the camera keeps what is left of it. The next time anything is hung on that camera the game
    // stumbles over it, and that mod gives up all of its snow. So a camera gets nothing to draw while it is off the list, and comes back without what is gone.
    private static void Loosen(CameraRenderer renderer) => Each(renderer, work => work.RemoveBuffers());
    private static void Fasten(CameraRenderer renderer) => Each(renderer, work => { Sweep(work); work.AddBuffers(); });
    private static void Sweep(CameraRenderer renderer) => Each(renderer, Sweep);

    private static void Sweep(OrderedBufferCollection work)
    {
        if (work._containers is not { } all) return;
        for (int i = all.Count - 1; i >= 0; i--) if (all[i]?.Buffer is not { } buffer || buffer.m_Ptr == IntPtr.Zero) all.RemoveAt(i);
    }

    private static void Each(CameraRenderer renderer, Action<OrderedBufferCollection> what)
    {
        try
        {
            if (renderer._context?._renderOrderManager?._map is not { } map) return;
            // Several places in the order share one collection.
            var seen = new HashSet<IntPtr>();
            foreach (InjectionPoint point in Resources.FindObjectsOfTypeAll<InjectionPoint>())
                if (point != null && map.ContainsKey(point) && map[point] is { } work && seen.Add(work.Pointer)) what(work);
        }
        catch (Exception e) { Plugin.Logger.LogWarning($"What other mods draw for a camera could not be looked after: {e.Message}"); }
    }

    /// <summary>Right before it draws, with the camera in its place.</summary>
    public void Drawing()
    {
        if (_in) _light.Drawing();
    }

    /// <summary>At the beginning of a frame, in case it has not drawn at all.</summary>
    public void Before() { }

    private bool IsLive => _stack != null && RenderStackInstance.IsInitialized && RenderStackInstance.Instance is { } now && now.Pointer == _stack.Pointer;

    public void Leave()
    {
        if (!_in) return;
        _in = false;
        _light.Leave();
        // With the raid the game has thrown away all of it, the PDA's part too.
        if (!IsLive || !_stack!._renderers.Remove(_own!)) { (_own, _stack, _scopes) = (null, null, null); return; }
        RenderStackStructure.Data.CameraType kind = RenderStackDataContainer.Instance.OpticCamera;
        (_ownSnow, _ownHidden) = Take(kind);
        Loosen(_own!);
        Fasten(_scopes!);
        _stack._renderers.Add(_scopes!);
        Put(kind, _scopeSnow, _scopeHidden);
        _stack.CamerasChangedField?.Invoke();
        _scopes = null;
    }

    public void Destroy()
    {
        Leave();
        if (_own == null) return;
        CameraRenderer own = _own;
        _own = null;
        if (!IsLive) return;
        // Going, its parts take themselves off the lists by the kind of camera, and that is the scope's entry by now.
        RenderStackStructure.Data.CameraType kind = RenderStackDataContainer.Instance.OpticCamera;
        (RenderStackStructure.SnowStructure.SnowRenderer? snow, HiZGpuCullingRenderer? hidden) = Take(kind);
        Sweep(own);
        try { own.Dispose(); }
        finally { Take(kind); Put(kind, snow, hidden); }
    }
}

