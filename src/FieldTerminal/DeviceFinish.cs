using System.IO.Compression;
using FieldTerminal.Core;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace FieldTerminal;

/// <summary>
/// What a case is made of and how worn it is: the pictures of a metal or a damaged one, and what it mirrors. All of it is worked out on another thread and handed
/// to the game piece by piece, so nothing stutters when another one is picked.
/// </summary>
internal sealed class DeviceFinish(DeviceUnit unit)
{
    /// <summary>What it should look like. Which PDA it is only matters once it is damaged.</summary>
    private readonly record struct Look(PdaCase Paint, int Seed, int Step);
    private sealed record Made(Look Of, Finish? Finish, System.Numerics.Vector3 Tint, DeviceModel.Picture Picture, DeviceModel.Picture Gloss, DeviceModel.Picture? Relief, Color32[][]? Room);

    // The same for all devices.
    private static readonly Dictionary<Mirrored.Room, RenderTexture> Rooms = [];

    private Task<Made>? _making;
    private Texture2D? _newPicture, _newGloss, _newRelief; // handed over already, not shown yet
    private Look? _wanted, _shown;
    private int _seed, _step;
    private Finish? _finish;
    private System.Numerics.Vector3 _tint;
    private Texture2D? _picture, _gloss, _relief;
    private Material? _case;
    private float _strength = -1f, _light = 0.3f;
    private bool _failed;

    public bool IsMetal => _finish != null;
    /// <summary>What the game multiplies the picture by.</summary>
    public Color Tint(PdaCase paint)
    {
        if (_finish != null) return Color.white;
        if (_picture != null) return new Color(_tint.X, _tint.Y, _tint.Z);
        (float red, float green, float blue) = Themes.Paint(paint);
        return new Color(red, green, blue);
    }

    /// <summary>Of a metal or a damaged case. Null: it has the picture of the model.</summary>
    public Texture2D? Picture => _picture;

    /// <param name="id">Which PDA it is.</param>
    /// <param name="wear">0 to 1.</param>
    public void Damage(string id, float wear)
    {
        int step = DamageFile == null ? 0 : CaseDamage.Step(wear);
        if (step == _step && (step == 0 || id == _id)) return;
        (_id, _step) = (id, step);
        _seed = step == 0 ? 0 : CaseDamage.Seed(id);
    }

    private CaseDamage? _damage; // keeps how the last PDA broke
    private string _id = "";

    private static CaseSticker? _sticker;
    private CaseSticker.Spot? Spot { get; } = CaseSticker.On(unit.Kind);

    /// <summary>The devices that are not shipped have none.</summary>
    private string? DamageFile { get; } = unit.Kind switch { PdaUnit.FieldPda => "case_pda.bin", PdaUnit.RuggedTablet => "case_rugged.bin", _ => null };

    /// <summary>Every frame. True: the case looks different now.</summary>
    /// <param name="material">Of the case, or null before there is one.</param>
    public bool Step(Material? material, PdaCase paint)
    {
        _case = material;
        bool changed = false;
        try
        {
            changed = StepCase(paint);
            Shine();
        }
        catch (Exception e)
        {
            // The painted case is always there.
            if (!_failed) Plugin.Logger.LogError($"The case of the {unit.Name} could not be made: {e}");
            _failed = true;
        }
        return changed;
    }

    private bool StepCase(PdaCase paint)
    {
        var look = new Look(paint, _seed, _step);
        if (_wanted != look)
        {
            _wanted = look;
            _failed = false;
            // One that is still being made for the case before is left alone, nobody waits for it.
            DropNew();
            _making = null;
            if (Finish.Of(paint) == null && look.Step == 0 && Spot == null) { Bare(); _shown = look; return true; }
            _making = Task.Run(() => Make(look));
        }
        if (_making is not { IsCompleted: true } done || _shown == look) return false;
        Made made;
        try { made = done.Result; }
        catch { _making = null; throw; } // it stays as it is, and is not tried again
        // One of them in a frame: together they take half of one.
        if (_newPicture == null) { _newPicture = DeviceModel.Make(made.Picture, false); return false; }
        if (_newGloss == null) { _newGloss = DeviceModel.Make(made.Gloss, true); return false; }
        if (_newRelief == null && made.Relief != null) { _newRelief = DeviceModel.Make(made.Relief, true); return false; }
        if (made.Finish != null) Keep(RoomOf(made.Finish), made.Room);
        (Texture2D? picture, Texture2D? gloss, Texture2D? relief) = (_picture, _gloss, _relief);
        (_picture, _gloss, _relief, _finish, _tint, _strength) = (_newPicture, _newGloss, _newRelief, made.Finish, made.Tint, -1f);
        (_making, _shown, _newPicture, _newGloss, _newRelief) = (null, look, null, null, null);
        // The material gets the new ones right after this, in the same frame.
        Drop(picture, gloss, relief);
        ActionLog.Did($"the case is {Themes.Words(paint.ToString()).ToLowerInvariant()} now{(look.Step > 0 ? $", worn to {look.Step} of {CaseDamage.Steps}" : "")}");
        return true;
    }

