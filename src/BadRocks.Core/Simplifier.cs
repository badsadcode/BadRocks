using System.Numerics;

namespace BadRocks.Core;

/// <summary>
/// Collapses edges, cheapest first, until a triangle budget is met (Garland and Heckbert's quadrics). Closed surfaces stay closed.
/// Points on an open rim only go where they are told to, so that pieces that share a rim still fit at every level of detail.
/// </summary>
public sealed class Simplifier
{
    private const float MinFlip = 0.2f;
    private readonly Vector3[] _point;
    private readonly Quadric[] _quadric;
    private readonly bool[] _rim, _pin;
    private readonly int[] _version;
    private readonly List<int>[] _faces;
    private readonly int[] _corners;
    private readonly PriorityQueue<(int A, int B, int VersionA, int VersionB), double> _queue = new();
    private readonly HashSet<int> _around = [];

    public int Count { get; private set; }
    public Vector3 PointOf(int v) => _point[v];

    /// <param name="care">How much an error counts at a place; surfaces under the ground matter less.</param>
    public Simplifier(Solid from, Func<Vector3, Vector3, float> care)
    {
        _point = [.. from.Points];
        _corners = [.. from.Triangles];
        int n = _point.Length;
        (_quadric, _version, _faces, _rim, _pin) = (new Quadric[n], new int[n], new List<int>[n], new bool[n], new bool[n]);
        for (int i = 0; i < n; i++) _faces[i] = new List<int>(8);
        Count = _corners.Length / 3;
        var open = new HashSet<(int, int)>();
        for (int f = 0; f < Count; f++)
        {
            var cross = from.Cross(f);
            float area = cross.Length() / 2;
            for (int k = 0; k < 3; k++)
            {
                int a = _corners[f * 3 + k], b = _corners[f * 3 + (k + 1) % 3];
                _faces[a].Add(f);
                if (!open.Remove((b, a))) open.Add((a, b));
            }
            if (area < 1e-14f) continue;
            var normal = cross / (area * 2);
            var q = Quadric.Plane(normal, _point[_corners[f * 3]], area * care(from.Centre(f), normal));
            for (int k = 0; k < 3; k++) _quadric[_corners[f * 3 + k]].Add(q);
        }
        foreach (var (a, b) in open) _rim[a] = _rim[b] = true;
        for (int f = 0; f < Count; f++)
            for (int k = 0; k < 3; k++) { int a = _corners[f * 3 + k], b = _corners[f * 3 + (k + 1) % 3]; if (a < b || open.Contains((a, b))) Push(a, b); }
    }

    /// <summary>The open rims as closed loops of points, in the order in which the triangles beside them run.</summary>
    public List<List<int>> Rims()
    {
        var next = new Dictionary<int, int>();
        var edges = new HashSet<(int, int)>();
        for (int f = 0; f < _corners.Length; f += 3)
        {
            if (_corners[f] < 0) continue;
            for (int k = 0; k < 3; k++) { int a = _corners[f + k], b = _corners[f + (k + 1) % 3]; if (!edges.Remove((b, a))) edges.Add((a, b)); }
        }
        foreach (var (a, b) in edges.Order()) next[a] = b;
        var loops = new List<List<int>>();
        while (next.Count > 0)
        {
            int start = next.Keys.Min(), at = start;
            var loop = new List<int>();
            while (next.Remove(at, out int to)) { loop.Add(at); at = to; }
            loops.Add(loop);
        }
        return loops;
    }

    /// <summary>
    /// Says which points a rim must keep. The others go while the surface beside it is reduced, and <see cref="Finish"/> takes the last of
    /// them. Every piece that gets the same points ends up with the same rim.
    /// </summary>
    public void Fit(List<int> rim, IReadOnlyList<Vector3> points)
    {
        // Each wanted point takes the nearest point of the rim that is still free, going around in the same direction.
        int n = rim.Count, m = points.Count;
        int start = Enumerable.Range(0, n).MinBy(i => Vector3.DistanceSquared(_point[rim[i]], points[0]));
        int from = 0;
        Pin(rim[start], points[0]);
        for (int p = 1; p < m; p++)
        {
            int last = n - (m - p), best = from + 1;
            for (int i = from + 1; i <= last; i++) if (Vector3.DistanceSquared(_point[rim[(start + i) % n]], points[p]) < Vector3.DistanceSquared(_point[rim[(start + best) % n]], points[p])) best = i;
            Pin(rim[(start + best) % n], points[p]);
            from = best;
        }
        foreach (int v in rim) Renew(v);

        void Pin(int v, Vector3 at) { _point[v] = at; _pin[v] = true; _version[v]++; }
    }

