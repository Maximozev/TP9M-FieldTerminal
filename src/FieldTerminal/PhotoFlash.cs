using UnityEngine;

namespace FieldTerminal;

/// <summary>The flash beside the lens. It is on only for the few frames in which a photo is drawn, and lights as wide as the lens sees. By JoelHauser.</summary>
internal sealed class PhotoFlash
{
    private Light? _light;

    public void On(Vector3 at, Quaternion way)
    {
        if (_light == null)
        {
            _light = new GameObject("FieldTerminal flash") { hideFlags = HideFlags.DontSave }.AddComponent<Light>();
            _light.type = LightType.Spot;
            _light.renderMode = LightRenderMode.ForcePixel;
            _light.color = new Color(1f, 0.97f, 0.92f);
            (_light.intensity, _light.range, _light.spotAngle) = (3.2f, 18f, 100f);
            _light.shadows = LightShadows.Soft;
            (_light.shadowBias, _light.shadowNormalBias, _light.shadowNearPlane) = (0.05f, 0.4f, 0.2f);
        }
        // A little above the lens, so that things have a shadow behind them.
        _light.transform.SetPositionAndRotation(at + way * new Vector3(0f, 0.03f, 0f), way);
        if (!_light.enabled) _light.enabled = true;
    }

    public void Off() { if (_light != null && _light.enabled) _light.enabled = false; }

    public void Destroy() { if (_light != null) UnityEngine.Object.Destroy(_light.gameObject); _light = null; }
}
