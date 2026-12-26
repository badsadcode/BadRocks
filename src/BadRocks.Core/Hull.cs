using System.Numerics;

namespace BadRocks.Core;

/// <summary>A simple convex body around a rock, for physics.</summary>
public static class Hull
{
    private const int Most = 32;

    /// <summary>A convex body around the points: first those farthest out in a few directions, then the one that sticks out most, again and again.</summary>
    public static Solid Around(IReadOnlyList<Vector3> points)
    {
        const int ways = 14;
        var far = new List<Vector3>();
        for (int i = 0; i < ways; i++)
        {
            float y = 1 - 2 * (i + 0.5f) / ways, a = i * 2.39996f, flat = MathF.Sqrt(1 - y * y);
            var way = new Vector3(flat * MathF.Cos(a), y, flat * MathF.Sin(a));
            var p = points.MaxBy(p => Vector3.Dot(p, way));
            if (!far.Contains(p)) far.Add(p);
        }
        float size = Vector3.Distance(points.Aggregate(Vector3.Min), points.Aggregate(Vector3.Max));
        while (true)
        {
            var hull = Of(far);
            Vector3 worst = default;
            float most = size * 0.01f;
            for (int t = 0; t < hull.Count; t++)
            {
                var n = Geo.Normal(hull.Cross(t));
                float at = Vector3.Dot(hull.Centre(t), n);
                foreach (var p in points) { float d = Vector3.Dot(p, n) - at; if (d > most) (most, worst) = (d, p); }
            }
            if (most <= size * 0.01f || far.Count >= Most || far.Contains(worst)) return hull;
            far.Add(worst);
        }
    }

    /// <summary>Adds one point after the other: faces that see it go, and new ones close the gap.</summary>
    public static Solid Of(List<Vector3> p)
    {
        int a = 0, b = Far(q => Vector3.DistanceSquared(q, p[a]));
        int c = Far(q => Vector3.Cross(q - p[a], p[b] - p[a]).LengthSquared());
        var n = Vector3.Normalize(Vector3.Cross(p[b] - p[a], p[c] - p[a]));
        int d = Far(q => MathF.Abs(Vector3.Dot(q - p[a], n)));
        if (Vector3.Dot(p[d] - p[a], n) > 0) (b, c) = (c, b);
        List<(int A, int B, int C)> faces = [(a, b, c), (a, d, b), (b, d, c), (c, d, a)];
        for (int i = 0; i < p.Count; i++)
        {
            if (i == a || i == b || i == c || i == d) continue;
            var seen = faces.Where(f => Above(f, p[i])).ToList();
            if (seen.Count == 0) continue;
            var rim = new HashSet<(int, int)>();
            foreach (var f in seen) foreach (var (x, y) in new[] { (f.A, f.B), (f.B, f.C), (f.C, f.A) }) if (!rim.Remove((y, x))) rim.Add((x, y));
            faces.RemoveAll(seen.Contains);
            foreach (var (x, y) in rim) faces.Add((x, y, i));
        }
        var map = new Dictionary<int, int>();
        var used = new List<Vector3>();
        var triangles = new List<int>();
        foreach (var f in faces) foreach (int v in new[] { f.A, f.B, f.C }) { if (!map.TryGetValue(v, out int to)) { map[v] = to = used.Count; used.Add(p[v]); } triangles.Add(to); }
        return new(used, triangles);

        int Far(Func<Vector3, float> how) => Enumerable.Range(0, p.Count).MaxBy(i => how(p[i]));
        bool Above((int A, int B, int C) f, Vector3 q)
        {
            // In double precision and without a tolerance: "nearly above" would tear the surface open where faces are almost in one plane.
            var (o, b, c) = (p[f.A], p[f.B], p[f.C]);
            double bx = (double)b.X - o.X, by = (double)b.Y - o.Y, bz = (double)b.Z - o.Z, cx = (double)c.X - o.X, cy = (double)c.Y - o.Y, cz = (double)c.Z - o.Z;
            return (by * cz - bz * cy) * ((double)q.X - o.X) + (bz * cx - bx * cz) * ((double)q.Y - o.Y) + (bx * cy - by * cx) * ((double)q.Z - o.Z) > 0;
        }
    }
}
