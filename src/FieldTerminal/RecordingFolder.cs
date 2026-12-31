using Comfort.Common;
using Diz.Jobs;
using Diz.Resources;
using EFT;
using EFT.Interactive;
using EFT.InventoryLogic;
using FieldTerminal.Core;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace FieldTerminal;

/// <summary>
/// A folder that lies in the raid with a USB drive taped onto it, and a recording on the drive. The folder and the drive are the game's own models, out of
/// the player's game. The drive is a real thing to take, as any other loot; the folder and the tape stay behind.
/// </summary>
internal sealed class RecordingFolder
{
    private const string FolderBundle = "assets/content/items/infosubject/item_info_intelligence/item_info_intelligence.bundle";
    private const float Reach = 3f, GivesUp = 20f, Turned = 6.9f;
    // Measured on the game's models, in metres: the cover's middle and height, and the drive, with its plug along y and its flat side towards z.
    private static readonly Vector3 Cover = new(0f, 0.0207f, 0.005f);
    private const float DriveWide = 0.0260f, DriveThick = 0.0095f, TapeWide = 0.021f, TapeArm = 0.020f;

    private sealed class Lying
    {
        public GameObject? Folder, Tape; // none where only the drive has room
        public LootItem? Drive;
        public required string Id;
        public bool Taken;
    }

    private readonly List<Lying> _all = [];
    private Il2CppSystem.Threading.Tasks.Task? _loads;
    private (Recording What, Vector3 At, Quaternion Turn, LootItem? Tape)? _wanted;
    private readonly HashSet<string> _stay = []; // cassettes that could not be replaced
    private int _loot = -1;
    private float _nextTapes;
    private const float Near = 40f, Pause = 5f;
    private const int AtOnce = 25;
    private int _at; // how far the search for cassettes is
    private readonly HashSet<string> _done = [], _told = []; // recordings whose folder is there, and whose cassette was seen
    private bool _empty, _fits; // the folder that is wanted: without a drive, and moved to where it lies flat
    private float _until;
    private Mesh? _taped, _loose;
    private Material? _tape;

    /// <summary>Puts one where the player looks. Its models may have to be loaded first, so it can take a moment.</summary>
    /// <returns>Why not, or null.</returns>
    public string? Ask(Recording what, Transform eyes)
    {
        if (_wanted != null) return "The folder is on its way";
        if (!Singleton<ObjectsFactory>.Instantiated || Singleton<ItemFactory>.Instance is not { } factory) return "The raid is not ready yet";
        if (!factory.ItemTemplates.ContainsKey(new MongoID(what.Template))) return "Restart the SPT server first";
        if (Place(eyes) is not { } at) return "Look at a flat place close to you";
        Vector3 ahead = Vector3.ProjectOnPlane(eyes.forward, Vector3.up);
        if (ahead.sqrMagnitude < 0.01f) ahead = Vector3.ProjectOnPlane(eyes.up, Vector3.up);
        // The upper edge of the folder is away from the player.
        Begin(what, at.point, Quaternion.FromToRotation(Vector3.up, at.normal) * Quaternion.LookRotation(ahead.normalized, Vector3.up), factory);
        return null;
    }

