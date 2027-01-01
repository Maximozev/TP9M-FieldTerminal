#if NETFRAMEWORK
using BepInEx.Bootstrap;
#else
using BepInEx.Unity.IL2CPP;
#endif
using Comfort.Common;
using EFT;
using FieldTerminal.Core;
using HarmonyLib;
using UnityEngine;
using Quaternion = FieldTerminal.Plain.Quaternion; // see PlainMath
using Vector3 = FieldTerminal.Plain.Vector3;

namespace FieldTerminal;

/// <summary>
/// Shows the PDA in the hands of the other players of a FIKA raid. Without this they stand there as if they held a knife that is not
/// there: that is how the game shows empty hands. See OtherHands for how it is known who has it out. Beside the pistol, and for the light,
/// the other player has to tell it, see FikaLink. Without FIKA nothing of this runs.
/// </summary>
internal sealed class OtherPlayers
{
    public const string FikaId = "com.fika.core";
    private const string Group = "Fika"; // FIKA puts every human player into this one, and no bot

    private static OtherPlayers? _instance;

    private readonly List<Person> _people = [];
    private readonly HashSet<IntPtr> _failed = [];
    private readonly Dictionary<PdaUnit, DeviceModel> _models = [];
    private readonly NewsHeard _heard = new();
    private readonly NewsToTell _tells = new();
    private IntPtr? _world;
    private float _nextLook;

    /// <summary>One of the others.</summary>
    private sealed class Person(Player player)
    {
        public readonly Player Player = player;
        public readonly IntPtr Key = player.Pointer; // still known when the player has left
        public readonly OtherHands Hands = new();
        public ArmPoser? Left, Right;
        public GameObject? Device;
        public DeviceBody? Body;
        public BackLight? Lamp;
        public PdaNews? News;
        public TorchLook Light; // also while it goes out
        public PdaUnit? Has, Holds;
        public Vector3 Middle; // between the shoulders, seen from the feet
        public float Off, Prone, NextLook;
        public int Frame; // when the arms were set last
        public bool Known, Told;

        /// <param name="fallen">A dead body moves its arms itself.</param>
        public void Let(bool fallen = false)
        {
            if (Device != null) UnityEngine.Object.Destroy(Device);
            Lamp?.Destroy();
            (Device, Body, Lamp) = (null, null, null);
            if (!fallen && Player != null && Left is { IsAlive: true } && Right is { IsAlive: true }) { Left.Restore(); Right.Restore(); }
            (Left, Right, Holds, Known) = (null, null, null, false);
        }
    }

    public static bool IsOn => _instance != null;

    /// <summary>Other people are in this raid, with FIKA.</summary>
    public static bool AreIn()
    {
        if (!IsThere || Singleton<GameWorld>.Instance?.AllAlivePlayersList is not { } all) return false;
        for (int i = 0; i < all.Count; i++)
            if (all[i] is { } player && player != null && !player.IsYourPlayer && player.Profile?.Info?.GroupId == Group) return true;
        return false;
    }

    /// <summary>The name of another player in this raid. Null: nobody has this ID.</summary>
    public static string? NameOf(string who)
    {
        if (_instance == null || Singleton<GameWorld>.Instance?.AllAlivePlayersList is not { } all) return null;
        for (int i = 0; i < all.Count; i++)
            if (all[i] is { } player && player != null && !player.IsYourPlayer && player.Profile?.Info is { } info && info.GroupId == Group && player.ProfileId == who) return info.Nickname ?? "";
        return null;
    }

    /// <summary>To the others, as often as they need it.</summary>
    public static void Tell(in PdaNews news)
    {
        if (_instance is { } all && all._tells.IsDue(news, Time.time)) FikaLink.Tell(news);
    }

