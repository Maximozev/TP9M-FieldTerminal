using System.IO.Compression;
using System.Text;
using FieldTerminal.Core;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace FieldTerminal;

/// <summary>
/// The meshes and textures of one device, made by assets/model/build_*.py and stored inside the plugin. They are put
/// together here with the game's own shader, so no asset bundle is needed. The files are read and unpacked on another thread, without
/// the game, and handed to the game one at a time, so that changing the device does not make it stutter.
/// </summary>
internal sealed class DeviceModel(DeviceUnit unit)
{
    private sealed record Part(string Name, Vector3 Pivot, Mesh Mesh);

    private readonly List<Part> _parts = [];
    private Texture2D? _color, _normal, _gloss;
    private Material? _material;
    private Lamp? _red, _green, _flash;
    // The lights of the drives, green on the white one and blue on the other, cut out of their meshes by tools/model/make_usb_light.py.
    private DriveLamp[]? _driveLamps;
    private readonly DeviceFinish _finish = new(unit);

    /// <summary>A texture as the graphics card wants it, and a mesh as the file has it: plain numbers.</summary>
    internal sealed record Picture(string Name, int Width, int Height, TextureFormat Kind, byte[] Data);
    private sealed record Shape(string Name, float[] Pivot, float[] Points, int[] Corners);

    private Task<(Shape[] Shapes, Picture[] Pictures, Relief Relief, Shape[] Batteries, Shape[] Sticks)>? _files;
    private int _step;

    // The batteries that can be put into it. The console has no place for them.
    private static readonly (BatteryShape Shape, string Mesh)[] Batteries = [(BatteryShape.Cells, "pda_battery_aa.mesh"), (BatteryShape.Green, "pda_battery_green.mesh"), (BatteryShape.Pack, "pda_battery_pack.mesh")];
    private static readonly string[] Maps = ["_DiffuseSpec", "_NormalPacked", "_Gloss"];
    private readonly Dictionary<BatteryShape, Mesh> _batteries = [];
    private readonly Texture2D?[] _batteryMaps = new Texture2D?[3];
    private Material? _batteryMaterial;
    // The USB sticks that have a model, in the order of UsbDrive, for the devices with a port for them. A release has only the one with recordings.
    private static readonly (string Mesh, string Pictures)[] Drives = !DriveUpdates.AreIn ? [("pda_usb_key.mesh", "T_PDA_UsbKey")] : [("pda_usb_key.mesh", "T_PDA_UsbKey"), ("pda_usb_slider.mesh", "T_PDA_UsbSlider"), ("pda_usb_snake.mesh", "T_PDA_UsbSnake"),
        ("pda_usb_blocks.mesh", "T_PDA_UsbBlocks"), ("pda_usb_thermal.mesh", "T_PDA_UsbThermal")];
    private readonly Mesh?[] _sticks = new Mesh?[Drives.Length];
    private readonly Texture2D?[] _stickMaps = new Texture2D?[3 * Drives.Length];
    private readonly Material?[] _stickMaterials = new Material?[Drives.Length];
    private bool HasBatteries => unit.Kind != PdaUnit.HandheldConsole;

    public DeviceUnit Unit => unit;
    /// <summary>Nothing more is to come. If it failed there is a plain box instead.</summary>
    public bool IsReady { get; private set; }

    /// <summary>Starts to read the files, on another thread.</summary>
    public void Begin()
    {
        DeviceWeather.Prepare();
        _files ??= Task.Run(() =>
        {
            Shape[] shapes = ReadShapes(unit.Mesh);
            Shape? body = shapes.FirstOrDefault(s => s.Name == "Body");
            Relief relief = body == null ? Relief.Flat(unit) : new Relief(body.Points, body.Corners, new System.Numerics.Vector3(body.Pivot[0], body.Pivot[1], body.Pivot[2]), unit);
            IEnumerable<Picture> pictures = Maps.Select(p => ReadPicture(unit.Pictures + p + ".tex"));
            if (HasBatteries) pictures = pictures.Concat(Maps.Select(p => ReadPicture("T_PDA_Battery" + p + ".tex")));
            if (unit.Usb != null) pictures = pictures.Concat(Drives.SelectMany(d => Maps.Select(p => ReadPicture(d.Pictures + p + ".tex"))));
            return (shapes, pictures.ToArray(), relief, HasBatteries ? Batteries.Select(b => ReadShape(b.Mesh)).ToArray() : [], unit.Usb != null ? Drives.Select(d => ReadShape(d.Mesh)).ToArray() : []);
        });
    }

