using Comfort.Common;
using EFT;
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
    private PdaPage _page, _nextPage;
    private RaidWatch? _watch;
    private GameStats? _stats;
    private int _contentMoves; // frames for which the screen's contents still count as moving
    private readonly NightFocus _focus = new();
    private float _nextStep, _nextLight, _lightShownUntil;
    private float? _light; // the brightness while its key is held
    private float _press, _nextStatus; // _press: 0 is idle, up to 1 through one press of the tab button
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
    private readonly StrideSway _stride = new();
    private readonly GunClearance _clearance = new();

    private const float Hurry = 1.9f; // how much faster the PDA goes away when something else needs the hands
    private Action? _waiting; // healing or a reload that starts as soon as the left hand is free
    private bool _waitsForLowering, _startsNow, _hurried;
    private float _waitUntil, _lowerUntil, _noRestoreBefore, _busyUntil;
    private float _vault; // 0 to 1: the left hand has let go to vault, and the right one carries the tablet
    private bool _inRightHand;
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
            return;
        }
        if (_hands == null || _player == null || _player.Pointer != player.Pointer)
        {
            if (_left != null || _screen != null) Discard();
            _hands = new Hands(player);
            _watch = new RaidWatch(player);
            _stats = new GameStats(player);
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
        ReadKeys(now);
        // The hand goes down before the reload starts, and stays down until the game says that it reloads.
        if (_waiting != null && _waitsForLowering || Time.time < _lowerUntil) now = now with { ShortAction = true };
        _rules.Tick(now, Time.deltaTime);
        StartWaiting();

        PdaMode mode = _rules.Mode;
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
        _rightHand = Mathf.MoveTowards(_rightHand, join ? 1f : 0f, dt / (join ? 0.50f : 0.25f));
        _lowered = Mathf.MoveTowards(_lowered, _rules.Visible || mode == PdaMode.Hidden ? 0f : 1f, dt / (_rules.Visible ? 0.65f : 0.50f));
        bool carries = holding && mode == PdaMode.TwoHanded && _rightHand >= 1f;
        _vault = !carries ? 0f : Mathf.MoveTowards(_vault, _hands.IsVaulting ? 1f : 0f, dt / (_hands.IsVaulting ? 0.15f : 0.35f));

        _device!.SetActive(_poses.DeviceVisible && _lowered < OutOfView);
        UpdatePress(dt);
        UpdateScreen(dt);
        if (Time.time >= _nextReport)
        {
            _nextReport = Time.time + 10f;
            Plugin.Logger.LogInfo($"{mode}, {_poses.Phase}, map visible {_mapShown && DynamicMapsBridge.IsVisible}, frame {Time.smoothDeltaTime * 1000f:F1} ms, " +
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
    private void ReadKeys(PlayerContext now)
    {
        Settings keys = Plugin.Settings;
        if (Input.GetKeyDown(keys.Key.Value) && !now.LongAction)
        {
            if (Input.GetKey(keys.HandsModifier.Value))
            {
                _rules.ToggleHands(now);
                if (_rules.Message.Length > 0) { _sounds.Refused(); _nextStatus = 0f; }
            }
            else if (Input.GetKey(keys.TabModifier.Value)) PressTab(PdaPages.After(_page, keys.Shows));
            // One whole move at a time. Otherwise quick presses start it, and its sound, again and again.
            else if (Time.time >= _busyUntil || (_rules.Mode == PdaMode.Hidden ? _poses.Phase == PosePhase.Hidden && !_restoreWeapon : _poses.Phase == PosePhase.Holding))
            {
                _rules.ToggleDraw(now);
                _busyUntil = Time.time + 4.5f; // in case it gets stuck half way
            }
        }
        ReadLight();
        if (_screen == null || now.LongAction || !BothHandsReady || _press > 0f) return;

        int turn = (Input.GetKeyDown(keys.Right.Value) ? 1 : 0) - (Input.GetKeyDown(keys.Left.Value) ? 1 : 0);
        PdaPage beside = PdaPages.Beside(_page, turn, keys.Shows);
        if (beside != _page) { PressTab(beside); return; }

        float wheel = Input.mouseScrollDelta.y * (keys.InvertScroll.Value ? -1f : 1f);
        if (wheel != 0f && _page switch
        {
            PdaPage.Map => _mapShown && DynamicMapsBridge.Zoom(wheel), PdaPage.Tasks => _screen.Tasks.Scroll(-wheel),
            PdaPage.Notices => _screen.Notices.Scroll(-wheel), _ => _screen.Stats.Scroll(-wheel),
        }) _sounds.Scroll();
        if (_page == PdaPage.Map) return;

        int step = (Input.GetKey(keys.Down.Value) ? 1 : 0) - (Input.GetKey(keys.Up.Value) ? 1 : 0);
        bool pressed = Input.GetKeyDown(keys.Down.Value) || Input.GetKeyDown(keys.Up.Value);
        if (step != 0 && (pressed || Time.time >= _nextStep))
        {
            _nextStep = Time.time + (pressed ? 0.38f : 0.11f); // held down: keeps going
            if (_page switch { PdaPage.Tasks => _screen.Tasks.Move(step), PdaPage.Notices => _screen.Notices.Scroll(step), _ => _screen.Stats.Scroll(step) }) _sounds.Scroll();
        }
        if ((Input.GetKeyDown(keys.Select.Value) || (keys.Select.Value == KeyCode.Return && Input.GetKeyDown(KeyCode.KeypadEnter)))
            && _page == PdaPage.Tasks && _screen.Tasks.Toggle()) _sounds.Tab();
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

    private bool BothHandsReady => _rules.Mode == PdaMode.TwoHanded && _poses.Phase == PosePhase.Holding && _rightHand >= 1f && _vault <= 0f;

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
        else _poses.PutAway(Hurry);
        _noRestoreBefore = Time.time + 2f; // the item needs a moment to arrive in the hands
        if (!heals || !_poses.DeviceVisible) return true;
        Wait(start, false);
        return false;
    }

    /// <summary>A reload is about to start. With the PDA in the left hand it has to go down first. False: not yet.</summary>
    internal bool MayReload(Player.FirearmController gun, Action start)
    {
        if (_startsNow || !IsOut || !_poses.DeviceVisible || _hands == null || !_hands.IsHolding(gun) || _lowered >= OutOfView) return true;
        Plugin.Logger.LogInfo("PDA goes down for a reload");
        Hands hands = _hands;
        Wait(() => { if (hands.IsHolding(gun)) start(); }, _rules.Mode == PdaMode.OneHanded);
        return false;
    }

    private void Wait(Action start, bool forLowering)
    {
        _waiting = start;
        _waitsForLowering = forLowering;
        _waitUntil = Time.time + 1.5f;
    }

    /// <summary>Starts what was held back, once the hand is free or after a while in any case.</summary>
    private void StartWaiting()
    {
        if (_waiting == null) return;
        bool free = !IsOut || !_poses.DeviceVisible || (_waitsForLowering && _lowered >= OutOfView);
        if (!free && Time.time < _waitUntil) return;
        Action start = _waiting;
        _waiting = null;
        if (_waitsForLowering) _lowerUntil = Time.time + 0.3f;
        else _noRestoreBefore = Time.time + 2f;
        _startsNow = true;
        try { start(); }
        catch (Exception e) { Plugin.Logger.LogError($"Starting the held back action failed: {e}"); }
        finally { _startsNow = false; }
    }

    /// <summary>The right thumb presses the button; the page changes when it gets there.</summary>
    private void PressTab(PdaPage page)
    {
        if (BothHandsReady)
        {
            if (_press > 0f) return;
            _press = 0.001f;
            _nextPage = page;
        }
        else if (_rules.Mode == PdaMode.OneHanded) _sounds.Refused();
    }

    private void UpdatePress(float dt)
    {
        if (_press <= 0f) return;
        float before = _press;
        _press += dt / 0.65f;
        if (before < ArmPoser.PressStart && _press >= ArmPoser.PressStart)
        {
            _page = _nextPage;
            _tasks.Refresh();
            _screen!.Show(_page);
            _contentMoves = 3;
            _sounds.Tab();
        }
        if (_press >= 1f || _rightHand <= 0f) _press = 0f;
    }

    /// <summary>True while the wheel belongs to the PDA, so it does not also change the walking speed.</summary>
    internal bool UsesWheel => IsOut && _rules.Mode == PdaMode.TwoHanded;

    private void UpdateScreen(float dt)
    {
        ShowMap();
        KeepPageShown();
        if (_mapShown) DynamicMapsBridge.UpdateZoom(dt);
        if (_tasks.Step(_player!) is { } tasks) _screen!.Tasks.SetTasks(tasks, _player!.Location);
        bool moving = false;
        switch (_page)
        {
            case PdaPage.Map: moving = _mapShown && DynamicMapsBridge.IsZooming; break;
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
        }
        if (_page != PdaPage.Stats) _screen!.Stats.Pause();
        _screen!.MarkUnread(_watch!.Notices.Unread > 0);
        float light = _light ?? Plugin.Settings.Brightness.Value;
        moving |= _screen!.SetLight(light);
        if (moving) _contentMoves = 3;
        else if (_contentMoves > 0) _contentMoves--;
        _screen!.UpdateFoot(_rules.Message, Time.time < _lightShownUntil ? ScreenLight.Text(light) : "", _rules.Mode == PdaMode.TwoHanded, Traders.Place(_player!.Location), _mapShown ? DynamicMapsBridge.ZoomLevel : null);
        if (Time.time < _nextStatus) return;
        _nextStatus = Time.time + 1f;
        // Maps have see-through parts, so nothing may stay behind them.
        _screen!.SetNotice(_mapShown && DynamicMapsBridge.IsVisible ? "" : !Plugin.HasDynamicMaps ? "Install Dynamic Maps to see the map here"
            : DynamicMapsBridge.Failed ? "This Dynamic Maps version has no map for the PDA" : "Finding your position");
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
        float speed = hurry ? Hurry : 1f;
        _restoreWeapon = true;
        _restoreUntil = Time.time + 6f;
        if (_poses.Phase is not (PosePhase.Drawing or PosePhase.Holding)) return;
        if (_poses.DeviceVisible) _sounds.PutAway(speed); else _sounds.CancelReach();
        _poses.PutAway(speed);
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
            _inRightHand = false;
            _gunCalm = _gunReady = 0f;
            if (_rules.Mode == PdaMode.OneHanded) _oneHand = 1f; // straight from the belt to the side, not past the gun
            _followedView = Quaternion.identity;
            _nextMapTry = _nextReport = _nextStatus = _press = 0f;
            _follow = Vector3.zero;
            _gunMiddle = RestWrist;
            _sway = _swaySpeed = Vector3.zero;
            _stride.Reset();
            _turn = _sprint = _clear = _carry = _carrySpeed = 0f;
            _clearance.Reset();
            KeepPageShown();
            _screen!.Show(_page);
            _tasks.Refresh();
        }
        if (_poses.DeviceVisible) _sounds.Return(); else _sounds.Draw();
        _poses.Draw();
    }

    private void ShowMap()
    {
        if (!_mapShown && Plugin.HasDynamicMaps && Time.time >= _nextMapTry)
        {
            _nextMapTry = Time.time + 1f;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            _mapShown = DynamicMapsBridge.TryShow(_screen!.Host);
            Plugin.Logger.LogInfo($"Dynamic Maps accepted the PDA screen: {_mapShown}, {watch.Elapsed.TotalMilliseconds:F1} ms");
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

        try { PlaceDeviceAndArms(); }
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

        // Everything is in the size of the game's arms, which are smaller than real ones.
        float scale = _left!.Scale, dt = Time.deltaTime;
        // Nearer or farther along the line of sight, so it keeps its place in the picture. The belt and the crossed arms stay.
        float distance = Mathf.Lerp(1f, Plugin.Settings.Distance.Value, (1f - aim) * (1f - pose.Belt));
        Vector3 offset = new Vector3(pose.X, pose.Y, pose.Z) * distance;
        offset.y += GunClearance.HalfHeight * (1f - distance); // its lower edge stays where it is, or the picture would cut it off
        float swaying = Plugin.Settings.Sway.Value;
        Vector3 wrist = Quaternion.Inverse(eye.rotation) * (_right!.Palm.position - eye.position) / scale;

        // Weight: the hands trail a little when the view turns, breathe, and move with the gun hand's steps.
        Quaternion hand = Quaternion.Inverse(eye.rotation) * _right.Palm.rotation;
        if (_followedView == Quaternion.identity) { _followedView = _lastView = eye.rotation; _steadyWrist = RestWrist; _steadyHand = hand; }
        _followedView = Quaternion.Slerp(_followedView, eye.rotation, 1f - Mathf.Exp(-13f * dt));
        _followedView = Quaternion.RotateTowards(eye.rotation, _followedView, 3.5f);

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
        offset.y += Mathf.Sin(Time.time * 1.7f) * 0.0018f * swaying;

        // Sprinting with the gun: the tablet goes lower and to the left, and further if this gun swings further.
        offset += PdaPoses.Sprint * (run * one * (1f - aim));
        // Carried low while sprinting, and up again afterwards. It eases in and out, however short the sprint is.
        bool low = sprinting && Plugin.Settings.LowerInSprint.Value && _poses.Phase == PosePhase.Holding && _lowered <= 0f && _press <= 0f;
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
        // With both hands on the tablet there is no gun arm to follow, so it sways with the steps.
        Vector3 velocity = _player.Velocity;
        float walk = Mathf.Clamp01(new Vector2(velocity.x, velocity.z).magnitude / 3.5f) * 0.4f;
        float effort = _poses.Phase == PosePhase.Holding && _oneHand <= 0f ? Mathf.Max(run, walk) : 0f;
        Vector3 other = Quaternion.Inverse(eye.rotation) * (_left.Palm.position - eye.position) / scale;
        _stride.Update(effort, wrist.z - other.z, dt);
        Vector3 stride = new Vector3(_stride.X, _stride.Y, 0f) * ((1f + 0.8f * _carry) * swaying), sway = _sway * swaying + stride;
        _swayMost = Mathf.Max(_swayMost, sway.magnitude);
        offset += sway;
        sway -= stride * 0.5f; // two hands also hold it more level

        // Crossed arms: the PDA goes where the gun hand really is, so the wrists stay together.
        offset += Vector3.ClampMagnitude(wrist - new Vector3(PdaPoses.AimWristX, PdaPoses.AimWristY, PdaPoses.AimWristZ), 0.2f) * aim;
        float lowered = Mathf.SmoothStep(0f, 1f, _lowered / OutOfView), freed = Mathf.SmoothStep(0f, 1f, (_lowered - OutOfView) / (1f - OutOfView));
        offset.y -= 0.30f * lowered;
        // Vaulting with both hands on the tablet: the right hand takes it a little aside, the left one is free.
        float vault = Mathf.SmoothStep(0f, 1f, _vault);
        offset += new Vector3(0.05f, -0.07f, 0f) * vault;
        if (_inRightHand != _vault > 0f)
        {
            _inRightHand = !_inRightHand;
            (_inRightHand ? _right : _left).PutInHand(_device!.transform);
        }

        Quaternion view = Quaternion.Slerp(_followedView, eye.rotation, aim);
        Quaternion body = Quaternion.Euler(0f, eye.eulerAngles.y, 0f);
        Quaternion frame = Quaternion.Slerp(view, body, pose.Belt);
        // Looking down, the belt would be in view, and the tablet would appear there out of nothing.
        float back = BeltReach.Turn(BeltTop, Mathf.Asin(Mathf.Clamp(-eye.forward.y, -1f, 1f)) * Mathf.Rad2Deg, camera.fieldOfView) * pose.Belt;
        offset.x -= BeltReach.Aside(back);
        Quaternion around = frame * Quaternion.Euler(back, 0f, 0f);
        Vector3 position = eye.position + around * offset * scale;
        // The tablet gives a little under the thumb.
        float push = _press is > 0.4f and < 0.8f ? Mathf.Sin((_press - 0.4f) / 0.4f * Mathf.PI) : 0f;
        position += frame * new Vector3(0f, 0f, 0.003f * push);
        Quaternion rotation = around * swung * Quaternion.Euler(pose.Pitch + flatter + 5f * arc - sway.y * 130f, pose.Yaw + 1.6f * push + sway.x * 90f, pose.Roll + 5f * arc - sway.x * 130f);

        Vector3 elbow = Vector3.Lerp(new Vector3(-0.8f, -1f, -0.1f), new Vector3(-0.6f, -1f, 0.1f), aim);
        elbow = Vector3.Lerp(elbow, new Vector3(-1f, -0.2f, -0.6f), pose.Belt);
        // With both hands on the tablet, walking and running must not swing the elbows.
        _effort = Mathf.MoveTowards(_effort, Mathf.Clamp01(effort * 2.5f), dt / 0.25f);
        float rate = Mathf.Lerp(14f, 1.2f, _effort);
        _left.Steady(eye, 1f - one, rate, dt);
        _right.Steady(eye, 1f - one, rate, dt);
        float leftMiss = _left.Hold(position, rotation, pose.Grip, pose.Weight * (1f - freed) * (1f - vault), frame, elbow), rightMiss = 0f;
        if (_lowered <= 0f && _vault <= 0f) { _missed = Mathf.Max(_missed, leftMiss); _pulled = Mathf.Max(_pulled, _left.Pulled); }
        _screen!.PlaceGlass(eye.right, _contentMoves > 0);
        if (_rightHand > 0f)
        {
            float on = Mathf.SmoothStep(0f, 1f, _rightHand);
            _swung = Mathf.Max(_swung, _left.Swung, _right.Swung);
            Transform held = _device!.transform;
            // While the right hand carries the tablet, the tablet follows the hand and not the other way round.
            rightMiss = _right.Hold(_inRightHand ? position : held.position, _inRightHand ? rotation : held.rotation, on, on, frame, elbow, _press);
        }
        else _right.Release();

        // Once per hold: how close the hands came to where they should be.
        string hold = _poses.Phase != PosePhase.Holding ? "" : _aim >= 1f ? "aim" : _oneHand >= 1f && _aim <= 0f ? "one hand" : _rightHand >= 1f ? "two hands" : "";
        if (hold.Length == 0 || _measured.Contains(hold)) return;
        _measured += hold + ";";
        Plugin.Logger.LogInfo($"Pose {hold}: arm scale {_left.Palm.lossyScale.ToString("F3")}, left short by {leftMiss * 100f:F1} cm, " +
            $"right short by {rightMiss * 100f:F1} cm, right wrist {wrist.ToString("F3")}, fov {camera.fieldOfView:F0}");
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
        if (_mapShown) DynamicMapsBridge.Hide();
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
                if (_tasks.Step(_player!) is not { } tasks) return Time.time < _warmUntil ? step : Warm.Notices;
                _screen!.Tasks.SetTasks(tasks, _player!.Location);
                _screen.Show(PdaPage.Tasks);
                _screen.Tasks.Update(0f); // makes the rows, and asks for the traders' pictures
                return Warm.Notices;
            case Warm.Notices:
                _screen!.Show(PdaPage.Notices);
                _screen.Notices.Update(_watch!.Notices.All, _watch.Seconds, 0f);
                return Plugin.HasDynamicMaps ? Warm.Map : Warm.Done;
            case Warm.Map:
                _screen!.Show(PdaPage.Map);
                // The map is slow only the first time. While the PDA has it, the player's small map is gone, so give it back.
                _warmNext = Time.time + 0.5f;
                if (!DynamicMapsBridge.TryShow(_screen.Host))
                {
                    // Dynamic Maps says no until the raid has really begun, and loading its map is the slowest part.
                    if (Singleton<AbstractGame>.Instance?.Status != GameStatus.Started) _warmUntil = Time.time + 30f;
                    return Time.time < _warmUntil && !DynamicMapsBridge.Failed ? step : Warm.Done;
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
        if (_mapShown && _left == null) { DynamicMapsBridge.Hide(); _mapShown = false; }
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

        _screen = new PdaScreen(_device.transform, modelled ? TabletModel.GlassFront : ArmPoser.DeviceDepth / 2f + 0.0008f);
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
