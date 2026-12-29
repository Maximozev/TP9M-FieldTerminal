using System.Diagnostics;
using System.Reflection;

namespace FieldTerminal;

/// <summary>How long the PDA itself keeps the game busy in a frame, for the log. It costs next to nothing.</summary>
internal sealed class WorkWatch
{
    private long _spent;
    private int _open;
    private long _since, _mark;
    private readonly (string Name, long Spent)[] _parts = new (string, long)[24];
    private int _count, _tidied;
    private bool _tidies;

    /// <summary>What the longest of them went into.</summary>
    public string Where { get; private set; } = "";

    /// <summary>Milliseconds: the most of one frame, and the longest frame of the whole game.</summary>
    public double Most { get; private set; }
    public float LongestFrame { get; private set; }

    /// <summary>Milliseconds in an ordinary frame: the average since the last report.</summary>
    public double Usual => _frames > 0 ? _all / _frames : 0;
    private double _all;
    private int _frames;

    public readonly struct Part(WorkWatch watch) : IDisposable
    {
        public void Dispose() => watch.Stop();
    }

    public Part Measure()
    {
        if (_open++ == 0) (_since, _tidied) = (_mark = Stopwatch.GetTimestamp(), GC.CollectionCount(0));
        return new Part(this);
    }

    /// <summary>Everything since the last note, or since the start, was for this.</summary>
    public void Note(string name)
    {
        long now = Stopwatch.GetTimestamp(), spent = now - _mark;
        _mark = now;
        for (int i = 0; i < _count; i++) if (ReferenceEquals(_parts[i].Name, name)) { _parts[i].Spent += spent; return; }
        if (_count < _parts.Length) _parts[_count++] = (name, spent);
    }

    private void Stop()
    {
        if (--_open != 0) return;
        _spent += Stopwatch.GetTimestamp() - _since;
        // Everything waits while memory is tidied up, and it hits whoever asks for some at that moment.
        _tidies |= GC.CollectionCount(0) != _tidied;
    }

    /// <param name="last">How long the frame before took, in seconds.</param>
    public void NextFrame(float last)
    {
        double spent = _spent * 1000.0 / Stopwatch.Frequency;
        (_all, _frames) = (_all + spent, _frames + 1);
        if (spent > Most)
        {
            Most = spent;
            if (spent > 3.0) Where = Largest() + (_tidies ? " while memory was tidied up" : "");
        }
        LongestFrame = Math.Max(LongestFrame, last * 1000f);
        (_spent, _count, _tidies) = (0, 0, false);
    }

    private string Largest()
    {
        string all = string.Join(", ", _parts.Take(_count).Where(p => p.Spent * 1000.0 / Stopwatch.Frequency >= 0.5).OrderByDescending(p => p.Spent).Take(4).Select(p => $"{p.Name} {p.Spent * 1000.0 / Stopwatch.Frequency:F1}"));
        return all.Length > 0 ? $" ({all})" : "";
    }

    public void Reset() => (_spent, _count, _tidies, Most, LongestFrame, Where, _all, _frames) = (0, 0, false, 0, 0f, "", 0, 0);
}

/// <summary>
/// .NET compiles a method when it runs for the first time. Taking the PDA out runs hundreds of them in one frame, and so does opening a page. So all
/// of them are compiled ahead, a few in every frame from the game's start on, without running them.
/// </summary>
internal sealed class FirstRuns
{
    private const double MostMilliseconds = 1.0;

    private readonly Stopwatch _watch = new();
    private IEnumerator<MethodBase>? _methods = All().GetEnumerator();
    private int _count, _failed;
    private double _spent;

#if NETFRAMEWORK
    // 4.1: classes that set something up when they are first used are left out at the start, see All. By now the game is ready for that. The PDA itself, the arms and
    // the screen are among them: a thousand methods, which were all compiled in the very frame in which the PDA came out.
    private static IEnumerator<MethodBase>? _late;
    private static bool _awake;
    private static int _woken;
    private static double _waking;

    public bool IsAwake => _awake;

    /// <summary>Every frame while a raid is loading, until all are done.</summary>
    public void Wake()
    {
        if (_awake) return;
        _late ??= Late().GetEnumerator();
        _watch.Restart();
        bool more = true;
        while (_watch.Elapsed.TotalMilliseconds < 3.0 && (more = _late.MoveNext()))
        {
            // What cannot be done now says so itself once it is needed.
            try { _late.Current.MethodHandle.GetFunctionPointer(); _woken++; }
            catch (Exception) { }
        }
        _waking += _watch.Elapsed.TotalMilliseconds;
        if (more) return;
        (_awake, _late) = (true, null);
        Plugin.Logger.LogInfo($"Compiled while the raid loads: {_woken} methods in {_waking:F0} ms");
    }

