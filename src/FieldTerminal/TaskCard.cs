using FieldTerminal.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FieldTerminal;

/// <summary>What unfolds under a task: trader and map, the description, and every objective with its progress.</summary>
internal sealed class TaskCard
{
    private const float Pad = 10f, Check = 9f, TextLeft = 28f, CountWidth = 86f, DoneWidth = 38f;

    private sealed class Line
    {
        public required RectTransform Root;
        public required Image Box, Hole, Track, Fill;
        public required TextMeshProUGUI Text, Count;
        public double Shown; // counts up to the real number
    }

    private readonly PdaScreen _screen;
    private readonly RectTransform _root;
    private readonly TextMeshProUGUI _who, _about;
    private readonly List<Line> _lines = [];
    private readonly float _width;
    private PdaTask? _task;
    private Color Ground => Palette.Raised;

    /// <summary>The height when it is fully unfolded.</summary>
    public float Height { get; private set; }

    public TaskCard(PdaScreen screen, Transform content, float width)
    {
        _screen = screen;
        _width = width;
        _root = PdaScreen.Box(content, 0f, 0f, width, 10f, Ground).rectTransform;
        _root.gameObject.AddComponent<RectMask2D>();
        _who = screen.Text(_root, Pad, 7f, width - 2f * Pad, 17f, 13f, Palette.Accent, TextAlignmentOptions.TopLeft);
        _about = screen.Text(_root, Pad, 26f, width - 2f * Pad, 10f, 13f, Palette.Soft, TextAlignmentOptions.TopLeft);
        _about.textWrappingMode = TextWrappingModes.Normal;
        _about.lineSpacing = 5f;
        screen.Skin.Edge(_root.GetComponent<Image>(), true);
        Show(false);
    }

    public void Show(bool visible) { if (_root.gameObject.activeSelf != visible) _root.gameObject.SetActive(visible); }

    public void Place(float top, float height)
    {
        _root.anchoredPosition = new Vector2(0f, -top);
        _root.sizeDelta = new Vector2(_width, height);
    }

    /// <param name="fresh">Just unfolded: the counts start from nothing.</param>
    public void Fill(PdaTask task, string where, bool fresh)
    {
        _task = task;
        PdaScreen.Set(_who, where);
        float y = where.Length > 0 ? 26f : 8f;
        string about = TaskPage.Plain(task.Description);
        if (task.Objectives.Count == 0) about = about.Length > 0 ? $"{about}\n{TaskPage.NoObjectives}" : TaskPage.NoObjectives;
        PdaScreen.Set(_about, about);
        _about.rectTransform.anchoredPosition = new Vector2(Pad, -y);
        if (about.Length > 0) y += Tall(_about, _width - 2f * Pad) + 6f;

        while (_lines.Count < task.Objectives.Count) _lines.Add(NewLine());
        for (int i = 0; i < _lines.Count; i++)
        {
            Line line = _lines[i];
            line.Root.gameObject.SetActive(i < task.Objectives.Count);
            if (i >= task.Objectives.Count) continue;
            TaskObjective o = task.Objectives[i];
            if (fresh) line.Shown = 0;
            bool counts = TaskPage.Count(o, 0).Length > 0, bar = TaskPage.Part(o, 0) != null;
            float wide = _width - TextLeft - Pad - (counts ? o.Done ? DoneWidth : CountWidth : 0f);
            PdaScreen.Set(line.Text, TaskPage.Plain(o.Text));
            line.Text.color = o.Done ? Palette.Ash : Palette.Text;
            line.Count.color = o.Done ? Palette.Ash : Palette.Text;
            line.Box.color = o.Done ? Palette.Green : Palette.Ash;
            line.Hole.enabled = !o.Done;
            line.Track.enabled = line.Fill.enabled = bar;
            float text = Tall(line.Text, wide);
            line.Text.rectTransform.sizeDelta = new Vector2(wide, text);
            line.Root.anchoredPosition = new Vector2(0f, -y);
            line.Track.rectTransform.anchoredPosition = line.Fill.rectTransform.anchoredPosition = new Vector2(TextLeft, -text - 3f);
            y += text + (bar ? 12f : 6f);
        }
        Height = y + 4f;
    }

    /// <summary>Returns true while a number is still counting up.</summary>
    public bool Update(float deltaTime)
    {
        if (_task == null || !_root.gameObject.activeSelf) return false;
        bool counts = false;
        for (int i = 0; i < _task.Objectives.Count; i++)
        {
            Line line = _lines[i];
            TaskObjective o = _task.Objectives[i];
            double left = o.Current - line.Shown;
            counts |= left != 0;
            line.Shown = Math.Abs(left) < 0.01 ? o.Current : line.Shown + left * (1.0 - Math.Exp(-7.0 * deltaTime));
            PdaScreen.Set(line.Count, TaskPage.Count(o, line.Shown));
            if (TaskPage.Part(o, line.Shown) is { } part) line.Fill.rectTransform.sizeDelta = new Vector2((_width - TextLeft - Pad) * part, 3f);
        }
        return counts;
    }

    private static float Tall(TextMeshProUGUI label, float width)
    {
        // Measured before the size is set, because the wrapping depends on it.
        float height = label.GetPreferredValues(label.text, width, 0f).y;
        label.rectTransform.sizeDelta = new Vector2(width, height);
        return height;
    }

    private Line NewLine()
    {
        RectTransform root = PdaScreen.Place(_root, 0f, 0f, _width, 10f);
        TextMeshProUGUI text = _screen.Text(root, TextLeft, 0f, 10f, 10f, 13f, Palette.Text, TextAlignmentOptions.TopLeft);
        text.textWrappingMode = TextWrappingModes.Normal;
        return new Line
        {
            Root = root, Text = text,
            Box = PdaScreen.Box(root, Pad, 3.5f, Check, Check, Palette.Ash),
            Hole = PdaScreen.Box(root, Pad + 1.3f, 4.8f, Check - 2.6f, Check - 2.6f, Ground),
            Count = _screen.Text(root, _width - Pad - CountWidth, 0f, CountWidth, 17f, 13f, Palette.Text, TextAlignmentOptions.TopRight),
            Track = PdaScreen.Box(root, TextLeft, 0f, _width - TextLeft - Pad, 3f, Palette.Ink),
            Fill = PdaScreen.Box(root, TextLeft, 0f, 0f, 3f, Palette.Accent),
        };
    }
}
