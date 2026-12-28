using System;
using System.Collections.Generic;
using System.Linq;

namespace FieldTerminal.Core;

/// <summary>Where a task can be done, seen from the map the player is on. In the order of the list.</summary>
public enum TaskPlace { Here, Any, Other }

/// <summary>Which places are shown. The idea is JoelHauser's, who has them as buttons for the mouse.</summary>
public readonly record struct ShownTasks(bool Here, bool Any, bool Other)
{
    public static readonly ShownTasks All = new(true, true, true);

    public bool this[TaskPlace place] => place switch { TaskPlace.Here => Here, TaskPlace.Any => Any, _ => Other };

    public IReadOnlyList<PdaTask> Of(IReadOnlyList<PdaTask> tasks, string location)
    {
        ShownTasks shown = this;
        return tasks.Where(t => shown[(TaskPlace)TaskListBuilder.Distance(t, location)]).ToList();
    }
}

/// <summary>
/// The line of filters above the list, for keys alone: up from the first task leads to it, left and right pick one, the select key
/// turns it on or off, and down leads back to the tasks.
/// </summary>
public sealed class FilterCursor
{
    public bool IsOn { get; private set; }
    public TaskPlace Place { get; private set; }

    /// <summary>Up (-1) or down (1). False: that key belongs to the list.</summary>
    /// <param name="atTop">The first task is picked and all of it can be seen, or there is none to pick.</param>
    /// <param name="tasks">How many tasks the list shows.</param>
    public bool Move(int direction, bool atTop, int tasks)
    {
        if (IsOn) { if (direction > 0 && tasks > 0) IsOn = false; return true; }
        if (direction > 0 || !atTop) return false;
        IsOn = true;
        return true;
    }

    /// <summary>One to the right (1) or left (-1). False at the ends.</summary>
    public bool Pick(int direction)
    {
        if (!IsOn) return false;
        var next = (TaskPlace)Math.Clamp((int)Place + direction, 0, 2);
        if (next == Place) return false;
        Place = next;
        return true;
    }

    public void Leave() => IsOn = false;
}
