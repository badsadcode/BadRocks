using System.Numerics;

namespace BadRocks.Core;

/// <summary>Answers how far a place is from a surface and what a ray hits. Triangles are sorted into a grid.</summary>
public sealed class SurfaceProbe
{
    private readonly Solid _solid;
    private readonly Vector3 _min;
    private readonly float _cell;
    private readonly int _x, _y, _z;
    private readonly int[] _start, _list;

    public SurfaceProbe(Solid solid)
    {
        _solid = solid;
        Vector3 min = solid.Points.Aggregate(Vector3.Min), max = solid.Points.Aggregate(Vector3.Max), size = max - min;
        float longest = MathF.Max(size.X, MathF.Max(size.Y, size.Z));
        _cell = longest / Math.Clamp((int)MathF.Sqrt(solid.Count / 6f), 4, 64);
        _min = min - new Vector3(_cell * 0.01f);
        (_x, _y, _z) = ((int)(size.X / _cell) + 1, (int)(size.Y / _cell) + 1, (int)(size.Z / _cell) + 1);
        var count = new int[_x * _y * _z + 1];
        for (int t = 0; t < solid.Count; t++) Cells(t, c => count[c + 1]++);
        for (int i = 1; i < count.Length; i++) count[i] += count[i - 1];
        _start = count;
        var fill = (int[])count.Clone();
        _list = new int[count[^1]];
        for (int t = 0; t < solid.Count; t++) { int triangle = t; Cells(t, c => _list[fill[c]++] = triangle); }
    }

