using FieldTerminal.Core;
using UnityEngine;

namespace FieldTerminal;

/// <summary>
/// The camera on the back of the tablets. While it is open it draws the world a set number of times a second into the viewfinder, and a photo is
/// drawn larger for a few frames, read from the graphics card and saved beside the game. A video is what the viewfinder shows, only larger. All of them are drawn larger still
/// and then made smaller, which smooths the edges: what the game does that with for the player's own eyes belongs to those alone. Closed, it costs nothing: its camera is switched off then, and the next opening only wakes it.
/// </summary>
internal sealed class BackCamera
{
    private const int Wide = 800, High = 600, DrawnWide = 1200, DrawnHigh = 900, MeterWide = 32, MeterHigh = 24;
    // The picture changes its size for a photo, and what the game keeps from frame to frame has to follow.
    private const int Settles = 4;
    private const float Field = 50f, Ahead = 0.10f; // degrees up and down as of an ordinary camera, and metres in front of the lens: past the fingers around the case

    private Compat.WorldCamera? _scope, _kept; // the one that is open, and the one that is there
    private readonly PhotoFlash _flash = new();
    private bool _flashes;
    private bool _heated, _heats; // the picture is a thermal one now, and that of the photo is
    private PdaHeat _warm, _warmTaken; // what is warm in it now, and in the photo
    private readonly SteadyView _steady = new();
    private PdaFlash _shinesFor;
    private float? _seen; // how bright the last picture was, in stops
    private int _dark; // so many looks in a row have found nothing at all
    // What the camera does without, see SecondView.Steps. What has worked stays until the game is closed.
    private static int _without;
    private static bool _gaveUp;
    private bool _again, _worked;
    private RenderTexture? _view, _last, _meter, _photo, _cut; // the last one is the next picture of the video
    private (int Wide, int High) _size; // of the photo
    private Material? _copy;
    private Compat.PictureReader? _measures, _reads;
    private Task<(string? Path, float? Exposure)>? _saves;
    private int _settle;
    // It joins the game's drawing a moment after its page is there, and draws a moment after that: never all of it in one frame. It then stays joined for as long as
    // both hands are on the PDA, because joining costs the game and other mods a lot, and nobody can look through a scope meanwhile. Beside the pistol only while it is open.
    private const int JoinsAfter = 3, DrawsAfter = 3;
    private int _joinsIn, _drawsIn;
    private bool _joined;
    private readonly FrameWatch _frames = new();
    private bool _drawn, _shoots, _hasLast;
    private float _next, _nextMeter, _exposure = 1f, _goal = 1f, _noteUntil;
    private string _note = "", _place = "";
    // The video: what reads the pictures, and what makes a file out of them. It is over when both have nothing left to do.
    private const int Live = 60; // frames per second in the viewfinder
    private Compat.FilmReader? _reel;
    private FilmMaker? _film;
    private Task<FilmMaker>? _starts;
    private FilmPace? _pace;
    private bool _ends;
    private float _began, _drawnAt, _endsBy;
    private long _drawnBy, _firstSeen; // the same moments by the clock of the sound

    public bool IsOpen => _scope != null;
    /// <summary>A photo is being taken: one at a time.</summary>
    public bool IsBusy => _shoots || _photo != null || _saves != null;
    /// <summary>The shutter starts and ends a video instead of taking a photo.</summary>
    public bool TakesVideos { get; private set; }
    public bool IsFilming => _pace != null && !_ends;
    /// <summary>How long the video is so far, in seconds.</summary>
    public float Filmed => IsFilming ? Time.unscaledTime - _began : 0f;
    public float Zoom { get; private set; } = 1f;
    /// <summary>The light on the back stays on: the flash is switched on, and a video has no moment to flash in. It ends with the camera.</summary>
    public bool Shines { get; private set; }
    /// <summary>The thermal picture is wanted. It stays so until it is switched off, also while the camera is closed.</summary>
    public bool Heats { get; private set; }
    public string Note => Time.unscaledTime < _noteUntil ? _note : "";
    public Texture? View => _view;
    public Texture? Last => _hasLast ? _last : null;

