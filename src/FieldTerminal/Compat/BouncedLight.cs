using System.Reflection;
using Camera = UnityEngine.Camera;

namespace FieldTerminal.Compat;

/// <summary>
/// TraceSix puts its own light in the place of what the game lets come from the sky, for the player's eye and for scopes. For any other camera the shade stays black,
/// and snow looks like sand. It lets other mods ask for that light, and this does, for as long as the PDA's camera is open.
/// By JoelHauser.</summary>
internal sealed class BouncedLight(Camera camera)
{
    // TraceSix gets to know a camera when that draws. Hung on it any sooner its work would end up in a place where it does not look for it afterwards.
    private const int Wait = 2;
    private static bool _looked, _told;
    private static Func<Camera, bool>? _attach;
    private static Action<Camera>? _detach;

    private bool _in;
    private int _drawn;

    private static void Look()
    {
        if (_looked) return;
        _looked = true;
        if (AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "TraceSix")?.GetType("TraceSix.TraceSixApi") is not { } api) return;
        try
        {
            var detach = (Action<Camera>)Delegate.CreateDelegate(typeof(Action<Camera>), api.GetMethod("Detach", [typeof(Camera)]) ?? throw new MissingMethodException(api.Name, "Detach"));
            _attach = (Func<Camera, bool>)Delegate.CreateDelegate(typeof(Func<Camera, bool>), api.GetMethod("AttachTo", [typeof(Camera)]) ?? throw new MissingMethodException(api.Name, "AttachTo"));
            _detach = detach;
        }
        catch (Exception e) { Plugin.Logger.LogWarning($"The camera goes without the light of TraceSix: {e.Message}"); }
    }

    public void Enter()
    {
        Look();
        _drawn = 0;
    }

    /// <summary>Right before the camera draws.</summary>
    public void Drawing()
    {
        if (_attach == null || _in || _drawn > Wait || _drawn++ < Wait) return;
        try
        {
            // False: it is on there already, from the scope that this camera was copied from, and is not ours to take off.
            _in = _attach(camera);
            if (_told) return;
            _told = true;
            Plugin.Logger.LogInfo($"The camera has the light of TraceSix{(_in ? "" : ", as scopes have it")}");
        }
        catch (Exception e)
        {
            _attach = null;
            Plugin.Logger.LogWarning($"The camera goes without the light of TraceSix: {e.Message}");
        }
    }

    /// <summary>While the game still draws for the camera.</summary>
    public void Leave()
    {
        if (!_in) return;
        _in = false;
        try { if (camera != null) _detach!(camera); }
        catch (Exception e) { Plugin.Logger.LogWarning($"The light of TraceSix could not be taken off the camera: {e.Message}"); }
    }
}
