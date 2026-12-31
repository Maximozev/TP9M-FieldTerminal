using System;
using System.Collections.Generic;
using System.Linq;

namespace FieldTerminal.Core;

/// <summary>What is on a USB drive: an update, or a <see cref="Recording"/>.</summary>
/// <param name="Id">How it is noted down for a PDA. Never change it.</param>
/// <param name="Template">The item made by the server part. Never change it either: it is in the profiles.</param>
/// <param name="Megabytes">What the screen counts up to.</param>
/// <param name="About">One line for the player.</param>
/// <param name="IsFirmware">It changes the PDA itself, so the PDA restarts with it. A game is just there.</param>
public record DriveUpdate(string Id, UsbDrive Drive, string Template, string Name, int Megabytes, string About, bool IsFirmware = false);

/// <summary>
/// What can be installed, one for each kind of drive: games, and firmware for the camera. Two earlier ones, "one" and "two", did nothing and are gone. They may still be noted down for a PDA.
/// The later ones have their own names here, because the client looks for them.
/// </summary>
public static class DriveUpdates
{
    // One drive, one PDA, however many the player carries.
    private const string NewApp = "A new app, only for this PDA. It uses up the USB drive.";

    public static readonly IReadOnlyList<DriveUpdate> All =
    [
        new("snake", UsbDrive.Snake, "6b2fa3d45e81c07b92f4d051", "Snake", 36, NewApp),
        new("blocks", UsbDrive.Blocks, "6b2fa3d45e81c07b92f4d061", "Falling Blocks", 52, NewApp),
        new("thermal", UsbDrive.Thermal, "6b2fa3d45e81c07b92f4d071", "Thermal camera", 890, "Firmware for the camera of this PDA. The PDA reboots.", true),
    ];

    /// <summary>The ones that the client looks for, in every frame.</summary>
    public static readonly DriveUpdate Snake = For(UsbDrive.Snake), Blocks = For(UsbDrive.Blocks), Thermal = For(UsbDrive.Thermal);
    private static DriveUpdate For(UsbDrive drive) => All.First(u => u.Drive == drive);

    /// <summary>
    /// Whether this build has the USB drives with games and firmware: only dev builds do, see Directory.Build.props. A release knows no drive and no update, and whoever
    /// installed one in a dev build keeps it noted down. The server part still knows the items then, or a profile with one in it would be broken.
    /// </summary>
    public static bool AreIn { get; set; } =
#if USB_DRIVES
        true;
#else
        false;
#endif

    /// <summary>The recordings, their drives and folders, and the player: in every build for SPT 5.0, also a release. SPT 4.1 has none.</summary>
    public static bool HasRecordings { get; set; } = true;
    /// <summary>There is something that goes into the USB port.</summary>
    public static bool Any => AreIn || HasRecordings;
    private static bool Knows(DriveUpdate what) => what is Recording ? HasRecordings : AreIn;

    /// <summary>What is on the drive with this item: an update or a recording.</summary>
    public static DriveUpdate? Of(string? template) => All.Concat(Recordings.All).FirstOrDefault(u => u.Template == template && Knows(u));

    internal static bool IsKnown(DriveUpdate what) => Knows(what);

    /// <summary>Which of the drives the player has with them goes in: the first one with something new, or else any.</summary>
    /// <returns>Its number, or -1.</returns>
    public static int Choose(IReadOnlyList<DriveUpdate> carried, Func<DriveUpdate, bool> installed)
    {
        for (int i = 0; i < carried.Count; i++) if (!installed(carried[i])) return i;
        return carried.Count > 0 ? 0 : -1;
    }
}

/// <summary>
/// The drives that were used up, each by the ID of its item. A raid that is never saved, as when the game is closed in it, brings the drive back while the
/// PDA keeps the update: then it is the same item again, and it goes.
/// </summary>
public sealed class SpentDrives(string? saved)
{
    public const int Most = 60;

    private readonly List<string> _all = [.. (saved ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Distinct()];

    public string Text => string.Join(" ", _all);
    public bool Has(string id) => _all.Contains(id);

    /// <summary>The oldest are forgotten.</summary>
    public void Add(string id)
    {
        if (id.Length == 0 || Has(id)) return;
        _all.Add(id);
        while (_all.Count > Most) _all.RemoveAt(0);
    }
}

/// <summary>Which PDA has which updates. They belong to that one PDA: another one of the same kind does not have them.</summary>
/// <param name="saved">From <see cref="Text"/>. What cannot be read is left out.</param>
public sealed class InstalledUpdates(string? saved)
{
    /// <summary>The oldest are forgotten: PDAs that were lost or sold would be kept for ever.</summary>
    public const int Most = 60;

