using System;
using System.Collections.Generic;
using System.Linq;

namespace FieldTerminal.Core;

/// <summary>What the mouse wheel moves.</summary>
public enum PdaWheel { Distance, Page }
/// <summary>Which mod the map comes from.</summary>
public enum PdaMapFrom { Automatic, DynamicMaps, Satellite }
/// <summary>The colour of the light on the back.</summary>
public enum PdaTorch { White, Warm, Red, Green, Blue }
public enum PdaPhotoSize { Small, Normal, Large }
public enum PdaVideoSize { Small, Normal, Large }
/// <summary>The stabilizer for videos.</summary>
public enum PdaSteady { Off, On, Strong }
/// <summary>What is warm in the thermal picture.</summary>
public enum PdaHeat { WhiteHot, BlackHot }
/// <summary>The flash of the camera on the back. Automatic: only where it is dark.</summary>
public enum PdaFlash { Off, On, Automatic }
public enum PdaStart { LastPage, Map, Tasks, Diary, Stats }

/// <summary>One line of the settings page. It reads and changes a setting, and knows how to show it.</summary>
public sealed class PdaOption
{
    private readonly Func<int, bool, bool> _step;
    private readonly Func<float, bool>? _to;

    public string Section { get; }
    public string Name { get; }
    /// <summary>The part of a long section it belongs to, which gets a tab of its own. Empty: the section is all one.</summary>
    public string Group { get; private set; } = "";
    /// <summary>Also in the short list on the map page.</summary>
    public bool IsQuick { get; private set; }
    /// <summary>It only does something, and has no value.</summary>
    public bool IsButton { get; private set; }
    /// <summary>It has a place of its own and can be an app, but is no line on the settings page.</summary>
    public bool IsApart { get; private set; }
    /// <summary>Why it does nothing at the moment, in a few words. Empty: it works.</summary>
    public Func<string> Note { get; private set; } = () => "";
    public Func<string> Value { get; }
    /// <summary>0 to 1 for a number, null for anything else.</summary>
    public Func<float?> Part { get; }
    /// <summary>On or off, null for anything else.</summary>
    public Func<bool?> IsOn { get; }

    private PdaOption(string section, string name, Func<string> value, Func<float?> part, Func<bool?> isOn, Func<int, bool, bool> step, Func<float, bool>? to)
    {
        (Section, Name, Value, Part, IsOn, _step, _to) = (section, name, value, part, isOn, step, to);
    }

    /// <summary>The same option as a part of another section. What was its section becomes its group there.</summary>
    public PdaOption In(string section, string? group = null) => new(section, Name, Value, Part, IsOn, _step, _to) { Group = group ?? Section, IsQuick = IsQuick, IsButton = IsButton, IsApart = IsApart, Note = Note };

    public PdaOption Quick(bool quick = true) { IsQuick = quick; return this; }

    public PdaOption Apart() { IsApart = true; return this; }

    public PdaOption Noted(Func<string> note) { Note = note; return this; }

    /// <summary>What the short list on the map shows: the options that are marked for it, or every switch when none is.</summary>
    public static IReadOnlyList<PdaOption> Short(IReadOnlyList<PdaOption> options) =>
        options.Any(o => o.IsQuick) ? options.Where(o => o.IsQuick).ToList() : options.Where(o => o.IsOn() != null).ToList();

    /// <summary>One step further (1) or back (-1). Returns false when nothing changed.</summary>
    /// <param name="around">After the last value comes the first, for a key that only goes one way.</param>
    public bool Step(int direction, bool around = false) => _step(direction, around);

    /// <summary>Sets a number by the place on its bar, 0 to 1.</summary>
    public bool To(float part) => _to != null && _to(Math.Clamp(part, 0f, 1f));

    public static PdaOption Switch(string section, string name, Func<bool> get, Action<bool> set) =>
        new(section, name, () => get() ? "On" : "Off", () => null, () => get(), (_, _) => { set(!get()); return true; }, null);

    public static PdaOption Choice<T>(string section, string name, Func<T> get, Action<T> set, Func<T, string>? text = null) where T : struct, Enum
    {
        T[] all = Enum.GetValues<T>();
        return new(section, name, () => text != null ? text(get()) : get().ToString(), () => null, () => null, (direction, _) =>
        {
            // Choices always go around: there is no end to run into.
            int at = Math.Max(0, Array.IndexOf(all, get()));
            set(all[(at + direction + all.Length) % all.Length]);
            return all.Length > 1;
        }, null);
    }

    public static PdaOption Number(string section, string name, float least, float most, float step, Func<float> get, Action<float> set, Func<float, string>? text = null)
    {
        int steps = (int)MathF.Round((most - least) / step);
        bool Set(int n)
        {
            float next = Math.Clamp(least + n * step, least, most);
            if (Math.Abs(next - get()) < step * 0.01f) return false;
            set(MathF.Round(next * 100f) / 100f);
            return true;
        }
        return new(section, name, () => text != null ? text(get()) : $"{MathF.Round(get() * 100f):0}%", () => Math.Clamp((get() - least) / (most - least), 0f, 1f), () => null, (direction, around) =>
        {
            // A value typed into the file, such as 1.23, first goes to the next whole step.
            float now = (get() - least) / step;
            int next = direction > 0 ? (int)MathF.Floor(now + 0.01f) + 1 : (int)MathF.Ceiling(now - 0.01f) - 1;
            if (around && next > steps) next = 0;
            return Set(Math.Clamp(next, 0, steps));
        }, part => Set((int)MathF.Round(part * steps)));
    }

    public static PdaOption Button(string section, string name, Func<string> value, Action press) =>
        new(section, name, value, () => null, () => null, (_, _) => { press(); return true; }, null) { IsButton = true };
}

