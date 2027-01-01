using Comfort.Common;
using EFT;
using FieldTerminal.Core;
using UnityEngine;
using UnityEngine.UI;

namespace FieldTerminal.Compat;

/// <summary>
/// Stands in for the functions for other mods that Dynamic Maps has since 1.4.0, which is for SPT 5.0 only. The releases
/// for 4.1 (1.3.0 and 1.3.1) have the same map screen without them, so this does from outside what they do inside: shows the
/// map in one of its own two ways for the raid (small and following, or large and staying where it is), and moves it into
/// the PDA. It has the names that <see cref="DynamicMapsBridge"/> asks for. A version with the real functions never gets here.
///
/// The player's own small map, large map and their zoom are left alone: the PDA's views are other objects, put in their
/// place for as long as the PDA has the map. The player's own map screen comes first, as in 5.0.
/// </summary>
internal sealed class BorrowedMap : MonoBehaviour
{
    /// <summary>The PDA's own two views of the map.</summary>
    private sealed class Views(object mini, object main)
    {
        public readonly object MiniController = mini, MainController = main;
    }

    private Action _leaving = null!; // before the player's own map screen shows it
    private Component _dm = null!; // the map screen of Dynamic Maps
    private RectTransform? _host;
    private Behaviour? _keys;
    private Views? _displayedExternalMap;
    private object? _ownMini, _ownMain, _ownMap;
    private Vector2 _size;
    private string? _owner, _mode;
    private bool _placed;
    private float _nextTry;

    public Component Whole => _dm;
    public object? _mapView => LooseCall.Get(_dm, "_mapView");
    public object? _scrollMaskImage => (LooseCall.Get(_dm, "_scrollMask") as Mask)?.graphic; // 1.3.0 keeps only the mask, not its picture
    private object? _lastMode;
    private string _lastShown = "";
    /// <summary>Asked several times a frame, so the name is only made when it is another one.</summary>
    private string Shown
    {
        get
        {
            object mode = LooseCall.Get(_dm, "_mode")!;
            if (!mode.Equals(_lastMode)) (_lastMode, _lastShown) = (mode, mode.ToString());
            return _lastShown;
        }
    }

    public static BorrowedMap Of(Component screen, Action leaving)
    {
        // Without these it cannot work at all: say so now, with the name that is missing, and not in the middle of a raid.
        foreach (string field in new[] { "_mapView", "_scrollMask", "_mode", "_mapChanged", "_peekComponent", "_miniController", "_mainController", "IsShowingMapScreen" }) LooseCall.Get(screen, field);
        foreach (string function in new[] { "RequestMode", "EnsureInRaidMapAvailable", "ApplyLayout", "UpdateActiveMap", "DestinationViewportState", "ApplyDisplayedViewportState" })
            if (!LooseCall.Has(screen, function)) throw new MissingMethodException(screen.GetType().Name, function);
        var map = (PdaController.Instance ?? throw new InvalidOperationException("the PDA is not there")).gameObject.AddComponent<BorrowedMap>();
        (map._dm, map._leaving) = (screen, leaving);
        Plugin.Logger.LogInfo("This Dynamic Maps version has no map for other mods, so the PDA borrows the one of the raid.");
        return map;
    }

    public bool TryRegisterExternalMap(string ownerId, RectTransform host, string kind)
    {
        if (_dm == null || host == null || host.rect.width < 1f || host.rect.height < 1f) return false;
        (_owner, _host, _size, _mode) = (ownerId, host, host.rect.size, kind == "Main" ? "Peek" : "Mini");
        _placed = false;
        DontDestroyOnLoad(host.root.gameObject); // the screen of Dynamic Maps lies in there, and must not go with the raid's scene. We remove the PDA's own screen ourselves.
        if (OwnScreenIsOpen) return true; // it comes to the PDA when the player closes that
        if (Place()) return true;
        UnregisterExternalMap(ownerId);
        return false;
    }

