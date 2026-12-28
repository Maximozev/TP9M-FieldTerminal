using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace FieldTerminal.Core.Satellite;

// By JoelHauser.

/// <summary>
/// Reads JSON from front to back, straight from the bytes that came in. Several reports a second arrive in a raid, and this makes nothing
/// that has to be cleared away but the texts that are new. Whoever reads asks for what it knows and passes over the rest.
/// </summary>
/// <example>if (json.Enter('{')) while (json.Next()) { if (json.Is("a")) a = json.Text(); else json.Skip(); }</example>
public sealed class JsonText
{
    private const int Deepest = 64;
    private byte[] _text = [];
    private int _at, _end, _depth, _keyStart, _keyEnd;
    private readonly bool[] _isObject = new bool[Deepest], _isFirst = new bool[Deepest];
    // Names and ids come again in every report. The same one is only made once.
    private readonly string?[] _known = new string?[4096];

    public JsonText On(byte[] text, int start, int end)
    {
        (_text, _at, _end, _depth) = (text, start, end, 0);
        return this;
    }

    /// <summary>How far it has read.</summary>
    public int Place => _at;

    public JsonText On(byte[] text) => On(text, 0, text.Length);

    private static FormatException Broken() => new("not the JSON that was expected");
    private byte Look()
    {
        while (_at < _end && _text[_at] <= ' ') _at++;
        return _at < _end ? _text[_at] : throw Broken();
    }

    /// <summary>Goes into an object or an array. False when something else is there, which is then passed over.</summary>
    public bool Enter(char kind)
    {
        if (Look() != kind) { Skip(); return false; }
        if (_depth == Deepest) throw Broken();
        _at++;
        (_isObject[_depth], _isFirst[_depth]) = (kind == '{', true);
        _depth++;
        return true;
    }

    /// <summary>The next entry of the innermost one. False at its end, which is also left then.</summary>
    public bool Next()
    {
        byte c = Look();
        int d = _depth - 1;
        if (c == (_isObject[d] ? '}' : ']')) { _at++; _depth--; return false; }
        if (!_isFirst[d]) { if (c != ',') throw Broken(); _at++; }
        _isFirst[d] = false;
        if (!_isObject[d]) return true;
        if (Look() != '"') throw Broken();
        _keyStart = ++_at;
        while (_at < _end && _text[_at] != '"') _at += _text[_at] == '\\' ? 2 : 1;
        _keyEnd = _at++;
        if (Look() != ':') throw Broken();
        _at++;
        return true;
    }

    /// <summary>Whether the entry has this name.</summary>
    public bool Is(string name)
    {
        if (_keyEnd - _keyStart != name.Length) return false;
        for (int i = 0; i < name.Length; i++) if (_text[_keyStart + i] != name[i]) return false;
        return true;
    }

    public string Name() => Known(_keyStart, _keyEnd);

    public void Skip()
    {
        byte c = Look();
        if (c == '"') { PassText(); return; }
        if (c is not ((byte)'{' or (byte)'['))
        {
            int from = _at;
            while (_at < _end && _text[_at] is not ((byte)',' or (byte)'}' or (byte)']') && _text[_at] > ' ') _at++;
            if (_at == from) throw Broken();
            return;
        }
        int deep = 0;
        while (_at < _end)
        {
            c = _text[_at];
            if (c == '"') { PassText(); continue; }
            _at++;
            if (c is (byte)'{' or (byte)'[') deep++;
            else if (c is (byte)'}' or (byte)']' && --deep == 0) return;
        }
        throw Broken();
    }

    private void PassText()
    {
        _at++;
        while (_at < _end && _text[_at] != '"') _at += _text[_at] == '\\' ? 2 : 1;
        if (_at++ >= _end) throw Broken();
    }