/// <summary>
/// Which line of the settings is picked, and which lines can be seen. The keys go through all sections and their groups, one
/// after the other. A part with more lines than fit scrolls, and the picked line always stays in view.
/// </summary>
public sealed class OptionCursor
{
    private IReadOnlyList<PdaOption> _options = [];
    private readonly List<int> _part = []; // the lines of the shown group, as places in the whole list
    private int _first, _lines = 6;

    public OptionCursor(IReadOnlyList<PdaOption> options) => Use(options);

    /// <summary>Only through the section that is open, not on into the next one.</summary>
    public bool KeepsSection { get; init; }

    public int Index { get; private set; }
    public IReadOnlyList<PdaOption> Options => _options;
    public PdaOption Selected => _options[Index];
    public string Section => Selected.Section;
    public string Group => Selected.Group;
    public IReadOnlyList<string> Sections { get; private set; } = [];
    /// <summary>The groups of the shown section. Empty when it has none.</summary>
    public IReadOnlyList<string> Groups { get; private set; } = [];
    /// <summary>How many lines fit on the page.</summary>
    public int Lines { get => _lines; set { _lines = Math.Max(1, value); Reveal(); } }

    /// <summary>The lines that can be seen, as places in the whole list.</summary>
    public IReadOnlyList<int> Shown => _part.GetRange(_first, Math.Min(_lines, _part.Count - _first));

    /// <summary>The first line that can be seen, counted within the shown group, how many the group has, and their places in the whole list.</summary>
    public int First => _first;
    public int Count => _part.Count;
    public int At(int line) => _part[line];

    /// <summary>How far the shown group is scrolled, 0 to 1, and the part of it that can be seen.</summary>
    public float Place => _part.Count > _lines ? _first / (float)(_part.Count - _lines) : 0f;
    public float Size => _part.Count > _lines ? _lines / (float)_part.Count : 1f;

    /// <summary>Another list, such as when the map comes from another mod. The same line stays picked, or else the same section.</summary>
    public void Use(IReadOnlyList<PdaOption> options)
    {
        if (options.Count == 0) throw new ArgumentException("a page without lines");
        PdaOption? before = _options.Count > 0 ? Selected : null;
        _options = options;
        int Find(Func<PdaOption, bool> fits) => Enumerable.Range(0, options.Count).FirstOrDefault(i => fits(options[i]), -1);
        int at = before == null ? 0 : Find(o => o.Section == before.Section && o.Group == before.Group && o.Name == before.Name);
        if (at < 0) at = Find(o => o.Section == before!.Section && o.Group == before.Group);
        if (at < 0) at = Find(o => o.Section == before!.Section);
        Index = Math.Max(0, at);
        Sections = options.Select(o => o.Section).Distinct().ToList();
        Follow();
    }

    public bool Move(int direction) => Follows(Math.Clamp(Index + direction, 0, _options.Count - 1));

    private bool Follows(int index) => (!KeepsSection || _options[index].Section == Section) && Pick(index);

    /// <summary>To the first line of the next group or section, or of the one before.</summary>
    public bool Jump(int direction)
    {
        int at = Index;
        bool Same(int i) => _options[i].Section == _options[at].Section && _options[i].Group == _options[at].Group;
        if (direction > 0)
        {
            int next = at;
            while (next < _options.Count && Same(next)) next++;
            return next < _options.Count && Follows(next);
        }
        if (_part[0] == at && at > 0) at--; // from the first line to the part before
        int first = at;
        while (first > 0 && Same(first - 1)) first--;
        return Follows(first);
    }

    public bool Pick(int index)
    {
        if (index < 0 || index >= _options.Count || index == Index) return false;
        Index = index;
        Follow();
        return true;
    }

    public bool Open(string section) => section != Section && Pick(Find(o => o.Section == section));

    public bool OpenGroup(string group) => group != Group && Pick(Find(o => o.Section == Section && o.Group == group));

    /// <summary>To a place in the shown group, 0 to 1, as when the bar beside the page is pulled. The picked line goes along when it would be out of view.</summary>
    public bool ScrollTo(float part) => ScrollFrom((int)MathF.Round(Math.Clamp(part, 0f, 1f) * Math.Max(0, _part.Count - _lines)));

    /// <summary>So many lines further down, or up. False at the end of the group.</summary>
    public bool Scroll(int lines) => ScrollFrom(Math.Clamp(_first + lines, 0, Math.Max(0, _part.Count - _lines)));

    private bool ScrollFrom(int first)
    {
        if (first == _first) return false;
        _first = first;
        Index = _part[Math.Clamp(_part.IndexOf(Index), first, first + _lines - 1)];
        return true;
    }

    private int Find(Func<PdaOption, bool> fits) => Enumerable.Range(0, _options.Count).FirstOrDefault(i => fits(_options[i]), -1);

    private void Follow()
    {
        PdaOption now = Selected;
        if (_part.Count == 0 || !_part.Contains(Index) || !ReferenceEquals(_shownOf, _options))
        {
            _shownOf = _options;
            _part.Clear();
            for (int i = 0; i < _options.Count; i++) if (_options[i].Section == now.Section && _options[i].Group == now.Group) _part.Add(i);
            _first = 0;
            List<string> groups = _options.Where(o => o.Section == now.Section).Select(o => o.Group).Distinct().ToList();
            Groups = groups.Count > 1 ? groups : [];
        }
        Reveal();
    }

    private IReadOnlyList<PdaOption>? _shownOf;

    private void Reveal()
    {
        int at = _part.IndexOf(Index);
        _first = Math.Clamp(Math.Clamp(_first, at - _lines + 1, at), 0, Math.Max(0, _part.Count - _lines));
    }
}
