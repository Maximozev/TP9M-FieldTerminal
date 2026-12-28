using EFT.Weather;
using FieldTerminal.Core;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using System.Runtime.InteropServices;
using UnityEngine;

namespace FieldTerminal;

/// <summary>
/// Rain and snow on the PDA. The game says how hard it falls and whether the player stands under the open sky. What gathers on the glass and the case, and its
/// shapes, come from Core (Weathering, WeatherLook) as plain numbers; here they are handed to the game when they have changed. By JoelHauser. Drops on the glass have the shader of the
/// screen, so they show the page. Snow, drops on the case, dark edges and glints have that of the case: only the world lights them.
/// </summary>
internal sealed class DeviceWeather
{
    private static Task<WeatherPictures.Pair>? _snowPicture;

    private readonly Weathering _weather;
    private readonly WeatherLook _look;
    private readonly TabletModel _model;
    private readonly ShapeMesh _drops, _mist, _smears, _streaks, _marks, _beads, _runners, _skies, _flakes;
    private readonly LayerMesh _layer;
    private readonly Texture2D _snowTexture, _snowBumps, _markTexture;
    private readonly Material _snowMaterial;
    private readonly Shake _shake = new();
    private float _next, _falls, _paint;
    private System.Numerics.Vector3 _way = new(0f, -1f, 0f);
    private const int WaterQueue = 2011; // after the case
    private double _work, _most;
    private int _frames;
    private System.Numerics.Vector2 _tail = System.Numerics.Vector2.UnitY;
    private bool _snow, _failed, _told;
    // A thin film of water has no colour of its own, or it looks like paint. Against the glass, which is 1.
    private const float SmearShine = 2.2f, StreakShine = 1.8f;

    /// <summary>0 to 1: how much of the screen is hard to read.</summary>
    public float Cover => _weather.Cover;
    public bool IsSnow => _snow;
    /// <summary>It rains or snows, whether or not the player stands under a roof.</summary>
    public bool IsBad { get; private set; }

    /// <summary>Makes the picture of the snow, on another thread: it takes some milliseconds.</summary>
    public static void Prepare() => _snowPicture ??= Task.Run(WeatherPictures.Snow);

    /// <param name="middle">The middle of the glass on the PDA.</param>
    public DeviceWeather(Transform device, UnityEngine.Vector3 middle, TabletModel model, Texture page)
    {
        _model = model;
        Prepare();
        _weather = new Weathering(model.Relief, WeatherLook.OnGlass);
        _look = new WeatherLook(_weather, DeviceUnit.Pda);
        WeatherPictures.Pair snow = _snowPicture!.Result;
        _snowTexture = Picture("snow", snow.Colour, WeatherPictures.Wide, WeatherPictures.High);
        _snowBumps = Picture("snow bumps", snow.Bumps, WeatherPictures.Wide, WeatherPictures.High, true);
        _markTexture = Picture("marks", WeatherPictures.Marks(), 4, 4);
        Texture2D white = Texture2D.whiteTexture, black = Texture2D.blackTexture;
        _drops = new ShapeMesh("drops", device, _look.Drops, Water(black, page, 0.55f, new Color(0.05f, 0.05f, 0.05f)));
        _mist = new ShapeMesh("mist", device, _look.Mist, Water(white, page, 0.45f, new Color(0.13f, 0.13f, 0.14f)));
        _smears = new ShapeMesh("smears", device, _look.Smears, Water(black, page, SmearShine * 0.13f, Color.black));
        _streaks = new ShapeMesh("streaks", device, _look.Streaks, Water(black, page, StreakShine * 0.13f, Color.black));
        _marks = new ShapeMesh("marks", device, _look.Marks, Lit(_markTexture, 0.3f));
        _beads = new ShapeMesh("beads", device, _look.Beads, Lit(model.Picture ?? white, 1f));
        _runners = new ShapeMesh("runners", device, _look.Runners, Lit(model.Picture ?? white, 1f));
        _skies = new ShapeMesh("skies", device, _look.Skies, Lit(_markTexture, 0.3f));
        _flakes = new ShapeMesh("flakes", device, _look.Flakes, _snowMaterial = Lit(_snowTexture, 0.15f));
        _snowMaterial.SetTexture("_BumpMap", _snowBumps);
        _layer = new LayerMesh(device, _weather.Snow, new SnowSkin(_weather.Snow, model.Relief), _snowMaterial);
        if (Mathf.Abs(middle.z + DeviceUnit.Pda.Front) > 0.0005f) Plugin.Logger.LogWarning($"The glass is at {middle.z}, the weather expects it at {-DeviceUnit.Pda.Front}");
    }

