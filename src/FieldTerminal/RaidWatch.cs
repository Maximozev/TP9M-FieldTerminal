using System.Diagnostics;
using EFT;
using EFT.Achievements;
using EFT.Quests;
using FieldTerminal.Core;
using UnityEngine;

namespace FieldTerminal;

/// <summary>
/// Notices what is finished during a raid. It runs from the start of the raid, also while the PDA is put away,
/// and only for a moment each frame.
/// </summary>
internal sealed class RaidWatch(Player player)
{
    private const double MostMilliseconds = 0.2;

    private sealed record Part(Condition Condition, string Id, string Key);
    private sealed record Followed(string Id, string Name, List<Part> Parts);

    private readonly Dictionary<IntPtr, Followed> _followed = []; // what is the same all raid is only read once
    private readonly Dictionary<IntPtr, string> _achievements = [];
    private readonly Dictionary<string, string> _chapters = []; // nameless stages of the story, and the task they belong to
    private readonly Stopwatch _watch = new();
    private readonly float _start = Time.time;
    private int _quest, _achievement;
    private float _pauseUntil;
    private bool _reportedError;

    public RaidNotices Notices { get; } = new();
    public float Seconds => Time.time - _start;

    public void Step()
    {
        if (Time.time < _pauseUntil) return;
        if (!Try(LookAround)) _pauseUntil = Time.time + 5f;
    }

    private void LookAround()
    {
        _watch.Restart();
        QuestBook? quests = player.QuestController?.Quests;
        while (quests != null && _quest < quests.Count)
        {
            int i = _quest++;
            Try(() => Look(quests[i]));
            if (_watch.Elapsed.TotalMilliseconds > MostMilliseconds) return;
        }
        AchievementsBook? book = player.AchievementsController?.AchievementsBook;
        while (book != null && _achievement < book.Count)
        {
            int i = _achievement++;
            Try(() => Look(book[i]));
            if (_watch.Elapsed.TotalMilliseconds > MostMilliseconds) return;
        }
        if (quests == null) return; // the game is not ready yet, so nothing has really been looked at
        if (!Notices.Started) Plugin.Logger.LogInfo($"Watching {_followed.Count} tasks and {_achievement} achievements in this raid");
        Notices.EndFirstLook();
        _quest = _achievement = 0;
        _pauseUntil = Time.time + 2f;
    }

    private void Look(Quest quest)
    {
        if (quest == null) return;
        bool active = quest.QuestStatus is EQuestStatus.Started or EQuestStatus.AvailableForFinish;
        // A task can be finished for good in the raid, together with its last objective.
        if (!active && !(_followed.ContainsKey(quest.Pointer) && quest.QuestStatus == EQuestStatus.Success)) return;
        if (!_followed.TryGetValue(quest.Pointer, out Followed? task) && (task = Follow(quest)) == null) return;
        foreach (Part part in task.Parts)
        {
            if (!Notices.IsNews(part.Key, quest.IsConditionDone(part.Condition))) continue;
            string text = TaskPage.Plain(GameTasks.Known(part.Condition.FormattedDescription, part.Id));
            if (text.Length == 0) // no text in any language: not meant to be seen
            {
                Plugin.Logger.LogInfo($"Finished, but it has no text, so it is not in the diary: {part.Key}");
                continue;
            }
            string title = task.Name.Length > 0 ? task.Name : _chapters.GetValueOrDefault(task.Id, "Task");
            Add(new Notice(NoticeKind.Subtask, part.Id, TaskPage.Plain(title), text, quest.Template?.TraderId ?? "", Seconds));
        }
    }

    /// <summary>Null while the game has not filled it in yet.</summary>
    private Followed? Follow(Quest quest)
    {
        string questId = quest.Id, name = GameTasks.Known(quest.Name, questId);
        if (name.Length > 0 && GameTasks.Stages(quest) is { } stages)
            foreach (string stage in stages) _chapters[stage] = name;

        ConditionsDict all = quest.Conditions;
        if (all == null || !all.ContainsKey(EQuestStatus.AvailableForFinish)) return null;
        var parts = new List<Part>();
        ConditionCollection conditions = all[EQuestStatus.AvailableForFinish];
        for (int i = 0; i < conditions.Count; i++)
        {
            Condition c = conditions[i];
            // "Complete this stage" comes together with the last objective of that stage, which says more.
            if (c == null || !c.FirstLevel || c.TryCast<ConditionQuest>() != null) continue;
            string id = c.id.ToString();
            parts.Add(new Part(c, id, $"{questId} {id}"));
        }
        return _followed[quest.Pointer] = new Followed(questId, name, parts);
    }

    private void Look(Achievement achievement)
    {
        if (achievement == null) return;
        if (!_achievements.TryGetValue(achievement.Pointer, out string? id))
        {
            if (achievement.Template is not { } known) return;
            _achievements[achievement.Pointer] = id = known.Id;
        }
        if (!Notices.IsNews(id, achievement.QuestStatus == EQuestStatus.Success, newMeansDone: true)) return;
        if (achievement.Template is not { } template) return;
        AchievementPictures.Ask(id, achievement);
        Add(new Notice(NoticeKind.Achievement, id, TaskPage.Plain(GameTasks.Known(template.Title, id)),
            TaskPage.Plain(GameTasks.Known(template.Description, id)), id, Seconds));
    }

    private void Add(Notice notice)
    {
        Notices.Add(notice);
        Plugin.Logger.LogInfo($"Finished: {notice.Kind}, {notice.Title}: {notice.Text}");
    }

    private bool Try(Action look)
    {
        try
        {
            look();
            return true;
        }
        catch (Exception e)
        {
            if (!_reportedError) Plugin.Logger.LogWarning($"A task or achievement could not be watched: {e}");
            _reportedError = true;
            return false;
        }
    }
}