    private readonly List<(string Pda, List<string> Updates)> _all = Read(saved);

    private static List<(string, List<string>)> Read(string? saved)
    {
        var all = new List<(string Pda, List<string> Updates)>();
        foreach (string one in (saved ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string[] parts = one.Split('=');
            if (parts.Length != 2 || parts[0].Trim() is not { Length: > 0 } pda || all.Any(a => a.Pda == pda)) continue;
            List<string> updates = [.. parts[1].Split('+').Select(u => u.Trim()).Where(u => u.Length > 0).Distinct()];
            if (updates.Count > 0) all.Add((pda, updates));
        }
        return all;
    }

    public bool Has(string pda, DriveUpdate update) => DriveUpdates.IsKnown(update) && _all.Any(a => a.Pda == pda && a.Updates.Contains(update.Id));

    /// <summary>For the window of the item in the inventory: what is on it, and what is not.</summary>
    public string About(string pda)
    {
        string Names(bool has) => string.Join(", ", DriveUpdates.All.Where(u => Has(pda, u) == has).Select(u => u.Name));
        string has = Names(true), missing = Names(false);
        return $"{(has.Length > 0 ? has : "Nothing yet")}{(missing.Length > 0 ? $". Missing: {missing}" : "")}";
    }

    public void Add(string pda, DriveUpdate update)
    {
        if (Has(pda, update)) return;
        int at = _all.FindIndex(a => a.Pda == pda);
        List<string> updates = at < 0 ? [] : _all[at].Updates;
        if (at >= 0) _all.RemoveAt(at);
        updates.Add(update.Id);
        _all.Add((pda, updates));
        while (_all.Count > Most) _all.RemoveAt(0);
    }

    /// <summary>All that is noted down for the one is now on the other.</summary>
    /// <returns>False: there was nothing.</returns>
    public bool Move(string from, string to)
    {
        int at = _all.FindIndex(a => a.Pda == from);
        if (at < 0 || from == to) return false;
        List<string> had = _all[at].Updates;
        _all.RemoveAt(at);
        int there = _all.FindIndex(a => a.Pda == to);
        if (there >= 0)
        {
            had = [.. _all[there].Updates.Union(had)];
            _all.RemoveAt(there);
        }
        _all.Add((to, had));
        return true;
    }

    public string Text => string.Join(";", _all.Select(a => $"{a.Pda}={string.Join("+", a.Updates)}"));
}

/// <summary>The light on a drive while it is in a PDA that has power.</summary>
public static class DriveLight
{
    /// <summary>A calm blink, and a quick, uneven one while it is read.</summary>
    public static float Level(UsbDrive drive, bool loads, float time)
    {
        // The two games were drawn with a light that breathes. While they are read it flickers like the others.
        if (!loads && (drive is UsbDrive.Snake or UsbDrive.Blocks)) return 0.5f - 0.5f * MathF.Cos(time * (drive == UsbDrive.Snake ? 4.5f : 2f));
        return IsLit(loads, time) ? 1f : 0f;
    }

    private static bool IsLit(bool loads, float time)
    {
        if (!loads) return time % 1.2f < 0.6f;
        float at = time % 0.9f;
        return at is < 0.10f or > 0.18f and < 0.26f or > 0.38f and < 0.56f or > 0.64f and < 0.72f;
    }
}

/// <summary>None: the page is free. Ask: install it? Known: it is installed already. Loads, then for firmware Restarts counts down to the restart. Done, and Stopped before it was.</summary>
public enum UpdateStage { None, Ask, Known, Loads, Restarts, Done, Stopped }

/// <summary>
/// What is installed from a USB drive: the PDA asks, loads it, and restarts when it is firmware. The drive has to stay in until it is loaded. It also loads while the PDA is
/// lowered. All else only goes on while the player has the lit screen in front of them, so nothing of it is missed.
/// A <see cref="Recording"/> is loaded at once and in a shorter time, and there is no restart.
/// </summary>
public sealed class UpdateFlow
{
    public const float Loading = 12f, LoadingAudio = 4f, Countdown = 3.4f, Reading = 9f;

    private float _time;
    private bool _in, _restarted;

    public UpdateStage Stage { get; private set; }
    public DriveUpdate? What { get; private set; }
    /// <summary>While it asks: Install is picked, and not Later.</summary>
    public bool Yes { get; set; } = true;
    /// <summary>Something of it is on the screen, and the page behind it cannot be used. While the PDA restarts there is nothing.</summary>
    public bool Shows => Stage != UpdateStage.None && !_restarted;
    /// <summary>For how long this has been shown.</summary>
    public float Seconds => _time;

