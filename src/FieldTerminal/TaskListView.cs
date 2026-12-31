using FieldTerminal.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FieldTerminal;

/// <summary>The tasks page: rows with the trader's picture and the name, grouped by map. The picked one can be unfolded.</summary>
internal sealed class TaskListView
{
    private const float Side = 6f, ProgressWide = 38f;
    private const int FirstRows = 12, MoreRows = 4; // made in the first frame, and in each one after it

    private sealed class Row
    {
        public required RectTransform Root;
        public required Image Back, Face, Mark; // Mark: the bar at the right end
        public required TextMeshProUGUI Initial, Title;
        public TextMeshProUGUI? Trader; // beside or under the name
        public required TextMeshProUGUI Progress;
        public float Room; // for the name, when there is no progress to show
        public bool IsDone;
        public string Id = "";
        public float Lit; // 0 to 1, how much it looks picked
    }

    private sealed record Group(RectTransform Root, TextMeshProUGUI Name, Image Line);

    private readonly PdaScreen _screen;
    private readonly RectTransform _content;
    private readonly TextMeshProUGUI _empty, _emptyHint;
    private readonly List<Row> _rows = [];
    private readonly List<Group> _groups = [];
    private readonly TaskCard _card;
    private readonly TaskCursor _cursor = new();
    private readonly Skin _skin;
    private float RowHeight => _skin.RowHeight;
    private float Gap => _skin.RowGap;
    private float Header => _skin.GroupHeight;
    private bool _returns; // made anew: goes back to where it was at once
    private readonly float _width, _view;
    private IReadOnlyList<PdaTask> _all = [], _tasks = []; // all of them, and those that are shown
    private (bool Here, bool Any, bool Other) _filter = (true, true, true);
    private int[] _where = [];
    private string _location = "", _cardTask = "";
    private float _scroll, _open;
    private bool _stale, _rests;
    private (string?, string?, float, int) _last;
    private float _nextLook;

    /// <summary>All tasks, also those that are not shown.</summary>
    public int Total => _all.Count;
    public int Count => _tasks.Count;
    /// <summary>How many tasks have something to do on this map.</summary>
    public int Here { get; private set; }
    public int Index => _cursor.Index;
    public PdaTask? Selected => Index < _tasks.Count ? _tasks[Index] : null;
    public float Place => _cursor.MostScroll > 0f ? Mathf.Clamp01(_scroll / _cursor.MostScroll) : 0f;
    public float Size => _view / (_view + _cursor.MostScroll);
    public bool IsOpen => _cursor.Opened != null && _cursor.Opened == _cursor.Selected;

    /// <summary>Something on the page is scrolling, unfolding or changing colour.</summary>
    public bool IsMoving { get; private set; }

    /// <param name="before">The same page before it was made anew.</param>
    public TaskListView(PdaScreen screen, Transform panel, float width, float height, TaskListView? before)
    {
        (_screen, _skin) = (screen, screen.Skin);
        if (before != null) (_cursor, _all, _tasks, _where, _filter, _location, Here, _stale, _returns) = (before._cursor, before._all, before._tasks, before._where, before._filter, before._location, before.Here, true, true);
        _width = width - 2f * Side;
        _cursor.View = _view = height;
        _content = PdaScreen.Place(panel, Side, 0f, _width, 10f);
        _card = new TaskCard(screen, _content, _width);
        _empty = screen.Text(panel, 0f, height / 2f - 26f, width, 22f, 15.5f, Palette.Text, TextAlignmentOptions.Center);
        _emptyHint = screen.Note(panel, 0f, height / 2f - 2f, width, 40f, 12.5f, Palette.Ash, TextAlignmentOptions.Top);
        if (before != null) Empty();
    }

    public void SetTasks(IReadOnlyList<PdaTask> tasks, string location)
    {
        if (location == _location && TaskListBuilder.Same(_all, tasks)) return;
        _all = tasks;
        _location = location;
        Here = tasks.Count(t => TaskListBuilder.Distance(t, location) == 0);
        Pick();
    }

    /// <summary>Which tasks are shown, by where they are done.</summary>
    public void Filter(bool here, bool any, bool other)
    {
        if (_filter == (here, any, other)) return;
        _filter = (here, any, other);
        Pick();
    }