    /// <summary>Every frame until it is ready: gives the game one more thing.</summary>
    public void Step()
    {
        // What the case is made of can change at any time.
        if (_finish.Step(_material, Plugin.Settings.CaseOf(unit.Kind).Value)) Paint();
        if (IsReady) return;
        Begin();
        if (!_files!.IsCompleted) return;
        try
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            (Shape[] shapes, Picture[] pictures, _relief, Shape[] batteries, Shape[] drives) = _files.Result;
            int first = pictures.Length, last = first + shapes.Length, all = last + batteries.Length + drives.Length, sticks = HasBatteries ? 6 : 3;
            if (_step < first)
            {
                Texture2D made = Make(pictures[_step], linear: _step % 3 > 0);
                if (_step == 0) _color = made; else if (_step == 1) _normal = made; else if (_step == 2) _gloss = made; else if (_step < sticks) _batteryMaps[_step - 3] = made; else _stickMaps[_step - sticks] = made;
            }
            else if (_step < last) MakePart(shapes[_step - first]);
            else if (_step - last - batteries.Length is >= 0 and var i) _sticks[i] = MakeMesh(drives[i].Name, drives[i].Points, drives[i].Corners);
            else _batteries[Batteries[_step - last].Shape] = MakeMesh(Batteries[_step - last].Mesh, batteries[_step - last].Points, batteries[_step - last].Corners);
            _most = Math.Max(_most, watch.Elapsed.TotalMilliseconds);
            if (++_step < all) return;
            Plugin.Logger.LogInfo($"Model of the {unit.Name}: {string.Join(", ", _parts.Select(p => $"{p.Name} {p.Mesh.vertexCount}"))} points, textures {_color!.width} and {_gloss!.width}, at most {_most:F1} ms at a time");
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"The model of the {unit.Name} could not be loaded: {e}");
            Destroy(); // half of it is of no use
        }
        IsReady = true;
        _files = null;
    }

    private double _most;

    /// <summary>All that is left at once: the PDA is needed now.</summary>
    public void Finish()
    {
        Begin();
        try { _files?.Wait(); } catch (AggregateException) { /* Step tells what happened. */ }
        while (!IsReady) Step();
    }

    /// <summary>Another device has taken its place.</summary>
    public void Destroy()
    {
        foreach (Part part in _parts) UnityEngine.Object.Destroy(part.Mesh);
        _parts.Clear();
        foreach (Mesh battery in _batteries.Values) UnityEngine.Object.Destroy(battery);
        _batteries.Clear();
        foreach (Texture2D? texture in _batteryMaps) if (texture != null) UnityEngine.Object.Destroy(texture);
        Array.Clear(_batteryMaps, 0, 3);
        if (_batteryMaterial != null) UnityEngine.Object.Destroy(_batteryMaterial);
        _batteryMaterial = null;
        foreach (Mesh? drive in _sticks) if (drive != null) UnityEngine.Object.Destroy(drive);
        Array.Clear(_sticks, 0, _sticks.Length);
        foreach (Texture2D? texture in _stickMaps) if (texture != null) UnityEngine.Object.Destroy(texture);
        Array.Clear(_stickMaps, 0, _stickMaps.Length);
        foreach (Material? material in _stickMaterials) if (material != null) UnityEngine.Object.Destroy(material);
        Array.Clear(_stickMaterials, 0, _stickMaterials.Length);
        foreach (Material? material in _looseMaterials) if (material != null) UnityEngine.Object.Destroy(material);
        Array.Clear(_looseMaterials, 0, _looseMaterials.Length);
        foreach (Texture2D? texture in (Texture2D?[])[_color, _normal, _gloss]) if (texture != null) UnityEngine.Object.Destroy(texture);
        if (_material != null) UnityEngine.Object.Destroy(_material);
        _finish.Destroy();
        _red?.Destroy();
        _green?.Destroy();
        _flash?.Destroy();
        foreach (DriveLamp lamp in _driveLamps ?? []) lamp.Destroy();
        _driveLamps = null;
        (_color, _normal, _gloss, _material, _red, _green, _flash) = (null, null, null, null, null, null, null);
    }

    /// <summary>How worn its case is. It looks like that a moment later.</summary>
    /// <param name="id">Which PDA it is: no two look the same.</param>
    /// <param name="wear">0 to 1.</param>
    public void Damage(string id, float wear) => _finish.Damage(id, wear);

    private float _wet;
    private Color _colour = Color.white;

    /// <summary>The picture of the case.</summary>
    public Texture? Colour => _finish.Picture ?? _color;
    /// <summary>Its front and top, for what the weather leaves on them.</summary>
    public Relief Relief => _relief ??= Relief.Flat(unit);
    private Relief? _relief;

    /// <summary>Wet plastic is a little darker and shines more.</summary>
    public void Wet(float wet)
    {
        _wet = wet;
        if (_material == null) return;
        float dark = 1f - 0.16f * wet;
        _material.SetColor("_Color", new Color(_colour.r * dark, _colour.g * dark, _colour.b * dark, 1f));
        _material.SetFloat("_Glossness", _finish.IsMetal ? 1f : 1f + 0.8f * wet);
    }

    /// <summary>The colour of the case. Wear, labels and shine stay. A metal has its own pictures instead.</summary>
    private void Paint()
    {
        if (_material == null) return;
        _finish.Put(_material, _color!, _gloss!, _normal!);
        (float red, float green, float blue) = _finish.IsMetal ? (1f, 1f, 1f) : Themes.Paint(Plugin.Settings.CaseOf(unit.Kind).Value);
        _colour = new Color(red, green, blue);
        Wet(_wet);
    }

    /// <summary>Returns null when there is no model to show.</summary>
    public DeviceBody? AddTo(Transform device)
    {
        if (_parts.Count == 0 || _color == null || _normal == null || _gloss == null) return null;
        if (_material == null)
        {
            _material = Made(_color, _normal, _gloss);
            if (_material == null) return null;
            _material.name = PdaItem.MaterialOf(unit.Kind); // Camo And Stickers goes by it, see PaintedCase
            Paint();
            Plugin.Logger.LogInfo($"PDA shader: {_material.shader.name}");
        }
        if (_batteryMaterial == null && _batteries.Count > 0 && _batteryMaps[0] is { } colour && _batteryMaps[1] is { } bumps && _batteryMaps[2] is { } shine) _batteryMaterial = Made(colour, bumps, shine);
        for (int i = 0; i < Drives.Length; i++)
            if (_stickMaterials[i] == null && _sticks[i] != null && _stickMaps[3 * i] is { } stickColour && _stickMaps[3 * i + 1] is { } stickBumps && _stickMaps[3 * i + 2] is { } stickShine) _stickMaterials[i] = Made(stickColour, stickBumps, stickShine);
        if (unit.Usb != null) _driveLamps ??= !DriveUpdates.AreIn ? [LampOf("pda_usb_key_light.mesh", new Color(0.20f, 1f, 0.22f), new Color(0.02f, 0.09f, 0.03f))] : [LampOf("pda_usb_key_light.mesh", new Color(0.20f, 1f, 0.22f), new Color(0.02f, 0.09f, 0.03f)), LampOf("pda_usb_slider_light.mesh", new Color(0.16f, 0.55f, 1f), new Color(0.02f, 0.05f, 0.11f)),
            // The two games breathe, so they have steps in between.
            LampOf("pda_usb_snake_light.mesh", new Color(0.20f, 1f, 0.22f), new Color(0.02f, 0.10f, 0.024f), 20), LampOf("pda_usb_blocks_light.mesh", new Color(0.20f, 1f, 0.22f), new Color(0.02f, 0.10f, 0.024f), 20),
            LampOf("pda_usb_thermal_light.mesh", new Color(0.70f, 0.15f, 0.17f), new Color(0.07f, 0.016f, 0.016f))];
        _red ??= Lamp.Make(new Color(0.62f, 0.05f, 0.03f));
        _green ??= Lamp.Make(new Color(0.07f, 0.52f, 0.10f));
        _flash ??= Lamp.Make(Color.white);

        Transform? power = null, pad = null, ok = null, cover = null;
        var keys = new Transform?[4];
        var others = new Transform?[unit.Keys.Count];
        var all = new List<GameObject>();
        Renderer? red = null, green = null, flash = null;
        // The item shows its front the other way, see make_item_bundle.py.
        var place = new GameObject("FieldTerminal paint");
        all.Add(place);
        place.transform.SetParent(device, false);
        place.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        PaintedCase paint = place.AddComponent<PaintedCase>();
        foreach (Part part in _parts)
        {
            var body = new GameObject(part.Name);
            all.Add(body);
            body.transform.SetParent(device, false);
            body.transform.localPosition = part.Pivot;
            body.AddComponent<MeshFilter>().sharedMesh = part.Mesh;
            MeshRenderer renderer = body.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _material;
            if (part.Name is not ("LedRed" or "LedGreen" or "Flash")) paint.Add(renderer, part.Pivot);
            for (int i = 0; i < others.Length; i++) if (unit.Keys[i].Part == part.Name) others[i] = body.transform;
            switch (part.Name)
            {
                case "Power": power = body.transform; break;
                case "Pad": pad = body.transform; break;
                case "Ok": ok = body.transform; break;
                case "Cover": cover = body.transform; break;
                case "KeyUp": keys[0] = body.transform; break;
                case "KeyDown": keys[1] = body.transform; break;
                case "KeyLeft": keys[2] = body.transform; break;
                case "KeyRight": keys[3] = body.transform; break;
                case "LedRed": red = renderer; break;
                case "LedGreen": green = renderer; break;
                case "Flash": flash = renderer; break;
            }
        }
        return power == null || pad == null || ok == null || red == null || green == null
            ? throw new InvalidDataException("the PDA model has no buttons")
            : new DeviceBody(unit, all, power, pad, ok, keys, others, red, _red, green, _green, flash, _flash, _material, cover == null || _batteryMaterial == null ? null : new BatteryBay(cover, _batteries, _batteryMaterial, all),
                Array.Exists(_stickMaterials, m => m == null) ? null : new UsbStick(device, _sticks, _stickMaterials, unit, all, _driveLamps!)) { Paint = paint };
    }

    private static DriveLamp LampOf(string mesh, Color lit, Color dark, int steps = 2)
    {
        Shape light = ReadShape(mesh);
        return new DriveLamp(MakeMesh(light.Name, light.Points, light.Corners), [.. Enumerable.Range(0, steps).Select(i => Lamp.Make(Color.Lerp(dark, lit, i / (steps - 1f))))]);
    }

    /// <summary>A drive for something that lies in the world. It has a material of its own, with the mark that the game gives to things.</summary>
    public GameObject? LooseStick(UsbDrive drive)
    {
        if ((int)drive >= _sticks.Length) return null; // a friend's, from a dev build
        if (_sticks[(int)drive] is not { } shape || shape == null || _stickMaterials[(int)drive] is not { } material || material == null) return null;
        if (_looseMaterials[(int)drive] == null) _looseMaterials[(int)drive] = new Material(material) { hideFlags = HideFlags.DontUnloadUnusedAsset };
        _looseMaterials[(int)drive]!.SetFloat("_StencilType", 1f);
        var part = new GameObject("FieldTerminal USB drive");
        part.AddComponent<MeshFilter>().sharedMesh = shape;
        part.AddComponent<MeshRenderer>().sharedMaterial = _looseMaterials[(int)drive];
        return part;
    }

    private readonly Material?[] _looseMaterials = new Material?[Drives.Length];

    /// <summary>With the game's own shader, or a plain one when the game does not have it any more.</summary>
    internal static Material? Made(Texture2D colour, Texture2D bumps, Texture2D shine)
    {
        Shader? shader = Shader.Find("p0/Reflective/Bumped Specular SMap");
        bool game = shader != null;
        if (shader == null) shader = Shader.Find("Standard");
        if (shader == null) return null;
        var material = new Material(shader) { hideFlags = HideFlags.DontUnloadUnusedAsset, mainTexture = colour };
        material.SetTexture("_BumpMap", bumps);
        if (game)
        {
            // Strength of the shine is the colour's alpha, its sharpness the gloss picture.
            material.SetTexture("_SpecMap", shine);
            material.SetColor("_Color", Color.white);
            material.SetFloat("_Glossness", 1f);
            material.SetFloat("_Specularness", 1f);
            material.SetColor("_ReflectColor", Color.black);
            material.SetVector("_SpecVals", new Vector4(1f, 1f, 0f, 0f));
            // The mark the game gives to hands. In winter it covers everything with snow that has no mark.
            material.SetFloat("_StencilType", 2f);
        }
        else material.EnableKeyword("_NORMALMAP");
        return material;
    }

    /// <summary>
    /// Number of parts, then for each: name, pivot, and points (position, normal, texture place: 8 floats each) with
    /// 16-bit triangle corners.
    /// </summary>
    private static Shape[] ReadShapes(string name)
    {
        using var reader = new BinaryReader(new MemoryStream(Bytes(name)));
        var shapes = new Shape[reader.ReadInt32()];
        for (int p = 0; p < shapes.Length; p++)
        {
            string part = Encoding.UTF8.GetString(reader.ReadBytes(reader.ReadInt32()));
            float[] pivot = [reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()];
            var points = new float[reader.ReadInt32() * 8];
            var corners = new int[reader.ReadInt32()];
            for (int i = 0; i < points.Length; i++) points[i] = reader.ReadSingle();
            for (int i = 0; i < corners.Length; i++) corners[i] = reader.ReadUInt16();
            shapes[p] = new Shape(part, pivot, points, corners);
        }
        return shapes;
    }

    /// <summary>A battery: only its points and corners, around its own middle.</summary>
    private static Shape ReadShape(string name)
    {
        using var reader = new BinaryReader(new MemoryStream(Bytes(name)));
        var points = new float[reader.ReadInt32() * 8];
        var corners = new int[reader.ReadInt32()];
        for (int i = 0; i < points.Length; i++) points[i] = reader.ReadSingle();
        for (int i = 0; i < corners.Length; i++) corners[i] = reader.ReadUInt16();
        return new Shape(name, [0f, 0f, 0f], points, corners);
    }

    private void MakePart(Shape shape) => _parts.Add(new Part(shape.Name, new Vector3(shape.Pivot[0], shape.Pivot[1], shape.Pivot[2]), MakeMesh(shape.Name, shape.Points, shape.Corners)));

    /// <param name="from">Eight numbers for each point: position, normal, place in the picture.</param>
    internal static Mesh MakeMesh(string name, float[] from, int[] corners)
    {
        int points = from.Length / 8;
        var positions = new Vector3[points];
        var normals = new Vector3[points];
        var places = new Vector2[points];
        for (int i = 0, k = 0; i < points; i++, k += 8)
            (positions[i], normals[i], places[i]) = (new Vector3(from[k], from[k + 1], from[k + 2]), new Vector3(from[k + 3], from[k + 4], from[k + 5]), new Vector2(from[k + 6], from[k + 7]));

        var mesh = new Mesh { name = "FieldTerminal " + name, hideFlags = HideFlags.DontUnloadUnusedAsset };
        mesh.vertices = new Il2CppStructArray<Vector3>(positions);
        mesh.normals = new Il2CppStructArray<Vector3>(normals);
        mesh.uv = new Il2CppStructArray<Vector2>(places);
        mesh.triangles = new Il2CppStructArray<int>(corners);
        mesh.RecalculateBounds();
        mesh.RecalculateTangents();
        return mesh;
    }

    /// <summary>Written by tools/model/pack_textures.py: width, height, with or without alpha, then all sizes of it in the graphics card's own format.</summary>
    internal static Picture ReadPicture(string name)
    {
        using var reader = new BinaryReader(new MemoryStream(Bytes(name)));
        int width = reader.ReadInt32(), height = reader.ReadInt32();
        TextureFormat kind = reader.ReadInt32() switch { 1 => TextureFormat.DXT5, 5 => TextureFormat.BC5, _ => TextureFormat.DXT1 };
        var data = new byte[reader.ReadInt32()];
        using var unpacked = new DeflateStream(reader.BaseStream, CompressionMode.Decompress);
        unpacked.ReadExactly(data);
        return new Picture(name, width, height, kind, data);
    }

    internal static Texture2D Make(Picture picture, bool linear)
    {
        var texture = new Texture2D(picture.Width, picture.Height, picture.Kind, true, linear)
        {
            name = picture.Name, hideFlags = HideFlags.DontUnloadUnusedAsset, anisoLevel = 8, filterMode = FilterMode.Trilinear,
        };
        Compat.FullSize.Keep(texture);
        texture.LoadRawTextureData(new Il2CppStructArray<byte>(picture.Data));
        texture.Apply(false, true);
        return texture;
    }

    internal static byte[] Bytes(string name)
    {
        using Stream stream = Open(name);
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    /// <summary>Reads one of the pictures stored inside the plugin.</summary>
    internal static Texture2D ReadTexture(string name, bool linear, bool mips = true)
    {
        byte[] bytes = Bytes(name);
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, mips, linear)
        {
            name = name, hideFlags = HideFlags.DontUnloadUnusedAsset, anisoLevel = 8, filterMode = mips ? FilterMode.Trilinear : FilterMode.Bilinear,
        };
        if (!ImageConversion.LoadImage(texture, new Il2CppStructArray<byte>(bytes), false)) throw new InvalidDataException($"{name} is not a picture");
        Compat.FullSize.Keep(texture); // it was made anew for the picture
        texture.Compress(true);
        texture.Apply(false, true);
        return texture;
    }

    internal static bool Has(string name) => typeof(DeviceModel).Assembly.GetManifestResourceInfo(name) != null;

    private static Stream Open(string name) => typeof(DeviceModel).Assembly.GetManifestResourceStream(name)
        ?? throw new FileNotFoundException($"{name} is not in the plugin");
}

