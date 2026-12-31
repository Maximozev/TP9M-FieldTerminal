using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace FieldTerminal.Core;

/// <summary>
/// A place that somebody has marked on the map, for all PDAs in a FIKA raid. It goes the way of PdaNews but has a mark of its own at its start, so a build that does
/// not know it leaves it out. What comes in was written by somebody else's computer, so nothing in it is trusted.
/// </summary>
/// <param name="Who">The profile's ID.</param>
/// <param name="Number">Another one for each new place. The same place is told again for who has only just come.</param>
/// <param name="IsThere">False: taken away again.</param>
public readonly record struct PdaPing(string Who, byte Number, bool IsThere, float X, float Y, float Z)
{
    private const byte Version = 1;
    private const int LongestId = 48;
    private const float Furthest = 10000f; // no map is that large
    private static readonly byte[] Mark = [(byte)'P', (byte)'D', (byte)'P'];

    public byte[] Bytes()
    {
        byte[] who = Encoding.ASCII.GetBytes(Who);
        if (who.Length is 0 or > LongestId) throw new ArgumentException("no ID to send");
        return [PdaNews.Kind, .. Mark, Version, (byte)who.Length, .. who, Number, (byte)(IsThere ? 1 : 0), .. BitConverter.GetBytes(X), .. BitConverter.GetBytes(Y), .. BitConverter.GetBytes(Z)];
    }

    /// <summary>Null: it is something else, or broken. A later version may have more at its end.</summary>
    public static PdaPing? Read(byte[] data, int at, int count)
    {
        if (at < 0 || count < 6 || at + count > data.Length || data[at] != PdaNews.Kind || data[at + 1] != Mark[0] || data[at + 2] != Mark[1] || data[at + 3] != Mark[2] || data[at + 4] < Version) return null;
        int length = data[at + 5], rest = at + 6 + length;
        if (length is 0 or > LongestId || count < 6 + length + 14) return null;
        for (int i = at + 6; i < rest; i++) if (data[i] is < 33 or > 126) return null;
        if (data[rest + 1] > 1) return null;
        float x = BitConverter.ToSingle(data, rest + 2), y = BitConverter.ToSingle(data, rest + 6), z = BitConverter.ToSingle(data, rest + 10);
        static bool Fits(float value) => value is > -Furthest and < Furthest; // not true for what is no number
        return Fits(x) && Fits(y) && Fits(z) ? new PdaPing(Encoding.ASCII.GetString(data, at + 6, length), data[rest], data[rest + 1] == 1, x, y, z) : null;
    }
}

/// <summary>All marks of this raid: one for each player.</summary>
public sealed class PingBoard
{
    /// <summary>A mark goes away by itself after so long.</summary>
    public const float Lasts = 300f;
    /// <summary>Its owner tells it again this often. Nothing for longer than Lost: they have left.</summary>
    public const float Again = 10f, Lost = 35f;
    private const int Most = 100; // so that nobody can fill the memory

    private sealed class Placed { public PdaPing Ping; public float Since, Heard; }

    private readonly Dictionary<string, Placed> _others = [];
    private Placed? _own;
    private byte _number;

    public PdaPing? Own => _own?.Ping;
    public IEnumerable<PdaPing> Others => _others.Values.Where(p => p.Ping.IsThere).Select(p => p.Ping);

    /// <summary>The player marks a place. The one before is gone with that.</summary>
    public PdaPing Put(string who, float x, float y, float z, float now)
    {
        _own = new Placed { Ping = new PdaPing(who, ++_number, true, x, y, z), Since = now, Heard = now };
        return _own.Ping;
    }

    /// <summary>What to tell the others. Null: there was none.</summary>
    public PdaPing? TakeBack()
    {
        if (_own is not { } own) return null;
        _own = null;
        return own.Ping with { IsThere = false };
    }

    /// <summary>True: a new place, which the player should hear about.</summary>
    public bool Hear(in PdaPing ping, float now)
    {
        if (!_others.TryGetValue(ping.Who, out Placed? has))
        {
            if (_others.Count >= Most) return false;
            _others[ping.Who] = has = new Placed { Ping = ping, Since = now };
            has.Heard = now;
            return ping.IsThere;
        }
        bool isNew = ping.IsThere && ping.Number != has.Ping.Number;
        if (isNew) has.Since = now;
        // One that has run out here stays away, also when its owner still tells it.
        if (isNew || !ping.IsThere) has.Ping = ping;
        has.Heard = now;
        return isNew;
    }

    /// <summary>Every frame. What is due to be told again, or that the player's own has run out.</summary>
    public PdaPing? Step(float now)
    {
        foreach (Placed one in _others.Values)
            if (one.Ping.IsThere && (now - one.Since > Lasts || now - one.Heard > Lost)) one.Ping = one.Ping with { IsThere = false };
        if (_own is not { } own) return null;
        if (now - own.Since > Lasts) return TakeBack();
        if (now - own.Heard < Again) return null;
        own.Heard = now;
        return own.Ping;
    }

    /// <summary>The raid is over. The numbers go on, so the next mark is a new one for everybody.</summary>
    public void Forget() { _others.Clear(); _own = null; }

    /// <summary>Where a mark is drawn: at its place, or at the edge of the page on the way there.</summary>
    /// <param name="right">From the middle of the page.</param>
    /// <param name="wide">Half of the page, without the room that the mark needs.</param>
    public static (float Right, float Up, bool IsOutside) OnPage(float right, float up, float wide, float high)
    {
        float over = MathF.Max(MathF.Abs(right) / wide, MathF.Abs(up) / high);
        return over <= 1f ? (right, up, false) : (right / over, up / over, true);
    }

    public static string Away(float metres) => metres < 995f ? $"{MathF.Round(metres):0} m" : (metres / 1000f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " km";
}