    private void Pick()
    {
        _tasks = _all.Where(t => TaskListBuilder.Distance(t, _location) switch { 0 => _filter.Here, 1 => _filter.Any, _ => _filter.Other }).ToList();
        _where = _tasks.Select(t => TaskListBuilder.Distance(t, _location)).ToArray();
        _cursor.SetTasks(_tasks.Select(t => t.Id).ToList());
        Empty();
        _stale = true;
    }

    private void Empty()
    {
        bool hidden = _all.Count > 0;
        PdaScreen.Set(_empty, _tasks.Count > 0 ? "" : hidden ? "No tasks to show" : TaskPage.Empty);
        PdaScreen.Set(_emptyHint, _tasks.Count > 0 ? "" : hidden ? "The buttons above hide them." : TaskPage.EmptyHint);
    }

    public void ScrollTo(float part) => _cursor.ScrollTo(part);

    /// <summary>The task whose row is at this height of the page, or -1.</summary>
    public int At(float y)
    {
        for (int i = 0; i < _tasks.Count && i < _rows.Count; i++)
        {
            float top = -_rows[i].Root.anchoredPosition.y - _scroll;
            if (y >= top && y < top + RowHeight) return i;
        }
        return -1;
    }

    /// <summary>The row under the mouse pointer, or -1.</summary>
    public int Pointed { get; set; } = -1;

    /// <summary>A click on a row picks it and unfolds it, or folds it again.</summary>
    public bool Click(string id) => _tasks.TakeWhile(t => t.Id != id).Count() is var index && index < _tasks.Count && _cursor.Pick(index) && Toggle();

    public string? IdAt(float y) => At(y) is >= 0 and var index ? _tasks[index].Id : null;

    public bool Move(int direction) => _cursor.Move(direction);

    public bool Toggle()
    {
        if (!_cursor.Toggle()) return false;
        Fill();
        _cursor.Reveal();
        return true;
    }

    public bool Scroll(float notches) => _cursor.ScrollBy(notches * RowHeight);

    /// <summary>Puts the texts in the rows and the card, and tells the cursor how tall everything will be.</summary>
    /// <remarks>Only while the page is shown: texts on a hidden page cannot be measured.</remarks>
    private void Fill()
    {
        _stale = false;
        // As many as fit on the page. The others follow a few at a time, see Update: all at once was a jerk in the raid.
        int first = _returns ? _tasks.Count : Math.Min(_tasks.Count, FirstRows);
        while (_rows.Count < first) _rows.Add(NewRow());
        for (int i = 0; i < _rows.Count; i++) FillRow(i);

        if (_cursor.Opened is { } opened)
        {
            bool fresh = _cardTask != opened && !_returns;
            if (fresh) _open = 0f;
            _cardTask = opened;
            _card.Show(true);
            PdaTask task = _tasks.First(t => t.Id == opened);
            _card.Fill(task, Where(task), fresh);
        }
        else if (_tasks.All(t => t.Id != _cardTask)) { _cardTask = ""; _open = 0f; }

        var heights = new float[_tasks.Count];
        for (int i = 0; i < heights.Length; i++)
            heights[i] = (StartsGroup(i) ? Header : 0f) + RowHeight + Gap + (_tasks[i].Id == _cursor.Opened ? _card.Height : 0f);
        _cursor.SetHeights(heights);
        if (!_returns) return;
        _returns = false;
        _cursor.Reveal();
        (_scroll, _open) = (_cursor.Scroll, _cursor.Opened != null ? 1f : 0f);
    }