/// <summary>What a status light looks like while it is lit.</summary>
internal sealed record Lamp(Material Lit)
{
    public static Lamp? Make(Color color)
    {
        // The same shader as the plain glass: it needs no light from outside.
        Shader? shader = Shader.Find("Unlit/Texture") ?? Shader.Find("UI/Default");
        if (shader == null) return null;
        var texture = new Texture2D(4, 4, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontUnloadUnusedAsset };
        for (int i = 0; i < 16; i++) texture.SetPixel(i % 4, i / 4, color);
        texture.Apply();
        return new Lamp(new Material(shader) { hideFlags = HideFlags.DontUnloadUnusedAsset, mainTexture = texture });
    }

    public void Destroy()
    {
        if (Lit == null) return;
        UnityEngine.Object.Destroy(Lit.mainTexture);
        UnityEngine.Object.Destroy(Lit);
    }
}

/// <summary>The light on a USB drive, from dark to lit.</summary>
internal sealed record DriveLamp(Mesh Shape, Lamp?[] Steps)
{
    public void Destroy()
    {
        UnityEngine.Object.Destroy(Shape);
        foreach (Lamp? step in Steps) step?.Destroy();
    }
}

/// <summary>The parts of a PDA in the hand that move or light up.</summary>
internal sealed class DeviceBody(DeviceUnit unit, IReadOnlyList<GameObject> all, Transform power, Transform pad, Transform ok, Transform?[] keys, Transform?[] others, Renderer red, Lamp? redLamp, Renderer green, Lamp? greenLamp, Renderer? flash, Lamp? flashLamp, Material dark, BatteryBay? bay, UsbStick? stick)
{
    private readonly Vector3 _power = power.localPosition, _pad = pad.localPosition, _ok = ok.localPosition;
    private readonly Vector3[] _keys = keys.Select(k => k != null ? k.localPosition : Vector3.zero).ToArray();
    private readonly Vector3[] _others = others.Select(k => k != null ? k.localPosition : Vector3.zero).ToArray();
    private bool _redLit, _greenLit, _flashLit;

