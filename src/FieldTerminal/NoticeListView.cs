using FieldTerminal.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FieldTerminal;

/// <summary>The notifications page: what was finished in this raid, newest first.</summary>
internal sealed class NoticeListView
{
    private const float Side = 6f, Gap = 4f, Face = 34f, Left = Face + 10f, AgoWidth = 76f;

    private sealed class Row
    {
        public required RectTransform Root;
        public required Image Back, Picture;
        public required TextMeshProUGUI Initial, Kind, Title, Text, Ago;
        public string Id = "";
    }

    private readonly PdaScreen _screen;
    private readonly RectTransform _content;
    private readonly PageScroll _scroll;
    private readonly TextMeshProUGUI _empty, _emptyHint;
    private readonly List<Row> _rows = [];
    private readonly float _width;
    private IReadOnlyList<Notice> _notices = [];
    private int _filled = -1;
    private float _nextLook;

    public PageScroll Scrolling => _scroll;
    public int Count { get; private set; }
    public bool IsMoving { get; private set; }
    public bool CanScroll => _scroll.CanScroll;

    /// <param name="before">The same page before it was made anew.</param>
    public NoticeListView(PdaScreen screen, Transform panel, float width, float height, NoticeListView? before)
    {
        _screen = screen;
        _width = width - 2f * Side;
        _content = PdaScreen.Place(panel, Side, 0f, _width, 10f);
        _empty = screen.Text(panel, 0f, height / 2f - 26f, width, 22f, 15.5f, Palette.Text, TextAlignmentOptions.Center);
        _emptyHint = screen.Note(panel, 0f, height / 2f - 2f, width, 40f, 12.5f, Palette.Ash, TextAlignmentOptions.Top);
        _scroll = new PageScroll(_content, height, before?._scroll);
    }

    /// <param name="notches">Positive is down.</param>
    public bool Scroll(float notches) => _scroll.By(notches);

    /// <summary>Every frame while the page is shown.</summary>
    public void Update(IReadOnlyList<Notice> notices, bool objectives, bool achievements, float seconds, float deltaTime)
    {
        // Notices are only ever added, so their number tells whether something changed.
        int state = notices.Count * 4 + (objectives ? 2 : 0) + (achievements ? 1 : 0);
        bool changed = _filled != state;
        if (changed)
        {
            _notices = notices.Where(n => n.Kind == NoticeKind.Achievement ? achievements : objectives).ToList();
            _filled = state;
            PdaScreen.Set(_empty, notices.Count > 0 ? "Nothing to show" : "Nothing finished yet");
            PdaScreen.Set(_emptyHint, notices.Count > 0 ? "The buttons above hide it." : "What you finish in this raid shows up here.");
        }
        Count = _notices.Count;
        if (changed) Fill();
        // The minutes and the pictures that arrive do not have to be looked at in every frame.
        bool look = changed || Time.time >= _nextLook;
        if (look) _nextLook = Time.time + 0.5f;
        for (int i = 0; look && i < Count; i++)
        {
            Row row = _rows[i];
            Notice notice = _notices[i];
            string ago = RaidNotices.Ago(seconds - notice.At);
            if (row.Ago.text != ago) { row.Ago.text = ago; changed = true; }
            if (row.Picture.sprite != null) continue;
            Sprite? picture = notice.Kind == NoticeKind.Achievement ? AchievementPictures.Picture(notice.PictureId) : Traders.Picture(notice.PictureId);
            if (picture == null) continue;
            row.Picture.sprite = picture;
            row.Picture.color = Color.white;
            row.Picture.preserveAspect = true;
            row.Initial.text = "";
            changed = true;
        }
        IsMoving = _scroll.Update(deltaTime) || changed;
    }

    private void Fill()
    {
        _empty.enabled = _emptyHint.enabled = Count == 0;
        while (_rows.Count < Count) _rows.Add(NewRow());
        float top = Side;
        for (int i = 0; i < _rows.Count; i++)
        {
            Row row = _rows[i];
            row.Root.gameObject.SetActive(i < Count);
            if (i >= Count) continue;
            Notice notice = _notices[i];
            if (row.Id != notice.Id)
            {
                row.Id = notice.Id;
                row.Picture.sprite = null;
                row.Picture.color = Palette.Ink;
                row.Initial.text = notice.Title.Length > 0 ? notice.Title[..1] : "?";
            }
            bool achievement = notice.Kind == NoticeKind.Achievement;
            PdaScreen.Set(row.Kind, achievement ? "Achievement" : "Objective done");
            row.Kind.color = achievement ? Palette.Accent : Palette.Green;
            PdaScreen.Set(row.Title, notice.Title);
            PdaScreen.Set(row.Text, notice.Text);
            float wide = _width - Left - 8f, text = notice.Text.Length == 0 ? 0f : row.Text.GetPreferredValues(notice.Text, wide, 0f).y;
            row.Text.rectTransform.sizeDelta = new Vector2(wide, text);
            float height = Mathf.Max(Face + 8f, 42f + text + 6f);
            row.Root.anchoredPosition = new Vector2(0f, -top);
            row.Back.rectTransform.sizeDelta = new Vector2(_width, height);
            top += height + Gap;
        }
        _scroll.SetHeight(Count == 0 ? 0f : top + Side - Gap);
    }

    private Row NewRow()
    {
        RectTransform root = PdaScreen.Place(_content, 0f, 0f, _width, 10f);
        Image back = PdaScreen.Box(root, 0f, 0f, _width, 10f, Palette.Raised), picture = PdaScreen.Box(root, 4f, 4f, Face, Face, Palette.Ink);
        _screen.Skin.Edge(back);
        _screen.Skin.Round(back);
        TextMeshProUGUI title = _screen.Text(root, Left, 20f, _width - Left - 8f, 20f, 15.5f, Palette.Text, TextAlignmentOptions.Left);
        title.overflowMode = TextOverflowModes.Ellipsis;
        TextMeshProUGUI text = _screen.Text(root, Left, 41f, 10f, 10f, 13f, Palette.Soft, TextAlignmentOptions.TopLeft);
        text.textWrappingMode = TextWrappingModes.Normal;
        return new Row
        {
            Root = root, Back = back, Picture = picture, Title = title, Text = text,
            Initial = _screen.Text(root, 4f, 4f, Face, Face, 16f, Palette.Ash, TextAlignmentOptions.Center),
            Kind = _screen.Text(root, Left, 4f, 160f, 16f, 12f, Palette.Accent, TextAlignmentOptions.Left),
            Ago = _screen.Text(root, _width - AgoWidth - 8f, 4f, AgoWidth, 16f, 12f, Palette.Ash, TextAlignmentOptions.Right),
        };
    }
}
