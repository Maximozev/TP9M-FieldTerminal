using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace FieldTerminal.Core;

/// <summary>
/// A film as an AVI file: JPEG pictures one after the other at a fixed pace, and at the end a list of where each of them is. A picture that is missing
/// is an empty one in the file, for which players go on showing the one before it. So the film always takes as long as what it shows took.
/// By JoelHauser.</summary>
public sealed class FilmFile : IDisposable
{
    /// <summary>Older players cannot read further than two gigabytes.</summary>
    public const long Longest = 1_900_000_000;
    private const int Marks = 16;

    private readonly Stream _to;
    private readonly byte[] _small = new byte[Marks];
    private readonly List<(uint At, int Length)> _all = [];
    private readonly int _wide, _high, _rate;
    private readonly long _movie;
    private long _at;
    private int _largest;
    private bool _over;

    public FilmFile(Stream to, int wide, int high, int rate)
    {
        (_to, _wide, _high, _rate) = (to, wide, high, rate);
        byte[] head = Head();
        to.Write(head, 0, head.Length);
        _at = head.Length;
        _movie = _at - 4; // where the word movi is, from which the list counts
    }

    public int Pictures => _all.Count;
    public bool IsFull => _at + _all.Count * Marks >= Longest;

    /// <summary>The next picture. No bytes: the one before it stays.</summary>
    public void Add(byte[] picture, int length)
    {
        _all.Add(((uint)(_at - _movie), length));
        _largest = Math.Max(_largest, length);
        Word(0, "00dc");
        Number(4, length);
        _to.Write(_small, 0, 8);
        _to.Write(picture, 0, length);
        _at += 8 + length;
        if ((length & 1) == 0) return;
        _to.WriteByte(0);
        _at++;
    }

    /// <summary>Writes the list, and into the head how long it has become.</summary>
    public void Dispose()
    {
        if (_over) return;
        _over = true;
        using (_to)
        {
            Word(0, "idx1");
            Number(4, _all.Count * Marks);
            _to.Write(_small, 0, 8);
            foreach ((uint at, int length) in _all)
            {
                Word(0, "00dc");
                Number(4, length > 0 ? 0x10 : 0); // each picture stands for itself
                Number(8, (int)at);
                Number(12, length);
                _to.Write(_small, 0, Marks);
            }
            _to.Position = 0;
            byte[] head = Head();
            _to.Write(head, 0, head.Length);
        }
    }

    private void Word(int at, string word) { for (int i = 0; i < 4; i++) _small[at + i] = (byte)word[i]; }

    private void Number(int at, int value) { for (int i = 0; i < 4; i++) _small[at + i] = (byte)(value >> 8 * i); }

    private byte[] Head()
    {
        var bytes = new MemoryStream();
        using var w = new BinaryWriter(bytes);
        void Text(string word) => w.Write(Encoding.ASCII.GetBytes(word));
        int count = _all.Count, list = _over ? 8 + count * Marks : 0;
        Text("RIFF"); w.Write((uint)(Math.Max(0, _at - 8) + list)); Text("AVI ");
        Text("LIST"); w.Write(4 + 64 + 12 + 64 + 48); Text("hdrl");
        Text("avih"); w.Write(56);
        w.Write((int)Math.Round(1e6 / _rate)); w.Write(_largest * _rate); w.Write(0); w.Write(0x10); // there is a list
        w.Write(count); w.Write(0); w.Write(1); w.Write(_largest); w.Write(_wide); w.Write(_high);
        for (int i = 0; i < 4; i++) w.Write(0);
        Text("LIST"); w.Write(4 + 64 + 48); Text("strl");
        Text("strh"); w.Write(56);
        Text("vids"); Text("MJPG"); w.Write(0); w.Write(0); w.Write(0); w.Write(1); w.Write(_rate); w.Write(0); w.Write(count); w.Write(_largest); w.Write(-1); w.Write(0);
        w.Write((short)0); w.Write((short)0); w.Write((short)_wide); w.Write((short)_high);
        Text("strf"); w.Write(40);
        w.Write(40); w.Write(_wide); w.Write(_high); w.Write((short)1); w.Write((short)24); Text("MJPG"); w.Write(_wide * _high * 3);
        for (int i = 0; i < 4; i++) w.Write(0);
        Text("LIST"); w.Write((uint)Math.Max(4, _at - _movie)); Text("movi");
        return bytes.ToArray();
    }
}
