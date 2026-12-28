using FieldTerminal.Core;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace FieldTerminal;

/// <summary>
/// The PDA's meshes and textures, made by assets/model/build_pda.py after JoelHauser's model, and stored inside the plugin. They are put
/// together here with the game's own shader, so no asset bundle is needed.
/// </summary>
internal sealed class TabletModel
{
    /// <summary>The glass: just in front of the case's own panel, and a little to the left of its middle.</summary>
    public static readonly Vector3 Glass = new(-0.0045f, 0.0012f, -0.0118f);

    private enum Part { Power, Pad, Ok, LedRed, LedGreen, Camera, Flash }

    // The middle of the pad, and how far things go in. The thumbs are fitted to these.
    private static readonly Vector3 PadAt = new(0.0995f, 0.0100f, -0.0110f);
    private const float PowerTravel = 0.0014f, OkTravel = 0.0008f, PadSink = 0.0003f, PadTilt = 4.5f;

    private Mesh? _mesh, _coverMesh;
    private readonly Mesh[] _partMeshes = new Mesh[Enum.GetValues<Part>().Length];
    private readonly Dictionary<BatteryShape, Mesh> _cells = [];
    private Skin? _body, _battery;

    // On the device that was made last.
    private Transform? _cover;
    private readonly GameObject?[] _moving = new GameObject?[Enum.GetValues<Part>().Length];
    private Material? _lit;
    private bool _isLit;
    private readonly GameObject?[] _parts = new GameObject?[4];
    private readonly BatteryShape?[] _shapes = new BatteryShape?[4];

    private const float CoverLift = 0.0013f;

    /// <summary>Pictures and the material made of them.</summary>
    private sealed class Skin(string name)
    {
        private readonly Texture2D _color = ReadTexture(name + "_DiffuseSpec.png", linear: false), _normal = ReadTexture(name + "_NormalPacked.png", linear: true),
            _gloss = ReadTexture(name + "_Gloss.png", linear: true);
        private Material? _material;

        public void Paint(Color color, float gloss)
        {
            _material?.SetColor("_Color", color);
            _material?.SetFloat("_Glossness", gloss);
        }

        public Texture2D Picture => _color;

        public string Size => $"{_color.width} and {_gloss.width}";

        public Material? Material
        {
            get
            {
                if (_material != null) return _material;
                Shader? shader = Shader.Find("p0/Reflective/Bumped Specular SMap");
                bool game = shader != null;
                if (shader == null) shader = Shader.Find("Standard");
                if (shader == null) return null;
                _material = new Material(shader) { hideFlags = HideFlags.DontUnloadUnusedAsset, mainTexture = _color };
                _material.SetTexture("_BumpMap", _normal);
                if (game)
                {
                    // Strength of the shine is the colour's alpha, its sharpness the gloss picture.
                    _material.SetTexture("_SpecMap", _gloss);
                    _material.SetColor("_Color", Color.white);
                    _material.SetFloat("_Glossness", 1f);
                    _material.SetFloat("_Specularness", 1f);
                    _material.SetColor("_ReflectColor", Color.black);
                    _material.SetVector("_SpecVals", new Vector4(1f, 1f, 0f, 0f));
                }
                else _material.EnableKeyword("_NORMALMAP");
                Plugin.Logger.LogInfo($"{name} shader: {shader.name}");
                return _material;
            }
        }
    }

    public void Load()
    {
        try
        {
            // Its front and top for rain and snow, on another thread: it takes a moment.
            _relief = Task.Run(() =>
            {
                (float[] points, int[] corners) = ReadPoints("pda_body.mesh");
                return new Relief(points, corners, default, DeviceUnit.Pda);
            });
            _mesh = ReadMesh("pda_body.mesh");
            _coverMesh = ReadMesh("pda_cover.mesh");
            foreach (Part part in Enum.GetValues<Part>()) _partMeshes[(int)part] = ReadMesh($"pda_{part.ToString().ToLowerInvariant()}.mesh");
            _body = new Skin("T_PDA");
            _cells[BatteryShape.Cells] = ReadMesh("pda_battery_aa.mesh");
            _cells[BatteryShape.Green] = ReadMesh("pda_battery_green.mesh");
            _cells[BatteryShape.Pack] = ReadMesh("pda_battery_pack.mesh");
            _battery = new Skin("T_PDA_Battery");
            Plugin.Logger.LogInfo($"PDA model: {_mesh.vertexCount} points, textures {_body.Size}, batteries {_battery.Size}");
        }
        catch (Exception e) { Plugin.Logger.LogError($"The PDA model could not be loaded: {e}"); }
    }

