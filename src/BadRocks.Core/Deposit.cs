using System.Numerics;

namespace BadRocks.Core;

/// <summary>
/// A body of ore that comes apart in chunks. Points are spread inside it and in a shell around it, and every place belongs to the point
/// nearest to it (a Voronoi diagram). The chunks are the regions of the inner points. Two chunks meet in exactly one face, which both of
/// them use, so there are neither gaps nor overlaps, and what is left when all chunks are together is one closed surface.
/// </summary>
public sealed class Deposit
{
    /// <param name="Chunk">Whose face it is.</param>
    /// <param name="Beyond">The chunk on its other side, or -1 in the open.</param>
    /// <param name="Triangles">Corners in <see cref="Points"/>, seen from outside the chunk.</param>
    private sealed record Face(int Chunk, int Beyond, List<int> Ring, List<int> Triangles);

    private List<Vector3> _points = [];
    private readonly List<Face> _faces = [];

    public int Count { get; private set; }
    /// <summary>The surface of the untouched deposit.</summary>
    public Solid Whole { get; private set; } = null!;
    /// <summary>To which chunk each triangle of <see cref="Whole"/> belongs.</summary>
    public int[] Owner { get; private set; } = [];

    /// <param name="random">Decides where the points lie.</param>
    /// <param name="radius">How far the body reaches from its middle in a direction, for a body that is a unit ball stretched to <paramref name="half"/>.</param>
    /// <param name="chunk">Usual size of a chunk.</param>
    /// <param name="rough">How much farther some chunks stand out than others, as a share of a chunk.</param>
    /// <param name="crack">How far the borders between chunks lie below the surface, as a share of a chunk.</param>
    /// <param name="most">Triangles of the untouched surface. Chunks get larger if there would be more.</param>
    public static Deposit Of(Func<int, Rng> random, Vector3 half, Func<Vector3, float> radius, float chunk, float rough, float crack, float bulge, int most)
    {
        // A square as wide as a chunk takes about eight triangles of surface. There is no use in trying much smaller ones than the budget allows.
        chunk = MathF.Max(chunk, MathF.Sqrt(8 * 4.19f * (half.X * half.Y + half.Y * half.Z + half.Z * half.X) / most));
        // Nearly every try is good. A bad one has a sliver so thin that it falls flat when short edges go.
        for (int attempt = 0; attempt < 60; attempt++)
        {
            foreach (float weld in new[] { 0.2f, 0.1f, 0.03f })
            {
                var d = new Deposit();
                if (!d.Split(random(attempt), half, radius, chunk, rough, weld)) continue;
                if (d.Plain() > most) { chunk *= 1.12f; break; }
                d.Fit(half);
                d.Refine(chunk, crack, bulge, most);
                d.Fit(half);
                d.Collect();
                if (d.Sound()) return d;
            }
        }
        throw new ArgumentException("This deposit cannot be split into chunks with these settings.");
    }

    // ---------------------------------------------------------------- regions