    /// <summary>Where the photos go: beside the game, where the player looks for them.</summary>
    public static string Folder => Path.Combine(BepInEx.Paths.GameRootPath, "PDA Photos");
    public static string Films => Path.Combine(BepInEx.Paths.GameRootPath, "PDA Videos");

    /// <returns>False: the game is not ready for it.</returns>
    public bool Open()
    {
        if (IsOpen) return true;
        Ready();
        if (_kept is { IsGone: true }) { _kept.Destroy(); (_kept, _joined) = (null, false); }
        if ((_kept ??= Compat.WorldCamera.Make(DrawnWide, DrawnHigh, _without)) is not { } scope) return false;
        scope.Resize(DrawnWide, DrawnHigh);
        _frames.Begin(_joined ? "opened again" : "opened");
        (_joinsIn, _drawsIn) = (_joined ? 0 : JoinsAfter, _joined ? 0 : DrawsAfter);
        Clear(_view!);
        (_scope, _dark, _again, _seen, _heated) = (scope, 0, false, RoomLight.Stops, false);
        (_settle, _drawn, _next, _nextMeter, Zoom, _noteUntil) = (Settles, false, 0f, 0f, 1f, 0f);
        _exposure = _goal = Darkroom.Exposure(RoomLight.Stops);
        _steady.Reset();
        return true;
    }

    private void Join(Compat.WorldCamera scope)
    {
        _frames.Mark("joins");
        _joined = true;
        try { Plugin.Logger.LogInfo($"The camera draws the world: {scope.Wake()}"); }
        catch (Exception e) { Plugin.Logger.LogWarning($"The camera sees only a part of the world: {e}"); }
    }

