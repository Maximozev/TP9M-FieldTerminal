using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace FieldTerminal.Core;

/// <summary>When which picture of a film is due. By JoelHauser.</summary>
public sealed class FilmPace(int rate)
{
    private double _start = -1;
    private long _last = -1;

    public int Rate { get; } = rate;

    /// <summary>The place in the film of what is drawn now. Null: there is one for it already.</summary>
    public long? At(double now)
    {
        if (_start < 0) _start = now;
        long place = (long)Math.Floor((now - _start) * Rate + 0.25);
        if (place <= _last) return null;
        _last = place;
        return place;
    }
}

/// <summary>
/// Makes a film out of the pictures it is given, beside the game: an MP4 with the game's sound, or where Windows cannot make one an AVI without. For that a few
/// threads pack the pictures, and they get into the file in the right order. When the threads cannot keep up, it has no room for the next picture and the film leaves it out, the game never waits.
/// </summary>
public sealed class FilmMaker
{
    private sealed class Job(int size)
    {
        public readonly byte[] Seen = new byte[size];
        public byte[] Packed = [];
        public int Length;
        public long Place;
        public bool Done;
    }

    private readonly object _lock = new();
    private readonly Stack<Job> _free = new();
    private readonly Queue<Job> _todo = new(), _order = new();
    /// <summary>No film gets longer than this, in seconds.</summary>
    public const int Longest = 300;

    private readonly FilmFile? _file;
    private readonly ManualResetEvent _known = new(false);
    private readonly long _places;
    private long _began;
    private readonly Thread[] _threads;
    private Job? _open;
    private int _working;
    private bool _ends;
    private volatile bool _over, _full;

    /// <param name="path">The name of the file with that ending. It is not there yet.</param>
    /// <param name="tell">Is told what is missing.</param>
    public static FilmMaker Make(Func<string, string> path, int wide, int high, int rate, Action<string> tell, PictureLook? look = null)
    {
        try
        {
            var made = new FilmMaker(path(".mp4"), wide, high, rate, look);
            if (made.Silent is { } why) tell($"The video has no sound: {why}");
            return made;
        }
        catch (Exception e) { tell($"The video becomes an AVI without sound, Windows cannot make an MP4 here: {e.Message}"); }
        return new FilmMaker(path(".avi"), wide, high, rate, look);
    }

