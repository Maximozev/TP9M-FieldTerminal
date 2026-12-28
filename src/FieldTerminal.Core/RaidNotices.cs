using System;
using System.Collections.Generic;

namespace FieldTerminal.Core;

public enum NoticeKind { Achievement, Subtask }

/// <param name="Id">The achievement, or the objective.</param>
/// <param name="PictureId">The achievement, or the trader who gave the task.</param>
/// <param name="At">Seconds since the raid started.</param>
public sealed record Notice(NoticeKind Kind, string Id, string Title, string Text, string PictureId, float At);

/// <summary>What was finished in this raid, newest first. Knows what was already done before it.</summary>
public sealed class RaidNotices
{
    private readonly Dictionary<string, bool> _done = [];
    private readonly HashSet<string> _shown = [];
    private readonly List<Notice> _all = [];

    public IReadOnlyList<Notice> All => _all;
    private readonly List<NoticeKind> _unread = [];

    /// <summary>How many are new, of the kinds that are shown.</summary>
    public int Unread(bool objectives = true, bool achievements = true)
    {
        int count = 0;
        foreach (NoticeKind kind in _unread) if (kind == NoticeKind.Achievement ? achievements : objectives) count++;
        return count;
    }

    /// <summary>Everything has been looked at once, so what appears from now on is new.</summary>
    public bool Started { get; private set; }

    /// <summary>Returns true when this was finished just now and has not been shown yet.</summary>
    /// <param name="newMeansDone">It only turns up once it is finished, like an achievement. Otherwise the first look only remembers it.</param>
    public bool IsNews(string id, bool done, bool newMeansDone = false)
    {
        bool known = _done.TryGetValue(id, out bool before);
        _done[id] = done;
        if (!Started || !done || (known ? before : !newMeansDone)) return false;
        return _shown.Add(id);
    }

    public void EndFirstLook() => Started = true;

    public void Add(Notice notice)
    {
        _all.Insert(0, notice);
        _unread.Add(notice.Kind);
    }

    public void MarkRead(bool objectives = true, bool achievements = true) => _unread.RemoveAll(kind => kind == NoticeKind.Achievement ? achievements : objectives);

    public static string Ago(float seconds) => seconds < 60f ? "Just now" : $"{(int)(seconds / 60f)} min ago";
}
