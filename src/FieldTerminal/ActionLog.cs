using UnityEngine;

namespace FieldTerminal;

/// <summary>
/// Writes down everything the player does with the PDA, one line each, in the order in which it happened. They all
/// start with "Action:" so they are easy to find in BepInEx/LogOutput.log.
/// </summary>
internal static class ActionLog
{
    private sealed class Going
    {
        public required string What;
        public Func<string>? End;
        public int Steps;
        public float Last;
    }

    private static readonly List<Going> All = [];

    public static void Did(string what)
    {
        Finish(float.MaxValue); // whatever went on came first
        Plugin.Logger.LogInfo($"Action: {what}");
    }

    /// <summary>Something that goes on, such as scrolling or pulling a slider. It gets one line, once it stops.</summary>
    /// <param name="end">Where it ended up.</param>
    /// <param name="counts">Each call is a step of its own, and not only another frame.</param>
    public static void Goes(string what, Func<string>? end = null, bool counts = true)
    {
        Going? going = null;
        foreach (Going g in All) if (g.What == what) going = g;
        if (going == null) All.Add(going = new Going { What = what });
        going.End = end;
        going.Last = Time.unscaledTime;
        if (counts) going.Steps++;
    }

    /// <summary>Every frame.</summary>
    public static void Update() { if (All.Count > 0) Finish(Time.unscaledTime - 0.4f); }

    private static void Finish(float before)
    {
        for (int i = 0; i < All.Count; i++)
        {
            Going going = All[i];
            if (going.Last > before) continue;
            All.RemoveAt(i--);
            string end = "";
            try { end = going.End?.Invoke() ?? ""; }
            catch (Exception) { /* What it was about is gone by now. */ }
            Plugin.Logger.LogInfo($"Action: {going.What}{(going.Steps > 1 ? $", {going.Steps} steps" : "")}{(end.Length > 0 ? $", now {end}" : "")}");
        }
    }
}
