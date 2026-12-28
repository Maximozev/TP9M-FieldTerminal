using Comfort.Common;
using EFT;
using EFT.Interactive;
using EFT.InventoryLogic;
using HarmonyLib;
using FieldTerminal.Core;
using UnityEngine;
using Pose = FieldTerminal.Core.Pose;

namespace FieldTerminal;

/// <summary>Takes the PDA out and away, switches between two hands and one, and keeps it and the arms in place every frame.</summary>
public sealed class PdaController(IntPtr pointer) : MonoBehaviour(pointer)
{
    internal static PdaController? Instance;

    // Where the right wrist is in one-handed mode with a pistol at rest (measured in raid).
    private static readonly Vector3 RestWrist = new(0.192f, -0.198f, 0.240f);

    private readonly PdaStateMachine _rules = new();
    private readonly PosePlayer _poses = PdaPoses.CreatePlayer();
    private readonly PdaSounds _sounds = new();
    private Player? _player;
    private Hands? _hands;
    private ArmPoser? _left, _right;
    private GameObject? _device;
    private PdaScreen? _screen;
    private bool _mapShown, _restoreWeapon;
    private PdaMode _lastMode;
    private string _measured = "";

    // 0 to 1: held in one hand, aiming, right hand on the tablet, dropped out of view for a reload.
    private float _oneHand, _aim, _rightHand, _lowered;
    private Quaternion _followedView;
    private Vector3 _steadyWrist;
    private Quaternion _steadyHand, _lastView;

    private readonly GameTasks _tasks = new();
    private readonly TabletModel _model = new();
    private PdaPage _page;
    private RaidWatch? _watch;
    private GameStats? _stats;
    private CarriedPda? _item;
    private bool _numberKey; // pressed since the last look at the keys
    private int _contentMoves; // frames for which the screen's contents still count as moving
    private readonly NightFocus _focus = new();
    private float _nextStep, _nextLight, _lightShownUntil;
    private float? _light; // the brightness while its key is held
    private float _nextStatus;
    private readonly PadThumb _thumb = new(); // the right one, on the keys
    private Action? _whenPressed;
    private float _nextMapTry, _nextLayerPass, _nextReport, _restoreUntil;
    private int _posedFrame = -1, _playerFrame = -1, _cameraFrame = -1;
    private bool _cameraLast;
    private float _slowest, _frames, _frameTime; // while the PDA is taken out
    private Transform? _eye;
    private Vector3 _eyeWhenPosed, _follow;
    private float _eyeMoved, _turn, _sprint, _clear;
    private Vector3 _gunMiddle, _sway, _swaySpeed; // the running motion of the gun arm, and the tablet's share of it
    private float _pulled, _missed, _swayMost, _swung;
    private float _effort; // 0 to 1: how much the arms have to be kept calm
    private readonly CarryMotion _body = new(); // what walking, turning and jumping do to it
    private readonly IdleMotion _idle = new(); // what the hands do while the player reads
    private readonly TurnTrail _trail = new(); // turning with the PDA in one hand
    private readonly PressFeel _feel = new();
    private bool _resting; // idle, the right hand has let go for a moment. Keys work all the same, without the thumb
    private DeviceWeather? _weather;
    private readonly RoomLight _room = new();
    private readonly WipeMotion _wipe = new(); // the right glove over the wet glass
    private bool _wipeBroken; // something came in between: the hand lets go from where it is
    private float _lastWipe;
    private int _warmFrames;
    /// <summary>The right hand holds nothing right now, but is soon back. Keys work without the thumb meanwhile.</summary>
    private bool IsHandAway => _resting || _wipe.IsOn;
    private float _lastUse, _eyeHeight = float.NaN, _haste = 1f;
    private KeyCode _afterRest; // the battery or the look key, pressed while that hand was away
    // Where the right hand comes from, below the picture, from the eyes. By JoelHauser.
    private static readonly Vector3 LowWrist = new(0.30f, -0.46f, 0.22f), SunkElbow = new(-0.9f, -0.5f, -0.8f);
    private static readonly Quaternion LowHand = Lying(new(-0.50f, 0.35f, 0.80f), new(-0.60f, -0.10f, -0.80f));
    private const float Heft = 0.7f; // JoelHauser's usual strength, which is 1 here
    private readonly GunClearance _clearance = new();

    private const float Hurry = 1.9f; // how much faster the PDA goes away when something else needs the hands
    private Action? _waiting; // healing or a reload that starts as soon as the left hand is free
    private bool _waitsForLowering, _startsNow, _hurried;
    private float _waitUntil, _lowerUntil, _noRestoreBefore, _busyUntil;
    private float _vault; // 0 to 1: the left hand has let go to vault, and the right one carries the tablet
    private bool _inRightHand;
    private readonly ReachingHand _reaching = new(); // one hand lets go for an item or a door, and the other keeps the tablet
    private bool _carries; // both hands are on it, so one can let go
    private Vector3 _reachGoal; // what it reaches for, in the world

    private readonly BatteryChange _change = new();
    private readonly LookOver _look = new();
    private float _byWork; // 0 to 1: how far the right arm has gone over to the way it moves during a battery change
    private bool IsTurning => _change.IsOn || _look.IsOn;
    private readonly BackLight _lamp = new();
    private readonly BackCamera _lens = new();
    private bool _torch;
    private bool _closing; // the thumb switches the PDA off, and then it goes away
    private float _closeUntil;
    private string _note = "";
    private float _noteUntil;
    private Item? _fresh; // the battery that goes in
    private bool _changed; // the device was not held by its edge in the last frame
    private float _health;

    private readonly ScreenPower _power = new();
    private readonly LowBattery _low = new();
    private string? _poweredBy;
    private string _lowText = "";
    private float _lowUntil, _nextServerLook;
    private float _leaving; // seconds since a gun was sent away
    private float _carry, _carrySpeed; // 0 to 1: held low for sprinting

    // Going down: first the hand takes the tablet out of view, then it is free. Coming up is the same backwards.
    // Otherwise the tablet travels to the gun with the hand, and appears next to it afterwards.
    private const float OutOfView = 0.55f;
    private float _side; // 1: goes to the belt on its own side of the gun
    private float _gunCalm, _gunReady; // the tablet only follows the gun once the gun has come to rest

    private void Awake()
    {
        Instance = this;
        _model.Load(); // at the start, so that taking the PDA out does not make the game stutter
    }