    /// <summary>The shader of the case. It does not glow, and has the mark that keeps the game's own snow away.</summary>
    /// <param name="smooth">0 to 1, for how sharp it shines. How strongly is in the picture.</param>
    private static Material Lit(Texture colour, float smooth)
    {
        Shader? shader = Shader.Find("p0/Reflective/Bumped Specular SMap");
        if (shader == null || !shader.isSupported) return new Material(Shader.Find("Standard") ?? Shader.Find("Unlit/Texture")) { name = "FieldTerminal weather", mainTexture = colour, renderQueue = WaterQueue };
        var material = new Material(shader) { name = "FieldTerminal weather", hideFlags = HideFlags.DontUnloadUnusedAsset, mainTexture = colour, renderQueue = WaterQueue };
        material.SetTexture("_SpecMap", Texture2D.whiteTexture);
        material.SetColor("_Color", Color.white);
        material.SetFloat("_Glossness", smooth);
        material.SetFloat("_Specularness", 1f);
        material.SetColor("_ReflectColor", Color.black);
        material.SetVector("_SpecVals", new Vector4(1f, 1f, 0f, 0f));
        material.SetFloat("_StencilType", 2f);
        return material;
    }

    /// <summary>For drops and mist on the PDA: the same shader, very smooth.</summary>
    /// <param name="colour">What light falls on.</param>
    /// <param name="glows">What shows without light.</param>
    /// <param name="shine">How strongly it mirrors lights.</param>
    private static Material Water(Texture colour, Texture glows, float shine, Color tint)
    {
        Shader? shader = Shader.Find("p0/Reflective/Bumped Emissive Specular SMap");
        if (shader == null || !shader.isSupported) return new Material(Shader.Find("Unlit/Texture") ?? Shader.Find("UI/Default")) { mainTexture = glows == Texture2D.blackTexture ? colour : glows };
        var material = new Material(shader) { name = "FieldTerminal water", renderQueue = WaterQueue };
        material.SetTexture("_MainTex", colour);
        material.SetTexture("_SpecMap", Texture2D.whiteTexture);
        material.SetTexture("_EmissionMap", glows);
        material.SetColor("_Color", tint);
        material.SetColor("_SpecColor", new Color(shine, shine, shine, 1f));
        material.SetVector("_DefVals", new Vector4(1f, 0f, 0f, 0f));
        material.SetVector("_SpecVals", new Vector4(2f, 0f, 0f, 0f));
        material.SetFloat("_Glossness", 1f);
        material.SetFloat("_Specularness", 1f);
        material.SetColor("_EmissiveColor", Color.white);
        material.SetFloat("_EmissionVisibility", 1f);
        material.SetFloat("_EmissionPower", 1f);
        material.SetColor("_ReflectColor", Color.black);
        material.SetFloat("_BumpTiling", 1f);
        material.SetVector("_Temperature", new Vector4(0.1f, 0.2f, 0.28f, 0f));
        return material;
    }

