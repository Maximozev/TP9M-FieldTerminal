using EFT.CameraControl;
using UnityEngine;
using Camera = UnityEngine.Camera;

namespace FieldTerminal.Compat;

/// <summary>
/// The camera behind the lens on the back: a plain one, that belongs to the PDA alone. It is made like the one the game draws scopes with, because that
/// one has all of the world, but nothing of a scope is left on it: no bent picture, no dark edge, no colour fringes, no crosshair.
/// The game's own scope camera is only looked at. It stays as it is, and so nothing that looks after scopes can switch this one off.
/// </summary>
internal sealed class WorldCamera
{
    // What makes a scope of it, or belongs to the scope that is looked through. The names are the same in both versions of the game.
    private static readonly HashSet<string> Scope =
    [
        "Fisheye", "ChromaticAberration", "CC_FastVignette", "UltimateBloom", "BloomOptimized", "Tonemapping", "ThermalVision", "NightVision",
        "OpticCullingMask", "OpticRetrice", "CameraLodBiasController", "OpticComponentUpdater", "OpticCameraUpdaterRs",
    ];

    private GameObject? _thing;
    private readonly SecondView _view;

    public Camera Camera { get; }
    public RenderTexture Picture { get; }

    /// <summary>The raid is over, or somebody has destroyed it.</summary>
    public bool IsGone => _thing == null || Camera == null || Picture == null;

    /// <summary>Null: the game is not ready for it.</summary>
    /// <param name="without">What it does without, see SecondView.Steps.</param>
    public static WorldCamera? Make(int wide, int high, int without) =>
        CameraManager.Exist && CameraManager.Instance.OpticCameraManager?.Camera is { } scope && scope != null && CameraManager.Instance.Camera is { } eye && eye != null ? new WorldCamera(scope, eye, wide, high, without) : null;

    private WorldCamera(Camera scope, Camera eye, int wide, int high, int without)
    {
        // Below something that is switched off nothing of the copy wakes up before it is finished.
        var nursery = new GameObject("FieldTerminal nursery") { hideFlags = HideFlags.HideAndDontSave };
        nursery.SetActive(false);
        Picture = new RenderTexture(wide, high, 24, RenderTextureFormat.ARGBHalf) { name = "FieldTerminal lens", hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Bilinear };
        try
        {
            _thing = UnityEngine.Object.Instantiate(scope.gameObject, nursery.transform, false);
            _thing.name = "FieldTerminal lens";
            foreach (MonoBehaviour part in _thing.GetComponents<MonoBehaviour>())
            {
                if (part == null || !Scope.Contains(NameOf(part))) continue;
                part.enabled = false;
                UnityEngine.Object.DestroyImmediate(part);
            }
            // The crosshair hangs below it.
            for (int i = _thing.transform.childCount - 1; i >= 0; i--) UnityEngine.Object.DestroyImmediate(_thing.transform.GetChild(i).gameObject);
            Camera = _thing.GetComponent<Camera>();
            Camera.enabled = false;
            Picture.Create();
            Camera.targetTexture = Picture;
            (Camera.nearClipPlane, Camera.farClipPlane) = (0.12f, eye.farClipPlane);
            Camera.useOcclusionCulling = eye.useOcclusionCulling;
            Camera.ResetProjectionMatrix();
            Camera.aspect = (float)wide / high;
            _thing.transform.SetParent(null, false);
            _thing.transform.localScale = UnityEngine.Vector3.one;
            _view = new SecondView(Camera, without);
        }
        catch (Exception)
        {
            Destroy();
            throw;
        }
        finally { UnityEngine.Object.Destroy(nursery); }
    }

    /// <summary>It can draw now, and the game draws everything for it.</summary>
    /// <returns>What of the game's drawing it has joined, for the log.</returns>
    public string Wake()
    {
        _thing!.SetActive(true);
        return _view.Enter();
    }

    /// <summary>What sits on it, for the log: its own parts, and what the game and other mods have hung on it.</summary>
    public string Parts()
    {
        if (IsGone) return "nothing";
        var parts = _thing!.GetComponents<MonoBehaviour>().Where(p => p != null).Select(p => NameOf(p) + (p.enabled ? "" : " (off)")).ToList();
#if NETFRAMEWORK
        foreach (UnityEngine.Rendering.CameraEvent when in Enum.GetValues(typeof(UnityEngine.Rendering.CameraEvent)))
            foreach (UnityEngine.Rendering.CommandBuffer work in Camera.GetCommandBuffers(when)) parts.Add($"{when}: {work.name}");
#endif
        return string.Join(", ", parts);
    }

    /// <summary>At the beginning of the PDA's part of a frame.</summary>
    public void Before() => _view.Before();

    /// <summary>It is where it has to be, and draws in this frame.</summary>
    public void Drawing() => _view.Drawing();

    /// <summary>It is there but does nothing, until it is wanted again.</summary>
    public void Rest()
    {
        _view.Leave();
        if (Camera != null) Camera.enabled = false;
        if (_thing != null) _thing.SetActive(false);
    }

    /// <summary>The same picture with another number of points.</summary>
    public void Resize(int wide, int high)
    {
        if (IsGone || Picture.width == wide && Picture.height == high) return;
        Picture.Release();
        (Picture.width, Picture.height) = (wide, high);
        Picture.Create();
        Camera.aspect = (float)wide / high;
    }

    public void Destroy()
    {
        try { _view?.Destroy(); }
        catch (Exception e) { Plugin.Logger.LogWarning($"The camera could not be taken out of the game's drawing: {e.Message}"); }
        if (Camera != null) Camera.targetTexture = null;
        if (_thing != null) UnityEngine.Object.Destroy(_thing);
        _thing = null;
        if (Picture == null) return;
        Picture.Release();
        UnityEngine.Object.Destroy(Picture);
    }

#if NETFRAMEWORK
    private static string NameOf(MonoBehaviour part) => part.GetType().Name;
#else
    private static string NameOf(MonoBehaviour part) => part.GetIl2CppType().Name;
#endif
}
