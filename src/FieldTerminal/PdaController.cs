using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using HarmonyLib;
using FieldTerminal.Core;
using UnityEngine;
using Pose = FieldTerminal.Core.Pose;
using Mathf = FieldTerminal.Plain.Mathf; // see PlainMath
using Quaternion = FieldTerminal.Plain.Quaternion;
using Vector3 = FieldTerminal.Plain.Vector3;

namespace FieldTerminal;

/// <summary>Takes the PDA out and away, switches between two hands and one, and keeps it and the arms in place every frame.</summary>
public sealed class PdaController(IntPtr pointer) : MonoBehaviour(pointer)
{
    internal static PdaController? Instance;

    // Where the right hand goes when it lets go: below the view, on its own side. And how it lies there.
    private static readonly Vector3 LowWrist = new(0.30f, -0.46f, 0.22f);
    private static readonly Quaternion LowLeftHand = Lying(new(0.50f, 0.35f, 0.80f), new(0.60f, -0.10f, -0.80f));
    private static readonly Quaternion LowHand = Lying(new(-0.50f, 0.35f, 0.80f), new(-0.60f, -0.10f, -0.80f));

    private readonly PdaStateMachine _rules = new();
    private readonly PosePlayer _poses = PdaPoses.CreatePlayer();
    private readonly GunLeaves _leaves = new();
    private readonly PdaSounds _sounds = new();
    private Player? _player;
    private Hands? _hands;
    private ArmPoser? _left, _right;
    private GameObject? _device;
    private PdaScreen? _screen;
    private DeviceWeather? _weather;
    private bool _mapShown, _restoreWeapon;
    private bool _gunAgain; // asked for while it was still being put away
    private PdaMode _lastMode;
    private string _measured = "";

    // 0 to 1: held in one hand, aiming, right hand on the PDA, dropped out of view for a reload.
    private float _oneHand, _aim, _rightHand, _lowered;
    private Quaternion? _followedView;
    private readonly TurnTrail _trail = new(); // the same beside the pistol, where one hand has all of the weight
    private Quaternion _lastView;

    private GameTasks _tasks = new();
    private DeviceModel _model = null!;
    private DeviceModel? _nextModel; // another device was chosen, and its files are being read
    private readonly UnitSwap _swap = new();
    private bool _comesBack; // it is taken out in place of another one, so it goes on where that one was
    private DeviceBody? _body;
    private PdaPage _page;
    private RaidWatch? _watch;
    private GameStats? _stats;
    private int _contentMoves; // frames for which the screen's contents still count as moving
    private readonly NightFocus _focus = new();
    private float _nextStep, _nextLight, _lightShownUntil, _levelShownUntil;
    private string _levelText = "";
    private float? _light; // the brightness while its key is held
    private float _nextStatus, _nextBars;
    private (GameObject Device, DeviceBody? Body, PdaScreen Screen, DeviceWeather Weather)? _kept; // made once in a raid, and kept while it is put away
    private readonly PowerSwitch _power = new(); // the left thumb on the power button
    private readonly PadThumb _thumb = new(), _leftThumb = new(); // the right one on the pad and the keys, and the left one on the keys of its side
    private PadThumb _presses = null!; // the one that made the last press
    private Deed _deed; // what that was for
    private bool _byClick; // and it was a click, so the mouse button keeps it down
    private readonly ScreenPointer _pointer = new(PdaScreen.PageWidth, PdaScreen.PageHeight);
    private bool _early; // a click from before the right hand was there
    private bool _dragging; // the map moves with the mouse
    private ScreenButton? _held; // goes on for as long as the mouse button is down
    private float _resetUntil, _savedUntil;
    private string _pressed = ""; // for the log
    private Action? _whenPressed; // what the pad does once it is down
    private float _slid; // how far up along its edge the hand is that holds it, for a key
    private float _sinceMode; // seconds since it was asked for
    private float _haste = 1f; // how much faster than normal it is being put away
    private float _nextMapTry, _nextLayerPass, _nextReport, _restoreUntil;
    private int _posedFrame = -1, _playerFrame = -1, _cameraFrame = -1;
    private bool _cameraLast;
    private Transform? _eye;
    private Vector3 _eyeWhenPosed;
    private float _eyeMoved, _sprint, _closest;
    private Vector3 _gunMiddle, _sway, _swaySpeed; // what the steps do to the gun arm, and the PDA's share of it
    private float _pulled, _swayMost, _swung;
    private (float Steps, float Off) _walked;
    private float _effort; // 0 to 1: how much the arms have to be kept calm
    private readonly GunClearance _clearance = new(); // room for the gun, once it has come to rest
    private readonly GunRest _gun = new();
    private readonly GunClearance.Ball[] _gunParts = new GunClearance.Ball[12];

    private float _sensitivity = 0.7f; // the mouse sensitivity from the game's settings
    private bool _pointing;
    private const float Hurry = 1.9f; // how much faster the PDA goes away when something else needs the hands
    private Action? _waiting; // healing or a reload that starts as soon as the left hand is free
    private Item? _draws; // a handgun with an empty chamber, from when it is asked for until it is loaded
    private float _drawsUntil;
    private bool _waitsForLowering, _startsNow, _hurried;
    private enum Down { No, Calm, Quick }
    private Down _downFor; // beside the pistol, for something that takes both hands
    private bool _quick => _downFor == Down.Quick; // its screen stays on until it is up again, also when it is put away meanwhile
    private bool _staysOn; // it was put away like that
    private float _offUntil; // no longer than this the way down waits for the thumb
    private float _waitUntil, _lowerUntil, _noRestoreBefore, _busyUntil;
    private bool _comesUp;
    private float _vault; // 0 to 1: the left hand has let go to vault, and the right one carries the PDA
    private bool _inRightHand;
    private readonly Reach _reach = new(); // the game needs the left hand: a door, a key, something on the ground
    private bool _reachesRight, _reachTold, _reachFailed; // the right hand keeps the PDA meanwhile, instead of it going down
    private float _aside; // 0 to 1: the right hand holds it aside for that
    private float _mirror; // 1: the right hand puts it away, on its own side

    // Going down: first the hand takes the PDA out of view, then it is free. Coming up is the same backwards.
    // Otherwise the PDA travels to the gun with the hand, and appears next to it afterwards.
    private const float OutOfView = 0.55f;
    private readonly InspectMotion _inspect = new();
    private readonly CarryMotion _carry = new(); // what walking, turning and jumping do to it
    private readonly IdleMotion _idle = new(); // the small shifts of hands that hold something
    private readonly WipeMotion _wipe = new(); // the right glove over the wet glass
    private readonly PressFeel _feel = new(); // what a press does to it in the hands
    private bool _byWheel; // the press on its way is only the thumb following the wheel
    private bool _resting; // idle, the right hand has let go for a moment. Keys and clicks work all the same, without the thumb
    private float _lastUse, _lastWipe = -100f;
    private float _eyeHeight;
    private readonly HoldDistance _dips = new(); // 1: carried low in a sprint
    private readonly RunSwing _swing = new(); // sprinting with it in the left hand, and both arms swing
    private (ArmPoser Left, ArmPoser Right, IntPtr Of)? _arms;
    private bool _inventoryKey; // it was pressed, and puts the PDA away
    private float _looksUntil; // the mouse turns the head until then
    private Quaternion? _straight; // the view against the body while the head looks ahead
    private readonly WorkWatch _work = new();
    private readonly FirstRuns _firstRuns = new();
    private readonly HoldDistance _near = new(); // how close both hands hold it
    private readonly HoldDistance _down = new(6.5f); // 1: both hands have lowered it out of the view
    private bool _low;
    private BootStage _bootStage;
    private float _side; // 1: goes down on its own side of the gun
    private readonly BackCamera _lens = new(); // and the light, both on the back of the tablets
    private readonly BackLight _lamp = new();
    private bool _shines;
    private bool _filmLight;
    private bool _torch; // switched on. It shines only while the PDA is up beside the pistol
    private float _cameraHintUntil;
    private readonly ShakyHand _shaky = new();
    private readonly Gunfight _fight = new();
    private float _unhurt; // the health a frame ago
    private UnityEngine.Quaternion _lensWay; // where the lens looks
    private readonly SmokerLink _smoker = new(); // the cigarette in the lips
    private bool _smokes; // the right hand keeps the PDA aside, for the left one to go to the cigarette
    private float _smokeArm; // 0 to 1: the left arm waits out of view for its way to the cigarette
    private float _smoke, _smokedAt = -100f, _smokeUntil; // 0 to 1: how far aside, when the last time was, and how long it waits for the hand
    private CarriedPda? _item; // the PDA as an item, and the battery in it
    private bool _numberKey; // the PDA is on a number key, and that was pressed
    private readonly BatteryChange _change = new();
    private readonly BatteryPower _battery = new();
    private readonly LowBattery _low20 = new();
    private Item? _fresh; // the battery that goes in
    private Item? _batteryPick; // chosen in the window, else it is the fullest one
    private bool _batteryNext; // and it goes in when the USB drive is out
    private readonly PickWindow _picks = new();
    private readonly HoldKey _batteryKey = new(BatteryPick.HoldFor);
    private IReadOnlyList<(Pick Pick, Item Item)> _pickable = [];
    private int _picksSince;
    private bool _changed; // in the last frame the PDA was held for a battery change
    private bool _changeWaits; // asked for, and neither begun nor given up yet
    private float _changeAsked = -100f, _changeSince, _health, _lowUntil;
    private string _lowText = "";
    private readonly StickMotion _stick = new();
    private DriveUpdate? _drive; // the one that goes in, is in, or was in last
    private readonly PdaPlayer _recorder = new();
    private readonly RecordingFolder _folder = new();
    private readonly System.Random _chance = new(); // which way the hands do it this time
    private PdaUnit? _stickIn; // the device with the USB stick in its port
    private string _stickPda = ""; // which one of that kind, see PdaId
    private bool _keyWaits; // the PDA key was pressed while the weapon came back
    private float _nextDriveLook;
    private DriveUpdate? _installs, _stickPick; // chosen in the inventory: the PDA comes out for it, and then this drive goes in and no other
    private float _installUntil;
    private (Recording What, string Id, float Until)? _listens; // LISTEN was chosen at a drive that lies there: once it is taken it goes in
    private float _darkUntil;
    private Recording? _unread; // its drive is in, but the PDA has no power to read it
    private bool _installDraws;
    private bool _stickWaits; // asked for, and neither begun nor given up yet
    private float _stickAsked = -100f, _stickSince;
    private readonly UpdateFlow _update = new(); // what is on the stick
    private bool _asks; // its window has not been heard yet
    private string _updateOf = ""; // the PDA that it belongs to
    private DriveUpdate? _spent; // installed, but its drive could not be taken away yet
    private float _afterLips; // until then the PDA comes out as soon as the cigarette is in the lips and the hands are free

    private void Awake()
    {
        Instance = this;
        PdaScreen.LoadPictures();
        // At the start, so that taking the PDA out does not make the game stutter.
        Use(new DeviceModel(DeviceUnit.Of(Wanted)));
        _model.Begin();
    }

    /// <summary>The device that should be there: the one the player carries, or without items the one of the settings.</summary>
    private PdaUnit Wanted => Plugin.Settings.Device.Value != PdaUnit.FieldPda ? Plugin.Settings.Device.Value
        : !CarriedPda.IsNeeded ? _model == null ? CarriedPda.LastUnit ?? PdaUnit.FieldPda : CarriedPda.HasServerPart() == null ? _swap.Shown : PdaUnit.FieldPda
        : _item?.Wanted ?? _swap.Shown;

    /// <summary>From here on this is the device: its model, and how the hands hold and wipe it.</summary>
    private void Use(DeviceModel model)
    {
        _model = model;
        Plugin.Settings.Unit = model.Unit.Kind;
        _swap.Made(model.Unit.Kind);
        ArmPoser.Use(model.Unit);
        _thumb.Use(model.Unit.Keys.Count, model.Unit.Steers, model.Unit.Swipes);
        _leftThumb.Use(model.Unit.Keys.Count, -1);
        _presses = _thumb;
        _wipe.Use(model.Unit.Kind);
        _inspect.Use(model.Unit);
    }

    /// <summary>Reads the chosen device a little in every frame, in the menu too. The one before stays until nobody can see it change.</summary>
    private void LoadModels()
    {
        // Who carries both has the other one lying ready as well: loading it takes about a second, and the key should not wait for that.
        PdaUnit wanted = Wanted, next = wanted != _model.Unit.Kind ? wanted : Spare ?? wanted;
        if (_nextModel != null && _nextModel.Unit.Kind != next) { _nextModel.Destroy(); _nextModel = null; }
        if (_nextModel == null && _model.Unit.Kind != next) _nextModel = new DeviceModel(DeviceUnit.Of(next));
        _model.Step();
        _nextModel?.Step();
        if (_nextModel is { IsReady: true } && next == wanted && _player == null && _device == null && _kept == null) ChangeUnit(); // no raid
    }

    /// <summary>The other PDA that the player carries in this raid.</summary>
    private PdaUnit? Spare => _player != null && CarriedPda.IsNeeded && _item?.Spare is { } spare && spare != _model.Unit.Kind ? spare : null;

