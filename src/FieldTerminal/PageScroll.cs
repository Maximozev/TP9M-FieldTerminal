using UnityEngine;

namespace FieldTerminal;

/// <summary>Smooth scrolling of a page that can be taller than the screen, with a thin bar at its right.</summary>
internal sealed class PageScroll
{
    private const float Notch = 34f;
    private readonly RectTransform _content, _bar;
    private readonly float _view;
    private float _height, _now, _target;

    public bool CanScroll => _height > _view + 0.5f;

    public PageScroll(Transform panel, RectTransform content, float width, float view)
    {
        _content = content;
        _view = view;
        _bar = PdaScreen.Box(panel, width - 3.5f, 0f, 2.2f, 10f, Palette.Edge).rectTransform;
        _bar.gameObject.SetActive(false);
    }

    public float Now => _now;

    /// <param name="notches">Positive is down. False at the end.</param>
    public bool By(float notches)
    {
        float before = _target;
        _target = Mathf.Clamp(_target + notches * Notch, 0f, Mathf.Max(0f, _height - _view));
        return Mathf.Abs(before - _target) > 0.01f;
    }

    /// <summary>Scrolls just far enough to show this part.</summary>
    public void Reveal(float top, float height) => _target = Mathf.Clamp(Mathf.Clamp(_target, top + height - _view, top), 0f, Mathf.Max(0f, _height - _view));

    public void SetHeight(float height)
    {
        _height = height;
        By(0f);
    }

    /// <summary>Returns true while it moves.</summary>
    public bool Update(float deltaTime)
    {
        bool moving = Mathf.Abs(_now - _target) > 0.15f;
        _now = Mathf.Lerp(_now, _target, 1f - Mathf.Exp(-16f * deltaTime));
        _content.anchoredPosition = new Vector2(_content.anchoredPosition.x, _now);
        if (_bar.gameObject.activeSelf != CanScroll) _bar.gameObject.SetActive(CanScroll);
        if (!CanScroll) return moving;
        float part = _view / _height;
        _bar.sizeDelta = new Vector2(2.2f, _view * part);
        _bar.anchoredPosition = new Vector2(_bar.anchoredPosition.x, -Mathf.Clamp01(_now / (_height - _view)) * _view * (1f - part));
        return moving;
    }
}