    /// <summary>The place for the battery on the back. Null: this device has none.</summary>
    public BatteryBay? Bay => bay;
    /// <summary>What can be in its USB port. Null: this device has none.</summary>
    public UsbStick? Stick => stick;
    /// <summary>The stickers and camos of another mod.</summary>
    public PaintedCase? Paint { get; init; }

    /// <summary>Buttons go down exactly as far as the thumbs are on them.</summary>
    /// <param name="leftKeys">The left thumb, on the keys beside the pad.</param>
    public void Move(ButtonPress left, PadThumb leftKeys, PadThumb right)
    {
        power.localPosition = _power + new Vector3(0f, 0f, unit.PowerTravel * left.Depth);
        for (int i = 0; i < others.Length; i++)
        {
            if (others[i] is not { } key) continue;
            DeviceKey of = unit.Keys[i];
            PadThumb thumb = of.Left ? leftKeys : right;
            float pressed = thumb.Depth * thumb.At(i), tilt = pressed * of.Tilt;
            key.localPosition = _others[i] + new Vector3(0f, 0f, pressed * of.Travel);
            if (of.Tilt > 0f) key.localRotation = Quaternion.Euler(thumb.Y * tilt, -thumb.X * tilt, 0f);
        }
        float down = right.Depth * right.AtPad, aside = Mathf.Min(1f, Mathf.Sqrt(right.X * right.X + right.Y * right.Y));
        ok.localPosition = _ok + new Vector3(0f, 0f, down * Mathf.Lerp(unit.OkTravel, unit.PadSink, aside));
        if (unit.Pad == PadKind.Keys)
        {
            // Only the key under the thumb goes in, and OK stays up beside it.
            ok.localPosition = _ok + new Vector3(0f, 0f, down * unit.OkTravel * (1f - aside));
            for (int i = 0; i < 4; i++)
            {
                if (keys[i] is not { } key) continue;
                float sinks = down * Mathf.Clamp01(i switch { 0 => right.Y, 1 => -right.Y, 2 => -right.X, _ => right.X }), leans = sinks * unit.KeyTilt;
                key.localPosition = _keys[i] + new Vector3(0f, 0f, sinks * unit.PadSink);
                if (unit.KeyTilt > 0f) key.localRotation = Quaternion.Euler(i switch { 0 => leans, 1 => -leans, _ => 0f }, i switch { 2 => leans, 3 => -leans, _ => 0f }, 0f);
            }
            return;
        }
        // The side under the thumb goes away from the player, a little already when the thumb only leans on it.
        float lean = Mathf.Max(down, right.Push * right.AtPad * 0.35f) * unit.PadTilt;
        pad.localRotation = ok.localRotation = Quaternion.Euler(right.Y * lean, -right.X * lean, 0f);
        // A stick goes down as a whole when it is pressed.
        pad.localPosition = unit.Pad == PadKind.Stick ? _pad + (ok.localPosition - _ok) : _pad + new Vector3(0f, 0f, unit.PadSink * down * aside);
    }