    public void UnregisterExternalMap(string ownerId)
    {
        if (_owner != ownerId) return;
        _owner = null;
        _placed = false;
        if (_dm == null) return;
        Behaviour? keys = _keys;
        _keys = null;
        if (keys != null) keys.enabled = true;
        // With their own small map it goes straight back there: closed and opened again it would cost 50 ms and more.
        bool small = !OwnScreenIsOpen && keys != null && LooseCall.Get(keys, "ShouldShowMiniMap") is true;
        // Hidden takes it out of the PDA. In the next frame Dynamic Maps itself asks for what the player wants to see.
        try { if (!OwnScreenIsOpen && !small) LooseCall.Invoke(_dm, "RequestMode", "Hidden", false); }
        finally { GiveBack(); } // whatever it says, the player's own views have to come back
        if (small) LooseCall.Invoke(_dm, "RequestMode", "Mini", false, true);
    }

    public bool IsExternalMapVisible(string ownerId) => _owner == ownerId && _placed && IsInPlace && _dm.gameObject.activeInHierarchy;

    public void ApplyDisplayedViewportState(object state) => LooseCall.Invoke(_dm, "ApplyDisplayedViewportState", state);

    private bool OwnScreenIsOpen => LooseCall.Get(_dm, "IsShowingMapScreen") is true || Shown == "Main";
    private bool IsInPlace => _dm != null && _host != null && _dm.transform.parent == _host && Shown == _mode;

