using System;
using System.Collections.Generic;

namespace FieldTerminal.Core;

/// <summary>One line of the settings page, after JoelHauser's PdaOption. It reads and changes a setting, and knows how to show it.</summary>
public sealed class PdaOption
{
    private readonly Func<int, bool> _step;

    public string Section { get; }
    public string Name { get; }
    public Func<string> Value { get; }
    /// <summary>0 to 1 for a number, null for anything else.</summary>
    public Func<float?> Part { get; }
    /// <summary>On or off, null for anything else.</summary>
    public Func<bool?> IsOn { get; }
    /// <summary>The colours it stands for, as 0xRRGGBB.</summary>
    public Func<int[]> Colours { get; private set; } = () => [];

    private PdaOption(string section, string name, Func<string> value, Func<float?> part, Func<bool?> isOn, Func<int, bool> step) =>
        (Section, Name, Value, Part, IsOn, _step) = (section, name, value, part, isOn, step);

    private Func<float, bool>? _to;
    /// <summary>Sets a number by the place on its bar, 0 to 1. False when nothing changed.</summary>
    public bool To(float part) => _to != null && _to(Math.Clamp(part, 0f, 1f));

    public PdaOption Shown(Func<int[]> colours) { Colours = colours; return this; }

    /// <summary>One step further (1) or back (-1). False when nothing changed.</summary>
    public bool Step(int direction) => _step(direction);

    public static PdaOption Switch(string section, string name, Func<bool> get, Action<bool> set) =>
        new(section, name, () => get() ? "On" : "Off", () => null, () => get(), _ => { set(!get()); return true; });

    /// <summary>After the last choice comes the first.</summary>
    public static PdaOption Choice<T>(string section, string name, Func<T> get, Action<T> set, Func<T, string>? text = null) where T : struct, Enum
    {
        T[] all = Enum.GetValues<T>();
        return new(section, name, () => text != null ? text(get()) : get().ToString(), () => null, () => null, direction =>
        {
            set(all[(Math.Max(0, Array.IndexOf(all, get())) + direction + all.Length) % all.Length]);
            return true;
        });
    }

    public static PdaOption Number(string section, string name, float least, float most, float step, Func<float> get, Action<float> set)
    {
        return new(section, name, () => $"{MathF.Round(get() * 100f):0}%", () => Math.Clamp((get() - least) / (most - least), 0f, 1f), () => null, direction =>
        {
            // A value typed into the file, such as 1.23, first goes to the next whole step.
            float now = (get() - least) / step;
            float next = direction > 0 ? MathF.Floor(now + 0.01f) + 1f : MathF.Ceiling(now - 0.01f) - 1f;
            float value = MathF.Round(Math.Clamp(least + next * step, least, most) * 100f) / 100f;
            if (Math.Abs(value - get()) < step * 0.01f) return false;
            set(value);
            return true;
        })
        {
            _to = part =>
            {
                float value = MathF.Round(Math.Clamp(least + MathF.Round(part * (most - least) / step) * step, least, most) * 100f) / 100f;
                if (Math.Abs(value - get()) < step * 0.01f) return false;
                set(value);
                return true;
            },
        };
    }
}

/// <summary>Which line of the settings is picked, and whether left and right change it right now.</summary>
public sealed class OptionCursor(IReadOnlyList<PdaOption> options)
{
    public int Index { get; private set; }
    public bool IsChanging { get; private set; }
    public PdaOption Picked => options[Index];

    /// <summary>To another line, which also ends changing this one.</summary>
    public bool Move(int direction)
    {
        int next = Math.Clamp(Index + direction, 0, options.Count - 1);
        bool moved = next != Index || IsChanging;
        (Index, IsChanging) = (next, false);
        return moved;
    }

    public void Pick(int index)
    {
        if (index == Index || index < 0 || index >= options.Count) return;
        (Index, IsChanging) = (index, false);
    }

    /// <summary>The select key: a switch turns over at once, anything else begins or ends being changed.</summary>
    public void Press()
    {
        if (Picked.IsOn() != null) Picked.Step(1);
        else IsChanging = !IsChanging;
    }

    public bool Change(int direction) => IsChanging && Picked.Step(direction);

    public void Leave() => IsChanging = false;
}
