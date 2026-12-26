using System.Numerics;

namespace BadRocks.Core;

/// <summary>Points and triangles, counter-clockwise from outside.</summary>
public sealed class Solid(List<Vector3> points, List<int> triangles)
{
    public List<Vector3> Points { get; } = points;
    public List<int> Triangles { get; } = triangles;
    /// <summary>For heaps: what each triangle belongs to.</summary>
    public Mark[]? Marks { get; init; }
    public int Count => Triangles.Count / 3;

    public Vector3 Cross(int t) => Vector3.Cross(Points[Triangles[t * 3 + 1]] - Points[Triangles[t * 3]], Points[Triangles[t * 3 + 2]] - Points[Triangles[t * 3]]);
    public Vector3 Centre(int t) => (Points[Triangles[t * 3]] + Points[Triangles[t * 3 + 1]] + Points[Triangles[t * 3 + 2]]) / 3;

    public double Volume()
    {
        double sum = 0;
        for (int t = 0; t < Triangles.Count; t += 3) sum += Vector3.Dot(Points[Triangles[t]], Vector3.Cross(Points[Triangles[t + 1]], Points[Triangles[t + 2]]));
        return sum / 6;
    }

    /// <summary>Splits it into the pieces that hang together and keeps the largest one: no floating crumbs, no bubbles inside.</summary>
    public Solid Largest()
    {
        var root = new int[Points.Count];
        for (int i = 0; i < root.Length; i++) root[i] = i;
        int Find(int i) { while (root[i] != i) i = root[i] = root[root[i]]; return i; }
        for (int t = 0; t < Triangles.Count; t += 3) { root[Find(Triangles[t])] = Find(Triangles[t + 1]); root[Find(Triangles[t + 1])] = Find(Triangles[t + 2]); }
        var sizes = new Dictionary<int, int>();
        for (int t = 0; t < Triangles.Count; t += 3) { int r = Find(Triangles[t]); sizes[r] = sizes.GetValueOrDefault(r) + 1; }
        if (sizes.Count <= 1) return this;
        int best = sizes.OrderByDescending(s => s.Value).ThenBy(s => s.Key).First().Key;
        var map = new Dictionary<int, int>();
        var points = new List<Vector3>();
        var triangles = new List<int>();
        for (int t = 0; t < Triangles.Count; t += 3)
        {
            if (Find(Triangles[t]) != best) continue;
            for (int k = 0; k < 3; k++)
            {
                int v = Triangles[t + k];
                if (!map.TryGetValue(v, out int to)) { map[v] = to = points.Count; points.Add(Points[v]); }
                triangles.Add(to);
            }
        }
        return new(points, triangles);
    }
}

/// <summary>
/// Turns a distance field into a closed surface: one point in every cell that the surface passes through, and a quad across every
/// edge of the grid that it crosses. Where the grid is too coarse to tell what is connected, the rock gives way to air, so that
/// every edge of the surface always has exactly two triangles.
/// </summary>
public static class SurfaceNets
{
    private const int Block = 8;
    private static readonly (int A, int B)[] Edges = [(0, 1), (2, 3), (4, 5), (6, 7), (0, 2), (1, 3), (4, 6), (5, 7), (0, 4), (1, 5), (2, 6), (3, 7)];
    private static readonly int[][] Faces = [[4, 6, 8, 10], [5, 7, 9, 11], [0, 2, 8, 9], [1, 3, 10, 11], [0, 1, 4, 5], [2, 3, 6, 7]];

