using System;
using System.Collections.Generic;
using System.Linq;

namespace FieldTerminal.Core;

// Builds the PDA task list for the current map and formats objective progress.
public static class TaskListBuilder
{
    const string AnyLocation = "any";

    // null, empty or "any" means the task is not tied to a map.
    static bool IsAny(string? locationId)
    {
        if (locationId == null) return true;
        var s = locationId.Trim();
        return s.Length == 0 || string.Equals(s, AnyLocation, StringComparison.OrdinalIgnoreCase);
    }

    // Tasks name their map by the game's internal id (SPT_Data/database/locations/*/base.json).
    static readonly Dictionary<string, string> InternalIds = new()
    {
        ["56f40101d2720b2a4d8b45d6"] = "bigmap", ["55f2d3fd4bdc2d5f408b4567"] = "factory4_day",
        ["59fc81d786f774390775787e"] = "factory4_night", ["6a8dd1325e15a5ea2e010820"] = "factory_event",
        ["69af492a4819ea4ba10a69c5"] = "icebreaker", ["5714dbc024597771384a510d"] = "interchange",
        ["5b0fc42d86f7744a585f9105"] = "laboratory", ["6a294a5b5eb5f9a1700417b7"] = "laboratory_dark",
        ["6a8dd0941fc6ba7a9505908f"] = "laboratory_event", ["6733700029c367a3d40b02af"] = "labyrinth",
        ["5704e4dad2720bb55b8b4567"] = "lighthouse", ["5704e5fad2720bc05b8b4567"] = "rezervbase",
        ["653e6760052c01c1c805532f"] = "sandbox", ["65b8d6f5cdde2479cb2a3125"] = "sandbox_high",
        ["68236e8153654e8c1200798a"] = "sandbox_start", ["5704e554d2720bac5b8b456e"] = "shoreline",
        ["5714dc692459777137212e12"] = "tarkovstreets", ["65cc8f81a9aac3e77d0cfd3e"] = "terminal",
        ["5704e3c2d2720bac5b8b4567"] = "woods",
    };

    // Map ids that mean the same place.
    static string Normalize(string locationId)
    {
        var s = locationId.Trim().ToLowerInvariant();
        if (InternalIds.TryGetValue(s, out var name)) s = name;
        if (s == "factory4_day" || s == "factory4_night") return "factory";
        if (s == "sandbox" || s == "sandbox_high" || s == "sandbox_start") return "sandbox";
        return s;
    }

    /// <summary>Nothing about them has changed since they were last read.</summary>
    public static bool Same(IReadOnlyList<PdaTask> a, IReadOnlyList<PdaTask> b)
    {
        static bool Equal<T>(IReadOnlyList<T>? x, IReadOnlyList<T>? y, Func<T, T, bool> same)
        {
            if (x == null || y == null || x.Count != y.Count) return ReferenceEquals(x, y);
            for (int i = 0; i < x.Count; i++) if (!same(x[i], y[i])) return false;
            return true;
        }
        return Equal(a, b, (p, q) => p with { Objectives = q.Objectives, Stages = q.Stages } == q
            && Equal(p.Objectives, q.Objectives, (m, n) => m with { Maps = n.Maps } == n && Equal(m.Maps, n.Maps, (u, v) => u == v)) && Equal(p.Stages, q.Stages, (u, v) => u == v));
    }

    static bool SameMap(string locationId, string currentLocation)
    {
        return string.Equals(Normalize(locationId), Normalize(currentLocation), StringComparison.Ordinal);
    }

    // Finished means at least one required objective and all of them done.
    static bool IsFinished(PdaTask task)
    {
        var required = task.Objectives.Where(o => !o.Optional).ToList();
        if (required.Count == 0) return false;
        return required.All(o => o.Done);
    }

