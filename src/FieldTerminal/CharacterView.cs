using EFT;
using EFT.InventoryLogic;
using EFT.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FieldTerminal;

/// <summary>
/// The player's own character with everything worn, as in the character menu. It is a second copy of that menu's
/// display, with its camera and lights, standing far away from the map. The menu itself is left alone.
/// </summary>
internal sealed class CharacterView
{
    private const float Sharpness = 4.5f; // pixels of the picture per unit of the page
    private static readonly Vector3 Studio = new(0f, -5600f, 0f);

    private readonly RawImage _picture;
    private readonly TextMeshProUGUI _note;
    private readonly Vector2 _size;
    private GameObject? _root;
    private PlayerModelView? _view;
    private Camera? _camera;
    private RawImage? _source;
    private RenderTexture? _own;
    private string _worn = "";
    private float _since;
    private bool _failed, _shown, _reported, _draws, _still;
    private readonly List<Behaviour> _stopped = [];

    public CharacterView(PdaScreen screen, Transform panel, float x, float y, float width, float height)
    {
        _size = new Vector2(width, height);
        _picture = PdaScreen.Place(panel, x, y, width, height).gameObject.AddComponent<RawImage>();
        _picture.raycastTarget = false;
        _picture.enabled = false;
        _note = screen.Note(panel, x, y + height / 2f - 9f, width, 18f, 12.5f, Palette.Ash, TextAlignmentOptions.Center);
    }

    /// <summary>Every frame while the page is shown. Returns true when the picture has just appeared.</summary>
    public bool Update(Player player)
    {
        if (_failed) return false;
        try
        {
            if (!_shown)
            {
                _shown = true;
                string worn = Worn(player);
                if (_root != null && worn != _worn) Clear(); // dressed differently since the last look
                _worn = worn;
                if (_root == null) Build(player);
            }
            Stand(false);
            return Follow();
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"The character cannot be shown on the PDA: {e}");
            _failed = true;
            Clear();
            PdaScreen.Set(_note, "No picture");
            return false;
        }
    }

    /// <summary>Every frame. A whole character is a lot to draw, so only when the page is drawn as well.</summary>
    public void Draw(bool due)
    {
        due &= _shown;
        if (due == _draws || _camera == null) return;
        _camera.enabled = _draws = due;
    }

    /// <summary>Another page is shown: the character waits, and costs nothing.</summary>
    public void Pause()
    {
        if (!_shown) return;
        _shown = false;
        Draw(false);
        Stand(true);
    }

    /// <summary>The copy moves and sets its arms in every frame, seen or not. It stands still while nobody looks. Not while it still loads: then it goes on until the next time.</summary>
    private void Stand(bool still)
    {
        if (still == _still || still && (_root == null || _view == null || !_view.LoadingComplete)) return;
        _still = still;
        if (still)
        {
            foreach (Animator mover in _root!.GetComponentsInChildren<Animator>(true)) Stop(mover);
            if (_view!.ModelPlayerPoser is { } poser) Stop(poser);
            return;
        }
        foreach (Behaviour part in _stopped) if (part != null) part.enabled = true;
        _stopped.Clear();

        void Stop(Behaviour part)
        {
            if (part == null || !part.enabled) return;
            part.enabled = false;
            _stopped.Add(part);
        }
    }

    private void Build(Player player)
    {
        InventoryPlayerModelWithStatsWindow? window = CommonUI.Instance?.InventoryScreen?._overallScreen?.PlayerModelWithStatsWindow;
        PlayerModelView? original = window?._playerModelView;
        CameraImage? display = original?.GetComponentInParent<CameraImage>(true);
        if (display == null) throw new InvalidOperationException("the character menu was not found");

        PdaScreen.Set(_note, "Loading");
        _since = Time.time;
        _root = new GameObject("FieldTerminal character");
        _root.SetActive(false); // nothing in the copy may wake up before it is ready
        _root.transform.position = Studio;
        _root.AddComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        GameObject copy = UnityEngine.Object.Instantiate(display.gameObject, _root.transform, false);
        var rect = copy.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = _size * Sharpness;
        copy.SetActive(true);

        _draws = true; // as it comes from the menu
        _view = copy.GetComponentInChildren<PlayerModelView>(true);
        _camera = copy.GetComponentInChildren<Camera>(true);
        _source = copy.GetComponent<RawImage>();
        if (_view == null || _camera == null || _source == null) throw new InvalidOperationException("the character menu is built differently");
        // The copy must not draw into the picture of the menu, and must not bring a character along that stood there.
        _camera.targetTexture = null;
        _source.texture = null;
        copy.GetComponent<CameraImage>()._renderTexture = null;
        Transform stage = _view.transform;
        for (int i = stage.childCount - 1; i >= 0; i--)
        {
            Transform part = stage.GetChild(i);
            if (part.GetComponentInChildren<Camera>(true) == null && part.GetComponentInChildren<Light>(true) == null) UnityEngine.Object.DestroyImmediate(part.gameObject);
        }
        _view.gameObject.SetActive(true);
        _root.SetActive(true);
        _view.Show(player.Profile, player.InventoryController, (System.Action?)null!, 0f, new Il2CppSystem.Nullable<Vector3>(), false);
    }

    private bool Follow()
    {
        if (_view == null || _source == null || _camera == null) return false;
        if (_source.texture == null && Time.time > _since + 1f && _own == null)
        {
            Plugin.Logger.LogInfo("Character: the display made no picture of its own, giving it one");
            _own = new RenderTexture((int)(_size.x * Sharpness), (int)(_size.y * Sharpness), 24, RenderTextureFormat.ARGB32) { name = "FieldTerminal character" };
            _camera.targetTexture = _own;
        }
        Texture? texture = _own != null ? _own : _source.texture;
        bool ready = _view.LoadingComplete && texture != null;
        if (ready && _picture.texture != texture) _picture.texture = texture;
        if (!ready && !_reported && Time.time > _since + 15f)
        {
            _reported = true;
            Plugin.Logger.LogWarning($"The character is still not loaded after 15 s (picture: {texture != null})");
            PdaScreen.Set(_note, "No picture");
        }
        if (_picture.enabled == ready) return false;
        _picture.enabled = ready;
        if (ready)
        {
            PdaScreen.Set(_note, "");
            Plugin.Logger.LogInfo($"Character shown after {Time.time - _since:F1} s, picture {texture!.width} x {texture.height}, scale {_view.transform.lossyScale.x:F2}");
        }
        return true;
    }

    private static string Worn(Player player)
    {
        InventoryEquipment equipment = player.Inventory.Equipment;
        return string.Join(" ", Enum.GetValues<EquipmentSlot>().Select(s => equipment.GetSlot(s)?.ContainedItem?.Id ?? "-"));
    }

    private void Clear()
    {
        if (_picture != null) // at the end of a raid the game may have removed it already
        {
            _picture.enabled = false;
            _picture.texture = null;
        }
        try { Stand(false); if (_view != null) _view.Close(); } // gives the loaded clothes and weapons back to the game
        catch (Exception e) { Plugin.Logger.LogWarning($"The character could not be put away cleanly: {e.Message}"); }
        if (_root != null) UnityEngine.Object.Destroy(_root);
        if (_camera != null) _camera.targetTexture = null; // it is only gone at the end of the frame
        if (_own != null) { _own.Release(); UnityEngine.Object.Destroy(_own); }
        _root = null;
        _view = null;
        _camera = null;
        _source = null;
        _own = null;
    }

    public void Destroy() => Clear();
}