    private bool Split(Rng random, Vector3 half, Func<Vector3, float> radius, float chunk, float rough, float weld)
    {
        chunk = MathF.Min(chunk, MathF.Min(half.X, MathF.Min(half.Y, half.Z)) * 1.1f);
        // How far a place is inside, in metres, along the line from the middle.
        float Inside(Vector3 p) { var unit = p / half; float far = unit.Length(); return far < 1e-4f ? p.Length() + chunk : p.Length() * (radius(unit / far) / far - 1); }
        float volume = 4.19f * half.X * half.Y * half.Z * MathF.Pow(radius(Vector3.UnitX), 3);
        int inner = Math.Max(5, (int)(volume / (chunk * chunk * chunk * 0.85f)));

        // Each new point is the one of many that is farthest from all others.
        var sites = new List<Vector3>();
        Vector3 reach = half * 1.6f + new Vector3(chunk);
        Vector3 Any() => new(random.Around(reach.X), random.Around(reach.Y), random.Around(reach.Z));
        void Spread(int count, Func<Vector3?> candidate, float least)
        {
            for (int i = 0; i < count; i++)
            {
                Vector3 best = default;
                float far = -1;
                for (int k = 0; k < 24; k++)
                {
                    if (candidate() is not { } p) continue;
                    float near = sites.Count == 0 ? float.MaxValue : sites.Min(s => Vector3.DistanceSquared(s, p));
                    if (near > far) (far, best) = (near, p);
                }
                if (far < least * least) return;
                sites.Add(best);
            }
        }
        Vector3? Within() { for (int k = 0; k < 60; k++) { var p = Any(); if (Inside(p) > chunk * 0.8f) return p; } return null; }
        Vector3 Way() => Vector3.Normalize(new Vector3(random.Around(1), random.Around(1), random.Around(1)) + new Vector3(1e-4f));
        Vector3 On(Vector3 way) => way * half * radius(way);
        Vector3 Outward(Vector3 way)
        {
            Vector3 one = Vector3.Normalize(Vector3.Cross(way, MathF.Abs(way.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX)), two = Vector3.Cross(way, one);
            const float step = 0.08f;
            return Geo.Normal(Vector3.Cross(On(Vector3.Normalize(way + one * step)) - On(Vector3.Normalize(way - one * step)), On(Vector3.Normalize(way + two * step)) - On(Vector3.Normalize(way - two * step))));
        }
        // A layer of points just under the surface, each with its mirror image outside: halfway between them runs the surface.
        var under = new Dictionary<Vector3, Vector3>();
        Spread(2000, () => { var way = Way(); var p = On(way) - Outward(way) * chunk * 0.42f; if (Inside(p) < chunk * 0.2f) return null; under[p] = way; return p; }, chunk * 0.86f);
        var outer = sites.Select(s => s + Outward(under[s]) * chunk * (0.84f + random.Around(rough))).ToList();
        Spread(inner, () => Within(), chunk * 0.8f);
        Count = sites.Count;
        if (Count < 3) return false;
        sites.AddRange(outer);
        // Where there is still room outside, so that no region is open.
        Spread(4000, () => { var way = Way(); return On(way) + Outward(way) * chunk * random.Between(0.45f, 0.7f); }, chunk * 0.95f);

        // Three faces that meet at a blunt angle would come to a point far out, like a horn. Another point outside cuts it off.
        List<Vector3> at;
        List<(int Chunk, int Beyond, List<int> Ring)> rings;
        for (int round = 0; ; round++)
        {
            if (Rings(sites, reach.Length() * 3) is not { } made) return false;
            (at, rings) = made;
            var horns = rings.Where(f => f.Beyond < 0).SelectMany(f => f.Ring).Distinct().Select(c => at[c]).Where(p => Inside(p) < -chunk * 0.16f).OrderBy(Inside).ToList();
            int before = sites.Count;
            foreach (var p in horns)
            {
                var way = Vector3.Normalize(p / half);
                var cut = On(way) + Outward(way) * chunk * 0.45f;
                if (sites.Min(s => Vector3.DistanceSquared(s, cut)) > chunk * chunk * 0.12f) sites.Add(cut);
            }
            if (round > 8 || sites.Count == before) break;
        }
        // Points that nearly touch become one, everywhere at once, so that whatever shared them still does.
        var root = Enumerable.Range(0, at.Count).ToArray();
        int Find(int i) { while (root[i] != i) i = root[i] = root[root[i]]; return i; }
        foreach (var (_, _, ring) in rings)
            for (int k = 0; k < ring.Count; k++) { int a = Find(ring[k]), b = Find(ring[(k + 1) % ring.Count]); if (a != b && Vector3.Distance(at[a], at[b]) < chunk * weld) { root[b] = a; at[a] = (at[a] + at[b]) / 2; } }
        _points = at;
        foreach (var (own, beyond, ring) in rings)
        {
            var kept = new List<int>();
            foreach (int c in ring.Select(Find)) if (kept.Count == 0 || kept[^1] != c) kept.Add(c);
            while (kept.Count > 1 && kept[0] == kept[^1]) kept.RemoveAt(kept.Count - 1);
            if (kept.Count < 3) continue;
            if (kept.Distinct().Count() != kept.Count) return false;
            _faces.Add(new(own, beyond, kept, []));
        }
        return true;
    }

    /// <summary>All faces of the chunks as rings of corners. Null if a region is open.</summary>
    private (List<Vector3> At, List<(int Chunk, int Beyond, List<int> Ring)> Rings)? Rings(List<Vector3> sites, float far)
    {
        var corners = new Dictionary<(int, int, int, int), int>();
        var at = new List<Vector3>();
        var rings = new List<(int Chunk, int Beyond, List<int> Ring)>();
        for (int i = 0; i < Count; i++)
        {
            if (Region(sites, i, far) is not { } region) return null;
            foreach (var (other, ring) in region)
            {
                if (other < i) continue; // the neighbour made this one
                var points = new List<int>();
                for (int k = 0; k < ring.Count; k++)
                {
                    int[] four = [i, other, ring[(k + ring.Count - 1) % ring.Count], ring[k]];
                    Array.Sort(four);
                    var key = (four[0], four[1], four[2], four[3]);
                    if (!corners.TryGetValue(key, out int c)) { if (Centre(sites[four[0]], sites[four[1]], sites[four[2]], sites[four[3]]) is not { } p) return null; corners[key] = c = at.Count; at.Add(p); }
                    points.Add(c);
                }
                rings.Add((i, other < Count ? other : -1, points));
            }
        }
        return (at, rings);
    }

    /// <summary>The region of one point: for every neighbour the ring of the faces that its face touches, in order. Null if the region is open.</summary>
    private static Dictionary<int, List<int>>? Region(List<Vector3> sites, int i, double far)
    {
        // Every face is a ring of corners, each with the face that lies beyond the edge starting there. It begins as a box.
        var faces = new Dictionary<int, List<(Double3 At, int Next)>>();
        for (int axis = 0; axis < 3; axis++)
            foreach (int sign in new[] { 1, -1 })
            {
                int u = (axis + 1) % 3, v = (axis + 2) % 3;
                var ring = new List<(Double3, int)>();
                foreach (var (a, b, nextAxis, nextSign) in new[] { (1, -1, u, 1), (1, 1, v, 1), (-1, 1, u, -1), (-1, -1, v, -1) })
                {
                    Span<double> p = [0, 0, 0];
                    (p[axis], p[u], p[v]) = (sign * far, a * far, b * far);
                    ring.Add((new(p[0], p[1], p[2]), Wall(nextAxis, nextSign)));
                }
                if (sign < 0) { var turned = new List<(Double3, int)>(); for (int k = 3; k >= 0; k--) turned.Add((ring[k].Item1, ring[(k + 3) % 4].Item2)); ring = turned; }
                faces[Wall(axis, sign)] = ring;
            }
        var here = sites[i];
        foreach (int j in Enumerable.Range(0, sites.Count).Where(j => j != i).OrderBy(j => Vector3.DistanceSquared(sites[j], here)))
        {
            Double3 n = new(sites[j].X - (double)here.X, sites[j].Y - (double)here.Y, sites[j].Z - (double)here.Z);
            double w = n.Dot(n) / 2;
            if (faces.Values.All(ring => ring.All(c => c.At.Dot(n) < w))) { if (n.Dot(n) > 4 * faces.Values.Max(ring => ring.Max(c => c.At.Dot(c.At)))) break; continue; }
            var cut = new Dictionary<int, (Double3 At, int Next)>();
            foreach (var (id, ring) in faces.ToList())
            {
                var kept = new List<(Double3, int)>();
                Double3 start = default;
                int next = int.MinValue;
                for (int k = 0; k < ring.Count; k++)
                {
                    var (p, beyond) = ring[k];
                    var q = ring[(k + 1) % ring.Count].At;
                    double dp = p.Dot(n) - w, dq = q.Dot(n) - w;
                    if (dp < 0) kept.Add((p, beyond));
                    if (dp < 0 == dq < 0) continue;
                    var c = p + (q - p) * (dp / (dp - dq));
                    if (dp < 0) { kept.Add((c, j)); next = beyond; }
                    else { kept.Add((c, beyond)); start = c; }
                }
                if (kept.Count < 3) { faces.Remove(id); continue; }
                faces[id] = kept;
                if (next != int.MinValue) cut[id] = (start, next);
            }
            // The new face runs along all the cuts, the other way round.
            if (cut.Count < 3) return null;
            var made = new List<(Double3, int)>();
            int first = cut.Keys.First(), on = first;
            do { if (!cut.TryGetValue(on, out var c) || made.Count > cut.Count) return null; made.Add((c.At, on)); on = c.Next; } while (on != first);
            faces[j] = made;
        }
        if (faces.Keys.Any(k => k < 0)) return null;
        return faces.ToDictionary(f => f.Key, f => f.Value.Select(c => c.Next).ToList());

        static int Wall(int axis, int sign) => -1 - axis * 2 - (sign > 0 ? 0 : 1);
    }

    private readonly record struct Double3(double X, double Y, double Z)
    {
        public double Dot(Double3 o) => X * o.X + Y * o.Y + Z * o.Z;
        public static Double3 operator +(Double3 a, Double3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Double3 operator -(Double3 a, Double3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static Double3 operator *(Double3 a, double t) => new(a.X * t, a.Y * t, a.Z * t);
        public Double3 Cross(Double3 o) => new(Y * o.Z - Z * o.Y, Z * o.X - X * o.Z, X * o.Y - Y * o.X);
    }

    /// <summary>The place that is equally far from four points.</summary>
    private static Vector3? Centre(Vector3 o, Vector3 a, Vector3 b, Vector3 c)
    {
        static Double3 From(Vector3 p, Vector3 o) => new(p.X - (double)o.X, p.Y - (double)o.Y, p.Z - (double)o.Z);
        Double3 u = From(a, o), v = From(b, o), w = From(c, o), vw = v.Cross(w);
        double d = 2 * u.Dot(vw);
        if (Math.Abs(d) < 1e-9) return null;
        var p = (vw * u.Dot(u) + w.Cross(u) * v.Dot(v) + u.Cross(v) * w.Dot(w)) * (1 / d);
        return o + new Vector3((float)p.X, (float)p.Y, (float)p.Z);
    }

    // ---------------------------------------------------------------- surface

    /// <summary>Triangles of the surface if every face is flat.</summary>
    private int Plain() => _faces.Where(f => f.Beyond < 0).Sum(f => f.Ring.Count - 2);

    /// <summary>Scales it to its box. Straight maps keep convex chunks convex.</summary>
    private void Fit(Vector3 half)
    {
        var used = _faces.SelectMany(f => f.Ring.Concat(f.Triangles)).Distinct().ToList();
        Vector3 min = used.Select(i => _points[i]).Aggregate(Vector3.Min), max = used.Select(i => _points[i]).Aggregate(Vector3.Max), by = half * 2 / (max - min), middle = (min + max) / 2;
        for (int i = 0; i < _points.Count; i++) _points[i] = (_points[i] - middle) * by;
    }

    /// <summary>Lets the borders between chunks sink in and the largest faces swell a little, as far as the triangles go.</summary>
    private void Refine(float chunk, float crack, float bulge, int most)
    {
        var outward = new Vector3[_points.Count];
        var owners = new HashSet<int>?[_points.Count];
        Vector3 Normal(List<int> ring) { var sum = Vector3.Zero; for (int k = 0; k < ring.Count; k++) sum += Vector3.Cross(_points[ring[k]], _points[ring[(k + 1) % ring.Count]]); return sum / 2; }
        var open = _faces.Where(f => f.Beyond < 0).ToList();
        foreach (var f in open) { var n = Normal(f.Ring); foreach (int c in f.Ring) { outward[c] += n; (owners[c] ??= []).Add(f.Chunk); } }
        for (int c = 0; c < outward.Length; c++) if (owners[c] is { Count: > 1 } meet) _points[c] -= Geo.Normal(outward[c]) * chunk * crack * (meet.Count > 2 ? 1.25f : 1);

        int left = most - Plain();
        var swollen = new HashSet<Face>();
        foreach (var f in open.OrderByDescending(f => Normal(f.Ring).Length())) if (left >= f.Ring.Count * 2 && Normal(f.Ring).Length() > chunk * chunk * 0.12f) { swollen.Add(f); left -= f.Ring.Count * 2; }
        foreach (var f in _faces)
        {
            if (!swollen.Contains(f)) { Fan(f.Ring, f.Triangles); continue; }
            // A smaller ring inside, moved out a little.
            var middle = f.Ring.Aggregate(Vector3.Zero, (a, c) => a + _points[c]) / f.Ring.Count;
            var up = Geo.Normal(Normal(f.Ring)) * chunk * bulge;
            var ring = new List<int>();
            foreach (int c in f.Ring) { ring.Add(_points.Count); _points.Add(Vector3.Lerp(_points[c], middle, 0.26f + 0.12f * Noise.Random(c, f.Chunk, 3, 1)) + up); }
            for (int k = 0; k < ring.Count; k++)
            {
                int a = f.Ring[k], b = f.Ring[(k + 1) % ring.Count], c = ring[(k + 1) % ring.Count], d = ring[k];
                f.Triangles.AddRange(Vector3.DistanceSquared(_points[a], _points[c]) < Vector3.DistanceSquared(_points[b], _points[d]) ? [a, b, c, a, c, d] : [a, b, d, b, c, d]);
            }
            Fan(ring, f.Triangles);
        }
    }

    /// <summary>Fills a ring from the corner that gives the best triangles.</summary>
    private void Fan(List<int> ring, List<int> into)
    {
        int n = ring.Count;
        float Worst(int from) => Enumerable.Range(1, n - 2).Min(k => { Vector3 a = _points[ring[from]], b = _points[ring[(from + k) % n]], c = _points[ring[(from + k + 1) % n]]; return Vector3.Cross(b - a, c - a).Length() / (Vector3.DistanceSquared(a, b) + Vector3.DistanceSquared(b, c) + Vector3.DistanceSquared(c, a) + 1e-9f); });
        int best = Enumerable.Range(0, n).MaxBy(Worst);
        for (int k = 1; k < n - 1; k++) into.AddRange([ring[best], ring[(best + k) % n], ring[(best + k + 1) % n]]);
    }

    private void Collect()
    {
        var owner = new List<int>();
        Whole = Packed(_faces.Where(f => f.Beyond < 0).SelectMany(f => { owner.AddRange(Enumerable.Repeat(f.Chunk, f.Triangles.Count / 3)); return f.Triangles; }));
        Owner = [.. owner];
    }

    private Solid Packed(IEnumerable<int> corners)
    {
        var map = new Dictionary<int, int>();
        var points = new List<Vector3>();
        var triangles = new List<int>();
        foreach (int c in corners) { if (!map.TryGetValue(c, out int to)) { map[c] = to = points.Count; points.Add(_points[c]); } triangles.Add(to); }
        return new(points, triangles);
    }

    /// <summary>One chunk as a closed surface: first its triangles in the open, then those where it broke off.</summary>
    public (Solid Solid, int Open) Chunk(int chunk)
    {
        var open = _faces.Where(f => f.Chunk == chunk && f.Beyond < 0).SelectMany(f => f.Triangles).ToList();
        var own = _faces.Where(f => f.Chunk == chunk && f.Beyond >= 0).SelectMany(f => f.Triangles);
        var others = _faces.Where(f => f.Beyond == chunk).SelectMany(f => Enumerable.Range(0, f.Triangles.Count / 3).SelectMany(t => new[] { f.Triangles[t * 3], f.Triangles[t * 3 + 2], f.Triangles[t * 3 + 1] }));
        return (Packed(open.Concat(own).Concat(others)), open.Count / 3);
    }

    /// <summary>The chunks that a chunk shares a face with.</summary>
    public int[] Touches(int chunk) => [.. _faces.Where(f => f.Chunk == chunk && f.Beyond >= 0).Select(f => f.Beyond).Concat(_faces.Where(f => f.Beyond == chunk).Select(f => f.Chunk)).Distinct().Order()];

    public void Move(Vector3 by) { for (int i = 0; i < _points.Count; i++) _points[i] += by; Collect(); }

    private bool Sound()
    {
        if (Whole.Largest().Count != Whole.Count || !Closed(Whole)) return false;
        for (int i = 0; i < Count; i++) if (!Closed(Chunk(i).Solid)) return false;
        return true;

        static bool Closed(Solid s)
        {
            var edges = new HashSet<(int, int)>();
            for (int t = 0; t < s.Triangles.Count; t++) if (!edges.Add((s.Triangles[t], s.Triangles[t % 3 == 2 ? t - 2 : t + 1]))) return false;
            return s.Count >= 4 && edges.All(e => edges.Contains((e.Item2, e.Item1))) && s.Volume() > 0;
        }
    }
}