    /// <summary>Another case takes its place.</summary>
    public void Destroy() { if (Paint is { } paint && paint != null) paint.TakeOff(); foreach (GameObject part in all) if (part != null) UnityEngine.Object.Destroy(part); }

    /// <summary>Red: something new in the diary. Green: it is on.</summary>
    public void Light(ScreenState state, float since, bool unread)
    {
        bool on = state is ScreenState.On or ScreenState.Starting;
        Set(red, redLamp, ref _redLit, on && unread && since % 1.6f < 0.18f);
        Set(green, greenLamp, ref _greenLit, on);
    }

    /// <summary>The light on the back, for the tablets that have one.</summary>
    public void Flash(bool on) { if (flash != null) Set(flash, flashLamp, ref _flashLit, on); }

    private void Set(Renderer light, Lamp? lamp, ref bool lit, bool on)
    {
        if (lit == on || lamp == null) return;
        lit = on;
        light.sharedMaterial = on ? lamp.Lit : dark;
    }
}

/// <summary>The USB stick, in the hand or in the port on the upper edge.</summary>
/// <param name="meshes">In the order of UsbDrive, as the materials.</param>
/// <param name="all">What goes when another case takes its place.</param>
/// <param name="lamps">The light on each of them, over the one in its picture. In the order of UsbDrive.</param>
internal sealed class UsbStick(Transform device, Mesh?[] meshes, Material?[] materials, DeviceUnit unit, List<GameObject> all, DriveLamp[] lamps)
{
    private MeshRenderer? _light;
    private MeshFilter? _lightShape;
    private (UsbDrive, int)? _lit;