    private static IEnumerable<MethodBase> Late()
    {
        foreach (Assembly assembly in (Assembly[])[typeof(FirstRuns).Assembly, typeof(Core.PosePlayer).Assembly])
        foreach (Type type in assembly.GetTypes())
        {
            if (type.ContainsGenericParameters || type.TypeInitializer == null) continue;
            foreach (MethodBase method in type.GetMethods(Own).Cast<MethodBase>().Concat(type.GetConstructors(Own)))
                if (!method.IsAbstract && !method.ContainsGenericParameters && method != type.TypeInitializer) yield return method;
        }
    }
#else
    // 5.0: the first use of one of the game's classes looks up all of its functions by name, which takes up to a tenth of a second for the large ones. Dozens of them
    // were used for the first time in the very frame in which the PDA came out. So all that this plugin mentions are used once while the raid is loading.
    private static IEnumerator<Action>? _asleep;
    private static bool _awake;
    private static int _woken;
    private static double _waking;

    public bool IsAwake => _awake;

    /// <summary>Every frame while a raid is loading, until all are done. By then the game itself has used nearly all of them.</summary>
    public void Wake()
    {
        if (_awake) return;
        _asleep ??= Classes().GetEnumerator();
        _watch.Restart();
        bool more = true;
        while (_watch.Elapsed.TotalMilliseconds < 8.0 && (more = _asleep.MoveNext()))
        {
            // What cannot be done now says so itself once it is needed.
            try { _asleep.Current(); _woken++; }
            catch (Exception) { }
        }
        _waking += _watch.Elapsed.TotalMilliseconds;
        if (more) return;
        (_awake, _asleep) = (true, null);
        Plugin.Logger.LogInfo($"The game's classes that the PDA needs: {_woken} used ahead in {_waking:F0} ms");
    }

    /// <summary>Everything of the game that this plugin mentions: its file lists all of that in two tables, one of the plain classes and one of those made of others.</summary>
    private static IEnumerable<Action> Classes()
    {
        const int plain = 0x01000000, made = 0x1B000000;
        Module own = typeof(FirstRuns).Module;
        var seen = new HashSet<Type>();
        foreach (int table in (int[])[plain, made])
        for (int i = 1; i < 100000; i++)
        {
            Type? type;
            try { type = own.ResolveType(table + i); }
            catch (ArgumentOutOfRangeException) { break; } // the end of the table
            catch (Exception) { continue; } // of a mod that is not there, or stands for any
            if (type.ContainsGenericParameters || !IsGames(type) || !seen.Add(type)) continue;
            Type used = type;
            yield return () => RuntimeHelpers.RunClassConstructor(used.TypeHandle);
        }
    }

    private static bool IsGames(Type type) => Path.GetFileName(Path.GetDirectoryName(type.Assembly.Location)) == "interop";

    /// <summary>The functions of the game that this plugin calls: they have to be compiled too.</summary>
    private static IEnumerable<MethodBase> Calls()
    {
        const int plain = 0x0A000000, made = 0x2B000000;
        Module own = typeof(FirstRuns).Module;
        foreach (int table in (int[])[plain, made])
        for (int i = 1; i < 100000; i++)
        {
            MethodBase? method;
            try { method = own.ResolveMethod(table + i); }
            catch (ArgumentOutOfRangeException) { break; }
            catch (Exception) { continue; } // a field, or something that is not there
            if (method == null || method.ContainsGenericParameters || method.IsAbstract || method.DeclaringType is not { ContainsGenericParameters: false, IsGenericType: false, IsArray: false } type || !IsGames(type)) continue;
            yield return method;
        }
    }
#endif

    /// <summary>Every frame.</summary>
    public void Step()
    {
        if (_methods == null) return;
        _watch.Restart();
        bool more = true;
        try
        {
            while (_watch.Elapsed.TotalMilliseconds < MostMilliseconds && (more = _methods.MoveNext()))
            {
                // Whatever cannot be compiled now says so itself once it is needed.
                try { _methods.Current.MethodHandle.GetFunctionPointer(); _count++; } // 4.1: Mono's PrepareMethod does nothing
                catch (Exception) { _failed++; }
            }
        }
        catch (Exception e)
        {
            more = false;
            Plugin.Logger.LogWarning($"Compiling ahead stopped, the first time out may stutter: {e.Message}");
        }
        _spent += _watch.Elapsed.TotalMilliseconds;
        if (more) return;
        _methods = null;
        Plugin.Logger.LogInfo($"Compiled ahead: {_count} methods in {_spent:F0} ms{(_failed > 0 ? $", {_failed} could not be" : "")}");
    }

    private const BindingFlags Own = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    private static IEnumerable<MethodBase> All()
    {
        foreach (Assembly assembly in (Assembly[])[typeof(FirstRuns).Assembly, typeof(Core.PosePlayer).Assembly])
        foreach (Type type in assembly.GetTypes())
        {
            if (type.ContainsGenericParameters || type.TypeInitializer != null) continue; // 4.1: Mono would also run that one, long before the game is ready for it
            foreach (MethodBase method in type.GetMethods(Own).Cast<MethodBase>().Concat(type.GetConstructors(Own)))
                if (!method.IsAbstract && !method.ContainsGenericParameters) yield return method;
        }
#if !NETFRAMEWORK
        foreach (MethodBase method in Calls()) yield return method;
#endif
    }
}
