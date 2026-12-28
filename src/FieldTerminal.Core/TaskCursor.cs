using System;
using System.Collections.Generic;
using System.Linq;

namespace FieldTerminal.Core;

/// <summary>Which task is picked, which one is unfolded, and how far the list is scrolled.</summary>
public sealed class TaskCursor
{
    const float Step = 60f;
    private IReadOnlyList<string> _ids = [];
    private float[] _heights = [];

    public int Index { get; private set; }
    public string? Selected => Index < _ids.Count ? _ids[Index] : null;
    public string? Opened { get; private set; }
    public float Scroll { get; private set; }
    public float View { get; set; } = 1f;
    public float MostScroll => Math.Max(0f, _heights.Sum() - View);

    /// <summary>Keeps the same task picked when the list changes around it.</summary>
    public void SetTasks(IReadOnlyList<string> ids)
    {
        string? before = Selected;
        _ids = ids;
        int same = before == null ? -1 : ids.ToList().IndexOf(before);
        Index = same >= 0 ? same : Math.Clamp(Index, 0, Math.Max(0, ids.Count - 1));
        if (Opened != null && !ids.Contains(Opened)) Opened = null;
    }

    public void SetHeights(float[] heights)
    {
        _heights = heights;
        Scroll = Math.Clamp(Scroll, 0f, MostScroll);
    }

    /// <summary>Unfolds the picked task, or folds it again. Call Reveal once the new heights are set.</summary>
    public bool Toggle()
    {
        if (Selected == null) return false;
        Opened = Opened == Selected ? null : Selected;
        return true;
    }

    /// <summary>Which task lies there, measured from the top of the list. Null: none.</summary>
    /// <param name="inRow">How far below its top.</param>
    public int? At(float down, out float inRow)
    {
        inRow = 0f;
        if (down < 0f || _heights.Length != _ids.Count) return null;
        for (int i = 0; i < _heights.Length; i++)
        {
            if (down < _heights[i]) { inRow = down; return i; }
            down -= _heights[i];
        }
        return null;
    }

    public void Pick(int index) { if (index >= 0 && index < _ids.Count) Index = index; }

    /// <summary>Next (1) or previous (-1) task. A long unfolded task is scrolled through first.</summary>
    public bool Move(int direction)
    {
        if (Selected == null || _heights.Length != _ids.Count) return false;
        float top = Top(Index), bottom = top + _heights[Index];
        if (Opened == Selected && direction > 0 && bottom > Scroll + View + 1f) return ScrollBy(Math.Min(Step, bottom - View - Scroll));
        if (Opened == Selected && direction < 0 && top < Scroll - 1f) return ScrollBy(Math.Max(-Step, top - Scroll));
        int next = Index + direction;
        if (next < 0 || next >= _ids.Count) return false;
        Index = next;
        Reveal();
        return true;
    }

    public bool ScrollBy(float distance)
    {
        float before = Scroll;
        Scroll = Math.Clamp(Scroll + distance, 0f, MostScroll);
        return Math.Abs(before - Scroll) > 0.01f;
    }

    /// <summary>Scrolls just far enough to show the picked task, from its top if it is too tall.</summary>
    public void Reveal()
    {
        if (Selected == null || _heights.Length != _ids.Count) return;
        float top = Top(Index), bottom = top + _heights[Index];
        if (bottom > Scroll + View) Scroll = bottom - View;
        if (top < Scroll) Scroll = top;
        Scroll = Math.Clamp(Scroll, 0f, MostScroll);
    }

    private float Top(int index) => _heights.Take(index).Sum();
}