    private GameObject? _part;
    private MeshFilter? _mesh;
    private MeshRenderer? _renderer;
    private UsbDrive? _drawn;

    /// <summary>It is in the port, or not there at all.</summary>
    public void Rest(bool isIn, UsbDrive drive)
    {
        if (!isIn) { if (_part != null) _part.SetActive(false); return; }
        if (Part(drive) is not { } part) return;
        part.localPosition = ArmPoser.StickAt(unit);
        part.localRotation = Quaternion.identity;
    }

    /// <param name="hand">The hand that holds it. Null: it is not there.</param>
    public void Show(in StickState now, ArmPoser.Carry? hand)
    {
        if (!now.Held || !now.Seen || hand is not { } carry) { Rest(now.Seen && !now.Held, now.Drive); return; }
        if (Part(now.Drive) is not { } part) return;
        Quaternion turn = Quaternion.Euler(now.Pitch, now.Yaw, now.Roll);
        part.localPosition = (Vector3)ArmPoser.StickAt(unit) + new Vector3(now.X, now.Y, now.Z);
        part.localRotation = turn;
        if (carry.Away <= 0f) return;
        // Away from the port it stays as it lies in the hand.
        Quaternion toHand = Quaternion.Inverse(carry.Hand);
        Vector3 there = carry.Palm.TransformPoint(toHand * new Vector3(now.X - carry.Wrist.x, now.Y - carry.Wrist.y, now.Z - carry.Wrist.z));
        part.position = Vector3.Lerp(part.position, there, carry.Away);
        part.rotation = Quaternion.Slerp(part.rotation, carry.Palm.rotation * (toHand * turn), carry.Away);
    }

