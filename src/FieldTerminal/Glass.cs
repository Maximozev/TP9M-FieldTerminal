using EFT.EnvironmentEffect;
using EFT.Weather;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace FieldTerminal;

/// <summary>
/// The glass of the screen, lit by the game itself. It uses the shader of the game's own monitors: the page is what
/// glows, and the sun, lamps, torches, muzzle flashes, shadows and the sky are mirrored on top of it. Dust and finger
/// marks are only seen where light falls on them, as on a real screen.
/// </summary>
internal sealed class Glass
{
    public const int Queue = 2010, WaterQueue = 2011, LitQueue = 2012; // the last: what lies on the PDA and does not glow, see GlassPasses
    private const string ShaderName = "p0/Reflective/Bumped Emissive Specular SMap";

    // How strongly it mirrors. Bare glass would be 0.22, but the page is dim for the game's light and has to stay readable.
    private const float Mirrors = 0.13f, Sky = 0.06f;
    // The glass bulges a little, so a light finds a place to shine back from more often than on a flat one.
    private const float Bulge = 5f;
    private const int Across = 16, Down = 10;

    private static Texture2D? _dust, _gloss;
    private static readonly Dictionary<(float, float), Mesh> Panes = []; // one for each size of screen
    private static bool _reported;

    private readonly Material _material;
    private readonly bool _mirrors;
    private Texture? _sky;
    private float _next, _outside = -1f, _strength = -1f, _wear = -1f, _hidden, _mirrored, _light = RoomLight.Now;

    public Material Material => _material;

    /// <summary>The glass glows as bright as RoomLight says. A plain one cannot, there the page has to.</summary>
    public bool Glows => _mirrors;

    /// <summary>The one that was changed last, and a number that is another one after each change.</summary>
    private static Glass? _latest;
    public static int Changes { get; private set; }

    /// <summary>A film of water that nothing but its bent light tells from the glass: it mirrors the same sky and glows as much.</summary>
    /// <param name="shine">How strongly it mirrors lights, with the glass as 1.</param>
    public static void Match(Material film, float shine)
    {
        if (_latest is not { } glass)
        {
            film.SetFloat("_EmissionVisibility", 1f);
            film.SetFloat("_EmissionPower", 1f);
            return;
        }
        Material from = glass._material;
        if (glass._sky != null) film.SetTexture("_Cube", glass._sky);
        film.SetColor("_ReflectColor", from.GetColor("_ReflectColor"));
        film.SetFloat("_EmissionVisibility", from.GetFloat("_EmissionVisibility"));
        film.SetFloat("_EmissionPower", from.GetFloat("_EmissionPower"));
        film.SetColor("_SpecColor", from.GetColor("_SpecColor") * shine);
    }

    /// <summary>Drops and mist show the page too, so they glow as much as the glass around them.</summary>
    public static void Light(Material water) => water.SetFloat("_EmissionPower", _latest?._light ?? 1f);

    public static void LoadPictures()
    {
        _dust = DeviceModel.ReadTexture("glass_dust.png", true);
        _gloss = DeviceModel.ReadTexture("glass_gloss.png", true);
    }

    public Glass(Texture page, Shader plain)
    {
        Shader? shader = _dust != null && _gloss != null ? Shader.Find(ShaderName) : null;
        _mirrors = shader != null && shader.isSupported;
        if (!_reported) Plugin.Logger.LogInfo($"Screen glass: {(_mirrors ? "mirrors the light" : $"plain, {plain.name}")}");
        _reported = true;
        if (!_mirrors)
        {
            _material = new Material(plain) { mainTexture = page };
            return;
        }
        // Drawn after the case. This shader cannot mark its pixels: GlassPasses does that, so that no snow lies on the screen
        // and no lighting mod takes its light away.
        _material = new Material(shader!) { name = "FieldTerminal glass", renderQueue = Queue };
        _material.SetTexture("_MainTex", _dust);  // colour: the dust, alpha: how well it mirrors
        _material.SetTexture("_SpecMap", _gloss); // red: how smooth it is
        _material.SetTexture("_EmissionMap", page);
        _material.SetVector("_DefVals", new Vector4(1f, 0f, 0f, 0f));
        _material.SetVector("_SpecVals", new Vector4(2f, 0f, 0f, 0f)); // the shader halves this, and it counts for the page too
        _material.SetFloat("_Glossness", 1f);
        _material.SetFloat("_Specularness", 1f);
        _material.SetColor("_EmissiveColor", Color.white);
        _material.SetFloat("_BumpTiling", 1f);
        _material.SetVector("_Temperature", new Vector4(0.1f, 0.2f, 0.28f, 0f)); // cool in thermal sights
        SetSky(0f);
        SetStrength(Plugin.Settings.Reflections.Value, Plugin.Settings.Wear.Value);
    }

