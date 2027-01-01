using FieldTerminal.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FieldTerminal;

/// <summary>
/// The places that the players have marked, over the map, whichever mod that comes from. The other pages lie over it, so it only has to be looked after on the map page.
/// </summary>
internal sealed class PingView
{
    private const float Size = 6.5f, Rim = 9.5f, High = 11f;
    private static readonly int[] Colours = [0xF2B134, 0x4FB8E8, 0xE86FB0, 0x8FD14F, 0xF07C52]; // of the others, one after the other

    private sealed class Mark
    {
        public required RectTransform Root, Back;
        public required CanvasGroup Group;
        public required Image Face;
        public required TextMeshProUGUI Name;
        public string Text = "";
        public float Wide;
        public bool IsOn = true;
        public Vector2 At = new(float.NaN, 0f);
        public float Alpha = 1f;
    }

    /// <param name="Colour">Below 0: the player's own.</param>
    public readonly record struct Spot(Vector3 Place, string Text, int Colour);

    private readonly PdaScreen _screen;
    private readonly RectTransform _root;
    private readonly List<Mark> _marks = [];
    private readonly float _wide, _high;

    public PingView(PdaScreen screen, RectTransform on)
    {
        (_screen, _wide, _high) = (screen, screen.Skin.Wide, screen.Skin.High);
        _root = PdaScreen.Place(on, screen.Skin.Left, screen.Skin.Top, _wide, _high);
        _root.gameObject.AddComponent<RectMask2D>();
    }

    /// <summary>Draws all of them. True when something looks different now.</summary>
    /// <param name="where">The place on the page, from its middle. Null: there is no map now.</param>
    public bool Update(List<Spot> spots, Func<Vector3, Vector2?> where)
    {
        bool changed = false;
        while (_marks.Count < spots.Count) { _marks.Add(New()); changed = true; }
        for (int i = 0; i < _marks.Count; i++)
        {
            Mark mark = _marks[i];
            Vector2? at = i < spots.Count ? where(spots[i].Place) : null;
            if (mark.IsOn != at.HasValue) { mark.Root.gameObject.SetActive(mark.IsOn = at.HasValue); changed = true; }
            if (at is not { } place) continue;
            Spot spot = spots[i];
            (float right, float up, bool outside) = PingBoard.OnPage(place.x, place.y, _wide / 2f - Rim, _high / 2f - Rim);
            Color colour = spot.Colour < 0 ? Palette.Accent : Palette.Seen(Colours[spot.Colour % Colours.Length]);
            if (mark.Face.color != colour) { mark.Face.color = colour; changed = true; }
            if (mark.Text != spot.Text)
            {
                mark.Name.text = mark.Text = spot.Text;
                mark.Wide = mark.Name.GetPreferredValues(spot.Text).x + 5f;
                mark.Back.sizeDelta = new Vector2(mark.Wide, High);
                mark.Name.rectTransform.sizeDelta = new Vector2(mark.Wide, High);
                mark.At = new Vector2(float.NaN, 0f);
                changed = true;
            }
            // Less than half a point of the picture cannot be seen.
            if (Mathf.Abs(mark.At.x - right) < 0.15f && Mathf.Abs(mark.At.y - up) < 0.15f) continue;
            mark.At = new Vector2(right, up);
            changed = true;
            mark.Root.anchoredPosition = new Vector2(_wide / 2f + right, up - _high / 2f);
            // The name stays on the page: above the mark, or below it right at the top.
            float side = Mathf.Clamp(-mark.Wide / 2f, -(_wide / 2f + right), _wide / 2f - right - mark.Wide), above = up + Rim * 0.75f + High > _high / 2f ? -Rim * 0.75f : Rim * 0.75f + High;
            mark.Back.anchoredPosition = mark.Name.rectTransform.anchoredPosition = new Vector2(side, above);
            float alpha = outside ? 0.7f : 1f;
            if (mark.Alpha != alpha) mark.Group.alpha = mark.Alpha = alpha;
        }
        return changed;
    }

    private Mark New()
    {
        RectTransform root = PdaScreen.Place(_root, 0f, 0f, 0f, 0f);
        Color ground = Palette.Ink;
        Image rim = Turned(root, Rim, ground), face = Turned(root, Size, Palette.Accent);
        ground.a = 0.75f;
        Image back = PdaScreen.Box(root, 0f, 0f, 10f, High, ground);
        TextMeshProUGUI name = _screen.Text(root, 0f, 0f, 10f, High, 8f, Palette.Bright, TextAlignmentOptions.Center);
        name.richText = false;
        rim.transform.SetAsFirstSibling();
        return new Mark { Root = root, Back = back.rectTransform, Group = root.gameObject.AddComponent<CanvasGroup>(), Face = face, Name = name };
    }

    /// <summary>A square that stands on its corner.</summary>
    private static Image Turned(RectTransform on, float size, Color colour)
    {
        Image box = PdaScreen.Box(on, 0f, 0f, size, size, colour);
        RectTransform place = box.rectTransform;
        place.pivot = new Vector2(0.5f, 0.5f);
        place.anchoredPosition = Vector2.zero;
        place.localEulerAngles = new Vector3(0f, 0f, 45f);
        return box;
    }
}