    /// <summary>How much is loaded, 0 to 1. Now quicker and now slower, as such a thing is, but it never stops and never goes back.</summary>
    public float Part => Stage switch { UpdateStage.Loads => Loaded(_time / Needs), UpdateStage.Restarts or UpdateStage.Done => 1f, _ => 0f };
    /// <summary>Whole seconds until it restarts.</summary>
    public int Left => Stage == UpdateStage.Restarts ? Math.Max(1, (int)Math.Ceiling(Countdown - 0.4f - _time)) : 0;

    private float Needs => What is Recording ? LoadingAudio : Loading;

    public static float Loaded(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        const float turn = 2f * MathF.PI;
        return Math.Clamp(t + 0.022f * MathF.Sin(3f * turn * t) + 0.009f * MathF.Sin(8f * turn * t), 0f, 1f);
    }

    /// <summary>The drive is in.</summary>
    public void Plugged(DriveUpdate what, bool known)
    {
        (What, _in) = (what, true);
        Enter(what is Recording ? UpdateStage.Loads : known ? UpdateStage.Known : UpdateStage.Ask);
    }

    /// <summary>It is out. Loaded once, the PDA does not need it any more.</summary>
    public void Unplugged()
    {
        _in = false;
        if (Stage == UpdateStage.Loads) Enter(UpdateStage.Stopped);
        else if (Stage is UpdateStage.Ask or UpdateStage.Known) Enter(UpdateStage.None);
    }

    /// <summary>It is being installed. Not any more once that is done and the PDA restarts: the drive is used up then.</summary>
    public bool NeedsDrive => Stage is UpdateStage.Loads or UpdateStage.Restarts && !_restarted;

    /// <summary>The drive has nothing more to do: its light goes out.</summary>
    public bool IsThrough => !NeedsDrive && Stage != UpdateStage.Ask;
    /// <summary>And the player has read all that needs an answer, so it can be pulled out.</summary>
    public bool LetsGo => Stage is UpdateStage.None or UpdateStage.Done;

    /// <summary>The drive is not carried any more. Until it is loaded, and with firmware until the PDA restarts, nothing is installed.</summary>
    public void Lost()
    {
        _in = false;
        if (NeedsDrive) Enter(UpdateStage.Stopped);
        else if (Stage is UpdateStage.Ask or UpdateStage.Known) Enter(UpdateStage.None);
    }

    /// <summary>The PDA has no power any more: what was not installed by then begins anew.</summary>
    public void LostPower()
    {
        if (NeedsDrive) Enter(!_in ? UpdateStage.Stopped : What is Recording ? UpdateStage.None : UpdateStage.Ask);
    }

    /// <summary>The player has pressed the button that is picked, or the only one there is. Returns true when that did something.</summary>
    public bool Press()
    {
        if (!Shows || Stage is UpdateStage.Loads or UpdateStage.Restarts) return false;
        Enter(Stage == UpdateStage.Ask && Yes ? UpdateStage.Loads : UpdateStage.None);
        return true;
    }

    /// <param name="seen">The screen is on and in front of the player, and the PDA is not restarting.</param>
    /// <param name="runs">It is in the hands and has power, wherever they hold it: enough to load.</param>
    /// <returns>True in the step in which it is installed, or the recording is loaded. With firmware the PDA has to restart then.</returns>
    public bool Step(float seconds, bool seen, bool runs = false)
    {
        if (Stage == UpdateStage.None || !(seen || runs && Stage == UpdateStage.Loads)) return false;
        if (_restarted) { Enter(UpdateStage.Done); return false; }
        _time += seconds;
        switch (Stage)
        {
            case UpdateStage.Loads when _time >= Needs && What is Recording: Enter(UpdateStage.None); return true;
            case UpdateStage.Loads when _time >= Needs: Enter(What!.IsFirmware ? UpdateStage.Restarts : UpdateStage.Done); return !What!.IsFirmware;
            case UpdateStage.Restarts when _time >= Countdown: return _restarted = true;
            case UpdateStage.Known or UpdateStage.Done or UpdateStage.Stopped when _time >= Reading: Enter(UpdateStage.None); break;
        }
        return false;
    }

    public void Reset()
    {
        _in = false;
        Enter(UpdateStage.None);
    }

    private void Enter(UpdateStage stage)
    {
        (Stage, _time, _restarted, Yes) = (stage, 0f, false, true);
        if (stage == UpdateStage.None) What = null;
    }
}
