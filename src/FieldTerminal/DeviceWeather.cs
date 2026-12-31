using FieldTerminal.Core;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using Quaternion = FieldTerminal.Plain.Quaternion; // see PlainMath
using Vector3 = FieldTerminal.Plain.Vector3;

namespace FieldTerminal;

/// <summary>
/// Rain and snow on the PDA. The game says how hard it falls and whether the player stands under the open sky. What gathers on the glass and the case, and its
/// shapes, come from Core (Weathering, WeatherLook) as plain numbers; here they are handed to the game when they have changed. Drops on the glass have the shader of the
/// screen, so they show the page. Snow, drops on the case, dark edges and glints have that of the case: only the world lights them.
/// </summary>
internal sealed class DeviceWeather
{
    private static Task<WeatherPictures.Pair>? _snowPicture;

    private readonly Weathering _weather;
    private readonly WeatherLook _look;
    private readonly DeviceModel _model;
    private readonly ShapeMesh _drops, _mist, _smears, _streaks, _marks, _beads, _runners, _skies, _flakes;
    private readonly LayerMesh _layer;
    private readonly Texture2D _snowTexture, _snowBumps, _markTexture;
    private readonly Material _snowMaterial;
    private readonly Shake _shake = new();
    private float _next, _falls, _paint;
    private Texture? _colour; // of the case, seen through the drops on it
    private Vector3 _way = new(0f, -1f, 0f);
    private System.Numerics.Vector2 _tail = System.Numerics.Vector2.UnitY;
    private bool _snow, _failed, _told, _near;
    // A thin film of water has no colour of its own, or it looks like paint. Against the glass, which is 1.
    private const float SmearShine = 2.2f, StreakShine = 1.8f;
    private int _glass = -1;

    /// <summary>0 to 1: how much of the screen is hard to read.</summary>
    public float Cover => _weather.Cover;
    public bool IsSnow => _snow;

    /// <summary>Makes the picture of the snow, on another thread: it takes some milliseconds.</summary>
    public static void Prepare() => _snowPicture ??= Task.Run(WeatherPictures.Snow);

    /// <param name="middle">The middle of the glass on the PDA.</param>
    public DeviceWeather(Transform device, UnityEngine.Vector3 middle, DeviceModel model, Texture page)
    {
        _model = model;
        _colour = model.Colour;
        Prepare();
        _weather = new Weathering(model.Relief, WeatherLook.OnGlass);
        _look = new WeatherLook(_weather, model.Unit);
        WeatherPictures.Pair snow = _snowPicture!.Result;
        _snowTexture = Picture("snow", snow.Colour, WeatherPictures.Wide, WeatherPictures.High);
        _snowBumps = Picture("snow bumps", snow.Bumps, WeatherPictures.Wide, WeatherPictures.High, true);
        _markTexture = Picture("marks", WeatherPictures.Marks(), 4, 4);
        Texture2D white = Texture2D.whiteTexture, black = Texture2D.blackTexture;
        _drops = new ShapeMesh("drops", device, _look.Drops, Glass.Water(black, page, 0.55f, new Color(0.05f, 0.05f, 0.05f)));
        _mist = new ShapeMesh("mist", device, _look.Mist, Glass.Water(white, page, 0.45f, new Color(0.13f, 0.13f, 0.14f)));
        _smears = new ShapeMesh("smears", device, _look.Smears, Glass.Water(black, page, SmearShine * 0.13f, Color.black));
        _streaks = new ShapeMesh("streaks", device, _look.Streaks, Glass.Water(black, page, StreakShine * 0.13f, Color.black));
        _marks = new ShapeMesh("marks", device, _look.Marks, Lit(_markTexture, 0.3f));
        _beads = new ShapeMesh("beads", device, _look.Beads, Lit(model.Colour ?? white, 1f));
        _runners = new ShapeMesh("runners", device, _look.Runners, Lit(model.Colour ?? white, 1f));
        _skies = new ShapeMesh("skies", device, _look.Skies, Lit(_markTexture, 0.3f));
        _flakes = new ShapeMesh("flakes", device, _look.Flakes, _snowMaterial = Lit(_snowTexture, 0.15f));
        _snowMaterial.SetTexture("_BumpMap", _snowBumps);
        _layer = new LayerMesh(device, _weather.Snow, new SnowSkin(_weather.Snow, model.Relief), _snowMaterial);
        if (Mathf.Abs(middle.z + model.Unit.Front) > 0.0005f) Plugin.Logger.LogWarning($"The glass is at {middle.z}, the weather expects it at {-model.Unit.Front}");
    }