    /// <summary>For drops and mist on the PDA: the same shader, very smooth.</summary>
    /// <param name="colour">What light falls on.</param>
    /// <param name="glows">What shows without light.</param>
    /// <param name="shine">How strongly it mirrors lights.</param>
    public static Material Water(Texture colour, Texture glows, float shine, Color tint)
    {
        Shader? shader = Shader.Find(ShaderName);
        if (shader == null || !shader.isSupported) return new Material(Shader.Find("Unlit/Texture") ?? Shader.Find("UI/Default")) { mainTexture = glows == Texture2D.blackTexture ? colour : glows };
        // After the glass, see above.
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

    /// <summary>The sky follows whether the player is inside, and whether he hides the sun in it.</summary>
    /// <param name="hidden">How much of the sun on the glass is behind his head, 0 to 1, see GlassShadow.</param>
    public void Update(Camera camera, float hidden, float dt)
    {
        if (!_mirrors) return;
        if (_light != RoomLight.Now) { _light = RoomLight.Now; Shine(); }
        float strength = Plugin.Settings.Reflections.Value, wear = Plugin.Settings.Wear.Value;
        if (Time.time >= _next)
        {
            _next = Time.time + 1f;
            if (_sky == null) FindSky(camera);
        }
        float outside = _sky != null && EnvironmentManager.Instance is { } place && place.Environment == EnvironmentType.Outdoor ? 1f : 0f;
        float eased = _outside < 0f ? outside : Mathf.MoveTowards(_outside, outside, dt / 0.6f);
        if (Mathf.Approximately(eased, _outside) && Mathf.Approximately(strength, _strength) && Mathf.Approximately(wear, _wear) && Mathf.Abs(hidden - _hidden) < 0.004f) return;
        (_outside, _hidden) = (eased, hidden);
        SetStrength(strength, wear);
        // It says that something is new, so it comes last.
        SetSky(Sky * Worn(strength, wear) * eased * (1f - hidden));
    }

    /// <summary>With cracks in it. Null: it is whole.</summary>
    /// <param name="pieces">Which way each piece leans, so that they catch the light one by one.</param>
    public void Crack(Texture? cracked, Texture? pieces)
    {
        if (!_mirrors) return;
        _material.SetTexture("_MainTex", cracked != null ? cracked : _dust);
        if (pieces == null && !_pieces) return; // the shader's own flat one is still in there
        if (!_material.HasProperty("_BumpMap"))
        {
            if (!_noPieces) Plugin.Logger.LogWarning("The glass of this game has no relief: broken pieces do not catch the light one by one.");
            _noPieces = true;
            return;
        }
        _pieces = true;
        _material.SetTexture("_BumpMap", pieces != null ? pieces : Flat);
    }

    private bool _pieces;
    private static bool _noPieces;
    private static Texture2D? _flat;

    /// <summary>The relief of glass that is whole again.</summary>
    private static Texture2D Flat
    {
        get
        {
            if (_flat != null) return _flat;
            _flat = new Texture2D(4, 4, TextureFormat.RGBA32, false, true) { name = "FieldTerminal whole glass", hideFlags = HideFlags.DontUnloadUnusedAsset };
            _flat.SetPixels32(new Il2CppStructArray<Color32>(Enumerable.Repeat(new Color32(255, 128, 255, 128), 16).ToArray()));
            _flat.Apply(false, false);
            return _flat;
        }
    }

    /// <summary>Dust and finger marks take from what the glass mirrors: all of it when clean, about 60% at normal wear, less than half at the most.</summary>
    private static float Worn(float strength, float wear) => strength / (1f + 0.6f * wear);

    private void SetStrength(float strength, float wear)
    {
        (_strength, _wear) = (strength, wear);
        float dust = strength * wear / 8f; // the picture is drawn eight times brighter, because dark greys do not survive its compression
        _material.SetColor("_Color", new Color(dust, dust, dust, 1f));
        // Never quite nothing: what others work out from it stays a number.
        float mirrors = Mirrors * Mathf.Max(Worn(strength, wear), 0.02f);
        _material.SetColor("_SpecColor", new Color(mirrors, mirrors, mirrors * 1.06f, 1f));
    }

    /// <summary>The shader mixes the sky and the page, half and half, so both are doubled to be right again.</summary>
    private void SetSky(float strength)
    {
        _mirrored = strength;
        _material.SetFloat("_EmissionVisibility", strength > 0f ? 0.5f : 1f);
        Shine();
        _material.SetColor("_ReflectColor", new Color(2f * strength, 2f * strength, 2f * strength, 1f));
    }

    /// <summary>How bright the page is, see RoomLight. The page itself does not have to be drawn again for it.</summary>
    private void Shine()
    {
        _material.SetFloat("_EmissionPower", (_mirrored > 0f ? 2f : 1f) * _light);
        (_latest, Changes) = (this, Changes + 1);
    }

    /// <summary>The picture of the sky that the game keeps up to date for its own reflections.</summary>
    private void FindSky(Camera camera)
    {
        try
        {
            AmbientLight? light = camera.GetComponent<AmbientLight>();
            if (light == null) light = WeatherController.Instance?.TryCast<WeatherControllerMono>()?._timeOfDayController?.AmbientLightScript;
            _sky = light != null ? light.CubeRT : null;
            if (_sky != null) _material.SetTexture("_Cube", _sky);
        }
        catch (Exception e)
        {
            _next = float.MaxValue; // lights still work without it
            Plugin.Logger.LogWarning($"The screen does not mirror the sky: {e.Message}");
        }
    }

    /// <summary>A flat pane that is lit as if it bulged.</summary>
    public static Mesh Pane(float width, float height)
    {
        if (Panes.TryGetValue((width, height), out Mesh? made) && made != null) return made;
        (Vector3[] positions, Vector3[] normals, Vector2[] places, int[] corners) = Grid(width, height, Across, Down);
        var mesh = new Mesh { name = "FieldTerminal glass", hideFlags = HideFlags.DontUnloadUnusedAsset };
        mesh.vertices = new Il2CppStructArray<Vector3>(positions);
        mesh.normals = new Il2CppStructArray<Vector3>(normals);
        mesh.uv = new Il2CppStructArray<Vector2>(places);
        mesh.triangles = new Il2CppStructArray<int>(corners);
        mesh.RecalculateBounds();
        mesh.RecalculateTangents();
        return Panes[(width, height)] = mesh;
    }

    /// <summary>The points of a pane, and the way it faces there.</summary>
    public static (Vector3[] Positions, Vector3[] Normals, Vector2[] Places, int[] Corners) Grid(float width, float height, int across, int down)
    {
        int points = (across + 1) * (down + 1);
        var positions = new Vector3[points];
        var normals = new Vector3[points];
        var places = new Vector2[points];
        var corners = new int[across * down * 6];
        for (int y = 0, i = 0; y <= down; y++)
        for (int x = 0; x <= across; x++, i++)
        {
            float u = (float)x / across, v = (float)y / down;
            positions[i] = new Vector3((u - 0.5f) * width, (v - 0.5f) * height, 0f);
            normals[i] = Quaternion.Euler((v - 0.5f) * 2f * Bulge, (0.5f - u) * 2f * Bulge, 0f) * Vector3.back;
            places[i] = new Vector2(u, v);
        }
        for (int y = 0, i = 0; y < down; y++)
        for (int x = 0; x < across; x++)
        {
            int at = y * (across + 1) + x, above = at + across + 1;
            corners[i++] = at; corners[i++] = above; corners[i++] = above + 1;
            corners[i++] = at; corners[i++] = above + 1; corners[i++] = at + 1;
        }
        return (positions, normals, places, corners);
    }

    public void Destroy()
    {
        if (_latest == this) (_latest, Changes) = (null, Changes + 1); // the next one may be a plain one, which never becomes the latest
        if (_material != null) UnityEngine.Object.Destroy(_material);
    }
}