    public static void Patch(Harmony harmony)
    {
        if (!IsThere || Application.isBatchMode) return; // a headless host shows nobody, and passes on what the players say without this mod
        _instance = new OtherPlayers();
#if NETFRAMEWORK
        // Its players have a class of their own, which bends their arms in here.
        Try(harmony, AccessTools.TypeByName("Fika.Core.Main.Players.ObservedPlayer"), "LateUpdate", nameof(AfterFika));
#else
        // The game bends all arms together, after the last player has been moved. The PDA comes after that.
        Try(harmony, typeof(Player), nameof(Player.ExecuteLocalSceneIkBatch), nameof(AfterAll));
        Try(harmony, typeof(Player), nameof(Player.EndLocalSceneIkLateUpdate), nameof(AfterOne));
#endif
        FikaLink.Patch(harmony, news => _instance?._heard.Hear(news, Time.time), Pings.Hear);
        Plugin.Logger.LogInfo("FIKA found: the PDA is shown in the hands of the other players");
    }

#if NETFRAMEWORK
    private static bool IsThere => Chainloader.PluginInfos.ContainsKey(FikaId);

    private static void AfterFika(Player __instance) => AfterOne(__instance);
#else
    private static bool IsThere => IL2CPPChainloader.Instance.Plugins.ContainsKey(FikaId);

    private static void AfterAll() => _instance?.Pose();
#endif

    private static void Try(Harmony harmony, Type? type, string method, string after)
    {
        try { harmony.Patch((type == null ? null : AccessTools.DeclaredMethod(type, method)) ?? throw new MissingMethodException(type?.Name ?? "FIKA's player", method), postfix: new HarmonyMethod(typeof(OtherPlayers), after)); }
        catch (Exception e) { Plugin.Logger.LogWarning($"The PDA of other players is shown without {method}: {e.Message}"); }
    }

    private static void AfterOne(Player player)
    {
        if (_instance is not { } all || all._people.Count == 0 || player == null) return;
        foreach (Person p in all._people)
            if (Equals(p.Key, player.Pointer)) { all.Pose(p); return; }
    }

    /// <summary>Once more when the camera has moved. Whoever has their arms set already is left alone.</summary>
    public static void AfterCamera() => _instance?.Pose();

    /// <summary>Every frame, before anyone is moved.</summary>
    public static void Update() => _instance?.Step(Time.deltaTime);

    /// <summary>The game closes, or the mod is taken out.</summary>
    public static void Stop()
    {
        _instance?.Leave();
        _instance = null;
    }

    private void Step(float seconds)
    {
        GameWorld? world = Singleton<GameWorld>.Instance;
        if (world == null || !Plugin.Settings.Others.Value)
        {
            if (_world != null) Leave();
            return;
        }
        if (!Equals(_world, world.Pointer)) { Leave(); _world = world.Pointer; }
        if (Time.time >= _nextLook) { _nextLook = Time.time + 1f; Look(world); }
        for (int i = _people.Count - 1; i >= 0; i--)
        {
            Person p = _people[i];
            try
            {
                if (!_failed.Contains(p.Key) && p.Player != null && p.Player.HealthController is { IsAlive: true }) { Step(p, seconds); if (!_failed.Contains(p.Key)) continue; }
                p.Let(true);
            }
            catch (Exception e) { Fail(p, e); }
            _people.RemoveAt(i);
        }
        foreach (DeviceModel model in _models.Values) model.Step();
    }

    /// <summary>Who else is in the raid.</summary>
    private void Look(GameWorld world)
    {
        if (world.AllAlivePlayersList is not { } all) return;
        for (int i = 0; i < all.Count; i++)
        {
            Player player = all[i];
            if (player == null || player.IsYourPlayer || player.Profile?.Info?.GroupId != Group || _failed.Contains(player.Pointer)) continue;
            if (_people.Exists(p => Equals(p.Key, player.Pointer))) continue;
            _people.Add(new Person(player));
            ActionLog.Did($"another player is in the raid, {_people.Count} in all");
        }
    }