    private void Cells(int t, Action<int> use)
    {
        var (a, b, c) = Corners(t);
        var (x0, y0, z0) = Cell(Vector3.Min(a, Vector3.Min(b, c)));
        var (x1, y1, z1) = Cell(Vector3.Max(a, Vector3.Max(b, c)));
        for (int z = z0; z <= z1; z++) for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) use((z * _y + y) * _x + x);
    }

    private (Vector3, Vector3, Vector3) Corners(int t) => (_solid.Points[_solid.Triangles[t * 3]], _solid.Points[_solid.Triangles[t * 3 + 1]], _solid.Points[_solid.Triangles[t * 3 + 2]]);
    private (int, int, int) Cell(Vector3 p) { p = (p - _min) / _cell; return (Math.Clamp((int)p.X, 0, _x - 1), Math.Clamp((int)p.Y, 0, _y - 1), Math.Clamp((int)p.Z, 0, _z - 1)); }

    /// <summary>Distance from a place to the nearest triangle.</summary>
    public float Distance(Vector3 p)
    {
        var (x, y, z) = Cell(p);
        float best = float.MaxValue;
        int reach = Math.Max(_x, Math.Max(_y, _z));
        // A place outside the grid counts from the nearest cell of it.
        var inside = Vector3.Clamp(p, _min, _min + new Vector3(_x, _y, _z) * _cell);
        for (int r = 0; r <= reach; r++)
        {
            if (r > 1 && best < float.MaxValue) { float shell = (r - 1) * _cell; if (shell * shell > best && p == inside) break; }
            for (int k = Math.Max(0, z - r); k <= Math.Min(_z - 1, z + r); k++)
                for (int j = Math.Max(0, y - r); j <= Math.Min(_y - 1, y + r); j++)
                {
                    bool shell = Math.Abs(k - z) == r || Math.Abs(j - y) == r;
                    for (int i = x - r; i <= x + r; i += shell || r == 0 ? 1 : 2 * r)
                    {
                        if (i < 0 || i >= _x) continue;
                        int c = (k * _y + j) * _x + i;
                        for (int n = _start[c]; n < _start[c + 1]; n++) { var (a, b, d) = Corners(_list[n]); best = MathF.Min(best, Vector3.DistanceSquared(p, Nearest(p, a, b, d))); }
                    }
                }
        }
        return MathF.Sqrt(best);
    }

    /// <summary>How far a ray gets before it meets the surface from outside or inside, or infinity.</summary>
    public float Ray(Vector3 from, Vector3 way, float most = float.PositiveInfinity)
    {
        // Into the grid first.
        Vector3 high = _min + new Vector3(_x, _y, _z) * _cell;
        float enter = 0, leave = most;
        for (int axis = 0; axis < 3; axis++)
        {
            if (MathF.Abs(way[axis]) < 1e-9f) { if (from[axis] < _min[axis] || from[axis] > high[axis]) return float.PositiveInfinity; continue; }
            float a = (_min[axis] - from[axis]) / way[axis], b = (high[axis] - from[axis]) / way[axis];
            (enter, leave) = (MathF.Max(enter, MathF.Min(a, b)), MathF.Min(leave, MathF.Max(a, b)));
        }
        if (enter > leave) return float.PositiveInfinity;
        var (x, y, z) = Cell(from + way * enter);
        Span<int> at = [x, y, z], size = [_x, _y, _z], step = stackalloc int[3];
        Span<float> next = stackalloc float[3], per = stackalloc float[3];
        for (int axis = 0; axis < 3; axis++)
        {
            step[axis] = way[axis] > 0 ? 1 : -1;
            per[axis] = MathF.Abs(way[axis]) < 1e-9f ? float.PositiveInfinity : _cell / MathF.Abs(way[axis]);
            next[axis] = float.IsInfinity(per[axis]) ? float.PositiveInfinity : (_min[axis] + (at[axis] + (step[axis] > 0 ? 1 : 0)) * _cell - from[axis]) / way[axis];
        }
        float best = float.PositiveInfinity;
        while (true)
        {
            int c = (at[2] * _y + at[1]) * _x + at[0];
            for (int n = _start[c]; n < _start[c + 1]; n++) best = MathF.Min(best, Hit(_list[n], from, way));
            int axis = next[0] < next[1] ? next[0] < next[2] ? 0 : 2 : next[1] < next[2] ? 1 : 2;
            if (best <= next[axis] || next[axis] > leave) return best <= most ? best : float.PositiveInfinity;
            at[axis] += step[axis];
            if (at[axis] < 0 || at[axis] >= size[axis]) return best <= most ? best : float.PositiveInfinity;
            next[axis] += per[axis];
        }
    }

    private float Hit(int t, Vector3 from, Vector3 way)
    {
        var (a, b, c) = Corners(t);
        Vector3 ab = b - a, ac = c - a, p = Vector3.Cross(way, ac);
        float det = Vector3.Dot(ab, p);
        if (MathF.Abs(det) < 1e-12f) return float.PositiveInfinity;
        var s = from - a;
        float u = Vector3.Dot(s, p) / det;
        if (u is < 0 or > 1) return float.PositiveInfinity;
        var q = Vector3.Cross(s, ab);
        float v = Vector3.Dot(way, q) / det;
        if (v < 0 || u + v > 1) return float.PositiveInfinity;
        float far = Vector3.Dot(ac, q) / det;
        return far > 0 ? far : float.PositiveInfinity;
    }

    private static Vector3 Nearest(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 ab = b - a, ac = c - a, ap = p - a;
        float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
        if (d1 <= 0 && d2 <= 0) return a;
        var bp = p - b;
        float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
        if (d3 >= 0 && d4 <= d3) return b;
        float vc = d1 * d4 - d3 * d2;
        if (vc <= 0 && d1 >= 0 && d3 <= 0) return a + ab * (d1 / (d1 - d3));
        var cp = p - c;
        float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
        if (d6 >= 0 && d5 <= d6) return c;
        float vb = d5 * d2 - d1 * d6;
        if (vb <= 0 && d2 >= 0 && d6 <= 0) return a + ac * (d2 / (d2 - d6));
        float va = d3 * d6 - d5 * d4;
        if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0) return b + (c - b) * ((d4 - d3) / (d4 - d3 + (d5 - d6)));
        float all = va + vb + vc;
        return all <= 0 ? a : a + ab * (vb / all) + ac * (vc / all);
    }

    /// <summary>
    /// How far two surfaces are apart where it matters, both ways: nearly the largest distance, leaving out the worst two in a hundred unless told otherwise.
    /// </summary>
    public static float Gap(Solid exact, SurfaceProbe onExact, Solid rough, Func<Vector3, bool> matters, float share = 0.98f)
    {
        var onRough = new SurfaceProbe(rough);
        var far = new List<float>();
        for (int t = 0; t < rough.Count; t++) { var c = rough.Centre(t); if (matters(c)) far.Add(onExact.Distance(c)); }
        if (share >= 1) foreach (var p in rough.Points) if (matters(p)) far.Add(onExact.Distance(p));
        int every = Math.Max(1, exact.Points.Count / 3000);
        for (int i = 0; i < exact.Points.Count; i += every) if (matters(exact.Points[i])) far.Add(onRough.Distance(exact.Points[i]));
        if (far.Count == 0) return 0;
        far.Sort();
        return far[Math.Min(far.Count - 1, (int)(far.Count * share))];
    }
}
