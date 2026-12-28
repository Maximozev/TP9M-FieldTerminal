#if NETFRAMEWORK
using System.Reflection;
using UnityEngine;
using Camera = UnityEngine.Camera;

namespace FieldTerminal.Compat;

/// <summary>
/// CloudSix switches the game's own dome of the sky off and hangs its sky and clouds on two cameras: the player's eye, and the one it has found by the name of the scope's.
/// Any other camera sees black above the roofs. So the PDA's camera takes the scope's place there as well, and gives it back when it closes.
/// When that cannot be done, the game's own dome is shown again, and only while the PDA's camera draws.
/// </summary>
internal sealed class CloudSky(Camera camera)
{
    private const string Cameras = "CloudSix.Patches.DynamicClouds", Clouds = "CloudSix.Source.VolCloudRenderer";
    private static bool _looked;
    private static FieldInfo? _scope, _eye;
    private static Action<Camera?, Camera?>? _hang;

    private bool _in;
    private Camera? _before;
    private Renderer? _dome;

    private static void Look()
    {
        if (_looked) return;
        _looked = true;
        if (AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "CloudSix") is not { } mod) return;
        try
        {
            const BindingFlags any = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            Type cameras = mod.GetType(Cameras, true), clouds = mod.GetType(Clouds, true);
            FieldInfo scope = cameras.GetField("opticCam", any) ?? throw new MissingFieldException(Cameras, "opticCam");
            _eye = cameras.GetField("fpsCam", any) ?? throw new MissingFieldException(Cameras, "fpsCam");
            MethodInfo hang = clouds.GetMethod("SetupCloudCommandBuffer", any, null, [typeof(Camera), typeof(Camera)], null) ?? throw new MissingMethodException(Clouds, "SetupCloudCommandBuffer");
            _hang = (Action<Camera?, Camera?>)Delegate.CreateDelegate(typeof(Action<Camera?, Camera?>), hang);
            _scope = scope;
        }
        catch (Exception e) { Plugin.Logger.LogWarning($"The camera shows the game's own sky, not that of CloudSix: {e.Message}"); }
    }

    /// <returns>Whose sky it is, for the log.</returns>
    public string Enter()
    {
        Look();
        Camera.onPreCull += Show;
        Camera.onPostRender += Hide;
        if (_scope == null) return "the game's";
        try
        {
            _before = _scope.GetValue(null) as Camera;
            _in = true;
            Hang(camera);
            return "CloudSix's";
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"The camera shows the game's own sky, not that of CloudSix: {e.Message}");
            Leave();
            _scope = null;
            Camera.onPreCull += Show;
            Camera.onPostRender += Hide;
            return "the game's";
        }
    }

    // It has to move its work at once and not in the next frame: from a camera that is gone by then it cannot take it back, and scopes would stay without a sky.
    private static void Hang(Camera? on)
    {
        _scope!.SetValue(null, on);
        _hang!(_eye!.GetValue(null) as Camera, on);
    }

    private void Show(Camera which)
    {
        if (_in || which != camera || MonoBehaviourSingleton<TOD_Sky>.Instance is not { } sky || sky == null || sky.Components == null) return;
        Renderer dome = sky.Components.AtmosphereRenderer;
        if (dome == null || !dome.forceRenderingOff) return;
        dome.forceRenderingOff = false;
        _dome = dome;
    }

    private void Hide(Camera which)
    {
        if (which == camera) Hide();
    }

    private void Hide()
    {
        if (_dome != null) _dome.forceRenderingOff = true;
        _dome = null;
    }

    public void Leave()
    {
        Camera.onPreCull -= Show;
        Camera.onPostRender -= Hide;
        Hide();
        if (!_in) return;
        _in = false;
        Camera? before = _before;
        _before = null;
        try
        {
            // A new raid may have found its own by now.
            if (_scope!.GetValue(null) as Camera is { } now && now != null && now != camera) return;
            Hang(before != null ? before : null);
        }
        catch (Exception e) { Plugin.Logger.LogWarning($"The sky of scopes could not be given back to CloudSix: {e.Message}"); }
    }
}
#endif