    private void Step(Person p, float seconds)
    {
        bool empty = p.Player.HandsController is { } hands && hands.TryCast<Player.EmptyHandsController>() != null;
        p.News = _heard.Of(p.Player.ProfileId, Time.time);
        if (p.News is { Hands: not HeldHow.Away } news) p.Has = news.Unit;
        // Looking through the bags takes time, so only while it matters.
        else if (p.News == null && empty && Time.time >= p.NextLook) { p.NextLook = Time.time + 1f; p.Has = CarriedPda.Of(p.Player); }
        bool near = Camera.main is { } camera && camera != null && Vector3.Distance(camera.transform.position, p.Player.Position) < OtherHands.Far;
        p.Hands.Step(seconds, empty && near, p.Has, near ? p.News?.Hands : HeldHow.Away, p.News is { } says ? says.Runs ?? says.Hands == HeldHow.Both && p.Player.IsSprintEnabled : p.Player.IsSprintEnabled);
        p.Prone = Mathf.MoveTowards(p.Prone, p.Player.IsInPronePose ? 1f : 0f, seconds * 2f);
        if (p.Hands.Unit is not { } unit) { if (p.Holds != null) p.Let(); return; }
        if (!_models.TryGetValue(unit, out DeviceModel? model)) _models[unit] = model = new DeviceModel(DeviceUnit.Of(unit));
        if (p.Holds != unit)
        {
            p.Let();
            (p.Left, p.Right, p.Holds) = (new ArmPoser(p.Player, true, model.Unit), new ArmPoser(p.Player, false, model.Unit), unit);
            if (!p.Told) Plugin.Logger.LogInfo($"Another player takes out the {model.Unit.Name}");
            p.Told = true;
        }
        if (p.Device == null && model.IsReady) (p.Device, p.Body) = Make(model, p.Left!);
        if (p.Device != null && p.Device.activeSelf != p.Hands.IsSeen) p.Device.SetActive(p.Hands.IsSeen);
    }

    private static (GameObject?, DeviceBody?) Make(DeviceModel model, ArmPoser left)
    {
        var device = new GameObject("FieldTerminal of another player");
        device.SetActive(false);
        if (model.AddTo(device.transform) is not { } body) { UnityEngine.Object.Destroy(device); return (null, null); }
        OtherScreen.AddTo(device.transform, model.Unit);
        left.PutInHand(device.transform);
        return (device, body);
    }

    private void Pose()
    {
        for (int i = 0; i < _people.Count; i++) Pose(_people[i]);
    }

    private void Pose(Person p)
    {
        if (p.Holds == null || p.Left is not { IsAlive: true } left || p.Right is not { IsAlive: true } right) return;
        bool again = p.Frame == Time.frameCount, alone = p.Hands.RightWeight <= 0f;
        if (again && left.IsUntouched && (alone || right.IsUntouched)) return;
        try
        {
            bool seen = p.Player.IsVisible; // else the game does not move these arms either, but the light may still be seen
            if (!seen && p.News?.Light == null && p.Lamp == null) return;
            Vector3 feet = p.Player.Position;
            float eyes = p.Player.Rotation.x;
            if (seen)
            {
                Vector3 l = left.ShoulderAtRest, r = right.ShoulderAtRest, across = r - l;
                float chest = Mathf.Atan2(-across.z, across.x) * Mathf.Rad2Deg, off = OtherHands.Facing(chest, eyes) - eyes;
                off -= 360f * MathF.Round(off / 360f);
                // The game's knife stance sways. Hands that hold something keep it calm, and still turn with the player at once.
                float follow = again ? 0f : 1f - Mathf.Exp(-10f * Time.deltaTime);
                if (!p.Known) (p.Known, follow) = (true, 1f);
                p.Off += (off - p.Off) * follow;
                p.Middle = Vector3.Lerp(p.Middle, Quaternion.Inverse(Quaternion.Euler(0f, eyes + p.Off, 0f)) * ((l + r) * 0.5f - feet), follow);
            }
            else if (!p.Known) (p.Known, p.Middle) = (true, new Vector3(0f, Shoulders, 0f));
            Quaternion frame = Quaternion.Euler(0f, eyes + p.Off, 0f);
            (float x, float y, float z, float pitch, float yaw, float roll) = OtherHands.Place(p.Hands.Height, p.Prone, p.Hands.Side);
            Vector3 at = feet + frame * (p.Middle + new Vector3(x, y, z));
            Quaternion lies = frame * Quaternion.Euler(pitch, yaw, roll);
            if (seen)
            {
                left.Firm = p.Hands.LeftWeight < p.Hands.Weight ? p.Hands.Weight : 0f; // in a run the arm swings, and the fingers stay around the case
                left.Hold(at, lies, 1f, p.Hands.LeftWeight, frame, Elbow, left.Resting);
                if (alone) right.Release();
                else right.Hold(at, lies, 1f, p.Hands.RightWeight, frame, Elbow, right.Resting);
            }
            if (seen && p.Hands.LeftWeight < p.Hands.Weight && p.Device != null) at = Vector3.Lerp(at, p.Device.transform.position, p.Hands.Run); // the light goes along with the hand
            Shine(p, at, lies, again ? 0f : Time.deltaTime);
            p.Frame = Time.frameCount;
        }
        catch (Exception e) { Fail(p, e); }
    }

