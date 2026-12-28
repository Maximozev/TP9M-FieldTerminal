using System;
using System.Numerics;

namespace FieldTerminal.Core;

// By JoelHauser.

/// <summary>
/// The layer of snow as the player sees it. SnowCover knows how high it lies at every point of the relief; this puts another point between each two, a little higher or
/// lower than them, so that patches have a frayed edge and not a straight one. It goes through a part of the rows at a time and is only shown when it is complete.
/// </summary>
public sealed class SnowSkin
{
    private const int Parts = 8, Hurried = 2; // so many calls for all rows, and while a glove clears them
    private const float Uneven = 0.30f; // millimetres

    private readonly SnowCover _snow;
    private readonly Relief _relief;
    private readonly int _columns, _rows;
    private readonly float[] _uneven;
    private readonly Vector3[] _surface, _hidden, _face;
    private readonly bool[] _bare; // rows that are hidden all along
    private int _row;
    private bool _busy;

    public SnowSkin(SnowCover snow, Relief relief)
    {
        (_snow, _relief, _columns, _rows) = (snow, relief, 2 * relief.Columns - 1, 2 * relief.Rows - 1);
        int count = _columns * _rows;
        (At, Normals, Places, _uneven, _bare) = (new Vector3[count], new Vector3[count], new Vector2[count], new float[count], new bool[_rows]);
        (_surface, _hidden, _face) = (new Vector3[count], new Vector3[count], new Vector3[count]);
        var random = new Random(23);
        for (int i = 0; i < count; i++)
        {
            int row = i / _columns, column = i % _columns;
            _uneven[i] = Uneven * (random.NextSingle() - 0.5f) * ((row | column) % 2 == 0 ? 0.5f : 1f);
            // Half way between two points of the relief, along the edge of the triangle that lies there.
            int a = row / 2 * relief.Columns + column / 2, b = (row + 1) / 2 * relief.Columns + (column + 1) / 2;
            Vector3 face = (relief.Normal[a] + relief.Normal[b]) * 0.5f;
            (_surface[i], _hidden[i], _face[i]) = ((relief.At[a] + relief.At[b]) * 0.5f, (relief.Low[a] + relief.Low[b]) * 0.5f, face.LengthSquared() > 1e-6f ? Vector3.Normalize(face) : -Vector3.UnitZ);
            Places[i] = new Vector2(column, row) * (0.5f * Relief.Cell * SnowCover.Grains);
        }
        for (int row = 0; row < _rows; row++) Hide(row);
    }

    public Vector3[] At { get; }
    public Vector3[] Normals { get; }
    /// <summary>In the picture of the snow, which repeats.</summary>
    public Vector2[] Places { get; }

    /// <summary>Every frame. True: it is complete, and looks different than the last time.</summary>
    public bool Step()
    {
        if (!_busy)
        {
            if (!_snow.Changed) return false;
            _snow.Changed = false;
            (_busy, _row) = (true, 0);
        }
        int last = _snow.HasLayer ? Math.Min(_rows, _row + _rows / (_snow.IsWiped ? Hurried : Parts) + 1) : _rows;
        for (; _row < last; _row++) Row(_row);
        if (_row < _rows) return false;
        _busy = false;
        return true;
    }

    private void Row(int row)
    {
        int low = row / 2 * _relief.Columns, high = (row + 1) / 2 * _relief.Columns, wide = _relief.Columns;
        bool any = false;
        if (_snow.HasLayer) for (int c = 0; c < wide && !any; c++) any = _snow.Depth(low + c) > 0f || _snow.Depth(high + c) > 0f;
        if (!any) { if (!_bare[row]) Hide(row); return; }
        _bare[row] = false;
        Vector3[] faces = _snow.Normals;
        for (int column = 0, i = row * _columns; column < _columns; column++, i++)
        {
            int a = low + column / 2, b = high + (column + 1) / 2;
            float d = _snow.Depth(a) + _snow.Depth(b);
            if (d <= 0f) { At[i] = _hidden[i]; continue; }
            float edge = 0.5f * (_snow.Edge(a) + _snow.Edge(b)), h = 0.5f * d - edge + _uneven[i];
            // Written out: the older runtime is slow with whole vectors.
            Vector3 at = _surface[i], n = faces[a], m = faces[b];
            float x = n.X + m.X, y = n.Y + m.Y, z = n.Z + m.Z, one = 1f / MathF.Sqrt(x * x + y * y + z * z + 1e-12f);
            Normals[i] = new Vector3(x * one, y * one, z * one);
            Vector3 to = h >= 0f ? _face[i] : _hidden[i];
            if (h >= 0f) { h *= 0.001f; At[i] = new Vector3(at.X + to.X * h, at.Y + to.Y * h, at.Z + to.Z * h); }
            else { float t = MathF.Min(1f, -h / edge); At[i] = new Vector3(at.X + (to.X - at.X) * t, at.Y + (to.Y - at.Y) * t, at.Z + (to.Z - at.Z) * t); }
        }
    }

    private void Hide(int row)
    {
        _bare[row] = true;
        Array.Copy(_hidden, row * _columns, At, row * _columns, _columns);
        Array.Copy(_face, row * _columns, Normals, row * _columns, _columns);
    }

    /// <summary>Each triangle of the relief becomes four.</summary>
    public int[] Corners()
    {
        int[] large = _relief.Corners(), small = new int[large.Length * 4];
        for (int k = 0, i = 0; k < large.Length; k += 3)
        {
            int a = Fine(large[k]), b = Fine(large[k + 1]), c = Fine(large[k + 2]), ab = (a + b) / 2, bc = (b + c) / 2, ca = (c + a) / 2;
            foreach (int corner in (int[])[a, ab, ca, ab, b, bc, ca, bc, c, ab, bc, ca]) small[i++] = corner;
        }
        return small;

        int Fine(int point) => 2 * (point / _relief.Columns) * _columns + 2 * (point % _relief.Columns);
    }
}