    private void Update()
    {
        _sounds.Update(_poses.Waits ? 0f : Time.deltaTime * Plugin.Settings.Speed.Value);
        // Nothing has moved the camera yet, so this is how far off the last picture was.
        if (_eye != null && _posedFrame == Time.frameCount - 1) _eyeMoved = Mathf.Max(_eyeMoved, Vector3.Distance(_eye.position, _eyeWhenPosed));
        if (Time.time >= _nextServerLook)
        {
            _nextServerLook = Time.time + 1f;
            try { CarriedPda.HasServerPart(); }
            catch (Exception) { /* The game is still starting. */ }
        }
        // The old map is hidden by then, and the new one is shown like the first time.
        if (_left == null) _lens.Step(); // the last photo or video may still be on its way
        if (PdaMap.Step()) (_mapShown, _nextMapTry, _contentMoves) = (false, 0f, 3);
        if (PdaMap.Paint(_mapShown && _screen is { Exists: true } && Plugin.Settings.MapColours.Value ? Plugin.Settings.Colours : null)) _contentMoves = 3;
        Player? player = Singleton<GameWorld>.Instance?.MainPlayer;
        if (player == null || !player.HealthController.IsAlive)
        {
            if (_left != null || _screen != null) Discard();
            _warm = Warm.Done;
            _sounds.Stop();
            _rules.Reset();
            _lastMode = PdaMode.Hidden;
            _restoreWeapon = false;
            _waiting = null;
            _player = null;
            NoSprintFor = IntPtr.Zero;
            _hands = null;
            _watch = null; // the next raid starts empty
            _stats = null;
            _item = null;
            _fresh = null;
            _numberKey = false;
            return;
        }
        if (_hands == null || _player == null || _player.Pointer != player.Pointer)
        {
            if (_left != null || _screen != null) Discard();
            _hands = new Hands(player);
            _watch = new RaidWatch(player);
            _stats = new GameStats(player);
            _item = new CarriedPda(player);
            _power.Reset();
            _low.Step(null);
            _poweredBy = null;
            _lowUntil = 0f;
            // The hideout has its own kind of player, and no map.
            _warm = player.TryCast<HideoutPlayer>() == null ? Warm.Build : Warm.Done;
        }
        _player = player;
        _watch!.Step();
        _stats!.Step(IsOut && _page == PdaPage.Stats);
        if (_warm != Warm.Done) Prepare();

        try { UpdateMode(); }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"PDA update failed, putting it away: {e}");
            Fail();
        }
        _focus.Update(IsOut && _poses.DeviceVisible);
        try { HoldSprint(player); }
        catch (Exception e)
        {
            if (!_sprintFailed) Plugin.Logger.LogError($"Stopping the sprint failed: {e}");
            _sprintFailed = true;
        }
    }

    private bool _sprintFailed;

    /// <summary>The player whose sprint is off because of the PDA, or zero. The game asks for it (see SprintRule).</summary>
    internal static IntPtr NoSprintFor;

    private void HoldSprint(Player player)
    {
        bool stop = !Plugin.Settings.CanSprint.Value && (_rules.Mode != PdaMode.Hidden || IsOut && _poses.DeviceVisible);
        NoSprintFor = stop ? player.MovementContext.Pointer : IntPtr.Zero;
        if (stop && player.IsSprintEnabled) player.EnableSprint(false); // the way the game itself ends it, such as for aiming
    }

    /// <summary>A video that is being taken gets a moment to be finished.</summary>
    private void OnApplicationQuit() => _lens.Finish();

    /// <summary>After an error: no PDA, and the weapon comes back.</summary>
    private void Fail()
    {
        _rules.Reset();
        _lastMode = PdaMode.Hidden;
        Discard();
        _restoreWeapon = true;
        _restoreUntil = Time.time + 6f;
    }

    private void UpdateMode()
    {
        PlayerContext now = _hands!.Read();
        bool needed = CarriedPda.IsNeeded;
        if (needed) _item!.Look();
        ReadKeys(now, needed);
        if (needed && !_item!.IsCarried && (_rules.Mode != PdaMode.Hidden || _rules.ComesBack))
        {
            Plugin.Logger.LogInfo("The PDA is not carried any more, putting it away");
            _rules.Reset();
        }
        // The hand goes down before the reload starts, and stays down until the game says that it reloads.
        if (_waiting != null && _waitsForLowering || Time.time < _lowerUntil || _rules.Mode == PdaMode.OneHanded && _hands.IsReaching) now = now with { ShortAction = true };
        _rules.Tick(now, Time.deltaTime);
        StartWaiting();

        PdaMode mode = _rules.Mode;
        UpdateChange(now, mode);
        UpdateClosing(now, mode);
        if (mode != _lastMode)
        {
            Plugin.Logger.LogInfo($"PDA: {_lastMode} to {mode}");
            if (mode == PdaMode.Hidden) Close(_hurried || now.HoldingOtherItem || _hands.IsClimbing);
            else
            {
                _restoreWeapon = false;
                if (mode == PdaMode.TwoHanded) _hands.Empty();
                else
                {
                    if (!now.HoldingHandgun) _hands.TakeHandgun();
                    _hands.Forget();
                }
                if (_lastMode != PdaMode.Hidden) _sounds.ChangeHands();
            }
            _lastMode = mode;
            _hurried = false;
        }

        // The left hand is free for the belt once the weapon is away.
        bool isOut = _poses.Phase is PosePhase.Drawing or PosePhase.Holding;
        // It already starts while a gun is on its way out, and waits at the belt if that takes longer.
        bool leaving = mode == PdaMode.TwoHanded && _hands.IsGunLeaving;
        _leaving = leaving ? _leaving + Time.deltaTime : 0f;
        bool free = !now.HoldingOtherItem && (mode == PdaMode.OneHanded || !now.HoldingHandgun);
        if (mode != PdaMode.Hidden && !isOut && (free || _leaving > 0.2f)) TakeOut();
        if (mode == PdaMode.Hidden && _restoreWeapon && _poses.Phase == PosePhase.Hidden && !now.LongAction
            && _waiting == null && Time.time >= _noRestoreBefore && !_hands.IsVaulting)
        {
            // Give up after a while: then the weapon never left the hands.
            _restoreWeapon = !_hands.Restore() && Time.time < _restoreUntil;
        }
        if (_left == null) return;

        float dt = Time.deltaTime;
        _poses.Update(dt * Plugin.Settings.Speed.Value, false, mode == PdaMode.TwoHanded && !free);
        MeasureDrawing();
        if (_poses.Phase == PosePhase.Hidden) { Remove(); return; }

        bool holding = _poses.Phase == PosePhase.Holding, one = mode == PdaMode.OneHanded;
        // On the way to the belt the tablet stays on the side where it was.
        if (mode != PdaMode.Hidden) _oneHand = Mathf.MoveTowards(_oneHand, one ? 1f : 0f, dt / 0.70f);
        if (holding && _poses.Current.Belt <= 0f) _side = 1f; // both ways start at the same place, so this shows nothing
        else if (_poses.Phase == PosePhase.PuttingAway) _side = Mathf.MoveTowards(_side, 1f, dt / 0.25f);
        else if (_poses.Phase == PosePhase.Drawing) _side = Mathf.MoveTowards(_side, 0f, dt / 0.25f);
        _aim = Mathf.MoveTowards(_aim, one && holding && _player!.ProceduralWeaponAnimation.IsAiming ? 1f : 0f, dt / 0.40f);
        bool join = mode == PdaMode.TwoHanded && _hands.AreEmpty && _poses.Phase != PosePhase.PuttingAway && _poses.DeviceVisible && _poses.Current.Belt < 0.7f;
        join |= _change.IsOn && _rightHand > 0f; // it does not let go of a battery in the air
        if (_look.FreesRight) join = false;
        // Reading, it may let go for a moment. Whatever else happens to the hands ends that.
        UpdateWipe(dt, join);
        if (_wipeBroken) join = false;
        _resting = join && holding && _rules.Visible && !IsTurning && !_wipe.IsOn && _reaching.Free <= 0f && _vault <= 0f && !_hands.IsVaulting && (_idle.FreesRight || _resting && _rightHand < 1f);
        if (_resting && _idle.FreesRight) join = false;
        _rightHand = Mathf.MoveTowards(_rightHand, join ? 1f : 0f, dt / (join ? 0.55f : one ? 0.40f : 0.60f / _haste));
        if (_rightHand <= 0f) { _wipe.Reset(); _wipeBroken = false; }
        _lowered = Mathf.MoveTowards(_lowered, _rules.Visible || mode == PdaMode.Hidden && _lowered <= 0f ? 0f : 1f, dt / (_rules.Visible ? 0.65f : 0.50f));
        bool carries = holding && mode == PdaMode.TwoHanded && _rightHand >= 1f;
        bool vaults = _hands.IsVaulting;
        // A battery change ends first. That takes a moment, and both hands are at it.
        vaults &= !IsTurning && !_wipe.IsOn;
        _carries = carries && !vaults && !IsTurning;
        if (carries) _reaching.Step(dt); else _reaching.Reset();
        _vault = !carries ? 0f : Mathf.MoveTowards(_vault, vaults ? 1f : 0f, dt / (vaults ? 0.15f : 0.35f));

        _device!.SetActive(_poses.DeviceVisible && _lowered < OutOfView);
        if (_device.activeSelf && _weather != null)
        {
            if (_warmFrames > 0 && --_warmFrames == 0) _weather.Warm(false);
            _weather.Update(_device.transform.position, _device.transform.rotation, dt);
        }
        UpdatePress(dt);
        UpdateScreen(dt);
        if (Time.time >= _nextReport)
        {
            _nextReport = Time.time + 10f;
            Plugin.Logger.LogInfo($"{mode}, {_poses.Phase}, map visible {_mapShown && PdaMap.IsVisible}, frame {Time.smoothDeltaTime * 1000f:F1} ms, " +
                $"placed after the {(_cameraLast ? "camera" : "player")}, camera moved {_eyeMoved * 100f:F2} cm later, " +
                $"gun came to {(_clearance.Reach > 9f ? "-" : _clearance.Reach.ToString("F3"))}, tablet moved {_clear:F3}, " +
                $"left hand off by up to {_missed * 100f:F2} cm, arm pulled by up to {_pulled * 100f:F2} cm, sway up to {_swayMost * 100f:F2} cm, shoulders calmed by up to {_swung * 100f:F2} cm");
            _pulled = _missed = _swayMost = _swung = 0f;
            _eyeMoved = 0f;
        }
    }

    /// <summary>
    /// Key: out and away. With a modifier: change hands or tab. With both hands on the PDA, the arrows change tab and
    /// pick a task, Enter unfolds it, and the wheel zooms the map or scrolls the tasks.
    /// </summary>
    private void ReadKeys(PlayerContext now, bool needed)
    {
        Settings keys = Plugin.Settings;
        bool number = _numberKey;
        _numberKey = false;
        if ((number || Input.GetKeyDown(keys.Key.Value)) && !now.LongAction)
        {
            if (needed && _rules.Mode == PdaMode.Hidden) _item!.Look(true);
            if (needed && _rules.Mode == PdaMode.Hidden && !_item!.IsCarried)
            {
                _sounds.Refused();
                EFT.Communications.NotificationManager.DisplayWarningNotification("No PDA on you. Buy one from Prapor and carry it in a special slot, a pocket or the rig. To play without the item: F12, Realism, PDA type: Original", EFT.Communications.ENotificationDurationType.Long);
            }
            else if (!number && Input.GetKey(keys.HandsModifier.Value))
            {
                _rules.ToggleHands(now);
                if (_rules.Message.Length > 0) { _sounds.Refused(); _nextStatus = 0f; }
            }
            else if (!number && Input.GetKey(keys.TabModifier.Value))
            {
                if (IsDark) _power.Ask();
                else { RunPressed(); PressTab(PdaPages.After(_page, keys.Shows)); }
            }
            // One whole move at a time. Otherwise quick presses start it, and its sound, again and again.
            else if (Time.time >= _busyUntil || (_rules.Mode == PdaMode.Hidden ? _poses.Phase == PosePhase.Hidden && !_restoreWeapon : _poses.Phase == PosePhase.Holding))
            {
                _rules.ToggleDraw(now);
                _busyUntil = Time.time + 4.5f; // in case it gets stuck half way
            }
        }
        ReadLight();
        ReadTorch();
        NoteUse();
        if (ReadChange(now)) return;
        ReadMouse(now);
        if (IsDark)
        {
            // Nothing to scroll. It shows once more why.
            if (Input.GetKeyDown(keys.Left.Value) || Input.GetKeyDown(keys.Right.Value) || Input.GetKeyDown(keys.Up.Value) || Input.GetKeyDown(keys.Down.Value) || Input.GetKeyDown(keys.Select.Value) || UsesMouse && Input.GetMouseButtonDown(0)) _power.Ask();
            return;
        }
        if (ReadCamera(now)) return;
        if (_screen == null || now.LongAction || !BothHandsReady) return;

        int turn = (Input.GetKeyDown(keys.Right.Value) ? 1 : 0) - (Input.GetKeyDown(keys.Left.Value) ? 1 : 0);
        if (turn != 0) RunPressed(); // what the last press did decides what this one means
        if (_page == PdaPage.Tasks && _screen.Tasks.IsFiltering)
        {
            int by = turn;
            if (turn != 0) Press(turn > 0 ? PadKey.Right : PadKey.Left, () => { if (_screen!.Tasks.PickFilter(by)) _sounds.Scroll(); });
            turn = 0;
        }
        if (_page == PdaPage.Settings && _screen.Options.IsChanging)
        {
            // Left and right belong to the picked line until the select key ends it.
            int by = turn, way = (Input.GetKey(keys.Right.Value) ? 1 : 0) - (Input.GetKey(keys.Left.Value) ? 1 : 0);
            if (turn != 0) Press(turn > 0 ? PadKey.Right : PadKey.Left, () => { _nextStep = Time.time + 0.38f; Change(by); });
            else if (way != 0 && _thumb.IsDown && _thumb.Key == (way > 0 ? PadKey.Right : PadKey.Left) && Time.time >= _nextStep)
            {
                _nextStep = Time.time + 0.16f;
                Change(way);
            }
            turn = 0;
        }
        PdaPage beside = PdaPages.Beside(_page, turn, keys.Shows);
        if (beside != _page) { PressTab(beside, turn < 0); return; }

        float wheel = Input.mouseScrollDelta.y * (keys.InvertScroll.Value ? -1f : 1f);
        if (wheel != 0f && _page switch
        {
            PdaPage.Map => _mapShown && ZoomMap(wheel), PdaPage.Tasks => _screen.Tasks.Scroll(-wheel),
            PdaPage.Notices => _screen.Notices.Scroll(-wheel), PdaPage.Settings => UsesMouse ? _screen.Options.Scroll(-wheel) : _screen.Options.Move(wheel > 0f ? -1 : 1), _ => _screen.Stats.Scroll(-wheel),
        })
        {
            _sounds.Scroll();
            if (!_thumb.IsOnItsWay && !IsHandAway) _thumb.Start(wheel > 0f ? PadKey.Up : PadKey.Down); // the thumb shows it, the page does not wait
        }
        if (_page == PdaPage.Map)
        {
            int level = (Input.GetKeyDown(keys.FloorUp.Value) ? 1 : 0) - (Input.GetKeyDown(keys.FloorDown.Value) ? 1 : 0);
            if (level != 0 && _mapShown) Press(level > 0 ? PadKey.Up : PadKey.Down, () => ChangeLevel(level));
            else if (SelectPressed(keys) && PdaMap.IsMoved) Press(PadKey.Ok, () => { if (_page == PdaPage.Map && PdaMap.Follow()) _contentMoves = 3; });
            return;
        }

        int step = (Input.GetKey(keys.Down.Value) ? 1 : 0) - (Input.GetKey(keys.Up.Value) ? 1 : 0);
        bool pressed = Input.GetKeyDown(keys.Down.Value) || Input.GetKeyDown(keys.Up.Value);
        if (step != 0 && pressed) Press(step > 0 ? PadKey.Down : PadKey.Up, () => { _nextStep = Time.time + 0.38f; Go(step); });
        else if (step != 0 && _thumb.IsDown && _thumb.Key == (step > 0 ? PadKey.Down : PadKey.Up) && Time.time >= _nextStep)
        {
            _nextStep = Time.time + 0.11f; // held down: keeps going
            Go(step);
        }
        if (SelectPressed(keys)
            && _page is (PdaPage.Tasks or PdaPage.Settings)) Press(PadKey.Ok, () =>
            {
                if (_page == PdaPage.Settings) _screen!.Options.Press();
                else if (_page != PdaPage.Tasks || !_screen!.Tasks.Toggle()) return;
                _sounds.Tab();
            });

        void Change(int by) { if (_screen!.Options.Change(by)) _sounds.Scroll(); }

        void Go(int by)
        {
            if (_page switch { PdaPage.Tasks => _screen!.Tasks.Move(by), PdaPage.Notices => _screen!.Notices.Scroll(by), PdaPage.Settings => _screen!.Options.Move(by), _ => _screen!.Stats.Scroll(by) }) _sounds.Scroll();
        }
    }

    private bool _dragging;
    private float _looksUntil, _sensitivity = 0.5f;
    private (float X, float Y)? _leans; // where the thumb leans while the pointer moves

    /// <summary>The mouse buttons belong to the PDA: with the pointer switched on, from the moment both hands hold it until it goes down.</summary>
    /// <remarks>Not while the game shows its own mouse for a menu, and not while the PDA is out of view because the hands do something else.</remarks>
    internal bool HasButtons => (Plugin.Settings.UsesPointer.Value || _lens.IsOpen) && _screen != null && _rules.Mode == PdaMode.TwoHanded && _poses.Phase == PosePhase.Holding
        && _lowered < OutOfView && _vault <= 0f && !_resting && !IsTurning && !Cursor.visible && !GamePlayerOwner.IgnoreInput;

    /// <summary>The body does not turn with the mouse. The head still can, with the game's free look key.</summary>
    internal bool KeepsView => HasButtons && !_lens.IsOpen && !Input.GetKey(Plugin.Settings.Look.Value);

    /// <summary>The mouse moves the pointer.</summary>
    private bool UsesMouse => KeepsView && Time.time >= _looksUntil;

    /// <summary>The game's free look key is held and the mouse moves: the pointer waits.</summary>
    internal void LooksFreely() => _looksUntil = Time.time + 0.12f;

    private bool ZoomMap(float notches)
    {
        if (!UsesMouse) return PdaMap.Zoom(notches);
        (float right, float up) = _screen!.OnMap;
        return PdaMap.Zoom(notches, right, up);
    }

    /// <summary>The pointer goes with the mouse at once. A click happens when the thumb is down on the pad. After JoelHauser's.</summary>
    private void ReadMouse(PlayerContext now)
    {
        if (_screen == null) return;
        ScreenPointer pointer = _screen.Pointer;
        bool uses = UsesMouse && !now.LongAction;
        if (_screen.Point(HasButtons && !IsDark && !_lens.IsOpen)) _contentMoves = 3;
        if (!uses)
        {
            _dragging = false;
            _leans = null;
            _nextSensitivity = 0f;
            pointer.Rest();
            return;
        }
        ReadSensitivity();
        float distance = _eye != null && _device != null ? Vector3.Distance(_eye.position, _device.transform.position) : 0f;
        float speed = ScreenPointer.PerAxis(_sensitivity, Mathf.Clamp(distance, 0.1f, 0.4f), PdaScreen.Unit * (_left?.Scale ?? 1f));
        pointer.Move(Input.GetAxisRaw("Mouse X") * speed, Input.GetAxisRaw("Mouse Y") * speed, Time.unscaledDeltaTime);
        bool moved = pointer.MovedX != 0f || pointer.MovedY != 0f;
        _leans = Mathf.Abs(pointer.LeanX) + Mathf.Abs(pointer.LeanY) > 0.05f ? (Mathf.Clamp(pointer.LeanX, -0.7f, 0.7f), Mathf.Clamp(pointer.LeanY, -0.7f, 0.7f)) : null;
        if (moved || Input.GetMouseButton(0)) _lastUse = Time.time;
        if (IsDark) return;
        if (_screen.Point(true)) _contentMoves = 3;

        if (Input.GetMouseButtonDown(0) && BothHandsReady)
        {
            RunPressed(); // what the last press did decides what is under the pointer
            _dragging = _page == PdaPage.Map && _screen.IsInPage;
            if (_screen.TabUnder() is { } tab) { if (tab != _page) PressTab(tab, tab < _page); }
            else if (_screen.IsInPage && _page is PdaPage.Tasks or PdaPage.Settings)
            {
                // What was pointed at counts, also when the mouse moves on before the thumb is down.
                (float x, float y, PdaPage page) = (pointer.X, _screen.PageY, _page);
                Press(PadKey.Ok, () =>
                {
                    if (_page != page || !(page == PdaPage.Tasks ? _screen!.Tasks.Click(x, y) : _screen!.Options.Click(x, y))) return;
                    _contentMoves = 3;
                    _sounds.Tab();
                });
            }
        }
        _dragging &= Input.GetMouseButton(0) && _page == PdaPage.Map && _mapShown;
        if (_dragging && moved && PdaMap.Pan(pointer.MovedX, -pointer.MovedY)) _contentMoves = 3;
    }

    private float _nextSensitivity;

    /// <summary>The pointer goes as fast as the player is used to from the game.</summary>
    private void ReadSensitivity()
    {
        if (Time.time < _nextSensitivity) return;
        _nextSensitivity = Time.time + 5f;
        try { if (Singleton<EFT.Settings.SettingsManager>.Instance?.Control?.Settings?.MouseSensitivity is { } setting) _sensitivity = setting.Value; }
        catch (Exception e) { Plugin.Logger.LogWarning($"Cannot read the game's mouse sensitivity, the pointer keeps {_sensitivity:F2}: {e.Message}"); _nextSensitivity = float.MaxValue; }
    }

    private static bool SelectPressed(Settings keys) => Input.GetKeyDown(keys.Select.Value) || keys.Select.Value == KeyCode.Return && Input.GetKeyDown(KeyCode.KeypadEnter);

    private void ChangeLevel(int by)
    {
        if (_page != PdaPage.Map || !_mapShown) return;
        MapLevel? level = PdaMap.ChangeLevel(by);
        if (level is not { Changed: true }) _sounds.Refused();
        Say(level?.Name ?? "Only one floor here");
        _contentMoves = 3;
    }

    /// <summary>Brightness, with one or two hands. It is written to the settings file once the key is let go.</summary>
    private void ReadLight()
    {
        Settings keys = Plugin.Settings;
        bool visible = _screen != null && IsOut && _poses.DeviceVisible;
        // On some keyboards + is a key of its own.
        bool plus = keys.Brighter.Value == KeyCode.Equals;
        bool up = Input.GetKey(keys.Brighter.Value) || plus && Input.GetKey(KeyCode.Plus), down = Input.GetKey(keys.Dimmer.Value);
        if (!visible || up == down)
        {
            if (_light is { } chosen) keys.Brightness.Value = chosen;
            _light = null;
            return;
        }
        bool pressed = Input.GetKeyDown(keys.Dimmer.Value) || Input.GetKeyDown(keys.Brighter.Value) || plus && Input.GetKeyDown(KeyCode.Plus);
        if (!pressed && (_light == null || Time.time < _nextLight)) return;
        _nextLight = Time.time + (pressed ? 0.38f : 0.11f);
        _lightShownUntil = Time.time + 1.5f;
        float before = _light ?? keys.Brightness.Value;
        _light = ScreenLight.Step(before, up ? 1 : -1);
        if (_light != before) _sounds.Scroll();
    }

    /// <summary>Hands that do something do not play around.</summary>
    private void NoteUse()
    {
        Settings k = Plugin.Settings;
        if (Input.GetKey(k.Key.Value) || Input.GetKey(k.Left.Value) || Input.GetKey(k.Right.Value) || Input.GetKey(k.Up.Value) || Input.GetKey(k.Down.Value) || Input.GetKey(k.Select.Value)
            || Input.GetKey(k.ChangeBattery.Value) || Input.GetKey(k.LookOver.Value) || Input.mouseScrollDelta.y != 0f) _lastUse = Time.time;
    }

    private bool BothHandsReady => _rules.Mode == PdaMode.TwoHanded && _poses.Phase == PosePhase.Holding && (_rightHand >= 1f || _resting) && _vault <= 0f && _reaching.Free <= 0f && !IsTurning;

    /// <summary>The keys for the battery and for looking at the back. True: no other key counts now.</summary>
    private bool ReadChange(PlayerContext now)
    {
        Settings keys = Plugin.Settings;
        bool battery = Input.GetKeyDown(keys.ChangeBattery.Value), look = Input.GetKeyDown(keys.LookOver.Value);
        if (_change.IsOn) return true;
        if (_look.IsOn)
        {
            if (!_look.IsEnding && (battery || look || Input.GetKeyDown(keys.Left.Value) || Input.GetKeyDown(keys.Right.Value)
                || Input.GetKeyDown(keys.Up.Value) || Input.GetKeyDown(keys.Down.Value) || Input.GetKeyDown(keys.Select.Value)))
            {
                _look.End(1f);
                _sounds.Change(ChangeCue.TurnBack);
            }
            return true;
        }
        // Both of these need the right hand, so they wait until it is back.
        if (IsHandAway && (battery || look)) _afterRest = battery ? keys.ChangeBattery.Value : keys.LookOver.Value;
        if (IsHandAway && _afterRest != KeyCode.None) return true;
        battery |= _afterRest != KeyCode.None && _afterRest == keys.ChangeBattery.Value;
        look |= _afterRest != KeyCode.None && _afterRest == keys.LookOver.Value;
        _afterRest = KeyCode.None;
        // Not while the thumb is on a button. With one hand the key belongs to the handgun.
        if (!(battery || look) || now.LongAction || !BothHandsReady || _thumb.IsOnItsWay || _thumb.IsDown || _power.Press > 0f || _hands!.IsReaching || _hands.IsVaulting) return false;
        if (battery && CarriedPda.NeedsBatteries)
        {
            if (_item!.BestAtHand() is { } best)
            {
                _fresh = best.Item;
                _change.Start(_item.ShapeInside, best.Shape);
                Plugin.Logger.LogInfo($"Battery change: {_change.Old?.ToString() ?? "nothing"} out, {best.Shape} in, {_change.Seconds:F1} s");
                return true;
            }
            _sounds.Refused();
            EFT.Communications.NotificationManager.DisplayWarningNotification(_item.Source == PowerSource.Charged
                ? "No fuller battery in your pockets or rig" : "No charged battery in your pockets or rig", EFT.Communications.ENotificationDurationType.Default);
            return true;
        }
        if (!look) return false;
        _look.Start();
        return true;
    }

    /// <summary>In rain and snow the right hand wipes the glass, when it is hard to read and the player only looks.</summary>
    private void UpdateWipe(float dt, bool atEase)
    {
        if (_wipe.IsOn)
        {
            if (!atEase && !_wipeBroken) { _wipeBroken = true; _sounds.Stop(); }
            if (_wipeBroken) { _wipe.Interrupt(dt); return; }
            _wipe.Update(dt);
            if (_wipe.Wiped is { } glove) { _weather?.Wipe(glove); _lastWipe = Time.time; }
            return;
        }
        if (_weather is not { } weather || !Plugin.Settings.Wipe.Value || !atEase || _lens.IsOpen || !WipeMotion.IsDue(weather.Cover, Time.time - _lastUse, Time.time - _lastWipe, weather.IsBad)) return;
        if (!BothHandsReady || IsHandAway || IsDark || !_rules.Visible || _oneHand > 0f || _thumb.IsOnItsWay || _thumb.IsDown || _power.Press > 0f || _hands!.IsReaching || _hands.IsVaulting || _player!.IsSprintEnabled) return;
        _wipe.Start(weather.Cover);
        _sounds.Wipe(_wipe, Plugin.Settings.Speed.Value);
        Plugin.Logger.LogInfo($"Wiping {(weather.IsSnow ? "snow" : "rain")} off the screen ({_wipe.Style}), {weather.Cover:P0} covered");
    }

    /// <summary>Goes on with a battery change or a look at the back, or ends it when the hands are needed or the player is hit.</summary>
    private void UpdateChange(PlayerContext now, PdaMode mode)
    {
        if (!IsTurning) return;
        float health = _player!.HealthController.GetBodyPartHealth(EBodyPart.Common, false).Current, lost = _health - health;
        bool first = _health <= 0f;
        _health = health;
        // Bleeding and hunger take less than this at once.
        string why = mode != PdaMode.TwoHanded ? "the PDA goes away" : now.LongAction || _hands!.IsVaulting || _hands.IsReaching ? "the hands are needed" : !first && lost >= 3f ? $"hit, {lost:F0} health" : "";
        if (why.Length > 0)
        {
            if (_change.IsOn && !_change.IsEnding) Plugin.Logger.LogInfo($"Battery change interrupted: {why}");
            float hurry = why[0] == 'h' ? 2.5f : 8f;
            _change.End(hurry);
            _look.End(hurry);
        }
        if (_look.Step(Time.deltaTime) is { } heard) _sounds.Change(heard);
        bool swaps = _change.Step(Time.deltaTime);
        foreach ((float _, ChangeCue cue) in _change.Heard) _sounds.Change(cue);
        if (swaps)
        {
            bool done = false;
            try { done = _fresh != null && _item!.PutIn(_fresh, _change.Refuse); }
            catch (Exception e) { Plugin.Logger.LogError($"Battery change failed, the old one stays: {e}"); }
            if (!done)
            {
                _change.Refuse();
                _sounds.Refused();
            }
        }
        if (IsTurning) return;
        _fresh = null;
        _health = 0f;
    }

    /// <summary>There is no page on the screen: no power, or it is still starting.</summary>
    private bool IsDark => CarriedPda.NeedsBatteries && _power.Shows != ScreenShows.Page;

    private bool IsOut => _device != null && _poses.Phase != PosePhase.Hidden;

    /// <summary>
    /// The player asked for an item in the hands. Healing waits until the PDA is on the belt; for everything else the
    /// PDA starts to go away now instead of when the item is already there. False: not yet.
    /// </summary>
    internal bool MayTake(Player player, Item? item, Action start)
    {
        if (_startsNow || _player == null || player.Pointer != _player.Pointer || item == null) return true;
        _waiting = null; // whatever waited, the player wants something else now
        if (!IsOut || Hands.IsHandgun(item)) return true;

        bool heals = item.TryCast<Meds>() != null || item.TryCast<FoodDrink>() != null;
        Plugin.Logger.LogInfo($"PDA makes way for {(heals ? "healing or food" : "another item")}");
        if (_rules.Mode != PdaMode.Hidden) { _rules.Reset(); _hurried = true; }
        else { _haste = Hurry; EndClosing(); _poses.PutAway(Hurry); }
        _noRestoreBefore = Time.time + 2f; // the item needs a moment to arrive in the hands
        if (!heals || !_poses.DeviceVisible) return true;
        Wait(start, false);
        return false;
    }

    /// <summary>A reload is about to start, or a check that takes both hands. With the PDA in the left hand it has to go down first. False: not yet.</summary>
    internal bool MayUseBothHands(Player.FirearmController gun, string why, Action start)
    {
        if (_startsNow || !IsOut || !_poses.DeviceVisible || _hands == null || !_hands.IsHolding(gun) || _lowered >= OutOfView) return true;
        Plugin.Logger.LogInfo($"PDA goes down for {why}");
        Hands hands = _hands;
        Wait(() => { if (hands.IsHolding(gun)) start(); }, _rules.Mode == PdaMode.OneHanded);
        return false;
    }

    private float _lowerFor;

    private void Wait(Action start, bool forLowering)
    {
        _waiting = start;
        _waitsForLowering = forLowering;
        _waitUntil = Time.time + 1.5f;
        _lowerFor = 0.3f;
    }

    /// <summary>Starts what was held back, once the hand is free or after a while in any case.</summary>
    private void StartWaiting()
    {
        if (_waiting == null) return;
        bool free = !IsOut || !_poses.DeviceVisible || (_waitsForLowering && _lowered >= OutOfView);
        if (!free && Time.time < _waitUntil) return;
        Action start = _waiting;
        _waiting = null;
        if (_waitsForLowering) _lowerUntil = Time.time + _lowerFor;
        else _noRestoreBefore = Time.time + 2f;
        _startsNow = true;
        try { start(); }
        catch (Exception e) { Plugin.Logger.LogError($"Starting the held back action failed: {e}"); }
        finally { _startsNow = false; }
    }

    /// <summary>The right thumb presses the arrow; the page changes when it gets there.</summary>
    private void PressTab(PdaPage page, bool left = false)
    {
        if (BothHandsReady) Press(left ? PadKey.Left : PadKey.Right, () =>
        {
            CloseCamera("another page");
            _page = page;
            _tasks.Refresh();
            _screen!.Show(_page);
            _contentMoves = 3;
            _sounds.Tab();
        });
        else if (_rules.Mode == PdaMode.OneHanded) _sounds.Refused();
    }

    /// <summary>Sends the right thumb to a key. What the key does happens when it is down.</summary>
    private void Press(PadKey key, Action does)
    {
        // Quicker than the thumb: what the last key does is not lost.
        RunPressed();
        if (IsHandAway) { does(); return; } // the thumb is away, and nobody should wait for it
        _whenPressed = does;
        _thumb.Start(key);
    }

    private void RunPressed()
    {
        Action? does = _whenPressed;
        _whenPressed = null;
        does?.Invoke();
    }

    private void LiftThumb()
    {
        _whenPressed = null;
        _thumb.Cancel();
    }

    private void UpdatePress(float dt)
    {
        if (_rightHand <= 0f) { _whenPressed = null; _thumb.Reset(); }
        else if (!BothHandsReady || IsHandAway) LiftThumb();
        _thumb.Stroll(!BothHandsReady || IsHandAway ? null : _leans ?? _idle.Strolls);
        Settings keys = Plugin.Settings;
        KeyCode held = _thumb.Key switch
        {
            PadKey.Up => keys.Up.Value, PadKey.Down => keys.Down.Value, PadKey.Left => keys.Left.Value, PadKey.Right => keys.Right.Value, _ => keys.Select.Value,
        };
        if (_thumb.Update(dt, _thumb.IsDown && Input.GetKey(held)))
        {
            // The middle takes the firmest press.
            _feel.Press(0.8f + 0.2f * _thumb.X, _thumb.Y, 1f - 0.2f * Mathf.Clamp01(_thumb.X * _thumb.X + _thumb.Y * _thumb.Y));
            _sounds.Click();
            RunPressed();
        }
        _feel.Update(dt);
        _model.Press(_thumb, ArmPoser.PowerDepth(_power.Press), !CarriedPda.NeedsBatteries || _power.Uses);
    }

    /// <summary>The game read a number key with the PDA on it.</summary>
    internal void AskByNumberKey(Player player)
    {
        if (_player != null && player.Pointer == _player.Pointer) _numberKey = true;
    }

    /// <summary>True while the wheel belongs to the PDA, so it does not also change the walking speed.</summary>
    internal bool UsesWheel => IsOut && _rules.Mode == PdaMode.TwoHanded;

    private void UpdateScreen(float dt)
    {
        ShowMap();
        KeepPageShown();
        _model.Paint(Plugin.Settings.Case.Value);
        if (_screen!.UseLook(Plugin.Settings)) _contentMoves = 3;
        if (_rules.Mode != PdaMode.TwoHanded || _poses.Phase != PosePhase.Holding) { _screen.Options.Leave(); _screen.Tasks.Leave(); }
        _screen.Tasks.Filter(Plugin.Settings.ShownTasks);
        if (Camera.main is { } camera && camera != null) _room.Update(camera, dt);
        if (UpdatePower(dt)) _contentMoves = 3;
        if (_tasks.Step(_player!, _page == PdaPage.Tasks) is { } tasks) _screen!.Tasks.SetTasks(tasks, _player!.Location);
        bool moving = false;
        switch (_page)
        {
            case PdaPage.Map: moving = _mapShown && PdaMap.Update(dt); break;
            case PdaPage.Tasks:
                _screen!.Tasks.Update(dt);
                moving = _screen.Tasks.IsMoving;
                break;
            case PdaPage.Notices:
                _screen!.Notices.Update(_watch!.Notices.All, _watch.Seconds, dt);
                moving = _screen.Notices.IsMoving;
                if (_poses.Phase == PosePhase.Holding) _watch.Notices.MarkRead();
                break;
            case PdaPage.Stats: moving = _screen!.Stats.Update(_stats!.Page, _player!, dt); break;
            case PdaPage.Settings: moving = _screen!.Options.Update(dt); break;
        }
        if (_page != PdaPage.Stats) _screen!.Stats.Pause();
        _screen!.MarkUnread(_watch!.Notices.Unread > 0);
        float light = _light ?? Plugin.Settings.Brightness.Value;
        moving |= _screen!.SetLight(light);
        if (moving) _contentMoves = 3;
        else if (_contentMoves > 0) _contentMoves--;
        _screen!.UpdateFoot(_rules.Message, Time.time < _lightShownUntil ? ScreenLight.Text(light) : Time.time < _noteUntil ? _note : Time.time < _lowUntil ? _lowText : "", _rules.Mode == PdaMode.TwoHanded, Traders.Place(_player!.Location), _mapShown ? PdaMap.ZoomLevel : null);
        if (Time.time < _nextStatus) return;
        _nextStatus = Time.time + 1f;
        // Maps have see-through parts, so nothing may stay behind them.
        _screen!.SetNotice(PdaMap.Notice(_mapShown));
        string clock = "", left = "";
        bool late = false;
        try { clock = Singleton<GameWorld>.Instance.GameDateTime.Calculate().ToString("HH:mm"); }
        catch (Exception) { /* Some maps have no clock. */ }
        try
        {
            if (Singleton<AbstractGame>.Instance?.GameTimer is { } timer && GameTimerExtension.EscapeTimeSeconds(timer) is > 0f and < 36000f and var seconds)
            {
                left = $"{(int)seconds / 60:00}:{(int)seconds % 60:00}";
                late = seconds < 300f;
            }
        }
        catch (Exception) { /* The hideout has no raid time. */ }
        _screen.SetTimes(left, late, clock);
    }

    /// <summary>The power button, the battery and its warnings. True when the picture changed.</summary>
    private bool UpdatePower(float dt)
    {
        bool needed = CarriedPda.NeedsBatteries;
        CarriedPda item = _item!;
        if (needed)
        {
            string? battery = item.BatteryId;
            if (battery != null && _poweredBy != null && battery != _poweredBy) _power.Restart();
            if (battery != null) _poweredBy = battery;
            bool inReach = !IsTurning && _poses.DeviceVisible && _lowered <= 0f && _vault <= 0f && _reaching.Free <= 0f
                && (_poses.Phase == PosePhase.Holding || _poses.Phase == PosePhase.Drawing && _poses.Current.Belt < 0.15f);
            bool charged = item.Source == PowerSource.Charged && !_change.IsOut;
            if (_power.Step(Mathf.Min(dt, 0.034f), inReach, charged, Plugin.Settings.StartScreen.Value ? Plugin.Settings.StartTime.Value : 0f))
            {
                if (_power.IsSwitchingOff) _sounds.PowerOff(); else if (charged) _sounds.PowerOn(); else _sounds.Refused();
                _feel.Press(-0.9f, 0f, 1.1f);
                Plugin.Logger.LogInfo($"Power button: {_power.Shows}, battery {item.Source} {item.Percent}%");
            }
            if (_power.Uses)
            {
                // What happens in the hideout is not saved, so nothing is used up there.
                if (_poses.DeviceVisible && _player!.TryCast<HideoutPlayer>() == null) item.Use(dt);
                if (_low.Step(item.Percent) is > 0 and var limit)
                {
                    _lowText = limit == LowBattery.Nearly ? $"Battery almost empty: {item.Percent}%" : $"Battery low: {item.Percent}%";
                    _lowUntil = Time.time + 5f;
                    _sounds.Refused();
                }
            }
        }
        else _power.Off();
        bool blinks = Time.time < _lowUntil && (int)(Time.time * 3f) % 2 == 1;
        return _screen!.ShowPower(needed, _power, item.Source, item.Percent, blinks);
    }

    /// <summary>A tab can be switched off in the settings while it is open.</summary>
    private void KeepPageShown()
    {
        _screen!.LayTabs();
        if (Plugin.Settings.Shows(_page)) return;
        _page = PdaPage.Map;
        _screen.Show(_page);
        _contentMoves = 3;
    }

    private void Close(bool hurry)
    {
        float speed = _haste = hurry ? Hurry : 1f;
        _restoreWeapon = true;
        _restoreUntil = Time.time + 6f;
        if (CarriedPda.IsNeeded) _item?.Report("when put away");
        if (_poses.Phase is not (PosePhase.Drawing or PosePhase.Holding)) return;
        // Calm: the thumb switches it off first. In a hurry nobody does that.
        if (!hurry && CarriedPda.NeedsBatteries && _power.Uses && _poses.Phase == PosePhase.Holding && _lowered <= 0f && _vault <= 0f && _reaching.Free <= 0f && !IsTurning)
        {
            _power.SwitchOff();
            _closing = true;
            _closeUntil = Time.time + 0.7f;
            return;
        }
        Leave(speed);
    }

    private void EndClosing()
    {
        if (!_closing) return;
        _closing = false;
        _power.Off();
    }

    /// <summary>The thumb is done with the button, or something else came in between.</summary>
    private void UpdateClosing(PlayerContext now, PdaMode mode)
    {
        if (!_closing) return;
        if (mode != PdaMode.Hidden || _poses.Phase != PosePhase.Holding) { EndClosing(); return; } // wanted again
        bool hurry = now.HoldingOtherItem || _hands!.IsClimbing;
        if (hurry) _haste = Hurry;
        if (!hurry && _power.IsSwitchingOff && Time.time < _closeUntil) return;
        _closing = false;
        Leave(_haste);
    }

    private void Leave(float speed)
    {
        if (_poses.DeviceVisible) _sounds.PutAway(speed, !CarriedPda.NeedsBatteries || _power.Uses); else _sounds.CancelReach();
        _power.Off();
        // Already out of view, for a container for example: it must not come up again only to go to the belt.
        if (_lowered >= OutOfView) Remove(); else _poses.PutAway(speed);
    }

    private void TakeOut()
    {
        if (_left == null)
        {
            EndWarming();
            _slowest = _frames = _frameTime = 0f;
            if (_device == null || _screen is not { Exists: true }) { Discard(); BuildDevice(); }
            _left = new ArmPoser(_player!, true);
            _right = new ArmPoser(_player!, false);
            _left.PutInHand(_device!.transform);
            _screen!.Run(true);
            _measured = "";
            _oneHand = _aim = _rightHand = _lowered = _vault = _side = 0f;
            _reaching.Reset();
            _carries = false;
            _inRightHand = false;
            _gunCalm = _gunReady = 0f;
            if (_rules.Mode == PdaMode.OneHanded) _oneHand = 1f; // straight from the belt to the side, not past the gun
            _followedView = Quaternion.identity;
            _nextMapTry = _nextReport = _nextStatus = 0f;
            _whenPressed = null;
            _thumb.Reset();
            _follow = Vector3.zero;
            _gunMiddle = RestWrist;
            _sway = _swaySpeed = Vector3.zero;
            _body.Reset();
            _idle.Reset();
            _trail.Reset();
            _feel.Reset();
            _resting = false;
            _wipe.Reset();
            _wipeBroken = false;
            _afterRest = KeyCode.None;
            _lastUse = Time.time;
            _eyeHeight = float.NaN;
            _turn = _sprint = _clear = _carry = _carrySpeed = 0f;
            _clearance.Reset();
            KeepPageShown();
            _screen!.Show(_page);
            _tasks.Refresh();
        }
        _haste = 1f;
        bool beep = !CarriedPda.NeedsBatteries; // otherwise it comes with the power button
        if (_poses.DeviceVisible) _sounds.Return(beep); else _sounds.Draw(beep);
        _poses.Draw();
    }

    private void ShowMap()
    {
        if (!_mapShown && PdaMap.Exists && Time.time >= _nextMapTry)
        {
            _nextMapTry = Time.time + 1f;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            _mapShown = PdaMap.TryShow(_screen!.Host);
            Plugin.Logger.LogInfo($"{PdaMap.Current} accepted the PDA screen: {_mapShown}, {watch.Elapsed.TotalMilliseconds:F1} ms");
            _nextLayerPass = 0f;
        }
        if (_mapShown && Time.time >= _nextLayerPass)
        {
            _nextLayerPass = Time.time + 0.5f;
            _screen!.ShowNewParts();
        }
    }

    /// <summary>Called right after the game has posed the main player's body.</summary>
    internal void AfterPlayerPosed(Player player)
    {
        if (_player == null || player.Pointer != _player.Pointer) return;
        _playerFrame = Time.frameCount;
        if (!_cameraLast || _cameraFrame < Time.frameCount - 2) Place();
    }

    /// <summary>
    /// Called right after the game has moved the camera. When that is after the body, only now is the view final.
    /// Placing the PDA earlier leaves it one frame behind: up to 8 cm while running, and different every frame.
    /// </summary>
    internal void AfterCameraMoved()
    {
        _cameraFrame = Time.frameCount;
        _cameraLast = _playerFrame == Time.frameCount;
        if (_cameraLast) Place();
    }

    private void Place()
    {
        if (_player == null || _device == null || _left == null || _posedFrame == Time.frameCount) return;
        _posedFrame = Time.frameCount;

        try
        {
            PlaceDeviceAndArms();
            if (_weather != null && _device.activeSelf) LightingMods.Unmark(_weather.Glowing);
            else LightingMods.Leave();
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Posing failed, putting the PDA away: {e}");
            Fail();
        }
    }

    private void PlaceDeviceAndArms()
    {
        Camera? camera = Camera.main;
        if (camera == null) return;
        Transform eye = _eye = camera.transform;
        _eyeWhenPosed = eye.position;
        float beside = Mathf.SmoothStep(0f, 1f, _oneHand), one = beside * (1f - _poses.Current.Belt), aim = Mathf.SmoothStep(0f, 1f, _aim);
        Pose now = _poses.Current, place = Pose.Lerp(PdaPoses.OneHand, PdaPoses.Aim, aim);
        Pose pose = Pose.Lerp(Pose.Lerp(now, place with { Weight = now.Weight }, one),
            Pose.Lerp(now, SidePath.At(now, PdaPoses.Hold, PdaPoses.Belt, place), beside), _side);
        aim *= one;
        ChangeState? change = _change.IsOn ? _change.Now : null;
        // The battery change was made for another hold, a little higher and closer.
        float open = (change?.Open ?? 0f) * (1f - pose.Belt);
        if (open > 0f) pose = Pose.Lerp(pose, PdaPoses.ChangeHold with { Weight = pose.Weight, Grip = pose.Grip, Belt = pose.Belt, HandAngle = pose.HandAngle }, open);

        // Everything is in the size of the game's arms, which are smaller than real ones.
        float scale = _left!.Scale, dt = Time.deltaTime;
        // Nearer or farther along the line of sight, so it keeps its place in the picture. The belt and the crossed arms stay.
        float distance = Mathf.Lerp(1f, Plugin.Settings.Distance.Value, (1f - aim) * (1f - pose.Belt) * (1f - open));
        Vector3 offset = new Vector3(pose.X, pose.Y, pose.Z) * distance;
        offset.y += GunClearance.HalfHeight * (1f - distance); // its lower edge stays where it is, or the picture would cut it off
        float swaying = Plugin.Settings.Sway.Value;
        Vector3 wrist = Quaternion.Inverse(eye.rotation) * (_right!.Palm.position - eye.position) / scale;

        // Weight: the hands trail a little when the view turns, breathe, and move with the gun hand's steps.
        Quaternion hand = Quaternion.Inverse(eye.rotation) * _right.Palm.rotation;
        if (_followedView == Quaternion.identity) { _followedView = _lastView = eye.rotation; _steadyWrist = RestWrist; _steadyHand = hand; }
        _followedView = Quaternion.RotateTowards(eye.rotation, _followedView, ViewLag.Step(Quaternion.Angle(eye.rotation, _followedView), dt));
        Quaternion turned = Quaternion.Inverse(_lastView) * eye.rotation;
        if (turned.w < 0f) turned = new Quaternion(-turned.x, -turned.y, -turned.z, -turned.w);
        float perSecond = dt > 0.0001f && turned.w > 0.9f ? 2f * Mathf.Rad2Deg / dt : 0f; // more than that is not a turn, but being moved
        // One hand has all of the weight: it comes along later, and swings on when the turn ends.
        if (perSecond > 0f) _trail.Update(turned.y * perSecond, turned.x * perSecond, dt); else if (dt > 0.0001f) _trail.Reset();
        float trails = Mathf.Min(1f, swaying);
        Quaternion followed = Quaternion.Slerp(Quaternion.Slerp(eye.rotation, _followedView, trails), eye.rotation * Quaternion.Euler(_trail.Pitch * trails, _trail.Yaw * trails, 0f), beside);

        // Learn where the gun hand rests, but only while the view is calm: a turn swings the gun far to the left.
        bool calm = Quaternion.Angle(_lastView, eye.rotation) < 12f * dt && _oneHand >= 1f && _aim <= 0f && _sprint <= 0f;
        _lastView = eye.rotation;
        if (calm)
        {
            float learn = 1f - Mathf.Exp(-2.5f * dt);
            _steadyWrist = RestWrist + Vector3.ClampMagnitude(Vector3.Lerp(_steadyWrist, wrist, learn) - RestWrist, 0.05f);
            _steadyHand = Quaternion.Slerp(_steadyHand, hand, learn);
        }

        // While the gun is drawn or reloaded it swings all over the view, and the tablet must not swing along.
        bool rests = _oneHand >= 1f && _lowered <= 0f && _poses.Phase == PosePhase.Holding;
        if (!rests) _gunCalm = 0f;
        else if (_gunCalm < 0.25f) _gunCalm = Vector3.Distance(wrist, RestWrist) < 0.06f ? _gunCalm + dt : 0f;
        _gunReady = Mathf.MoveTowards(_gunReady, _gunCalm >= 0.25f ? 1f : 0f, dt / 0.30f);

        // Steps move the tablet a little with the gun. When the gun swings towards the tablet, both arms swing
        // together: the tablet keeps its place next to the gun, so the gun cannot cut into it.
        Vector3 moved = wrist - _steadyWrist;
        Vector3 follow = Vector3.ClampMagnitude(moved, 0.02f) * 0.6f;
        if (moved.x < 0f) follow.x = Mathf.Max(moved.x, -0.22f);
        // Sprinting pumps the gun hand up and down in front of the body: nothing to follow, only to stay clear of.
        bool sprinting = _player!.IsSprintEnabled;
        _sprint = Mathf.MoveTowards(_sprint, sprinting ? 1f : 0f, dt / (sprinting ? 0.26f : 0.50f));
        float run = Mathf.SmoothStep(0f, 1f, _sprint), swing = one * (1f - aim) * (1f - run) * _gunReady;
        float turn = Mathf.Clamp(Mathf.DeltaAngle(0f, (hand * Quaternion.Inverse(_steadyHand)).eulerAngles.y), -25f, 0f);
        // Quick to make room for the gun, slow to come back, and never in one jump.
        _follow = Vector3.Lerp(_follow, follow, 1f - Mathf.Exp((follow.x < _follow.x ? -24f : -7f) * dt));
        _turn = Mathf.Lerp(_turn, turn, 1f - Mathf.Exp((turn < _turn ? -24f : -7f) * dt));
        Quaternion swung = Quaternion.Euler(0f, _turn * swing, 0f);
        offset = _steadyWrist + swung * (offset - _steadyWrist) + _follow * swing;

        // Sprinting with the gun: the tablet goes lower and to the left, and further if this gun swings further.
        offset += PdaPoses.Sprint * (run * one * (1f - aim));
        // Carried low while sprinting, and up again afterwards. It eases in and out, however short the sprint is.
        bool low = sprinting && Plugin.Settings.LowerInSprint.Value && _poses.Phase == PosePhase.Holding && _lowered <= 0f && _thumb.IsIdle && !IsTurning;
        _carry = Mathf.SmoothDamp(_carry, low ? 1f : 0f, ref _carrySpeed, low ? 0.16f : 0.20f, 10f, Mathf.Max(dt, 0.0001f));
        float carry = _carry * (1f - aim) * (1f - pose.Belt);
        offset += Vector3.Lerp(PdaPoses.Carry, PdaPoses.CarryOneHand, beside) * carry;
        float flatter = Mathf.Lerp(PdaPoses.CarryPitch, PdaPoses.CarryPitchOneHand, beside) * carry;
        // From two hands to one and back it swings through a shallow arc, not along a straight line.
        float arc = 4f * beside * (1f - beside) * (1f - pose.Belt) * (_poses.Phase == PosePhase.Holding ? 1f : 0f);
        offset += new Vector3(0f, -0.030f, -0.008f) * arc;
        float clear = 0f;
        if (_sprint > 0f && _oneHand >= 1f) clear = _clearance.Shift(GunPoints(eye, scale), offset.x, offset.y, offset.z, dt);
        _clear = Mathf.Lerp(_clear, clear, 1f - Mathf.Exp((clear < _clear ? -9f : -4f) * dt));
        offset.x += _clear * run * one * (1f - aim);

        // Running sways the hand and the tablet together, in step with the gun arm. The arm moves in jerks, so the
        // tablet takes a small part of it, through a spring that cannot jump.
        _gunMiddle = Vector3.Lerp(_gunMiddle, wrist, 1f - Mathf.Exp(-1.8f * dt));
        Vector3 pump = Vector3.ClampMagnitude((wrist - _gunMiddle) * 0.22f, 0.022f) * (run * one * (1f - aim));
        _sway = Vector3.SmoothDamp(_sway, pump, ref _swaySpeed, 0.11f, 1f, Mathf.Max(dt, 0.0001f));
        // With both hands on the tablet there is no gun arm to follow, so it sways with the steps. Turning, jumping, landing and
        // breathing move it too, and so do hands that have nothing else to do. All of that is JoelHauser's.
        Vector3 velocity = _player.Velocity, going = Quaternion.Inverse(Quaternion.Euler(0f, eye.eulerAngles.y, 0f)) * velocity;
        float walk = Mathf.Clamp01(new Vector2(velocity.x, velocity.z).magnitude / 3.2f) * 0.75f;
        float effort = _poses.Phase == PosePhase.Holding && _oneHand <= 0f ? Mathf.Max(run, walk) : 0f;
        Vector3 other = Quaternion.Inverse(eye.rotation) * (_left.Palm.position - eye.position) / scale;
        float rise = dt > 0.0001f && !float.IsNaN(_eyeHeight) ? (eye.position.y - _eyeHeight) / dt : 0f, alone = 1f - 0.75f * beside; // beside the gun the trail does most of this
        _eyeHeight = eye.position.y;
        // How low it is carried in a sprint is a setting of its own, so nothing is said of that here.
        _body.Update(new CarryMotion.Body(turned.y * perSecond * alone, -turned.x * perSecond * alone, going.x, going.z, rise, effort, 0f, wrist.z - other.z), dt);
        bool works = _poses.Phase != PosePhase.Holding || _lowered > 0f || IsTurning || _wipe.IsOn || _reaching.Free > 0f || _vault > 0f || walk > 0.15f || run > 0f || aim > 0f;
        _idle.Update(dt, works || !Plugin.Settings.Idle.Value || swaying <= 0f, Time.time - _lastUse < 1.5f || _lens.IsOpen || IsDark || _power.Press > 0f || _waiting != null || _rules.Mode == PdaMode.Hidden, _oneHand <= 0f && _rightHand >= 1f || _resting);
        float heft = Heft * swaying * (1f - aim) * (1f - 0.6f * one) * (1f - pose.Belt) * (1f - 0.5f * (change?.Turn ?? _look.Now.HandAngle));
        Pose moves = Pose.Add(Pose.Add(default, _body.Now, heft), _idle.Now, heft);
        moves = Pose.Add(moves, _wipe.Give, 1f);
        Vector3 sway = _sway * swaying, moving = new(moves.X, moves.Y, moves.Z);
        _swayMost = Mathf.Max(_swayMost, (sway + moving).magnitude);
        offset += sway + moving;

        // Crossed arms: the PDA goes where the gun hand really is, so the wrists stay together.
        offset += Vector3.ClampMagnitude(wrist - new Vector3(PdaPoses.AimWristX, PdaPoses.AimWristY, PdaPoses.AimWristZ), 0.2f) * aim;
        float lowered = Mathf.SmoothStep(0f, 1f, _lowered / OutOfView), freed = Mathf.SmoothStep(0f, 1f, (_lowered - OutOfView) / (1f - OutOfView));
        offset.y -= 0.30f * lowered;
        // Vaulting with both hands on the tablet: the right hand takes it a little aside, the left one is free.
        float vault = Mathf.SmoothStep(0f, 1f, _vault);
        offset += new Vector3(0.05f, -0.07f, 0f) * vault;
        // Reaching for something in front: the tablet goes to the side of the hand that keeps it, and a little down, so that
        // the other hand and the thing can be seen.
        bool leftReaches = _reaching.Hand == Reaching.Left;
        float away = _reaching.Free, aside = leftReaches ? away : -away;
        float leftAway = leftReaches ? away : 0f, rightAway = leftReaches ? 0f : away;
        offset += new Vector3(0.095f * aside, -0.095f * away, 0f);
        (Vector3, Quaternion, float)? reach = null;
        if (away > 0f) { (Vector3 at, Quaternion lies) = ReachPlace(eye, scale, leftReaches); reach = (at, lies, _reaching.Grasp); }
        // The left forearm turns it over, as when looking at a watch. For a battery both hands do it, below the picture.
        Pose look = Pose.Lerp(default, change?.Look ?? _look.Now, 1f - pose.Belt);
        offset += new Vector3(look.X, look.Y, look.Z);
        bool toRight = _vault > 0f || leftAway > 0f;
        if (_inRightHand != toRight)
        {
            _inRightHand = !_inRightHand;
            (_inRightHand ? _right : _left).PutInHand(_device!.transform);
        }

        Quaternion view = Quaternion.Slerp(followed, eye.rotation, aim);
        Quaternion body = Quaternion.Euler(0f, eye.eulerAngles.y, 0f);
        Quaternion frame = Quaternion.Slerp(view, body, pose.Belt);
        // Looking down, the belt would be in view, and the tablet would appear there out of nothing.
        float back = BeltReach.Turn(BeltTop, Mathf.Asin(Mathf.Clamp(-eye.forward.y, -1f, 1f)) * Mathf.Rad2Deg, camera.fieldOfView) * pose.Belt;
        offset.x -= BeltReach.Aside(back);
        if (change is { Down: > 0f } hides)
        {
            Vector3 there = offset + new Vector3(BatteryChange.Under.X, BatteryChange.Under.Y, BatteryChange.Under.Z) * (1f - hides.Down);
            frame *= Quaternion.Euler(BatteryChange.GoesBack(new(there.x, there.y, there.z), System.Numerics.Quaternion.Identity, camera.fieldOfView) * BatteryChange.WentBack(hides.Down) * (1f - pose.Belt), 0f, 0f);
        }
        Quaternion around = frame * Quaternion.Euler(back, 0f, 0f);
        Vector3 position = eye.position + around * offset * scale;
        // The tablet gives a little under the thumb.
        float push = _thumb.Push * 0.5f * (1f + _thumb.Depth);
        position += frame * new Vector3(0f, 0f, 0.0014f * push + _feel.Push + 0.004f * (change?.Push ?? 0f));
        Quaternion rotation = around * swung * Quaternion.Euler(moves.Pitch, moves.Yaw, moves.Roll)
            * Quaternion.Euler(pose.Pitch + flatter + 5f * arc - sway.y * 130f + _feel.Pitch, pose.Yaw - 0.6f * push + _feel.Yaw + sway.x * 90f + 7f * aside, pose.Roll - 6f * aside + 5f * arc - sway.x * 130f);
        var over = new Vector3(look.Pitch, look.Yaw, look.Roll);
        if (over != Vector3.zero) rotation = around * swung * Quaternion.AngleAxis(over.magnitude, over.normalized) * Quaternion.Inverse(around * swung) * rotation;

        Vector3 elbow = Vector3.Lerp(new Vector3(-0.8f, -1f, -0.1f), new Vector3(-0.6f, -1f, 0.1f), aim);
        elbow = Vector3.Lerp(elbow, new Vector3(-1f, -0.2f, -0.6f), pose.Belt);
        // With both hands on the tablet, walking and running must not swing the elbows.
        _effort = Mathf.MoveTowards(_effort, Mathf.Clamp01(effort * 2.5f), dt / 0.25f);
        float rate = Mathf.Lerp(14f, 1.2f, _effort);
        _left.Steady(eye, 1f - one, rate, dt);
        _right.Steady(eye, 1f - one, rate, dt);
        float leftMiss = _left.Hold(position, rotation, pose.Grip * (1f - 0.55f * _idle.LeftLoose), pose.Weight * (1f - freed) * (1f - vault), frame, Vector3.Lerp(elbow, change != null ? PdaPoses.ChangeElbow : PdaPoses.BackElbow, look.HandAngle), _power.Press, away: leftAway, reach: reach, taps: _idle.Tapping), rightMiss = 0f;
        if (change is { } moment)
        {
            if (!_inRightHand) _left.PutOver(_device!.transform, moment.Turn);
        }
        else if (_changed)
        {
            (_inRightHand ? _right : _left).PutInHand(_device!.transform);
            _model.Close();
        }
        _changed = change != null;
        if (_lowered <= 0f && _vault <= 0f) { _missed = Mathf.Max(_missed, leftMiss); _pulled = Mathf.Max(_pulled, _left.Pulled); }
        _screen!.PlaceGlass(eye.right, _contentMoves > 0);
        ArmPoser.Carry? holds = null;
        if (_rightHand > 0f)
        {
            float sinking = HandJoin.Low(_rightHand);
            Vector3 lowElbow = Quaternion.Inverse(frame) * eye.rotation * SunkElbow;
            _swung = Mathf.Max(_swung, _left.Swung, _right.Swung);
            Transform held = _device!.transform;
            bool own = _inRightHand;
            Pose? glove = _wipe.IsOn ? _wipe.Now : null;
            if (glove is { } wipes) elbow = ArmPoser.WipingElbow(elbow, wipes.HandAngle);
            // While the right hand carries the tablet, the tablet follows the hand and not the other way round.
            rightMiss = _right.Hold(own ? position : held.position, change != null || own ? rotation : held.rotation, (glove?.Grip ?? HandJoin.Grip(_rightHand)) * (1f - 0.55f * _idle.RightLoose), HandJoin.Reach(_rightHand), frame, Vector3.Lerp(elbow, lowElbow, sinking), pad: _thumb, away: rightAway, reach: reach,
                join: _rightHand, low: (eye.position + eye.rotation * LowWrist * scale, eye.rotation * LowHand), glove: glove);
            _byWork = own ? 0f : Mathf.MoveTowards(_byWork, change != null ? 1f : 0f, dt / 0.25f);
            if (_byWork > 0f)
            {
                ChangeState working = change ?? default;
                holds = _right.Work(held, working, eye.position + frame * new Vector3(working.Arm.X, working.Arm.Y, working.Arm.Z) * scale, Mathf.SmoothStep(0f, 1f, _byWork) * HandJoin.Reach(_rightHand), frame, Vector3.Lerp(elbow, lowElbow, sinking),
                    new(eye.position + eye.rotation * LowWrist * scale, eye.rotation * LowHand, sinking));
            }
        }
        else
        {
            _byWork = 0f;
            _right.Release();
        }
        if (change is { } shown) _model.Show(shown, _change.Old, _change.New, holds); // what the hand holds is drawn from it
        UpdateCamera(eye, dt);
        UpdateTorch(eye, dt);

        // Once per hold: how close the hands came to where they should be.
        string hold = _poses.Phase != PosePhase.Holding ? "" : _aim >= 1f ? "aim" : _oneHand >= 1f && _aim <= 0f ? "one hand" : _rightHand >= 1f ? "two hands" : "";
        if (hold.Length == 0 || _measured.Contains(hold)) return;
        _measured += hold + ";";
        Plugin.Logger.LogInfo($"Pose {hold}: arm scale {_left.Palm.lossyScale.ToString("F3")}, left short by {leftMiss * 100f:F1} cm, " +
            $"right short by {rightMiss * 100f:F1} cm, right wrist {wrist.ToString("F3")}, fov {camera.fieldOfView:F0}");
    }

    /// <summary>The game starts with a door, a container, a body or a switch, or picks up an item. False: not yet.</summary>
    internal bool MayInteract(Player player, WorldInteractiveObject? thing, Action start)
    {
        if (_startsNow || _player == null || player.Pointer != _player.Pointer || !IsOut || !_poses.DeviceVisible || _hands == null) return true;
        bool container = thing != null && thing.TryCast<LootableContainer>() != null;
        if (container && thing!.DoorState == EDoorState.Open) return true; // it falls shut by itself after the search
        Transform? at = null;
        string name = thing != null ? "a door, container or switch" : "an item";
        try { at = thing != null ? thing.transform : player.InteractableObject?.transform; }
        catch (Exception) { /* Then it reaches ahead. */ }
        if (_rules.Mode == PdaMode.OneHanded)
        {
            if (_lowered >= OutOfView) return true;
            Plugin.Logger.LogInfo($"PDA goes away for {name}");
            Wait(start, true);
            // The loot screen opens a moment later. Until then the PDA stays down.
            if (container) _lowerFor = 1.5f;
            return false;
        }
        if (!_carries) return true;
        Transform eye = _eye != null ? _eye : player.CameraPosition;
        Vector3 goal = eye.position + eye.forward * 0.9f - eye.up * 0.15f;
        try
        {
            if (thing != null) goal = thing.GetClosestGrip(player.Position) is { } grip ? grip.transform.position : thing.Collider != null ? thing.Collider.bounds.center : thing.transform.position;
            else if (at != null) goal = at.position;
        }
        catch (Exception e) { Plugin.Logger.LogWarning($"No place to reach for was found, reaching ahead: {e.Message}"); }
        Vector3 seen = Quaternion.Inverse(eye.rotation) * (goal - eye.position);
        // Something behind or far beside the player is not where the hand should go.
        if (seen.z < 0.1f || Mathf.Abs(seen.x) > seen.z * 1.5f) seen = new Vector3(0.05f, -0.15f, 0.9f);
        if (!_reaching.Start(seen.x < -0.12f && !_wipe.IsOn ? Reaching.Left : Reaching.Right)) return true;
        _reachGoal = eye.position + eye.rotation * seen;
        Plugin.Logger.LogInfo($"Reaching with the {_reaching.Hand} hand for {name}, {seen.ToString("F2")} from the eyes");
        return true;
    }

    /// <summary>The light on the back. It needs the pistol in the other hand: with both hands on it the PDA is held in front of the eyes.</summary>
    private void ReadTorch()
    {
        Settings keys = Plugin.Settings;
        if (_screen == null || !IsOut || !keys.HasTorch.Value || !Input.GetKeyDown(keys.Torch.Value)) return;
        if (_rules.Mode != PdaMode.OneHanded) { Say("The light needs the pistol out"); _sounds.Refused(); return; }
        _torch = !_torch;
        _sounds.Click();
    }

    /// <summary>What the back of the PDA looks at. It lies askew in the hands, so mostly it is where the player looks.</summary>
    private Quaternion Forward(Transform eye) => Quaternion.Slerp(eye.rotation, _device!.transform.rotation, 0.15f);

    /// <summary>The camera on the back: photos and videos, by JoelHauser. True: it is open, so all other keys wait.</summary>
    private bool ReadCamera(PlayerContext now)
    {
        Settings keys = Plugin.Settings;
        bool key = keys.HasCamera.Value && Input.GetKeyDown(keys.CameraKey.Value);
        if (!_lens.IsOpen)
        {
            if (!key || _screen == null || !IsOut || now.LongAction) return false;
            if (_rules.Mode != PdaMode.TwoHanded) { Say("The camera needs both hands"); _sounds.Refused(); }
            else if (BothHandsReady) Press(PadKey.Ok, OpenCamera);
            return true;
        }
        if (now.LongAction || !BothHandsReady) return true;
        if (Input.anyKeyDown) _lastUse = Time.time;
        float wheel = Input.mouseScrollDelta.y * (keys.InvertScroll.Value ? -1f : 1f);
        if (wheel != 0f) { _lens.Turn(wheel); _sounds.Scroll(); }
        int step = (Input.GetKeyDown(keys.Up.Value) ? 1 : 0) - (Input.GetKeyDown(keys.Down.Value) ? 1 : 0);
        if (key) Press(PadKey.Ok, () => CloseCamera("key"));
        else if (step != 0) Press(step > 0 ? PadKey.Up : PadKey.Down, () => _lens.Turn(step));
        else if (Input.GetKeyDown(keys.Left.Value)) Press(PadKey.Left, () => keys.Flash.Value = keys.Flash.Value switch { PdaFlash.Off => PdaFlash.On, PdaFlash.On => PdaFlash.Automatic, _ => PdaFlash.Off });
        else if (Input.GetKeyDown(keys.Right.Value)) Press(PadKey.Right, _lens.ChangeKind);
        else if (SelectPressed(keys) || HasButtons && Input.GetMouseButtonDown(0)) Press(PadKey.Ok, TakePhoto);
        return true;
    }

    private void OpenCamera()
    {
        if (_screen == null || _lens.IsOpen) return;
        try
        {
            if (!_lens.Open()) { Say("The camera is not ready"); _sounds.Refused(); return; }
            _screen.Viewfinder.Open(_lens.View!, _lens.Last);
            _contentMoves = 3;
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"The camera could not be opened: {e}");
            CloseCamera("it does not work");
            Say("The camera does not work");
            _sounds.Refused();
        }
    }

    private void CloseCamera(string why)
    {
        if (!_lens.IsOpen) return;
        _lens.Close();
        if (_screen is { Exists: true }) _screen.Viewfinder.Close();
        _contentMoves = 3;
        Plugin.Logger.LogInfo($"The PDA's camera was closed: {why}");
    }

    /// <summary>The shutter: a photo, or a video that begins or ends.</summary>
    private void TakePhoto()
    {
        if (!_lens.IsOpen) return;
        string place = Traders.Place(_player!.Location);
        if (_lens.IsFilming) _lens.EndFilm("shutter");
        else if (_lens.TakesVideos) _lens.Film(place);
        else if (_lens.Shoot(place))
        {
            _sounds.Shutter();
            _screen?.Viewfinder.Blink();
        }
    }

    /// <summary>After the PDA has been placed. It closes as soon as the hands or the screen are needed for something else.</summary>
    private void UpdateCamera(Transform eye, float dt)
    {
        try
        {
            if (_lens.IsOpen)
            {
                string? why = _lens.IsTaken ? "its camera is gone" : !Plugin.Settings.HasCamera.Value ? "switched off" : _rules.Mode != PdaMode.TwoHanded || _poses.Phase != PosePhase.Holding ? "the PDA is put away or changes hands"
                    : IsDark ? "the screen is off" : _lowered >= OutOfView || _vault > 0f ? "the PDA is down" : IsTurning ? "the PDA is turned over" : null;
                if (why != null) CloseCamera(why);
            }
            if (_lens.Update(eye.position, _device!.transform.TransformPoint(TabletModel.Lens), Forward(eye), dt)) _contentMoves = 3;
            if (!_lens.IsOpen) return;
            CameraView view = _screen!.Viewfinder;
            if (view.LastShown != _lens.Last) view.Last(_lens.Last);
            view.Update($"{_lens.Zoom:F1} x", _lens.Note, _lens.TakesVideos, _lens.IsFilming ? _lens.Filmed : null, dt);
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"The camera stopped: {e}");
            CloseCamera("it does not work");
        }
    }

    private void Say(string note)
    {
        _note = note;
        _noteUntil = Time.time + 2.5f;
    }

    /// <summary>
    /// After the PDA has been placed: where the lamp is now, and where it shines. It is fixed to the case, so it goes wherever the hand turns
    /// that. It sits in the back at an angle, which makes up for how askew the case is held. By JoelHauser.
    /// </summary>
    private void UpdateTorch(Transform eye, float dt)
    {
        bool on = _torch && Plugin.Settings.HasTorch.Value && _rules.Mode == PdaMode.OneHanded && _poses.Phase is PosePhase.Drawing or PosePhase.Holding && _poses.DeviceVisible
            && _oneHand > 0.6f && _lowered < OutOfView * 0.5f && (!CarriedPda.NeedsBatteries || _item!.Source == PowerSource.Charged);
        static Quaternion Held(Pose pose) => Quaternion.Euler(pose.Pitch, pose.Yaw, pose.Roll);
        Quaternion ahead = Quaternion.Euler(5f, -3f, 0f);
        Quaternion lamp = Quaternion.Slerp(Quaternion.Inverse(Held(PdaPoses.OneHand)) * ahead, Quaternion.Inverse(Held(PdaPoses.Aim)) * ahead, Mathf.SmoothStep(0f, 1f, _aim));
        Transform device = _device!.transform;
        bool films = _lens.Shines && _poses.DeviceVisible; // for videos it shines where the lens looks
        _lamp.Update(on || films, device.TransformPoint(TabletModel.Lamp), films ? Forward(eye) : device.rotation * lamp, dt);
        _model.Flash(on || films);
    }

    /// <param name="fingers">Which way the fingers point.</param>
    /// <param name="palm">Which way the palm looks.</param>
    private static Quaternion Lying(Vector3 fingers, Vector3 palm)
    {
        Vector3 along = fingers.normalized, back = Vector3.ProjectOnPlane(-palm, along).normalized;
        return Quaternion.LookRotation(Vector3.Cross(-along, back), back);
    }

    /// <summary>Where the wrist goes while reaching, in the world, and how the hand lies there.</summary>
    private (Vector3 Wrist, Quaternion Hand) ReachPlace(Transform eye, float scale, bool left)
    {
        float side = left ? -1f : 1f;
        Vector3 shoulder = new(0.17f * side, -0.22f, -0.02f), way = Quaternion.Inverse(eye.rotation) * (_reachGoal - eye.position) / scale - shoulder;
        // Things further away than an arm: the hand goes towards them as far as it can.
        Vector3 toward = way.normalized, wrist = shoulder + toward * Mathf.Clamp(way.magnitude - 0.12f, 0.34f, 0.56f);
        wrist = new(wrist.x, Mathf.Max(wrist.y, -0.20f), Mathf.Max(wrist.z, 0.24f));
        Vector3 fingers = Vector3.Lerp(toward, Vector3.forward, 0.35f).normalized;
        // The palm looks down and a little inwards.
        Vector3 back = Vector3.ProjectOnPlane(new Vector3(0.55f * side, 1f, 0f), fingers).normalized;
        return (eye.position + eye.rotation * wrist * scale, eye.rotation * Quaternion.LookRotation(Vector3.Cross(-fingers, back), back));
    }

    /// <summary>Points from the gun hand to just past the muzzle, from the eyes and in the size of the arms.</summary>
    private IEnumerable<(float, float, float)> GunPoints(Transform eye, float scale)
    {
        Quaternion toView = Quaternion.Inverse(eye.rotation);
        Vector3 hand = toView * (_right!.Palm.position - eye.position) / scale, muzzle = hand;
        try { if (_player!.Fireport is { } port) muzzle = toView * (port.position - eye.position) / scale; }
        catch (Exception) { /* Between two weapons there is no muzzle: the hand alone is enough. */ }
        for (int i = 0; i <= 6; i++)
        {
            Vector3 p = Vector3.LerpUnclamped(hand, muzzle, i / 5f);
            yield return (p.x, p.y, p.z);
        }
    }

    /// <summary>The PDA is on the belt again. It is kept for the next time.</summary>
    private void Remove()
    {
        _focus.Update(false);
        _poses.Cancel();
        _change.Reset();
        _look.Reset();
        _byWork = 0f;
        _closing = _torch = false;
        CloseCamera("the PDA is away");
        _lamp.Off();
        _model.Flash(false);
        _fresh = null;
        _health = 0f;
        _changed = false;
        _model.Close();
        _wipe.Reset();
        _wipeBroken = false;
        _weather?.Clear();
        LightingMods.Leave();
        _room.Rest();
        if (_mapShown) PdaMap.Rest();
        _mapShown = false;
        _left?.Restore();
        _right?.Restore();
        _left = _right = null;
        _inRightHand = false;
        if (_screen is { Exists: true }) _screen.Run(false);
        if (_device == null) return;
        _device.SetActive(false);
        _device.transform.SetParent(null, false); // the game may take the arm apart meanwhile
        DontDestroyOnLoad(_device);
    }

    private void Discard()
    {
        Remove();
        _lens.Destroy();
        PdaMap.Hide(); // the place for it is about to go
        _lamp.Destroy();
        LightingMods.Leave();
        _weather?.Destroy();
        _weather = null;
        _screen?.Destroy();
        _screen = null;
        if (_device != null) Destroy(_device);
        _device = null;
    }

    private enum Warm { Done, Build, Tasks, Notices, Map, MapSettles }
    private Warm _warm;
    private float _warmUntil, _warmNext;
    private double _warmTotal, _warmMost;

    /// <summary>
    /// Makes the PDA ready while the raid still counts down, one part per frame. Doing it when the player takes it out
    /// made the game stutter. What does not work here is done then, as before.
    /// </summary>
    private void Prepare()
    {
        if (_left != null) { EndWarming(); return; }
        if (Time.time < _warmNext) return;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Warm step = _warm;
        try { _warm = PrepareStep(step); }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"The PDA could not be made ready early ({step}): {e}");
            Discard();
            _warm = Warm.Done;
        }
        double took = watch.Elapsed.TotalMilliseconds;
        _warmTotal += took;
        _warmMost = Math.Max(_warmMost, took);
        if (_warm != Warm.Done) return;
        EndWarming();
        Plugin.Logger.LogInfo($"PDA made ready before use: {_warmTotal:F0} ms in all, {_warmMost:F0} ms at once, map: {_warmMap}, raid: {Singleton<AbstractGame>.Instance?.Status}");
    }

    private bool _warmMap;

    private Warm PrepareStep(Warm step)
    {
        switch (step)
        {
            case Warm.Build:
                _warmTotal = _warmMost = 0;
                _warmMap = false;
                _sounds.Prepare();
                BuildDevice();
                _tasks.Refresh();
                _warmUntil = Time.time + 15f;
                return Warm.Tasks;
            case Warm.Tasks:
                if (_tasks.Step(_player!, true) is not { } tasks) return Time.time < _warmUntil ? step : Warm.Notices;
                _screen!.Tasks.SetTasks(tasks, _player!.Location);
                _screen.Show(PdaPage.Tasks);
                _screen.Tasks.Update(0f); // makes the rows, and asks for the traders' pictures
                return Warm.Notices;
            case Warm.Notices:
                _screen!.Show(PdaPage.Notices);
                _screen.Notices.Update(_watch!.Notices.All, _watch.Seconds, 0f);
                return PdaMap.Exists ? Warm.Map : Warm.Done;
            case Warm.Map:
                _screen!.Show(PdaPage.Map);
                // The map is slow only the first time. While the PDA has it, the player's small map is gone, so give it back.
                _warmNext = Time.time + 0.5f;
                if (!PdaMap.TryShow(_screen.Host))
                {
                    // Dynamic Maps says no until the raid has really begun, and loading its map is the slowest part.
                    if (Singleton<AbstractGame>.Instance?.Status != GameStatus.Started) _warmUntil = Time.time + 30f;
                    return Time.time < _warmUntil && !PdaMap.Failed ? step : Warm.Done;
                }
                _mapShown = _warmMap = true;
                return Warm.MapSettles;
            default:
                _screen!.ShowNewParts();
                return Warm.Done;
        }
    }

    /// <summary>Also when the player is faster than the preparation.</summary>
    private void EndWarming()
    {
        _warm = Warm.Done;
        _warmNext = 0f;
        if (_mapShown && _left == null) { PdaMap.Rest(); _mapShown = false; }
        if (_left == null && _screen is { Exists: true }) _screen.Run(false);
    }

    /// <summary>One line for each time the PDA is taken out: whether the game stuttered.</summary>
    private void MeasureDrawing()
    {
        if (_frames < 0f) return;
        if (_poses.Phase == PosePhase.Drawing)
        {
            _frames++;
            _frameTime += Time.unscaledDeltaTime;
            _slowest = Mathf.Max(_slowest, Time.unscaledDeltaTime);
            return;
        }
        if (_frames > 0f) Plugin.Logger.LogInfo($"Taken out: slowest frame {_slowest * 1000f:F1} ms, usual {_frameTime / _frames * 1000f:F1} ms");
        _frames = -1f;
    }

    private static readonly float BeltTop = BeltReach.TopAngle(PdaPoses.Belt, ArmPoser.DeviceWidth, ArmPoser.DeviceHeight, ArmPoser.DeviceDepth);

    private void BuildDevice()
    {
        _device = new GameObject("FieldTerminal");
        DontDestroyOnLoad(_device); // it is made before the raid starts, and the game still clears things then. Discard removes it.
        bool modelled = _model.AddTo(_device.transform);
        if (!modelled)
        {
            // Better a plain box than no PDA.
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(box.GetComponent<Collider>());
            box.transform.SetParent(_device.transform, false);
            box.transform.localScale = new Vector3(ArmPoser.DeviceWidth, ArmPoser.DeviceHeight, ArmPoser.DeviceDepth);
        }

        _screen = new PdaScreen(_device.transform, TabletModel.Glass);
        if (modelled)
        {
            try
            {
                _weather = new DeviceWeather(_device.transform, TabletModel.Glass, _model, _screen.Picture);
                _weather.Warm(true); // drawn with nothing on it when it is first taken out, so the first rain does not make the game stutter
                _warmFrames = 5;
            }
            catch (Exception e) { Plugin.Logger.LogWarning($"The PDA stays dry in rain and snow: {e}"); }
        }
        _device.SetActive(false);
    }
}

[HarmonyPatch(typeof(Player), nameof(Player.LateUpdate))]
internal static class PlayerLateUpdatePatch
{
    private static void Postfix(Player __instance) => PdaController.Instance?.AfterPlayerPosed(__instance);
}

[HarmonyPatch(typeof(EFT.CameraControl.PlayerCameraController), nameof(EFT.CameraControl.PlayerCameraController.LateUpdate))]
internal static class CameraLateUpdatePatch
{
    private static void Postfix() => PdaController.Instance?.AfterCameraMoved();
}

[HarmonyPatch(typeof(Player), nameof(Player.ChangeSpeed))]
internal static class PlayerChangeSpeedPatch
{
    private static bool Prefix() => PdaController.Instance is not { UsesWheel: true };
}