    /// <summary>Leaves only the wanted points on the rims. False if the surface beside them is in the way.</summary>
    public bool Finish()
    {
        foreach (var rim in Rims())
        {
            var loop = rim.ToList();
            int m = loop.Count(v => _pin[v]);
            if (m == 0) continue;
            foreach (float flip in new[] { 0.05f, -1 })
                for (bool moved = true; moved && loop.Count > m;)
                {
                    moved = false;
                    for (int i = 0; i < loop.Count && loop.Count > m; i++)
                    {
                        int v = loop[i], before = loop[(i + loop.Count - 1) % loop.Count], after = loop[(i + 1) % loop.Count];
                        if (_pin[v] || !Join(before, v, _point[before], 1, flip) && !Join(after, v, _point[after], 1, flip)) continue;
                        loop.RemoveAt(i--);
                        moved = true;
                    }
                }
            if (loop.Count > m) return false;
            foreach (int v in loop) Renew(v);
        }
        return true;
    }

    public void Reduce(int target)
    {
        while (Count > target && _queue.TryDequeue(out var e, out _))
        {
            if (_version[e.A] != e.VersionA || _version[e.B] != e.VersionB || _pin[e.A] && _pin[e.B]) continue;
            var (at, _) = Best(e.A, e.B);
            if (Join(e.A, e.B, at, _rim[e.A] && _rim[e.B] ? 1 : 2, MinFlip)) Renew(e.A);
        }
    }

    public Solid Snapshot()
    {
        var map = new int[_point.Length];
        Array.Fill(map, -1);
        var points = new List<Vector3>();
        var triangles = new List<int>(Count * 3);
        for (int f = 0; f < _corners.Length; f += 3)
        {
            if (_corners[f] < 0) continue;
            for (int k = 0; k < 3; k++)
            {
                int v = _corners[f + k];
                if (map[v] < 0) { map[v] = points.Count; points.Add(_point[v]); }
                triangles.Add(map[v]);
            }
        }
        return new(points, triangles);
    }

    /// <summary>Moves <paramref name="a"/> to a place and merges <paramref name="b"/> into it, unless that would tear or fold the surface.</summary>
    private bool Join(int a, int b, Vector3 at, int shared, float flip)
    {
        _around.Clear();
        foreach (int f in _faces[a]) for (int k = 0; k < 3; k++) _around.Add(_corners[f * 3 + k]);
        if (Bridges(a, b, at) || Bridges(b, a, at)) return false;
        int common = 0;
        foreach (int f in _faces[b])
            for (int k = 0; k < 3; k++) { int v = _corners[f * 3 + k]; if (v != a && v != b && _around.Remove(v)) common++; }
        if (common != shared) return false;
        if (Folds(a, b, at, flip) || Folds(b, a, at, flip)) return false;

        foreach (int f in _faces[b])
        {
            bool both = false;
            for (int k = 0; k < 3; k++) both |= _corners[f * 3 + k] == a;
            if (both)
            {
                for (int k = 0; k < 3; k++) { int v = _corners[f * 3 + k]; if (v != b) _faces[v].Remove(f); }
                _corners[f * 3] = -1;
                Count--;
                continue;
            }
            for (int k = 0; k < 3; k++) if (_corners[f * 3 + k] == b) _corners[f * 3 + k] = a;
            _faces[a].Add(f);
        }
        _faces[b].Clear();
        _quadric[a].Add(_quadric[b]);
        _point[a] = at;
        _rim[a] |= _rim[b];
        _pin[a] |= _pin[b];
        _version[a]++;
        _version[b]++;
        return true;
    }

    /// <summary>Whether a point on a rim would get an edge straight across to another one there. The cap that closes the rim may need that edge.</summary>
    private bool Bridges(int rim, int inner, Vector3 at)
    {
        if (!_rim[rim] || _rim[inner]) return false;
        foreach (int f in _faces[inner])
            for (int k = 0; k < 3; k++)
            {
                int v = _corners[f * 3 + k];
                if (v == rim || !_rim[v] || MathF.Abs(_point[v].X - at.X) > 1e-4f) continue;
                bool known = false;
                foreach (int g in _faces[rim]) known |= _corners[g * 3] == v || _corners[g * 3 + 1] == v || _corners[g * 3 + 2] == v;
                if (!known) return true;
            }
        return false;
    }