    private void FillRow(int i)
    {
        Row row = _rows[i];
        row.Root.gameObject.SetActive(i < _tasks.Count);
        if (i >= _tasks.Count) return;
        PdaTask task = _tasks[i];
        if (row.Id != task.Id)
        {
            row.Id = task.Id;
            row.Lit = task.Id == _cursor.Selected ? 1f : 0f;
            row.Face.sprite = null;
            row.Face.color = Palette.Ink;
            string trader = Traders.Name(task.TraderId);
            PdaScreen.Set(row.Initial, _skin.Face <= 0f ? ">" : trader.Length > 0 ? trader[..1] : "?");
            if (row.Trader != null) PdaScreen.Set(row.Trader, trader);
        }
        PdaScreen.Set(row.Title, TaskPage.Title(task));
        string progress = TaskPage.Progress(task);
        PdaScreen.Set(row.Progress, progress);
        row.IsDone = progress == "Done";
        row.Title.rectTransform.sizeDelta = new Vector2(row.Room - (progress.Length > 0 ? ProgressWide + 6f : 0f), row.Title.rectTransform.sizeDelta.y);
    }

    private bool StartsGroup(int i) => i == 0 || _where[i] != _where[i - 1];

    /// <summary>Every frame: unfolding, the picked row, pictures that arrived, and scrolling.</summary>
    public void Update(float deltaTime)
    {
        // A list at rest stays as it is. Now and then it is gone through all the same, for pictures that have arrived.
        var state = (_cursor.Selected, _cursor.Opened, _cursor.Scroll, Pointed);
        if (!_stale && _rests && state == _last && Time.time < _nextLook) { IsMoving = false; return; }
        (_last, _nextLook) = (state, Time.time + 0.5f);
        if (_stale) Fill();
        else for (int more = 0; more < MoreRows && _rows.Count < _tasks.Count; more++)
        {
            _rows.Add(NewRow());
            FillRow(_rows.Count - 1);
        }
        bool open = _cursor.Opened != null, moving = Mathf.Abs(_scroll - _cursor.Scroll) > 0.15f;
        float openBefore = _open;
        _open = Mathf.MoveTowards(_open, open ? 1f : 0f, deltaTime / 0.22f);
        if (!open && _open <= 0f) _cardTask = "";
        float unfolded = 1f - Mathf.Pow(1f - _open, 3f), top = 0f;
        _card.Show(_cardTask.Length > 0);

        int groups = 0;
        for (int i = 0; i < _tasks.Count; i++)
        {
            if (StartsGroup(i)) { PlaceGroup(groups++, i, top); top += Header; }
            if (i >= _rows.Count) // not made yet
            {
                top += RowHeight + Gap + (_tasks[i].Id == _cardTask ? _card.Height * unfolded : 0f);
                moving = true;
                continue;
            }
            Row row = _rows[i];
            row.Root.anchoredPosition = new Vector2(0f, -top);
            top += RowHeight;

            float lit = row.Id == _cursor.Selected ? 1f : i == Pointed ? 0.3f : 0f;
            moving |= row.Lit != lit;
            row.Lit = Mathf.MoveTowards(row.Lit, lit, deltaTime / 0.045f);
            bool picked = row.Lit > 0.5f;
            row.Back.color = Color.Lerp(_skin.Ground, _skin.PickedGround, row.Lit);
            row.Mark.color = Color.Lerp(Palette.Line, Palette.Accent, row.Lit);
            row.Title.color = picked ? _skin.PickedText : Palette.Text;
            if (row.Trader != null) row.Trader.color = !picked ? Palette.Ash : _skin.Inverse ? Palette.Ink : Palette.Soft;
            row.Progress.color = picked && _skin.Inverse ? _skin.PickedText : row.IsDone ? Palette.Green : picked ? Palette.Text : Palette.Soft;
            if (_skin.Face <= 0f) (row.Initial.enabled, row.Initial.color) = (picked, _skin.PickedText);
            else if (row.Face.sprite == null && Traders.Picture(_tasks[i].TraderId) is { } picture)
            {
                row.Face.sprite = picture;
                row.Face.color = Color.white;
                row.Face.preserveAspect = true;
                PdaScreen.Set(row.Initial, "");
                moving = true;
            }

            if (row.Id == _cardTask)
            {
                float height = _card.Height * unfolded;
                _card.Place(top, height);
                top += height;
            }
            top += Gap;
        }
        for (int i = groups; i < _groups.Count; i++) _groups[i].Root.gameObject.SetActive(false);
        moving |= _card.Update(deltaTime) | _open != openBefore;
        IsMoving = moving;
        _rests = !moving && Mathf.Abs(_scroll - _cursor.Scroll) < 0.01f;

        _scroll = Mathf.Lerp(_scroll, _cursor.Scroll, 1f - Mathf.Exp(-24f * deltaTime));
        _content.anchoredPosition = new Vector2(Side, _scroll);
    }