    /// <param name="level">0 to 1. Null: it is not in a PDA with power, and looks as it is made.</param>
    public void Light(float? level)
    {
        bool shows = level != null && _drawn != null && _part != null && _part.activeSelf;
        if (_light == null)
        {
            if (!shows) return;
            var glow = new GameObject("UsbStickLight");
            glow.transform.SetParent(_part!.transform, false);
            _lightShape = glow.AddComponent<MeshFilter>();
            _light = glow.AddComponent<MeshRenderer>();
            _lit = null;
        }
        if (_light.enabled != shows) _light.enabled = shows;
        if (!shows) return;
        DriveLamp lamp = lamps[(int)_drawn!.Value];
        int step = Mathf.RoundToInt(Mathf.Clamp01(level!.Value) * (lamp.Steps.Length - 1));
        if (_lit == (_drawn.Value, step)) return;
        if (lamp.Steps[step] is not { } glows) { _light.enabled = false; return; }
        _lightShape!.sharedMesh = lamp.Shape;
        _light.sharedMaterial = glows.Lit;
        _lit = (_drawn.Value, step);
    }

    private Transform? Part(UsbDrive drive)
    {
        if (device == null || (int)drive >= meshes.Length) return null; // gone with the raid, or a friend's from a dev build
        if (_part == null)
        {
            _drawn = null;
            _part = new GameObject("UsbStick");
            all.Add(_part);
            _part.transform.SetParent(device, false);
            _mesh = _part.AddComponent<MeshFilter>();
            _renderer = _part.AddComponent<MeshRenderer>();
        }
        if (_drawn != drive)
        {
            _mesh!.sharedMesh = meshes[(int)drive];
            _renderer!.sharedMaterial = materials[(int)drive];
            _drawn = drive;
        }
        _part.SetActive(true);
        return _part.transform;
    }
}

