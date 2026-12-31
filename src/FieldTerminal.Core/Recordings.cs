using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace FieldTerminal.Core;

/// <summary>A USB drive with one of the game's story recordings instead of an update. The PDA saves it and plays it, and the drive is used up.</summary>
/// <param name="Clip">The game's name for the sound. It comes out of the player's own game: nothing of it is in this mod.</param>
/// <param name="Tape">The game's cassette with the same recording, which its text and the quests belong to.</param>
/// <param name="ForQuest">A quest asks for it.</param>
/// <param name="Maps">Where a folder with the drive takes the place of its cassette, by the game's names of the maps, with spaces between them.</param>
public sealed record Recording(string Id, UsbDrive Drive, string Template, string Name, string Clip, string Tape, bool ForQuest = false, string Maps = "") : DriveUpdate(Id, Drive, Template, Name, 0, "");

public static class Recordings
{
    private const string Start = "Sandbox_start", Labs = "laboratory laboratory_dark";

    public static readonly IReadOnlyList<Recording> All =
    [
        new("day35", UsbDrive.Key, "6b2fa3d45e81c07b92f4d041", "Day 35", "sound_info_recorder_tape_usec_dialogue", "68889aca77aeb067290816f1", Maps: Start),
        new("ap1", UsbDrive.Key, "6b2fa3d45e81c07b92f4d042", "A.P. meeting, part 1", "sound_info_recorder_tape_tgmeeting_01", "68109c867807b4d2dd0b5df5", true, Labs),
        new("bears", UsbDrive.Key, "6b2fa3d45e81c07b92f4d043", "For the BEARs", "sound_info_recorder_tape_start_bear", "68889a2f94cca0a80b070af1", Maps: Start),
        new("usecs", UsbDrive.Key, "6b2fa3d45e81c07b92f4d044", "For the USECs", "sound_info_recorder_tape_start_usec", "68889aab3fcaf13e48003ba7", Maps: Start),
        new("ap2", UsbDrive.Key, "6b2fa3d45e81c07b92f4d045", "A.P. meeting, part 2", "sound_info_recorder_tape_tgmeeting_02", "68889263ea36baf84d085540", true, Labs),
        new("gnezdo", UsbDrive.Key, "6b2fa3d45e81c07b92f4d046", "Report from Gnezdo", "sound_info_recorder_tape_voevoda_01", "6888958794cca0a80b070ae9", true, "Interchange"),
        new("voevoda", UsbDrive.Key, "6b2fa3d45e81c07b92f4d047", "Voevoda's thoughts", "sound_info_recorder_tape_voevoda_02", "6888965ac122cae7a20765fa", true, "Interchange"),
        new("cultists", UsbDrive.Key, "6b2fa3d45e81c07b92f4d048", "Mysterious recording", "sound_info_recorder_tape_cultists", "688895322f6b5b76380e6af5", true, "Interchange"),
        new("victim1", UsbDrive.Key, "6b2fa3d45e81c07b92f4d049", "Cult victim, part 1", "sound_info_recorder_tape_igor_01", "6811e9119b009e592c07a59e", true, "TarkovStreets"),
        new("victim2", UsbDrive.Key, "6b2fa3d45e81c07b92f4d04a", "Cult victim, part 2", "sound_info_recorder_tape_igor_02", "688893c5a030f9346505e6d5", true, "Lighthouse"),
        new("post1", UsbDrive.Key, "6b2fa3d45e81c07b92f4d04b", "Rus Post, call 1", "sound_info_recorder_tape_courier_01", "68889451ad1e91bfa40db8fd", Maps: "TarkovStreets"),
        new("post2", UsbDrive.Key, "6b2fa3d45e81c07b92f4d04c", "Rus Post, call 2", "sound_info_recorder_tape_courier_02", "688894da0bc983c31509f32a", Maps: "TarkovStreets"),
        new("post3", UsbDrive.Key, "6b2fa3d45e81c07b92f4d04d", "Rus Post, call 3", "sound_info_recorder_tape_courier_03", "68889504f6192726ac07c66c", true, "TarkovStreets"),
        new("scientist", UsbDrive.Key, "6b2fa3d45e81c07b92f4d04e", "A scientist's last words", "sound_info_recorder_tape_labyrinth", "688897992f6b5b76380e6af9", true, "Labyrinth"),
        new("evidence", UsbDrive.Key, "6b2fa3d45e81c07b92f4d04f", "Kozlov's evidence", "sound_info_recorder_tape_witness", "688897e094cca0a80b070aed", true, "Shoreline"),
        new("boreas", UsbDrive.Key, "6b2fa3d45e81c07b92f4d081", "Boreas scientist", "sound_info_recorder_tape_icebreaker", "69bb4673d6c67f6265004aca", true, "Icebreaker"),
        // Made in the hideout out of a phone, see CraftedTapes in the server part. The game has the sounds of the two the other way around.
        new("moreman1", UsbDrive.Key, "6b2fa3d45e81c07b92f4d082", "Moreman's recording 1", "sound_info_recorder_tape_moreman_02", "688896b3ea36baf84d085544", true),
        new("moreman2", UsbDrive.Key, "6b2fa3d45e81c07b92f4d083", "Moreman's recording 2", "sound_info_recorder_tape_moreman_01", "68889737562720383f0f8548", true),
    ];

    /// <summary>In the order in which the key for tests gives them out: those for a quest first.</summary>
    public static readonly IReadOnlyList<Recording> ForTests = [.. All.OrderByDescending(r => r.ForQuest)];

    public static bool IsTutorial(string? location) => string.Equals(location, Start, StringComparison.OrdinalIgnoreCase);

    /// <summary>The recording that takes the place of a cassette which lies in this raid, or null: the cassette stays.</summary>
    public static Recording? InPlaceOf(string? tape, string? location) => 
        string.IsNullOrEmpty(location) ? null : All.FirstOrDefault(r => r.Tape == tape && r.Maps.Split(' ').Contains(location, StringComparer.OrdinalIgnoreCase));

    /// <summary>There is a cassette to look for in this raid.</summary>
    public static bool AreIn(string? location)
    {
        // Asked in every frame of a raid.
        if (_asked.Location != location) _asked = (location, All.Any(r => InPlaceOf(r.Tape, location) != null));
        return _asked.Is;
    }
    private static (string? Location, bool Is) _asked;

    /// <summary>
    /// The PDA of the tutorial is only lent, and the one that the player keeps has another ID. What was heard there is also noted down under this name, until the
    /// player has a PDA of their own.
    /// </summary>
    public static string Tutorial(string profile) => "tutorial-" + profile;

    /// <summary>Those that this PDA has a copy of, in their order.</summary>
    public static IReadOnlyList<Recording> On(string pda, InstalledUpdates kept) => [.. All.Where(r => kept.Has(pda, r))];

    /// <summary>The one after it, and after the last the first again. Null: there is no other.</summary>
    public static Recording? After(IReadOnlyList<Recording> on, Recording? what)
    {
        int at = what == null ? -1 : on.ToList().IndexOf(what);
        return on.Count == 0 || on.Count == 1 && at == 0 ? null : on[(at + 1) % on.Count];
    }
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