    private static Texture2D Picture(string name, byte[] points, int wide, int high, bool linear = false)
    {
        var texture = new Texture2D(wide, high, TextureFormat.RGBA32, true, linear) { name = "FieldTerminal " + name, hideFlags = HideFlags.DontUnloadUnusedAsset, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
        var colours = new Il2CppStructArray<Color32>(wide * high);
        Bulk.Copy(points, colours);
        texture.SetPixels32(colours);
        texture.Apply(true, true);
        return texture;
    }

    /// <summary>Every frame while the PDA is out.</summary>
    public void Update(UnityEngine.Vector3 position, UnityEngine.Quaternion rotation, float seconds)
    {
        if (_failed) return;
        try
        {
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            bool on = Plugin.Settings.Weather.Value;
            if (Time.time >= _next) { _next = Time.time + 0.25f; Read(on); }
            if (!on) { if (!_weather.IsClear) Clear(); return; }
            System.Numerics.Vector3 pull = _shake.Update(new(position.x, position.y, position.z), seconds);
            if (_falls <= 0f && _weather.IsClear) return;
            var back = System.Numerics.Quaternion.Conjugate(new(rotation.x, rotation.y, rotation.z, rotation.w));
            System.Numerics.Vector3 down = System.Numerics.Vector3.Transform(pull, back), way = System.Numerics.Vector3.Transform(_way, back);
            if (down.X * down.X + down.Y * down.Y > 0.01f) _tail = -System.Numerics.Vector2.Normalize(new(down.X, down.Y));
            _weather.Update(new Weather(_falls, _snow, down.X, down.Y, down.Z, way), seconds);
            Draw();
            double took = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            (_work, _most, _frames) = (_work + took, Math.Max(_most, took), _frames + 1);
        }
        catch (Exception e)
        {
            _failed = true;
            Plugin.Logger.LogWarning($"The PDA stays dry in rain and snow: {e}");
        }
    }

    private void Read(bool on)
    {
        IsBad = on && RainController.Intensity > 0.02f;
        float hard = on && RainController.IsCameraUnderRain ? Mathf.Clamp01(RainController.Intensity) : 0f;
        // In a winter storm the game names summer as the season, and only the status tells that it snows.
        _snow = Seasons.Controller is { } seasons && seasons.Status is ESeasonStatus.Winter or ESeasonStatus.Storm;
        // Even a light rain can be seen on it.
        _falls = hard > 0.02f ? 0.18f + 0.82f * hard : 0f;
        // With the wind.
        if (_falls > 0f && RainController.FallingVectorV3 is { sqrMagnitude: > 0.0001f } way) _way = System.Numerics.Vector3.Normalize(new(way.x, way.y, way.z));
        if (_falls > 0f == _told) return;
        _told = _falls > 0f;
Plugin.Logger.LogInfo(_told ? $"{(_snow ? "Snow" : "Rain")} falls on the PDA, {hard:P0}" : $"Nothing falls on the PDA any more, {Cover:P0} covered");
    }

    /// <param name="glove">In metres from the middle of the PDA.</param>
    public void Wipe(in Glove glove) => _weather.Wipe(glove);

    /// <summary>It was put away, and dried on the way.</summary>
    public void Clear()
    {
        if (_frames > 0) Plugin.Logger.LogInfo($"Rain and snow on the PDA took {_work / _frames:F2} ms a frame, {_most:F1} ms at most, over {_frames} frames");
        (_work, _most, _frames) = (0d, 0d, 0);
        _weather.Clear();
        _shake.Reset();
        Draw();
    }

    /// <summary>Draws all of them once with nothing on them, so the game has their shaders ready.</summary>
    public void Warm(bool on)
    {
        foreach (ShapeMesh mesh in (ShapeMesh[])[_drops, _mist, _smears, _streaks, _marks, _beads, _runners, _skies, _flakes]) mesh.Warm(on);
        _layer.Warm(on);
    }

    private void Draw()
    {
        _look.Draw(_tail);
        _drops.Send();
        _mist.Send();
        _smears.Send();
        _streaks.Send();
        _marks.Send();
        _beads.Send();
        _runners.Send();
        _skies.Send();
        _flakes.Send();
        _layer.Send();
        float wet = _weather.Case.Wet;
        if (Mathf.Abs(wet - _paint) > 0.02f || wet == 0f && _paint != 0f) _model.Wet(_paint = wet);
    }

    /// <summary>What glows on the glass right now, because it shows the page.</summary>
    public IEnumerable<(Mesh Mesh, Matrix4x4 Place)> Glowing => new[] { _drops, _mist, _smears, _streaks }.Where(m => m.IsSeen).Select(m => (m.Mesh, m.Place));

    public void Destroy()
    {
        if (_paint != 0f) _model.Wet(_paint = 0f); // the model stays for the next raid
        foreach (ShapeMesh mesh in (ShapeMesh[])[_drops, _mist, _smears, _streaks, _marks, _beads, _runners, _skies, _flakes]) mesh.Destroy();
        _layer.Destroy();
        UnityEngine.Object.Destroy(_snowTexture);
        UnityEngine.Object.Destroy(_snowBumps);
        UnityEngine.Object.Destroy(_markTexture);
    }
}

/// <summary>What the meshes of the weather have in common: they lie on the PDA, are drawn after the glass, and only while there is something to see.</summary>
internal abstract class WeatherMesh
{
    private readonly GameObject _holder;
    private readonly MeshRenderer _renderer;
    private readonly Material _material;
    protected readonly Mesh _mesh;
    private readonly Il2CppStructArray<UnityEngine.Vector3> _at, _normals;
    private bool _seen;