    // Dynamic Maps decides in Update what it shows.
    private void LateUpdate()
    {
        if (_dm == null) { Destroy(this); return; } // gone with the game's menus; the bridge looks for the new one
        if (_owner == null) return;
        try
        {
            if (_host == null) { UnregisterExternalMap(_owner); return; }
            if (OwnScreenIsOpen)
            {
                _placed = false;
                if (_displayedExternalMap == null) return;
                // It was opened with the PDA's view. Once more with the player's own, before anybody sees it.
                GiveBack();
                _leaving();
                LooseCall.Set(_dm, "_mapChanged", true);
                LooseCall.Invoke(_dm, "RequestMode", "Main", false, true);
                return;
            }
            // Not there: hidden because the player has no paper map (a setting of it), or laid out again for another resolution.
            if (!_placed || !IsInPlace)
            {
                if (Time.time < _nextTry) return;
                if (!Place()) { _nextTry = Time.time + 0.5f; return; }
            }
            Quiet();
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"Dynamic Maps cannot lend its map any more: {e}");
            string owner = _owner;
            _owner = null; // whatever happens below, not again in every frame
            try { _owner = owner; UnregisterExternalMap(owner); } catch (Exception) { _owner = null; }
        }
    }

    /// <summary>The keys of Dynamic Maps for zooming change the PDA's view too. That must not end up in the player's settings.</summary>
    private void Quiet()
    {
        LooseCall.Set(_displayedExternalMap!.MiniController, "_zoomInputActive", false);
        LooseCall.Set(_displayedExternalMap.MainController, "_zoomInputActive", false);
        LooseCall.Set(_displayedExternalMap.MainController, "_centering", false);
    }

    private bool Place()
    {
        _placed = false;
        // Made by Dynamic Maps when the raid's screen appears, and gone with the raid.
        if (LooseCall.Get(_dm, "_peekComponent") is not Behaviour keys || keys == null) return false;
        if (LooseCall.Invoke(_dm, "EnsureInRaidMapAvailable") is not true) return false;
        // It asks for the small map or none in every frame.
        if (LooseCall.Has(keys, "CancelMiniMapPositionEdit")) LooseCall.Invoke(keys, "CancelMiniMapPositionEdit");
        keys.enabled = false;
        _keys = keys;
        Borrow();
        Player? player = Singleton<GameWorld>.Instance?.MainPlayer;
        if (Shown != _mode) LooseCall.Invoke(_dm, "RequestMode", _mode, false);
        if (Shown != _mode) return false; // it refuses, or needs a paper map

        var there = (RectTransform)_dm.transform;
        there.SetParent(_host, false);
        there.anchorMin = there.anchorMax = there.pivot = new Vector2(0.5f, 0.5f);
        there.sizeDelta = _size;
        there.anchoredPosition3D = Vector3.zero;
        there.localRotation = Quaternion.identity;
        there.localScale = Vector3.one;
        // What it thinks its layout is stays that of the raid, so it does not lay itself out again.
        object layout = Activator.CreateInstance(_dm.GetType().GetNestedType("MapLayout", System.Reflection.BindingFlags.NonPublic) ?? throw new MissingMemberException(_dm.GetType().Name, "MapLayout"))!;
        LooseCall.Set(layout, "Size", _size);
        LooseCall.Set(layout, "Position", Vector2.zero);
        LooseCall.Invoke(_dm, "ApplyLayout", layout);
        // The player's small map can be round and have an edge, since 1.3.1.
        if (_scrollMaskImage is { } mask && LooseCall.Has(mask, "set_Circle")) mask.GetType().GetProperty("Circle", Any)!.SetValue(mask, false);
        foreach (string edge in new[] { "_miniMapOutline", "_circleMapOutline" })
            if (_dm.GetType().GetField(edge, Any)?.GetValue(_dm) is Behaviour outline && outline != null) outline.enabled = false;

        object map = LooseCall.Get(_mapView!, "CurrentMapDef")!;
        if (_mode == "Mini") LooseCall.Invoke(_displayedExternalMap!.MiniController, "Open", map, _size);
        else LooseCall.Invoke(_displayedExternalMap!.MainController, "Open", map, _size, null, true);
        LooseCall.Invoke(_dm, "UpdateActiveMap", player, false);
        LooseCall.Invoke(_dm, "ApplyDisplayedViewportState", LooseCall.Invoke(_dm, "DestinationViewportState"));
        return _placed = true;
    }

    private const System.Reflection.BindingFlags Any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;

    private void Borrow()
    {
        if (_displayedExternalMap == null)
        {
            object mini = LooseCall.Get(_dm, "_miniController")!, main = LooseCall.Get(_dm, "_mainController")!;
            var views = new Views(Activator.CreateInstance(mini.GetType(), true)!, Activator.CreateInstance(main.GetType(), true)!);
            (_ownMini, _ownMain, _ownMap) = (mini, main, LooseCall.Get(_mapView!, "CurrentMapDef"));
            LooseCall.Invoke(views.MiniController, "ReadConfig");
            LooseCall.Set(_dm, "_miniController", views.MiniController);
            LooseCall.Set(_dm, "_mainController", views.MainController);
            _displayedExternalMap = views;
        }
        // The PDA says where the large view is. Going to the player by itself would also write the zoom into the settings.
        LooseCall.Invoke(_displayedExternalMap.MainController, "ReadConfig");
        LooseCall.Set(_displayedExternalMap.MainController, "_autoCenter", false);
        LooseCall.Set(_displayedExternalMap.MainController, "_resetZoom", false);
        LooseCall.Set(_displayedExternalMap.MainController, "_retainPosition", true);
    }

    private void GiveBack()
    {
        if (_displayedExternalMap == null) return;
        LooseCall.Set(_dm, "_miniController", _ownMini!);
        LooseCall.Set(_dm, "_mainController", _ownMain!);
        // Another map since then: the player's views have not heard of it.
        object? map = LooseCall.Get(_mapView!, "CurrentMapDef");
        if (!ReferenceEquals(map, _ownMap))
        {
            LooseCall.Invoke(_ownMini!, "Invalidate", map);
            LooseCall.Invoke(_ownMain!, "Invalidate", map);
        }
        _displayedExternalMap = null;
        _ownMini = _ownMain = _ownMap = null;
    }

    private void OnDestroy()
    {
        try { if (_owner != null) UnregisterExternalMap(_owner); }
        catch (Exception e) { Plugin.Logger.LogWarning($"The map could not be given back to Dynamic Maps: {e.Message}"); }
    }
}