    /// <summary>The shader of the case. It does not glow, and has the mark that keeps the game's own snow away.</summary>
    /// <param name="smooth">0 to 1, for how sharp it shines. How strongly is in the picture.</param>
    private static Material Lit(Texture colour, float smooth)
    {
        Shader? shader = Shader.Find("p0/Reflective/Bumped Specular SMap");
        if (shader == null || !shader.isSupported) return new Material(Shader.Find("Standard") ?? Shader.Find("Unlit/Texture")) { name = "FieldTerminal weather", mainTexture = colour, renderQueue = Glass.WaterQueue };
        var material = new Material(shader) { name = "FieldTerminal weather", hideFlags = HideFlags.DontUnloadUnusedAsset, mainTexture = colour, renderQueue = Glass.WaterQueue };
        material.SetTexture("_SpecMap", Texture2D.whiteTexture);
        material.SetColor("_Color", Color.white);
        material.SetFloat("_Glossness", smooth);
        material.SetFloat("_Specularness", 1f);
        material.SetTexture("_Cube", DeviceFinish.Dark);
        material.SetColor("_ReflectColor", Color.black);
        material.SetVector("_SpecVals", new Vector4(1f, 1f, 0f, 0f));
        material.SetFloat("_StencilType", 2f);
        return material;
    }

    private static Texture2D Picture(string name, byte[] points, int wide, int high, bool linear = false)
    {
        var texture = new Texture2D(wide, high, TextureFormat.RGBA32, true, linear) { name = "FieldTerminal " + name, hideFlags = HideFlags.DontUnloadUnusedAsset, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
        Compat.FullSize.Keep(texture);
        var colours = new Il2CppStructArray<Color32>(wide * high);
        Compat.Bulk.Copy(points, colours);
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
            bool on = Plugin.Settings.Weather.Value;
            if (Time.time >= _next) { _next = Time.time + 0.25f; Read(on, position); }
            if (!on) { if (!_weather.IsClear) Clear(); return; }
            System.Numerics.Vector3 pull = _shake.Update(new(position.x, position.y, position.z), seconds);
            if (_falls <= 0f && _weather.IsClear) return;
            Quaternion back = Quaternion.Inverse(rotation);
            Vector3 down = back * new Vector3(pull.X, pull.Y, pull.Z), way = back * _way;
            if (down.x * down.x + down.y * down.y > 0.01f) _tail = -System.Numerics.Vector2.Normalize(new(down.x, down.y));
            _weather.Update(new Weather(_falls * Plugin.Settings.WeatherAmount.Value, _snow, down.x, down.y, down.z, new(way.x, way.y, way.z)), seconds);
            Draw();
        }
        catch (Exception e)
        {
            _failed = true;
            Plugin.Logger.LogWarning($"The PDA stays dry in rain and snow: {e}");
        }
    }

    private void Read(bool on, UnityEngine.Vector3 place)
    {
        float comes = on ? Mathf.Clamp01(Compat.Falling.Hard) : 0f, hard = comes > 0.02f && Compat.Falling.Reaches(place) ? comes : 0f;
        // In a winter storm the game names summer as the season, and only the status tells that it snows. A mod may let it snow in any season.
        _snow = Compat.Falling.IsSnow || Seasons.Controller is { } seasons && seasons.Status is ESeasonStatus.Winter or ESeasonStatus.Storm;
        // Even a light rain can be seen on it.
        _falls = hard > 0.02f ? 0.18f + 0.82f * hard : 0f;
        // With the wind.
        if (_falls > 0f && Compat.Falling.Way is { sqrMagnitude: > 0.0001f } way) _way = ((Vector3)way).normalized;
        if ((comes > 0.02f, _falls > 0f) == (_near, _told)) return;
        (_near, _told) = (comes > 0.02f, _falls > 0f);
        ActionLog.Did(_near && !_told ? $"{(_snow ? "snow" : "rain")} falls, {comes:P0}, but the PDA is under a roof" : _told ? $"{(_snow ? "snow" : "rain")} falls on the PDA, {hard:P0}" : $"nothing falls on the PDA any more, {Cover:P0} covered{(_drops.IsSeen ? ", drops" : "")}{(_flakes.IsSeen ? ", flakes" : "")}{(_layer.IsSeen ? ", snow layer" : "")}");
    }