    /// <summary>Returns false when there is no model to show.</summary>
    public bool AddTo(Transform device)
    {
        if (_mesh == null || _coverMesh == null || _partMeshes.Contains(null!) || _body?.Material is not { } material) return false;
        Add("Case", device, _mesh, material);
        _cover = Add("Cover", device, _coverMesh, material).transform;
        foreach (Part part in Enum.GetValues<Part>()) _moving[(int)part] = Add(part.ToString(), device, _partMeshes[(int)part], material);
        _isLit = _shines = false;
        for (int i = 0; i < _parts.Length; i++) (_parts[i], _shapes[i]) = (null, null);
        return true;
    }

    /// <summary>Puts the cover and the batteries where they are at this moment of a battery change.</summary>
    /// <param name="hand">The hand that holds them. Null: it is not there, and they are drawn where they belong.</param>
    public void Show(in ChangeState now, BatteryShape? old, BatteryShape? fresh, ArmPoser.Carry? hand)
    {
        if (_cover == null) return;
        _cover.localPosition = new Vector3(0f, BatteryChange.CoverSlide * now.Cover, CoverLift * Mathf.Clamp01(now.Cover * 6f));
        Show(0, old, now.Old1, hand);
        Show(1, old, now.Old2, hand);
        Show(2, fresh, now.New1, hand);
        Show(3, fresh, now.New2, hand);
    }

    private PdaCase _paint;
    private Color _color = Color.white;
    private float _wet;
    private Task<Relief>? _relief;

    /// <summary>What the weather needs: the shape of the case, and its picture.</summary>
    public Relief Relief => _relief!.Result;
    public Texture? Picture => _body?.Picture;

    /// <summary>Wet plastic is a little darker and shines more.</summary>
    public void Wet(float wet)
    {
        _wet = wet;
        float dark = 1f - 0.16f * wet;
        _body?.Paint(new Color(_color.r * dark, _color.g * dark, _color.b * dark), 1f + 0.8f * wet);
    }

    /// <summary>The paint of the case. The batteries keep their own.</summary>
    public void Paint(PdaCase paint)
    {
        if (paint == _paint) return;
        _paint = paint;
        (float red, float green, float blue) = Themes.Paint(paint);
        _color = new Color(red, green, blue);
        Wet(_wet);
    }

    /// <summary>The buttons go down as far as the thumbs are on them. The pad leans to the side that is pressed, as JoelHauser made it.</summary>
    /// <param name="power">How far the power button is down, 0 to 1.</param>
    /// <param name="on">The screen is on, and with it the green light.</param>
    public void Press(PadThumb thumb, float power, bool on)
    {
        if (Of(Part.Power) is not { } button || Of(Part.Pad) is not { } pad || Of(Part.Ok) is not { } ok) return;
        button.localPosition = new Vector3(0f, 0f, PowerTravel * power);
        float down = thumb.Depth, aside = Mathf.Min(1f, Mathf.Sqrt(thumb.X * thumb.X + thumb.Y * thumb.Y)), lean = Mathf.Max(down, thumb.Push * 0.35f) * PadTilt;
        Quaternion tilt = Quaternion.Euler(thumb.Y * lean, -thumb.X * lean, 0f);
        pad.localRotation = ok.localRotation = tilt;
        // The meshes are in the case's own space, so they are turned around the pad's middle.
        Vector3 turned = PadAt - tilt * PadAt;
        pad.localPosition = turned + new Vector3(0f, 0f, PadSink * down * aside);
        ok.localPosition = turned + new Vector3(0f, 0f, down * Mathf.Lerp(OkTravel, PadSink, aside));

        if (on == _isLit || _moving[(int)Part.LedGreen] is not { } light || light == null || _body?.Material is not { } dark) return;
        _isLit = on;
        light.GetComponent<MeshRenderer>().sharedMaterial = on ? _lit ??= Lit(new Color(0.07f, 0.52f, 0.10f)) ?? dark : dark;
    }

    private Material? _shining;
    private bool _shines;

    /// <summary>The lamp on the back is on, and looks it.</summary>
    public void Flash(bool on)
    {
        if (on == _shines || _moving[(int)Part.Flash] is not { } lamp || lamp == null || _body?.Material is not { } dark) return;
        _shines = on;
        lamp.GetComponent<MeshRenderer>().sharedMaterial = on ? _shining ??= Lit(new Color(0.95f, 0.97f, 1f)) ?? dark : dark;
    }

    // The lens and the lamp on the back, from the middle of the case. JoelHauser's model has them there.
    public static readonly Vector3 Lens = new(-0.1057f, 0.04725f, 0.0124f), Lamp = new(-0.0895f, 0.04725f, 0.0131f);

    private Transform? Of(Part part) => _moving[(int)part] is { } thing && thing != null ? thing.transform : null;

