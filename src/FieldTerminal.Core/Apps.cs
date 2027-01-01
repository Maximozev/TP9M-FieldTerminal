using System;
using System.Collections.Generic;
using System.Linq;

namespace FieldTerminal.Core;

/// <summary>What the fifth page shows: the apps, the list of the settings' sections, one section, the player for recordings, a game, or the games together.</summary>
public enum AppPlace { Home, List, Section, Player, Snake, Blocks, Games }

/// <summary>How large the apps are, and with that how many there are beside and below each other.</summary>
public enum PdaAppSize { Automatic, Large, Normal, Small }

/// <summary>The names of what can be an app: the settings themselves, one section of them, or a single line.</summary>
public static class AppNames
{
    public const string Settings = "Settings", Player = "Player", Snake = "Snake", Blocks = "Falling Blocks", Camera = "Camera//Photo or video", MapFrom = "Map/General/Map from", Games = "Games", Mouse = "Mouse//Mouse on the PDA";
    /// <summary>What a new player has.</summary>
    public const string Usual = Camera + "|" + Settings;

    /// <summary>Those that are always there. They can be moved, but not taken away. The player comes with the recordings, see DriveUpdates, and each game is seen on a PDA with its update. More than one of them are together in Games.</summary>
    /// <remarks>The switch between the mouse and the keys is one too, so that nobody has to look for it in the settings.</remarks>
    public static IReadOnlyList<string> Fixed => [Settings, .. (string[])(DriveUpdates.HasRecordings ? [Player] : []), .. (string[])(DriveUpdates.AreIn ? [Snake, Blocks, Games] : []), Mouse];
    public static bool Stays(string name) => Fixed.Contains(name);

    public static string Of(PdaOption line) => Clean($"{line.Section}/{line.Group}/{line.Name}");
    public static string Of(string section) => Clean(section + "/");
    private static string Clean(string name) => name.Replace('|', ' ').Trim();
}

/// <summary>Which apps there are and in which order. It is kept as one line of text in the settings file.</summary>
public sealed class AppBoard
{
    private readonly Func<string> _get;
    private readonly Action<string> _set;
    private string? _read;
    private List<string> _all = [];

    public AppBoard(Func<string> get, Action<string> set) => (_get, _set) = (get, set);

    /// <summary>Also those that are not there now, such as a line of another map: they keep their place. Those that stay are always among them, also in a layout from before there was a player.</summary>
    public IReadOnlyList<string> All
    {
        get
        {
            string text = _get() ?? "";
            if (text == _read) return _all;
            _read = text;
            _all = text.Split('|').Select(t => t.Trim()).Where(t => t.Length > 0).Distinct().ToList();
            _all.AddRange(AppNames.Fixed.Where(f => f != AppNames.Mouse && !_all.Contains(f)).ToList());
            if (!_all.Contains(AppNames.Mouse)) _all.Insert(_all.IndexOf(AppNames.Settings) + 1, AppNames.Mouse); // where it is seen at once
            return _all;
        }
    }

    public bool Has(string name) => All.Contains(name);

    /// <summary>Puts it at the end, or takes it away, unless it is one that stays. Returns whether it is there now.</summary>
    public bool Toggle(string name)
    {
        var next = All.ToList();
        if (!AppNames.Stays(name) && !next.Remove(name)) next.Add(name);
        Save(next);
        return Has(name);
    }

    /// <summary>To the place that another one has, and that one makes room.</summary>
    public bool Move(string name, string to)
    {
        var next = All.ToList();
        int from = next.IndexOf(name), at = next.IndexOf(to);
        if (from < 0 || at < 0 || from == at) return false;
        next.RemoveAt(from);
        next.Insert(at, name);
        Save(next);
        return true;
    }

    private void Save(List<string> next) => _set(string.Join("|", next));
}

/// <summary>Going through things that lie beside and below each other.</summary>
public static class AppGrid
{
    /// <summary>What "automatic" means for so many apps: small ones as soon as the others would not all fit on the page.</summary>
    public static PdaAppSize Fitting(PdaAppSize size, int count)
    {
        if (size != PdaAppSize.Automatic) return size;
        (int columns, int rows) = Of(PdaAppSize.Normal);
        return count > columns * rows ? PdaAppSize.Small : PdaAppSize.Normal;
    }

    public static (int Columns, int Rows) Of(PdaAppSize size) => size switch { PdaAppSize.Large => (4, 2), PdaAppSize.Small => (6, 3), _ => (5, 2) };

    /// <summary>The next one in that direction, or the same at an end. Null: to the left, out of the first column.</summary>
    public static int? Step(int at, int count, int columns, int right, int down)
    {
        if (count <= 0) return right < 0 ? null : 0;
        at = Math.Clamp(at, 0, count - 1);
        if (right < 0) return at % columns == 0 ? null : at - 1;
        if (right > 0) return Math.Min(at + 1, count - 1);
        if (down < 0) return at >= columns ? at - columns : at;
        if (down > 0) return at + columns < count ? at + columns : at / columns < (count - 1) / columns ? count - 1 : at;
        return at;
    }

    /// <summary>The first row that is seen, so that this one is in view.</summary>
    public static int Reveal(int first, int at, int count, int columns, int rows)
    {
        int row = at / columns, all = (count + columns - 1) / columns;
        return Math.Clamp(Math.Clamp(first, row - rows + 1, row), 0, Math.Max(0, all - rows));
    }
}

/// <summary>A key that does one thing when it is pressed, and another when it is held.</summary>
/// <param name="after">So long it has to be held, in seconds.</param>
public sealed class HoldKey(float after = HoldKey.Long)
{
    public const float Long = 0.45f;
    private float _since = -1f, _seen;

    public enum Does { Nothing, Short, Held }

    /// <summary>It is held, and nothing came of it yet.</summary>
    public bool Waits => _since >= 0f;
    public void Forget() => _since = -1f;

    /// <summary>Every frame in which the key counts. After a pause what was pressed before is forgotten.</summary>
    public Does Step(bool pressed, bool held, float now)
    {
        if (_since >= 0f && now - _seen > 0.25f) _since = -1f;
        _seen = now;
        if (pressed) { _since = now; return Does.Nothing; }
        if (_since < 0f) return Does.Nothing;
        bool longer = now - _since >= after;
        if (held && !longer) return Does.Nothing;
        _since = -1f;
        return held || longer ? Does.Held : Does.Short;
    }
}