    /// <param name="path">An .mp4 or an .avi that is not there yet.</param>
    public FilmMaker(string path, int wide, int high, int rate, PictureLook? look = null, int threads = 0)
    {
        (Path, _places) = (path, (long)Longest * rate);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        if (path.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase))
        {
            for (int i = wide * high > 2_000_000 ? 3 : 0; i < 8; i++) _free.Push(new Job(wide * high * 4));
            _working = 1;
            _threads = [new Thread(() => WorkMp4(wide, high, rate, look)) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "FieldTerminal film" }];
            _threads[0].Start();
            _known.WaitOne();
            if (Error != null) throw Error;
            return;
        }
        _file = new FilmFile(new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read, 1 << 20), wide, high, rate);
        if (threads <= 0) threads = Math.Clamp(Environment.ProcessorCount / 4, 2, 4);
        for (int i = 0; i < threads * 2 + 2; i++) _free.Push(new Job(wide * high * 4));
        _working = threads;
        _threads = new Thread[threads];
        for (int i = 0; i < threads; i++)
        {
            _threads[i] = new Thread(() => Work(wide, high, look)) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "FieldTerminal film" };
            _threads[i].Start();
        }
    }

    public string Path { get; }
    /// <summary>Why it has no sound. Null: it has.</summary>
    public string? Silent { get; private set; } = "only an MP4 has";
    /// <summary>When its first picture was seen, by <see cref="Now"/>, so that the sound fits.</summary>
    public long Began { set => Interlocked.CompareExchange(ref _began, value, 0); }
    /// <summary>The clock for that.</summary>
    public static long Now => GameSound.Now;
    /// <summary>The file is closed.</summary>
    public bool IsOver => _over;
    /// <summary>It cannot become any longer.</summary>
    public bool IsFull => _full;
    public Exception? Error { get; private set; }
    /// <summary>How many pictures have got into the file, without the empty ones.</summary>
    public int Pictures { get; private set; }

    /// <summary>Memory for the next picture, four bytes for each point. Null: there is no room now. Give it back with <see cref="Add"/>.</summary>
    public byte[]? Room()
    {
        lock (_lock)
        {
            if (_ends || _full || Error != null) return null;
            if (_open == null && _free.Count > 0) _open = _free.Pop();
            return _open?.Seen;
        }
    }

    /// <param name="place">Its place in the film. Later ones only.</param>
    public void Add(long place)
    {
        lock (_lock)
        {
            if (_open is not { } job) return;
            _open = null;
            if (place >= _places) { _full = true; _free.Push(job); return; }
            (job.Place, job.Done) = (place, false);
            _todo.Enqueue(job);
            _order.Enqueue(job);
            Monitor.Pulse(_lock);
        }
    }

    /// <summary>There are no more. The file is ready once <see cref="IsOver"/>.</summary>
    public void End() { lock (_lock) { _ends = true; Monitor.PulseAll(_lock); } }

    /// <summary>Waits for the end, but not forever: the game is being closed.</summary>
    /// <param name="most">Milliseconds, for all of them together.</param>
    public void Wait(int most)
    {
        var waited = System.Diagnostics.Stopwatch.StartNew();
        foreach (Thread thread in _threads) thread.Join(Math.Max(0, most - (int)waited.ElapsedMilliseconds));
    }

    /// <summary>All of it on one thread. Packing the pictures is the work of Windows and mostly of the graphics card.</summary>
    private void WorkMp4(int wide, int high, int rate, PictureLook? look)
    {
        bool entered = Com.Enter();
        Mp4File? file = null;
        GameSound? sound = null;
        bool ours = false;
        try
        {
            // Windows would only tell much later that it cannot write there.
            new FileStream(Path, FileMode.CreateNew).Dispose();
            ours = true;
            sound = new GameSound();
            Silent = sound.Problem;
            // Some graphics cards promise more than they can do.
            try { file = new Mp4File(Path, wide, high, rate, Silent == null, look); }
            catch (InvalidOperationException) { file = new Mp4File(Path, wide, high, rate, Silent == null, look, false); }
            _known.Set();
            while (true)
            {
                Job job;
                lock (_lock)
                {
                    while (_todo.Count == 0 && !_ends) Monitor.Wait(_lock);
                    if (_todo.Count == 0) break;
                    job = _todo.Dequeue();
                    _order.Clear();
                }
                Began = Now;
                Hear(file, sound);
                file.AddPicture(job.Seen, job.Place);
                lock (_lock) { Pictures++; _free.Push(job); }
            }
        }
        catch (Exception e) { lock (_lock) { Error ??= e; _ends = true; _todo.Clear(); } }
        try
        {
            sound?.Stop();
            if (file != null && Pictures > 0)
            {
                if (Error == null) Hear(file, sound!);
                file.Finish();
            }
        }
        catch (Exception e) { Error ??= e; }
        try
        {
            file?.Dispose();
            if (ours && Pictures == 0) File.Delete(Path); // there is nothing in it
        }
        catch (Exception e) { Error ??= e; }
        if (entered) Com.Leave();
        _over = true;
        _known.Set();
    }

    private void Hear(Mp4File file, GameSound sound)
    {
        long from = Interlocked.Read(ref _began);
        while (sound.Take(out long at, out byte[] heard)) file.AddSound(at - from, heard);
    }

    private void Work(int wide, int high, PictureLook? look)
    {
        try
        {
            var picture = new FilmPicture(wide, high, look);
            while (true)
            {
                Job job;
                lock (_lock)
                {
                    while (_todo.Count == 0 && !_ends) Monitor.Wait(_lock);
                    if (_todo.Count == 0) break;
                    job = _todo.Dequeue();
                }
                int length = picture.Pack(job.Seen);
                if (job.Packed.Length < length) job.Packed = new byte[length + length / 4];
                Buffer.BlockCopy(picture.Packed, 0, job.Packed, 0, length);
                lock (_lock)
                {
                    (job.Length, job.Done) = (length, true);
                    while (_order.Count > 0 && _order.Peek().Done) Write(_order.Dequeue());
                }
            }
        }
        catch (Exception e) { lock (_lock) { Error ??= e; _ends = true; _todo.Clear(); Monitor.PulseAll(_lock); } }
        lock (_lock)
        {
            if (--_working > 0) return;
            try { _file!.Dispose(); } catch (Exception e) { Error ??= e; }
            _over = true;
        }
    }

    private void Write(Job job)
    {
        if (!_full && Error == null)
        {
            while (_file!.Pictures < job.Place) _file.Add(job.Packed, 0);
            _file.Add(job.Packed, job.Length);
            Pictures++;
            _full = _file.IsFull;
        }
        _free.Push(job);
    }
}