/// <summary>The cover on the back and the batteries. Under the closed cover there is nothing to be seen, so nothing is there. A worn PDA has lost its cover.</summary>
/// <param name="all">What goes when another case takes its place.</param>
internal sealed class BatteryBay(Transform cover, IReadOnlyDictionary<BatteryShape, Mesh> meshes, Material material, List<GameObject> all)
{
    private const float CoverLift = 0.0013f;
    private readonly GameObject?[] _parts = new GameObject?[4];
    private readonly BatteryShape?[] _shapes = new BatteryShape?[4];

    /// <param name="hand">The hand that holds them. Null: it is not there, and they are drawn where they belong.</param>
    public void Show(in ChangeState now, BatteryShape? old, BatteryShape? fresh, ArmPoser.Carry? hand)
    {
        if (cover == null) return; // gone with the raid
        _rests = null;
        cover.localPosition = new Vector3(0f, BatteryChange.CoverSlide * now.Cover, CoverLift * Mathf.Clamp01(now.Cover * 6f));
        Show(0, old, now.Old1, hand);
        Show(1, old, now.Old2, hand);
        Show(2, fresh, now.New1, hand);
        Show(3, fresh, now.New2, hand);
    }

    private (bool Lost, BatteryShape? Inside)? _rests;

    /// <summary>No hand is at it.</summary>
    /// <param name="lost">The cover is not there, so what is inside can be seen.</param>
    public void Rest(bool lost, BatteryShape? inside)
    {
        if (cover == null || _rests == (lost, inside)) return;
        bool pair = inside != null && inside != BatteryShape.Pack;
        ChangeState now = default;
        if (lost && inside != null) now = now with { New1 = new(true, pair ? -BatteryChange.CellApart : 0f, 0f, 0f, 0f, 0f, 0f), New2 = new(pair, BatteryChange.CellApart, 0f, 0f, 0f, 0f, 0f) };
        Show(now, null, lost ? inside : null, null);
        cover.gameObject.SetActive(!lost);
        _rests = (lost, inside);
    }

    private void Show(int i, BatteryShape? shape, BatteryPart place, in ArmPoser.Carry? hand)
    {
        GameObject? part = _parts[i];
        if (shape is not { } kind || !place.Seen)
        {
            if (part != null) part.SetActive(false);
            return;
        }
        if (part == null)
        {
            _parts[i] = part = new GameObject("Battery");
            all.Add(part);
            part.transform.SetParent(cover.parent, false);
            part.AddComponent<MeshFilter>().sharedMesh = meshes[kind];
            part.AddComponent<MeshRenderer>().sharedMaterial = material;
        }
        else if (_shapes[i] != kind) part.GetComponent<MeshFilter>().sharedMesh = meshes[kind];
        _shapes[i] = kind;
        // The places are written for a PDA with its back up: there y and z point the other way.
        Quaternion backUp = Quaternion.Euler(180f, 0f, 0f), turn = Quaternion.Euler(place.Pitch, place.Yaw, place.Roll);
        Vector3 at = new(place.X, place.Y, place.Z);
        part.transform.localPosition = (Vector3)ArmPoser.Slot + backUp * at;
        part.transform.localRotation = backUp * turn * Quaternion.Inverse(backUp);
        if (place.Held && hand is { Away: > 0f } carry)
        {
            // Away from the PDA it stays as it lies in the hand.
            Quaternion toHand = Quaternion.Inverse(carry.Hand);
            Vector3 there = carry.Palm.TransformPoint(toHand * new Vector3(place.X - carry.Wrist.x, place.Y - carry.Wrist.y, place.Z - carry.Wrist.z)), here = part.transform.position;
            Quaternion lies = carry.Palm.rotation * (toHand * turn * Quaternion.Inverse(backUp)), rests = part.transform.rotation;
            part.transform.position = Vector3.Lerp(here, there, carry.Away);
            part.transform.rotation = Quaternion.Slerp(rests, lies, carry.Away);
        }
        part.SetActive(true);
    }
}
