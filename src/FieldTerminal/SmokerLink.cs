using System.Reflection;
using UnityEngine;

namespace FieldTerminal;

/// <summary>
/// SMOKER, a mod for cigarettes. While one hangs in the lips the left hand can go to it and hold it up for a look, as it does beside a weapon. That mod
/// decides when and knows how the hand holds it; here the right hand takes the PDA aside for that time, and the arm is posed. Without that mod, or with one
/// too old for it, nothing of this happens.
/// </summary>
internal sealed class SmokerLink
{
    private const int HasOne = 1, Wants = 2, WasAsked = 4, IsBusy = 8, NearlyBack = 16;
    private delegate bool PalmCall(float[] from, float[] to);

    private readonly float[] _from = new float[12], _to = new float[14];
    private Func<int, bool, int>? _step;
    private Func<string?>? _look, _toLips;
    private PalmCall? _palm;
    private Action? _fingers;
    private bool _searched;
    private int _says;

    /// <summary>A cigarette or a cigar is in the lips or in the left hand.</summary>
    public bool Smoking => (_says & HasOne) != 0;
    /// <summary>The left hand would like to go to it, by itself or because the player wants a look.</summary>
    public bool Due => (_says & Wants) != 0;
    public bool Asked => (_says & WasAsked) != 0;
    /// <summary>The left hand is on its way with it, and at the end of that as good as back.</summary>
    public bool Busy => (_says & IsBusy) != 0;
    public bool Homeward => (_says & NearlyBack) != 0;

    /// <param name="holds">0: no PDA in the hands, 1: in both, 2: in the left one, 3: the right one takes it aside for the left one to go.</param>
    /// <param name="free">The left hand may go, the right one has the PDA out of its way.</param>
    public void Step(int holds, bool free)
    {
        if (!_searched) Find();
        if (_step == null) return;
        try { _says = _step(holds, free); }
        catch (Exception e) { GiveUp(e); }
    }

    /// <summary>Null when the hand goes for a look as soon as it can, else why not.</summary>
    public string? Look() => Ask(_look);

    /// <summary>Smoking with both hands, it goes into the lips so that they are free. Null when it does.</summary>
    public string? ToLips() => Ask(_toLips);

    private string? Ask(Func<string?>? what)
    {
        if (!_searched) Find();
        if (what == null) return "not smoking";
        try { return what(); }
        catch (Exception e) { GiveUp(e); return "it does not work"; }
    }

    /// <summary>Poses the left arm. Out of view it waits at the given place, and from there it goes to the cigarette and back.</summary>
    /// <param name="waits">0: the arm is where it was, 1: there.</param>
    /// <param name="hangs">Which way its elbow goes there.</param>
    public void Pose(ArmPoser arm, Vector3 wrist, Quaternion hand, float waits, Vector3 hangs)
    {
        if (_palm == null || waits <= 0f && !Busy) return;
        try
        {
            Vector3 shoulder = arm.ShoulderAt;
            (_from[0], _from[1], _from[2]) = (wrist.x, wrist.y, wrist.z);
            (_from[3], _from[4], _from[5], _from[6]) = (hand.x, hand.y, hand.z, hand.w);
            (_from[7], _from[8], _from[9]) = (shoulder.x, shoulder.y, shoulder.z);
            (_from[10], _from[11]) = arm.Lengths;
            if (!Busy || !_palm(_from, _to)) { arm.Lay(wrist, hand, waits, hangs, default); return; }
            float leaves = Mathf.SmoothStep(0f, 1f, _to[7] / 0.3f);
            arm.Lay(new Vector3(_to[0], _to[1], _to[2]), new Quaternion(_to[3], _to[4], _to[5], _to[6]), Mathf.Max(waits, leaves),
                Vector3.Lerp(hangs.normalized, new Vector3(_to[8], _to[9], _to[10]).normalized, leaves), new Vector3(_to[11], _to[12], _to[13]));
            _fingers!();
        }
        catch (Exception e) { GiveUp(e); }
    }

    private void Find()
    {
        _searched = true;
        try
        {
            // The newest, when that mod was loaded again while the game runs.
            Type? link = AppDomain.CurrentDomain.GetAssemblies().LastOrDefault(a => a.GetName().Name == "Smoker.Client")?.GetType("Smoker.Client.TabletLink");
            if (link == null) return;
            T Call<T>(string name) where T : Delegate => (T)Delegate.CreateDelegate(typeof(T), link.GetMethod(name, BindingFlags.Public | BindingFlags.Static) ?? throw new MissingMethodException(link.FullName, name));
            (_look, _toLips, _palm, _fingers) = (Call<Func<string?>>("Look"), Call<Func<string?>>("ToLips"), Call<PalmCall>("Palm"), Call<Action>("Fingers"));
            _step = Call<Func<int, bool, int>>("Step");
            Plugin.Logger.LogInfo("SMOKER found: with the PDA in the hands the left one can go to the cigarette");
        }
        catch (Exception e) { GiveUp(e); }
    }

    private void GiveUp(Exception e)
    {
        (_step, _look, _toLips, _palm, _fingers, _says) = (null, null, null, null, null, 0);
        Plugin.Logger.LogWarning($"SMOKER is different from what was expected, the cigarette stays in the lips while the PDA is out: {e.Message}");
    }
}
