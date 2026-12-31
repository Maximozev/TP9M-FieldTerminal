using FieldTerminal.Core;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using Mathf = FieldTerminal.Plain.Mathf; // see PlainMath
using Numerics = System.Numerics;
using Quaternion = FieldTerminal.Plain.Quaternion;
using Vector3 = FieldTerminal.Plain.Vector3;

namespace FieldTerminal;

/// <summary>
/// The player's own dark shape on the glass. The game shades the sun's glint with his head, but the sky that the glass
/// mirrors is a picture (ours, the game's or that of a mod like ReflectSix), and the sun in it went through his head.
/// Our own sky is taken back while he hides the sun in it. For the others GlassPasses takes the shine away where he hides the sun, and only while it shines on him: anywhere else he would be a black shape in ray-traced reflections.
/// </summary>
internal sealed class GlassShadow
{
    private const int Across = 10, Down = 6;

    private Color32[] _colours = [];
    private Il2CppStructArray<Color32> _sent = null!; // the game's own list of them. 5.0: written in one go, every single one would be a call into the game
    private HeadShade? _shade;
    private Mesh? _mesh;
    private float _width, _height, _hidden, _shines;
    private bool _failed;

    /// <summary>Black, and as solid as the player covers the place.</summary>
    public Mesh? Mesh => _failed ? null : _mesh;
    /// <summary>The glass it lies on.</summary>
    public Transform? Glass { get; private set; }

    /// <param name="body">The way the player's body faces, upright. With free look the head turns without it.</param>
    /// <param name="shines">0 to 1: how much of the sun reaches the player.</param>
    /// <returns>0 to 1: how much of the sun or the moon on the glass he hides.</returns>
    public float Update(Transform glass, float width, float height, Camera camera, UnityEngine.Quaternion body, float shines, float dt)
    {
        if (_failed) return 0f;
        try
        {
            Glass = glass;
            if (_mesh == null || width != _width || height != _height) Make(width, height);
            Transform view = camera.transform;
            Vector3 eye = view.position, middle = eye + (Quaternion)body * new Vector3(0f, 0f, -0.09f);
            Vector3 at = glass.position;
            Quaternion back = Quaternion.Inverse(glass.rotation), look = view.rotation;
            Numerics.Vector3 On(Vector3 place) => To(back * (place - at));
            var who = new Onlooker(On(eye), On(eye + look * new Vector3(0f, -0.01f, -0.07f)), On(middle - Vector3.up * 0.27f), On(middle - Vector3.up * 0.46f), To(back * ((Quaternion)body * Vector3.right)));
            _shines = Mathf.MoveTowards(_shines, shines, dt / 0.4f);
            float hidden = _shade!.Update(who, To(back * Light()), _shines);
            // Only the change from the sun to the moon is not smooth by itself.
            _hidden = Mathf.MoveTowards(_hidden, hidden, dt / 0.12f);

            bool changed = false;
            for (int i = 0; i < _shade.Covers.Count; i++)
            {
                var solid = (byte)(255f * _shade.Covers[i] + 0.5f);
                if (_colours[i].a == solid) continue;
                _colours[i].a = solid;
                changed = true;
            }
            if (changed)
            {
                Compat.Bulk.Copy(_colours, _sent);
                _mesh!.colors32 = _sent;
            }
            return _hidden;
        }
        catch (Exception e)
        {
            _failed = true;
            Plugin.Logger.LogWarning($"The sun on the PDA's glass shines through the player's head: {e}");
            return 0f;
        }
    }

    private static Numerics.Vector3 To(Vector3 v) => new(v.x, v.y, v.z);

    /// <summary>The way to the sun, and when that is down to what shines at night.</summary>
    private static Vector3 Light()
    {
        if (!TODSkyProvider.IsAvailable || TODSkyProvider.Instance is not { } sky) return Vector3.up;
        Vector3 sun = sky.SunDirection;
        if (sun.y > -0.03f && Vector3.Dot(sun, sun) > 0.5f) return sun.normalized;
        return sky.LightObject is { } light && light != null ? -(Vector3)light.transform.forward : Vector3.up;
    }

    private void Make(float width, float height)
    {
        if (_mesh != null) UnityEngine.Object.Destroy(_mesh);
        (_width, _height) = (width, height);
        (UnityEngine.Vector3[] points, UnityEngine.Vector3[] normals, _, int[] corners) = FieldTerminal.Glass.Grid(width, height, Across, Down);
        _shade = new HeadShade(points.Select(p => To(p)).ToArray(), normals.Select(n => To(n)).ToArray());
        _colours = new Color32[points.Length];
        _sent = new Il2CppStructArray<Color32>(points.Length);
        _mesh = new Mesh { name = "FieldTerminal shadow on the glass", hideFlags = HideFlags.DontUnloadUnusedAsset };
        _mesh.MarkDynamic();
        _mesh.vertices = new Il2CppStructArray<UnityEngine.Vector3>(points);
        _mesh.uv = new Il2CppStructArray<Vector2>(new Vector2[points.Length]);
        _mesh.colors32 = _sent;
        _mesh.triangles = new Il2CppStructArray<int>(corners);
        _mesh.RecalculateBounds();
    }

    public void Destroy()
    {
        if (_mesh != null) UnityEngine.Object.Destroy(_mesh);
        _mesh = null;
        _failed = true;
    }
}
