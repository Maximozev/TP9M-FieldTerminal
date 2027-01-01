using System;
using System.Collections.Generic;
using System.Text;

namespace FieldTerminal.Core;

/// <summary>What another player does with the PDA: it is put away, held in both hands, or in the left one beside the pistol.</summary>
public enum HeldHow : byte { Away, Both, Beside }

/// <summary>The light on the back as its owner has set it.</summary>
public readonly record struct TorchLook(PdaTorch Colour, float Power, float Range, float Angle, float Soft);

/// <summary>
/// What a player tells the others of a FIKA raid about their PDA. FIKA passes it on without looking at it, and a player without this build
/// does not notice it, see FikaLink. What comes in was written by somebody else's computer, so nothing in it is trusted.
/// </summary>
/// <param name="Who">The profile's ID.</param>
/// <param name="Light">Null: it is off.</param>
/// <param name="Runs">Sprints and lets the arms swing with it. Null: a build that does not say so.</param>
public readonly record struct PdaNews(string Who, HeldHow Hands, PdaUnit Unit, TorchLook? Light, bool? Runs = null)
{
    /// <summary>FIKA numbers its own kinds of messages from 0 and leaves out those that it does not know.</summary>
    public const byte Kind = 0xD7;
    private const byte Version = 1;
    private const int LongestId = 48;
    private static readonly byte[] Mark = [(byte)'P', (byte)'D', (byte)'A'];

    public byte[] Bytes()
    {
        byte[] who = Encoding.ASCII.GetBytes(Who);
        if (who.Length is 0 or > LongestId) throw new ArgumentException("no ID to send");
        TorchLook light = Light ?? default;
        static byte Small(float value, float most) => (byte)Math.Round(Math.Clamp(value / most, 0f, 1f) * 255f);
        return [Kind, .. Mark, Version, (byte)who.Length, .. who, (byte)Hands, (byte)(Unit == PdaUnit.RuggedTablet ? 1 : 0), (byte)(Light == null ? 0 : 1), (byte)light.Colour,
            Small(light.Power, 3f), Small(light.Range, 40f), Small(light.Angle, 120f), Small(light.Soft, 1f), (byte)(Runs == true ? 1 : 0)];
    }

    /// <summary>Null: it is something else, or broken. A later version may have more at its end.</summary>
    public static PdaNews? Read(byte[] data, int at, int count)
    {
        if (at < 0 || count < 6 || at + count > data.Length || data[at] != Kind || data[at + 1] != Mark[0] || data[at + 2] != Mark[1] || data[at + 3] != Mark[2] || data[at + 4] < Version) return null;
        int length = data[at + 5], rest = at + 6 + length;
        if (length is 0 or > LongestId || count < 6 + length + 8) return null;
        for (int i = at + 6; i < rest; i++) if (data[i] is < 33 or > 126) return null;
        (byte hands, byte unit, byte lit, byte colour) = (data[rest], data[rest + 1], data[rest + 2], data[rest + 3]);
        if (hands > (byte)HeldHow.Beside || unit > 1 || lit > 1 || colour > (byte)PdaTorch.Blue) return null;
        float Of(int i, float least, float most) => Math.Clamp(data[rest + i] / 255f * most, least, most);
        TorchLook? light = lit == 0 ? null : new TorchLook((PdaTorch)colour, Of(4, 0.2f, 3f), Of(5, 4f, 40f), Of(6, 20f, 120f), Of(7, 0f, 1f));
        return new PdaNews(Encoding.ASCII.GetString(data, at + 6, length), (HeldHow)hands, unit == 1 ? PdaUnit.RuggedTablet : PdaUnit.FieldPda, light, count < 6 + length + 9 ? null : (data[rest + 8] & 1) != 0);
    }
}

/// <summary>When to tell the others: at every change, but not more often than they could see, and now and then for who has only just come.</summary>
public sealed class NewsToTell
{
    public const float Shortest = 0.1f, Again = 3f;

    private PdaNews? _told;
    private float _at = -100f;

    public bool IsDue(in PdaNews news, float now)
    {
        // Who never had it out has nothing to tell.
        if (_told == null && news.Hands == HeldHow.Away) return false;
        if (now - _at < Shortest || news == _told && (news.Hands == HeldHow.Away || now - _at < Again)) return false;
        (_told, _at) = (news, now);
        return true;
    }

    public void Forget() => (_told, _at) = (null, -100f);
}

/// <summary>What the others have told in this raid.</summary>
public sealed class NewsHeard
{
    /// <summary>They say it again every few seconds. Nothing for this long: it is guessed again, as for those who never say anything.</summary>
    public const float Lasts = 10f;
    private const int Most = 100; // so that nobody can fill the memory

    private readonly Dictionary<string, (PdaNews News, float At)> _all = [];

    public void Hear(in PdaNews news, float now)
    {
        if (_all.Count < Most || _all.ContainsKey(news.Who)) _all[news.Who] = (news, now);
    }

    /// <summary>Null: nothing is known. That it is away is not said again, so it stays true.</summary>
    public PdaNews? Of(string? who, float now) =>
        who != null && _all.TryGetValue(who, out var said) && (said.News.Hands == HeldHow.Away || now - said.At < Lasts) ? said.News : null;

    public void Forget() => _all.Clear();
}