    /// <param name="glove">In metres from the middle of the PDA.</param>
    public void Wipe(in Glove glove)
    {
        _weather.Wipe(glove);
    }

    /// <summary>It was put away, and dried on the way.</summary>
    public void Clear()
    {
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
        if (_glass != Glass.Changes)
        {
            _glass = Glass.Changes;
            _smears.Match(SmearShine);
            _streaks.Match(StreakShine);
            _drops.Light();
            _mist.Light();
        }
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
        if (_colour != _model.Colour) { _colour = _model.Colour; _beads.Through(_colour); _runners.Through(_colour); }
        float wet = _weather.Case.Wet;
        if (Mathf.Abs(wet - _paint) > 0.02f || wet == 0f && _paint != 0f) _model.Wet(_paint = wet);
    }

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

    /// <summary>The case under it looks different now.</summary>
    public void Through(Texture? picture) { if (picture != null) _material.mainTexture = picture; }

    protected WeatherMesh(string name, Transform device, System.Numerics.Vector3[] at, System.Numerics.Vector3[] normals, System.Numerics.Vector2[] places, int[] corners, Material material)
    {
        _material = material;
        (_at, _normals) = (new(at.Length), new(at.Length));
        Compat.Bulk.Copy(at, _at);
        Compat.Bulk.Copy(normals, _normals);
        var tangents = new Il2CppStructArray<Vector4>(at.Length);
        Compat.Bulk.Copy(Enumerable.Repeat(new System.Numerics.Vector4(1f, 0f, 0f, -1f), at.Length).ToArray(), tangents);
        var first = new Il2CppStructArray<UnityEngine.Vector2>(at.Length);
        Compat.Bulk.Copy(places, first);
        _mesh = new Mesh { name = "FieldTerminal " + name, hideFlags = HideFlags.DontUnloadUnusedAsset };
        if (at.Length > 65000) _mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        _mesh.MarkDynamic();
        _mesh.vertices = _at;
        _mesh.normals = _normals;
        _mesh.tangents = tangents;
        _mesh.uv = first;
        _mesh.triangles = new Il2CppStructArray<int>(corners);
        _mesh.bounds = new Bounds(UnityEngine.Vector3.zero, new UnityEngine.Vector3(0.36f, 0.24f, 0.10f));
        GameObject holder = _holder = new GameObject(name);
        holder.transform.SetParent(device, false);
        holder.AddComponent<MeshFilter>().sharedMesh = _mesh;
        _renderer = holder.AddComponent<MeshRenderer>();
        _renderer.sharedMaterial = material;
        _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _renderer.motionVectorGenerationMode = MotionVectorGenerationMode.Object;
        _renderer.enabled = false;
    }

    public bool IsSeen => _seen;

    /// <summary>How bright the page in it is.</summary>

    /// <summary>As the glass is right now, see Glass.</summary>
    public void Match(float shine) => Glass.Match(_material, shine);
    public void Light() => Glass.Light(_material);

    public void Warm(bool on) => _renderer.enabled = on || _seen;

    protected bool Show(bool seen)
    {
        if (seen != _seen) _renderer.enabled = _seen = seen;
        return seen;
    }

    protected void Send(System.Numerics.Vector3[] at, System.Numerics.Vector3[] normals)
    {
        Compat.Bulk.Copy(at, _at);
        Compat.Bulk.Copy(normals, _normals);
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
        Compat.Bulk.Copy(shapes.Places, _places);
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