    private static void Drop(params Texture2D?[] textures) { foreach (Texture2D? texture in textures) if (texture != null) UnityEngine.Object.Destroy(texture); }

    private void DropNew()
    {
        Drop(_newPicture, _newGloss, _newRelief);
        (_newPicture, _newGloss, _newRelief) = (null, null, null);
    }

    private void Bare()
    {
        DropNew();
        Drop(_picture, _gloss, _relief);
        (_picture, _gloss, _relief, _finish) = (null, null, null, null);
    }

    private static Mirrored.Room RoomOf(Finish finish) => finish.Rainbow ? Mirrored.Room.Rainbow : Mirrored.Room.Plain;

    private Made Make(Look look)
    {
        Finish? finish = Finish.Of(look.Paint);
        DeviceModel.Picture picture = DeviceModel.ReadPicture(unit.Pictures + "_DiffuseSpec.tex"), gloss = DeviceModel.ReadPicture(unit.Pictures + "_Gloss.tex");
        DeviceModel.Picture? relief;
        if (finish == null) relief = DeviceModel.ReadPicture(unit.Pictures + "_NormalPacked.tex") with { Name = "FieldTerminal worn relief" };
        else
        {
            var mask = new byte[picture.Width * picture.Height];
            using (var unpacked = new DeflateStream(new MemoryStream(DeviceModel.Bytes(unit.Pictures + ".mask")), CompressionMode.Decompress)) unpacked.ReadExactly(mask);
            // Of the devices that are not shipped only the paint's own relief is there.
            bool own = DeviceModel.Has(unit.Pictures + "_MetalSheen.tex");
            (byte[] metal, byte[] sharp) = FinishPaint.Make(picture.Data, gloss.Data, mask, own ? DeviceModel.ReadPicture(unit.Pictures + "_MetalSheen.tex").Data : null, picture.Width, gloss.Width, finish);
            (picture, gloss) = (picture with { Data = metal }, gloss with { Kind = TextureFormat.BC4, Data = sharp });
            relief = own ? DeviceModel.ReadPicture(unit.Pictures + "_MetalRelief.tex") : null;
        }
        (float red, float green, float blue) = finish != null ? (1f, 1f, 1f) : Themes.Paint(look.Paint);
        var tint = new System.Numerics.Vector3(red, green, blue);
        if ((look.Step > 0 || Spot != null) && relief != null && DamageFile is { } file)
        {
            _damage ??= new CaseDamage(new MemoryStream(DeviceModel.Bytes(file)));
            if (Spot != null && finish == null) tint = CaseSticker.Darken(picture.Data, tint);
            var worn = new CaseDamage.Look(tint, finish != null, look.Seed, look.Step);
            if (Spot is { } spot) _damage.Stick(_sticker ??= new CaseSticker(new MemoryStream(DeviceModel.Bytes("sticker.bin"))), spot, picture.Data, relief.Data, finish != null, gloss.Data, worn);
            _damage.Put(picture.Data, relief.Data, finish != null, gloss.Data, worn);
        }
        return new Made(look, finish, tint, picture with { Name = "FieldTerminal case" }, gloss with { Name = "FieldTerminal case gloss" }, relief, finish == null ? null : Faces(RoomOf(finish)));
    }

