using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace FieldTerminal.Core;

/// <summary>
/// Settings files of Maximozev's 1.0.0 and 1.1.0 for SPT 5.0 have other names for some of the settings. What a player changed there goes on counting under
/// the new name. What was never changed gets the default of this version. A name that is in the file already is left alone, so this happens once.
/// </summary>
public static class OldSettings
{
    private sealed record Moved(string Section, string Name, string Usual, string NewSection, string NewName, Func<string, string?>? Becomes = null);

    private static readonly Moved[] Names =
    [
        new("Keys", "Look the PDA over", "L", "Keys", "Inspect"), new("Keys", "Map floor up", "PageUp", "Keys", "Map level up"), new("Keys", "Map floor down", "PageDown", "Keys", "Map level down"),
        new("Mouse pointer", "Use the mouse on the PDA", "false", "Mouse", "Use the mouse on the PDA"), new("Mouse pointer", "Look around", "Mouse1", "Mouse", "Look around"),
        new("Light", "Strength", "1", "Light", "Light strength"), new("Light", "Range", "16", "Light", "Light range"), new("Light", "Width", "70", "Light", "Light width"), new("Light", "Soft edge", "0.7", "Light", "Light edge"),
        new("Light", "Color", "White", "Light", "Light colour"), new("Light", "Shadows", "true", "Light", "Light shadows"),
        new("Screen", "Show Notifications tab", "true", "Screen", "Show Diary tab"),
        new("Tasks", "Show tasks for this map", "true", "Pages", "Tasks on this map"), new("Tasks", "Show tasks for any map", "true", "Pages", "Tasks on any map"), new("Tasks", "Show tasks for other maps", "true", "Pages", "Tasks on other maps"),
        new("Handling", "Take out and put away speed", "1", "Screen", "Take out and put away speed"), new("Handling", "Idle movement", "true", "Screen", "Idle movement"),
        // 1 was the usual there, and 0.7 is as much here.
        new("Handling", "Sway", "1", "Screen", "Motion", v => Number(v, n => Math.Clamp(n * 0.7f, 0f, 2f))),
        // It was a part of the usual distance, down to 0.85. Now 0 is the usual one and 1 right before the eyes.
        new("Handling", "Holding distance", "1", "Screen", "Closeness", v => Number(v, n => Math.Clamp((1f - n) * 2.6f, 0f, 1f))),
        new("Weather", "Wipe the screen", "true", "Weather", "Automatically wipe screen"),
        new("Look", "Map in theme colors", "false", "Look", "Map in theme colours"),
        new("Sound", "Button clicks", "true", "Sound", "Key sounds"),
        new("Satellite map", "Show", "Navigation", "Satellite view", "Show"),
        new("Satellite map", "Least value of loot", "From50k", "Satellite loot", "Least value"),
        new("Satellite map", "Which way is up", "NorthUp", "Satellite view", "Which way is up"),
        new("Satellite map", "Closer indoors", "true", "Satellite view", "Closer indoors"),
        new("Satellite map", "Floor", "MyFloor", "Satellite view", "Floor"),
        new("Satellite map", "Light around a floor", "0.6", "Satellite view", "Light around a floor"),
        new("Satellite map", "Brightness of the photographs", "1", "Satellite view", "Brightness"),
        new("Satellite map", "Size of signs", "1", "Satellite view", "Size of signs"),
        new("Satellite map", "Size of names", "1", "Satellite view", "Size of names"),
        new("Satellite map", "Movement", "Normal", "Satellite view", "Movement"),
    ];

    /// <summary>Choices that are called something else now, in settings that kept their name.</summary>
    private static readonly Dictionary<(string, string, string), string> Values = new()
    {
        [("Look", "Theme", "Standard")] = "Original", [("Look", "Theme", "Field")] = "Original", [("Look", "Theme", "Terminal")] = "Phosphor", [("Look", "Theme", "Handheld")] = "Paper",
        [("Look", "Case paint", "Standard")] = "Grey",
    };

    /// <summary>
    /// Settings with another default than before. BepInEx writes every value into the file, also those that nobody changed, and above it the default of
    /// the version that wrote it. A value that is still that old default gets the new one. After that the file names the new default, so whoever picks the old number then keeps it.
    /// </summary>
    private static readonly Dictionary<(string Section, string Name), (string Was, string Is)> Usuals = new()
    {
        [("Weather", "Wipe at")] = ("0.5", "0.2"),
    };
    private const string UsualMark = "# Default value:";

    /// <param name="file">What is in the settings file.</param>
    /// <param name="told">What was carried over, for the log.</param>
    /// <returns>What has to be in it now. Null: it is right as it is.</returns>
    public static string? Carry(string file, out IReadOnlyList<string> told)
    {
        var news = new List<string>();
        told = news;
        string[] lines = file.Replace("\r\n", "\n").Split('\n');
        var there = new Dictionary<(string, string), string>();
        string section = "", usual = "";
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (line.StartsWith(UsualMark, StringComparison.Ordinal)) usual = line.Substring(UsualMark.Length).Trim();
            if (line.StartsWith("#", StringComparison.Ordinal)) continue;
            if (line.StartsWith("[", StringComparison.Ordinal) && line.EndsWith("]", StringComparison.Ordinal)) { section = line.Substring(1, line.Length - 2); continue; }
            int at = line.IndexOf('=');
            if (at < 0) continue;
            string name = line.Substring(0, at).Trim(), value = line.Substring(at + 1).Trim();
            if (Values.TryGetValue((section, name, value), out string? now))
            {
                lines[i] = $"{name} = {now}";
                news.Add($"{section} / {name}: {value} is {now} now");
                value = now;
            }
            if (Usuals.TryGetValue((section, name), out (string Was, string Is) other) && usual == other.Was && value == other.Was)
            {
                lines[i] = $"{name} = {other.Is}";
                news.Add($"{section} / {name}: the default was {other.Was} and is {other.Is} now");
                value = other.Is;
            }
            usual = "";
            there[(section, name)] = value;
        }
        var added = new StringBuilder();
        foreach (Moved m in Names)
        {
            if (!there.TryGetValue((m.Section, m.Name), out string? old) || there.ContainsKey((m.NewSection, m.NewName)) || string.Equals(old, m.Usual, StringComparison.OrdinalIgnoreCase)) continue;
            if ((m.Becomes == null ? old : m.Becomes(old)) is not { } value) continue;
            added.Append($"\n[{m.NewSection}]\n\n{m.NewName} = {value}\n");
            news.Add($"{m.Section} / {m.Name} = {old} is {m.NewSection} / {m.NewName} = {value} now");
        }
        return news.Count == 0 ? null : string.Join("\n", lines) + added;
    }

    private static string? Number(string text, Func<float, float> becomes) =>
        float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float n) ? MathF.Round(becomes(n), 2).ToString(CultureInfo.InvariantCulture) : null;
}