    /// <summary>
    /// The game puts its cassettes down as always: each side only gets its own, a quest has to be there, and one that was found before does not come back. Then a
    /// folder with the drive takes their place, one after the other.
    /// </summary>
    /// <param name="outside">Whether it may be done outside of the tutorial: only with a PDA along, or else nobody could play the drive.</param>
    /// <param name="alone">Folders are only seen by the player who has them, so in a group the cassette stays for everyone.</param>
    /// <param name="has">The player has this recording already, on the PDA or on a drive. The folder is there then, without a drive.</param>
    public void InPlaceOfTapes(string? location, bool outside, Vector3 from, Func<bool> alone, Func<Recording, bool> has)
    {
        if (_wanted != null || !Recordings.AreIn(location)) return;
        bool tutorial = Recordings.IsTutorial(location);
        if (!tutorial && !outside || !Singleton<ObjectsFactory>.Instantiated || Singleton<ItemFactory>.Instance is not { } factory || Singleton<GameWorld>.Instance?.LootList is not { } all) return;
        if (tutorial)
        {
            if (Time.time < _nextTapes) return;
            _nextTapes = Time.time + 0.5f;
            if (all.Count == _loot) return;
            _loot = all.Count;
            for (int i = 0; i < all.Count; i++)
                if (Lies(all[i], location, factory) is { } found) { _loot = -1; Replace(found.What, found.Tape, factory, false); return; } // there may be another one
            return;
        }
        // Other maps have thousands of things: a few of them each frame, and a while after the last one again.
        if (_at == 0 && Time.time < _nextTapes) return;
        for (int left = AtOnce; left > 0 && _at < all.Count; left--, _at++)
        {
            if (Lies(all[_at], location, factory) is not { } found) continue;
            if (_told.Add(found.What.Id)) ActionLog.Did($"the cassette {found.What.Name} is in this raid");
            // From close by, when everyone in a group has long arrived.
            if (Vector3.Distance(from, found.Tape.transform.position) > Near) continue;
            if (!alone()) { _stay.Add(found.Tape.Item.Id); ActionLog.Did($"the cassette {found.What.Name} stays, others are in this raid"); continue; }
            if (_done.Contains(found.What.Id)) { Remove(found.Tape); continue; } // the game put it down once more, and its folder is there
            Replace(found.What, found.Tape, factory, has(found.What));
            return;
        }
        if (_at >= all.Count) (_at, _nextTapes) = (0, Time.time + Pause);
    }

    /// <summary>A cassette that a folder can take the place of, or null.</summary>
    private (Recording What, LootItem Tape)? Lies(IKillable? thing, string? location, ItemFactory factory)
    {
        if (thing?.TryCast<LootItem>() is not { } tape || tape == null || tape.Item is not { } item || Recordings.InPlaceOf(item.StringTemplateId, location) is not { } what) return null;
        return _stay.Contains(item.Id) || !tape.gameObject.activeInHierarchy || !factory.ItemTemplates.ContainsKey(new MongoID(what.Template)) ? null : (what, tape);
    }

    private void Replace(Recording what, LootItem tape, ItemFactory factory, bool empty)
    {
        (Vector3 at, Vector3 up) = (tape.transform.position, Vector3.up);
        // What it lies on. Things without a wall of their own: the cassette's place is all there is to go by.
        bool flat = Physics.Raycast(at + Vector3.up * 0.1f, Vector3.down, out RaycastHit under, 0.25f, SkySense.Walls) && under.normal.y > 0.8f;
        if (flat) (at, up) = (under.point, under.normal);
        Begin(what, at, Quaternion.FromToRotation(Vector3.up, up) * Quaternion.Euler(0f, tape.transform.eulerAngles.y, 0f), factory, tape);
        _empty = empty;
        _fits = !Recordings.IsTutorial(Singleton<GameWorld>.Instance.MainPlayer?.Location);
    }

    private void Begin(Recording what, Vector3 at, Quaternion turn, ItemFactory factory, LootItem? tape = null)
    {
        _wanted = (what, at, turn, tape);
        _until = Time.time + GivesUp;
        (_empty, _fits) = (false, false);
        var keys = new Il2CppSystem.Collections.Generic.List<ResourceKey>();
        keys.Add(new ResourceKey { path = FolderBundle });
        keys.Add(factory.ItemTemplates[new MongoID(what.Template)].Prefab);
        _loads = Singleton<ObjectsFactory>.Instance.LoadBundlesAndCreatePools(ObjectsFactory.PoolsCategory.Raid, ObjectsFactory.AssemblyType.Local,
            keys.Cast<Il2CppSystem.Collections.Generic.ICollection<ResourceKey>>(), JobYieldPriority.General, null, ObjectsFactory.DefaultCancellationToken);
    }

    /// <summary>What the player looks at when it is flat, or else the ground below there.</summary>
    private static RaycastHit? Place(Transform eyes)
    {
        const float flat = 0.8f;
        if (Physics.Raycast(eyes.position, eyes.forward, out RaycastHit hit, Reach, SkySense.Walls) && hit.normal.y > flat) return hit;
        Vector3 over = eyes.position + eyes.forward * (hit.collider != null ? Mathf.Max(0f, hit.distance - 0.25f) : 1.2f);
        return Physics.Raycast(over, Vector3.down, out hit, 4f, SkySense.Walls) && hit.normal.y > flat ? hit : null;
    }

