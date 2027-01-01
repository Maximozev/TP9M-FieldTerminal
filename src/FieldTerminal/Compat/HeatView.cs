using UnityEngine;
using Camera = UnityEngine.Camera;
#if NETFRAMEWORK
using EFT.CameraControl;
using Shades = EFT.InventoryLogic.ThermalVisionComponent.SelectablePalette;
#else
using RenderStackStructure.Core;
using RenderStackStructure.ThermalVisionStructure;
using Shades = RenderStackStructure.ThermalVisionStructure.SelectablePalette;
#endif

namespace FieldTerminal.Compat;

/// <summary>
/// The game's own thermal picture on the PDA's camera, with what the game's REAP-IR has: how far it sees, how warm things have to be, and white or black for hot. Without the
/// faults of that scope: no stutter, no smear, no coarse points. The scopes themselves are never touched.
/// </summary>
internal sealed class HeatView
{
    /// <summary>In metres. The REAP-IR shows nothing beyond it.</summary>
    public const float Far = 250f;
    private const float Fades = 0.008f, Colours = 0.35f, Coldest = 0.59f, Shift = -0.49f, Noise = 0.07f, Radius = 4f, Bias = 0f;

    private static readonly Texture2D?[] _ramps = new Texture2D?[2]; // white for hot, black for hot

    /// <summary>From cold to hot: black to white, a little slower at both ends. Or the other way round.</summary>
    private static Texture2D Ramp(bool black)
    {
        int which = black ? 1 : 0;
        if (_ramps[which] is { } made && made != null) return made;
        var points = new Color32[256];
        for (int i = 0; i < points.Length; i++)
        {
            float t = i / 255f, v = 0.5f * (t + t * t * (3f - 2f * t));
            points[black ? points.Length - 1 - i : i] = new Color32((byte)(226f * v), (byte)(250f * v), (byte)(240f * v), 255);
        }
        var ramp = new Texture2D(points.Length, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave, name = "PDA heat" };
        FullSize.Keep(ramp);
        ramp.SetPixels32(new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Color32>(points));
        ramp.Apply(false, true);
        return _ramps[which] = ramp;
    }

#if NETFRAMEWORK
    /// <returns>Null: it is on, or off again. Else why it cannot be.</returns>
    public string? Set(bool on, bool black, SecondView view, Camera camera)
    {
        if (camera.GetComponent<ThermalVision>() is not { } heat || heat == null) return on ? "the game's scope camera has no thermal picture" : null;
        if (!on)
        {
            if (!heat.enabled) return null;
            heat.On = heat.enabled = false;
            return null;
        }
        ThermalVisionUtilities? own = heat.ThermalVisionUtilities, eyes = CameraManager.Instance.Camera.GetComponent<ThermalVision>() is { } eye && eye != null ? eye.ThermalVisionUtilities : null;
        Texture? noise = own?.NoiseParameters?.NoiseTex != null ? own.NoiseParameters.NoiseTex : eyes?.NoiseParameters?.NoiseTex;
        heat.ThermalVisionUtilities = new ThermalVisionUtilities
        {
            CurrentRampPalette = Shades.WhiteHot, DepthFade = Fades,
            RampTexPalletteConnectors = [new RampTexPalletteConnector { SelectablePalette = Shades.WhiteHot, Texture = Ramp(black) }],
            ValuesCoefs = new ValuesCoefs { MainTexColorCoef = Colours, MinimumTemperatureValue = Coldest, RampShift = Shift },
            NoiseParameters = new Noise { NoiseTex = noise, NoiseIntensity = HeatView.Noise },
            MaskDescription = own?.MaskDescription ?? new MaskDescription(),
        };
        // Its Switch would also turn other parts of the scope on and off.
        heat.TextureMask = null; // the round edge of a scope
        heat.IsFpsStuck = heat.IsMotionBlurred = heat.IsGlitch = heat.IsPixelated = false;
        heat.IsNoisy = noise != null;
        (heat.UnsharpRadiusBlur, heat.UnsharpBias) = (Radius, Bias);
        heat.On = heat.enabled = true;
        return null;
    }
#else
    private ThermalVisionRenderer? _heat;

    /// <returns>Null: it is on, or off again. Else why it cannot be.</returns>
    public string? Set(bool on, bool black, SecondView view, Camera camera)
    {
        RenderStackStructure.Data.CameraType kind = RenderStackDataContainer.Instance.OpticCamera;
        if (!on)
        {
            ThermalVisionRenderer? was = _heat;
            _heat = null;
            // Gone with the raid or with its camera, it needs no goodbye.
            if (was != null && view.Own is { } still && Find(still) is { } same && same.Pointer == was.Pointer) was.OnDeactivated(kind);
            return null;
        }
        if (view.Own is not { } own) return "the camera is not in the game's renderer";
        if (Find(own) is not { } heat) return "the game's renderer has no thermal picture for it";
        var state = new ThermalVisionState(new ThermalVisionStateParameters
        {
            CurrentRampPalette = Shades.WhiteHot, DepthFade = Fades, ValuesCoefs = new RenderStackStructure.ThermalVisionStructure.ValuesCoefs(Colours, Coldest, Shift), IsNoisy = true, NoiseIntensity = Noise,
            IsFpsStuck = false, IsGlitch = false, IsMotionBlurred = false, IsPixelated = false, BlockCount = 0f,
        });
        // Told to this one alone: the game's own switch reaches the scopes too, they are cameras of the same kind.
        heat.OnStateApplied(kind, state);
        if (heat._runtimeSettings is null) return "the game's renderer did not take it";
        Tune(heat, black);
        heat.OnActivated(kind);
        Tune(heat, black); // in case it has looked them up again
        _heat = heat;
        return heat._isActive ? null : "the game's renderer did not switch it on";
    }

    /// <summary>White or black for hot, and as sharp as the REAP-IR: the rest is what the game takes when nobody says anything.</summary>
    private static void Tune(ThermalVisionRenderer heat, bool black)
    {
        if (heat._runtimeSettings is { } usual) heat._runtimeSettings = new ThermalVisionRuntimeSettings(usual.StuckFps, usual.MotionBlur, usual.Glitch, new UnsharpParameters(Radius, Bias), usual.Pixelation, Ramp(black));
    }

    private static ThermalVisionRenderer? Find(CameraRenderer own)
    {
        foreach (IFeatureRenderer part in own._renderers) if (part.TryCast<ThermalVisionRenderer>() is { } heat) return heat;
        return null;
    }
#endif
}