    /// <summary>Gives the material of the case what belongs to it now.</summary>
    public void Put(Material material, Texture2D painted, Texture2D paintedGloss, Texture2D paintedRelief)
    {
        bool metal = _finish != null;
        material.mainTexture = _picture != null ? _picture : painted;
        if (!material.HasProperty("_SpecMap")) return;
        material.SetTexture("_SpecMap", _gloss != null ? _gloss : paintedGloss);
        // A metal shines in its own colour and with all its strength. FinishPaint makes up for it where there is no metal.
        material.SetColor("_SpecColor", metal ? new Color(_finish!.Tint.X, _finish.Tint.Y, _finish.Tint.Z, 1f) : new Color(0.5f, 0.5f, 0.5f, 1f));
        material.SetVector("_SpecVals", metal ? new Vector4(2f, 0.3f, 0f, 0f) : new Vector4(1f, 1f, 0f, 0f));
        // Paint has a skin of tiny bumps, and in a mirror each of them is a blotch. A metal has a relief without them.
        material.SetTexture("_BumpMap", _relief != null ? _relief : paintedRelief);
        material.SetFloat("_NormalIntensity", metal && _relief == null ? 0.1f : 1f);
        if (metal && Rooms.TryGetValue(RoomOf(_finish!), out RenderTexture? room)) material.SetTexture("_Cube", room);
        else
        {
            material.SetTexture("_Cube", Dark);
            material.SetColor("_ReflectColor", Color.black);
        }
        _strength = -1f;
    }

    /// <summary>What is mirrored is as bright as it is around the player.</summary>
    private void Shine()
    {
        if (_finish == null) return;
        _light = Mathf.Lerp(_light, Mirrored.Strength(RoomLight.Stops), 1f - Mathf.Exp(-3f * Time.deltaTime));
        if (Mathf.Abs(_light - _strength) < 0.01f * _light) return;
        _strength = _light;
        if (_case == null || !_case.HasProperty("_SpecMap")) return;
        // The strength of the shine is in the picture and its colour is this one.
        float all = Mirrored.Most * _light;
        _case.SetColor("_ReflectColor", new Color(_finish.Tint.X * all, _finish.Tint.Y * all, _finish.Tint.Z * all, 1f));
    }

    // ------------------------------------------------------------ what is mirrored

    private static Color32[][]? Faces(Mirrored.Room room)
    {
        lock (Rooms) if (Rooms.ContainsKey(room)) return null;
        return Enumerable.Range(0, 6).Select(face => Mirrored.Face(room, face).Select(c => (Color32)new Color(c.X, c.Y, c.Z, 1f)).ToArray()).ToArray();
    }

    // The 5.0 game cannot fill an ordinary cube picture, so every side comes from a flat one.
    private static void Keep(Mirrored.Room room, Color32[][]? faces)
    {
        if (faces == null) return;
        lock (Rooms)
        {
            if (Rooms.ContainsKey(room)) return;
            Rooms[room] = Cube(faces, Mirrored.Size);
        }
    }

    private static RenderTexture? _dark;
    /// <summary>For what mirrors nothing. Without a picture of its own a snow flake on a metal case had the colours of what the case mirrors.</summary>
    public static RenderTexture Dark
    {
        get
        {
            if (_dark == null) _dark = Cube(Enumerable.Repeat(Enumerable.Repeat(new Color32(0, 0, 0, 255), 16).ToArray(), 6).ToArray(), 4);
            return _dark;
        }
    }

    private static RenderTexture Cube(Color32[][] faces, int size)
    {
        var cube = new RenderTexture(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear) { name = "FieldTerminal room", dimension = UnityEngine.Rendering.TextureDimension.Cube, useMipMap = false, hideFlags = HideFlags.DontUnloadUnusedAsset, filterMode = FilterMode.Bilinear };
        cube.Create();
        var side = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
        for (int face = 0; face < 6; face++)
        {
            side.SetPixels32(new Il2CppStructArray<Color32>(faces[face]));
            side.Apply(false, false);
            Graphics.CopyTexture(side, 0, 0, cube, face, 0);
        }
        UnityEngine.Object.Destroy(side);
        return cube;
    }

    /// <summary>Another device has taken its place.</summary>
    public void Destroy()
    {
        Bare();
        (_making, _wanted, _shown, _case) = (null, null, null, null);
    }
}