    /// <summary>Every frame of the raid.</summary>
    /// <returns>What the player has to know, or null.</returns>
    public string? Update()
    {
        foreach (Lying one in _all)
        {
            if (one.Taken || one.Drive != null && one.Drive.gameObject.activeInHierarchy && one.Drive.ItemId == one.Id) continue;
            one.Taken = true;
            if (one.Tape != null) one.Tape.GetComponent<MeshFilter>().sharedMesh = _loose ??= Strip(false);
            ActionLog.Did("the USB drive was taken from its folder");
        }
        if (_wanted is not { } wanted || _loads == null) return null;
        if (!_loads.IsCompleted)
        {
            if (Time.time < _until) return null;
            End();
            return Failed(wanted.Tape, "The folder could not be loaded");
        }
        bool failed = _loads.IsFaulted || _loads.IsCanceled;
        End();
        if (failed) return Failed(wanted.Tape, "The folder could not be loaded");
        if (wanted.Tape is { } gone && (gone == null || !gone.gameObject.activeInHierarchy)) return null; // taken in the meantime
        try
        {
            Make(wanted.What, wanted.At, wanted.Turn);
            if (wanted.Tape is { } tape) { _done.Add(wanted.What.Id); Remove(tape); }
            return null;
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"The folder with the recording could not be made: {e}");
            return Failed(wanted.Tape, "The folder could not be made");
        }
    }

    /// <summary>The cassette stays then, and the player does not have to know.</summary>
    private string? Failed(LootItem? tape, string why)
    {
        if (tape is null) return why;
        if (tape != null && tape.Item is { } item) _stay.Add(item.Id);
        Plugin.Logger.LogWarning($"A cassette stays: {why}");
        return null;
    }

    private static void Remove(LootItem tape)
    {
        GameObject seen = tape.gameObject;
        Singleton<GameWorld>.Instance.DestroyLoot(tape.Cast<IKillable>());
        if (seen != null) seen.SetActive(false); // until the game has destroyed it
        ActionLog.Did("a folder took the place of a cassette");
    }

    private void End() => (_wanted, _loads) = (null, null);

    private void Make(Recording what, Vector3 at, Quaternion turn)
    {
        GameObject model = Singleton<IEasyAssets>.Instance.GetAsset<GameObject>(FolderBundle);
        if (model == null) throw new InvalidOperationException("the game has no model of the folder");
        Item? item = _empty ? null : Singleton<ItemFactory>.Instance.CreateItem(MongoID.Generate(true).ToString(), what.Template, null);
        if (item == null && !_empty) throw new InvalidOperationException("the game did not make the item");
        if (item != null) item.SpawnedInSession = true;

        GameObject folder = UnityEngine.Object.Instantiate(model, at, turn);
        folder.name = "FieldTerminal folder";
        folder.SetActive(true);
        if (_fits && !Fit(folder))
        {
            UnityEngine.Object.Destroy(folder);
            folder.SetActive(false); // until it is destroyed
            if (item == null) { ActionLog.Did($"no folder for {what.Name}: no room, and the player has it already"); return; }
            // Smaller than the cassette was, so it always fits there.
            LootItem alone = Put(item, at + turn * Vector3.up * (DriveThick / 2f), turn * Quaternion.Euler(-90f, 0f, 0f));
            _all.Add(new Lying { Drive = alone, Id = item.Id });
            ActionLog.Did($"a drive with the recording {what.Name} lies at {at.x:F1} {at.y:F1} {at.z:F1}, a folder has no room there");
            return;
        }
        (at, turn) = (folder.transform.position, folder.transform.rotation);
        GameObject tape = Tape(folder.transform);
        if (item == null)
        {
            tape.GetComponent<MeshFilter>().sharedMesh = _loose ??= Strip(false);
            _all.Add(new Lying { Folder = folder, Tape = tape, Id = "", Taken = true });
            ActionLog.Did($"a folder without a drive lies at {at.x:F1} {at.y:F1} {at.z:F1}, the player has {what.Name} already");
            return;
        }
        LootItem? drive = null;
        try
        {
            // Lying on its side as on the picture: its plug to the left, turned a little.
            Quaternion lies = turn * Quaternion.Euler(0f, 90f - Turned, 0f) * Quaternion.Euler(-90f, 0f, 0f);
            Vector3 middle = folder.transform.TransformPoint(Cover + Vector3.up * (DriveThick / 2f));
            drive = Put(item, middle, lies);
        }
        catch
        {
            UnityEngine.Object.Destroy(folder);
            throw;
        }
        _all.Add(new Lying { Folder = folder, Tape = tape, Drive = drive, Id = item.Id });
        ActionLog.Did($"a folder with the recording {what.Name} lies at {at.x:F1} {at.y:F1} {at.z:F1}");
    }

    private static LootItem Put(Item item, Vector3 middle, Quaternion lies)
    {
        LootItem drive = Singleton<GameWorld>.Instance.SetupItem(item, Singleton<GameWorld>.Instance.MainPlayer.Cast<IPlayer>(), middle, lies);
        if (drive == null) throw new InvalidOperationException("the game did not put the item down");
        // The game moves it by where it is heaviest. What counts is where it is seen.
        if (drive.GetComponentInChildren<MeshRenderer>() is { } seen && seen != null) drive.transform.position += middle - seen.bounds.center;
        return drive;
    }

    /// <summary>A folder is larger than a cassette. It moves and turns a little when it would hang over an edge or lie in something.</summary>
    /// <returns>False: there is no room for it.</returns>
    private static bool Fit(GameObject folder)
    {
        Transform it = folder.transform;
        if (folder.GetComponentInChildren<MeshFilter>() is not { } mesh || mesh == null || mesh.sharedMesh == null) return true;
        (Vector3 at, Quaternion turn) = (it.position, it.rotation);
        Vector3 half = mesh.transform.TransformVector(mesh.sharedMesh.bounds.extents);
        half = Quaternion.Inverse(turn) * half;
        Vector3 up = turn * Vector3.up;
        // Below what is above it, such as the next shelf or the top of a safe: seen from inside of that everything would be a wall.
        float over = Physics.Raycast(at + up * 0.01f, up, out RaycastHit above, 0.25f, SkySense.Walls) ? Mathf.Max(0.03f, above.distance - 0.005f) : 0.25f;
        FlatPlace place = FlatPlace.Find(Mathf.Abs(half.x), Mathf.Abs(half.z), (x, z) =>
            Physics.Raycast(at + turn * new Vector3(x, over, z), -up, out RaycastHit hit, over + 0.1f, SkySense.Walls) ? over - hit.distance : null);
        it.SetPositionAndRotation(at + turn * new Vector3(place.X, 0f, place.Z), turn * Quaternion.Euler(0f, place.Turn, 0f));
        ActionLog.Did($"the folder lies on {place.On} of {FlatPlace.All} points, moved by {place.X * 100f:F0} and {place.Z * 100f:F0} cm, turned by {place.Turn:F0}, in something with {place.In}");
        return place.IsGood;
    }

    private GameObject Tape(Transform folder)
    {
        var tape = new GameObject("FieldTerminal tape");
        tape.transform.SetParent(folder, false);
        tape.transform.localPosition = Cover;
        tape.transform.localRotation = Quaternion.Euler(0f, -Turned, 0f);
        tape.AddComponent<MeshFilter>().sharedMesh = _taped ??= Strip(true);
        tape.AddComponent<MeshRenderer>().sharedMaterial = _tape ??= Paper();
        return tape;
    }

    /// <summary>One strip of masking tape across the drive. Once that is gone it still lies there, with a little of the bend it had.</summary>
    internal static Mesh Strip(bool over)
    {
        const float half = DriveWide / 2f, off = 0.0003f;
        (float Z, float Y)[] way = over
            ? [(-half - TapeArm, off), (-half - 0.004f, off), (-half - 0.0012f, 0.0022f), (-half - 0.0005f, DriveThick - 0.0014f), (-half + 0.0010f, DriveThick + off),
               (half - 0.0010f, DriveThick + off), (half + 0.0005f, DriveThick - 0.0014f), (half + 0.0012f, 0.0022f), (half + 0.004f, off), (half + TapeArm, off)]
            : [(-half - TapeArm, off), (-half - 0.004f, off), (-half, 0.0016f), (-half + 0.004f, 0.0034f), (-0.004f, 0.0042f),
               (0.004f, 0.0042f), (half - 0.004f, 0.0034f), (half, 0.0016f), (half + 0.004f, off), (half + TapeArm, off)];
        var points = new List<Vector3>();
        var ways = new List<Vector3>();
        var places = new List<Vector2>();
        var corners = new List<int>();
        float all = 2f * (half + TapeArm);
        for (int side = 0; side < 2; side++) // seen from below too, where it does not touch
            for (int i = 0; i < way.Length; i++)
            {
                (float z0, float y0) = way[Math.Max(0, i - 1)];
                (float z1, float y1) = way[Math.Min(way.Length - 1, i + 1)];
                Vector3 up = new Vector3(0f, z1 - z0, y0 - y1).normalized * (side == 0 ? 1f : -1f);
                for (int k = 0; k < 2; k++)
                {
                    points.Add(new Vector3((k == 0 ? -0.5f : 0.5f) * TapeWide - 0.002f, way[i].Y, way[i].Z));
                    ways.Add(up);
                    places.Add(new Vector2(k * 0.3f, (way[i].Z + all / 2f) / all));
                }
                if (i == 0) continue;
                int a = points.Count - 4; // two of the step before, then two of this one
                corners.AddRange(side == 0 ? [a, a + 2, a + 1, a + 1, a + 2, a + 3] : [a, a + 1, a + 2, a + 1, a + 3, a + 2]);
            }
        var mesh = new Mesh { name = "FieldTerminal tape", hideFlags = HideFlags.DontUnloadUnusedAsset };
        mesh.vertices = new Il2CppStructArray<Vector3>(points.ToArray());
        mesh.normals = new Il2CppStructArray<Vector3>(ways.ToArray());
        mesh.uv = new Il2CppStructArray<Vector2>(places.ToArray());
        mesh.triangles = new Il2CppStructArray<int>(corners.ToArray());
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        return mesh;
    }

    /// <summary>Masking tape: the colour of paper with fine folds across, and hardly any shine.</summary>
    private static Material? Paper()
    {
        const int size = 64;
        Color32[] colour = new Color32[size * size], bumps = new Color32[size * size], shine = new Color32[size * size];
        var chance = new System.Random(7);
        float[] folds = [.. Enumerable.Range(0, size).Select(_ => (float)chance.NextDouble())];
        for (int i = 0; i < colour.Length; i++)
        {
            float light = 0.90f + 0.10f * folds[i / size] + 0.04f * (float)chance.NextDouble();
            colour[i] = new Color32((byte)(201 * light), (byte)(184 * light), (byte)(143 * light), 18);
            bumps[i] = new Color32(255, (byte)(128 + 26f * (folds[i / size] - folds[(i / size + 1) % size])), 255, 128);
            shine[i] = new Color32(40, 40, 40, 255);
        }
        Material? made = DeviceModel.Made(Picture(colour, false), Picture(bumps, true), Picture(shine, true));
        // The mark of the game's own things: without it winter covers the tape with snow.
        if (made != null) made.SetFloat("_StencilType", 1f);
        return made;

        static Texture2D Picture(Color32[] pixels, bool linear)
        {
            var picture = new Texture2D(size, size, TextureFormat.RGBA32, true, linear) { hideFlags = HideFlags.DontUnloadUnusedAsset, wrapMode = TextureWrapMode.Repeat };
            picture.SetPixels32(new Il2CppStructArray<Color32>(pixels));
            picture.Apply(true, true);
            return picture;
        }
    }

    /// <summary>The raid is over. The drives are the game's own things, and go with it.</summary>
    public void Clear()
    {
        End();
        foreach (Lying one in _all) if (one.Folder != null) UnityEngine.Object.Destroy(one.Folder);
        _all.Clear();
        _stay.Clear();
        _done.Clear();
        _told.Clear();
        (_loot, _nextTapes, _at) = (-1, 0f, 0);
    }
}
