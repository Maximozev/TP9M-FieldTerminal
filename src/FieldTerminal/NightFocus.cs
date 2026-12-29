using EFT.CameraControl;
using Il2CppInterop.Runtime.InteropTypes;
using UnityEngine;
using NewBlur = RenderStackStructure.ImageEffects.DepthOfFieldStructure.DepthOfField;
using OldBlur = UnityStandardAssets.ImageEffects.DepthOfField;

namespace FieldTerminal;

/// <summary>
/// Night vision goggles are focused far away: the game blurs everything close by, so nothing on the PDA could be
/// read. While the PDA is out with night vision on, that blur is off. Afterwards the game has it back.
/// </summary>
internal sealed class NightFocus
{
    private NewBlur? _new;
    private OldBlur? _old;
    private bool _taken, _failed, _reported;

    /// <summary>Night vision is on. Only known while the PDA is out.</summary>
    public static bool Night { get; private set; }

    private float _nextLook;

    /// <summary>Every frame.</summary>
    public void Update(bool pdaOut)
    {
        if (_failed) return;
        if (!pdaOut) Night = false;
        if (!pdaOut && !_taken) { (_new, _old, _nextLook) = (null, null, 0f); return; } // the next time it may be another camera
        try
        {
            IEffectsController? effects = CameraManager.Exist ? CameraManager.Instance?.EffectsController : null;
            bool night = effects?.NightVision is { On: true };
            Night = pdaOut && night;
            if (Night) Take(effects!);
            else if (_taken) GiveBack(night);
        }
        catch (Exception e)
        {
            (_failed, Night) = (true, false);
            Plugin.Logger.LogWarning($"The blur of the night vision cannot be changed, so the PDA stays blurred with it: {e}");
        }
    }

    private void Take(IEffectsController effects)
    {
        if (!_taken && Time.unscaledTime >= _nextLook)
        {
            _nextLook = Time.unscaledTime + 0.5f; // where there is no blur to switch off, this would go on in every frame
            // The game has two camera systems, and the effect is another one in each.
            _new = (effects as Il2CppObjectBase)?.TryCast<EmptyEffectController>()?._depthOfFieldController?._effect;
            Camera? camera = CameraManager.Instance.Camera;
            _old = _new == null && camera != null ? camera.GetComponent<OldBlur>() : null;
            if (!_reported)
            {
                _reported = true;
                Plugin.Logger.LogInfo($"Night vision with the PDA out: blur {(_new != null ? $"found, on {_new.IsEnabled}" : _old != null ? $"found (older camera), on {_old.enabled}" : "not found")}");
            }
        }
        // The game may switch it on a moment after the goggles, so this looks every time.
        if (_new is { IsEnabled: true }) { _new.IsEnabled = false; _taken = true; }
        else if (_old != null && _old.enabled) { _old.enabled = false; _taken = true; }
    }

    /// <param name="night">Without night vision the game has already set the blur the way it wants it.</param>
    private void GiveBack(bool night)
    {
        _taken = false;
        if (night)
        {
            if (_new != null) _new.IsEnabled = true;
            else if (_old != null) _old.enabled = true;
        }
        _new = null;
        _old = null;
    }
}
