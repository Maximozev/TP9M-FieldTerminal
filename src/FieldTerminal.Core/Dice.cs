using System;

namespace FieldTerminal.Core;

/// <summary>Chance that is the same for the same seed on every computer and in every version of .NET.</summary>
public sealed class Dice(uint seed)
{
    private ulong _state = seed * 0x9E3779B97F4A7C15UL + 0x2545F4914F6CDD1DUL;

    /// <summary>A number for a text. The one of .NET is another one in every run of the game.</summary>
    public static uint Seed(string text)
    {
        uint hash = 2166136261;
        foreach (char c in text) hash = (hash ^ c) * 16777619;
        return hash;
    }

    private ulong Bits()
    {
        ulong z = _state += 0x9E3779B97F4A7C15UL;
        z = (z ^ z >> 30) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ z >> 27) * 0x94D049BB133111EBUL;
        return z ^ z >> 31;
    }

    /// <summary>From 0 up to, but not, 1.</summary>
    public double Next() => (Bits() >> 11) * (1.0 / (1UL << 53));
    public double Between(double from, double to) => from + (to - from) * Next();
    /// <summary>From 0 up to, but not, this one.</summary>
    public int Of(int count) => (int)(Next() * count);
    public bool Chance(double share) => Next() < share;
    public int Side() => Chance(0.5) ? 1 : -1;
    /// <summary>Around 0, with a spread of 1.</summary>
    public double Normal() => Math.Sqrt(-2.0 * Math.Log(1.0 - Next())) * Math.Cos(2.0 * Math.PI * Next());
    /// <summary>Never below 0, mostly around the given number, now and then far more.</summary>
    public double Long(double usual) => -Math.Log((1.0 - Next()) * (1.0 - Next())) * usual;
}