    private void PlaceGroup(int n, int first, float top)
    {
        if (n == _groups.Count)
        {
            RectTransform root = PdaScreen.Place(_content, 0f, 0f, _width, Header);
            _groups.Add(new Group(root, _screen.Text(root, 2f, 2f, _width, Header - 2f, 12f, Palette.Ash, TextAlignmentOptions.Left),
                PdaScreen.Box(root, 0f, Header / 2f + 1f, 10f, 0.8f, Palette.Line)));
        }
        Group group = _groups[n];
        group.Root.gameObject.SetActive(true);
        group.Root.anchoredPosition = new Vector2(0f, -top);
        int kind = _where[first];
        string name = (kind == 0 ? Traders.Place(_location) : kind == 1 ? "Any map" : "Other maps") + $", {_where.Count(w => w == kind)}";
        if (group.Name.text == name) return;
        group.Name.text = name;
        group.Name.color = kind == 0 ? Palette.Accent : Palette.Ash;
        float x = 2f + group.Name.GetPreferredValues(name).x + 8f;
        group.Line.rectTransform.anchoredPosition = new Vector2(x, group.Line.rectTransform.anchoredPosition.y);
        group.Line.rectTransform.sizeDelta = new Vector2(_width - x, 0.8f);
    }

    private static string Where(PdaTask task)
    {
        string trader = Traders.Name(task.TraderId), map = Traders.MapName(task.LocationId);
        return trader.Length > 0 && map.Length > 0 ? $"{trader}, {map}" : trader + map;
    }

    private Row NewRow()
    {
        RectTransform root = PdaScreen.Place(_content, 0f, 0f, _width, RowHeight);
        float size = _skin.Face, inset = (RowHeight - size) / 2f, left = size > 0f ? size + 2f * inset + (_skin.IsHandheld ? 5f : 10f) : 16f, beside = _skin.Bare ? 72f : 0f, name = _width - left - 6f - beside;
        Image back = PdaScreen.Box(root, 0f, 0f, _width, RowHeight, _skin.Ground), face = PdaScreen.Box(root, inset, inset, size, size, Palette.Ink);
        // With the trader under it on the field interface, and at the end of the line where the list is plain.
        TextMeshProUGUI title = _screen.Text(root, left, _skin.TwoLines ? 3f : 0f, name, _skin.TwoLines ? 21f : RowHeight, _skin.TitleSize, Palette.Text, TextAlignmentOptions.Left);
        title.overflowMode = TextOverflowModes.Ellipsis;
        Image mark = PdaScreen.Box(root, _skin.IsField ? 0f : _width - 3f, 0f, 3f, RowHeight, Palette.Line);
        mark.enabled = !_skin.Bare && !_skin.IsSlate;
        _skin.Round(back);
        var row = new Row
        {
            Root = root, Back = back, Face = face, Title = title, Mark = mark, Room = name,
            Progress = _screen.Text(root, left + name - ProgressWide - (_skin.Bare ? 2f : 4f), 0f, ProgressWide, RowHeight, 12.5f, Palette.Soft, TextAlignmentOptions.Right),
            Initial = size > 0f ? _screen.Text(root, inset, inset, size, size, 16f * size / 34f, Palette.Ash, TextAlignmentOptions.Center) : _screen.Text(root, 4f, 0f, 12f, RowHeight, _skin.TitleSize, Palette.Ink, TextAlignmentOptions.Left),
            Trader = _skin.TwoLines ? _screen.Text(root, left, 21f, name, 15f, 12f, Palette.Ash, TextAlignmentOptions.Left) : _skin.Bare ? _screen.Text(root, _width - beside - 4f, 0f, beside, RowHeight, 12f, Palette.Ash, TextAlignmentOptions.Right) : null,
        };
        // Traders of other mods can have longer names.
        if (row.Trader != null) row.Trader.overflowMode = TextOverflowModes.Ellipsis;
        return row;
    }
}
