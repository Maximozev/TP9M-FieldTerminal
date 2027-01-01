using FieldTerminal.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FieldTerminal;

/// <summary>What the PDA says about an update or a recording from a USB drive. It covers the window, and only its own buttons can be used meanwhile.</summary>
internal sealed class UpdateView
{
    private const float Wide = 292f, High = 158f, Key = 88f, KeyHigh = 24f, Line = 236f;
    private const int Bits = 6;

    private readonly PdaScreen _screen;
    private readonly RectTransform _root;
    private readonly Action<bool> _answer, _pick;
    private readonly List<(ScreenButton Button, Image Back, TextMeshProUGUI Text, bool Yes)> _keys = [];
    private readonly Image[] _bits = new Image[Bits];
    private GameObject? _box;
    private Image? _fill;
    private TextMeshProUGUI? _much, _rest;
    private (UpdateStage Stage, DriveUpdate? What, bool Yes) _shown;

    public bool IsOpen { get; private set; }

    /// <param name="answer">A button was clicked: true for Install.</param>
    /// <param name="pick">The pointer came to it.</param>
    public UpdateView(PdaScreen screen, Transform canvas, Action<bool> answer, Action<bool> pick)
    {
        (_screen, _answer, _pick) = (screen, answer, pick);
        Skin s = screen.Skin;
        _root = PdaScreen.Box(canvas, s.Left, s.Top, s.Wide, s.High, Palette.Ink).rectTransform;
        _root.gameObject.SetActive(false);
    }

    /// <summary>What the keys do meanwhile, for the line at the bottom: those of the page behind it do nothing.</summary>
    public IEnumerable<(string, string)> Hints()
    {
        Settings keys = Plugin.Settings;
        string ok = FootBar.Name(keys.Select.Value);
        return _keys.Count switch { 0 => [], 1 => [(ok, "OK")], _ => [(ok, _shown.Yes ? "Install" : "Later"), (FootBar.Name(_shown.Yes ? keys.Right.Value : keys.Left.Value), _shown.Yes ? "Later" : "Install")] };
    }

    /// <summary>Changes with what Hints says.</summary>
    public int HintState => !IsOpen ? 0 : 1 + 2 * _keys.Count + (_shown.Yes ? 1 : 0);

    public ScreenButton? ButtonAt(float x, float y)
    {
        foreach (var key in _keys) if (key.Button.Contains(x, y)) return key.Button;
        return null;
    }

    /// <summary>Every frame. Returns true while something moves.</summary>
    /// <param name="flow">Null: it belongs to another PDA than the one that is out.</param>
    public bool Show(UpdateFlow? flow)
    {
        UpdateStage stage = flow is { Shows: true } ? flow.Stage : UpdateStage.None;
        var now = (stage, flow?.What, flow?.Yes ?? true);
        bool changed = now != _shown;
        if (stage != _shown.Stage || flow?.What != _shown.What) Make(stage, flow?.What);
        _shown = now;
        if (stage == UpdateStage.None) return changed;
        if (changed) Colour(flow!.Yes);
        if (stage == UpdateStage.Loads)
        {
            float part = flow!.Part;
            _fill!.rectTransform.sizeDelta = new Vector2(Line * part, 8f);
            PdaScreen.Set(_much!, flow.What is Recording ? flow.What.Name : $"{Mathf.FloorToInt(part * flow.What!.Megabytes)} of {flow.What.Megabytes} MB");
            PdaScreen.Set(_rest!, $"{Mathf.FloorToInt(part * 100f)}%");
            // What is loaded goes from the drive to the PDA.
            for (int i = 0; i < Bits; i++)
            {
                float at = (flow.Seconds * 0.55f + (float)i / Bits) % 1f;
                _bits[i].rectTransform.anchoredPosition = new Vector2(Mathf.Lerp(Wide / 2f - 34f, Wide / 2f + 22f, at), -29f);
                _bits[i].color = Palette.Accent with { a = Mathf.Clamp01(5f * at) * Mathf.Clamp01(5f * (1f - at)) };
            }
        }
        else if (stage == UpdateStage.Restarts) PdaScreen.Set(_rest!, $"Rebooting in {flow!.Left}");
        return changed || stage is UpdateStage.Loads or UpdateStage.Restarts;
    }