    private bool Folds(int v, int other, Vector3 to, float flip)
    {
        foreach (int f in _faces[v])
        {
            int k = _corners[f * 3] == v ? 0 : _corners[f * 3 + 1] == v ? 1 : 2, b = _corners[f * 3 + (k + 1) % 3], c = _corners[f * 3 + (k + 2) % 3];
            if (b == other || c == other) continue;
            Vector3 pb = _point[b], pc = _point[c], old = Vector3.Cross(pb - _point[v], pc - _point[v]), now = Vector3.Cross(pb - to, pc - to);
            float size = now.Length(), longest = MathF.Max(Vector3.DistanceSquared(pb, pc), MathF.Max(Vector3.DistanceSquared(pb, to), Vector3.DistanceSquared(pc, to)));
            if (flip >= 0 && size < longest * 0.02f && size < old.Length()) return true; // a needle
            if (size < 1e-12f || Vector3.Dot(old, now) < flip * old.Length() * size) return true;
        }
        return false;
    }

    private void Renew(int v)
    {
        _around.Clear();
        foreach (int f in _faces[v]) for (int k = 0; k < 3; k++) if (_corners[f * 3 + k] != v) _around.Add(_corners[f * 3 + k]);
        foreach (int o in _around.ToArray()) Push(v, o);
    }

    private void Push(int a, int b)
    {
        if (_pin[a] && _pin[b]) return;
        _queue.Enqueue((a, b, _version[a], _version[b]), Best(a, b).Cost);
    }

    private (Vector3 At, double Cost) Best(int a, int b)
    {
        var q = _quadric[a];
        q.Add(_quadric[b]);
        Vector3 pa = _point[a], pb = _point[b];
        // Long edges cost a little even in a plane, which keeps triangles even and colours smooth.
        double even = Vector3.DistanceSquared(pa, pb) * q.Weight * 2e-4;
        if (_rim[a] && _rim[b])
        {
            // Along the rim. What is not pinned there has to go in any case, so it goes early.
            bool toA = _pin[a] || !_pin[b] && q.Error(pa) <= q.Error(pb);
            return toA ? (pa, q.Error(pa) * 0.1 + even) : (pb, q.Error(pb) * 0.1 + even);
        }
        if (_rim[a]) return (pa, q.Error(pa) + even);
        if (_rim[b]) return (pb, q.Error(pb) + even);
        var middle = (pa + pb) / 2;
        if (q.Lowest(middle) is { } best && Vector3.DistanceSquared(best, middle) < Vector3.DistanceSquared(pa, pb) * 1.5f) return (best, q.Error(best) + even);
        double ea = q.Error(pa), eb = q.Error(pb), em = q.Error(middle);
        return em <= ea && em <= eb ? (middle, em + even) : ea <= eb ? (pa, ea + even) : (pb, eb + even);
    }

    private struct Quadric
    {
        private double _xx, _xy, _xz, _xw, _yy, _yz, _yw, _zz, _zw, _ww;
        public double Weight;

        public static Quadric Plane(Vector3 n, Vector3 on, double w)
        {
            double x = n.X, y = n.Y, z = n.Z, d = -(x * on.X + y * on.Y + z * on.Z);
            return new() { _xx = x * x * w, _xy = x * y * w, _xz = x * z * w, _xw = x * d * w, _yy = y * y * w, _yz = y * z * w, _yw = y * d * w, _zz = z * z * w, _zw = z * d * w, _ww = d * d * w, Weight = w };
        }

        public void Add(in Quadric o)
        {
            _xx += o._xx; _xy += o._xy; _xz += o._xz; _xw += o._xw; _yy += o._yy; _yz += o._yz; _yw += o._yw; _zz += o._zz; _zw += o._zw; _ww += o._ww; Weight += o.Weight;
        }

        public readonly double Error(Vector3 p)
        {
            double x = p.X, y = p.Y, z = p.Z;
            return Math.Max(0, _xx * x * x + 2 * _xy * x * y + 2 * _xz * x * z + 2 * _xw * x + _yy * y * y + 2 * _yz * y * z + 2 * _yw * y + _zz * z * z + 2 * _zw * z + _ww);
        }

        /// <summary>The place with the least error; in a plane or along a fold the one nearest to <paramref name="near"/>.</summary>
        public readonly Vector3? Lowest(Vector3 near)
        {
            double pull = Weight * 1e-3, a = _xx + pull, b = _yy + pull, c = _zz + pull;
            double rx = pull * near.X - _xw, ry = pull * near.Y - _yw, rz = pull * near.Z - _zw;
            double c0 = b * c - _yz * _yz, c1 = _xz * _yz - _xy * c, c2 = _xy * _yz - _xz * b, det = a * c0 + _xy * c1 + _xz * c2;
            if (det <= 1e-30) return null;
            return new((float)((c0 * rx + c1 * ry + c2 * rz) / det), (float)((c1 * rx + (a * c - _xz * _xz) * ry + (_xy * _xz - a * _yz) * rz) / det), (float)((c2 * rx + (_xy * _xz - a * _yz) * ry + (a * b - _xy * _xy) * rz) / det));
        }
    }
}