    protected WeatherMesh(string name, Transform device, System.Numerics.Vector3[] at, System.Numerics.Vector3[] normals, System.Numerics.Vector2[] places, int[] corners, Material material)
    {
        _material = material;
        (_at, _normals) = (new(at.Length), new(at.Length));
        Bulk.Copy(at, _at);
        Bulk.Copy(normals, _normals);
        var tangents = new Il2CppStructArray<Vector4>(at.Length);
        Bulk.Copy(Enumerable.Repeat(new System.Numerics.Vector4(1f, 0f, 0f, -1f), at.Length).ToArray(), tangents);
        var first = new Il2CppStructArray<UnityEngine.Vector2>(at.Length);
        Bulk.Copy(places, first);
        _mesh = new Mesh { name = "FieldTerminal " + name, hideFlags = HideFlags.DontUnloadUnusedAsset };
        if (at.Length > 65000) _mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        _mesh.MarkDynamic();
        _mesh.vertices = _at;
        _mesh.normals = _normals;
        _mesh.tangents = tangents;
        _mesh.uv = first;
        _mesh.triangles = new Il2CppStructArray<int>(corners);
        _mesh.bounds = new Bounds(UnityEngine.Vector3.zero, new UnityEngine.Vector3(0.36f, 0.24f, 0.10f));
        GameObject holder = _holder = new GameObject(name) { layer = device.gameObject.layer };
        holder.transform.SetParent(device, false);
        holder.AddComponent<MeshFilter>().sharedMesh = _mesh;
        _renderer = holder.AddComponent<MeshRenderer>();
        _renderer.sharedMaterial = material;
        _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _renderer.motionVectorGenerationMode = MotionVectorGenerationMode.Object;
        _renderer.enabled = false;
    }

    public bool IsSeen => _seen;
    public Mesh Mesh => _mesh;
    public Matrix4x4 Place => _renderer.localToWorldMatrix;

    public void Warm(bool on) => _renderer.enabled = on || _seen;

    protected bool Show(bool seen)
    {
        if (seen != _seen) _renderer.enabled = _seen = seen;
        return seen;
    }

    protected void Send(System.Numerics.Vector3[] at, System.Numerics.Vector3[] normals)
    {
        Bulk.Copy(at, _at);
        Bulk.Copy(normals, _normals);
        _mesh.vertices = _at;
        _mesh.normals = _normals;
    }

    public virtual void Destroy()
    {
        if (_holder != null) UnityEngine.Object.Destroy(_holder);
        UnityEngine.Object.Destroy(_mesh);
        if (_material != null) UnityEngine.Object.Destroy(_material); // two may share it
    }
}

/// <summary>Many drops, flakes or marks.</summary>
internal sealed class ShapeMesh(string name, Transform device, Shapes shapes, Material material) : WeatherMesh(name, device, shapes.At, shapes.Normals, shapes.Places, shapes.Corners(), material)
{
    private readonly Il2CppStructArray<UnityEngine.Vector2> _places = new(shapes.Places.Length);

    public void Send()
    {
        if (!shapes.Changed) return;
        shapes.Changed = false;
        if (!Show(shapes.Count > 0)) return;
        Send(shapes.At, shapes.Normals);
        Bulk.Copy(shapes.Places, _places);
        _mesh.uv = _places;
    }
}

/// <summary>The layer of snow over glass and case.</summary>
internal sealed class LayerMesh(Transform device, SnowCover snow, SnowSkin skin, Material material) : WeatherMesh("snow", device, skin.At, skin.Normals, skin.Places, skin.Corners(), material)
{
    public void Send()
    {
        if (skin.Step() && Show(snow.HasLayer)) Send(skin.At, skin.Normals);
    }
}

/// <summary>A whole list into an array of the game in one go. Written one by one, every number of it would be a call into the game.</summary>
internal static class Bulk
{
    public static void Copy<T, U>(T[] from, Il2CppStructArray<U> to) where T : unmanaged where U : unmanaged => MemoryMarshal.Cast<T, U>(from).CopyTo(to.AsSpan());
}