    private void Make(UpdateStage stage, DriveUpdate? what)
    {
        IsOpen = stage != UpdateStage.None;
        _keys.Clear();
        if (_box != null) { _box.SetActive(false); UnityEngine.Object.Destroy(_box); }
        (_box, _fill, _much, _rest) = (null, null, null, null);
        _root.gameObject.SetActive(IsOpen);
        if (!IsOpen || what == null) return;

        Skin s = _screen.Skin;
        float left = (s.Wide - Wide) / 2f, top = (s.High - High) / 2f;
        Image box = PdaScreen.Box(_root, left, top, Wide, High, Palette.Panel);
        _box = box.gameObject;
        if (s.IsHandheld) s.Edge(box); else if (!s.IsSlate) Skin.Lines(box.transform, Palette.Edge, Palette.Edge, 1f);
        s.Round(box, null, 8f);
        Transform on = box.transform;
        TextMeshProUGUI Say(float y, float high, float size, Color colour, string text)
        {
            TextMeshProUGUI said = _screen.Text(on, 10f, y, Wide - 20f, high, size, colour, TextAlignmentOptions.Center);
            _screen.Fit(said, text, size, Wide - 22f, false);
            return said;
        }

        Drive(on, stage == UpdateStage.Loads ? Wide / 2f - 74f : Wide / 2f - 17f, 21f);
        if (stage == UpdateStage.Loads)
        {
            Pda(on, Wide / 2f + 38f, 18f);
            for (int i = 0; i < Bits; i++) _bits[i] = PdaScreen.Box(on, 0f, 29f, 4f, 4f, Palette.Accent);
        }
        switch (stage)
        {
            case UpdateStage.Ask:
                Say(46f, 22f, 17f, Palette.Text, "USB drive found");
                Say(69f, 18f, 13f, Palette.Accent, $"{what.Name}, {what.Megabytes} MB");
                Say(88f, 16f, 11.5f, Palette.Ash, what.About);
                Button(on, left, top, "Install", Wide / 2f - Key - 5f, true);
                Button(on, left, top, "Later", Wide / 2f + 5f, false);
                break;
            case UpdateStage.Loads:
                Say(46f, 22f, 17f, Palette.Text, what is Recording ? "Downloading audio" : $"Downloading {what.Name}");
                Image back = PdaScreen.Box(on, (Wide - Line) / 2f, 80f, Line, 8f, Palette.Line);
                s.Edge(back, true);
                _fill = PdaScreen.Box(on, (Wide - Line) / 2f, 80f, 0f, 8f, Palette.Accent);
                _much = _screen.Text(on, (Wide - Line) / 2f, 92f, 176f, 16f, 12f, Palette.Ash, TextAlignmentOptions.Left);
                _rest = _screen.Text(on, (Wide + Line) / 2f - 60f, 92f, 60f, 16f, 12f, Palette.Text, TextAlignmentOptions.Right);
                Say(124f, 16f, 11.5f, Palette.Ash, "Leave the USB drive in");
                break;
            case UpdateStage.Restarts:
                Say(46f, 22f, 17f, Palette.Text, "Download complete");
                Say(69f, 18f, 13f, Palette.Accent, what.Name);
                _rest = Say(106f, 20f, 15f, Palette.Text, "Rebooting in 3");
                break;
            case UpdateStage.Known:
                Say(46f, 22f, 17f, Palette.Text, "Already installed");
                Say(69f, 18f, 13f, Palette.Accent, what.Name);
                Say(88f, 16f, 11.5f, Palette.Ash, "This PDA has it, and the USB drive is not used up.");
                Button(on, left, top, "OK", (Wide - Key) / 2f, true);
                break;
            case UpdateStage.Done:
                Say(46f, 22f, 17f, Palette.Text, "Installed");
                Say(69f, 18f, 13f, Palette.Accent, what.Name);
                Say(88f, 16f, 11.5f, Palette.Ash, what == DriveUpdates.Thermal ? "The camera has a button for it." : _screen.HasSnake && _screen.HasBlocks ? "It is in Games, among your apps." : "It is among your apps.");
                Button(on, left, top, "OK", (Wide - Key) / 2f, true);
                break;
            case UpdateStage.Stopped:
                Say(46f, 22f, 17f, Palette.Rust, what is Recording ? "Download stopped" : "Install stopped");
                Say(69f, 18f, 13f, Palette.Text, "The USB drive was taken out too early.");
                Say(88f, 16f, 11.5f, Palette.Ash, what is Recording ? "Nothing was saved. Plug it in again." : "Nothing was installed. Plug it in again.");
                Button(on, left, top, "OK", (Wide - Key) / 2f, true);
                break;
        }
    }

    /// <summary>A USB drive that lies on its side, its plug to the right.</summary>
    private static void Drive(Transform on, float x, float y)
    {
        PdaScreen.Box(on, x, y, 24f, 14f, Palette.Accent);
        PdaScreen.Box(on, x + 4f, y + 5.5f, 11f, 3f, Palette.Panel);
        PdaScreen.Box(on, x + 24f, y + 2f, 10f, 10f, Palette.Soft);
        PdaScreen.Box(on, x + 28f, y + 3.8f, 3f, 2.2f, Palette.Panel);
        PdaScreen.Box(on, x + 28f, y + 8f, 3f, 2.2f, Palette.Panel);
    }

    private static void Pda(Transform on, float x, float y)
    {
        PdaScreen.Box(on, x, y, 34f, 22f, Palette.Soft);
        PdaScreen.Box(on, x + 4f, y + 3f, 22f, 16f, Palette.Ink);
        PdaScreen.Box(on, x + 28.5f, y + 8f, 3f, 3f, Palette.Ink);
        PdaScreen.Box(on, x + 28.5f, y + 13f, 3f, 3f, Palette.Ink);
    }

    /// <param name="left">Of the box in the window, as top.</param>
    private void Button(Transform on, float left, float top, string text, float x, bool yes)
    {
        Skin s = _screen.Skin;
        const float y = High - KeyHigh - 14f;
        Image back = PdaScreen.Box(on, x, y, Key, KeyHigh, Palette.Raised);
        s.Edge(back);
        s.Round(back, Palette.Panel, 5f);
        TextMeshProUGUI words = _screen.Text(back.transform, 0f, 0f, Key, KeyHigh, 13f, Palette.Text, TextAlignmentOptions.Center, text);
        _keys.Add((new ScreenButton(() => $"update button {text}", s.Left + left + x, s.Top + top + y, Key, KeyHigh, () => IsOpen, () => _answer(yes)) { Does = Deed.Click, Points = () => _pick(yes) }, back, words, yes));
    }

    /// <summary>The one that the OK key means is lit.</summary>
    private void Colour(bool yes)
    {
        foreach (var key in _keys)
        {
            bool lit = _keys.Count == 1 || key.Yes == yes;
            key.Back.color = lit ? Palette.Accent : Palette.Raised;
            key.Text.color = lit ? Palette.Ink : Palette.Text;
        }
        PdaScreen.Touched = true;
    }
}