    private const float Shoulders = 1.35f; // above the feet, of somebody who has not been seen yet

    /// <summary>The light on the back. It shines where the player looks, a little lower.</summary>
    private static void Shine(Person p, Vector3 at, Quaternion lies, float seconds)
    {
        TorchLook? light = p.Hands.IsSeen && p.Hands.Up > 0.6f ? p.News?.Light : null;
        p.Body?.Flash(light != null);
        if (light is { } look) p.Light = look;
        else if (p.Lamp == null) return;
        if (DeviceUnit.Of(p.Holds!.Value).Lamp is not { } lamp) return;
        p.Lamp ??= new BackLight("FieldTerminal light of another player");
        UnityEngine.Vector2 eyes = p.Player.Rotation;
        p.Lamp.Update(light != null, at + lies * new Vector3(lamp.X, lamp.Y, lamp.Z), Quaternion.Euler(eyes.y + 5f, eyes.x - 3f, 0f), p.Light, seconds);
    }

    private static readonly Vector3 Elbow = new(-0.8f, -1f, -0.3f);

    /// <summary>For the rest of the raid this one is shown as the game does it.</summary>
    private void Fail(Person p, Exception e)
    {
        Plugin.Logger.LogWarning($"The PDA of another player cannot be shown: {e}");
        _failed.Add(p.Key);
        try { p.Let(); } catch (Exception) { /* the player is gone, and the PDA with him */ }
        (p.Left, p.Right, p.Holds) = (null, null, null);
    }

    private void Leave()
    {
        foreach (Person p in _people)
            try { p.Let(); } catch (Exception) { /* the raid is over */ }
        _people.Clear();
        if (_world != null) _heard.Forget(); // else it was said while this raid was still loading
        _tells.Forget();
        _failed.Clear();
        foreach (DeviceModel model in _models.Values) model.Destroy();
        _models.Clear();
        OtherScreen.Destroy();
        (_world, _nextLook) = (null, 0f);
    }
}

/// <summary>A page seen from outside: what is on it is not known, so it is only its glow and the lines of a list.</summary>
internal static class OtherScreen
{
    private const int Wide = 64, High = 40;
    private static Material? _material;

    public static void AddTo(Transform device, DeviceUnit unit)
    {
        if (_material == null) _material = Made();
        if (_material == null) return;
        var glass = new GameObject("Glass");
        glass.transform.SetParent(device, false);
        glass.transform.localPosition = new Vector3(unit.Screen.X, unit.Screen.Y, -unit.Front);
        glass.AddComponent<MeshFilter>().sharedMesh = Glass.Pane(unit.Screen.Width, unit.Screen.Height);
        MeshRenderer renderer = glass.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = _material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    private static Material? Made()
    {
        Shader? shader = Shader.Find("Unlit/Texture") ?? Shader.Find("UI/Default"); // as the status lights, see Lamp
        if (shader == null) return null;
        var page = new Texture2D(Wide, High, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontUnloadUnusedAsset, wrapMode = TextureWrapMode.Clamp };
        Color ground = new(0.030f, 0.042f, 0.038f), bar = new(0.075f, 0.105f, 0.092f), line = new(0.19f, 0.27f, 0.23f);
        for (int y = 0; y < High; y++)
            for (int x = 0; x < Wide; x++)
            {
                bool top = y >= High - 6, text = !top && y % 6 is 2 or 3 && x >= 4 && x < 24 + y * 7 % 31;
                page.SetPixel(x, y, top ? bar : text && !top ? line : ground);
            }
        page.Apply();
        return new Material(shader) { hideFlags = HideFlags.DontUnloadUnusedAsset, mainTexture = page };
    }

    public static void Destroy()
    {
        if (_material == null) return;
        UnityEngine.Object.Destroy(_material.mainTexture);
        UnityEngine.Object.Destroy(_material);
        _material = null;
    }
}
