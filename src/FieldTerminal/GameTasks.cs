using EFT;
using EFT.Quests;
using FieldTerminal.Core;

namespace FieldTerminal;

/// <summary>Reads the player's active tasks, with live progress, from the game.</summary>
internal sealed class GameTasks
{
    private readonly Dictionary<string, string> _texts = [];
    private List<PdaTask> _reading = [];
    private int _next;
    private float _pauseUntil;
    private double _slowest;
    private bool _reportedError, _reported;

    /// <summary>The next Step starts from the beginning at once.</summary>
    public void Refresh()
    {
        _reading = [];
        _next = 0;
        _pauseUntil = 0f;
    }

    /// <summary>
    /// Reads one task, so that a long list does not cost frames. Returns the whole list for the
    /// current map when the last one is read, then rests for a while.
    /// </summary>
    /// <param name="shown">Their page is open, so they are read again sooner.</param>
    public IReadOnlyList<PdaTask>? Step(Player player, bool shown)
    {
        if (UnityEngine.Time.time < _pauseUntil) return null;
        QuestBook? book = player.QuestController?.Quests;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (book != null && _next < book.Count)
        {
            bool read = false;
            try { read = Read(book[_next++]); }
            catch (Exception e)
            {
                if (!_reportedError) Plugin.Logger.LogWarning($"A task could not be read: {e}");
                _reportedError = true;
            }
            // Finished and locked tasks cost almost nothing: pass over them until the time for this frame is used.
            if (!read && watch.Elapsed.TotalMilliseconds < 0.5) continue;
            _slowest = Math.Max(_slowest, watch.Elapsed.TotalMilliseconds);
            return null;
        }

        List<PdaTask> tasks = _reading;
        Refresh();
        _pauseUntil = UnityEngine.Time.time + (shown ? 1f : 4f);
        IReadOnlyList<PdaTask> here = TaskListBuilder.Build(tasks, player.Location);
        if (!_reported)
        {
            _reported = true;
            Plugin.Logger.LogInfo($"Tasks: {tasks.Count} active in the game, {here.Count} to show on {player.Location}, slowest step {_slowest:F1} ms");
        }
        return here;
    }

    private bool Read(Quest quest)
    {
        if (quest == null || quest.QuestStatus is not (EQuestStatus.Started or EQuestStatus.AvailableForFinish)) return false;
        string name = Known(quest.Name, quest.Id);
        _reading.Add(new PdaTask(quest.Id, name, quest.Template?.LocationId, Objectives(quest, name.Length > 0),
            quest.Template?.TraderId, Known(quest.Description, quest.Id), Stages(quest)));
        return true;
    }

    /// <summary>The game gives back the id when a text does not exist.</summary>
    internal static string Known(string? text, string id) =>
        string.IsNullOrWhiteSpace(text) || text.StartsWith(id, StringComparison.Ordinal) ? "" : text;

    /// <summary>The story chapters are finished by finishing other, nameless tasks.</summary>
    internal static List<string>? Stages(Quest quest)
    {
        ConditionsDict all = quest.Conditions;
        if (all == null || !all.ContainsKey(EQuestStatus.AvailableForFinish)) return null;
        ConditionCollection conditions = all[EQuestStatus.AvailableForFinish];
        List<string>? stages = null;
        for (int i = 0; i < conditions.Count; i++)
            if (conditions[i]?.TryCast<ConditionQuest>()?.target is { Length: > 0 } target) (stages ??= []).Add(target);
        return stages;
    }

    private List<TaskObjective> Objectives(Quest quest, bool named)
    {
        var shown = new List<TaskObjective>();
        var hidden = new List<TaskObjective>();
        ConditionsDict all = quest.Conditions;
        if (all == null || !all.ContainsKey(EQuestStatus.AvailableForFinish)) return shown;
        ConditionCollection conditions = all[EQuestStatus.AvailableForFinish];
        for (int i = 0; i < conditions.Count; i++)
        {
            Condition c = conditions[i];
            if (c == null || !c.FirstLevel) continue;
            string id = c.id.ToString();
            if (!_texts.TryGetValue(id, out string? text)) _texts[id] = text = Known(c.FormattedDescription, id);
            if (text.Length == 0) continue; // no text in any language: not meant to be seen
            bool done = quest.IsConditionDone(c);
            var objective = new TaskObjective(text, Progress(quest, c), c.value, done, Maps: Maps(c));
            (quest.CheckVisibilityStatus(c) ? shown : hidden).Add(objective);
        }
        // Steps the game keeps hidden stay hidden when they belong to a nameless stage of the story.
        return shown.Count > 0 || !named ? shown : hidden;
    }

    private static double Progress(Quest quest, Condition c)
    {
        if (c.value <= 1f) return 0; // nothing to count
        return quest.ProgressCheckers.TryGetValue(c, out ConditionProgressChecker checker) && checker != null && checker.HasGetter()
            ? checker.CurrentValue
            : quest.CalculateConditionProgress(c).Item1;
    }

    /// <summary>The maps an objective is limited to, or null.</summary>
    private static string[]? Maps(Condition c)
    {
        ConditionCollection? parts = c.TryCast<ConditionCounterCreator>()?.Conditions;
        if (parts == null) return null;
        for (int i = 0; i < parts.Count; i++)
            if (parts[i].TryCast<ConditionLocation>()?.target is { } maps) return maps.Select(m => m ?? "").ToArray();
        return null;
    }
}
