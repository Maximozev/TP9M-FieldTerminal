using System.Collections;
using System.Reflection;
using BepInEx.Unity.IL2CPP;
using FieldTerminal.Core;
using UnityEngine;

namespace FieldTerminal;

/// <summary>
/// The only class that uses Dynamic Maps. It does so by name and is not built against any version of it. The map
/// itself comes from its public functions for other mods. When an update takes something away, only that part of the
/// PDA stops, and the log says which.
/// </summary>
internal static class DynamicMapsBridge
{
    private static object? _screen;
    private static bool _cannotTell;

    /// <summary>This version of Dynamic Maps cannot give the PDA its map. Everything else keeps working.</summary>
    public static bool Failed { get; private set; }

    /// <summary>Shows the live map inside host, zoomed in and following the player. Returns false while Dynamic Maps is not ready or refuses.</summary>
    public static bool TryShow(RectTransform host)
    {
        if (Failed) return false;
        try
        {
            _screen ??= FindScreen();
            return _screen != null && LooseCall.Invoke(_screen, "TryRegisterExternalMap", Plugin.Id, host, "Mini") is true;
        }
        catch (Exception e)
        {
            Failed = true;
            Report("the map on the PDA", e);
            return false;
        }
    }

    /// <summary>Null as long as the game has not made the map screen yet.</summary>
    private static object? FindScreen()
    {
        Assembly mod = IL2CPPChainloader.Instance.Plugins[Plugin.DynamicMapsId].Instance.GetType().Assembly;
        Type type = mod.GetTypes().FirstOrDefault(t => t.Name == "ModdedMapScreen")
            ?? mod.GetTypes().FirstOrDefault(t => t.GetMethod("TryRegisterExternalMap") is { IsStatic: false }) ?? throw new TypeLoadException("no map screen for other mods");
        MethodInfo find = typeof(Resources).GetMethods().First(m => m.Name == "FindObjectsOfTypeAll" && m.IsGenericMethodDefinition && m.GetParameters().Length == 0);
        return find.MakeGenericMethod(type).Invoke(null, null) is IEnumerable found ? found.Cast<object?>().FirstOrDefault(s => s != null) : null;
    }

    public static bool IsVisible
    {
        get
        {
            if (_screen == null || Failed) return false;
            if (_cannotTell) return true; // it accepted the PDA, so take it as shown
            try { return LooseCall.Invoke(_screen, "IsExternalMapVisible", Plugin.Id) is true; }
            catch (Exception e)
            {
                _cannotTell = true;
                Report("checking whether the map is shown", e);
                return true;
            }
        }
    }

    public static void Hide()
    {
        if (_screen == null) return;
        try { LooseCall.Invoke(_screen, "UnregisterExternalMap", Plugin.Id); }
        catch (Exception e) { Report("giving the map back", e); }
    }

    private static readonly MapPaint Painter = new();
    private static bool _paintFailed;

    /// <summary>
    /// Every frame, also while the PDA is away: draws the map in the colors of the page, and in its own again when the player's own map screen
    /// may show it. Returns true when it looks different now.
    /// </summary>
    /// <param name="page">Null: its own colors.</param>
    public static bool Paint(PageColours? page)
    {
        if (_screen == null || _paintFailed || page == null && !Painter.IsOn) return false;
        try { return Painter.Update(_screen, page != null && IsVisible ? page : null); }
        catch (Exception e)
        {
            _paintFailed = true;
            Painter.Undo();
            Report("the map in the theme's colors", e);
            return true;
        }
    }

    private static void Report(string what, Exception e)
    {
        string version = "?";
        try { version = IL2CPPChainloader.Instance.Plugins[Plugin.DynamicMapsId].Instance.GetType().Assembly.GetName().Version?.ToString() ?? version; }
        catch (Exception) { /* Only for the text. */ }
        Exception cause = e is TargetInvocationException { InnerException: { } inner } ? inner : e;
        Plugin.Logger.LogWarning($"Dynamic Maps {version} does not work with this PDA version for: {what}. The rest of the PDA is not affected. ({cause.GetType().Name}: {cause.Message})");
    }