    /// <summary>The other device takes the place of the one before, out of sight. The screen moves over just as it is, so the page, the open task and the map stay.</summary>
    private void ChangeUnit()
    {
        DeviceModel old = _model;
        Use(_nextModel!);
        _nextModel = null;
        ActionLog.Did($"device changed, {old.Unit.Name} to {_model.Unit.Name}");
        try
        {
            if (_kept is { } kept && kept.Device != null && kept.Screen.IsAlive)
            {
                Transform device = kept.Device.transform;
                kept.Weather.Destroy();
                kept.Body?.Destroy();
                if (device.Find("Box") is { } box) Destroy(box.gameObject);
                kept.Screen.Fit(_model.Unit);
                kept.Screen.SetOptions(Lines());
                _kept = (kept.Device, MakeCase(device), kept.Screen, new DeviceWeather(device, kept.Screen.Middle, _model, kept.Screen.PageTexture));
            }
            else Drop();
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"The {_model.Unit.Name} could not take over, it is made anew when it is taken out: {e}");
            Drop();
        }
        if (Spare == old.Unit.Kind) _nextModel = old; else old.Destroy(); // or it may be asked for again
    }

    /// <summary>Another device was chosen: puts this one away and takes the other one out, one step at a time.</summary>
    private void UpdateSwap(PlayerContext now)
    {
        bool hidden = _poses.Phase == PosePhase.Hidden && _device == null, still = !now.LongAction && !now.ShortAction && _waiting == null;
        bool called = _swap.IsCalled; // by the key: else it comes back the way it was held
        if (_swap.IsOn && _nextModel is { IsReady: true }) EndWarmUp(); // the player waits for it, and taking a PDA out ends that too
        SwapStep step = _swap.Step(Wanted, hidden, held: _rules.Mode != PdaMode.Hidden && _poses.Phase == PosePhase.Holding && _lowered <= 0f && _rules.Mode == _lastMode && still,
            ready: _nextModel is { IsReady: true } && _warm == 0, free: still && (_swap.IsCalled || !now.HoldingOtherItem) && !_hands!.IsVaulting, Time.deltaTime);
        switch (step)
        {
            case SwapStep.PutAway:
                ActionLog.Did($"another device chosen, the {_model.Unit.Name} is put away for it");
                RunPressed();
                _rules.Reset();
                break;
            case SwapStep.Change: ChangeUnit(); break;
            case SwapStep.TakeOut:
                _comesBack = true;
                _rules.ToggleDraw(now, called && PutsPistolAway);
                ActionLog.Did($"taking out the {_model.Unit.Name}, {_rules.Mode}");
                break;
            case SwapStep.GiveUp: GiveBack("the hands are busy"); break;
        }
    }

    /// <summary>The other device stays away for now, and is the one that comes out next time. The weapon comes back.</summary>
    /// <returns>False: no change was going on.</returns>
    private bool KeepAway(string why)
    {
        if (!_swap.Cancel()) return false;
        GiveBack(why);
        return true;
    }

    private void GiveBack(string why)
    {
        ActionLog.Did($"changing the device, {why}: the new one stays away");
        _restoreWeapon = true;
        _restoreUntil = Time.time + 6f;
    }

    private void OnApplicationQuit()
    {
        ActionLog.Did("game closes");
        OtherPlayers.Stop();
        _lens.Finish();
        Plugin.Settings.Save(true);
    }

    /// <summary>With FIKA: how this player has the PDA now. While the left hand lets go of it beside the pistol, for a reload or a door, it is away.</summary>
    private void TellOthers()
    {
        if (!OtherPlayers.IsOn || _player is not { } player || player == null || player.ProfileId is not { Length: > 0 } who) return;
        bool isOut = _device != null && IsUp && _poses.DeviceVisible && player.HealthController is { IsAlive: true };
        HeldHow hands = !isOut ? HeldHow.Away : _rules.Mode != PdaMode.OneHanded ? HeldHow.Both : _lowered < OutOfView && _vault <= 0f ? HeldHow.Beside : HeldHow.Away;
        bool runs = hands == HeldHow.Both ? _swing.IsOn : hands == HeldHow.Beside && player.IsSprintEnabled && Plugin.Settings.LowerInSprint.Value && !_lens.IsOpen;
        OtherPlayers.Tell(new PdaNews(who, hands, _model.Unit.Kind, hands != HeldHow.Away && _shines ? Plugin.Settings.TorchLook : null, runs));
    }

    private void LateUpdate()
    {
        PdaInInventory.ReadKey();
        PdaInInventory.KeepNames();
    }

    private void Update()
    {
        _work.NextFrame(Time.unscaledDeltaTime);
        using var _ = _work.Measure();
        _firstRuns.Step();
        _work.Note("compiling ahead");
        Plugin.Settings.Save();
        ActionLog.Update();
        _sounds.Update(Time.deltaTime, _poses.IsWaiting ? 0f : Pace);
        _work.Note("sounds");
        LoadModels();
        _work.Note("model");
        OtherPlayers.Update();
        TellOthers();
        _work.Note("other players");
        UpdateMap();
        _work.Note("map");
        // Nothing has moved the camera yet, so this is how far off the last picture was.
        if (_eye != null && _posedFrame == Time.frameCount - 1) _eyeMoved = Mathf.Max(_eyeMoved, Vector3.Distance(_eye.position, _eyeWhenPosed));
        Player? player = Singleton<GameWorld>.Instance?.MainPlayer;
        if (player == null || !player.HealthController.IsAlive)
        {
            if (_watch != null) Leave();
            return;
        }
        if (_hands == null || _player == null || _player.Pointer != player.Pointer)
        {
            if (_watch != null) Leave(); // straight from one player to the next, as from the hideout
            _hands = new Hands(player);
            _watch = new RaidWatch(player);
            _stats = new GameStats(player);
            _item = new CarriedPda(player, () => InHands);
            (_installs, _stickPick, _installCloses, _listens) = (null, null, false, null);
            if (CarriedPda.IsNeeded) _item.Look(); // so the right one of two is made ready
            _tasks = new GameTasks();
            _known = 0;
            ActionLog.Did($"raid started on {player.Location}");
            PdaScreen.NeedsBattery = CarriedPda.NeedsBatteries;
            // While the raid is still loading, so that taking the PDA out for the first time does not make the game stutter.
            try { Make(); _warm = 1; }
            catch (Exception e) { Plugin.Logger.LogWarning($"The PDA is made when it is taken out instead: {e.Message}"); }
        }
        _player = player;
        CarriedPda.HasServerPart();
        PdaScreen.NeedsBattery = CarriedPda.NeedsBatteries;
        _watch!.Step();
        TellNews();
        HearPings(player);
        _sounds.Listen(player);
        _stats!.Step(_screen != null && _page == PdaPage.Stats);
        try
        {
            if (CarriedPda.IsNeeded) _item!.WearOut(Time.deltaTime);
            bool shows = Plugin.Settings.CaseDamage.Value;
            if (!shows || !CarriedPda.IsNeeded || _item!.Unit == _model.Unit.Kind) _model.Damage(Broken(CarriedPda.IsNeeded ? _item!.BreakId : PdaId), shows ? ShownWear : 0f);
            // The other one gets it while it lies ready.
            if (_nextModel != null && _item?.Spare == _nextModel.Unit.Kind) _nextModel.Damage(Broken(_item.SpareBreakId), !shows ? 0f : PdaCondition.Preview(Plugin.Settings.ShowWear.Value) ?? _item.SpareWear);
            // While it is put away too, so that it comes out with its cracks.
            if ((_screen ?? _kept?.Screen) is { IsAlive: true } worn && worn.Damage(Broken(CarriedPda.IsNeeded ? _item!.BreakId : PdaId), ShownWear)) _contentMoves = 3;
        }
        catch (Exception e)
        {
            if (!_wearFailed) Plugin.Logger.LogWarning($"The PDA could not be worn: {e}");
            _wearFailed = true;
        }
        if (((_body ?? _kept?.Body)?.Paint) is { } paint && paint != null && (!CarriedPda.IsNeeded || _item!.Unit == _model.Unit.Kind)) paint.Step(CarriedPda.IsNeeded ? _item!.PdaId : null, _model.Colour);
        ShowDropped();
        UpdateFolder();
        UpdatePlayer();
        _work.Note("raid");
        if (_device == null) _lens.Step();

        WarmUp();
        _work.Note("getting ready");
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
        _work.Note("hands");
    }

    private bool _sprintFailed, _wearFailed;

    /// <summary>The player whose sprint is off because of the PDA, or zero. The game asks for it (see SprintRule).</summary>
    internal static IntPtr NoSprintFor;

    private void HoldSprint(Player player)
    {
        bool stop = !Plugin.Settings.CanSprint.Value && (_rules.Mode != PdaMode.Hidden || IsOut && _poses.DeviceVisible);
        NoSprintFor = stop ? player.MovementContext.Pointer : IntPtr.Zero;
        if (stop && player.IsSprintEnabled) player.EnableSprint(false); // the way the game itself ends it, such as for aiming
    }

    /// <summary>The map can come from another mod from one frame to the next, also while the PDA is out, on its way or away.</summary>
    private void UpdateMap()
    {
        if (PdaMap.Step())
        {
            // PdaMap has hidden the old one. The new one is shown as if the PDA had just been taken out.
            _mapShown = _warmMap = false;
            if (_warm > 400) _warm = 400;
            _nextMapTry = _nextLayerPass = _nextStatus = _nextBars = 0f;
            _contentMoves = 3;
            _dragging = false;
            foreach (PdaScreen? screen in new[] { _screen, _kept?.Screen }) if (screen is { IsAlive: true }) screen.SetOptions(Lines());
        }
        if (PdaMap.Paint(_mapShown && _screen is { IsAlive: true } && Plugin.Settings.MapColours.Value ? _screen.Colours : null)) _contentMoves = 3;
    }

    /// <summary>What the settings page offers on this device: the console has no light and no camera.</summary>
    private IReadOnlyList<PdaOption> Lines() => Plugin.Settings.Page(ResetText, ResetSettings, () => AskCamera("button in the settings"))
        .Where(o => (o.Section != Settings.Lamp || _model.Unit.Lamp != null) && (o.Section != Settings.Lens || _model.Unit.Lens != null)).ToList();

    /// <summary>The player is dead, out of the raid or another one: nothing may be left for the next raid.</summary>
    private void Leave()
    {
        _afterLips = 0f;
        ActionLog.Did("raid over for the player");
        Pings.Forget();
        _markers.Clear();
        Forget();
        _restoreWeapon = false;
        DropWaiting();
        _draws = null;
        _player = null;
        _hands = null;
        _watch = null;
        _stats = null;
        _item = null;
        _stickIn = null;
        _isDropped = false;
        _onGround.Clear();
        _folder.Clear();
        _folderFailed = _tookOver = false;
        _recorder.Destroy();
        _missing = 0;
        GunGrip.End();
        _update.Reset();
        _spent = null;
        _numberKey = _keyWaits = false;
        NoSprintFor = IntPtr.Zero;
        _sounds.Stop();
        if (_left != null) Remove();
        Drop();
        _lens.Destroy();
        _lamp.Destroy();
        _arms = null;
        _staysOn = false; // the next raid begins with it off
    }

    /// <summary>After an error: no PDA, and the weapon comes back.</summary>
    private void Fail()
    {
        Forget();
        _restoreWeapon = true;
        _restoreUntil = Time.time + 6f;
        Remove();
        Drop();
    }

    /// <summary>Nobody has asked for it.</summary>
    private void Forget()
    {
        _rules.Reset();
        _glance.Cancel();
        _glances = _glanceLate = false;
        _swap.Cancel();
        _lastMode = PdaMode.Hidden;
        _comesBack = false;
    }

    /// <summary>The PDA is away and nobody asks for it, so there is nothing to find out about the player's hands.</summary>
    private bool IsIdle => _device == null && _installs == null && _listens == null && _lastMode == PdaMode.Hidden && _rules.Mode == PdaMode.Hidden && !_restoreWeapon && _missing == 0 && _waiting == null && _light == null && _afterLips <= 0f && !_numberKey && !_keyWaits && !_glances && !_glanceLate && !_glance.IsOn && !_glance.Waits
        && Time.time >= _lowerUntil && !_swap.IsOn && _swap.Shown == Wanted && !Input.GetKeyDown(Plugin.Settings.Key.Value);

    private readonly Glance _glance = new();
    private bool _glances; // with a long gun, until the PDA is away again: that counts as the gun in the right hand, as the pistol does
    private bool _glanceKey; // the PDA key counts in this frame
    private bool _glanceLate; // it was tapped while the PDA still went down after a look: that counts once it is away
    private float _gunGone;
    private float _gunWeight; // as the look began

    /// <summary>The player wants both hands on the PDA with a pistol too. A quick look still comes beside it.</summary>
    private bool PutsPistolAway => !Plugin.Settings.KeepsPistol.Value && !_glance.IsOn;

    /// <summary>A quick look should be quick.</summary>
    private float Pace => _glances ? Mathf.Max(Plugin.Settings.Speed.Value, Mathf.Min(2f, Plugin.Settings.Speed.Value * 1.35f)) : Plugin.Settings.Speed.Value;

    /// <summary>
    /// The PDA key is held: the PDA comes out beside the gun that is in the hands, also a long one, and goes away with the key. All that is known of the pistol in the
    /// right hand is true for that gun then: a reload, a door or going over something puts the PDA down for a moment.
    /// </summary>
    /// <returns>What the player does, with a long gun taken for the pistol during a quick look.</returns>
    private PlayerContext ReadGlance(PlayerContext now)
    {
        Settings keys = Plugin.Settings;
        _glanceKey = false;
        bool isHidden = _rules.Mode == PdaMode.Hidden, isAway = isHidden && _poses.Phase == PosePhase.Hidden && _device == null;
        if (_glances && !_swap.IsOn && isAway || _rules.Mode == PdaMode.TwoHanded)
        {
            _glances = false;
            if (_glance.IsOn) _glance.Cancel(); // nothing came of it, or it stays out now
        }
        if (_glanceLate && (isAway || !isHidden) && !_swap.IsOn)
        {
            if (isAway && !_glance.Waits) _glanceKey = true; // pressed once more already: that one decides
            _glanceLate = false;
        }
        if (!keys.Glance.Value && !_glances) { _glance.Cancel(); return now; }

        bool menu = GamePlayerOwner.IgnoreInput, held = Input.GetKey(keys.Key.Value) && !menu, other = Input.GetKey(keys.HandsModifier.Value) || Input.GetKey(keys.TabModifier.Value);
        bool longGun = now.HoldingOtherItem && _hands!.HaveWeapon && !_hands.IsStationary, aims = _player!.ProceduralWeaponAnimation is { } sights && sights != null && sights.IsAiming;
        bool free = isAway && !_restoreWeapon && !aims && !now.LongAction && !now.ShortAction && _waiting == null && !_swap.IsOn && !_hands!.IsVaulting && !_player.IsSprintEnabled;
        bool pistol = now.HoldingHandgun && _hands!.HaveWeapon && !keys.KeepsPistol.Value; // a short press puts it away, as it does with a long gun
        switch (_glance.Step(Input.GetKeyDown(keys.Key.Value) && !menu && !other, held || Input.GetKeyDown(keys.Key.Value) && !menu, (longGun || pistol) && isHidden, isAway, free, _rules.Mode == PdaMode.OneHanded, Time.time, longGun && _hands!.AreTired))
        {
            // Until the PDA is away the long gun still counts as a pistol, and it would come up beside it with no key held to end that.
            case Glance.Does.Press: if (_glances || pistol && !isAway) _glanceLate = true; else _glanceKey = true; break;
            case Glance.Does.Begin:
                (_glances, _glanceKey, _busyUntil, _gunGone, _gunWeight) = (longGun, true, 0f, 0f, _hands!.Weight);
                ActionLog.Did("PDA key held, a quick look beside the gun");
                break;
            case Glance.Does.End: EndGlance("the key is let go", false); break;
            case Glance.Does.Refused:
                _sounds.Refused();
                Warn("Your arms are too tired");
                ActionLog.Did("PDA key held, the arms are too tired for a quick look");
                break;
        }
        if (!_glances) return now;
        if (longGun && !_glance.IsOn && _rules.Mode == PdaMode.OneHanded) EndGlance("no key holds it", false); // it never stays beside a long gun by itself
        if (longGun && aims && _rules.Mode == PdaMode.OneHanded) EndGlance("the player aims", true);
        // The gun is gone from the hands, and no other one comes.
        _gunGone = longGun || now.HoldingHandgun || _draws != null || _rules.Mode != PdaMode.OneHanded ? 0f : _gunGone + Time.deltaTime;
        if (_gunGone > 0.8f) EndGlance("the gun is gone", false);
        // One hand holds the gun. While the PDA is down for something else, both do.
        if (longGun && _rules.Mode == PdaMode.OneHanded && _poses.Phase is PosePhase.Drawing or PosePhase.Holding && !now.ShortAction && !now.LongAction && !_hands!.Strain(_gunWeight, Time.deltaTime)) EndGlance("the arms are too tired", false);
        return longGun ? now with { HasHandgun = true, HoldingHandgun = true, HoldingOtherItem = false, ShortAction = now.ShortAction || _hands!.IsVaulting } : now;
    }

    private void EndGlance(string why, bool quick)
    {
        _glance.Cancel();
        if (_swap.IsOn) KeepAway("the quick look is over");
        if (_rules.Mode != PdaMode.OneHanded) return;
        _rules.Reset();
        _hurried = quick;
        _busyUntil = 0f;
        ActionLog.Did($"quick look over: {why}");
    }

    private void UpdateMode()
    {
        if (_poses.Phase != PosePhase.Hidden && _device == null)
        {
            // It is a part of the hand, so it goes when the game makes the body anew. Without this the weapon would never come back.
            Plugin.Logger.LogWarning("The PDA is gone together with the hand that held it");
            Fail();
        }
        if (IsIdle) { _reach.Reset(); return; }
        PlayerContext now = ReadGlance(_hands!.Read());
        if (CarriedPda.IsNeeded)
        {
            _item!.Look();
            if (!_item.IsCarried && _rules.Mode != PdaMode.Hidden)
            {
                ActionLog.Did("the PDA is not carried any more");
                _rules.Reset();
            }
        }
        UpdateListen();
        UpdateInstall(now);
        CheckPicks(now);
        ReadKeys(now);
        _numberKey = _installDraws = false;
        UpdateSwap(now);
        UpdateReach();
        _work.Note("keys");
        bool sinks = _reach.IsOn && !_reachesRight; // out of view, for the left hand to be free
        // The hand goes down before the reload starts, and stays down until the game says that it reloads.
        if (_waiting != null && _waitsForLowering || Time.time < _lowerUntil || sinks) now = now with { ShortAction = true };
        if (_draws != null)
        {
            if (Time.time >= _drawsUntil || _waiting == null && _hands.IsReady(_draws)) _draws = null;
            // It counts as held from the start: the right hand lets go of the PDA, and that goes down until the gun is loaded.
            else now = now with { ShortAction = true, HoldingHandgun = true, HoldingOtherItem = false };
        }
        _rules.Tick(now, Time.deltaTime);
        StartWaiting();

        PdaMode mode = _rules.Mode;
        UpdateSmoke(mode, now);
        if (mode != _lastMode)
        {
            string why = mode != PdaMode.Hidden ? "" : _hurried ? ", for another item" : now.LongAction ? ", for a longer action" : now.HoldingOtherItem ? ", something else is in the hands" : "";
            ActionLog.Did($"PDA {_lastMode} to {mode}{why}");
            if (mode == PdaMode.Hidden)
            {
                Close(_hurried || now.HoldingOtherItem || _hands.IsClimbing);
                _restoreWeapon &= !_swap.IsOn; // the hands stay free for the other device
            }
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
            _torch = mode == PdaMode.OneHanded && _model.Unit.Lamp != null && Plugin.Settings.TorchAlways.Value && !_glances; // that one is for the pistol
            _lastMode = mode;
            _hurried = false;
        }

        // The left hand lets go of the weapon while the right one is still lowering it, and is out of view when it is gone.
        _sinceMode = mode == PdaMode.Hidden ? 0f : _sinceMode + Time.deltaTime;
        bool lowering = mode == PdaMode.TwoHanded && _sinceMode > DeviceTimes.LetsGo && !now.ShortAction;
        bool isOut = IsUp;
        // First the door, then the PDA: it is the same hand.
        if (mode != PdaMode.Hidden && !isOut && !_reach.IsOn && (lowering || !now.HoldingOtherItem && (mode == PdaMode.OneHanded || !now.HoldingHandgun)))
        {
            _work.Note("hands");
            TakeOut();
            _work.Note("taking it out");
        }
        if (mode == PdaMode.Hidden && _restoreWeapon && _installs == null && _poses.Phase == PosePhase.Hidden && _hands.MayRestore(now)
            && _waiting == null && Time.time >= _noRestoreBefore && Time.time >= _hands.LoadedAt && !_hands.IsVaulting)
        {
            // Give up after a while: then the weapon never left the hands.
            _restoreWeapon = !_hands.Restore() && Time.time < _restoreUntil;
            if (!_restoreWeapon && _hands.Returns)
            {
                (_restoredAt, _missing, _nextAsk) = (Time.time, AsksAgain, Time.time + 0.5f);
                GunGrip.Begin(_player!);
            }
        }
        else if (_missing > 0) CheckWeapon(mode, now);
        if (_device == null) return;

        float dt = Time.deltaTime;
        // The left hand goes for it at once, but it comes up only when the weapon is out of the way.
        bool waited = _poses.IsWaiting;
        if (_poses.Phase == PosePhase.Drawing) _leaves.Update(_hands.AreEmpty, dt);
        _poses.Waits = mode == PdaMode.TwoHanded && !_leaves.IsGone;
        if (waited && !_poses.IsWaiting) ActionLog.Did($"the weapon is out of the way after {_leaves.Seconds:F2} s, {(_hands.AreEmpty ? "put away" : _leaves.Seconds >= GunLeaves.Longest ? "the game still holds it" : "below the view")}");
        _poses.Update(dt * Pace);
        if (_poses.Phase == PosePhase.Hidden) { Remove(); return; }

        bool atEase = BothHandsWanted && _rules.Visible && !_hands.IsVaulting && !_reach.IsOn && !now.LongAction;
        if (!atEase) _inspect.End();
        UpdateWipe(dt, atEase);
        UpdateChange(now, mode, dt);
        UpdateStick(now, mode, dt);
        if (_inspect.IsOn && !_inspect.IsRunning) _sounds.BreakOff();
        _inspect.Update(dt);
        bool holding = _poses.Phase == PosePhase.Holding, one = mode == PdaMode.OneHanded;
        // On the way down the PDA stays on the side where it was.
        if (mode != PdaMode.Hidden) _oneHand = Mathf.MoveTowards(_oneHand, one ? 1f : 0f, dt / 0.55f);
        if (holding && _poses.Current.Away <= 0f) _side = 1f; // both ways start at the same place, so this shows nothing
        else if (_poses.Phase == PosePhase.PuttingAway) _side = Mathf.MoveTowards(_side, 1f, dt / 0.25f);
        else if (_poses.Phase == PosePhase.Drawing) _side = Mathf.MoveTowards(_side, 0f, dt / 0.25f);
        _aim = Mathf.MoveTowards(_aim, one && holding && _player!.ProceduralWeaponAnimation.IsAiming ? 1f : 0f, dt / 0.40f);
        bool join = mode == PdaMode.TwoHanded && _hands.AreEmpty && _poses.Phase != PosePhase.PuttingAway && _poses.DeviceVisible && PdaPoses.FacesPlayer(_poses.Current) && !_inspect.FreesRight;
        // It does not let go of a battery in the air.
        join |= HandsWork && _rightHand > 0f && _hands.AreEmpty && _poses.DeviceVisible;
        // Whatever else happens to the hands ends the rest.
        _resting = join && atEase && !HandsWork && !HandsAreAsked && holding && !_wipe.IsOn && !_inspect.IsOn && !_smokes && (_idle.FreesRight || _resting && _rightHand < 1f);
        if (_resting && _idle.FreesRight) join = false;
        // In a sprint the right hand lets go and both arms swing. Over an obstacle as well: those are the game's hands too.
        bool swings = mode == PdaMode.TwoHanded && holding && Plugin.Settings.LowerInSprint.Value && (_player!.IsSprintEnabled || _swing.IsOn && _hands.IsVaulting) && _hands.AreEmpty && _rules.Visible && _lowered <= 0f
            && _vault <= 0f && !now.LongAction && !HandsWork && !HandsAreAsked && !_wipe.IsOn && !_inspect.IsOn && !Smokes && !_smoker.Busy && !_reach.IsOn && !_lens.IsOpen && _waiting == null;
        if (_swing.Update(swings, dt)) ActionLog.Did(swings ? "sprints with the PDA in the left hand" : $"both hands on the PDA again after the sprint, it was {(_swing.Closest < 9f ? $"{_swing.Closest * 100f:F0} cm" : "never")} from the eyes");
        if (swings) join = _resting = false;
        if ((_wipe.IsOn && !atEase || sinks) && !HandsWork) join = false;
        // What the right hand carries, it puts away as well: the left one is at a container. In a hurry the left one takes it back.
        bool takesDown = _inRightHand && _poses.Phase == PosePhase.PuttingAway && (_haste <= 1f || _smoke > 0f) && _hands.AreEmpty;
        join |= takesDown || _smoker.Busy; // the left hand brings the cigarette back to the lips first
        // It also keeps holding on until the left thumb has switched the PDA off.
        join |= _rightHand > 0f && !_wipe.IsOn && _hands.AreEmpty && _poses.Phase == PosePhase.PuttingAway && _poses.DeviceVisible && _poses.Seconds < DeviceTimes.Lower;
        _rightHand = Mathf.MoveTowards(_rightHand, join ? 1f : 0f, dt / (join ? HandsAreAsked ? 0.40f : 0.55f : sinks ? 0.30f : mode == PdaMode.OneHanded ? 0.40f : _inspect.IsOn ? 0.50f : swings ? 0.40f : 0.60f / _haste));
        bool goesDown = mode == PdaMode.Hidden ? sinks && !takesDown : !_rules.Visible;
        if (_downFor != Down.No && mode != PdaMode.Hidden && !goesDown && _waiting == null)
        {
            if (!_comesUp) { _comesUp = true; _sounds.Return(); }
            if (_lowered <= 0f || mode != PdaMode.OneHanded) (_downFor, _comesUp) = (Down.No, false);
        }
        else _comesUp = false;
        // First the thumb switches it off, then it goes down.
        bool presses = goesDown && _downFor == Down.Calm && _power.IsLit && _lowered <= 0f && holding && Time.time < _offUntil;
        if (!presses) _lowered = Mathf.MoveTowards(_lowered, goesDown ? 1f : 0f, dt / (!goesDown && _rules.Visible ? 0.65f : sinks ? 0.38f : _quick ? 0.30f : 0.50f));
        if (_rightHand <= 0f) _wipe.Reset();
        bool carries = holding && !_wipe.IsOn && !HandsWork && mode == PdaMode.TwoHanded && _rightHand >= 1f;
        bool reaches = carries && _reach.IsOn && _reachesRight;
        bool smokes = carries && _smokes || _smoker.Busy && !_smoker.Homeward;
        _vault = Mathf.MoveTowards(_vault, takesDown || reaches || smokes || carries && _hands.IsVaulting ? 1f : 0f, dt / (!carries || _hands.IsVaulting ? 0.15f : reaches ? 0.18f : 0.35f));
        if (_smoker.Busy) _vault = Mathf.Max(_vault, 0.02f); // it goes back into the left hand when that is there
        if (_poses.Phase != PosePhase.PuttingAway) _smoke = Mathf.MoveTowards(_smoke, smokes ? 1f : 0f, dt / 0.55f);
        _smokeArm = Mathf.MoveTowards(_smokeArm, smokes ? 1f : 0f, dt / 0.45f);
        _aside = Mathf.MoveTowards(_aside, reaches ? 1f : 0f, dt / (reaches ? 0.32f : 0.45f));
        _mirror = Mathf.MoveTowards(_mirror, takesDown ? 1f : 0f, dt / 0.20f);

        _device.SetActive(_poses.DeviceVisible && _lowered < OutOfView);
        _work.Note("hands");
        UpdateButtons(dt);
        _work.Note("buttons");
        UpdateScreen(dt);
        _work.Note("bars");
        if (_poses.DeviceVisible) _weather!.Update(_device.transform.position, _device.transform.rotation, dt);
        _work.Note("rain");
        if (Time.time >= _nextReport)
        {
            _nextReport = Time.time + 30f;
            Plugin.Logger.LogInfo($"{mode}, {_poses.Phase}, map of {PdaMap.Name} visible {_mapShown && PdaMap.IsVisible}, frame {Time.smoothDeltaTime * 1000f:F1} ms, longest {_work.LongestFrame:F1} ms, the PDA's own work usually {_work.Usual:F2} and up to {_work.Most:F2} ms{_work.Where}, " +
                $"placed after the {(_cameraLast ? "camera" : "player")}, camera moved {_eyeMoved * 100f:F2} cm later, " +
                $"PDA {-_clearance.Now * 100f:F1} cm aside for the gun, which still lacked up to {_closest * 100f:F1} cm, " +
                $"arm pulled by up to {_pulled * 100f:F2} cm, sway up to {_swayMost * 100f:F2} cm at {_walked.Steps:F1} steps a second and {_walked.Off:P0} beside them, shoulders calmed by up to {_swung * 100f:F2} cm");
            _work.Reset();
            (_pulled, _swayMost, _swung, _walked) = (0f, 0f, 0f, default);
            _eyeMoved = _closest = 0f;
        }
    }

    /// <summary>
    /// A cigarette is in the lips, and the left hand goes to it: at once when the player asked for a look, else only when nobody uses the PDA. The PDA stays on, and
    /// its keys go on working.
    /// </summary>
    private void UpdateSmoke(PdaMode mode, PlayerContext now)
    {
        bool can = mode == PdaMode.TwoHanded && _poses.Phase == PosePhase.Holding && _rules.Visible && _hands!.AreEmpty && !now.LongAction && !_hands.IsVaulting && !_reach.IsOn && !_player!.IsSprintEnabled
            && _device != null && !_lens.IsOpen && _waiting == null && !_swap.IsOn;
        // Until its hand is back it is still allowed to be away.
        bool free = can && !HandsWork && (_smokes ? _smoke >= 1f && _smokeArm >= 1f && _vault >= 1f : _smoker.Busy);
        _smoker.Step(_device == null && mode == PdaMode.Hidden ? 0 : mode == PdaMode.OneHanded || _oneHand > 0f ? 2 : _smokes && !_smoker.Busy ? 3 : 1, free);
        if (_smoker.Busy) _smokedAt = Time.time;
        if (_smokes)
        {
            if (_smoker.Busy) { _smokeUntil = Time.time + 0.5f; _smokes = can && !_smoker.Homeward; }
            else _smokes = can && _smoker.Due && Time.time < _smokeUntil;
            if (!_smokes) ActionLog.Did(can ? "the left hand comes back to the PDA" : "the left hand is needed, the cigarette goes back to the lips");
            return;
        }
        if (!can || !_smoker.Due || _smoker.Busy || _wipe.IsOn || HandsWork || _inspect.IsOn || _presses.IsOnItsWay || _presses.IsDown || !_leftThumb.IsIdle || _held != null || _dragging || !(_rightHand >= 1f || _resting)) return;
        bool alone = Plugin.Settings.Idle.Value && !_looking && Time.time - _lastUse > 4f && Time.time - _smokedAt > 45f && _idle.Moment == null;
        if (!_smoker.Asked && !alone) return;
        _smokes = true;
        _smokeUntil = Time.time + 4f;
        ActionLog.Did($"the right hand takes the PDA aside, the left one goes to the cigarette{(_smoker.Asked ? ", asked for" : "")}");
    }

    /// <summary>The key for looking at what is in the hand, with the other one: a look at the cigarette.</summary>
    private void LookAtCigarette()
    {
        if (!_smoker.Smoking) { ActionLog.Did("key for a look at the cigarette, there is none"); return; }
        if (_rules.Mode != PdaMode.TwoHanded) { Refuse("A look at the cigarette needs both hands"); return; }
        string? why = _smoker.Look();
        ActionLog.Did($"key for a look at the cigarette{(why == null ? "" : $", not now: {why}")}");
        if (why != null) _sounds.Refused();
    }

    /// <summary>The PDA was asked for while both hands smoke. The cigarette goes into the lips, and then it comes out.</summary>
    private bool PutsInLips()
    {
        string? why = _smoker.ToLips();
        if (why == "not smoking") return false;
        ActionLog.Did(why == null ? "PDA key, first the cigarette goes into the lips" : $"PDA key, both hands are smoking: {why}");
        if (why == null) _afterLips = Time.time + 25f;
        return true;
    }

    /// <summary>
    /// The game moves the left hand itself, for a door or something on the ground. With both hands on the PDA the right one
    /// keeps it, a little aside. Otherwise it goes down for that time, as for a reload. Nothing has to wait for it.
    /// </summary>
    private void UpdateReach()
    {
        if (_reachFailed) return;
        bool changed;
        try { changed = _reach.Update(Time.deltaTime, _hands!.IsReaching, _hands.LeftArmShown); }
        catch (Exception e)
        {
            // Better a door without a hand than no PDA.
            Plugin.Logger.LogWarning($"Cannot see when the game needs the left hand, it stays on the PDA: {e}");
            _reachFailed = true;
            _reach.Reset();
            return;
        }
        bool both = _rules.Mode == PdaMode.TwoHanded && _poses.Phase == PosePhase.Holding && _rightHand >= 1f && !_wipe.IsOn && !HandsWork && !_inspect.FreesRight;
        if (changed && _reach.IsOn)
        {
            _reachesRight = both;
            _reachTold = IsOut;
            if (both && !_early) RunPressed(); // the thumb has no time for it any more
            if (_reachTold) ActionLog.Did($"left hand needed for a door, an item or a sign, {(both ? "the right one keeps the PDA" : "the PDA goes down")}");
        }
        else if (changed && _reachTold)
        {
            _reachTold = false;
            ActionLog.Did(_reach.GaveUp ? $"left hand still needed after {_reach.Seconds:F0} s, it goes back to the PDA anyway" : $"left hand is free again after {_reach.Seconds:F1} s");
        }
        // Without the right hand on it, it can only go down. When it is being put away, that hand goes on with it.
        _reachesRight &= both || _inRightHand && _poses.Phase == PosePhase.PuttingAway;
    }

    /// <summary>
    /// Key: out and away. With a modifier: change hands or tab. With both hands on the PDA, the arrows change tab and
    /// pick a task, and Enter unfolds it. The wheel brings the PDA closer, or zooms the map and scrolls the lists.
    /// </summary>
    private void ReadKeys(PlayerContext now)
    {
        Settings keys = Plugin.Settings;
        if (GamePlayerOwner.IgnoreInput) { ReadMouse(now); return; } // the console, a message or a menu has the keyboard
        if (_gunAgain && (_rules.Mode != PdaMode.TwoHanded || !now.HoldingHandgun))
        {
            _gunAgain = false;
            if (_rules.Mode == PdaMode.TwoHanded) _rules.ToggleHands(now);
        }
        bool inventory = _inventoryKey, number = _numberKey, pressed = Input.GetKeyDown(keys.Key.Value) && !_glance.Waits || _glanceKey || number || _installDraws;
        _inventoryKey = false;
        if (inventory && !pressed && GoesBack(now)) inventory = false;
        else if (inventory && !Plugin.Settings.TabCloses.Value) { inventory = false; RefuseInventory(); }
        if (WeaponComes && !_installDraws)
        {
            // The game would bring the weapon up over the PDA. So the weapon arrives first, and then the PDA comes; pressed once more it stays away.
            if (pressed) { _keyWaits = !_keyWaits; ActionLog.Did($"PDA key while the weapon comes back, {(_keyWaits ? "the PDA comes after it" : "the PDA stays away")}"); }
            pressed = number = false;
        }
        else if (_keyWaits) { _keyWaits = false; pressed |= Time.time < _restoredAt + 3f; _busyUntil = 0f; }
        if (_afterLips > 0f && _rules.Mode == PdaMode.Hidden)
        {
            if (Time.time > _afterLips || pressed) _afterLips = 0f;
            else if (_hands!.HaveWeapon) { _afterLips = 0f; pressed = true; }
        }
        if (pressed && _rules.Mode == PdaMode.Hidden && CarriedPda.IsNeeded)
        {
            _item!.Look(true);
            if (!_item.IsCarried)
            {
                pressed = false;
                _afterLips = 0f;
                ActionLog.Did("PDA key, the player carries no PDA");
                _sounds.Refused();
                Warn("You have no PDA with you");
            }
            else if (_item.Wanted != _swap.Shown && !_swap.IsOn && !now.LongAction)
            {
                // Another one than last time, and its model is not ready yet.
                pressed = false;
                ActionLog.Did("PDA key, the other PDA comes out");
                _swap.Call();
            }
        }
        if (pressed && _swap.IsOn) KeepAway("PDA key");
        else if (pressed && _rules.Mode == PdaMode.Hidden && now.HoldingOtherItem && !_hands!.HaveWeapon && PutsInLips()) { }
        else if ((pressed || inventory) && !now.LongAction)
        {
            string key = _installDraws ? "update from the inventory" : number ? "number key" : pressed ? "PDA key" : "inventory key";
            if (!pressed && _rules.Mode == PdaMode.Hidden) { }
            else if (pressed && !number && !_installDraws && Input.GetKey(keys.HandsModifier.Value) && _rules.Mode == PdaMode.TwoHanded && now.HoldingHandgun)
            {
                _gunAgain = !_gunAgain;
                ActionLog.Did($"key for changing hands, the handgun is still on its way out and {(_gunAgain ? "comes back after that" : "stays away")}");
            }
            else if (pressed && !number && !_installDraws && Input.GetKey(keys.HandsModifier.Value))
            {
                PdaMode before = _rules.Mode;
                _rules.ToggleHands(now);
                ActionLog.Did($"key for changing hands, {before} to {_rules.Mode}{(_rules.Message.Length > 0 ? $", refused: {_rules.Message}" : "")}");
                if (_rules.Message.Length > 0) { _sounds.Refused(); _nextStatus = 0f; }
            }
            else if (pressed && !number && !_installDraws && Input.GetKey(keys.TabModifier.Value))
            {
                if (CanPress || BesideReady) Press(DeviceUnit.For(PdaPages.After(_page, Plugin.Settings.Shows)), "key for the next page", () => Open(PdaPages.After(_page, Plugin.Settings.Shows)));
                else
                {
                    ActionLog.Did($"key for the next page, not possible now ({_rules.Mode}, {_poses.Phase})");
                    if (_rules.Mode == PdaMode.OneHanded) _sounds.Refused();
                }
            }
            // One whole move at a time. Otherwise quick presses start it, and its sound, again and again.
            else if (Time.time >= _busyUntil || (_rules.Mode == PdaMode.Hidden ? _poses.Phase == PosePhase.Hidden && !_restoreWeapon : _poses.Phase == PosePhase.Holding))
            {
                PdaMode before = _rules.Mode;
                _rules.ToggleDraw(now, PutsPistolAway);
                ActionLog.Did($"{key}, {(before == _rules.Mode ? $"nothing to do in {before}" : before == PdaMode.Hidden ? $"taking it out, {_rules.Mode}" : "putting it away")}{(_rules.Message.Length > 0 ? $": {_rules.Message}" : "")}");
                _busyUntil = Time.time + 4.5f; // in case it gets stuck half way
            }
            else ActionLog.Did($"{key}, ignored while it is still moving ({_poses.Phase})");
        }
        else if (pressed || inventory) ActionLog.Did($"{(pressed ? "PDA" : "inventory")} key, not possible during a longer action");
        _longAction = now.LongAction;
        ReadLight();
        ReadTorch();
        ReadPointerKey(now);
        ReadMouse(now);
        if (_screen == null) return;
        ReadBattery(now);
        ReadStick(now);
        bool turnsPage = (keys.Wheel.Value == PdaWheel.Page) != (keys.WheelModifier.Value != KeyCode.None && Input.GetKey(keys.WheelModifier.Value));
        float wheel = Cursor.visible ? 0f : Input.mouseScrollDelta.y;
        if (wheel != 0f && MagazineLoading.HasKey) wheel = 0f;
        if (wheel != 0f) _lastUse = Time.time;
        if (ReadPicks(wheel)) return;
        if (ReadCamera(now, wheel))
        {
            // The glass gets wet there too. Not during a video: the hand that wipes would shake it.
            if (_lens is { IsOpen: true, IsFilming: false }) ReadWipe(now);
            return;
        }
        if (wheel != 0f && !turnsPage && !now.LongAction && UsesWheel && !HandsWork) MoveCloser(wheel * (keys.InvertDistance.Value ? -1f : 1f));
        ReadInspect(now);
        ReadWipe(now);
        // Whoever uses it wants to see it.
        if (_low && !now.LongAction && CanUse && (Pressed(keys) is { } used ? $"{used} key" : turnsPage && wheel != 0f ? "wheel on the page" : null) is { } why) Lower(false, why);
        if (now.LongAction || !(CanUse || BesideReady))
        {
            if (Pressed(keys) is { } early) ActionLog.Did($"{early} key, the PDA is not ready for it ({_rules.Mode}, {_poses.Phase})");
            return;
        }

        // Faster than a thumb: what was pressed before happens first, so this key means what it does on the new page.
        if (_whenPressed != null && (Pressed(keys) != null || Input.GetKeyDown(keys.LevelUp.Value) || Input.GetKeyDown(keys.LevelDown.Value))) RunPressed();

        if (keys.Pinging.Value && keys.Ping.Value != KeyCode.None && !UpdateShows && !(_page == PdaPage.Settings && _screen.Apps.IsPlaying))
            switch (_pingKey.Step(Input.GetKeyDown(keys.Ping.Value), Input.GetKey(keys.Ping.Value), Time.time))
            {
                case HoldKey.Does.Short: Mark(UsesMouse && _page == PdaPage.Map && _screen.InWindow(_pointer.X, _pointer.Y) && !(_screen.Layers.IsOpen && _screen.Layers.Contains(_pointer.X, _pointer.Y)) ? (_pointer.X, _pointer.Y) : null); break;
                case HoldKey.Does.Held: Unmark(); break;
            }

        int turn = (Input.GetKeyDown(keys.Right.Value) ? 1 : 0) - (Input.GetKeyDown(keys.Left.Value) ? 1 : 0);
        if (UpdateShows)
        {
            // It lies over the page, so the keys are for it alone.
            if (turn != 0 && _update.Stage == UpdateStage.Ask) Press(turn > 0 ? Deed.Right : Deed.Left, turn > 0 ? "right key" : "left key", () => PickUpdate(turn < 0));
            else if (OkDown(keys)) Press(Deed.Ok, "OK key", () => AnswerUpdate(null));
            return;
        }
        if (_page == PdaPage.Settings && _screen.Apps.IsPlaying)
        {
            // A game cannot wait for a thumb: it turns at once, and the thumb follows as well as it can, as with the wheel.
            _screen.Apps.Hold(Input.GetKey(keys.Left.Value), Input.GetKey(keys.Right.Value), Input.GetKey(keys.Down.Value));
            bool thrown = Input.GetKeyDown(keys.LevelDown.Value) && _screen.Apps.Throw();
            SnakeWay? across = turn > 0 ? SnakeWay.Right : turn < 0 ? SnakeWay.Left : null, along = Input.GetKeyDown(keys.Up.Value) ? SnakeWay.Up : Input.GetKeyDown(keys.Down.Value) ? SnakeWay.Down : null, way = across ?? along;
            if (across is { } x && along is { } y)
            {
                // Two in one frame: first the one that is a turn now, and then the other.
                if (_screen.Apps.Steer(y)) _screen.Apps.Steer(x);
                else if (_screen.Apps.Steer(x)) _screen.Apps.Steer(y);
            }
            else if (way is { } to) _screen.Apps.Steer(to);
            else if (OkDown(keys)) { _screen.Apps.Press(); _sounds.Pad(); _contentMoves = 3; }
            else if (!thrown) return;
            _lastUse = Time.time;
            if (!CanPress) return;
            Push(way switch { SnakeWay.Right => Deed.Right, SnakeWay.Left => Deed.Left, SnakeWay.Up => Deed.Up, SnakeWay.Down => Deed.Down, _ => thrown ? Deed.Down : Deed.Ok }, true);
            _byWheel = true;
            return;
        }
        bool layers = _page == PdaPage.Map && _screen.Layers.IsOpen;
        if (layers && turn < 0) Press(Deed.Left, "left key", () => { _screen?.Layers.Close("left key"); _contentMoves = 3; });
        else if (turn != 0 && _page == PdaPage.Settings && _screen.Apps.Takes(turn)) Press(turn > 0 ? Deed.Right : Deed.Left, turn > 0 ? "right key" : "left key", () => { if (_page == PdaPage.Settings && _screen!.Apps.Turn(turn)) ActionLog.Goes("moved on Apps", Where); });
        else if (PdaPages.Beside(_page, turn, Plugin.Settings.Shows) != _page) Press(turn > 0 ? Deed.Right : Deed.Left, turn > 0 ? "right key" : "left key", () => { Open(PdaPages.Beside(_page, turn, Plugin.Settings.Shows)); _screen?.Apps.ByKeys(); });
        else if (turn != 0) ActionLog.Did(turn > 0 ? "right key, this is the last page" : "left key, this is the first page");

        int level = _page != PdaPage.Map ? 0 : (Input.GetKeyDown(keys.LevelUp.Value) ? 1 : 0) - (Input.GetKeyDown(keys.LevelDown.Value) ? 1 : 0);
        if (level != 0) Press(level > 0 ? Deed.Up : Deed.Down, level > 0 ? "map level up key" : "map level down key", () => ChangeLevel(level));

        wheel *= keys.InvertScroll.Value ? -1f : 1f;
        if (_held != null || !turnsPage || IsBeside) wheel = 0f; // the mouse button holds something, and the thumb stays with it. Beside the pistol the wheel belongs to the game
        if (wheel != 0f && _page == PdaPage.Settings) RunPressed(); // a click means the line it was on, not the next one there
        if (wheel != 0f && _page switch
        {
            PdaPage.Map => layers && (!UsesMouse || _screen.Layers.Contains(_pointer.X, _pointer.Y)) ? _screen.Layers.Roll(wheel > 0f ? -1 : 1) : _mapShown && ZoomMap(wheel), PdaPage.Tasks => _screen.Tasks.Scroll(-wheel),
            PdaPage.Notices => _screen.Notices.Scroll(-wheel), PdaPage.Stats => _screen.Stats.Scroll(-wheel), _ => _screen.Apps.Roll(wheel > 0f ? -1 : 1),
        })
        {
            // The wheel answers at once, and the thumb follows as well as it can.
            _sounds.Scroll();
            ActionLog.Goes($"wheel on {_page}", Where);
            if (!_presses.IsOnItsWay && CanPress)
            {
                bool map = _page == PdaPage.Map && !layers;
                Push(wheel > 0f ? map ? Deed.ZoomIn : Deed.ScrollUp : map ? Deed.ZoomOut : Deed.ScrollDown);
                _byWheel = true;
            }
        }
        bool select = OkDown(keys);
        if (_page == PdaPage.Map && !layers)
        {
            bool down = Input.GetKeyDown(keys.Down.Value);
            if (select && PdaMap.IsMoved) Press(Deed.Ok, "OK key", FollowPlayer);
            else if (PdaMap.Now != null && Plugin.Settings.LayersList.Value && (down || Input.GetKeyDown(keys.Up.Value))) Press(down ? Deed.Down : Deed.Up, down ? "down key" : "up key", () => { _nextStep = Time.time + 0.32f; if (_page == PdaPage.Map) _screen?.Layers.Open("key"); });
            else if (Pressed(keys) is { } idle and not ("left" or "right" or "map level up" or "map level down")) ActionLog.Did($"{idle} key, nothing to do on the map");
            return;
        }

        // Through the groups of the settings, for whoever does not want to pass every line.
        if (_page == PdaPage.Settings && _screen.Apps.Place == AppPlace.Section && keys.TabModifier.Value != KeyCode.None && Input.GetKey(keys.TabModifier.Value))
        {
            int jump = (Input.GetKeyDown(keys.Down.Value) ? 1 : 0) - (Input.GetKeyDown(keys.Up.Value) ? 1 : 0);
            if (jump != 0) Press(jump > 0 ? Deed.Down : Deed.Up, jump > 0 ? "down key, next group" : "up key, group before", () => { _nextStep = Time.time + 0.5f; if (_page == PdaPage.Settings && _screen!.Options.Cursor.Jump(jump)) ActionLog.Did($"jumped, {Where()}"); });
            return;
        }

        int step = (Input.GetKeyDown(keys.Down.Value) ? 1 : 0) - (Input.GetKeyDown(keys.Up.Value) ? 1 : 0);
        // Still held after the thumb did something else, or since before the screen was on: it goes back to that arrow.
        if (step == 0 && !IsBeside && _whenPressed == null && !_presses.IsDown && !_presses.IsOnItsWay) step = (Input.GetKey(keys.Down.Value) ? 1 : 0) - (Input.GetKey(keys.Up.Value) ? 1 : 0);
        if (step != 0) Press(step > 0 ? Deed.Down : Deed.Up, step > 0 ? "down key" : "up key", () => { _nextStep = Time.time + 0.28f; Go(step); });
        else if (step == 0 && (IsBeside ? ArrowIsHeld : KeepsDown && !_byClick) && _deed is (Deed.Up or Deed.Down) && Time.time >= _nextStep)
        {
            _nextStep = Time.time + 0.09f; // held down: keeps going
            if (Go(_deed == Deed.Down ? 1 : -1)) _sounds.Scroll();
        }
        if (_page == PdaPage.Tasks && select)
            Press(Deed.Ok, "OK key", () => { if (_page == PdaPage.Tasks && _screen!.Tasks.Toggle()) TellTask(); });
        else if (layers && select)
            Press(Deed.Ok, "OK key", () => { if (_page == PdaPage.Map && _screen!.Layers.IsOpen) _screen.Layers.Press(); });
        else if (_page == PdaPage.Settings)
        {
            bool held = Input.GetKey(keys.Select.Value) || keys.Select.Value == KeyCode.Return && Input.GetKey(KeyCode.KeypadEnter);
            HoldKey.Does does = _ok.Step(select, held, Time.time);
            if (does == HoldKey.Does.Short) Press(Deed.Ok, "OK key", () => { if (_page == PdaPage.Settings) _screen!.Apps.Press(); });
            else if (does == HoldKey.Does.Held) Press(Deed.Ok, "OK key held", () => { if (_page == PdaPage.Settings) _screen!.Apps.PressLong(); });
        }
    }

    private readonly HoldKey _ok = new(); // on the fifth page

    /// <summary>The pointer goes as fast as the player is used to from the game.</summary>
    private void ReadSensitivity()
    {
        try
        {
            if (Singleton<EFT.Settings.SettingsManager>.Instance?.Control?.Settings?.MouseSensitivity is not { } setting || setting.Value == _sensitivity) return;
            _sensitivity = setting.Value;
            Plugin.Logger.LogInfo($"The pointer uses the game's mouse sensitivity, {_sensitivity:F2}");
        }
        catch (Exception e) { Plugin.Logger.LogWarning($"Cannot read the game's mouse sensitivity, the pointer keeps {_sensitivity:F2}: {e.Message}"); }
    }

    /// <summary>Wiping the glass: with its key, or by itself when it is hard to read and the player only looks.</summary>
    private void ReadWipe(PlayerContext now)
    {
        Settings keys = Plugin.Settings;
        bool asked = keys.Wipe.Value != KeyCode.None && Input.GetKeyDown(keys.Wipe.Value), can = !now.LongAction && CanPress && !Smokes && _poses.Phase == PosePhase.Holding && !_inspect.IsOn && !HandsAreAsked && _held == null && !_dragging && !_thumb.IsOnItsWay && !_thumb.IsDown;
        if (!asked && !(can && keys.WipeAlone.Value && !(_page == PdaPage.Settings && _screen!.Apps.IsPlaying) && (!_looking || _lens.IsOpen) && !_low && WipeMotion.IsDue(_weather!.Cover, Time.time - _lastUse, Time.time - _lastWipe, keys.WipeAt.Value, keys.WipePause.Value))) return;
        if (!can || _wipe.IsOn) { ActionLog.Did($"wipe key, not possible now ({_rules.Mode}, {_poses.Phase})"); return; }
        _wipe.Start(_weather!.Cover);
        _sounds.Wipe(_wipe);
        ActionLog.Did($"wiping {(_weather!.IsSnow ? "snow" : "rain")} off the glass ({_wipe.Style}, {_wipe.Length:F1} s), {_weather.Cover:P0} wet{(asked ? ", with the key" : "")}");
    }

    /// <summary>From one way to lie to another past a third, in one curve. Two Slerps in a third would each take the shorter way round, and change their mind in the middle.</summary>
    private static Quaternion Turned(Quaternion from, Quaternion past, Quaternion to, float t)
    {
        float a = (1f - t) * (1f - t), one = Quaternion.Dot(from, past) < 0f ? -1f : 1f, other = Quaternion.Dot(past, to) < 0f ? -one : one, b = 2f * t * (1f - t) * one, c = t * t * other;
        return new Quaternion(a * from.x + b * past.x + c * to.x, a * from.y + b * past.y + c * to.y, a * from.z + b * past.z + c * to.z, a * from.w + b * past.w + c * to.w).normalized;
    }

    private void UpdateWipe(float dt, bool atEase)
    {
        if (!_wipe.IsOn) return;
        if (!atEase) { _sounds.BreakOff(); _wipe.Interrupt(dt); return; } // the hand lets go from where it is, and _rightHand ends it
        _wipe.Update(dt);
        if (_wipe.Wiped is { } glove) { _weather!.Wipe(glove); _lastWipe = Time.time; }
    }

    /// <summary>Looking the PDA over. Whatever else the player does with it ends that first.</summary>
    private void ReadInspect(PlayerContext now)
    {
        Settings keys = Plugin.Settings;
        if (Input.GetKeyDown(keys.Inspect.Value) && Input.GetKey(KeyCode.LeftAlt)) LookAtCigarette();
        else if (Input.GetKeyDown(keys.Inspect.Value))
        {
            if (_inspect.IsRunning) { _inspect.End(); ActionLog.Did("inspect key, stopped looking it over"); }
            else if (!now.LongAction && (CanPress || _resting && CanUse) && !HandsAreAsked && !Smokes && _poses.Phase == PosePhase.Holding && !_inspect.IsOn)
            {
                RunPressed();
                _inspect.Start();
                _sounds.Inspect(_inspect);
                ActionLog.Did($"inspect key, looking it over: {_inspect.Way}");
            }
            else ActionLog.Did($"inspect key, not possible now ({_rules.Mode}, {_poses.Phase})");
        }
        else if (_inspect.IsRunning && Pressed(keys) is { } other) { _inspect.End(); ActionLog.Did($"{other} key, stopped looking it over"); }
    }

    /// <summary>With Enter as the OK key the one of the number pad does it too.</summary>
    private static bool OkDown(Settings keys) => Input.GetKeyDown(keys.Select.Value) || keys.Select.Value == KeyCode.Return && Input.GetKeyDown(KeyCode.KeypadEnter);

    /// <summary>The name of the PDA's key that was pressed just now, for the log.</summary>
    private string? Pressed(Settings keys) =>
        Input.GetKeyDown(keys.Left.Value) ? "left" : Input.GetKeyDown(keys.Right.Value) ? "right" : Input.GetKeyDown(keys.Up.Value) ? "up"
        : Input.GetKeyDown(keys.Down.Value) ? "down" : OkDown(keys) ? "OK"
        : _page != PdaPage.Map ? null : Input.GetKeyDown(keys.LevelUp.Value) ? "map level up" : Input.GetKeyDown(keys.LevelDown.Value) ? "map level down" : null;

    /// <summary>
    /// With the setting for it the mouse belongs to the PDA from the moment its screen is on until it is put away. Not while the game shows its
    /// own mouse for a menu, and not while the PDA is out of view because the hands do something else.
    /// </summary>
    /// <remarks>Not while it is lowered either: then the player wants to see where they are going.</remarks>
    internal bool HasMouse => !_low && !HandsWork && !_swing.IsOn && HasButtons;

    /// <summary>The mouse buttons do nothing in the game, also while the PDA is lowered.</summary>
    internal bool HasButtons => (Plugin.Settings.UsesPointer.Value || _lens.IsOpen) && _screen != null && _rules.Mode == PdaMode.TwoHanded && IsUp
        && _poses.DeviceVisible && _lowered < OutOfView && _power.State == ScreenState.On && !Cursor.visible && !GamePlayerOwner.IgnoreInput;

    /// <summary>Its movement too: it moves the pointer, and the player does not turn, unless the look key is held.</summary>
    internal bool UsesMouse => KeepsView && Time.time >= _looksUntil;

    /// <summary>The body does not turn with the mouse. The head still can, with the game's free look key.</summary>
    /// <remarks>With the camera open it is the other way round: the mouse aims it, and the look key brings the pointer.</remarks>
    internal bool KeepsView => HasMouse && Input.GetKey(Plugin.Settings.Look.Value) == _lens.IsOpen;

    /// <summary>The game's free look key is held and the mouse moves: the pointer waits.</summary>
    internal void LooksFreely() => _looksUntil = Time.time + 0.12f;

    private bool _pointerKeyIsOurs; // the last press of the key for the mouse was for the PDA

    /// <summary>The game acts when a key such as the middle mouse button comes up. A press that the PDA took stays with it until then.</summary>
    internal bool KeepsPointerKey => _pointerKeyIsOurs && (Input.GetKey(Plugin.Settings.PointerKey.Value) || Input.GetKeyUp(Plugin.Settings.PointerKey.Value));

    /// <summary>The key that switches the mouse on the PDA on and off. Not in the camera, where the mouse aims, nor while the wheel picks a battery.</summary>
    private void ReadPointerKey(PlayerContext now)
    {
        Settings keys = Plugin.Settings;
        if (keys.PointerKey.Value == KeyCode.None || !Input.GetKeyDown(keys.PointerKey.Value)) return;
        _pointerKeyIsOurs = UsesBothHands && IsUp && _poses.DeviceVisible && _lowered < OutOfView && _power.State == ScreenState.On && !now.LongAction && !_lens.IsOpen && !_picks.IsOpen && !Cursor.visible;
        if (!_pointerKeyIsOurs)
        {
            if (IsOut) ActionLog.Did($"key for the mouse, not possible now ({_rules.Mode}, {_poses.Phase})");
            return;
        }
        keys.UsesPointer.Value = !keys.UsesPointer.Value;
        _lastUse = Time.time;
        _contentMoves = 3;
        _sounds.Pad();
        ActionLog.Did($"key for the mouse, now {(keys.UsesPointer.Value ? "on" : "off")}");
    }

    /// <summary>The pointer goes with the mouse at once. The thumb leans after it, and a click happens when the pad is down.</summary>
    private void ReadMouse(PlayerContext now)
    {
        if (_screen == null) return;
        TellMouse();
        if (_screen.IsBooting)
        {
            _screen.Point(false, _pointer.X, _pointer.Y);
            _pointer.Rest();
            return;
        }
        bool uses = !now.LongAction && UsesMouse && !BatteryIsAsked && !_picks.IsOpen; // the thumb has to come off the pad for that
        if (!uses)
        {
            _dragging = _pointing = false;
            LetGo(false);
            _pointer.Rest();
            _thumb.Steer(0f, 0f);
            if (_screen.Point(!now.LongAction && HasMouse && !_lens.IsOpen, _pointer.X, _pointer.Y)) _contentMoves = 3;
            return;
        }
        if (!_pointing) { _pointing = true; ReadSensitivity(); } // again after every menu: it may have been changed there
        float size = _left?.Scale ?? 1f, distance = _eye != null && _device != null ? Vector3.Distance(_eye.position, _device.transform.position) : 0f;
        float speed = ScreenPointer.PerAxis(_sensitivity, Mathf.Clamp(distance, 0.1f, 0.4f), _screen.Unit.Screen.Width / PdaScreen.PageWidth * size);
        _pointer.Move(Input.GetAxisRaw("Mouse X") * speed, Input.GetAxisRaw("Mouse Y") * speed, Time.unscaledDeltaTime);
        _thumb.Steer(_pointer.LeanX, _pointer.LeanY);
        if (_pointer.MovedX != 0f || _pointer.MovedY != 0f || Input.GetMouseButton(0)) _lastUse = Time.time;

        if (Input.GetMouseButtonDown(0) && _inspect.IsOn)
        {
            // The page may point anywhere now, so this click only brings it back.
            if (_inspect.IsRunning) ActionLog.Did("click, stopped looking it over");
            _inspect.End();
        }
        else if (Input.GetMouseButtonDown(0))
        {
            // What was pointed at counts, also when the mouse or the list moves on before the thumb is down.
            RunPressed();
            bool inWindow = _screen.InWindow(_pointer.X, _pointer.Y);
            ScreenButton? button = _screen.ButtonAt(_pointer.X, _pointer.Y);
            string? task = button == null && _page == PdaPage.Tasks && inWindow ? _screen.Tasks.IdAt(_screen.WindowY(_pointer.Y)) : null;
            _dragging = button == null && _page == PdaPage.Map && inWindow;
            LetGo(false);
            _held = button?.Hold != null || button?.Carry != null ? button : null;
            (float x, float y) = (_pointer.X, _pointer.Y);
            string at = button != null ? button.Name : task != null ? "a task" : _dragging ? "the map" : "an empty place";
            _pressed = $"click on {at} at {x:F0}, {y:F0}";
            _whenPressed = () => Click(button, task, x, y);
            _deed = button?.Does ?? (task != null ? Deed.Choose : Deed.Click);
            (_byClick, _byWheel) = (true, false);
            if (_page == PdaPage.Settings && _screen.Apps.IsPlaying && (CanUse || BesideReady))
            {
                // As with the keys: a game does not wait for the thumb.
                _early = false;
                RunPressed();
                if (CanPress) { Push(_deed); _byWheel = true; }
            }
            else if (_wipe.IsOn || _resting) { _early = false; RunPressed(); } // the thumb is busy, and nobody should wait for it
            else if (!(_early = !CanPress)) Push(_deed);
        }
        _dragging &= Input.GetMouseButton(0) && _page == PdaPage.Map;
        if (_dragging && _mapShown && (_pointer.MovedX != 0f || _pointer.MovedY != 0f) && PdaMap.Pan(_pointer.MovedX, -_pointer.MovedY))
        {
            _contentMoves = 3;
            ActionLog.Goes("map dragged", null, false);
        }
        if (_held != null && !(Input.GetMouseButton(0) && _held.Shown)) LetGo(_whenPressed == null && _held.Shown);
        if (_held != null && _presses.IsDown && _whenPressed == null)
        {
            _held.HoldAt(_pointer.X, _pointer.Y, Time.deltaTime);
            ActionLog.Goes($"holding {_held.Name}", Where, false);
            _contentMoves = 3;
        }
        if (_screen.Point(true, _pointer.X, _pointer.Y)) _contentMoves = 3;
    }

    /// <param name="done">Else it was not pressed yet, or something came in between.</param>
    private void LetGo(bool done)
    {
        ScreenButton? held = _held;
        _held = null;
        if (held?.Release == null) return;
        held.Release(done);
        _contentMoves = 3;
    }

    /// <summary>What the buttons on the screen do.</summary>
    private PdaActions Actions() => new()
    {
        Open = page => { if (!Plugin.Settings.Shows(page)) Refuse("That page is switched off"); else if (page != _page) Open(page); else if (page == PdaPage.Map) FollowPlayer(); else if (page == PdaPage.Settings) _screen?.Apps.Home(); },
        Zoom = notches => { if (_mapShown && PdaMap.Zoom(notches)) { _contentMoves = 3; ActionLog.Goes("map zoomed", Where); } },
        ZoomTo = level => { if (_mapShown && PdaMap.ZoomTo(level)) { _contentMoves = 3; ActionLog.Goes("map zoomed", Where); } },
        // The map goes the other way than the view.
        Pan = (right, up) => { if (_mapShown && PdaMap.Pan(-right, -up)) _contentMoves = 3; },
        Follow = FollowPlayer,
        Shoot = TakePhoto,
        CloseCamera = () => CloseCamera("button"),
        CameraZoom = ZoomCamera,
        Flash = NextFlash,
        CameraKind = ChangeCameraKind,
        Steady = NextSteady,
        Heat = ChangeHeat, Hot = ChangeHot,
        AnswerUpdate = yes => AnswerUpdate(yes),
        PickUpdate = PickUpdate,
        Snake = _snake,
        Blocks = _blocks,
        Has = Has,
        CanPlay = () => !_longAction && (CanUse || BesideReady) && !_low && !UpdateShows && !_lens.IsOpen && !Cursor.visible && !GamePlayerOwner.IgnoreInput,
        GameSound = cue => _sounds.Game(cue),
        Player = _recorder,
    };

    /// <summary>For the log: what the page shows now.</summary>
    private string Where() => _screen == null ? "" : _page switch
    {
        PdaPage.Map when _screen.Layers.IsOpen => $"on {_screen.Layers.Picked}",
        PdaPage.Map => PdaMap.ZoomLevel is { } zoom ? $"zoom {zoom:P0}" : "",
        PdaPage.Tasks => $"task {_screen.Tasks.Index + 1} of {_screen.Tasks.Count}, {_screen.Tasks.Selected?.Name}, scrolled {_screen.Tasks.Place:P0}",
        PdaPage.Notices => $"scrolled {_screen.Notices.Scrolling.Place:P0}", PdaPage.Stats => $"scrolled {_screen.Stats.Scrolling.Place:P0}",
        _ => _screen.Apps.Where,
    };

    private void TellTask() => ActionLog.Did($"task {_screen!.Tasks.Selected?.Name} {(_screen.Tasks.IsOpen ? "opened" : "closed")}");

    private int _known; // entries of the diary that were announced
    private bool _looking, _menu;

    /// <summary>The player has a PDA that could make a sound. It is a real item only with the server part.</summary>
    private bool CanSignal()
    {
        if (!CarriedPda.IsNeeded) return true;
        _item!.Look(true);
        return _item.IsCarried && (!CarriedPda.NeedsBatteries || _item.Source == PowerSource.Charged);
    }

    /// <summary>A signal for new entries of the kinds that the diary shows. Several at once make one signal.</summary>
    private void TellNews()
    {
        IReadOnlyList<Notice> all = _watch!.Notices.All;
        if (all.Count <= _known) return;
        Settings show = Plugin.Settings;
        bool shown = show.ShowDiary.Value && all.Take(all.Count - _known).Any(n => (n.Kind == NoticeKind.Achievement ? show.DiaryAchievements : show.DiaryObjectives).Value);
        bool heard = shown && CanSignal();
        ActionLog.Did($"{all.Count - _known} new in the diary{(!shown ? ", hidden by the diary's switches" : heard ? "" : ", no signal without a PDA that works")}");
        _known = all.Count;
        if (heard) _sounds.Entry();
    }

    /// <summary>Who has the mouse: the PDA, the view, or a menu of the game.</summary>
    private void TellMouse()
    {
        bool menu = Cursor.visible || GamePlayerOwner.IgnoreInput, looking = HasButtons && !_low && !UsesMouse;
        if (menu != _menu) ActionLog.Did(menu ? "a menu of the game is open, the PDA waits" : "the menu of the game is closed, the PDA goes on");
        if (looking != _looking) ActionLog.Did(looking ? "looking around" : "looking around ended");
        (_menu, _looking) = (menu, looking);
    }

    /// <summary>The wheel brings the PDA closer to the eyes or further away. Where it ends up is a setting, so it is remembered.</summary>
    private void MoveCloser(float notches)
    {
        Settings s = Plugin.Settings;
        (float wanted, bool low) = HoldDistance.Turned(s.Distance.Value, _low, notches, s.WheelStep.Value);
        if (low != _low) { Lower(low, "wheel"); return; }
        if (wanted == s.Distance.Value) return;
        s.Distance.Value = wanted;
        ActionLog.Goes("wheel, PDA closer or further", () => $"{Plugin.Settings.Distance.Value:P0} close");
    }

    /// <summary>One notch below the furthest: both hands take it down, nearly out of the view, and the mouse turns the player again.</summary>
    private void Lower(bool low, string why)
    {
        if (_low == low) return;
        _low = low;
        if (low) _inspect.End();
        ActionLog.Did($"{why}, PDA {(low ? "lowered out of the view" : "raised again")}");
    }

    /// <summary>The inventory key was pressed. True: the PDA is in use, so the inventory stays closed.</summary>
    internal bool TakesInventoryKey()
    {
        if (_rules.Mode == PdaMode.Hidden || !IsOut) { KeepAway("inventory key"); return false; }
        _inventoryKey = true; // ReadKeys goes a step back with it, or puts the PDA away
        return true;
    }

    private void RefuseInventory()
    {
        if (_rules.Mode == PdaMode.Hidden) return;
        ActionLog.Did("inventory key, refused: the PDA is out");
        _rules.Refuse("Put the PDA away first");
        _sounds.Refused();
        _nextStatus = 0f;
    }

    /// <summary>The inventory key goes one step back first: out of the camera, a question, the layers list, a page of the apps.</summary>
    /// <returns>False: there is nothing to go back from, so the key puts the PDA away.</returns>
    private bool GoesBack(PlayerContext now)
    {
        if (_screen == null || _low || _picks.IsOpen) return false;
        bool ready = _lens.IsOpen ? CanFilm && (!now.LongAction || IsBeside) : !now.LongAction && (CanUse || BesideReady);
        if (!ready) return false;
        RunPressed(); // pressed faster than a thumb: this key counts from where the one before leads
        if (_screen == null) return false;
        const string key = "inventory key";
        if (_lens.IsOpen) Press(Deed.Back, key, () => CloseCamera(key)); // a video ends and is saved
        else if (UpdateShows)
        {
            if (_update.Stage != UpdateStage.Ask) return false;
            Press(Deed.Back, key, () => AnswerUpdate(false));
        }
        else if (_page == PdaPage.Map && _screen.Layers.IsOpen) Press(Deed.Back, key, () => { _screen?.Layers.Close(key); _contentMoves = 3; });
        else if (_page == PdaPage.Settings && _screen.Apps.HasBack) Press(Deed.Back, key, () => { if (_page == PdaPage.Settings) _screen?.Apps.StepBack(); _contentMoves = 3; });
        else return false;
        return true;
    }

    private string ResetText() => Time.time < _savedUntil ? "Done" : Time.time < _resetUntil ? "Press again" : "Reset";

    /// <summary>Only the second press within a few seconds counts.</summary>
    private void ResetSettings()
    {
        if (Time.time >= _resetUntil) { _resetUntil = Time.time + 4f; ActionLog.Did("reset asked for, waiting for a second press"); return; }
        if (Time.time < _resetUntil - 3.5f) return; // a double click is still the first press
        _resetUntil = 0f;
        _savedUntil = Time.time + 1.5f;
        ActionLog.Did("all settings reset, except the keys");
        Plugin.Settings.Reset();
    }

    // ---- Marks on the map, see Pings.
    private readonly HoldKey _pingKey = new();
    private readonly List<PingView.Spot> _spots = [];
    private readonly List<string> _markers = []; // who has marked something in this raid: each keeps their colour
    private float _pingedAt = -100f;

    /// <param name="at">A point of the page. Null: where the player looks.</param>
    private void Mark((float X, float Y)? at)
    {
        _lastUse = Time.time;
        UnityEngine.Vector3 me = _player!.Position;
        UnityEngine.Vector3? place = null;
        if (at is { } point) { if (_mapShown && PdaMap.Under(_screen!.FromMiddleX(point.X), _screen.FromMiddleY(point.Y)) is { } on) place = new UnityEngine.Vector3(on.x, me.y, on.y); }
        else if (_eye != null) place = PointedAt.Ahead(_eye);
        if (place is not { } there)
        {
            _sounds.Refused();
            Say("Nothing there to mark");
            ActionLog.Did(at == null ? "key for a mark, the player looks at the sky" : "key for a mark, the map does not say what is there");
            return;
        }
        Pings.Tell(Pings.Board.Put(_player.ProfileId ?? "", there.x, there.y, there.z, Time.time));
        string away = PingBoard.Away(UnityEngine.Vector3.Distance(me, there));
        _sounds.Pad();
        Say($"Marked, {away}");
        ActionLog.Did($"marked a place {away} away, {(at == null ? "where the player looks" : "on the map")}");
    }

    private void Unmark()
    {
        if (Pings.Board.TakeBack() is not { } gone) { _sounds.Refused(); Say("No mark of yours"); return; }
        Pings.Tell(gone);
        _sounds.Pad();
        Say("Mark removed");
        ActionLog.Did("mark taken away");
    }

    /// <summary>At the top of the page for a moment.</summary>
    private void Say(string text)
    {
        (_levelText, _levelShownUntil) = (text, Time.time + 2f);
        _contentMoves = 3;
        _nextBars = 0f;
    }

    private void HearPings(Player player)
    {
        List<PdaPing>? news = Pings.Step(player.ProfileId, Time.time);
        if (news == null || !Plugin.Settings.Pinging.Value) return;
        foreach (PdaPing ping in news)
        {
            string text = $"{TaskPage.Plain(OtherPlayers.NameOf(ping.Who))} marked a place, {PingBoard.Away(UnityEngine.Vector3.Distance(player.Position, new UnityEngine.Vector3(ping.X, ping.Y, ping.Z)))} away";
            ActionLog.Did("another player " + text.Substring(text.IndexOf(" marked", StringComparison.Ordinal) + 1));
            // Somebody who keeps pressing the key must not ring all the time.
            if (Time.time < _pingedAt + 2f || !CanSignal()) continue;
            _pingedAt = Time.time;
            _sounds.Entry();
            if (_screen != null && IsUp && _power.State == ScreenState.On) Say(text); else Notify(text);
        }
    }

    private static void Notify(string text) => EFT.Communications.NotificationManager.DisplayMessageNotification(text);

    private void ShowPings()
    {
        _spots.Clear();
        if (_mapShown && Plugin.Settings.Pinging.Value)
        {
            UnityEngine.Vector3 me = _player!.Position;
            void Add(PdaPing ping, string name, int colour)
            {
                var at = new UnityEngine.Vector3(ping.X, ping.Y, ping.Z);
                string away = PingBoard.Away(UnityEngine.Vector3.Distance(me, at));
                _spots.Add(new(at, name.Length > 0 ? $"{name}  {away}" : away, colour));
            }
            foreach (PdaPing ping in Pings.Board.Others)
            {
                if (OtherPlayers.NameOf(ping.Who) is not { } name) continue;
                if (!_markers.Contains(ping.Who)) _markers.Add(ping.Who);
                Add(ping, TaskPage.Plain(name), _markers.IndexOf(ping.Who));
            }
            if (Pings.Board.Own is { } own) Add(own, "", -1);
        }
        if (_screen!.Pings?.Update(_spots, _where) == true) _contentMoves = Math.Max(_contentMoves, 1);
    }

    private readonly Func<UnityEngine.Vector3, UnityEngine.Vector2?> _where = place => PdaMap.OnPage(place);

    private bool ZoomMap(float notches) => UsesMouse ? PdaMap.Zoom(notches, _screen!.FromMiddleX(_pointer.X), _screen.FromMiddleY(_pointer.Y)) : PdaMap.Zoom(notches);

    private void ChangeLevel(int by)
    {
        if (_page != PdaPage.Map || !_mapShown) return;
        MapLevel? level = PdaMap.ChangeLevel(by);
        if (level is not { Changed: true }) _sounds.Refused();
        _levelText = level?.Name ?? "Only one level here";
        _levelShownUntil = Time.time + 2f;
        _contentMoves = 3;
        _nextBars = 0f;
        ActionLog.Did($"map level {(by > 0 ? "up" : "down")}: {_levelText}{(level is { Changed: false } ? ", the last one" : "")}");
    }

    private void FollowPlayer()
    {
        if (!_mapShown || !PdaMap.Follow()) return;
        _contentMoves = 3;
        _levelShownUntil = 0f;
        ActionLog.Did("map follows the player again");
    }

    private void Click(ScreenButton? button, string? task, float x, float y)
    {
        // As any list that opens over a page: a click beside it closes it, and still does what it was meant for.
        if (_screen!.Layers.IsOpen && !_screen.Layers.Contains(x, y)) { _screen.Layers.Close("click beside it"); _contentMoves = 3; }
        if (button != null)
        {
            if (!button.Shown) return;
            button.Press();
            if (!button.HoldsInside) button.HoldAt(x, y, 0f); // a bar: a short click counts too
            if (_held != button) button.Release?.Invoke(true); // the mouse was quicker than the thumb
            _contentMoves = 3;
        }
        else if (task != null && _page == PdaPage.Tasks && _screen.Tasks.Click(task)) TellTask();
    }

    private bool Go(int step)
    {
        bool moved = _page switch { PdaPage.Tasks => _screen!.Tasks.Move(step), PdaPage.Notices => _screen!.Notices.Scroll(step), PdaPage.Stats => _screen!.Stats.Scroll(step), PdaPage.Settings => _screen!.Apps.Move(step), PdaPage.Map => _screen!.Layers.IsOpen && _screen.Layers.Move(step), _ => false };
        if (moved) ActionLog.Goes($"moved on {_page}", Where);
        return moved;
    }

    /// <summary>The thumb is down on a button, and what it was pressed with is still held.</summary>
    private bool KeepsDown => _presses.IsDown && (_byClick ? Input.GetMouseButton(0) && UsesMouse : ArrowIsHeld);

    private bool ArrowIsHeld => _deed switch
    {
        Deed.Up => Input.GetKey(Plugin.Settings.Up.Value), Deed.Down => Input.GetKey(Plugin.Settings.Down.Value), _ => false,
    };

    private void Refuse(string why)
    {
        _rules.Refuse(why);
        _sounds.Refused();
        _nextStatus = _nextBars = 0f;
        ActionLog.Did($"refused: {why}");
    }

    /// <summary>The light on the back. It needs the pistol in the other hand: with both hands on it the PDA is held in front of the eyes.</summary>
    private void ReadTorch()
    {
        Settings keys = Plugin.Settings;
        if (_screen == null || !IsOut || !keys.HasTorch.Value || keys.Torch.Value == KeyCode.None || !Input.GetKeyDown(keys.Torch.Value)) return;
        if (_model.Unit.Lamp == null) return; // the console has none
        if (_rules.Mode != PdaMode.OneHanded) Refuse("The light needs the pistol out");
        else
        {
            _torch = !_torch;
            _sounds.Pad();
            ActionLog.Did($"light on the back {(_torch ? "on" : "off")}");
        }
    }

    /// <summary>After the PDA has been placed: where the lamp is now, and where it shines. With both hands it is the light for videos, and shines where the lens looks.</summary>
    private void UpdateTorch(Transform eye, float dt)
    {
        // On its way down for a reload, and back up, the beam would sweep over the floor and the weapon.
        bool stays = _lowered < 0.08f && (_downFor == Down.No || _comesUp);
        bool on = _torch && Plugin.Settings.HasTorch.Value && _model.Unit.Lamp != null && _rules.Mode == PdaMode.OneHanded && IsUp && _poses.DeviceVisible && _oneHand > 0.6f && stays && HasPower;
        bool films = _lens.Shines && _poses.DeviceVisible && stays;
        if (films != _filmLight) ActionLog.Did($"light for videos {((_filmLight = films) ? "on" : "off")}");
        if (_model.Unit.Lamp is { } lamp) _lamp.Update(on || films, _device!.transform.TransformPoint(At(lamp)), films ? _lensWay : Beam(5f, -3f), Plugin.Settings.TorchLook, dt);
        _body?.Flash(_shines = on || films);
    }

    private static UnityEngine.Vector3 At(System.Numerics.Vector3 place) => new(place.X, place.Y, place.Z);

    /// <summary>
    /// Where the light shines. It is fixed to the case, so it goes wherever the hand turns and moves that. The lamp sits in the back at an angle, which makes up
    /// for how askew the case is held: with the hand at rest it lights the way ahead, a little to the side and down.
    /// </summary>
    /// <param name="down">So far below straight ahead, in degrees.</param>
    /// <param name="aside">And to the right.</param>
    private UnityEngine.Quaternion Beam(float down, float aside)
    {
        static Quaternion Held(Pose pose) => Quaternion.Euler(pose.Pitch, pose.Yaw, pose.Roll);
        Quaternion ahead = Quaternion.Euler(down, aside, 0f);
        Quaternion lamp = Quaternion.Slerp(Quaternion.Inverse(Held(PdaPoses.OneHand)) * ahead, Quaternion.Inverse(Held(PdaPoses.Aim)) * ahead, Mathf.SmoothStep(0f, 1f, _aim));
        return (Quaternion)_device!.transform.rotation * lamp;
    }

    /// <summary>What the back of the PDA looks at. It lies askew in the hand, so mostly it is where the player looks.</summary>
    private UnityEngine.Quaternion Forward(Transform eye) => Quaternion.Slerp(eye.rotation, _device!.transform.rotation, 0.15f);

    /// <summary>
    /// Where the lens looks now. In both hands that is where the player looks. Beside the pistol as well, as long as it is quiet. In a gunfight
    /// it is fixed to the case there, and one hand cannot hold that still: it swings with every turn, step and shot.
    /// </summary>
    private UnityEngine.Quaternion LensWay(Transform eye, float dt)
    {
        float health = Health(), beside = Mathf.SmoothStep(0f, 1f, _oneHand);
        if (_unhurt - health >= Gunfight.Hit) _fight.Begin();
        _unhurt = health;
        float fight = Mathf.SmoothStep(0f, 1f, _fight.Update(dt));
        if (beside <= 0f || !_lens.IsOpen) { _shaky.Reset(); return Forward(eye); }
        Vector3 velocity = _player!.Velocity;
        System.Numerics.Quaternion held = Plain(Beam(1f, 2f)), shaken = _shaky.Update(held, Mathf.Sqrt(velocity.x * velocity.x + velocity.z * velocity.z), dt);
        return Quaternion.Slerp(Forward(eye), new Quaternion(shaken.X, shaken.Y, shaken.Z, shaken.W), beside * fight);
    }

    /// <summary>Somebody has fired. A shot of the player's own goes through the left hand too, and one close by is a gunfight as well.</summary>
    internal void Fired(Player who)
    {
        if (_player == null) return;
        bool own = who.Pointer == _player.Pointer;
        if (own && _lens.IsOpen && _oneHand > 0.5f) _shaky.Shot();
        if (own && _glances && !_lens.IsOpen) EndGlance("the player fires", true);
        if (own || (who.Position - _player.Position).sqrMagnitude < Gunfight.Near * Gunfight.Near) _fight.Begin();
    }

    /// <summary>The PDA is in the left hand and the pistol in the right one.</summary>
    private bool IsBeside => _rules.Mode == PdaMode.OneHanded;

    /// <summary>The camera can be used: as everything else in both hands, and beside the pistol as well.</summary>
    private bool CanFilm => IsBeside ? _poses.Phase == PosePhase.Holding && _oneHand >= 1f && _power.State == ScreenState.On && !_screen!.IsBooting : CanUse;

    /// <summary>This pistol has a scope on it that is a camera of its own, and the game has only one place for such a one.</summary>
    private bool ScopeNeedsIt()
    {
        try { return IsBeside && _player!.ProceduralWeaponAnimation is { } sights && sights != null && sights.ScopeAimTransforms is { Count: > 0 } && sights.CurrentScope is { IsOptic: true }; }
        catch { return false; }
    }

    /// <returns>The camera is open, so all other keys wait.</returns>
    private bool ReadCamera(PlayerContext now, float wheel)
    {
        Settings keys = Plugin.Settings;
        bool key = (keys.HasCamera.Value || _lens.IsOpen) && keys.CameraKey.Value != KeyCode.None && Input.GetKeyDown(keys.CameraKey.Value);
        if (!_lens.IsOpen)
        {
            if (key && (!now.LongAction || IsBeside)) AskCamera("camera key");
            return false;
        }
        if (now.LongAction && !IsBeside || !CanFilm) return true;
        if (key || Input.GetKeyDown(keys.Left.Value)) { Press(key ? Deed.Camera : Deed.Left, key ? "camera key" : "left key", () => CloseCamera("key")); return true; }
        int step = (Input.GetKeyDown(keys.Up.Value) ? 1 : 0) - (Input.GetKeyDown(keys.Down.Value) ? 1 : 0);
        if (step != 0) Press(step > 0 ? Deed.Up : Deed.Down, step > 0 ? "up key" : "down key", () => ZoomCamera(step));
        if (Input.GetKeyDown(keys.Right.Value) && !_lens.IsFilming) Press(Deed.Right, "right key", ChangeCameraKind);
        if (Input.GetKeyDown(keys.LevelUp.Value) && Has(DriveUpdates.Thermal)) Press(Deed.Up, "map level up key", ChangeHeat);
        if (Input.GetKeyDown(keys.LevelDown.Value) && _lens.Heats) Press(Deed.Down, "map level down key", ChangeHot);
        if (wheel != 0f && !IsBeside) // there it belongs to the game
        {
            ZoomCamera(wheel * (keys.InvertScroll.Value ? -1f : 1f));
            _sounds.Scroll();
        }
        bool ok = OkDown(keys);
        if (ok || !UsesMouse && HasMouse && Input.GetMouseButtonDown(0)) Press(Deed.Ok, ok ? "OK key" : "left mouse button", TakePhoto);
        return true;
    }

    private void AskCamera(string why)
    {
        if (_screen == null || !IsOut) return;
        if (_model.Unit.Lens == null) return; // the console has none
        if (UpdateShows) Refuse(_update.What is Recording ? "The download comes first" : "The install comes first");
        else if (!Plugin.Settings.HasCamera.Value) Refuse("The camera is off in the F12 menu");
        else if (ScopeNeedsIt()) Refuse("Not with a scope on the pistol");
        else if (CanFilm && _poses.Phase == PosePhase.Holding) Press(Deed.Camera, why, OpenCamera);
        else ActionLog.Did($"{why}, not possible now ({_rules.Mode}, {_poses.Phase})");
    }

    private void OpenCamera()
    {
        if (_screen == null || _lens.IsOpen) return;
        try
        {
            if (!_lens.Open()) { Refuse("The camera is not ready"); return; }
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"The camera could not be opened: {e}");
            Refuse("The camera does not work");
            return;
        }
        // With the pistol up it is for videos. The key to the right changes that.
        if (IsBeside && !_lens.TakesVideos) _lens.ChangeKind();
        _inspect.End();
        LetGo(false);
        _dragging = false;
        _screen.Viewfinder.Open(_lens.View!, _lens.Last);
        _pointer.Put(_screen.Viewfinder.MiddleX, _screen.Viewfinder.MiddleY);
        _cameraHintUntil = Time.time + 8f;
        _contentMoves = 3;
        ActionLog.Did("camera opened");
    }

    private void CloseCamera(string why)
    {
        if (!_lens.IsOpen) return;
        _lens.Close();
        if (_screen is { IsAlive: true }) _screen.Viewfinder.Close();
        _contentMoves = 3;
        ActionLog.Did($"camera closed, {why}");
    }

    /// <summary>The thermal picture, on a PDA with that update.</summary>
    private void ChangeHeat()
    {
        if (!_lens.IsOpen || !Has(DriveUpdates.Thermal)) return;
        _lens.Heat(!_lens.Heats);
        _contentMoves = 3;
        if (_lens.Heats) _cameraHintUntil = Math.Max(_cameraHintUntil, Time.time + 6f); // it has a key more now
        ActionLog.Did(_lens.Heats ? "thermal picture on" : "thermal picture off");
    }

    /// <summary>Warm is white or black, as on the REAP-IR. It stays so for the next time.</summary>
    private void ChangeHot()
    {
        if (!_lens.IsOpen || !_lens.Heats) return;
        PdaHeat heat = Plugin.Settings.Heat.Value = Plugin.Settings.Heat.Value == PdaHeat.WhiteHot ? PdaHeat.BlackHot : PdaHeat.WhiteHot;
        _contentMoves = 3;
        ActionLog.Did($"thermal picture {heat}");
    }

    private void ChangeCameraKind()
    {
        _lens.ChangeKind();
        _contentMoves = 3;
        ActionLog.Did(_lens.TakesVideos ? "camera takes videos" : "camera takes photos");
    }

    /// <summary>The shutter: a photo, or a video that begins or ends.</summary>
    private void TakePhoto()
    {
        if (_lens.TakesVideos)
        {
            if (_lens.IsFilming) _lens.EndFilm("shutter");
            else if (!_lens.Film(Traders.Place(_player!.Location))) return;
            _contentMoves = 3;
            return;
        }
        if (!_lens.Shoot(Traders.Place(_player!.Location))) return;
        _sounds.Shutter();
        _screen?.Viewfinder.Blink();
        _contentMoves = 3;
        ActionLog.Did("photo taken");
    }

    private void NextFlash()
    {
        PdaFlash flash = Plugin.Settings.Flash.Value = Plugin.Settings.Flash.Value switch { PdaFlash.Off => PdaFlash.On, PdaFlash.On => PdaFlash.Automatic, _ => PdaFlash.Off };
        _contentMoves = 3;
        ActionLog.Did($"camera flash {flash}");
    }

    private void NextSteady()
    {
        PdaSteady steady = Plugin.Settings.Steady.Value = Plugin.Settings.Steady.Value switch { PdaSteady.Off => PdaSteady.On, PdaSteady.On => PdaSteady.Strong, _ => PdaSteady.Off };
        _contentMoves = 3;
        ActionLog.Did($"video stabilizer {steady}");
    }

    private void ZoomCamera(float steps)
    {
        _lens.Turn(steps);
        ActionLog.Goes("camera zoomed", () => $"{_lens.Zoom:F1} x");
    }

    private (float Of, string Text) _zoomText = (-1f, "");

    /// <summary>After the PDA has been placed. It closes as soon as the hands or the screen are needed for something else.</summary>
    private void UpdateCamera(Transform eye, float dt)
    {
        if (_model.Unit.Lens is not { } lens) return;
        try
        {
            if (_lens.IsOpen)
            {
                string? why = !Plugin.Settings.HasCamera.Value ? "it was switched off in the settings" : _lens.IsTaken ? "its camera is gone" : _rules.Mode == PdaMode.Hidden || _poses.Phase != PosePhase.Holding ? "the PDA is put away"
                    : ScopeNeedsIt() ? "the scope on the pistol needs its place"
                    : _power.State != ScreenState.On || _screen!.IsBooting ? "the screen is off" : _lowered >= OutOfView && !IsBeside ? "the PDA is down" : null; // during a reload it hangs in the left hand and films on
                if (why != null) CloseCamera(why);
            }
            if (_rules.Mode != PdaMode.TwoHanded || _poses.Phase != PosePhase.Holding) _lens.GiveBack();
            bool heat = Has(DriveUpdates.Thermal);
            if (_lens.Heats && !heat) _lens.Heat(false); // another PDA
            if (_lens.Update(eye.position, _device!.transform.TransformPoint(At(lens)), _lensWay = LensWay(eye, dt), IsBeside && _fight.Level > 0f, dt)) _contentMoves = 3;
            if (!_lens.IsOpen) return;
            CameraView view = _screen!.Viewfinder;
            if (view.LastShown != _lens.Last) view.Last(_lens.Last);
            Settings keys = Plugin.Settings;
            string note = _lens.Note;
            if (note.Length == 0 && (keys.Hints.Value || Time.time < _cameraHintUntil)) note = $"{(IsBeside ? FootBar.Name(keys.Select.Value) : "Left mouse")}: {(_lens.IsFilming ? "stop" : _lens.TakesVideos ? "video" : "photo")}   {(IsBeside ? _lens.IsFilming ? $"{FootBar.Name(keys.Up.Value)} / {FootBar.Name(keys.Down.Value)}: zoom" : $"{FootBar.Name(keys.Right.Value)}: {(_lens.TakesVideos ? "photos" : "videos")}" : $"{FootBar.Name(keys.Look.Value)}: pointer")}   {FootBar.Name(keys.CameraKey.Value)}: close{(heat ? $"   {FootBar.Name(keys.LevelUp.Value)}: thermal" : "")}{(heat && _lens.Heats ? $"   {FootBar.Name(keys.LevelDown.Value)}: {(keys.Heat.Value == PdaHeat.BlackHot ? "white" : "black")} hot" : "")}";
            if (_zoomText.Of != _lens.Zoom) _zoomText = (_lens.Zoom, $"{_lens.Zoom:F1} x");
            view.Update(_zoomText.Text, note, _lens.TakesVideos, _lens.IsFilming ? _lens.Filmed : null, heat ? _lens.Heats : null, dt);
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"The camera stopped: {e}");
            CloseCamera("it does not work");
        }
    }

    /// <summary>Brightness, with one or two hands. It is written to the settings file once the key is let go.</summary>
    private void ReadLight()
    {
        Settings keys = Plugin.Settings;
        bool visible = _screen != null && IsOut && _poses.DeviceVisible && _power.State == ScreenState.On;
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
        _levelShownUntil = 0f;
        float before = _light ?? keys.Brightness.Value;
        _light = ScreenLight.Step(before, up ? 1 : -1);
        if (_light == before) return;
        _sounds.Scroll();
        ActionLog.Goes("brightness keys", () => ScreenLight.Text(_light ?? Plugin.Settings.Brightness.Value));
    }

    /// <summary>It comes out or is held, wherever that is.</summary>
    private bool IsUp => _poses.Phase is PosePhase.Drawing or PosePhase.Holding;
    /// <summary>The player can see its screen: not in the gear and not lowered.</summary>
    private bool InFrontOfEyes => _poses.DeviceVisible && IsUp && _lowered <= 0f && _down.Now < 0.5f;
    private bool BothHandsWanted => _rules.Mode == PdaMode.TwoHanded && IsUp;

    /// <summary>There is no weapon to look at, so the game's own key for that belongs to the PDA.</summary>
    /// <summary>The key for a look at the gun is the PDA's. Also while the PDA comes or goes and until the gun is back: the game would let the player look at their empty hands.</summary>
    internal bool KeepsExamine => _rules.Mode == PdaMode.TwoHanded || (_restoreWeapon || _missing > 0 || _device != null || _poses.Phase != PosePhase.Hidden) && _hands is { AreEmpty: true };

    internal bool UsesBothHands => _screen != null && _rules.Mode == PdaMode.TwoHanded;

    private bool BothHandsReady => _rules.Mode == PdaMode.TwoHanded && IsUp && (_rightHand >= 1f || _resting) && (_vault <= 0f || Smokes) && !HandsWork;

    /// <summary>The right hand has the PDA aside for the cigarette, or is on its way there or back.</summary>
    private bool Smokes => _smokes || _smoke > 0f;

    /// <summary>The right thumb can use the pad, and the screen shows what it does.</summary>
    private bool CanPress => CanUse && !_wipe.IsOn && !_resting;

    /// <summary>The screen follows keys and clicks. While the right hand wipes the glass it does so without the thumb.</summary>
    private bool CanUse => BothHandsReady && _power.State == ScreenState.On && !_screen!.IsBooting;

    /// <summary>The keys work beside the pistol as well. The mouse belongs to the game there, and what takes both hands still does.</summary>
    private bool BesideReady => IsBeside && _poses.Phase == PosePhase.Holding && _oneHand >= 1f && _lowered < OutOfView && _vault <= 0f && !HandsWork && _power.State == ScreenState.On && !_screen!.IsBooting && !Cursor.visible && !GamePlayerOwner.IgnoreInput;

    private bool IsOut => _device != null && _poses.Phase != PosePhase.Hidden;

    /// <summary>
    /// The player asked for an item in the hands. Healing waits until the PDA is put away; for everything else the
    /// PDA starts to go away now instead of when the item is already there. False: not yet.
    /// </summary>
    internal bool MayTake(Player player, Item? item, Action start)
    {
        if (_startsNow || _player == null || player.Pointer != _player.Pointer || item == null) return true;
        DropWaiting(); // whatever waited, the player wants something else now
        _draws = null;
        if (KeepAway("the hands take something else")) _noRestoreBefore = Time.time + 2f; // it needs a moment to arrive, and is what the player wants
        if (!IsOut)
        {
            // Asked for right after the PDA: the newer wish counts, and the PDA does not come up over it.
            if (Hands.IsHandgun(item)) return true;
            _keyWaits = false;
            if (_installs != null) { ActionLog.Did("update from the inventory given up: something else is taken"); (_installs, _stickPick, _installCloses, _listens) = (null, null, false, null); }
            if (_rules.Mode == PdaMode.Hidden) return true;
            ActionLog.Did("PDA stays away, the hands take something else");
            _rules.Reset();
            _hurried = _lastMode != PdaMode.Hidden;
            _noRestoreBefore = Time.time + 2f;
            return true;
        }
        if (Hands.IsHandgun(item)) return MayDraw(item, start);

        bool heals = item.TryCast<Meds>() != null || item.TryCast<FoodDrink>() != null;
        ActionLog.Did($"PDA makes way for {(heals ? "healing or food" : "another item")}");
        if (_rules.Mode != PdaMode.Hidden) { _rules.Reset(); _hurried = true; }
        else
        {
            _haste = Hurry;
            _poses.PutAway(Hurry, StepsBack);
            if (_poses.DeviceVisible) _sounds.PutAway(Hurry, _poses.Seconds);
        }
        _noRestoreBefore = Time.time + 2f; // the item needs a moment to arrive in the hands
        if (!heals || !_poses.DeviceVisible) return true;
        Wait(start, false);
        return false;
    }

    /// <summary>
    /// The handgun comes out beside the PDA. With an empty chamber the left hand has to pull the slide, and the game does that while it is drawn. So the PDA is
    /// switched off and put down first, and comes back when the gun is loaded. False: not yet.
    /// </summary>
    private bool MayDraw(Item gun, Action start)
    {
        if (!_poses.DeviceVisible || _hands == null || _hands.IsHeld(gun) || !Hands.NeedsLoading(gun)) return true;
        bool stays = _rules.Mode != PdaMode.Hidden;
        if (stays && _lowered < OutOfView)
        {
            ActionLog.Did("PDA is switched off and put down, the handgun has to be loaded");
            if (_downFor == Down.No) _sounds.CancelReach();
            (_downFor, _offUntil) = (Down.Calm, Time.time + 0.7f);
        }
        Wait(start, stays);
        if (stays) (_draws, _drawsUntil) = (gun, Time.time + 5f);
        return false;
    }

    /// <summary>
    /// Something is about to be done with the gun that takes both hands. With the PDA in the left one it is switched off and put down first. In a hurry
    /// there is no time for the button: it goes down as it is, and its screen is still on when it comes back. False: not yet.
    /// </summary>
    internal bool MayUseBothHands(Player.FirearmController gun, string why, bool quick, Action start)
    {
        if (_startsNow || !IsOut || !_poses.DeviceVisible || _hands == null || !_hands.IsHolding(gun) || _lowered >= OutOfView) return true;
        quick |= _lens.IsOpen; // the camera stays on
        if (_waiting != null && _waitsForLowering && (_quick || !quick)) return false; // asked for again while it goes down
        ActionLog.Did($"PDA {(quick ? "goes down at once, with its screen on" : "is switched off and put down")}, for {why}");
        Hands hands = _hands;
        bool beside = _rules.Mode == PdaMode.OneHanded;
        Wait(() => { if (hands.IsHolding(gun)) start(); }, beside);
        if (!beside) return false;
        if (_downFor == Down.No) _sounds.CancelReach();
        _downFor = quick ? Down.Quick : Down.Calm;
        _offUntil = Time.time + 0.7f;
        return false;
    }

    /// <summary>
    /// A magazine is about to be loaded by hand. The PDA is put away for that, and the weapon stays away until it is done. False: not yet.
    /// </summary>
    /// <param name="dropped">Happens instead of the start when the player wants something else meanwhile.</param>
    internal bool MayLoad(Action start, Action dropped)
    {
        if (_startsNow || !IsOut || !_poses.DeviceVisible) return true;
        if (_waiting != null && _dropped != null) { dropped(); return false; } // asked for again while it goes away
        KeepAway("a magazine is loaded");
        ActionLog.Did("PDA is put away, a magazine is loaded");
        if (_rules.Mode != PdaMode.Hidden) { _rules.Reset(); _hurried = true; }
        Wait(start, false);
        _dropped = dropped;
        return false;
    }

    /// <summary>The caliber of the weapon that waits behind the PDA.</summary>
    internal string? StowedCaliber => IsOut || _restoreWeapon ? _hands?.StowedCaliber() : null;

    private Action? _dropped;

    /// <summary>What waits for the hands to be free will not happen.</summary>
    private void DropWaiting()
    {
        Action? dropped = _dropped;
        (_waiting, _dropped) = (null, null);
        dropped?.Invoke();
    }

    private void Wait(Action start, bool forLowering)
    {
        DropWaiting();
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
        (_waiting, _dropped) = (null, null);
        if (_waitsForLowering) _lowerUntil = Time.time + 0.3f;
        else _noRestoreBefore = Time.time + 2f;
        _startsNow = true;
        try { start(); }
        catch (Exception e) { Plugin.Logger.LogError($"Starting the held back action failed: {e}"); }
        finally { _startsNow = false; }
    }

    /// <summary>A thumb goes to the button that is for this on the device, and it happens when the button is down. The hand beside the pistol holds the PDA alone, so there it happens at once.</summary>
    private void Press(Deed deed, string name, Action then)
    {
        // Pressed faster than a thumb can: what is still on its way happens now, so no key press gets lost.
        RunPressed();
        _whenPressed = then;
        _pressed = name;
        _deed = deed;
        _lastUse = Time.time;
        _byWheel = _byClick = false;
        if (IsBeside)
        {
            RunPressed();
            _feel.Press(-0.7f, deed switch { Deed.Up => 1f, Deed.Down => -1f, _ => 0f }, 0.8f);
        }
        else if (_wipe.IsOn || _resting) RunPressed(); else Push(deed, true);
    }

    /// <summary>The left hand is on the PDA and its thumb has nothing else to do.</summary>
    private bool LeftIsFree => !_inRightHand && !_smoker.Busy && !_smokes && !_reach.IsOn && _power.IsLit && _power.Thumb is { Hover: < 0.05f };

    /// <summary>Sends the thumb there that is for that button. The other one goes back to its rest.</summary>
    /// <param name="quick">Something waits for it.</param>
    private void Push(Deed deed, bool quick = false)
    {
        (int key, ThumbSpot spot) = ArmPoser.Unit.Button(deed);
        PadThumb thumb = _thumb;
        if (key >= 0 && ArmPoser.Unit.Keys[key].Left)
        {
            if (LeftIsFree) thumb = _leftThumb;
            else key = -1; // the pad does the same
        }
        if (_presses != thumb) _presses.Cancel();
        _presses = thumb;
        _deed = deed;
        if (deed == Deed.Click) thumb.StartHere(); else thumb.Start(spot, key, quick);
    }

    private void ResetThumbs()
    {
        _thumb.Reset();
        _leftThumb.Reset();
        _presses = _thumb;
    }

    private void RunPressed()
    {
        Action? then = _whenPressed;
        _whenPressed = null;
        if (then == null) return;
        ActionLog.Did(_pressed);
        _sounds.Pad(); // every press of the pad sounds the same: keys, OK and clicks
        then();
    }

    private void Open(PdaPage page)
    {
        CloseCamera("another page");
        ActionLog.Did($"page {_page} to {page}");
        _page = page;
        _tasks.Refresh();
        _screen!.Show(_page);
        _contentMoves = 3;
    }

    /// <summary>The PDA lies on a number key of the game, and that was pressed.</summary>
    internal void AskByNumberKey(Player player, Item pda)
    {
        if (_player == null || player.Pointer != _player.Pointer) return;
        bool other = InHands is { } unit && PdaItem.UnitOf(pda.StringTemplateId) != unit;
        if (other || _rules.Mode == PdaMode.Hidden) { _item?.Ask(pda); _item?.Look(true); } // at once, it lies ready and is out before the next look
        if (!other) _numberKey = true; // the other one takes its place by itself, see UpdateSwap
    }

    /// <summary>The device that is out and stays out.</summary>
    private PdaUnit? InHands => _rules.Mode == PdaMode.Hidden || _swap.IsOn ? null : _model.Unit.Kind;

    private static void Warn(string text) => EFT.Communications.NotificationManager.DisplayWarningNotification(text, EFT.Communications.ENotificationDurationType.Default);

    /// <summary>A battery change was asked for a moment ago and waits for the hands.</summary>
    private bool BatteryIsAsked => Time.time - _changeAsked < 4f;
    private bool StickIsAsked => Time.time - _stickAsked < 4f;
    private bool HandsAreAsked => BatteryIsAsked || StickIsAsked;

    /// <summary>The hands are at the battery or at the USB stick, and nothing else can be done with them.</summary>
    private bool HandsWork => _change.IsOn || _stick.IsOn;

    /// <summary>Both hands hold the PDA in front of the eyes and do nothing else, so they can begin something longer.</summary>
    private bool HandsCanBegin(PlayerContext now) => !now.LongAction && _rules.Mode == PdaMode.TwoHanded && _rules.Visible && _poses.Phase == PosePhase.Holding && _rightHand >= 1f && !_resting && _vault <= 0f && _lowered <= 0f && _down.Now < 0.4f
        && !_wipe.IsOn && !_inspect.IsOn && !Smokes && !_smoker.Busy && !_reach.IsOn && !_hands!.IsReaching && !_hands.IsVaulting && (StickIsAsked ? _thumb.IsNearlyHome && _leftThumb.IsNearlyHome : _thumb.IsIdle && _leftThumb.IsIdle) && _power.Thumb.Hover <= 0f && _waiting == null && !_swap.IsOn && !_screen!.IsBooting;

    /// <summary>What needs the hands while they are at work, or null. A hit does as well: bleeding and hunger take less than this at once.</summary>
    private string? NeedsHands(PlayerContext now, PdaMode mode)
    {
        float health = Health(), lost = _health - health;
        _health = health;
        return mode != PdaMode.TwoHanded || _poses.Phase != PosePhase.Holding ? "the PDA goes away" : now.LongAction || !_rules.Visible || _hands!.IsVaulting || _reach.IsOn || _hands.IsReaching || _waiting != null ? "the hands are needed"
            : lost >= 3f ? $"hit, {lost:F0} health" : null;
    }

    /// <summary>The key for the battery. It waits a few seconds for the hands to be ready, and brings the PDA up when it was lowered. When it gives up, it says so.</summary>
    private void ReadBattery(PlayerContext now)
    {
        if (!CarriedPda.NeedsBatteries) return;
        Settings keys = Plugin.Settings;
        KeyCode key = keys.ChangeBattery.Value;
        bool pressed = key != KeyCode.None && Input.GetKeyDown(key) && !HandsWork && IsOut, held = key != KeyCode.None && Input.GetKey(key);
        if (pressed)
        {
            if (now.LongAction)
            {
                ActionLog.Did("battery key, not possible during a longer action");
                if (!_player!.IsInventoryOpened) { _sounds.Refused(); Warn("Your hands are busy"); }
                return;
            }
            if (_rules.Mode != PdaMode.TwoHanded) { ActionLog.Did("battery key, not with the pistol out"); _sounds.Refused(); Warn("Changing the battery needs both hands"); return; }
        }
        HoldKey.Does does = _batteryKey.Step(pressed, held, Time.time);
        // Who turns the wheel at once wants to choose.
        if (_batteryKey.Waits && held && Input.mouseScrollDelta.y != 0f) { _batteryKey.Forget(); does = HoldKey.Does.Held; }
        if (does != HoldKey.Does.Nothing && (HandsWork || !IsOut || now.LongAction || _rules.Mode != PdaMode.TwoHanded || _player!.IsInventoryOpened)) does = HoldKey.Does.Nothing;
        if (does == HoldKey.Does.Held && held && OpenPicks()) return;
        if (does != HoldKey.Does.Nothing)
        {
            // It would be in the way of the hand when the back is up.
            if (StickIsHere && _update.NeedsDrive) { ActionLog.Did("battery key, something is being installed"); _sounds.Refused(); Warn("The install comes first"); return; }
            if (_item!.BestAtHand() == null)
            {
                bool fine = _item.Source == PowerSource.Charged;
                ActionLog.Did($"battery key, no {(fine ? "fuller" : "charged")} battery at hand");
                _sounds.Refused();
                Warn(fine ? "No fuller battery in your pockets, rig or backpack" : "No charged battery in your pockets, rig or backpack");
                return;
            }
            ActionLog.Did("battery key");
            if (StickIsHere)
            {
                // It would be in the way of the hand when the back is up, so it comes out first.
                (_batteryPick, _batteryNext, _stickAsked, _stickWaits, _lastUse) = (_item.BestAtHand()!.Value.Item, true, Time.time, true, Time.time);
                CloseCamera("the battery is changed");
                Lower(false, "battery key");
                _inspect.End();
            }
            else AskBattery(null);
        }
        if (HandsWork) return;
        if (_batteryNext && !StickIsAsked)
        {
            _batteryNext = false;
            if (!StickIsHere && _batteryPick is { } next && _rules.Mode == PdaMode.TwoHanded) AskBattery(next);
        }
        if (!BatteryIsAsked)
        {
            if (!_changeWaits) return;
            _changeWaits = false;
            ActionLog.Did($"battery change given up: {_rules.Mode}, {_poses.Phase}, right hand {_rightHand:F1}, aside {_vault:F1}, lowered {_lowered:F1} {_down.Now:F1}, looking it over {_inspect.IsOn}, smoking {Smokes || _smoker.Busy}, reaching {_reach.IsOn || _hands!.IsReaching}, thumbs at rest {_thumb.IsIdle} {_leftThumb.IsIdle} {_power.Thumb.Hover <= 0f}, waiting {_waiting != null}, other device {_swap.IsOn}");
            if (_rules.Mode != PdaMode.TwoHanded || _poses.Phase != PosePhase.Holding) return;
            _sounds.Refused();
            Warn("Your hands are busy");
            return;
        }
        // These end by themselves, and it comes right after them.
        if (_poses.Phase == PosePhase.Drawing || _wipe.IsOn || _screen!.IsBooting) _changeAsked = Time.time;
        if (!HandsCanBegin(now)) return;
        _changeAsked = -100f;
        _changeWaits = false;
        (Item Item, BatteryShape Shape)? take = _batteryPick is not { } picked ? _item!.BestAtHand() : _item!.ShapeOf(picked) is { } shape ? (picked, shape) : null;
        _batteryPick = null;
        if (take is not { } best) return; // gone in the meantime
        (_held, _dragging, _early) = (null, false, false);
        _fresh = best.Item;
        _health = Health();
        _changeSince = Time.time;
        _change.Start(_item.ShapeInside, best.Shape, !CoverIsLost, BatteryChange.Taps((float)_chance.NextDouble()), PdaCondition.CoverHolds(ShownWear));
        ActionLog.Did($"battery change: {_change.Old?.ToString() ?? "nothing"} out, {best.Shape} in, {_change.Seconds:F1} s");
    }

    private void AskBattery(Item? pick)
    {
        _batteryPick = pick;
        RunPressed();
        CloseCamera("the battery is changed");
        _changeAsked = _lastUse = Time.time; // a hand that rests comes back for it
        _changeWaits = true;
        (_stickAsked, _stickWaits) = (-100f, false);
        Lower(false, "battery key");
        _inspect.End();
    }

    /// <summary>The battery key is held: what is carried is shown to choose from, as the game does it with magazines. False: a press does the same.</summary>
    private bool OpenPicks()
    {
        ForgetLostStick();
        bool drives = DriveUpdates.Any && _model.Unit.Usb != null && !InHideout && (_stickIn == null || StickIsHere);
        _pickable = _item!.Picks(drives, StickIsHere && !_usedUp ? _drive : null, IsKnown(), out int start);
        if (_pickable.Count == 0 || !_picks.Open(_pickable, start, _player!.InventoryController, _item.Pda)) return false;
        ActionLog.Did($"battery key held, to choose from: {string.Join(", ", _pickable.Select(p => p.Pick.Text))}");
        _picksSince = Time.frameCount;
        _lastUse = Time.time;
        _screen!.Apps.StopGame();
        _contentMoves = 3;
        _sounds.Scroll();
        return true;
    }

    /// <summary>Closes it without a choice when something else needs the player.</summary>
    private void CheckPicks(PlayerContext now)
    {
        if (!_picks.IsOpen || IsOut && _screen != null && _rules.Mode == PdaMode.TwoHanded && !now.LongAction && !HandsWork && !_player!.IsInventoryOpened && !Cursor.visible && !GamePlayerOwner.IgnoreInput) return;
        ActionLog.Did("the window for batteries closes, nothing chosen");
        _picks.Close();
    }

    /// <summary>The wheel and the arrow keys choose, and letting go of the key takes it. True: the keys are for nothing else now.</summary>
    private bool ReadPicks(float wheel)
    {
        if (!_picks.IsOpen) return false;
        Settings keys = Plugin.Settings;
        _lastUse = Time.time;
        _picks.Follow();
        if (_picksSince == Time.frameCount) return true; // the turn of the wheel that opened it
        int step = wheel < 0f || Input.GetKeyDown(keys.Right.Value) || Input.GetKeyDown(keys.Down.Value) ? 1 : wheel > 0f || Input.GetKeyDown(keys.Left.Value) || Input.GetKeyDown(keys.Up.Value) ? -1 : 0;
        if (step != 0)
        {
            _picks.Choose(BatteryPick.Move(_picks.At, step, _pickable.Count));
            _sounds.Scroll();
        }
        if (Input.GetKey(keys.ChangeBattery.Value)) return true;
        int at = _picks.At;
        _picks.Close();
        if (at >= _pickable.Count) { ActionLog.Did("battery key let go, cancelled"); return true; }
        (Pick pick, Item item) = _pickable[at];
        ActionLog.Did($"battery key let go, chosen: {pick.Text}");
        if (pick.Drive is { } drive)
        {
            // From here it is the same as from the inventory: a drive that is in comes out first.
            (_installs, _installUntil) = (drive, Time.time + 8f);
        }
        else if (StickIsHere)
        {
            // It would be in the way of the hand when the back is up.
            (_batteryPick, _batteryNext, _stickAsked, _stickWaits) = (item, true, Time.time, true);
            Lower(false, "battery key");
            _inspect.End();
        }
        else AskBattery(item);
        return true;
    }

    /// <summary>The key for the USB stick: plugs it in, or pulls out the one that is in. It waits for the hands as the battery key does.</summary>
    private void ReadStick(PlayerContext now)
    {
        Settings keys = Plugin.Settings;
        if (DriveUpdates.Any && keys.StickKey.Value != KeyCode.None && Input.GetKeyDown(keys.StickKey.Value) && !HandsWork && !BatteryIsAsked && IsOut)
        {
            ForgetLostStick();
            string? not = _model.Unit.Usb == null ? "This device has no USB port" : InHideout ? "Plug it into your PDA during a raid" : _stickIn != null && !StickIsHere ? "The USB drive is in your other tablet" : now.LongAction ? "Your hands are busy" : _rules.Mode != PdaMode.TwoHanded ? "The USB drive needs both hands" : _stickIn == null && DriveAtHand() == null ? _item?.HasUnknownDrive == true ? "Examine the USB drive first" : "You have no USB drive for the PDA" : null;
            if (not != null)
            {
                ActionLog.Did($"USB stick key, not possible: {not}");
                if (!_player!.IsInventoryOpened) { _sounds.Refused(); Warn(not); }
                return;
            }
            ActionLog.Did("USB stick key");
            (_installs, _stickPick) = (null, null);
            RunPressed();
            CloseCamera("the USB stick");
            _stickAsked = _lastUse = Time.time;
            _stickWaits = true;
            Lower(false, "USB stick key");
            _inspect.End();
        }
        if (HandsWork) { _neededAt = Time.time; return; }
        PullOut(now);
        if (!StickIsAsked)
        {
            if (!_stickWaits) return;
            _stickWaits = false;
            ActionLog.Did($"USB stick given up: {_rules.Mode}, {_poses.Phase}, right hand {_rightHand:F1}, aside {_vault:F1}");
            if (_rules.Mode != PdaMode.TwoHanded || _poses.Phase != PosePhase.Holding) return;
            _sounds.Refused();
            Warn("Your hands are busy");
            return;
        }
        if (_poses.Phase == PosePhase.Drawing || _wipe.IsOn || _screen!.IsBooting) _stickAsked = Time.time; // these end by themselves
        if (!HandsCanBegin(now)) return;
        bool goesIn = !StickIsHere;
        DriveUpdate? drive = !goesIn ? _drive : _stickPick is { } picked && _item?.Carries(picked) == true ? picked : DriveAtHand();
        _stickPick = null;
        _stickAsked = -100f;
        _stickWaits = false;
        if (drive == null) return; // dropped in the meantime
        _drive = drive;
        (_held, _dragging, _early) = (null, false, false);
        _health = Health();
        _stickSince = Time.time;
        _stick.Start(goesIn, drive.Drive, Time.time % 6.28f, StickMotion.Pick((float)_chance.NextDouble(), _stick.Style, goesIn));
        ActionLog.Did($"USB stick ({_stick.Drive}, {drive.Name}): {(_stick.GoesIn ? "in" : "out")}, {_stick.Style}, {_stick.Seconds:F1} s");
    }

    /// <summary>The drive in the PDA has done what it was plugged in for.</summary>
    private bool StickIsThrough => _update.IsThrough && _unread == null;
    private const float LeavesAfter = 1.2f;
    private float _neededAt; // the last time that the drive was needed, or the hands were at it

    /// <summary>A drive that has nothing more to do is pulled out by itself, as soon as both hands are free. When something comes between, it is tried again.</summary>
    private void PullOut(PlayerContext now)
    {
        if (!StickIsHere || !StickIsThrough || !_update.LetsGo) { _neededAt = Time.time; return; }
        if (StickIsAsked || BatteryIsAsked || _installs != null || Time.time - _neededAt < LeavesAfter || _picks.IsOpen || _lens.IsOpen || _player!.IsInventoryOpened || _screen!.Apps.IsPlaying) return;
        if (_resting && !_low && _rules.Mode == PdaMode.TwoHanded) _lastUse = Time.time; // the right hand comes back for it
        if (!HandsCanBegin(now)) return;
        ActionLog.Did("the USB stick is not needed any more");
        (_stickAsked, _stickWaits, _stickPick) = (Time.time, true, null);
    }

    /// <summary>"Install" in the menu of a USB drive in the inventory, or the drive was dragged onto a PDA.</summary>
    /// <param name="onto">That PDA. Null: the one that needs it.</param>
    internal void AskToInstall(DriveUpdate update, Item? onto = null)
    {
        ForgetLostStick();
        string? not = _player == null || _item == null || InHideout ? "Plug it into your PDA during a raid" : !_item.Carries(update) ? _item.HasUnknownDrive ? "Examine the USB drive first" : "Take the USB drive with you first" : _stickIn != null && !GivesWay(onto) ? _update.NeedsDrive ? "The install comes first" : "The USB drive is in your other tablet" : null;
        if (not == null)
        {
            _item!.Look(true);
            if (!_item.IsCarried) not = "You have no PDA with you";
            else if (onto != null && !_item.Holds(onto.Id)) not = "Take the PDA with you first";
            else if (onto != null && update is not Recording && Installed.Has(onto.Id, update)) not = "This PDA has that already";
        }
        ActionLog.Did($"update {(onto == null ? "chosen" : "dragged onto a PDA")} in the inventory, {update.Name}{(not == null ? "" : $", not possible: {not}")}");
        if (not != null) { _sounds.Refused(); Warn(not); return; }
        // Of two PDAs it is meant for the one that does not have it yet.
        if (onto != null) { _item!.Ask(onto); _item.Look(true); }
        else if (update is not Recording && _item!.PdaId is { } id && Installed.Has(id, update) && _item.Without(update, Installed) is { } other) { _item.Ask(other); _item.Look(true); }
        (_installs, _installUntil) = (update, Time.time + 8f);
    }

    /// <summary>The drive that is in there now comes out by itself for the next one, unless it is being read.</summary>
    private bool GivesWay(Item? onto) => !_update.NeedsDrive && _stickPda == (onto?.Id ?? _item?.PdaId);

    /// <summary>The player could listen to a drive that lies there: during a raid, with a PDA.</summary>
    internal bool CanListen(Player? who)
    {
        if (!DriveUpdates.Any || !CarriedPda.IsNeeded || who == null || who != _player || _item == null || InHideout) return false;
        _item.Look();
        return _item.IsCarried;
    }

    /// <summary>LISTEN at a drive that lies there. The game takes it as with its own line, then the PDA comes out and it goes in.</summary>
    internal void Listen(Recording what, string id, Action take)
    {
        ActionLog.Did($"listen to {what.Name}");
        _listens = (what, id, Time.time + TakenWithin);
        take();
    }

    private const float TakenWithin = 6f;

    private void UpdateListen()
    {
        if (_listens is not { } asked) return;
        if (_item?.HasDrive(asked.Id) == true)
        {
            _listens = null;
            AskToInstall(asked.What);
        }
        else if (Time.time > asked.Until)
        {
            _listens = null;
            ActionLog.Did("listen: the game did not take the drive");
        }
    }

    /// <summary>Until the PDA is out in both hands: closes the inventory, takes it out, and leaves a handgun out of it. Then the drive goes in as with its key.</summary>
    private void UpdateInstall(PlayerContext now)
    {
        if (_installs is not { } update) return;
        if (Time.time > _installUntil) { GiveUp("the hands were not free in time"); return; }
        if (_player!.IsInventoryOpened)
        {
            if (!_installCloses) _hands!.CloseInventory();
            _installCloses = true;
            return;
        }
        _installCloses = false;
        if (now.LongAction || _swap.IsOn) return;
        if (_rules.Mode == PdaMode.Hidden)
        {
            // Right after the PDA was put away: the weapon stays where it is, or if it is on its way already, that ends first.
            if (_poses.Phase != PosePhase.Hidden || _waiting != null || WeaponComes) return;
            _installDraws = true;
            _busyUntil = 0f;
            return;
        }
        if (_rules.Mode == PdaMode.OneHanded) { _rules.ToggleHands(now); return; }
        if (_device == null || _poses.Phase is not (PosePhase.Drawing or PosePhase.Holding)) return;
        if (_stickIn != null || _stick.IsOn)
        {
            // The one that is in comes out first.
            if (_stick.IsOn) _installUntil = Time.time + 8f;
            else if (!StickIsHere) GiveUp("a drive is in the other PDA");
            else if (!_stickWaits)
            {
                (_stickAsked, _stickWaits, _lastUse) = (Time.time, true, Time.time);
                Lower(false, "the drive before comes out");
            }
            return;
        }
        (_installs, _stickPick, _stickAsked, _stickWaits, _lastUse) = (null, update, Time.time, true, Time.time);
        Lower(false, "update from the inventory");

        void GiveUp(string why)
        {
            ActionLog.Did($"update from the inventory given up: {why}");
            (_installs, _installCloses) = (null, false);
            (_stickAsked, _stickWaits) = (-100f, false);
            _sounds.Refused();
            Warn("Your hands are busy");
        }
    }

    private bool _installCloses;
    private float _restoredAt = -100f, _nextAsk;
    private const int AsksAgain = 5;
    private int _missing; // so often it may still be asked for, until it is seen in the hands

    /// <summary>The weapon was given back, but the game may have dropped that. Then it is asked again, or the hands would stay empty.</summary>
    private void CheckWeapon(PdaMode mode, PlayerContext now)
    {
        if (mode != PdaMode.Hidden || !_hands!.AreEmpty) { _missing = 0; return; }
        if (Time.time < _nextAsk) return;
        _nextAsk = Time.time + 0.5f;
        if (!_hands.IsMissing || !_hands.MayRestore(now) || _hands.IsVaulting || Time.time < _hands.LoadedAt || Time.time < _noRestoreBefore) return;
        _missing--;
        _hands.AskAgain();
        GunGrip.Begin(_player!);
        _restoredAt = Time.time;
    }

    /// <summary>The game was asked for the weapon and it is not in the hands yet.</summary>
    private bool WeaponComes => Time.time < _restoredAt + 2f && _rules.Mode == PdaMode.Hidden && _hands!.AreEmpty;

    /// <summary>Goes on with the USB stick, or ends that when the hands are needed or the player is hit.</summary>
    private void UpdateStick(PlayerContext now, PdaMode mode, float dt)
    {
        if (!_stick.IsOn) return;
        if (NeedsHands(now, mode) is { } why)
        {
            if (!_stick.IsEnding) ActionLog.Did($"USB stick broken off: {why}");
            _stick.End(why[0] == 'h' ? 2.5f : 7f);
        }
        if (_stick.Step(dt))
        {
            (_stickIn, _stickPda) = _stick.GoesIn ? (_model.Unit.Kind, PdaId) : ((PdaUnit?)null, "");
            _usedUp = false;
            ActionLog.Did(_stick.GoesIn ? "the USB stick is in" : "the USB stick is out");
            if (_stick.GoesIn && _drive is Recording said)
            {
                if (HasPower) Read(said);
                else
                {
                    _unread = said;
                    ActionLog.Did($"player: {said.Name} waits for power");
                }
            }
            else if (_stick.GoesIn)
            {
                DriveUpdate what = _drive!;
                _updateOf = PdaId;
                _asks = true;
                _foundAt = Time.time + FindsAfter;
                _update.Plugged(what, Installed.Has(_updateOf, what));
                ActionLog.Did($"update: {_update.Stage}, {what.Name}");
            }
            else
            {
                _update.Unplugged();
                _unread = null;
                UseUp();
                if (_update.Stage == UpdateStage.Stopped) { _sounds.Refused(); ActionLog.Did("update: stopped, the USB stick was taken out"); }
            }
        }
        foreach ((float _, StickCue cue) in _stick.Heard) _sounds.Stick(cue);
        if (_stick.IsOn) return;
        ActionLog.Did($"USB stick over after {Time.time - _stickSince:F1} s");
        _lastUse = Time.time;
    }

    /// <summary>A drive with a recording is in and the PDA has power: it loads the recording, see UpdateUpdate. One that it has already plays at once.</summary>
    private void Read(Recording said)
    {
        _unread = null;
        if (PdaPlayer.Has(PdaId, said)) { Hear(said); return; }
        _updateOf = PdaId;
        _asks = true;
        _foundAt = Time.time + FindsAfter;
        _update.Plugged(said, false);
        ActionLog.Did($"player: {said.Name} is being loaded");
    }

    /// <summary>The recording is loaded: the PDA saves it and plays it.</summary>
    private void Hear(Recording said)
    {
        bool had = PdaPlayer.Has(PdaId, said);
        if (_recorder.Plugged(said, PdaId))
        {
            // Saved on the PDA, so the drive is spent: it is seen in the port until it is pulled out. One that brought nothing new stays.
            if (!had) { _spent = said; UseUp(); }
            if (CarriedPda.IsNeeded && Recordings.IsTutorial(_player?.Location)) PdaPlayer.KeepAfterTutorial(said, _player!.ProfileId);
            ShowPlayer();
        }
        else { _sounds.Refused(); Warn("The recording cannot be played"); }
    }

    /// <summary>The player comes up by itself, as after a drive with a recording.</summary>
    private void ShowPlayer()
    {
        if (!Plugin.Settings.Shows(PdaPage.Settings)) return; // it is heard all the same
        if (_page != PdaPage.Settings) Open(PdaPage.Settings);
        _screen!.Apps.OpenPlayer(false);
        _contentMoves = 3;
    }

    /// <summary>Every frame: the recording goes on wherever the PDA is held, but not without power and not in the pocket.</summary>
    private void UpdatePlayer()
    {
        bool runs = _screen != null && _rules.Mode != PdaMode.Hidden && HasPower && !_screen.IsBooting;
        if (!_tookOver && _player != null && CarriedPda.IsNeeded && PdaId.Length > 0)
        {
            _tookOver = true;
            if (!Recordings.IsTutorial(_player.Location)) PdaPlayer.TakeOver(_player.ProfileId, PdaId);
        }
        if (_unread != null && _stickIn == null) _unread = null;
        // With power back it starts up first, and that would stop the recording.
        if (!runs || !_power.IsLit) _darkUntil = Time.time;
        if (_unread != null && StickIsHere && PdaId.Length > 0 && Time.time > _darkUntil + 0.5f) Read(_unread);
        if (runs && _page == PdaPage.Settings && _screen!.Apps.Place == AppPlace.Player) _recorder.Look(PdaId);
        _recorder.Began ??= what => { if (_player != null && HeardTape.Began(what, _player, InHideout) is { } note) Warn(note); };
        _recorder.Update(PdaId, runs);
    }

    private bool _folderFailed, _tookOver;
    private Func<Recording, bool>? _hasRecording; // kept: made anew it would be garbage in every frame
    private bool HasRecording(Recording what) => PdaPlayer.Has(PdaId, what) || _item?.Carries(what) == true;
    private int _folders;

    /// <summary>Only dev builds: folders take the place of the cassettes, and the key puts one where the player looks.</summary>
    private void UpdateFolder()
    {
        if (!DriveUpdates.HasRecordings || _folderFailed) return;
        try
        {
            string? not = null;
            KeyCode key = Plugin.Settings.SpawnKey.Value;
            if (DriveUpdates.AreIn && key != KeyCode.None && Input.GetKeyDown(key) && !_player!.IsInventoryOpened) // only to try it out
            {
                Transform? eyes = Camera.main != null ? Camera.main.transform : null;
                not = InHideout ? "Only during a raid" : eyes == null ? "The raid is not ready yet" : _folder.Ask(Recordings.ForTests[_folders % Recordings.ForTests.Count], eyes);
                if (not == null) _folders++;
                ActionLog.Did($"key for a folder with a recording{(not == null ? "" : $", not possible: {not}")}");
            }
            if (!InHideout)
                _folder.InPlaceOfTapes(_player!.Location, !CarriedPda.IsNeeded || _item?.IsCarried == true, _player.Position, static () => !OtherPlayers.AreIn(), _hasRecording ??= HasRecording);
            not ??= _folder.Update();
            if (not != null) { _sounds.Refused(); Warn(not); }
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"No folders with recordings any more: {e}");
            _folderFailed = true;
        }
    }

    /// <summary>The PDA that is out: the item itself, or without items the kind of device.</summary>
    private string PdaId => CarriedPda.IsNeeded ? _item?.PdaId ?? "" : KindName;
    private (PdaUnit Kind, string Name) _kindName = (PdaUnit.FieldPda, nameof(PdaUnit.FieldPda));
    /// <summary>Asked for in every frame, so it is not made anew each time.</summary>
    private string KindName => _kindName.Kind == _model.Unit.Kind ? _kindName.Name : (_kindName = (_model.Unit.Kind, _model.Unit.Kind.ToString())).Name;
    /// <summary>The drive is in the PDA that is out, and not in another one of its kind. A PDA that is on its way out of the gear has no ID.</summary>
    private bool StickIsHere => _stickIn == _model.Unit.Kind && (_stickPda == PdaId || PdaId.Length == 0);
    /// <summary>The shooting range works with copies of all items: what is installed there would be lost.</summary>
    private bool InHideout => _player?.TryCast<HideoutPlayer>() != null;

    /// <summary>The PDA with the drive in it was dropped or given away. The drive itself never left the gear, so it can go into another one.</summary>
    private void ForgetLostStick()
    {
        if (_stickIn == null || !CarriedPda.IsNeeded || _item?.Holds(_stickPda) != false) return;
        ActionLog.Did("the PDA with the USB drive in it is gone, the drive is free again");
        (_stickIn, _stickPda) = (null, "");
        _update.Reset();
        UseUp();
    }

    private readonly DroppedStick _onGround = new();
    private float _nextDropped;
    private bool _isDropped;

    /// <summary>Every frame: a PDA that was dropped with a drive in it lies there with it.</summary>
    private void ShowDropped()
    {
        if (_stickIn == null && !_isDropped) return;
        try
        {
            if (Time.time >= _nextDropped)
            {
                _nextDropped = Time.time + 0.25f;
                _isDropped = _stickIn != null && CarriedPda.IsNeeded && _item?.Holds(_stickPda) == false;
            }
            bool lies = _isDropped && _stickIn != null;
            _onGround.Update(Singleton<GameWorld>.Instance, lies ? _stickPda : null, _stickIn is { } kind ? DeviceUnit.Of(kind) : null, _stick.Drive, _model);
        }
        catch (Exception e)
        {
            if (!_dropFailed) Plugin.Logger.LogWarning($"The USB drive is not seen in the PDA on the ground: {e}");
            _dropFailed = true;
        }
    }

    private bool _dropFailed;

    private static InstalledUpdates Installed => new(Plugin.Settings.Updates.Value);
    // Kept for as long as the raid: a game that waits is still there when the PDA comes out again.
    private readonly SnakeApp _snake = new(() => Plugin.Settings.Snake.Value, text => Plugin.Settings.Snake.Value = text);
    private readonly BlocksApp _blocks = new(() => Plugin.Settings.Blocks.Value, text => Plugin.Settings.Blocks.Value = text);
    private bool _longAction; // as of the last look at the keys
    private readonly bool[] _has = new bool[DriveUpdates.All.Count];
    private (string Text, string Pda) _hasFor = ("", "");

    /// <summary>The pages ask this in every frame, so the text is only read when it is another one.</summary>
    private bool Has(DriveUpdate update)
    {
        (string text, string pda) = (Plugin.Settings.Updates.Value, PdaId);
        if (_hasFor.Text != text || _hasFor.Pda != pda)
        {
            _hasFor = (text, pda);
            InstalledUpdates installed = Installed;
            for (int i = 0; i < _has.Length; i++) _has[i] = installed.Has(pda, DriveUpdates.All[i]);
        }
        for (int i = 0; i < _has.Length; i++) if (ReferenceEquals(DriveUpdates.All[i], update)) return _has[i];
        return false;
    }

    /// <summary>The update has something on the screen that is out.</summary>
    private bool UpdateShows => _update.Shows && _updateOf == PdaId && IsFound;
    /// <summary>The PDA takes a moment to notice the drive. Its beep would else begin in the same instant as the click of the plug, and the two together were a pop.</summary>
    private const float FindsAfter = 0.5f;
    private float _foundAt;
    private bool IsFound => Time.time >= _foundAt;

    private Func<DriveUpdate, bool> IsKnown()
    {
        (InstalledUpdates installed, string pda) = (Installed, PdaId);
        return u => u is Recording said ? PdaPlayer.Has(pda, said) : installed.Has(pda, u);
    }

    private DriveUpdate? DriveAtHand() => _item?.DriveAtHand(IsKnown());

    private void PickUpdate(bool yes)
    {
        if (!UpdateShows || _update.Yes == yes) return;
        _update.Yes = yes;
        _contentMoves = 3;
    }

    /// <param name="yes">Null: what is picked.</param>
    private void AnswerUpdate(bool? yes)
    {
        if (!UpdateShows) return;
        if (yes is { } picked) _update.Yes = picked;
        if (!_update.Press()) return;
        ActionLog.Did($"update: {_update.Stage}");
        if (_update.Stage == UpdateStage.Loads) _sounds.Update(_update.Stage);
        _contentMoves = 3;
    }

    private bool _usedUp; // the drive in the port is not in the gear any more

    /// <summary>One drive is good for one PDA. What does not work at once is tried again when it is pulled out.</summary>
    private void UseUp()
    {
        if (_spent == null) return;
        try { if (_item?.UseUp(_spent) != false) (_spent, _usedUp) = (null, true); }
        catch (Exception e) { Plugin.Logger.LogError($"The USB drive could not be used up: {e}"); }
    }

    private bool HasPower => !CarriedPda.NeedsBatteries || _item!.Source == PowerSource.Charged && !_change.IsOut;

    /// <summary>Goes on with what is installed. For firmware the PDA restarts, once it is loaded and the player can see it.</summary>
    private void UpdateUpdate(float dt)
    {
        if (_update.Stage == UpdateStage.None && !_screen!.Update.IsOpen) return;
        bool own = _updateOf == PdaId, runs = own && HasPower && !_screen!.IsBooting && IsUp, seen = own && _power.State == ScreenState.On && !_screen!.IsBooting && InFrontOfEyes;
        UpdateStage before = _update.Stage;
        Recording? said = _update.What as Recording;
        if (own && _update.NeedsDrive && Time.time >= _nextDriveLook)
        {
            _nextDriveLook = Time.time + (before == UpdateStage.Restarts ? 0.1f : 0.5f);
            if (_item?.Carries(_update.What!) == false)
            {
                ActionLog.Did("update: stopped, the USB drive is not carried any more");
                (_stickIn, _stickPda) = (null, "");
                _update.Lost();
                _sounds.Refused();
            }
        }
        bool loaded = _update.Step(Math.Min(dt, 0.1f), seen, runs);
        if (loaded && said != null)
        {
            _sounds.Update(UpdateStage.Done);
            Hear(said);
        }
        else if (loaded)
        {
            // Kept before a restart: whatever happens during it, it is there.
            InstalledUpdates installed = Installed;
            installed.Add(_updateOf, _update.What!);
            Plugin.Settings.Updates.Value = installed.Text;
            ActionLog.Did($"update: {_update.What!.Name} is installed{(_update.What.IsFirmware ? ", the PDA restarts" : "")}");
            bool restarts = _update.What.IsFirmware;
            _spent = _update.What;
            UseUp();
            if (restarts) _screen!.RestartNow();
        }
        if (_update.Stage != before)
        {
            ActionLog.Did($"update: {_update.Stage}");
            if (_update.Stage is UpdateStage.Restarts or UpdateStage.Done) _sounds.Update(_update.Stage);
        }
        // The old page closes with it.
        if (_screen!.BootStage == BootStage.Closing) return;
        bool open = _screen.Update.IsOpen;
        if (_screen.Update.Show(own && IsFound ? _update : null)) _contentMoves = 3;
        // Once for each time it is plugged in, not each time the page comes back.
        if (_asks && !open && _screen.Update.IsOpen && (_update.Stage is UpdateStage.Ask or UpdateStage.Known || said != null)) { _asks = false; _sounds.Update(_update.Stage); }
    }

    private float Health() => _player!.HealthController.GetBodyPartHealth(EBodyPart.Common, false).Current;

    /// <summary>Goes on with a battery change, or ends it when the hands are needed or the player is hit.</summary>
    private void UpdateChange(PlayerContext now, PdaMode mode, float dt)
    {
        if (!_change.IsOn) return;
        if (NeedsHands(now, mode) is { } why)
        {
            if (!_change.IsEnding) ActionLog.Did($"battery change broken off: {why}");
            _change.End(why[0] == 'h' ? 2.5f : 7f);
        }
        bool swaps = _change.Step(dt);
        foreach ((float _, ChangeCue cue) in _change.Heard) _sounds.Change(cue, _change.Holds);
        if (swaps)
        {
            bool done = false;
            try { done = _fresh != null && _item!.PutIn(_fresh, _change.Refuse); }
            catch (Exception e) { Plugin.Logger.LogError($"Battery change failed, the old one stays: {e}"); }
            if (done) ActionLog.Did("the new battery is in");
            else
            {
                ActionLog.Did("the game did not take the new battery, the old one stays");
                _change.Refuse();
                _sounds.Refused();
            }
        }
        if (_change.IsOn) return;
        ActionLog.Did($"battery change over after {Time.time - _changeSince:F1} s");
        _fresh = null;
        _lastUse = Time.time;
    }

    /// <summary>What the battery does to the screen, and what the screen does to the battery.</summary>
    private void UpdateBattery(float dt, bool pressed)
    {
        if (!CarriedPda.NeedsBatteries) { _screen!.SayWhy("", "", false); return; }
        CarriedPda item = _item!;
        bool charged = HasPower;
        switch (_battery.Step(dt, _power, item.BatteryId, charged))
        {
            case PowerNews.StartsUp:
                if (Plugin.Settings.StartScreen.Value) _screen!.StartUp(Plugin.Settings.StartSeconds.Value);
                _contentMoves = 3;
                break;
            case PowerNews.Dies:
                _screen!.EndBoot();
                if (_update.What is Recording halted && StickIsHere) _unread = halted; // it begins anew with power
                _update.LostPower();
                _contentMoves = 3;
                if (pressed) _sounds.Refused();
                ActionLog.Did($"the PDA has no power: {(_change.IsOut ? "its battery is out" : item.Source.ToString())}");
                break;
        }
        // It stays until the back is up: gone at the first touch, it looked like a fault.
        bool says = _battery.SaysWhy && !(_change.IsOn && _change.Now.Turn > 0.5f);
        string reason = !says ? "" : item.Source switch { PowerSource.None => "No battery", PowerSource.NotAccepted => "Wrong battery", _ => "Battery empty" };
        if (_screen!.SayWhy(reason, "Insert batteries", item.Source != PowerSource.None)) _contentMoves = 3;
        // Only what the player has in front of the eyes uses it up: not in the pocket, not lowered, and not while the back is up. What happens in the hideout is not saved, so nothing is used up there.
        bool seen = _power.IsLit && InFrontOfEyes && !(_change.IsOn && _change.Now.Turn > 0.5f);
        if (!_power.IsLit) return;
        if (seen && _player!.TryCast<HideoutPlayer>() == null) item.Use(dt);
        if (_low20.Step(item.Percent) is not (> 0 and var limit)) return;
        _lowText = limit == LowBattery.Nearly ? $"Battery almost empty: {item.Percent}%" : $"Battery low: {item.Percent}%";
        _lowUntil = Time.time + 5f;
        _sounds.Refused();
        ActionLog.Did(_lowText);
    }

    /// <summary>Both thumbs, the buttons under them, and the lights.</summary>
    private void UpdateButtons(float dt)
    {
        // For something that takes both hands it is switched off as well, unless that is in a hurry.
        bool wanted = _quick || IsUp && (_downFor == Down.No || _comesUp);
        bool runs = HasPower, presses = false;
        if (CarriedPda.NeedsBatteries)
        {
            // Whoever presses something on the dark PDA wants it on.
            if (!runs && _rules.Mode != PdaMode.Hidden && !HandsWork && !Cursor.visible && !GamePlayerOwner.IgnoreInput && (Pressed(Plugin.Settings) != null || Plugin.Settings.UsesPointer.Value && _rules.Mode == PdaMode.TwoHanded && Input.GetMouseButtonDown(0))) _battery.Ask();
            wanted = _battery.Wants(wanted, runs);
        }
        // On the way up the thumb waits until the PDA can be seen. Going away it does not matter how high it is.
        bool inReach = _poses.DeviceVisible && _lowered < OutOfView && _vault <= 0f && !_change.IsOn && (_poses.Phase != PosePhase.Drawing || _poses.Seconds >= DeviceTimes.PowerFrom);
        if (_power.Update(dt, wanted, inReach, wanted ? 1f : _downFor == Down.Calm ? 1.7f : 1.3f * _haste))
        {
            presses = true;
            ActionLog.Did(_power.IsLit ? $"power button, {(runs ? "on" : "but no power")}, page {_page}" : "power button, off");
            if (!_power.IsLit) _sounds.SwitchOff(); else if (runs) _sounds.SwitchOn();
            _feel.Press(-0.9f, 0f, 1.1f);
        }
        UpdateBattery(dt, presses);
        if (_screen!.SetPower(_power)) _contentMoves = 3;

        if (CanPress)
        {
            if (_early && _whenPressed != null) Push(_deed, true); // the hand has arrived, and presses what was clicked
            _early = false;
        }
        else
        {
            _early &= HasMouse && _whenPressed != null;
            // The hand has just let go for a moment, after the key and before the thumb was down: it counts all the same.
            if (!_early && _whenPressed != null && CanUse) RunPressed();
            else if (!_early && _whenPressed != null) { ActionLog.Did($"{_pressed}, dropped: the PDA is not ready for it"); _whenPressed = null; }
            _thumb.Cancel(HandsWork);
            _leftThumb.Cancel(HandsWork);
        }
        if (_presses == _leftThumb && !LeftIsFree)
        {
            RunPressed(); // that hand is needed elsewhere, and what was pressed still counts
            _leftThumb.Cancel();
        }
        if (HandsAreAsked)
        {
            // Moving the mouse keeps the thumb over the pad, and then the hands never began.
            RunPressed();
            _thumb.Cancel(true);
            _leftThumb.Cancel(true);
        }
        _thumb.Stroll(CanPress && !HandsAreAsked ? _idle.Strolls : null);
        bool keeps = KeepsDown, right = _thumb.Update(dt, keeps && _presses == _thumb), left = _leftThumb.Update(dt, keeps && _presses == _leftThumb);
        if (right || left)
        {
            PadThumb thumb = right ? _thumb : _leftThumb;
            // OK in the middle takes the firmest press.
            float firm = _byWheel ? 0.45f : 1f - 0.2f * Mathf.Clamp01(thumb.X * thumb.X + thumb.Y * thumb.Y);
            if (thumb.Key < 0) _feel.Press(0.8f + 0.2f * thumb.X, thumb.Y, firm);
            else
            {
                DeviceKey key = ArmPoser.Unit.Keys[thumb.Key];
                _feel.Press(Mathf.Clamp(key.X / 0.13f, -1f, 1f), Mathf.Clamp(key.Y / 0.06f + 0.2f * thumb.Y, -1f, 1f), 0.85f * firm);
            }
            if (!_byWheel) RunPressed(); // the wheel has answered already
        }
        _feel.Update(dt);
        _body?.Move(_power.Thumb, _leftThumb, _thumb);
        // The lights go out with the page when it restarts.
        _body?.Light(_screen.BootStage is BootStage.Closing or BootStage.Dark ? ScreenState.Dark : _power.State, _power.Since, HasNews);
    }

    /// <summary>Something new in the diary, of a kind that is shown there.</summary>
    private bool HasNews => Plugin.Settings.ShowDiary.Value && _watch!.Notices.Unread(Plugin.Settings.DiaryObjectives.Value, Plugin.Settings.DiaryAchievements.Value) > 0;

    /// <summary>True while the wheel belongs to the PDA, so it does not also change the walking speed.</summary>
    internal bool UsesWheel => _screen != null && _rules.Mode == PdaMode.TwoHanded;

    /// <summary>Another interface was picked: the PDA restarts with it, and goes on where it was.</summary>
    private void UpdateRestart(float dt)
    {
        bool moving = _screen!.IsBooting, built;
        if (moving) built = _screen.Restart(dt);
        else if (_screen.Follow(Plugin.Settings, _power.State == ScreenState.On && _poses.DeviceVisible, out built)) moving = true;
        if (moving) _contentMoves = 3;
        BootStage stage = _screen.BootStage;
        if (stage != _bootStage)
        {
            if (stage == BootStage.Closing) { _sounds.SwitchOff(); ActionLog.Did($"PDA restarts as {Plugin.Settings.Style}, page {_page}"); }
            else if (stage == BootStage.Loading) _sounds.SwitchOn();
            else if (stage == BootStage.None) ActionLog.Did($"PDA is ready again, page {_page}");
            _bootStage = stage;
        }
        if (!built) return;
        // What was pointed at or held is gone with the old page.
        (_held, _whenPressed, _dragging, _early) = (null, null, false, false);
        _screen.Show(_page);
        _nextLayerPass = _nextStatus = _nextBars = 0f;
        if (_mapShown) _mapShown = PdaMap.Refit();
    }

    /// <summary>A page can be switched off in the F12 menu while it is open.</summary>
    private void KeepPageShown()
    {
        if (Plugin.Settings.Shows(_page)) return;
        ActionLog.Did($"page {_page} is switched off, back to the map");
        Open(PdaPage.Map);
    }

    private void UpdateScreen(float dt)
    {
        if (!_screen!.IsBuilding)
        {
            KeepPageShown();
            ShowMap();
            _work.Note("parts of the map");
        }
        if (_contentMoves > 0 || _screen!.IsBooting || Time.time >= _nextBars) UpdateRestart(dt);
        _work.Note("a new page");
        if (_screen!.IsBuilding) return;
        UpdateUpdate(dt);
        if (_mapShown && _page == PdaPage.Map) PdaMap.Update(dt);
        if (_page == PdaPage.Map) ShowPings();
        // While nothing happens on the page, looking ten times a second is enough.
        bool look = _contentMoves > 0 || Time.time >= _nextBars;
        if (_tasks.Step(_player!, _page == PdaPage.Tasks) is { } tasks) _screen!.Tasks.SetTasks(tasks, _player!.Location);
        _work.Note("tasks");
        bool moving = false;
        switch (_page)
        {
            case PdaPage.Map: moving = _mapShown && PdaMap.IsMoving; break;
            case PdaPage.Tasks:
                _screen!.Tasks.Update(dt);
                moving = _screen.Tasks.IsMoving;
                break;
            case PdaPage.Notices:
                _screen!.Notices.Update(_watch!.Notices.All, Plugin.Settings.DiaryObjectives.Value, Plugin.Settings.DiaryAchievements.Value, _watch.Seconds, dt);
                moving = _screen.Notices.IsMoving;
                if (_poses.Phase == PosePhase.Holding && _power.State == ScreenState.On) _watch.Notices.MarkRead(Plugin.Settings.DiaryObjectives.Value, Plugin.Settings.DiaryAchievements.Value);
                break;
            case PdaPage.Stats: moving = _screen!.Stats.Update(_stats!.Page, _player!, dt); break;
            case PdaPage.Settings: moving = (look || _screen!.Apps.IsPlaying) && _screen!.Apps.Update(); break; // a game answers a key in the very frame
        }
        if (_page != PdaPage.Stats) _screen!.Stats.Pause();
        _work.Note("page");
        float light = _light ?? Plugin.Settings.Brightness.Value;
        moving |= _screen!.SetLight(light);
        if (moving) _contentMoves = 3;
        else if (_contentMoves > 0) _contentMoves--;
        if (look)
        {
            _nextBars = Time.time + 0.1f;
            _screen.MarkUnread(HasNews);
            UpdateBars(light);
        }
        if (PdaScreen.Touched) { PdaScreen.Touched = false; _contentMoves = 3; }
        if (Time.time >= _nextStatus) UpdateStatus();
    }

    private void UpdateBars(float light)
    {
        ProfileInfo info = _player!.Profile.Info;
        bool warns = Time.time < _lowUntil, needed = CarriedPda.NeedsBatteries;
        _screen!.UpdateBars(new PageState(_rules.Message.Length > 0 || !warns ? _rules.Message : _lowText, Time.time < _levelShownUntil ? _levelText : Time.time < _lightShownUntil ? ScreenLight.Text(light) : "", _rules.Mode == PdaMode.TwoHanded,
            Traders.Place(_player.Location), Who(info), _mapShown ? PdaMap.ZoomLevel : null, _mapShown && PdaMap.IsMoved,
            needed ? _item!.Percent : null, needed && warns && (int)(Time.time * 3f) % 2 == 1, _glance.IsOn));
    }

    /// <summary>The clock, the raid's time and why there is no map. Once a second.</summary>
    private void UpdateStatus()
    {
        _nextStatus = Time.time + 1f;
        // Maps have see-through parts, so nothing may stay behind them.
        _screen!.SetNotice(PdaMap.Notice(_mapShown));
        string clock = "", left = "";
        bool late = false;
        try { if (Singleton<GameWorld>.Instance?.GameDateTime is { } date) clock = new DateTime(date.Calculate().Ticks).ToString(Plugin.Settings.LongClock.Value ? "HH:mm" : "h:mm tt", System.Globalization.CultureInfo.InvariantCulture); }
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

    private (string Name, int Level, string Text) _who = ("", -1, "");

    private string Who(ProfileInfo info)
    {
        if (_who.Name != info.Nickname || _who.Level != info.Level) _who = (info.Nickname, info.Level, $"{TaskPage.Plain(info.Nickname)}, level {info.Level}");
        return _who.Text;
    }

    /// <summary>How long it only goes back from the eyes before it goes down. In one hand, or lowered already, it is not close.</summary>
    private float StepsBack => HoldDistance.Back * _near.Now * (1f - _oneHand) * (1f - _down.Now);

    private void Close(bool hurry)
    {
        float speed = _haste = hurry ? Hurry : 1f;
        _restoreWeapon = true;
        _restoreUntil = Time.time + 6f;
        if (CarriedPda.NeedsBatteries) _item?.Report("when put away");
        if (_poses.Phase is not (PosePhase.Drawing or PosePhase.Holding)) return;
        bool taken = _poses.DeviceVisible;
        _poses.PutAway(speed, StepsBack);
        if (taken) _sounds.PutAway(speed, _poses.Seconds); else _sounds.CancelReach();
    }

    private void TakeOut()
    {
        GunGrip.End();
        if (_device == null)
        {
            EndWarmUp();
            _work.Reset();
            MakeArms();
            (_left, _right, _) = _arms!.Value;
            _left.Begin();
            _right.Begin();
            BuildDevice();
            _mapShown = false;
            _measured = "";
            _oneHand = _aim = _rightHand = _lowered = _vault = _side = _aside = _mirror = 0f;
            _inRightHand = false;
            _gun.Reset();
            if (_rules.Mode == PdaMode.OneHanded) _oneHand = 1f; // straight from below to the side, not past the gun
            if (!_rules.Visible) _lowered = 1f; // the left hand is still at the gun: it waits below until that is done
            _followedView = null;
            _trail.Reset();
            _nextMapTry = _nextStatus = _nextBars = 0f;
            _nextReport = Time.time + 3f; // the first one tells what taking it out has cost
            if (_staysOn) { _power.StayOn(); ActionLog.Did("the screen is still on"); } else _power.Reset();
            _staysOn = false;
            ResetThumbs();
            _whenPressed = null;
            _gunMiddle = Vector3.zero;
            _sway = _swaySpeed = Vector3.zero;
            _sprint = 0f;
            _dips.Set(0f);
            _swing.Reset();
            _clearance.Reset();
            _held = null;
            _early = false;
            _inspect.Reset();
            _carry.Reset();
            _idle.Reset();
            (_smokes, _smoke, _smokeArm) = (false, 0f, 0f);
            _feel.Reset();
            _resting = false;
            _wipe.Reset();
            EndChange();
            _lastUse = Time.time;
            _straight = null;
            _eyeHeight = float.NaN;
            _near.Set(0f);
            _down.Set(0f);
            _low = false;
            _bootStage = BootStage.None;
            if (!_comesBack) _page = PdaPages.First(Plugin.Settings.OpenOn.Value, _page);
            _comesBack = false;
            if (!Plugin.Settings.Shows(_page)) _page = PdaPage.Map;
            _screen!.Show(_page);
            _tasks.Refresh();
        }
        if (_poses.DeviceVisible) _sounds.Return(); else { _sounds.Draw(); _leaves.Reset(); }
        _poses.Draw();
    }

    /// <summary>How worn the PDA looks, 0 to 1: as it is, or as chosen in the settings.</summary>
    private float ShownWear => PdaCondition.Preview(Plugin.Settings.ShowWear.Value) ?? (CarriedPda.IsNeeded ? _item?.Wear ?? 0f : 0f);

    private int _tries;
    private bool _looksNew;

    /// <summary>What decides how it breaks. With "Show wear" on, every time it is set to new it breaks in another way after that, so that they can be looked at one by one.</summary>
    private string Broken(string id)
    {
        float? shown = PdaCondition.Preview(Plugin.Settings.ShowWear.Value);
        if (shown == null) (_tries, _looksNew) = (0, false);
        else if (shown > 0f) _looksNew = false;
        else if (!_looksNew) (_tries, _looksNew) = (_chance.Next(1, int.MaxValue), true);
        return _tries == 0 ? id : $"{id}/shown {_tries}";
    }

    private bool CoverIsLost => Plugin.Settings.CaseDamage.Value && PdaCondition.HasLostCover(ShownWear);

    /// <summary>What is to be seen of the battery while no hand is at it.</summary>
    private void RestBattery() => _body?.Bay?.Rest(CoverIsLost, CarriedPda.NeedsBatteries ? _item?.ShapeInside : BatteryShape.Cells);

    /// <summary>Nothing of a battery change is left: neither in the hands nor on the back.</summary>
    private void EndChange()
    {
        _change.Reset();
        _picks.Close();
        _batteryKey.Forget();
        (_batteryPick, _batteryNext) = (null, false);
        (_fresh, _changed, _changeAsked, _lowUntil) = (null, false, -100f, 0f);
        _changeWaits = false;
        _battery.TakenOut();
        RestBattery();
        // A stick that is in stays in.
        _stick.Reset();
        (_stickAsked, _stickWaits) = (-100f, false);
        _body?.Stick?.Rest(StickIsHere, _stick.Drive);
    }

    private void ShowMap()
    {
        if (!_mapShown && PdaMap.Now != null && _poses.Phase != PosePhase.PuttingAway && Time.time >= _nextMapTry)
        {
            _nextMapTry = Time.time + 1f;
            _mapShown = PdaMap.TryShow(_screen!.Host);
            Plugin.Logger.LogInfo($"{PdaMap.Name} accepted the PDA screen: {_mapShown}");
            _nextLayerPass = 0f;
            _work.Note("opening the map");
        }
        if (_mapShown && _page == PdaPage.Map && Time.time >= _nextLayerPass)
        {
            _nextLayerPass = Time.time + 0.5f;
            _screen!.ShowNewParts();
        }
        if (_mapShown) _screen!.GoOnWithParts();
    }

    /// <summary>Called right after the game has posed the main player's body.</summary>
    internal void AfterPlayerPosed(Player player)
    {
        if (_device == null || _player == null || player.Pointer != _player.Pointer) return;
        using var _ = _work.Measure();
        _playerFrame = Time.frameCount;
        if (!_cameraLast || _cameraFrame < Time.frameCount - 2) Place();
    }

    /// <summary>
    /// Called right after the game has moved the camera. When that is after the body, only now is the view final.
    /// Placing the PDA earlier leaves it one frame behind: up to 8 cm while running, and different every frame.
    /// </summary>
    internal void AfterCameraMoved()
    {
        OtherPlayers.AfterCamera();
        if (_device == null) return;
        using var _ = _work.Measure();
        _cameraFrame = Time.frameCount;
        _cameraLast = _playerFrame == Time.frameCount;
        if (_cameraLast) Place();
    }

    private void Place()
    {
        if (_player == null || _device == null || _left == null || _posedFrame == Time.frameCount) return;
        _posedFrame = Time.frameCount;

        try { PlaceDeviceAndArms(); _work.Note("arms and glass"); }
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
        Vector3 eyes = _eyeWhenPosed = eye.position;
        Quaternion facing = Ahead(eye.rotation);
        float heading = facing.eulerAngles.y;
        float beside = Mathf.SmoothStep(0f, 1f, _oneHand), one = beside * (1f - _poses.Current.Away), aim = Mathf.SmoothStep(0f, 1f, _aim);
        ChangeState? change = _change.IsOn ? _change.Now : null;
        StickState? stick = _stick.IsOn ? _stick.Now : null;
        float offered = stick?.Offer ?? 0f; // to the hand with the USB stick
        // Put away it goes back from the eyes first and then down, and taken out it comes up at the usual distance first and then closer. The setting stays as it is.
        bool leaves = _poses.Phase == PosePhase.PuttingAway, rises = _poses.Phase == PosePhase.Drawing && _poses.Seconds < HoldDistance.Comes;
        _near.Update(leaves || rises ? 0f : Plugin.Settings.Distance.Value, Time.deltaTime * (leaves ? _haste : 1f));
        // One hand holds it beside the gun, so only with both it comes closer.
        float reach = Mathf.SmoothStep(0f, 1f, _aside);
        float both = Mathf.SmoothStep(0f, 1f, 1f - _oneHand), near = both * _near.Now * (1f - 0.7f * _inspect.Amount) * (1f - 0.7f * _wipe.Offered) * (1f - 0.8f * reach) * (1f - (change?.Turn ?? 0f)) * (1f - offered), smoke = Mathf.SmoothStep(0f, 1f, _smoke) * both;
        near *= 1f - smoke;
        // Looking it over and wiping it need it in front of the eyes.
        _down.Update(_low && !_wipe.IsOn && !HandsWork && !_inspect.IsOn && !_smokes ? 1f : 0f, Time.deltaTime);
        Pose now = PdaPoses.Lowered(PdaPoses.Closer(_poses.Current, near, camera.fieldOfView, Mathf.Lerp(0.5f, Plugin.Settings.High.Value, both * (1f - offered))), both * _down.Now, camera.fieldOfView, ArmPoser.Unit.Height), seen = change is { } turns ? Pose.Lerp(turns.Look, default, _poses.Current.Away) : stick is { } offers ? Pose.Lerp(offers.Look, default, _poses.Current.Away) : _inspect.Now, place = Pose.Lerp(PdaPoses.OneHand, PdaPoses.Aim, aim);
        Pose pose = Pose.Lerp(Pose.Lerp(now, place with { Weight = now.Weight }, one),
            Pose.Lerp(now, SidePath.At(now, PdaPoses.Hold, PdaPoses.Away, place), beside), _side);
        if (_mirror > 0f) pose = PdaPoses.Mirrored(pose, Mathf.SmoothStep(0f, 1f, _mirror));
        if (smoke > 0f) pose = Pose.Lerp(pose, PdaPoses.Smoking with { Weight = pose.Weight, Grip = pose.Grip, Away = pose.Away }, smoke * (1f - pose.Away));
        aim *= one;

        // Everything is in the size of the game's arms, which are smaller than real ones.
        float scale = _left!.Scale, dt = Time.deltaTime;
        Vector3 offset = new(pose.X, pose.Y, pose.Z);
        Vector3 wrist = Quaternion.Inverse(facing) * (_right!.PalmAt - eyes) / scale;
        if (_poses.Waits && _poses.Phase == PosePhase.Drawing) _leaves.Look(Plain(wrist), Muzzle(eyes, facing, scale) is { } end ? Plain(end) : null, camera.fieldOfView);

        // Weight: the hands trail a little when the view turns, breathe, and move with the gun hand's steps.
        if (_followedView is not { } followed) { followed = _lastView = facing; _gunMiddle = wrist; }
        followed = Quaternion.RotateTowards(facing, followed, ViewLag.Step(Quaternion.Angle(facing, followed), dt));
        _followedView = followed;
        float trails = Mathf.Min(1f, Plugin.Settings.Motion.Value / 0.7f); // 0.7 is the usual amount of movement, and 0 is none

        // The PDA and the arms are heavy: turning leaves them behind for a moment, and they swing back.
        Quaternion turned = Quaternion.Inverse(_lastView) * facing;
        if (turned.w < 0f) turned = new Quaternion(-turned.x, -turned.y, -turned.z, -turned.w);
        float perSecond = dt > 0.0001f && turned.w > 0.9f ? 2f * Mathf.Rad2Deg / dt : 0f; // more than that is not a turn, but being moved
        if (perSecond > 0f) _trail.Update(turned.y * perSecond, turned.x * perSecond, dt); else if (dt > 0.0001f) _trail.Reset();
        followed = Quaternion.Slerp(Quaternion.Slerp(facing, followed, trails), facing * Quaternion.Euler(_trail.Pitch * trails, _trail.Yaw * trails, 0f), beside);
        float heft = Plugin.Settings.Motion.Value * (1f - aim) * (1f - 0.6f * one) * (1f - pose.Away) * (1f - 0.35f * near) * (1f - 0.6f * smoke) * (1f - 0.5f * Mathf.Max(change?.Turn ?? 0f, offered));
        _lastView = facing;
        // While the gun is drawn or reloaded it swings all over the view, and the PDA must not swing along.
        _gun.Update(Plain(wrist), _oneHand >= 1f && _lowered <= 0f && _poses.Phase is PosePhase.Holding or PosePhase.PuttingAway, dt);
        bool sprinting = _player!.IsSprintEnabled;
        _sprint = Mathf.MoveTowards(_sprint, sprinting ? 1f : 0f, dt / (sprinting ? 0.26f : 0.50f));
        float run = Mathf.SmoothStep(0f, 1f, _sprint), beside_ = (leaves ? beside : one) * (1f - aim), ready = Mathf.SmoothStep(0f, 1f, _gun.Now);
        // Sprinting with the gun: the PDA goes lower and to the left, out of the way of the arms.
        offset += PdaPoses.Sprint * (run * beside_);
        // Carried low while sprinting, and up again afterwards. It eases in and out, however short the sprint is.
        bool dips = sprinting && Plugin.Settings.LowerInSprint.Value && _poses.Phase == PosePhase.Holding && _lowered <= 0f && !_low && !_inspect.IsOn && !_wipe.IsOn && !HandsWork && !_lens.IsOpen && !Smokes;
        _dips.Update(dips ? 1f : 0f, dt);
        float dip = _dips.Now * (1f - aim) * (1f - pose.Away);
        offset += Vector3.Lerp(PdaPoses.Carry, PdaPoses.CarryOneHand, beside) * dip;
        float flatter = Mathf.Lerp(PdaPoses.CarryPitch, PdaPoses.CarryPitchOneHand, beside) * dip;
        Vector3 velocity = _player.Velocity;
        float walk = Mathf.Clamp01(Mathf.Sqrt(velocity.x * velocity.x + velocity.z * velocity.z) / 3.2f) * 0.75f, steps = Mathf.Max(run, walk);
        // Wherever this gun is held and swings to, the PDA stays clear of it. The place it then has is a calm one: it does not swing along.
        Vector3 stands = offset + Placing(pose, both * (1f - pose.Away), beside_, aim);
        DeviceUnit unit = ArmPoser.Unit;
        // On its way down it follows the body and no longer the view, and the gun is where it is seen from there.
        Vector3 ahead = facing * Vector3.forward;
        Quaternion body = Quaternion.Euler(PdaPoses.HangsBack(Mathf.Atan2(-ahead.y, Mathf.Sqrt(ahead.x * ahead.x + ahead.z * ahead.z)) * Mathf.Rad2Deg, camera.fieldOfView), heading, 0f);
        Quaternion hangs = leaves && pose.Away > 0f ? Quaternion.Slerp(facing, body, pose.Away) : facing;
        Quaternion drops = Quaternion.Inverse(hangs) * body;
        Vector3 under = drops * new Vector3(stands.x, PdaPoses.Away.Y, PdaPoses.Away.Z);
        float aside = _clearance.Update(_gunParts, _oneHand >= 1f ? FindGun(eyes, hangs, scale) : 0, Plain(stands), Plain(Quaternion.Euler(pose.Pitch + flatter, pose.Yaw, pose.Roll)), new(unit.Width, unit.Height, unit.Depth), steps > 0.05f, ready * (1f - aim), dt, leaves ? Plain(under) : null, Plain(drops * Quaternion.Euler(PdaPoses.Away.Pitch, PdaPoses.Away.Yaw, PdaPoses.Away.Roll)));
        offset.x += aside * beside_;
        if (_gun.Now >= 1f && aim <= 0f) _closest = Mathf.Max(_closest, aside - _clearance.Needed);

        // Steps sway the hand and the PDA together, in step with the gun arm. The arm moves in jerks, so the
        // PDA takes a small part of it, through a spring that cannot jump.
        _gunMiddle = Vector3.Lerp(_gunMiddle, wrist, 1f - Mathf.Exp(-1.8f * dt));
        Vector3 pump = Vector3.ClampMagnitude((wrist - _gunMiddle) * 0.22f, 0.022f) * (beside_ * Mathf.Max(ready, run));
        _sway = Vector3.SmoothDamp(_sway, pump, ref _swaySpeed, 0.11f, 1f, Mathf.Max(dt, 0.0001f));
        // With both hands on the PDA there is no gun arm to follow, so it sways with the steps.
        float effort = steps * both;
        // Jumping, landing and crouching: what the eyes do.
        float rise = dt > 0.0001f && !float.IsNaN(_eyeHeight) ? (eyes.y - _eyeHeight) / dt : 0f;
        _eyeHeight = eyes.y;
        Vector3 going = Quaternion.Inverse(Quaternion.Euler(0f, heading, 0f)) * velocity;
        float alone = 1f - 0.75f * beside; // beside the gun the trail does most of this
        // How low it is carried in a sprint is a setting of its own, so nothing is said of that here.
        _carry.Update(new CarryMotion.Body(turned.y * perSecond * alone, -turned.x * perSecond * alone, going.x, going.z, rise, effort, 0f, effort > 0f ? Legs.Apart(_player, Quaternion.Euler(0f, heading, 0f) * Vector3.forward) : 0f), dt);
        if (effort > 0.5f) _walked = (_carry.Steps.Steps, Mathf.Max(_walked.Off * 0.99f, Mathf.Abs(_carry.Steps.Off)));
        _idle.Update(dt, !Plugin.Settings.Idle.Value || _poses.Phase != PosePhase.Holding || _inspect.IsOn || _wipe.IsOn || HandsWork || Smokes || _reach.IsOn || _held != null || _dragging || effort > 0.15f || run > 0f || aim > 0f,
            Time.time - _lastUse < 1.5f || _low || _lens.IsOpen || _power.State != ScreenState.On || _waiting != null || _rules.Mode == PdaMode.Hidden, _oneHand <= 0f && _rightHand >= 1f || _resting, near > 0.4f);
        Pose moves = Pose.Add(Pose.Add(default, _carry.Now, heft), _idle.Now, heft);
        Vector3 sway = _sway;
        _swayMost = Mathf.Max(_swayMost, sway.magnitude, new Vector3(moves.X, moves.Y, moves.Z).magnitude);
        // The left hand offers it to the glove that wipes it.
        moves = Pose.Add(moves, _wipe.Give, 1f);
        // Another case is as wide as it is: its screen comes in front of the eyes, and beside the gun it stays clear of it as well.
        offset += Placing(pose, both * (1f - pose.Away), beside_, aim);
        offset += sway + new Vector3(moves.X + seen.X, moves.Y + seen.Y, moves.Z + seen.Z);

        // Crossed arms: the PDA goes where the gun hand really is, so the wrists stay together.
        offset += Vector3.ClampMagnitude(wrist - new Vector3(PdaPoses.AimWristX, PdaPoses.AimWristY, PdaPoses.AimWristZ), 0.2f) * aim;
        float lowered = Mathf.SmoothStep(0f, 1f, _lowered / OutOfView), freed = Mathf.SmoothStep(0f, 1f, (_lowered - OutOfView) / (1f - OutOfView));
        offset.y -= 0.30f * lowered;
        // Vaulting or opening a door with both hands on the PDA: the right hand takes it a little aside, the left one is free.
        float vault = Mathf.SmoothStep(0f, 1f, _vault);
        reach *= (1f - _down.Now) * (1f - pose.Away); // low already, and out of the way
        offset += new Vector3(0.05f, -0.07f, 0f) * (vault * (1f - smoke) * (1f - pose.Away)) + PdaPoses.Aside * reach;
        if (_inRightHand != _vault > 0f)
        {
            _inRightHand = !_inRightHand;
            (_inRightHand ? _right : _left).PutInHand(_device!.transform);
            _slid = 0f;
        }

        Quaternion view = Quaternion.Slerp(followed, facing, aim);
        Quaternion frame = Quaternion.Slerp(view, body, pose.Away);
        if (change is { Down: > 0f } hides)
        {
            // All the way down, as the camera sees it: with free look it may be in the middle of the view there.
            Pose low = BatteryChange.Under;
            Vector3 there = offset + new Vector3(low.X, low.Y, low.Z) * (1f - hides.Down);
            frame *= Quaternion.Euler(BatteryChange.GoesBack(Plain(there), Plain(Quaternion.Inverse(facing) * (Quaternion)eye.rotation), camera.fieldOfView) * BatteryChange.WentBack(hides.Down) * (1f - pose.Away), 0f, 0f);
        }
        Vector3 position = eyes + frame * offset * scale;
        // The PDA gives a little under a thumb, on the side where it presses.
        float rightPush = _thumb.Push * 0.5f * (1f + _thumb.Depth), leftPush = _power.Thumb.Press + _leftThumb.Push * 0.35f * (1f + _leftThumb.Depth);
        position += frame * new Vector3(0f, 0f, 0.0014f * rightPush + 0.0020f * leftPush + _feel.Push + 0.004f * (change?.Push ?? 0f));
        var over = new Vector3(seen.Pitch, seen.Yaw, seen.Roll);
        Quaternion look = over == Vector3.zero ? Quaternion.identity : Quaternion.AngleAxis(over.magnitude, over);
        Quaternion unturned = Quaternion.Euler(moves.Pitch, moves.Yaw, moves.Roll) * Quaternion.Euler(pose.Pitch + PdaPoses.AsidePitch * reach - sway.y * 130f + _feel.Pitch + flatter, pose.Yaw + PdaPoses.AsideYaw * reach - 0.6f * rightPush + 0.9f * leftPush + _feel.Yaw + sway.x * 90f, pose.Roll - sway.x * 130f);
        Quaternion rotation = frame * look * unturned;

        Vector3 elbow = Vector3.Lerp(PdaPoses.LeftElbow, new Vector3(-0.6f, -1f, 0.1f), aim), rightElbow = PdaPoses.Way(ArmPoser.Unit.RightElbow);
        elbow = Vector3.Lerp(elbow, PdaPoses.Way(ArmPoser.Unit.LowElbow), pose.Away);
        elbow = Vector3.Lerp(elbow, change != null ? PdaPoses.Way(ArmPoser.Unit.ChangeElbow) : _inspect.Way == InspectWay.Plain ? PdaPoses.BackElbow : PdaPoses.Way(ArmPoser.Unit.LookElbow), seen.HandAngle);
        // With a hand on the PDA, walking and running must not swing its elbow, also not with the gun in the other one.
        _effort = Mathf.MoveTowards(_effort, _poses.Phase == PosePhase.Holding ? Mathf.Clamp01(steps * 2.5f) : 0f, dt / 0.25f);
        float rate = Mathf.Lerp(14f, 1.2f, _effort);
        Quaternion upright = Quaternion.Euler(0f, heading, 0f);
        _left.Steady(eyes, upright, 1f - aim, rate, dt);
        _right.Steady(eyes, upright, 1f - one, rate, dt);
        float slide = _inRightHand ? 0f : ArmPoser.Slides(_leftThumb);
        if (change is { } moment && !_inRightHand)
        {
            _left.Hold(position, rotation, pose.Grip, pose.Weight * (1f - freed), frame, elbow, ArmPoser.LeftThumb(_power.Thumb, _leftThumb, 0f));
            _left.PutOver(_device!.transform, moment.Turn);
            if (_rightHand <= 0f) _body?.Bay?.Show(moment, _change.Old, _change.New, null);
            (_changed, _slid) = (true, 0f);
        }
        else
        {
            float lower = _inRightHand ? 0f : _inspect.Low, cradle = _inRightHand ? 0f : stick?.Cradle ?? 0f;
            if (_changed && lower <= 0f && cradle <= 0f)
            {
                (_inRightHand ? _right : _left).PutInHand(_device!.transform);
                _changed = false;
            }
            RestBattery();
            if (cradle > 0f)
            {
                _left.HoldCradle(_device!.transform, cradle, position, rotation, pose.Grip * (1f - vault), pose.Weight * (1f - freed) * (1f - vault), frame, elbow, ArmPoser.LeftThumb(_power.Thumb, _leftThumb, 0f));
                (_changed, _slid) = (true, 0f);
            }
            else if (lower > 0f)
            {
                _left.HoldLow(_device!.transform, lower, position, rotation, pose.Grip * (1f - vault), pose.Weight * (1f - freed) * (1f - vault), frame, elbow, ArmPoser.LeftThumb(_power.Thumb, _leftThumb, 0f));
                (_changed, _slid) = (true, 0f);
            }
            else
            {
                float swing = _inRightHand ? 0f : _swing.Now, grip = pose.Grip * (1f - 0.55f * _idle.LeftLoose) * (1f - vault), own = pose.Weight * (1f - freed) * (1f - vault);
                ArmPoser.ThumbPose thumb = ArmPoser.LeftThumb(_power.Thumb, _leftThumb, _idle.Tapping);
                _left.Firm = swing > 0f ? own : 0f;
                _left.Hold(position, rotation, grip, own * (1f - swing), frame, elbow, thumb, slide);
                if (swing > 0f)
                {
                    // Wherever the game's run swings the hand, the case stays out of the player's face.
                    Vector3 face = _device!.transform.InverseTransformPoint(eyes);
                    float keeps = _swing.Keeps(face.x, face.y, face.z, ArmPoser.Unit);
                    if (keeps > 0f) _left.Hold(position, rotation, grip, own * keeps, frame, elbow, thumb, slide);
                }
            }
            if (lower <= 0f && cradle <= 0f && slide != _slid) _left.Slid(_device!.transform, _slid = slide);
        }
        _smoker.Pose(_left, eyes + facing * new Vector3(-LowWrist.x, LowWrist.y, LowWrist.z) * scale, facing * LowLeftHand, Mathf.SmoothStep(0f, 1f, _smokeArm), facing * PdaPoses.HangingElbow);
        if (_lowered <= 0f && _vault <= 0f) _pulled = Mathf.Max(_pulled, _left.Pulled);
        _screen!.Draw(_contentMoves > 0, eye.right, dt);
        _screen.UpdateGlass(camera, upright, dt);
        if (_rightHand > 0f)
        {
            _swung = Mathf.Max(_swung, _left.Swung, _right.Swung);
            Transform held = _device!.transform;
            // Out of view is below what the player sees now, however far he looks up or down.
            float low = HandJoin.Low(_rightHand);
            var sunk = new ArmPoser.Place(eyes + facing * LowWrist * scale, facing * LowHand, low);
            Vector3 lowElbow = Quaternion.Inverse(frame) * facing * PdaPoses.SunkElbow;
            if (_wipe.IsOn)
            {
                Pose glove = _wipe.Now;
                Quaternion holds = _right.OnDevice.Hand, palm = Turned(holds, holds * PdaPoses.HalfTurned(ArmPoser.Unit), PdaPoses.OnGlass(glove.Away), glove.HandAngle);
                _right.Touch(held, new Vector3(glove.X, glove.Y, glove.Z), palm, glove.Grip, HandJoin.Reach(_rightHand), frame, Vector3.Lerp(PdaPoses.WipingElbow(glove.HandAngle, ArmPoser.Unit), lowElbow, low), ArmPoser.FlatThumb(ArmPoser.RightThumb(_thumb), glove.HandAngle), sunk);
            }
            else if (change is { } works && !_inRightHand) _body?.Bay?.Show(works, _change.Old, _change.New, _right.Work(held, works, eyes + frame * new Vector3(works.Arm.X, works.Arm.Y, works.Arm.Z) * scale, HandJoin.Grip(_rightHand), HandJoin.Reach(_rightHand), frame, Vector3.Lerp(rightElbow, lowElbow, low), ArmPoser.RightThumb(_thumb), sunk));
            else if (stick is { } plugs && !_inRightHand) _body?.Stick?.Show(plugs, _right.Plug(held, plugs, eyes + frame * new Vector3(plugs.Arm.X, plugs.Arm.Y, plugs.Arm.Z) * scale, HandJoin.Grip(_rightHand), HandJoin.Reach(_rightHand), frame, rightElbow, lowElbow, ArmPoser.RightThumb(_thumb), sunk));
            // While the right hand carries the PDA, the PDA follows the hand and not the other way round.
            else if (_inRightHand) _right.Hold(position, rotation, pose.Grip * (1f - 0.55f * _idle.RightLoose), pose.Weight, frame, Vector3.Lerp(rightElbow, PdaPoses.Way(ArmPoser.Unit.LowElbow), pose.Away), ArmPoser.RightThumb(_thumb));
            else
            {
                (float x, float y, float z) = HandJoin.Beside(_rightHand, ArmPoser.Unit.JoinsFrom);
                (Vector3 at, Quaternion lies) = _right.OnDevice;
                _right.Touch(held, at + new Vector3(x, y + ArmPoser.Slides(_thumb), z), lies, HandJoin.Grip(_rightHand) * (1f - 0.55f * _idle.RightLoose), HandJoin.Reach(_rightHand), frame, Vector3.Lerp(rightElbow, lowElbow, low), ArmPoser.RightThumb(_thumb), sunk);
            }
        }
        else
        {
            _right.Release();
            if (stick is { } alone_) _body?.Stick?.Show(alone_, null);
        }
        if (stick == null) _body?.Stick?.Rest(StickIsHere, _stick.Drive);
        _body?.Stick?.Light(StickIsHere && HasPower && !StickIsThrough ? DriveLight.Level(_stick.Drive, _update.Stage == UpdateStage.Loads && _updateOf == PdaId, Time.time) : null);
        UpdateCamera(eye, dt);
        UpdateTorch(eye, dt);

        // Once per hold: how close the hands came to where they should be.
        string hold = _poses.Phase != PosePhase.Holding ? "" : _aim >= 1f ? "aim" : _oneHand >= 1f && _aim <= 0f ? "one hand" : _rightHand >= 1f ? "two hands" : "";
        if (hold.Length == 0 || _measured.Contains(hold)) return;
        _measured += hold + ";";
        Plugin.Logger.LogInfo($"Pose {hold}: arm scale {_left.Palm.lossyScale.ToString("F3")}, arms pulled {_left.Pulled * 100f:F1} and {_right.Pulled * 100f:F1} cm, " +
            $"right wrist {wrist.ToString("F3")}, fov {camera.fieldOfView:F0}");
    }

    /// <param name="fingers">Which way the fingers point.</param>
    /// <param name="palm">Which way the palm looks.</param>
    private static Quaternion Lying(Vector3 fingers, Vector3 palm)
    {
        Vector3 x = -fingers.normalized, y = -(palm - x * Vector3.Dot(palm, x)).normalized;
        return Quaternion.LookRotation(Vector3.Cross(x, y), y);
    }

    /// <summary>How far this device is held from where the PDA would be. Nothing for the PDA.</summary>
    private static Vector3 Placing(Pose pose, float both, float beside, float aim)
    {
        DeviceUnit unit = ArmPoser.Unit;
        var place = new Vector3(unit.Aside * both - (unit.Width - DeviceUnit.Pda.Width) / 2f * beside, 0f, 0f);
        // Over the gun hand it is the wrist that has to be in the same place.
        return aim <= 0f ? place : place + Quaternion.Euler(pose.Pitch, pose.Yaw, pose.Roll) * ArmPoser.WristMoved * aim;
    }

    /// <summary>
    /// Where the player's body faces. With free look only the head turns, and the PDA stays in front of the body: it keeps
    /// the place it had when the head began to turn.
    /// </summary>
    private UnityEngine.Quaternion Ahead(UnityEngine.Quaternion view)
    {
        Vector2 body = _player!.Rotation; // to the side and up, in degrees
        Vector3 head = _player.HeadRotation;
        Quaternion trunk = Quaternion.Euler(body.y, body.x, 0f), seen = view;
        bool turned = Mathf.Abs(head.x) > 0.05f || Mathf.Abs(head.y) > 0.05f;
        if (!turned || _straight is not { } straight) { _straight = Quaternion.Inverse(trunk) * seen; return view; }
        _looksUntil = Mathf.Max(_looksUntil, Time.time + 0.05f); // also while the head comes back
        return trunk * straight;
    }

    private static System.Numerics.Vector3 Plain(Vector3 v) => new(v.x, v.y, v.z);
    private static System.Numerics.Quaternion Plain(Quaternion q) => new(q.x, q.y, q.z, q.w);

    /// <summary>From the eyes and in the size of the arms.</summary>
    private Vector3? Muzzle(Vector3 eyes, Quaternion facing, float scale)
    {
        try { if (_player!.Fireport is { } port) { Vector3 end = port.position; return Quaternion.Inverse(facing) * (end - eyes) / scale; } }
        catch (Exception) { /* Between two weapons there is no muzzle: the hand alone is enough. */ }
        return null;
    }

    /// <summary>What must not touch the PDA, from the eyes and in the size of the arms: the forearm, the hand and the gun up to its muzzle.</summary>
    private int FindGun(Vector3 eyes, Quaternion facing, float scale)
    {
        Quaternion toView = Quaternion.Inverse(facing);
        Vector3 wrist = toView * (_right!.PalmAt - eyes) / scale, elbow = toView * (_right.ElbowAt - eyes) / scale;
        Vector3 fingers = toView * ((Quaternion)_right.Palm.rotation * new Vector3(-1f, 0f, 0f)), muzzle = Muzzle(eyes, facing, scale) ?? wrist;
        int n = 0;
        void Add(Vector3 at, float radius) => _gunParts[n++] = new(Plain(at), radius);
        for (int i = 1; i <= 3; i++) Add(Vector3.LerpUnclamped(wrist, elbow, i / 4f), 0.042f);
        Add(wrist, 0.036f);
        Add(wrist + fingers * 0.05f, 0.045f);
        Add(wrist + fingers * 0.10f, 0.042f);
        float length = (muzzle - wrist).magnitude;
        // Of a long gun only what is beside the PDA counts, and that is thicker than a pistol.
        if (_glances && length is > 0.05f and < 2f) muzzle = Vector3.LerpUnclamped(wrist, muzzle, Mathf.Min(1f, 0.62f / length));
        else if (length is <= 0.05f or >= 0.6f) return n;
        for (int i = 0; i < 6; i++) Add(Vector3.LerpUnclamped(wrist, muzzle, 0.45f + 0.11f * i), _glances ? 0.036f : 0.026f);
        return n;
    }

    private void Remove()
    {
        EndChange();
        _focus.Update(false);
        CloseCamera("the PDA is away");
        _torch = false;
        _lamp.Off();
        _body?.Flash(false);
        _poses.Cancel();
        if (_mapShown) PdaMap.Rest(_swap.IsOn);
        _mapShown = false;
        _left?.Restore();
        _right?.Restore();
        _left = _right = null;
        bool keep = _device != null && _screen is { IsAlive: true };
        if (keep) try
        {
            _device!.SetActive(false);
            _device.transform.SetParent(null, false);
            _screen!.Rest();
            _weather!.Clear();
            _kept = (_device, _body, _screen, _weather);
        }
        catch (Exception e)
        {
            keep = false;
            Plugin.Logger.LogWarning($"The PDA could not be kept, it is made anew when it is taken out: {e}");
        }
        if (!keep) Discard(_device, _screen, _weather); // the raid took one of them along, so the rest goes too
        _weather = null;
        _inventoryKey = false;
        _device = null;
        _screen = null;
        _body = null;
        _staysOn = _quick && _power.IsLit;
        (_downFor, _comesUp) = (Down.No, false);
        _power.Reset();
        ResetThumbs();
        _whenPressed = null;
        _haste = 1f;
        _reach.Reset();
        _reachTold = false;
    }

    /// <summary>Gives the kept PDA back to the game: the raid is over, or something went wrong with it.</summary>
    private void Drop()
    {
        // Also when the player leaves while it is still getting ready: else the map would count as ready in the next raid.
        try { EndWarmUp(); }
        catch (Exception e) { Plugin.Logger.LogWarning($"Getting ready could not be ended cleanly: {e.Message}"); }
        if (_kept is not { } kept) return;
        _kept = null;
        Discard(kept.Device, kept.Screen, kept.Weather);
    }

    private static void Discard(GameObject? device, PdaScreen? screen, DeviceWeather? weather)
    {
        if (screen != null) PdaMap.Hide(); // it may still rest on the page
        try { screen?.Destroy(); }
        catch (Exception e) { Plugin.Logger.LogWarning($"The PDA's screen could not be removed cleanly: {e.Message}"); }
        try { weather?.Destroy(); }
        catch (Exception e) { Plugin.Logger.LogWarning($"The rain and snow on the PDA could not be removed cleanly: {e.Message}"); }
        if (device == null) return;
        if (device.GetComponentInChildren<PaintedCase>(true) is { } paint && paint != null) paint.TakeOff(); // while there still is something to take them off
        Destroy(device);
    }

    private void BuildDevice()
    {
        if (_kept is { } old && (old.Device == null || !old.Screen.IsAlive)) Drop();
        if (_kept == null) Make();
        (_device, _body, _screen, _weather) = _kept!.Value;
        _kept = null;
        _left!.PutInHand(_device.transform);
        _slid = 0f;
    }

    private void MakeArms()
    {
        if (_arms is { } known && known.Of == _player!.Pointer && known.Left.IsAlive && known.Right.IsAlive) return;
        _arms = (new ArmPoser(_player!, true), new ArmPoser(_player!, false), _player!.Pointer);
    }

    // The first time costs: the game prepares its shaders, the map mod opens its map, and the list of tasks is written. All of that
    // happens at the start of the raid, spread over many frames, with the PDA as small as a grain of dust in front of the player.
    private int _warm; // 0: done, else the step
    private float _warmUntil, _nextWarmMap;
    private int _warmLooks;
    private double _warmLooking;
    private bool _warmMap, _warmTold;
    private readonly Queue<string> _faces = new(); // traders whose pictures the tasks page will want

    private void WarmUp()
    {
        if (_warm == 0) return;
        if (_device != null || _kept is not { } kept || kept.Device == null || !kept.Screen.IsAlive) { EndWarmUp(); return; }
        _firstRuns.Wake(); // the game's own classes that all this needs
        Camera? camera = Camera.main;
        if (camera == null) return;
        try
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            string? did = null;
            switch (_warm++)
            {
                case 1: (_warmTold, _nextWarmMap, _warmLooks, _warmLooking) = (false, 0f, 0, 0); _faces.Clear(); MakeArms(); did = "arms"; _warmUntil = Time.time + 25f; break;
                case 2: _sounds.Prepare(); did = "sounds"; break;
                case 3: _tasks.Refresh(); break;
                case 4:
                    kept.Weather.Warm(true);
                    kept.Device.transform.SetParent(null, false);
                    kept.Device.transform.localScale = Vector3.one * 0.002f;
                    kept.Device.SetActive(true);
                    did = "device";
                    break;
                case > 4 and < 400:
                    if (_tasks.Step(_player!, false, 3.0) is not { } tasks) break; // some have hundreds of them
                    kept.Screen.Tasks.SetTasks(tasks, _player!.Location);
                    foreach (string? trader in tasks.Select(t => t.TraderId).Distinct()) if (trader != null) _faces.Enqueue(trader);
                    did = "task list";
                    _warm = 400;
                    break;
                case 460: _warm = _firstRuns.IsAwake ? 461 : 460; break;
                case 461: did = Plugin.Settings.HasCamera.Value ? _lens.Warm(false) : null; break;
                case 462: did = Plugin.Settings.HasCamera.Value ? _lens.Warm(true) : null; break;
                case < 460:
                    // One in a frame: the page would ask for all of them at once when it is first opened.
                    if (_faces.TryDequeue(out string? face)) Traders.Picture(face);
                    if (PdaMap.Now != null && !_warmMap && _warm < 430 && _warm % 20 == 2) // from 430 on it was given up: a raid without a map, as the tutorial
                    {
                        // Looking for it goes through everything that is loaded, so not in every other frame.
                        if (Time.time < _nextWarmMap) { _warm = 401; break; }
                        _nextWarmMap = Time.time + 0.5f;
                        double before = watch.Elapsed.TotalMilliseconds;
                        _warmMap = PdaMap.TryShow(kept.Screen.Host);
                        (_warmLooks, _warmLooking) = (_warmLooks + 1, _warmLooking + watch.Elapsed.TotalMilliseconds - before);
                        // Tried up to about fifty times, so only the first and the one that worked are worth a line.
                        if (_warmMap || !_warmTold) did = _warmMap ? $"map, found at look {_warmLooks}, all of them {_warmLooking:F1} ms" : "map, not there yet";
                        _warmTold = true;
                        // Not made by the game yet: once more a little later, but not for ever.
                        _warm = _warmMap || Time.time > _warmUntil ? 430 : 400;
                    }
                    // Every page once, a few frames each: their letters are laid out when they are first seen.
                    else if (_warm > 430)
                    {
                        var page = (PdaPage)Math.Min((_warm - 431) / 6, PdaPages.Count - 1);
                        if (kept.Screen.Page != page) kept.Screen.Show(page);
                        if (page == PdaPage.Tasks) kept.Screen.Tasks.Update(Time.deltaTime);
                        if (page == PdaPage.Settings) kept.Screen.Apps.Update();
                    }
                    break;
                default: EndWarmUp(); return;
            }
            Transform eye = camera.transform;
            if (_warm > 5)
            {
                kept.Device.transform.SetPositionAndRotation(eye.position + eye.forward * 1.5f, eye.rotation);
                kept.Screen.Draw(true, eye.right, Time.deltaTime);
                kept.Screen.UpdateGlass(camera, Quaternion.Euler(0f, eye.eulerAngles.y, 0f), Time.deltaTime);
            }
            if (did != null) Plugin.Logger.LogInfo($"Getting ready, {did}: {watch.Elapsed.TotalMilliseconds:F1} ms");
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"Getting ready stopped, the PDA works without it: {e}");
            EndWarmUp();
        }
    }

    private void EndWarmUp()
    {
        if (_warm == 0) return;
        _warm = 0;
        if (_warmMap) PdaMap.Rest(false);
        _warmMap = false;
        if (_kept is not { } kept || kept.Device == null) return;
        kept.Weather.Warm(false);
        kept.Device.SetActive(false);
        kept.Device.transform.localScale = Vector3.one;
        if (!kept.Screen.IsAlive) return;
        kept.Screen.Show(_page);
        kept.Screen.Rest();
    }

    private DeviceBody? MakeCase(Transform device)
    {
        _model.Finish();
        if (_model.AddTo(device) is { } body) return body;
        // Better a plain box than no PDA.
        GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = "Box";
        Destroy(box.GetComponent<Collider>());
        box.transform.SetParent(device, false);
        box.transform.localScale = new Vector3(_model.Unit.Width, _model.Unit.Height, _model.Unit.Depth);
        return null;
    }

    /// <summary>A whole PDA with its screen, out of sight until it is needed.</summary>
    private void Make()
    {
        var device = new GameObject("FieldTerminal");
        PdaScreen? screen = null;
        try
        {
            device.SetActive(false);
            DeviceBody? body = MakeCase(device.transform);
            screen = new PdaScreen(device.transform, Actions(), Lines(), () => { _contentMoves = 3; _nextStatus = 0f; }, _model.Unit);
            _kept = (device, body, screen, new DeviceWeather(device.transform, screen.Middle, _model, screen.PageTexture));
            device.AddComponent<GlassPasses>().Shadow = screen.Shadow;
        }
        catch (Exception)
        {
            Discard(device, screen, null);
            throw;
        }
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
