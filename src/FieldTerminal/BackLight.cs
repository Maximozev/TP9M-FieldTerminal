using FieldTerminal.Core;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace FieldTerminal;

/// <summary>The light on the back of the tablets, like that of a phone. It is an ordinary lamp of the game's world, so walls stop it and it lights whatever stands there.</summary>
/// <param name="name">What it is called in the game's world.</param>
internal sealed class BackLight(string name = "FieldTerminal light")
{
    private const int Side = 96;
    private const float Seconds = 0.09f; // what is nearer than its near plane throws no shadow, so the glove around the case does not stand in it

    private Light? _light;
    private Texture2D? _shape;
    private float _soft = -1f, _lit;

    /// <summary>Every frame after the PDA has been placed.</summary>
    /// <param name="at">Where the lamp is: the light begins at its glass.</param>
    public void Update(bool on, Vector3 at, Quaternion way, in TorchLook look, float dt)
    {
        _lit = Mathf.MoveTowards(_lit, on ? 1f : 0f, dt / Seconds);
        if (_lit <= 0f) { if (_light != null && _light.enabled) _light.enabled = false; return; }
        if (_light == null) Make();
        Light light = _light!;
        if (_soft != look.Soft) Shape(look.Soft);
        light.transform.SetPositionAndRotation(at, way);
        light.color = Colour(look.Colour);
        light.intensity = 1.9f * look.Power * _lit;
        light.range = look.Range;
        light.spotAngle = look.Angle;
        light.shadows = Plugin.Settings.TorchShadows.Value ? LightShadows.Soft : LightShadows.None;
        if (!light.enabled) light.enabled = true;
    }

    private static Color Colour(PdaTorch colour) => colour switch
    {
        PdaTorch.Warm => new Color(1f, 0.80f, 0.56f), PdaTorch.Red => new Color(1f, 0.13f, 0.08f), PdaTorch.Green => new Color(0.22f, 1f, 0.30f), PdaTorch.Blue => new Color(0.24f, 0.45f, 1f),
        _ => new Color(0.92f, 0.96f, 1f),
    };

    private void Make()
    {
        var lamp = new GameObject(name) { hideFlags = HideFlags.DontSave };
        _light = lamp.AddComponent<Light>();
        _light.type = LightType.Spot;
        _light.renderMode = LightRenderMode.ForcePixel;
        _light.shadowBias = 0.05f;
        _light.shadowNormalBias = 0.4f;
        _light.shadowNearPlane = 0.2f;
        _light.enabled = false;
        _soft = -1f;
    }

    /// <summary>What the light looks like on a wall: brightest in the middle, and how softly it ends.</summary>
    private void Shape(float soft)
    {
        _soft = soft;
        if (_shape == null) _shape = new Texture2D(Side, Side, TextureFormat.RGBA32, false, true) { name = "FieldTerminal light", hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
        var points = new Color32[Side * Side];
        for (int y = 0, i = 0; y < Side; y++)
        for (int x = 0; x < Side; x++, i++)
        {
            float dx = (x + 0.5f) / Side * 2f - 1f, dy = (y + 0.5f) / Side * 2f - 1f, out_ = Mathf.Sqrt(dx * dx + dy * dy) / 0.96f, edge = Mathf.Max(0.04f, soft);
            float part = Mathf.Clamp01((1f - out_) / edge), light = part * part * (3f - 2f * part) * (0.72f + 0.28f * Mathf.Exp(-out_ * out_ * 7f));
            byte b = (byte)(255f * light + 0.5f);
            points[i] = new Color32(b, b, b, b);
        }
        _shape.SetPixels32(new Il2CppStructArray<Color32>(points));
        _shape.Apply(false, false);
        _light!.cookie = _shape;
    }

    /// <summary>At once: the PDA is away.</summary>
    public void Off() { _lit = 0f; if (_light != null) _light.enabled = false; }

    public void Destroy()
    {
        if (_light != null) UnityEngine.Object.Destroy(_light.gameObject);
        if (_shape != null) UnityEngine.Object.Destroy(_shape);
        (_light, _shape, _lit) = (null, null, 0f);
    }
}