    /// <summary>For a light: the same in any darkness.</summary>
    private static Material? Lit(Color color)
    {
        Shader? shader = Shader.Find("Unlit/Texture") ?? Shader.Find("UI/Default");
        if (shader == null) return null;
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontUnloadUnusedAsset };
        for (int i = 0; i < 4; i++) texture.SetPixel(i % 2, i / 2, color);
        texture.Apply();
        return new Material(shader) { hideFlags = HideFlags.DontUnloadUnusedAsset, mainTexture = texture };
    }

    /// <summary>Closed, with nothing to be seen inside.</summary>
    public void Close() => Show(default, null, null, null);

    private void Show(int i, BatteryShape? shape, BatteryPart place, in ArmPoser.Carry? hand)
    {
        GameObject? part = _parts[i];
        if (shape is not { } kind || !place.Seen || _battery?.Material is not { } material)
        {
            if (part != null) part.SetActive(false);
            return;
        }
        if (part == null) _parts[i] = part = Add("Battery", _cover!.parent, _cells[kind], material);
        else if (_shapes[i] != kind) part.GetComponent<MeshFilter>().sharedMesh = _cells[kind];
        _shapes[i] = kind;
        // The places are written for a PDA with its back up: there y and z point the other way.
        Quaternion backUp = Quaternion.Euler(180f, 0f, 0f), turn = Quaternion.Euler(place.Pitch, place.Yaw, place.Roll);
        part.transform.localPosition = ArmPoser.Slot + backUp * new Vector3(place.X, place.Y, place.Z);
        part.transform.localRotation = backUp * turn * Quaternion.Inverse(backUp);
        if (place.Held && hand is { Away: > 0f } carry)
        {
            // Away from the PDA it stays as it lies in the hand.
            Quaternion toHand = Quaternion.Inverse(carry.Hand);
            Vector3 there = carry.Palm.TransformPoint(toHand * (new Vector3(place.X, place.Y, place.Z) - carry.Wrist));
            Quaternion lies = carry.Palm.rotation * (toHand * turn * Quaternion.Inverse(backUp));
            part.transform.position = Vector3.Lerp(part.transform.position, there, carry.Away);
            part.transform.rotation = Quaternion.Slerp(part.transform.rotation, lies, carry.Away);
        }
        part.SetActive(true);
    }

    private static GameObject Add(string name, Transform parent, Mesh mesh, Material material)
    {
        var part = new GameObject(name) { layer = parent.gameObject.layer };
        part.transform.SetParent(parent, false);
        part.AddComponent<MeshFilter>().sharedMesh = mesh;
        part.AddComponent<MeshRenderer>().sharedMaterial = material;
        return part;
    }

    private static (float[] Points, int[] Corners) ReadPoints(string name)
    {
        using var reader = new BinaryReader(Open(name));
        var points = new float[reader.ReadInt32() * 8];
        var corners = new int[reader.ReadInt32()];
        for (int i = 0; i < points.Length; i++) points[i] = reader.ReadSingle();
        for (int i = 0; i < corners.Length; i++) corners[i] = reader.ReadUInt16();
        return (points, corners);
    }

    /// <summary>Points (position, normal, texture place: 8 floats each) and 16-bit triangle corners.</summary>
    private static Mesh ReadMesh(string name)
    {
        using var reader = new BinaryReader(Open(name));
        int points = reader.ReadInt32(), corners = reader.ReadInt32();
        var positions = new Vector3[points];
        var normals = new Vector3[points];
        var places = new Vector2[points];
        for (int i = 0; i < points; i++)
        {
            positions[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            normals[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            places[i] = new Vector2(reader.ReadSingle(), reader.ReadSingle());
        }
        var triangles = new int[corners];
        for (int i = 0; i < corners; i++) triangles[i] = reader.ReadUInt16();

        var mesh = new Mesh { name = "FieldTerminal tablet", hideFlags = HideFlags.DontUnloadUnusedAsset };
        mesh.vertices = new Il2CppStructArray<Vector3>(positions);
        mesh.normals = new Il2CppStructArray<Vector3>(normals);
        mesh.uv = new Il2CppStructArray<Vector2>(places);
        mesh.triangles = new Il2CppStructArray<int>(triangles);
        mesh.RecalculateBounds();
        mesh.RecalculateTangents();
        return mesh;
    }

    internal static Texture2D ReadTexture(string name, bool linear)
    {
        using Stream stream = Open(name);
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, true, linear)
        {
            name = name, hideFlags = HideFlags.DontUnloadUnusedAsset, anisoLevel = 8, filterMode = FilterMode.Trilinear,
        };
        if (!ImageConversion.LoadImage(texture, new Il2CppStructArray<byte>(bytes), false)) throw new InvalidDataException($"{name} is not a picture");
        texture.Compress(true);
        texture.Apply(false, true);
        return texture;
    }

    private static Stream Open(string name) => typeof(TabletModel).Assembly.GetManifestResourceStream(name)
        ?? throw new FileNotFoundException($"{name} is not in the plugin");
}
