using UnityEngine;

namespace FieldTerminal;

/// <summary>Smooth scrolling of a page that can be taller than the screen.</summary>
internal sealed class PageScroll
{
    private const float Notch = 34f;
    private readonly RectTransform _content;
    private float _view;
    private float _height, _now, _target, _return;

    public bool CanScroll => _height > _view + 0.5f;

    /// <param name="before">The same page before it was made anew: it goes back to its place.</param>
    public PageScroll(RectTransform content, float view, PageScroll? before = null)
    {
        _return = before?.Place ?? 0f;
        _content = content;
        _view = view;
    }

    /// <summary>0: at the top, 1: at the bottom.</summary>
    public float Place => CanScroll ? Mathf.Clamp01(_now / (_height - _view)) : 0f;

    /// <summary>The part of the page that can be seen.</summary>
    public float Size => CanScroll ? _view / _height : 1f;

    public void To(float part) => _target = Mathf.Clamp01(part) * Mathf.Max(0f, _height - _view);

    /// <param name="notches">Positive is down. False at the end.</param>
    public bool By(float notches)
    {
        float before = _target;
        _target = Mathf.Clamp(_target + notches * Notch, 0f, Mathf.Max(0f, _height - _view));
        return Mathf.Abs(before - _target) > 0.01f;
    }

    /// <summary>The window became higher or lower.</summary>
    public void SetView(float view) => _view = view;

    public void SetHeight(float height)
    {
        _height = height;
        if (_return > 0f)
        {
            To(_return);
            (_now, _return) = (_target, 0f);
        }
        By(0f);
    }

    /// <summary>Returns true while it moves.</summary>
    public bool Update(float deltaTime)
    {
        bool moving = Mathf.Abs(_now - _target) > 0.15f;
        _now = Mathf.Lerp(_now, _target, 1f - Mathf.Exp(-16f * deltaTime));
        _content.anchoredPosition = new Vector2(_content.anchoredPosition.x, _now);
        return moving;
    }
}