    /// <summary>A number, true (1), false (0). Zero for anything else.</summary>
    public double Number()
    {
        byte c = Look();
        int from = _at;
        if (c is not ((byte)'-' or >= (byte)'0' and <= (byte)'9')) { Skip(); return c == 't' ? 1 : 0; }
        bool minus = c == '-';
        if (minus) _at++;
        double all = 0, part = 1;
        for (; _at < _end && _text[_at] is >= (byte)'0' and <= (byte)'9'; _at++) all = all * 10 + (_text[_at] - '0');
        if (_at < _end && _text[_at] == '.')
            for (_at++; _at < _end && _text[_at] is >= (byte)'0' and <= (byte)'9'; _at++) { all = all * 10 + (_text[_at] - '0'); part *= 10; }
        if (_at < _end && _text[_at] is (byte)'e' or (byte)'E')
        {
            _at = from;
            Skip();
            return double.TryParse(Encoding.ASCII.GetString(_text, from, _at - from), NumberStyles.Float, CultureInfo.InvariantCulture, out double odd) ? odd : 0;
        }
        return minus ? -all / part : all / part;
    }

    public float Float() => (float)Number();
    public int Int() => (int)Number();
    public bool Flag() => Number() != 0;

    /// <summary>A text, or a number as one. Empty for null and anything else.</summary>
    public string Text()
    {
        byte c = Look();
        int from = _at;
        Skip();
        if (c is (byte)'-' or >= (byte)'0' and <= (byte)'9') return Known(from, _at);
        if (c != '"') return "";
        int to = _at - 1;
        from++;
        int slash = Array.IndexOf(_text, (byte)'\\', from, to - from);
        return slash < 0 ? Known(from, to) : Plain(from, to);
    }

    private string Known(int from, int to)
    {
        int length = to - from;
        if (length > 48) return Encoding.UTF8.GetString(_text, from, length);
        uint hash = 2166136261;
        for (int i = from; i < to; i++) hash = unchecked((hash ^ _text[i]) * 16777619);
        ref string? place = ref _known[(hash ^ hash >> 13) & 4095];
        if (place != null && place.Length == length)
        {
            int i = 0;
            while (i < length && place[i] == _text[from + i] && _text[from + i] < 128) i++;
            if (i == length) return place;
        }
        return place = Encoding.UTF8.GetString(_text, from, length);
    }

    private string Plain(int from, int to)
    {
        var made = new StringBuilder(to - from);
        for (int i = from; i < to;)
        {
            int run = i;
            while (i < to && _text[i] != '\\') i++;
            made.Append(Encoding.UTF8.GetString(_text, run, i - run));
            if (i + 1 >= to) break;
            char c = (char)_text[i + 1];
            i += 2;
            if (c == 'u' && i + 4 <= to)
            {
                made.Append(ushort.TryParse(Encoding.ASCII.GetString(_text, i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort code) ? (char)code : '?');
                i += 4;
            }
            else made.Append(c switch { 'n' => '\n', 't' => '\t', 'r' => '\r', 'b' => '\b', 'f' => '\f', _ => c });
        }
        return made.ToString();
    }

    // ---- What Satellite sends often ------------------------------------------------------------------------------------------------

    /// <summary>[east, north, height], or fewer.</summary>
    public (float East, float North, float High) Spot()
    {
        float e = 0, n = 0, h = 0;
        if (Enter('[')) for (int i = 0; Next(); i++) { float v = Float(); if (i == 0) e = v; else if (i == 1) n = v; else if (i == 2) h = v; }
        return (e, n, h);
    }

    public int[] Ints()
    {
        var all = new List<int>();
        if (Enter('[')) while (Next()) all.Add(Int());
        return all.ToArray();
    }

    public string[] Texts()
    {
        var all = new List<string>();
        if (Enter('[')) while (Next()) all.Add(Text());
        return all.ToArray();
    }

    /// <summary>A line around something, as pairs in one list or as a list of pairs.</summary>
    public float[] Loop()
    {
        var all = new List<float>();
        if (Enter('['))
            while (Next())
                if (Look() == '[') { (float e, float n, _) = Spot(); all.Add(e); all.Add(n); }
                else all.Add(Float());
        return all.ToArray();
    }
}