    /// <summary>All active tasks: those for the current map first, then those for any map, then other maps.</summary>
    public static IReadOnlyList<PdaTask> Build(IEnumerable<PdaTask> tasks, string currentLocation)
    {
        var current = (currentLocation ?? string.Empty).Trim();
        return JoinStages(tasks.ToList())
            .OrderBy(t => Distance(t, current))
            .ThenBy(t => IsFinished(t) ? 1 : 0)
            .ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    // 0: something to do on this map, 1: not tied to a map, 2: only on other maps.
    public static int Distance(PdaTask task, string current)
    {
        if (!IsAny(task.LocationId)) return current.Length > 0 && SameMap(task.LocationId!, current) ? 0 : 2;
        var open = task.Objectives.Where(o => !o.Done).ToList();
        if (current.Length > 0 && open.Any(o => o.Maps != null && o.Maps.Any(m => SameMap(m, current)))) return 0;
        return open.Count == 0 || open.Any(o => o.Maps == null) ? 1 : 2;
    }

    // Moves the objectives of nameless stages into the chapter they belong to. A stage without a chapter is named
    // after its first objective, and one without any text is the game's own bookkeeping.
    static IEnumerable<PdaTask> JoinStages(List<PdaTask> tasks)
    {
        var stages = tasks.Where(t => string.IsNullOrWhiteSpace(t.Name)).ToList();
        foreach (var task in tasks.Where(t => !string.IsNullOrWhiteSpace(t.Name)))
        {
            var own = stages.Where(s => task.Stages != null && task.Stages.Contains(s.Id)).ToList();
            stages.RemoveAll(own.Contains);
            yield return own.Count == 0 ? task : task with { Objectives = task.Objectives.Concat(own.SelectMany(WithMap)).ToList() };
        }
        foreach (var stage in stages)
            if (stage.Objectives.Count > 0) yield return stage with { Name = stage.Objectives[0].Text };
    }

    static IEnumerable<TaskObjective> WithMap(PdaTask stage) =>
        IsAny(stage.LocationId) ? stage.Objectives : stage.Objectives.Select(o => o.Maps == null ? o with { Maps = [stage.LocationId!] } : o);
}

// Opens, closes and switches the PDA between two-handed and one-handed poses.
public sealed class PdaStateMachine
{
    const float GraceSeconds = 3.0f;

    public PdaMode Mode { get; private set; } = PdaMode.Hidden;
    public bool Visible { get; private set; }
    public string Message { get; private set; } = string.Empty;

    float messageTime;
    float graceTime;

    void Close()
    {
        Mode = PdaMode.Hidden;
        Visible = false;
        Message = string.Empty;
        messageTime = 0f;
        graceTime = 0f;
    }

    /// <summary>Out or away. With a handgun in the hand it comes out beside it, in one hand. Anything else that is held is put away for it.</summary>
    /// <param name="both">The handgun is put away as well, and the PDA comes in both hands.</param>
    public void ToggleDraw(PlayerContext c, bool both = false)
    {
        if (Mode != PdaMode.Hidden)
        {
            Close();
            return;
        }

        if (!c.Alive || c.LongAction) return;

        Mode = c.HoldingHandgun && !both ? PdaMode.OneHanded : PdaMode.TwoHanded;
        Visible = true;
        Message = string.Empty;
        messageTime = 0f;
        graceTime = GraceSeconds;
    }

    public void ToggleHands(PlayerContext c)
    {
        if (Mode == PdaMode.Hidden) return;
        Message = string.Empty; // of something else that was refused before
        messageTime = 0f;

        if (Mode == PdaMode.OneHanded)
        {
            Mode = PdaMode.TwoHanded;
            graceTime = GraceSeconds;
            return;
        }

        if (c.HasHandgun)
        {
            Mode = PdaMode.OneHanded;
            graceTime = GraceSeconds;
            return;
        }

        Refuse("No handgun equipped");
    }

    /// <summary>Shows for a moment why something is not possible.</summary>
    public void Refuse(string why)
    {
        Message = why;
        messageTime = GraceSeconds;
    }

    public void Tick(PlayerContext c, float deltaTime)
    {
        if (messageTime > 0f)
        {
            messageTime -= deltaTime;
            if (messageTime <= 0f)
            {
                messageTime = 0f;
                Message = string.Empty;
            }
        }

        if (Mode == PdaMode.Hidden) return;

        if (!c.Alive || c.LongAction)
        {
            Close();
            return;
        }

        Visible = !c.ShortAction;

        // One-handed without a handgun falls back to two-handed, also during the grace period.
        if (Mode == PdaMode.OneHanded && !c.HasHandgun)
        {
            Mode = PdaMode.TwoHanded;
            graceTime = GraceSeconds;
        }

        // The grace period ends at once when the hands match what the mode wants.
        if (Mode == PdaMode.TwoHanded && !c.HoldingHandgun && !c.HoldingOtherItem) graceTime = 0f;
        if (Mode == PdaMode.OneHanded && c.HoldingHandgun) graceTime = 0f;

        if (graceTime > 0f)
        {
            graceTime -= deltaTime;
            if (graceTime > 0f) return;
        }

        if (Mode == PdaMode.TwoHanded)
        {
            if (c.HoldingOtherItem)
            {
                Close();
            }
            else if (c.HoldingHandgun)
            {
                Mode = PdaMode.OneHanded;
                graceTime = GraceSeconds;
            }
            return;
        }

        if (Mode == PdaMode.OneHanded)
        {
            if (c.HoldingOtherItem)
            {
                Close();
            }
            else if (!c.HoldingHandgun)
            {
                Mode = PdaMode.TwoHanded;
                graceTime = GraceSeconds;
            }
        }
    }

    public void Reset()
    {
        Close();
    }
}