    /// <param name="loose">How wrong the distances may be, apart from the usual rounding. Blocks of the grid farther from the surface are skipped.</param>
    /// <param name="openEnds">The surface ends at min.X and max.X in an open rim that lies exactly in these planes. The field must not change along x near them.</param>
    public static Solid Build(Func<Vector3, float> field, Vector3 min, Vector3 max, float cell, float loose, bool openEnds = false)
    {
        int Across(float size) => Math.Max(2, (int)MathF.Ceiling(size / cell));
        Vector3 origin, step;
        int nx, ny, nz;
        if (openEnds)
        {
            nx = Across(max.X - min.X) + 1;
            float wide = (max.X - min.X) / (nx - 1);
            (origin, step) = (min with { X = min.X - wide / 2 }, new(wide, cell, cell));
        }
        else { nx = Across(max.X - min.X); (origin, step) = (min, new(cell)); }
        (ny, nz) = (Across(max.Y - min.Y), Across(max.Z - min.Z));
        int sx = nx + 1, sy = ny + 1, sz = nz + 1, layer = sx * sy;
        var value = new float[layer * sz];
        Vector3 Node(int i, int j, int k) => origin + new Vector3(i, j, k) * step;

        float near = (step * Block / 2).Length() * 1.25f + loose;
        Parallel.For(0, (sz + Block - 1) / Block, Geo.Threads, bk =>
        {
            for (int bj = 0; bj < sy; bj += Block)
                for (int bi = 0; bi < sx; bi += Block)
                {
                    float centre = field(origin + (new Vector3(bi, bj, bk * Block) + new Vector3(Block / 2f)) * step);
                    bool skip = MathF.Abs(centre) > near;
                    for (int k = bk * Block; k < Math.Min(sz, (bk + 1) * Block); k++)
                        for (int j = bj; j < Math.Min(sy, bj + Block); j++)
                            for (int i = bi; i < Math.Min(sx, bi + Block); i++) value[k * layer + j * sx + i] = skip ? centre : field(Node(i, j, k));
                }
        });
        // Nothing may touch the edge of the grid, except at the open ends.
        for (int k = 0; k < sz; k++)
            for (int j = 0; j < sy; j++)
                for (int i = 0; i < sx; i++)
                    if (j == 0 || j == ny || k == 0 || k == nz || !openEnds && (i == 0 || i == nx)) { ref float v = ref value[k * layer + j * sx + i]; v = MathF.Max(v, cell * 0.25f); }
        Untangle(value, sx, sy, sz, cell * 0.02f);

        var points = new List<Vector3>();
        var slot = new int[nx * ny * nz];
        var corners = new List<int[]>(); // for every crossed cell the point that each of its 12 edges belongs to
        var parent = new int[12];
        Span<float> d = stackalloc float[8];
        for (int k = 0; k < nz; k++)
            for (int j = 0; j < ny; j++)
                for (int i = 0; i < nx; i++)
                {
                    int at = k * layer + j * sx + i, inside = 0;
                    for (int c = 0; c < 8; c++) { d[c] = value[at + (c & 1) + (c >> 1 & 1) * sx + (c >> 2) * layer]; if (d[c] < 0) inside++; }
                    if (inside is 0 or 8) continue;
                    for (int e = 0; e < 12; e++) parent[e] = d[Edges[e].A] < 0 != d[Edges[e].B] < 0 ? e : -1;
                    foreach (var face in Faces)
                    {
                        int first = -1;
                        foreach (int e in face)
                        {
                            if (parent[e] < 0) continue;
                            if (first < 0) { first = Find(parent, e); continue; }
                            int other = Find(parent, e);
                            if (other != first) parent[other] = first;
                        }
                    }
                    var of = new int[12];
                    Array.Fill(of, -1);
                    for (int e = 0; e < 12; e++)
                    {
                        if (parent[e] < 0 || of[e] >= 0) continue;
                        int group = Find(parent, e), count = 0;
                        var sum = Vector3.Zero;
                        for (int o = e; o < 12; o++)
                        {
                            if (parent[o] < 0 || Find(parent, o) != group) continue;
                            of[o] = points.Count;
                            var (a, b) = Edges[o];
                            float t = d[a] / (d[a] - d[b]);
                            sum += Vector3.Lerp(new(a & 1, a >> 1 & 1, a >> 2), new(b & 1, b >> 1 & 1, b >> 2), t);
                            count++;
                        }
                        var p = origin + (new Vector3(i, j, k) + sum / count) * step;
                        if (openEnds && i == 0) p.X = min.X;
                        if (openEnds && i == nx - 1) p.X = max.X;
                        points.Add(p);
                    }
                    corners.Add(of);
                    slot[(k * ny + j) * nx + i] = corners.Count;
                }

        var triangles = new List<int>();
        for (int k = 0; k < sz; k++)
            for (int j = 0; j < sy; j++)
                for (int i = 0; i < sx; i++)
                {
                    float v = value[k * layer + j * sx + i];
                    if (i < nx && j > 0 && k > 0 && j < ny && k < nz && v < 0 != value[k * layer + j * sx + i + 1] < 0) Quad(P(i, j - 1, k - 1, 3), P(i, j, k - 1, 2), P(i, j, k, 0), P(i, j - 1, k, 1), v < 0);
                    if (j < ny && i > 0 && k > 0 && i < nx && k < nz && v < 0 != value[k * layer + (j + 1) * sx + i] < 0) Quad(P(i - 1, j, k - 1, 7), P(i - 1, j, k, 5), P(i, j, k, 4), P(i, j, k - 1, 6), v < 0);
                    if (k < nz && i > 0 && j > 0 && i < nx && j < ny && v < 0 != value[(k + 1) * layer + j * sx + i] < 0) Quad(P(i - 1, j - 1, k, 11), P(i, j - 1, k, 10), P(i, j, k, 8), P(i - 1, j, k, 9), v < 0);
                }
        return new(points, triangles);

        int P(int i, int j, int k, int edge) => corners[slot[(k * ny + j) * nx + i] - 1][edge];
        void Quad(int a, int b, int c, int e, bool outward)
        {
            if (!outward) (b, e) = (e, b);
            if (Vector3.DistanceSquared(points[a], points[c]) <= Vector3.DistanceSquared(points[b], points[e])) triangles.AddRange([a, b, c, a, c, e]);
            else triangles.AddRange([a, b, e, b, c, e]);
        }
        static int Find(int[] parent, int i) { while (parent[i] != i) i = parent[i]; return i; }
    }

    /// <summary>Takes away corners until no side of a cell has rock at two opposite corners only.</summary>
    private static void Untangle(float[] value, int sx, int sy, int sz, float air)
    {
        int layer = sx * sy;
        (int U, int V)[] planes = [(1, sx), (1, layer), (sx, layer)];
        for (bool again = true; again;)
        {
            again = false;
            for (int k = 0; k < sz; k++)
                for (int j = 0; j < sy; j++)
                    for (int i = 0; i < sx; i++)
                    {
                        int at = k * layer + j * sx + i;
                        for (int f = 0; f < 3; f++)
                        {
                            if (f != 2 && i + 1 >= sx || f != 1 && j + 1 >= sy || f != 0 && k + 1 >= sz) continue;
                            var (u, v) = planes[f];
                            bool a = value[at] < 0, b = value[at + u] < 0, c = value[at + v] < 0, d = value[at + u + v] < 0;
                            if (a != d || b != c || a == b) continue;
                            int one = a ? at : at + u, two = a ? at + u + v : at + v;
                            value[value[one] > value[two] ? one : two] = air;
                            again = true;
                        }
                    }
        }
    }
}