    /// <summary>The scopes get their place in the game's drawing back. In every frame in which the hands may be needed for one.</summary>
    public void GiveBack()
    {
        if (!_joined || IsOpen) return;
        _joined = false;
        _frames.Begin("gives its place back");
        if (_kept is not { } kept) return;
        try { kept.Rest(); }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"The camera could not be laid to rest, the next opening makes a new one: {e}");
            _kept = null;
            kept.Destroy();
        }
    }

    /// <summary>
    /// While the raid is loading, in two steps: making it, and letting it join the game's drawing and leave again. Opening it for the first time took a tenth of a
    /// second. It draws nothing here. What does not work now is tried again when the player opens it.
    /// </summary>
    public string? Warm(bool wakes)
    {
        if (IsOpen) return null;
        try
        {
            if (!wakes)
            {
                Ready();
                return (_kept ??= Compat.WorldCamera.Make(DrawnWide, DrawnHigh, _without)) == null ? "camera, not there yet" : "camera";
            }
            if (_kept is not { IsGone: false } kept) return null;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            kept.Wake();
            double joined = watch.Elapsed.TotalMilliseconds;
            kept.Rest();
            return $"camera, joined in {joined:F1} ms and left";
        }
        catch (Exception e)
        {
            Plugin.Logger.LogInfo($"The camera is made when it is opened: {e.Message}");
            Compat.WorldCamera? made = _kept;
            _kept = null;
            made?.Destroy();
            return null;
        }
    }

    private void Ready()
    {
        if (_copy == null)
        {
            Shader? shader = Shader.Find("Hidden/BlitCopy");
            if (shader == null) throw new InvalidOperationException("no shader to copy the picture with");
            _copy = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        }
        // Without alpha, or the page would shine through where the game leaves some.
        _view = Made(_view, Wide, High, RenderTextureFormat.RGB111110Float);
        _last = Made(_last, 176, 132, RenderTextureFormat.RGB111110Float);
        _meter = Made(_meter, MeterWide, MeterHigh, RenderTextureFormat.ARGBHalf);
    }

    private static RenderTexture Made(RenderTexture? old, int wide, int high, RenderTextureFormat format)
    {
        if (old != null) { if (old.IsCreated()) return old; UnityEngine.Object.Destroy(old); }
        var made = new RenderTexture(wide, high, 0, format) { name = "FieldTerminal camera", hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Bilinear };
        made.Create();
        // Nothing has been seen yet: black instead of what was in that memory before.
        Clear(made);
        return made;
    }

    private static void Clear(RenderTexture picture)
    {
        RenderTexture before = RenderTexture.active;
        RenderTexture.active = picture;
        GL.Clear(false, true, Color.black);
        RenderTexture.active = before;
    }

    /// <summary>The thermal picture on or off. A photo that is being taken stays what it is.</summary>
    public void Heat(bool on) => Heats = on;

    private void SwitchHeat(Compat.WorldCamera scope, bool on)
    {
        _heated = on;
        _warm = _shoots ? _warmTaken : Plugin.Settings.Heat.Value;
        if (scope.Heat(_heated, _warm == PdaHeat.BlackHot) is { } why)
        {
            Plugin.Logger.LogWarning($"The thermal picture could not be switched {(_heated ? "on" : "off")}: {why}");
            if (_heated) Tell("Thermal does not work here");
            Heats = _heated = false;
            if (_shoots) _heats = false;
        }
        // It has a light of its own, always the same: warm is as bright in the night as at noon.
        _exposure = _goal = _heated ? Darkroom.Heat : Darkroom.Exposure(RoomLight.Stops);
        (_settle, _drawn, _nextMeter, _measures) = (Math.Max(_settle, 1), false, 0f, _heated ? Dropped(_measures) : _measures);
    }

    private static Compat.PictureReader? Dropped(Compat.PictureReader? reader) { reader?.Drop(); return null; }

    public void Turn(float notches) => Zoom = LensZoom.Turned(Zoom, notches);

    /// <param name="place">The name of the map, for the file.</param>
    /// <returns>False: the last one is not done yet.</returns>
    public bool Shoot(string place)
    {
        if (!IsOpen || IsBusy || IsFilming) return false;
        (_shoots, _place, _settle, _heats, _warmTaken) = (true, place, Settles, Heats, Plugin.Settings.Heat.Value);
        _flashes = !Heats && Darkroom.Flashes(Plugin.Settings.Flash.Value, _seen);
        (int wide, int high) = Plugin.Settings.PhotoSize.Value switch { PdaPhotoSize.Small => (1024, 768), PdaPhotoSize.Large => (2048, 1536), _ => (1600, 1200) };
        _size = (wide, high);
        int more = SystemInfo.graphicsMemorySize >= 7500 ? 2 : 1;
        _scope!.Resize(wide * more, high * more);
        return true;
    }

    /// <summary>Photos or videos. A video that is being taken ends.</summary>
    public void ChangeKind()
    {
        EndFilm("photos again");
        TakesVideos = !TakesVideos;
    }

    /// <param name="place">The name of the map, for the file.</param>
    /// <returns>False: not yet, the last one is still being saved.</returns>
    public bool Film(string place)
    {
        if (!IsOpen || IsBusy || _pace != null) return false;
        int rate = Plugin.Settings.VideoRate.Value;
        (int wide, int high, int drawnWide, int drawnHigh) = Plugin.Settings.VideoSize.Value switch
        {
            PdaVideoSize.Small => (800, 600, 1200, 900), PdaVideoSize.Large => (1920, 1440, 2560, 1920), _ => (1440, 1080, 1920, 1440),
        };
        try
        {
            _cut = Made(null, wide, high, RenderTextureFormat.RGB111110Float);
            _reel = new Compat.FilmReader(_cut);
        }
        catch (Exception e)
        {
            DropCut();
            Plugin.Logger.LogWarning($"No video: {e}");
            Tell("Videos do not work here");
            return true;
        }
        _scope!.Resize(drawnWide, drawnHigh);
        (_settle, _drawn) = (Settles, false);
        PictureLook look = Heats ? PictureLook.Plain : Look();
        (string folder, DateTime when) = (Films, DateTime.Now);
        // Its memory and the file are made beside the game too.
        _starts = Task.Run(() =>
        {
            int again = 1;
            string path;
            while (File.Exists(path = Path.Combine(folder, Darkroom.Name(when, place, again, ".mp4"))) || File.Exists(Path.ChangeExtension(path, ".avi"))) again++;
            return FilmMaker.Make(kind => Path.ChangeExtension(path, kind), wide, high, rate, what => Plugin.Logger.LogWarning(what), look);
        });
        (_pace, _ends, _began, _firstSeen, _noteUntil) = (new FilmPace(rate), false, Time.unscaledTime, 0, 0f);
        ActionLog.Did($"video started, {wide} x {high}, {rate} frames per second, brightness {look.Brightness:F2}, saturation {look.Saturation:F2}, stabilizer {Plugin.Settings.Steady.Value}, light {(Shines ? "on" : "off")}");
        return true;
    }

    public void EndFilm(string why)
    {
        if (!IsFilming) return;
        ActionLog.Did($"video ended after {Filmed:F1} s, {why}");
        (_ends, _endsBy) = (true, Time.unscaledTime + 1f);
        if (_scope is { IsGone: false } scope)
        {
            scope.Resize(DrawnWide, DrawnHigh);
            (_settle, _drawn) = (Settles, false);
        }
        Tell("Saving the video");
    }

    /// <returns>There is something new to tell.</returns>
    private bool UpdateFilm()
    {
        if (_pace == null) return false;
        if (_starts is { IsCompleted: true } started)
        {
            _starts = null;
            if (started.IsFaulted) { LoseFilm(started.Exception?.GetBaseException()); return true; }
            _film = started.Result;
        }
        if (_film is not { } film) return false;
        if (_firstSeen != 0) film.Began = _firstSeen;
        if (_reel != null)
        {
            try { _reel.Step(film); }
            catch (Exception e) { Plugin.Logger.LogWarning($"The video stopped: {e}"); EndFilm("it could not be read"); _endsBy = 0f; }
            if (film.Error != null) EndFilm("it could not be written");
            else if (Filmed >= FilmMaker.Longest || film.IsFull) EndFilm("it cannot get any longer");
            if (!_ends || _reel.Coming > 0 && Time.unscaledTime < _endsBy) return false;
            _reel.Drop();
            _reel = null;
            DropCut();
            film.End();
        }
        if (!film.IsOver) return false;
        (_film, _pace) = (null, null);
        if (film.Error != null) { LoseFilm(film.Error); return true; }
        ActionLog.Did($"video saved, {film.Pictures} pictures{(film.Silent == null ? " with sound" : "")}, {film.Path}");
        Tell($"Saved: {Path.GetFileName(film.Path)}");
        return true;
    }

    private void LoseFilm(Exception? why)
    {
        Plugin.Logger.LogWarning($"The video could not be saved in {Films}: {why?.Message}");
        Tell("The video could not be saved");
        if (!_ends && _scope is { IsGone: false } scope) scope.Resize(DrawnWide, DrawnHigh);
        _reel?.Drop();
        DropCut();
        _film?.End();
        (_reel, _film, _pace, _ends) = (null, null, null, false);
    }

    private void DropCut()
    {
        if (_cut != null) { _cut.Release(); UnityEngine.Object.Destroy(_cut); }
        _cut = null;
    }

    /// <summary>What the player's colour settings of the game do. In the viewfinder they are seen anyway, a file needs them in it.</summary>
    private static PictureLook Look()
    {
        try
        {
            GradingPostFX? own = EFT.CameraControl.CameraManager.Instance.Camera.GetComponent<GradingPostFX>();
            if (own == null || !own.enabled) return PictureLook.Plain;
#if NETFRAMEWORK
            var with = LooseCall.Get(own, "_material") as Material;
#else
            Material? with = own._material;
#endif
            if (with != null)
                return PictureLook.Of(with.GetFloat("_Brightness"), with.GetFloat("_Saturation"), with.GetFloat("_Colourfulness"));
        }
        catch (Exception e) { Plugin.Logger.LogWarning($"The game's colour settings could not be read, pictures are without them: {e.Message}"); }
        return PictureLook.Plain;
    }

    /// <summary>The game is being closed: the video gets a moment to be finished.</summary>
    public void Finish()
    {
        if (_pace == null) return;
        try
        {
            FilmMaker? film = _film ?? (_starts != null && _starts.Wait(500) ? _starts.Result : null);
            film?.End();
            film?.Wait(1500);
        }
        catch (Exception e) { Plugin.Logger.LogWarning($"The video could not be finished: {e.Message}"); }
    }

    /// <summary>While the PDA is away: the last photo or video may still be on its way.</summary>
    public void Step() { GiveBack(); _frames.Step(); UpdatePhoto(); UpdateFilm(); }

    /// <summary>Every frame after the PDA has been placed, also while it is closed: the last photo may still be on its way.</summary>
    /// <param name="lens">Where the lens is.</param>
    /// <param name="shakes">One hand alone holds it in a gunfight: no stabilizer can help there.</param>
    /// <returns>There is something new to see.</returns>
    public bool Update(Vector3 eyes, Vector3 lens, Quaternion way, bool shakes, float dt)
    {
        bool news = UpdatePhoto() | UpdateFilm();
        if (_again) Repair();
        _frames.Step();
        if (_scope is not { } scope) return news;
        if (_joinsIn > 0) { if (--_joinsIn == 0) Join(scope); return news; }
        if (_drawsIn > 0 && --_drawsIn > 0) return news;
        Camera camera = scope.Camera;
        scope.Before();
        PdaFlash flash = Plugin.Settings.Flash.Value;
        // Another colour for warm: off now, and on with it in the next frame. Nothing is shown in between.
        if (_heated != (_shoots ? _heats : Heats) || _heated && _warm != (_shoots ? _warmTaken : Plugin.Settings.Heat.Value)) SwitchHeat(scope, !_heated);
        Shines = TakesVideos && !_heated && Darkroom.Shines(flash, _seen, Shines && flash == _shinesFor);
        _shinesFor = flash;
        // In every frame, also when none is drawn: it has to know how the view moves.
        (System.Numerics.Vector3 calm, System.Numerics.Quaternion calmly) = _steady.Update(TakesVideos && !shakes ? Plugin.Settings.Steady.Value : PdaSteady.Off, new(eyes.x, eyes.y, eyes.z), new(lens.x, lens.y, lens.z), new(way.x, way.y, way.z, way.w), Zoom, dt);
        (lens, way) = (new Vector3(calm.X, calm.Y, calm.Z), new Quaternion(calmly.X, calmly.Y, calmly.Z, calmly.W));
        if (_drawn)
        {
            // What was drawn in the frame before.
            _drawn = false;
            if (_settle > 0) _settle--;
            else if (_shoots) { Take(scope); return true; }
            else
            {
                if (!_heated) Measure(scope.Picture);
                // About what the film's curve makes of the middle tones.
                _copy!.color = Color.white * (1.45f * _exposure);
                if (IsFilming && _cut != null)
                {
                    Copy(scope.Picture, _cut, _copy);
                    Copy(_cut, _view!);
                }
                else Copy(scope.Picture, _view!, _copy);
                if (IsFilming && _pace!.At(_drawnAt) is { } place)
                {
                    if (_firstSeen == 0) _firstSeen = _drawnBy;
                    _reel?.Ask(place);
                }
                news = true;
            }
        }
        _exposure = Mathf.Lerp(_exposure, _goal, 1f - Mathf.Exp(-4f * dt));
        if (_frames.IsOn && !_drawn && _settle == Settles) _frames.Mark("draws");
        bool due = _settle > 0 || _shoots || Time.unscaledTime >= _next;
        if (camera.enabled != due) camera.enabled = due;
        if (!due) return news;
        _next = Mathf.Max(_next + 1f / (IsFilming ? _pace!.Rate : Live), Time.unscaledTime - 0.05f);
        (_drawn, _drawnAt, _drawnBy) = (true, Time.unscaledTime, FilmMaker.Now);
        // Not through the wall that the player stands at.
        Vector3 at = lens + way * Vector3.forward * Ahead, there = at - eyes;
        if (Physics.Raycast(eyes, there.normalized, out RaycastHit wall, there.magnitude + 0.12f, SkySense.Walls)) at = eyes + there.normalized * Mathf.Max(0.05f, wall.distance - 0.12f);
        camera.transform.SetPositionAndRotation(at, way);
        camera.fieldOfView = 2f * Mathf.Atan(Mathf.Tan(Field * 0.5f * Mathf.Deg2Rad) / Zoom) * Mathf.Rad2Deg;
        if (_shoots && _flashes) _flash.On(at, way);
        scope.Drawing();
        return news;
    }

    private static void Copy(Texture from, RenderTexture to, Material? with = null)
    {
        RenderTexture before = RenderTexture.active;
        if (with != null) Graphics.Blit(from, to, with); else Graphics.Blit(from, to);
        RenderTexture.active = before;
    }

    /// <summary>How bright the picture is. Where reading has to be waited for, only a few times: after opening it, and then seldom.</summary>
    private void Measure(RenderTexture picture)
    {
        if (_measures == null)
        {
            if (Time.unscaledTime < _nextMeter) return;
            _nextMeter = Time.unscaledTime + Compat.PictureReader.Pause;
            Copy(picture, _meter!);
            _measures = new Compat.PictureReader(_meter!);
            return;
        }
        if (!_measures.Step(out Func<byte[]>? read)) return;
        _measures = null;
        if (read == null) return;
        byte[] seen = read();
        _seen = Darkroom.Stops(seen, MeterWide * MeterHigh);
        if (_seen != null)
        {
            if (_dark >= 2 || _without > 0 && !_worked) { _worked = true; Plugin.Logger.LogInfo($"The camera has a picture{(_without > 0 ? $", {Compat.SecondView.Steps[_without]}" : " again")}"); }
            _dark = 0;
        }
        else if (++_dark == 2 && !_gaveUp)
        {
            _again = true;
            Plugin.Logger.LogWarning($"The camera's picture is empty, {Darkroom.Broken(seen, MeterWide * MeterHigh):P0} of it are broken numbers. On the camera: {_scope?.Parts()}");
        }
        if (Darkroom.Exposure(seen, MeterWide * MeterHigh) is { } exposure) _goal = exposure;
    }

    /// <summary>
    /// Nothing at all in the picture is never the dark, there is always a little light. Something in the game or in another mod does not get along with this camera, and
    /// has spoiled it. So it is made anew with one thing less each time until there is a picture: at the end it is a plain camera.
    /// </summary>
    private void Repair()
    {
        // Not in the middle of a photo or a video.
        if (_scope is not { } old || _pace != null || IsBusy) return;
        _again = false;
        int next = _without + 1;
        if (next >= Compat.SecondView.Steps.Length)
        {
            (next, _gaveUp) = (0, true);
            Plugin.Logger.LogWarning("The camera stays dark whatever it does without");
        }
        try
        {
            old.Rest();
            if (Compat.WorldCamera.Make(DrawnWide, DrawnHigh, next) is not { } made) { old.Wake(); return; }
            old.Destroy();
            (_scope, _kept, _without, _worked, _heated) = (made, made, next, false, false);
            Plugin.Logger.LogInfo($"The camera is made anew{(next > 0 ? $", {Compat.SecondView.Steps[next]}" : "")}: {made.Wake()}");
        }
        catch (Exception e) { Plugin.Logger.LogWarning($"The camera could not be made anew: {e}"); }
        (_settle, _drawn, _dark, _nextMeter) = (Settles, false, 0, 0f);
    }

    private void Take(Compat.WorldCamera scope)
    {
        RenderTexture picture = scope.Picture;
        _shoots = false;
        _flash.Off();
        _photo = Made(null, _size.Wide, _size.High, RenderTextureFormat.ARGBHalf);
        Copy(picture, _photo);
        _reads = new Compat.PictureReader(_photo);
        scope.Resize(DrawnWide, DrawnHigh);
        _settle = Settles;
    }

    private bool UpdatePhoto()
    {
        if (_reads != null)
        {
            Func<byte[]>? read = null;
            try { if (!_reads.Step(out read)) return false; }
            catch (Exception e) { Plugin.Logger.LogWarning($"The photo could not be read: {e}"); }
            (int wide, int high, string folder, string place) = (_photo!.width, _photo.height, Folder, _place);
            _reads = null;
            if (read == null) { DropPhoto(); ActionLog.Did("photo could not be read"); Tell("The photo did not work out"); return true; }
            DateTime when = DateTime.Now;
            bool heats = _heats;
            PictureLook look = heats ? PictureLook.Plain : Look();
            _saves = Task.Run(() =>
            {
                byte[] seen = read();
                return (Darkroom.Develop(seen, wide, high, look, heats ? Darkroom.Heat : null) is { } photo ? Darkroom.Save(Darkroom.Sharpened(photo, wide, high), wide, high, folder, when, place) : null, heats ? Darkroom.Heat : Darkroom.Exposure(seen, wide * high, 37));
            });
            return false;
        }
        if (_saves is not { IsCompleted: true } done) return false;
        _saves = null;
        // The small one looks like the file: with the exposure that was right for it.
        if (!done.IsFaulted && done.Result is { Path: not null, Exposure: { } exposure } && _photo != null && _copy != null && _last != null)
        {
            _copy.color = Color.white * (1.45f * exposure);
            Copy(_photo, _last, _copy);
            _hasLast = true;
        }
        DropPhoto();
        if (done.IsFaulted)
        {
            Plugin.Logger.LogWarning($"The photo could not be saved in {Folder}: {done.Exception?.GetBaseException().Message}");
            Tell("The photo could not be saved");
        }
        else if (done.Result.Path is { } path)
        {
            ActionLog.Did($"photo saved, {path}");
            Tell($"Saved: {Path.GetFileName(path)}");
        }
        else { ActionLog.Did("photo not saved, there was nothing in it"); Tell("Too dark, nothing to see"); }
        return true;
    }

    private void DropPhoto()
    {
        if (_photo != null) { _photo.Release(); UnityEngine.Object.Destroy(_photo); }
        _photo = null;
    }

    private void Tell(string what) { _note = what; _noteUntil = Time.unscaledTime + 5f; }

    /// <summary>Something has destroyed its camera while it was open.</summary>
    public bool IsTaken => _scope is { IsGone: true };

    public void Close()
    {
        EndFilm("the camera is closed");
        Compat.WorldCamera? scope = _scope;
        (_scope, _shoots, _drawn, Shines) = (null, false, false, false);
        _flash.Off();
        if (scope == null) return;
        _frames.Begin("closed");
        if (scope.IsGone) return;
        if (_heated && scope.Heat(false, false) is { } why) Plugin.Logger.LogWarning($"The thermal picture could not be switched off: {why}");
        _heated = false;
        scope.Before();
        scope.Camera.enabled = false;
    }

    public void Destroy()
    {
        Close();
        GiveBack();
        _kept?.Destroy();
        _kept = null;
        _flash.Destroy();
        // What has been filmed so far becomes a file, the threads for that go on by themselves.
        _reel?.Drop();
        DropCut();
        _film?.End();
        _starts?.ContinueWith(started => { if (!started.IsFaulted) started.Result.End(); });
        (_reel, _film, _starts, _pace, _ends) = (null, null, null, null, false);
        // A photo that is being read ends here, and the memory it is read into has to be given back.
        foreach (Compat.PictureReader? reader in new[] { _reads, _measures }) reader?.Drop();
        foreach (RenderTexture? picture in new[] { _view, _last, _meter, _photo }) if (picture != null) { picture.Release(); UnityEngine.Object.Destroy(picture); }
        if (_copy != null) UnityEngine.Object.Destroy(_copy);
        (_reads, _measures, _view, _last, _meter, _photo, _copy, _hasLast) = (null, null, null, null, null, null, null, false);
    }
}