    // Dynamic Maps gives every screen of another mod its own view, but offers no function to zoom it. Changing
    // that view leaves the player's own map and its settings alone.
    private static float _wanted, _zoom;
    private static bool _zoomFailed;
    private static object? _shownMap, _viewport;

    /// <summary>Zooms in (positive) or out by notches of the mouse wheel. Returns false at the end of the range.</summary>
    public static bool Zoom(float notches)
    {
        if (View() is not { } view) return false;
        float before = _wanted > 0f ? _wanted : view.Now;
        if (_wanted <= 0f) _zoom = before;
        _wanted = Mathf.Clamp(before * Mathf.Pow(1.22f, notches), view.Least, view.Most);
        return !Mathf.Approximately(before, _wanted);
    }

    /// <summary>Glides to the wanted zoom, and keeps it when the PDA is taken out again.</summary>
    public static void UpdateZoom(float deltaTime)
    {
        if (_wanted <= 0f || View() is not { } view) return;
        _wanted = Mathf.Clamp(_wanted, view.Least, view.Most); // another map has another range
        _zoom = Mathf.Lerp(_zoom, _wanted, 1f - Mathf.Exp(-14f * deltaTime));
        if (Mathf.Approximately(view.Now, _zoom)) return;
        try { LooseCall.Invoke(view.Port, "SetZoom", _zoom); }
        catch (Exception e) { FailZoom(e); }
    }

    public static bool IsZooming => !_zoomFailed && _wanted > 0f && Mathf.Abs(_zoom / _wanted - 1f) > 0.002f;

    /// <summary>0 is all the way out, 1 all the way in. Null when it cannot be known.</summary>
    public static float? ZoomLevel => View() is { } view ? Mathf.Clamp01(Mathf.Log(view.Now / view.Least) / Mathf.Log(view.Most / view.Least)) : null;

    private readonly record struct ZoomView(float Now, float Least, float Most, object Port);

    private static ZoomView? View()
    {
        if (_zoomFailed || !IsVisible) return null;
        try
        {
            if (Viewport() is not { } port || LooseCall.Get(port, "Initialized") is not true) return null;
            float least = (float)LooseCall.Get(port, "ZoomMin")!, most = (float)LooseCall.Get(port, "ZoomMax")!;
            if (least <= 0f || most <= least) return null;
            return new ZoomView((float)LooseCall.Get(LooseCall.Get(port, "State")!, "Zoom")!, least, most, port);
        }
        catch (Exception e)
        {
            FailZoom(e);
            return null;
        }
    }

    private static void FailZoom(Exception e)
    {
        _zoomFailed = true;
        Report("zooming the map", e);
    }

    /// <summary>The view of the map on the PDA, never the one of the player's own map screen.</summary>
    private static object? Viewport()
    {
        try
        {
            object? map = LooseCall.Get(_screen!, "_displayedExternalMap"), controller = map == null ? null : LooseCall.Get(map, "MiniController");
            return controller == null ? null : LooseCall.Get(controller, "_viewport");
        }
        catch (MissingMemberException) { /* These are private names, and may change: look for what they stand for. */ }

        Assembly mod = _screen!.GetType().Assembly;
        bool Ours(Type t) => t.Assembly == mod;
        object? shown = LooseCall.FindPart(_screen, p => p.GetType().Name.EndsWith("Registration", StringComparison.Ordinal), Ours, 2);
        if (shown == null) throw new MissingMemberException("no map for other mods found");
        if (ReferenceEquals(shown, _shownMap)) return _viewport;
        _viewport = LooseCall.FindPart(shown, p => LooseCall.Has(p, "SetZoom"), Ours) ?? throw new MissingMemberException("no view to zoom found");
        _shownMap = shown;
        return _viewport;
    }
}
