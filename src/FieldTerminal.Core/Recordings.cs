using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace FieldTerminal.Core;

/// <summary>A USB drive with one of the game's story recordings instead of an update. The PDA plays it and keeps a copy; the drive is not used up.</summary>
/// <param name="Clip">The game's name for the sound. It comes out of the player's own game: nothing of it is in this mod.</param>
/// <param name="Tape">The game's cassette with the same recording, which its text belongs to.</param>
public sealed record Recording(string Id, UsbDrive Drive, string Template, string Name, string Clip, string Tape) : DriveUpdate(Id, Drive, Template, Name, 0, "");

public static class Recordings
{
    public static readonly IReadOnlyList<Recording> All =
    [
        new("day35", UsbDrive.Key, "6b2fa3d45e81c07b92f4d041", "Day 35", "sound_info_recorder_tape_usec_dialogue", "68889aca77aeb067290816f1"),
    ];

    /// <summary>Those that this PDA has a copy of, in their order.</summary>
    public static IReadOnlyList<Recording> On(string pda, InstalledUpdates kept) => [.. All.Where(r => kept.Has(pda, r))];
}

/// <summary>What somebody says in a recording, and when.</summary>
public sealed record SpokenLine(float Start, float End, string Speaker, string Text)
{
    /// <summary>The game writes the speaker in bold in front of the words.</summary>
    public static SpokenLine Read(float start, float end, string? text)
    {
        text ??= "";
        Match said = Regex.Match(text, @"^\s*<b>(.*?)</b>(.*)$", RegexOptions.Singleline);
        string who = said.Success ? Plain(said.Groups[1].Value).TrimEnd(':', ' ') : "";
        return new(start, Math.Max(start, end), who, Plain(said.Success ? said.Groups[2].Value : text).TrimStart(':', ' '));
    }

    private static string Plain(string text) => Regex.Replace(Regex.Replace(text, "<[^<>]*>", ""), @"\s+", " ").Trim();
}

/// <summary>Where the PDA is in a recording. The sound itself is played elsewhere, and tells how far it is.</summary>
public sealed class RecordingPlayer
{
    /// <summary>So long after a line has begun, the step back goes to its beginning and not to the one before.</summary>
    private const float Again = 1.5f;

    public Recording? What { get; private set; }
    /// <summary>The PDA it is played on.</summary>
    public string Pda { get; private set; } = "";
    public float Length { get; private set; }
    public float Time { get; private set; }
    public bool IsPlaying { get; private set; }
    public IReadOnlyList<SpokenLine> Lines { get; private set; } = [];
    public float Part => Length > 0f ? Math.Clamp(Time / Length, 0f, 1f) : 0f;

    /// <summary>The line that is spoken or was the last one, or -1 before the first.</summary>
    public int At
    {
        get
        {
            int at = -1;
            while (at + 1 < Lines.Count && Lines[at + 1].Start <= Time) at++;
            return at;
        }
    }

    public void Put(Recording what, string pda, float length, IReadOnlyList<SpokenLine> lines) =>
        (What, Pda, Length, Lines, Time, IsPlaying) = (what, pda, Math.Max(0f, length), [.. lines.OrderBy(l => l.Start)], 0f, false);

    public void Clear() => (What, Pda, Length, Lines, Time, IsPlaying) = (null, "", 0f, [], 0f, false);

    /// <summary>At its end it begins anew.</summary>
    public bool Play()
    {
        if (What == null || Length <= 0f || IsPlaying) return false;
        if (Time >= Length - 0.05f) Time = 0f;
        return IsPlaying = true;
    }

    public bool Pause()
    {
        bool was = IsPlaying;
        IsPlaying = false;
        return was;
    }

    public void To(float time) => Time = Math.Clamp(time, 0f, Length);

    /// <summary>To the beginning of the next line, or of this one, or of the one before. False: there is none.</summary>
    public bool Step(int side)
    {
        int at = At, to = side > 0 ? at + 1 : at >= 0 && Time - Lines[at].Start > Again ? at : at - 1;
        if (to >= Lines.Count || Lines.Count == 0) return false;
        if (to < 0) { if (Time <= 0f) return false; To(0f); return true; }
        To(Lines[to].Start);
        return true;
    }

    /// <summary>How far the sound is.</summary>
    /// <returns>True: it is over.</returns>
    public bool Heard(float time)
    {
        if (!IsPlaying) return false;
        To(time);
        if (Time < Length - 0.02f) return false;
        (Time, IsPlaying) = (Length, false);
        return true;
    }

    public static string Clock(float seconds)
    {
        int all = Math.Max(0, (int)seconds);
        return $"{all / 60}:{all % 60:00}";
    }
}
