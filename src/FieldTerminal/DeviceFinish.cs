using System.IO.Compression;
using FieldTerminal.Core;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace FieldTerminal;

/// <summary>
/// What a case is made of: the pictures of a metal one and what it mirrors. All of it is worked out on another thread and handed
/// to the game piece by piece, so nothing stutters when another one is picked.
/// </summary>
internal sealed class DeviceFinish(DeviceUnit unit)
{
    private sealed record Metal(PdaCase Of, Finish Finish, DeviceModel.Picture Picture, DeviceModel.Picture Gloss, DeviceModel.Picture? Relief, Color32[][]? Room);

    // The same for all devices.
    private static readonly Dictionary<Mirrored.Room, RenderTexture> Rooms = [];

    private Task<Metal>? _making;
    private Texture2D? _newPicture, _newGloss; // handed over already, not shown yet
    private PdaCase? _wanted, _shown;
    private Finish? _finish;
    private Texture2D? _picture, _gloss, _relief;
    private Material? _case;
    private float _strength = -1f, _light = 0.3f;
    private bool _failed;

    public bool IsMetal => _finish != null;
    /// <summary>Of a metal case. Null: it is painted.</summary>
    public Texture2D? Picture => _picture;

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
        if (_wanted != paint)
        {
            _wanted = paint;
            _failed = false;
            // One that is still being made for the case before is left alone, nobody waits for it.
            DropNew();
            Finish? finish = Finish.Of(paint);
            _making = finish == null ? null : Task.Run(() => Make(paint, finish));
            if (finish == null) { Bare(); _shown = paint; return true; }
        }
        if (_making is not { IsCompleted: true } done || _shown == paint) return false;
        Metal made = done.Result;
        // One of them in a frame: together they take half of one.
        if (_newPicture == null) { _newPicture = DeviceModel.Make(made.Picture, false); return false; }
        if (_newGloss == null) { _newGloss = DeviceModel.Make(made.Gloss, true); return false; }
        // The same for every metal.
        if (_relief == null && made.Relief != null) { _relief = DeviceModel.Make(made.Relief, true); return false; }
        Keep(RoomOf(made.Finish), made.Room);
        (Texture2D picture, Texture2D gloss) = (_newPicture, _newGloss);
        (_making, _shown, _newPicture, _newGloss) = (null, paint, null, null);
        (Texture2D? before, Texture2D? glossBefore) = (_picture, _gloss);
        (_picture, _gloss, _finish, _strength) = (picture, gloss, made.Finish, -1f);
        // The material gets the new ones right after this, in the same frame.
        if (before != null) UnityEngine.Object.Destroy(before);
        if (glossBefore != null) UnityEngine.Object.Destroy(glossBefore);
        ActionLog.Did($"the case is {Themes.Words(paint.ToString()).ToLowerInvariant()} now");
        return true;
    }

    private void DropNew()
    {
        if (_newPicture != null) UnityEngine.Object.Destroy(_newPicture);
        if (_newGloss != null) UnityEngine.Object.Destroy(_newGloss);
        (_newPicture, _newGloss) = (null, null);
    }

    private void Bare()
    {
        DropNew();
        if (_picture != null) UnityEngine.Object.Destroy(_picture);
        if (_gloss != null) UnityEngine.Object.Destroy(_gloss);
        if (_relief != null) UnityEngine.Object.Destroy(_relief);
        (_picture, _gloss, _relief, _finish) = (null, null, null, null);
    }

    private static Mirrored.Room RoomOf(Finish finish) => finish.Rainbow ? Mirrored.Room.Rainbow : Mirrored.Room.Plain;

    private Metal Make(PdaCase paint, Finish finish)
    {
        DeviceModel.Picture picture = DeviceModel.ReadPicture(unit.Pictures + "_DiffuseSpec.tex"), gloss = DeviceModel.ReadPicture(unit.Pictures + "_Gloss.tex");
        var mask = new byte[picture.Width * picture.Height];
        using (var unpacked = new DeflateStream(new MemoryStream(DeviceModel.Bytes(unit.Pictures + ".mask")), CompressionMode.Decompress)) unpacked.ReadExactly(mask);
        // Of the devices that are not shipped only the paint's own relief is there.
        bool own = DeviceModel.Has(unit.Pictures + "_MetalSheen.tex");
        (byte[] metal, byte[] sharp) = FinishPaint.Make(picture.Data, gloss.Data, mask, own ? DeviceModel.ReadPicture(unit.Pictures + "_MetalSheen.tex").Data : null, picture.Width, gloss.Width, finish);
        return new Metal(paint, finish, picture with { Name = "FieldTerminal metal", Data = metal }, gloss with { Name = "FieldTerminal metal gloss", Kind = TextureFormat.BC4, Data = sharp },
            own ? DeviceModel.ReadPicture(unit.Pictures + "_MetalRelief.tex") : null, Faces(RoomOf(finish)));
    }

    /// <summary>Gives the material of the case what belongs to it now.</summary>
    public void Put(Material material, Texture2D painted, Texture2D paintedGloss, Texture2D paintedRelief)
    {
        bool metal = _finish != null;
        material.mainTexture = metal ? _picture! : painted;
        if (!material.HasProperty("_SpecMap")) return;
        material.SetTexture("_SpecMap", metal ? _gloss! : paintedGloss);
        // A metal shines in its own colour and with all its strength. FinishPaint makes up for it where there is no metal.
        material.SetColor("_SpecColor", metal ? new Color(_finish!.Tint.X, _finish.Tint.Y, _finish.Tint.Z, 1f) : new Color(0.5f, 0.5f, 0.5f, 1f));
        material.SetVector("_SpecVals", metal ? new Vector4(2f, 0.3f, 0f, 0f) : new Vector4(1f, 1f, 0f, 0f));
        // Paint has a skin of tiny bumps, and in a mirror each of them is a blotch. A metal has a relief without them.
        material.SetTexture("_BumpMap", metal && _relief != null ? _relief : paintedRelief);
        material.SetFloat("_NormalIntensity", metal && _relief == null ? 0.1f : 1f);
        if (metal && Rooms.TryGetValue(RoomOf(_finish!), out RenderTexture? room)) material.SetTexture("_Cube", room);
        else material.SetColor("_ReflectColor", Color.black);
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
            var cube = new RenderTexture(Mirrored.Size, Mirrored.Size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear) { name = "FieldTerminal room", dimension = UnityEngine.Rendering.TextureDimension.Cube, useMipMap = false, hideFlags = HideFlags.DontUnloadUnusedAsset, filterMode = FilterMode.Bilinear };
            cube.Create();
            var side = new Texture2D(Mirrored.Size, Mirrored.Size, TextureFormat.RGBA32, false, true);
            for (int face = 0; face < 6; face++)
            {
                side.SetPixels32(new Il2CppStructArray<Color32>(faces[face]));
                side.Apply(false, false);
                Graphics.CopyTexture(side, 0, 0, cube, face, 0);
            }
            UnityEngine.Object.Destroy(side);
            Rooms[room] = cube;
        }
    }

    /// <summary>Another device has taken its place.</summary>
    public void Destroy()
    {
        Bare();
        (_making, _wanted, _shown, _case) = (null, null, null, null);
    }
}
