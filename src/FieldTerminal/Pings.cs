using FieldTerminal.Core;

namespace FieldTerminal;

/// <summary>The marks of this raid, and what of them goes to the other players of a FIKA raid and comes from them. Without FIKA the player marks places for themselves.</summary>
internal static class Pings
{
    private static readonly List<PdaPing> _news = [];

    public static PingBoard Board { get; } = new();

    /// <summary>From FikaLink. Looked at in the next frame of the PDA.</summary>
    public static void Hear(PdaPing ping) { if (_news.Count < 50) _news.Add(ping); }

    /// <summary>Those that are new since the last time.</summary>
    /// <param name="self">The player's own ID: what claims to be from there is not.</param>
    public static List<PdaPing>? Step(string? self, float now)
    {
        List<PdaPing>? told = null;
        foreach (PdaPing ping in _news)
            // Only from somebody who is in this raid.
            if (ping.Who != self && OtherPlayers.NameOf(ping.Who) != null && Board.Hear(ping, now)) (told ??= []).Add(ping);
        _news.Clear();
        if (Board.Step(now) is { } again) Tell(again);
        return told;
    }

    public static void Tell(in PdaPing ping) { if (OtherPlayers.IsOn && ping.Who.Length > 0) FikaLink.Tell(ping); }

    public static void Forget() { Board.Forget(); _news.Clear(); }
}
