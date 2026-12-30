using System.Numerics;

namespace BadRocks.Core;

/// <summary>What is special about a triangle of a heap: its stone, whether it is one of the narrow faces along an edge, and whether nobody can see it.</summary>
public readonly record struct Mark(int Stone, bool Edge, bool Hidden);

/// <summary>One stone of a heap, as closed surfaces from fine to coarse. Each coarser one uses points of the finer one, so it lies inside it.</summary>
public sealed class Stone
{
    public List<Solid> Levels { get; private set; } = [];
    private List<bool[]> _edges = [];
    private readonly Dictionary<int, Vector4[]> _planes = [];

    /// <summary>Brightness against the others.</summary>
    public float Tone { get; init; } = 1;
    /// <summary>A crystal, with a material of its own.</summary>
    public bool Mineral { get; init; }
    /// <summary>The ground of a heap: gravel and earth.</summary>
    public bool Soil { get; init; }
    /// <summary>Stays in the farthest level too.</summary>
    public bool Keep { get; init; }
    /// <summary>Stands in the ground and needs a foot that a slope does not uncover.</summary>
    public bool Foot { get; init; }
    /// <summary>Rolled until it has no edges left, so it is shaded smooth.</summary>
    public bool Round { get; init; }
    /// <summary>Only convex stones can hide what is inside them.</summary>
    public bool Convex { get; init; } = true;

    public Vector3 Centre { get; private set; }
    public float Radius { get; private set; }
    /// <summary>What decides when it is left out: about half its thickness.</summary>
    public float Size { get; private set; }

    public bool[] EdgesOf(int level) => _edges[level];

    /// <summary>A stone between planes, each a normal and its distance from the middle. <paramref name="bevel"/> is how much of its edges is worn off.</summary>
    public Stone Cut(IReadOnlyList<Vector4> planes, float bevel)
    {
        var corners = Corners(planes);
        if (corners.Count < 4) throw new InvalidOperationException("These planes do not enclose a stone.");
        var plain = corners.Select(c => c.At).ToList();
        if (bevel > 0)
        {
            // Every corner becomes one point on each of its faces, moved away from the edges.
            var worn = new List<Vector3>();
            foreach (var (_, a, b, c) in corners)
                foreach (var (i, j, k) in new[] { (a, b, c), (b, c, a), (c, a, b) })
                    if (Meet(planes[i], planes[j] with { W = planes[j].W - bevel }, planes[k] with { W = planes[k].W - bevel }) is { } p && planes.All(q => Vector3.Dot(p, Way(q)) <= q.W + 1e-4f)) worn.Add(p);
            if (worn.Count > 6)
            {
                var fine = Closed(worn);
                Levels.Add(fine);
                _edges.Add([.. Enumerable.Range(0, fine.Count).Select(t => { var n = Geo.Normal(fine.Cross(t)); return planes.All(q => Vector3.Dot(Way(q), n) < 0.996f); })]);
            }
        }
        return Coarser(plain);
    }

    /// <summary>A convex stone around some points.</summary>
    public Stone Around(List<Vector3> points) => Coarser(points);

    /// <summary>A stone of any shape, with its coarser versions.</summary>
    public Stone From(params Solid[] levels) { foreach (var l in levels) Add(l); Measure(); return this; }

    /// <summary>Which triangles of a level are lined with crystals, for a stone that is only partly one.</summary>
    public Func<Solid, int, bool>? Lined { get; init; }

    private Stone Coarser(List<Vector3> points)
    {
        Add(Closed(points));
        foreach (int count in new[] { 20, 8 }) if (Levels[^1].Points.Count > count * 1.25f) Add(Closed(Spread(Levels[^1].Points, count)));
        Measure();
        return this;
    }

    private void Add(Solid s) { Levels.Add(s); _edges.Add(new bool[s.Count]); }

    private void Measure()
    {
        var points = Levels[0].Points;
        Vector3 min = points.Aggregate(Vector3.Min), max = points.Aggregate(Vector3.Max);
        Centre = (min + max) / 2;
        Radius = points.Max(p => Vector3.Distance(p, Centre));
        Size = MathF.Cbrt((float)Math.Max(Levels[0].Volume(), 1e-12)) / 2;
        _planes.Clear();
    }

    /// <summary>Moves all points. A stone stays convex if this is a straight map.</summary>
    public Stone Moved(Func<Vector3, Vector3> to)
    {
        Levels = [.. Levels.Select(l => new Solid([.. l.Points.Select(to)], l.Triangles))];
        Measure();
        return this;
    }

    public Stone Moved(Vector3 by) => Moved(p => p + by);
    public Stone Turned(Quaternion by) => Moved(p => Vector3.Transform(p, by));

    /// <summary>Pulls what is below the ground down to a depth.</summary>
    /// <param name="within">Half the width and depth of the heap: a leaning stone does not come out farther below the ground.</param>
    public Stone Rooted(float deep, Vector2 within)
    {
        if (Levels[0].Points.All(p => p.Y >= 0)) return this;
        var (levels, edges) = (Levels, _edges);
        (Levels, _edges) = ([], []);
        var middle = Centre;
        for (int i = 0; i < levels.Count; i++)
        {
            var points = levels[i].Points.Select(p => p.Y >= 0 ? p : new Vector3(Math.Clamp(Geo.Lerp(middle.X, p.X, 0.97f), -within.X, within.X), MathF.Min(p.Y, -deep), Math.Clamp(Geo.Lerp(middle.Z, p.Z, 0.97f), -within.Y, within.Y))).ToList();
            // Stones lie on a bed, so above the ground it has to stay as it was.
            if (Soil) points.AddRange(levels[i].Points.Where(p => p.Y < 0));
            var solid = Closed(points);
            // Which faces were edges is known by the way they look.
            var old = Enumerable.Range(0, levels[i].Count).Where(t => edges[i][t]).Select(t => Geo.Normal(levels[i].Cross(t))).ToList();
            var flat = Enumerable.Range(0, levels[i].Count).Where(t => !edges[i][t]).Select(t => Geo.Normal(levels[i].Cross(t))).ToList();
            Levels.Add(solid);
            _edges.Add([.. Enumerable.Range(0, solid.Count).Select(t => { var n = Geo.Normal(solid.Cross(t)); return old.Any(o => Vector3.Dot(o, n) > 0.999f) && flat.All(o => Vector3.Dot(o, n) < 0.999f); })]);
        }
        Measure();
        return this;
    }

    private static Vector3 Way(Vector4 p) => new(p.X, p.Y, p.Z);

    public Vector4[] Planes(int level)
    {
        if (_planes.TryGetValue(level, out var known)) return known;
        var s = Levels[level];
        return _planes[level] = [.. Enumerable.Range(0, s.Count).Select(t => { var n = Geo.Normal(s.Cross(t)); return new Vector4(n, Vector3.Dot(n, s.Points[s.Triangles[t * 3]])); }).Distinct()];
    }

    /// <summary>Where a vertical line enters and leaves the stone.</summary>
    public (float Low, float High)? Along(float x, float z)
    {
        float low = float.MinValue, high = float.MaxValue;
        // A hollow stone counts as what is around it: its coarsest level.
        foreach (var p in Planes(Convex ? Math.Min(1, Levels.Count - 1) : Levels.Count - 1))
        {
            float rest = p.W - p.X * x - p.Z * z;
            if (MathF.Abs(p.Y) < 1e-5f) { if (rest < 0) return null; }
            else if (p.Y > 0) high = MathF.Min(high, rest / p.Y);
            else low = MathF.Max(low, rest / p.Y);
        }
        return low < high ? (low, high) : null;
    }

    /// <summary>The place where three planes meet.</summary>
    private static Vector3? Meet(Vector4 a, Vector4 b, Vector4 c)
    {
        Vector3 na = Way(a), nb = Way(b), nc = Way(c), bc = Vector3.Cross(nb, nc);
        float d = Vector3.Dot(na, bc);
        return MathF.Abs(d) < 1e-3f ? null : (bc * a.W + Vector3.Cross(nc, na) * b.W + Vector3.Cross(na, nb) * c.W) / d;
    }

    private static List<(Vector3 At, int A, int B, int C)> Corners(IReadOnlyList<Vector4> planes)
    {
        var found = new List<(Vector3, int, int, int)>();
        float size = planes.Max(p => MathF.Abs(p.W));
        for (int a = 0; a < planes.Count; a++)
            for (int b = a + 1; b < planes.Count; b++)
                for (int c = b + 1; c < planes.Count; c++)
                    if (Meet(planes[a], planes[b], planes[c]) is { } p && planes.All(q => Vector3.Dot(p, Way(q)) <= q.W + size * 1e-4f)) found.Add((p, a, b, c));
        return found;
    }

    /// <summary>The convex surface around points. They are shaken a little first, because four in one plane leave open what the surface is.</summary>
    private static Solid Closed(List<Vector3> points)
    {
        float size = Vector3.Distance(points.Aggregate(Vector3.Min), points.Aggregate(Vector3.Max));
        var kept = new List<Vector3>();
        foreach (var p in points) if (kept.All(k => Vector3.DistanceSquared(k, p) > size * size * 4e-6f)) kept.Add(p);
        var random = new Rng((ulong)kept.Count);
        for (int i = 0; i < kept.Count; i++) kept[i] += new Vector3(random.Around(1), random.Around(1), random.Around(1)) * size * 4e-4f;
        return Hull.Of(kept);
    }

    /// <summary>A few points that are far from each other.</summary>
    private static List<Vector3> Spread(List<Vector3> from, int count)
    {
        var middle = from.Aggregate((a, b) => a + b) / from.Count;
        var chosen = new List<Vector3> { from.MaxBy(p => Vector3.DistanceSquared(p, middle)) };
        while (chosen.Count < Math.Min(count, from.Count)) chosen.Add(from.MaxBy(p => chosen.Min(c => Vector3.DistanceSquared(c, p))));
        return chosen;
    }
}

/// <summary>
/// Many stones as one rock. For a level with fewer triangles small stones go and large ones become simpler. What is inside another stone
/// or in the ground is marked, because it need not be drawn.
/// </summary>
public sealed class Heap(RockRecipe recipe, float sharpest = 0)
{
    public List<Stone> Stones { get; } = [];

    public Stone Add(Stone s) { Stones.Add(s); return s; }

    /// <summary>Lets a stone fall straight down until it touches the ground or another stone, and then a little farther.</summary>
    /// <param name="onto">What it can land on: everything if this is null.</param>
    public Stone Drop(Stone s, float sink, bool ground = true, Func<Stone, bool>? onto = null)
    {
        const int across = 15;
        var points = s.Levels[0].Points;
        Vector3 min = points.Aggregate(Vector3.Min), max = points.Aggregate(Vector3.Max);
        float fall = ground ? min.Y : float.MaxValue;
        var near = Stones.Where(o => o.Convex && onto?.Invoke(o) != false && MathF.Abs(o.Centre.X - s.Centre.X) < o.Radius + s.Radius && MathF.Abs(o.Centre.Z - s.Centre.Z) < o.Radius + s.Radius).ToList();
        for (int i = 0; i < across; i++)
            for (int k = 0; k < across; k++)
            {
                float x = Geo.Lerp(min.X, max.X, (i + 0.5f) / across), z = Geo.Lerp(min.Z, max.Z, (k + 0.5f) / across);
                if (s.Along(x, z) is not { } own) continue;
                foreach (var o in near) if (o.Along(x, z) is { } other) fall = MathF.Min(fall, own.Low - other.High);
            }
        if (fall < float.MaxValue) s.Moved(new Vector3(0, -fall - sink, 0));
        return Add(s);
    }

    /// <summary>Gives the heap the size that was asked for, and its lowest stones their feet.</summary>
    public Heap Fit()
    {
        var r = recipe;
        // The edge of a bed lies just below the ground, but it is as wide as the heap.
        var all = Stones.SelectMany(s => s.Levels[0].Points.Where(p => s.Soil || p.Y >= 0)).ToList();
        Vector3 min = all.Aggregate(Vector3.Min), max = all.Aggregate(Vector3.Max), middle = (min + max) / 2;
        var by = new Vector3(r.Width, r.Height, r.Depth) / Vector3.Max(max - min with { Y = 0 }, new(1e-4f));
        foreach (var s in Stones)
        {
            s.Moved(p => (p - middle with { Y = 0 }) * by);
            if (s.Foot) s.Rooted(Slope(new Vector2(s.Centre.X, s.Centre.Z).Length() + s.Radius) + s.Size * 0.15f, new Vector2(r.Width, r.Depth) / 2);
        }
        return this;
    }

    private float Slope(float far) => far * MathF.Tan(Geo.Radians(recipe.Slope));

    /// <summary>The heap with no more than a number of visible triangles, or with all there is.</summary>
    public Solid At(int budget)
    {
        if (budget == int.MaxValue) return Build(0);
        float low = 0, high = Stones.Max(s => s.Size) * 4;
        Solid? best = null;
        for (int i = 0; i < 12; i++)
        {
            float middle = (low + high) / 2;
            var solid = Build(middle);
            if (solid.Marks!.Count(m => !m.Hidden) <= budget) (best, high) = (solid, middle); else low = middle;
        }
        return best ?? Build(high);
    }

    /// <param name="grain">Smaller stones than this are left out.</param>
    private Solid Build(float grain)
    {
        var chosen = new List<(int Stone, int Level)>();
        int largest = Enumerable.Range(0, Stones.Count).MaxBy(i => Stones[i].Size);
        for (int i = 0; i < Stones.Count; i++)
        {
            var s = Stones[i];
            float share = grain <= 0 ? float.MaxValue : s.Size / grain;
            if (share < 1 && !s.Keep && i != largest) continue;
            int last = s.Levels.Count - 1, back = share < 2.2f ? 0 : share < 5 ? 1 : 2;
            int level = share > 1e6f ? 0 : Math.Max(0, last - back);
            // Flat-shaded rocks need no narrow faces along their edges.
            if (level == 0 && sharpest > 0 && last > 0) level = 1;
            chosen.Add((i, level));
        }
        var points = new List<Vector3>();
        var triangles = new List<int>();
        var marks = new List<Mark>();
        foreach (var (i, level) in chosen)
        {
            var s = Stones[i];
            var solid = s.Levels[level];
            int first = points.Count;
            var around = chosen.Where(o => o.Stone != i && Stones[o.Stone].Convex && Vector3.Distance(Stones[o.Stone].Centre, s.Centre) < Stones[o.Stone].Radius + s.Radius).Select(o => Stones[o.Stone].Planes(o.Level)).ToList();
            points.AddRange(solid.Points);
            for (int t = 0; t < solid.Count; t++)
            {
                Vector3 a = solid.Points[solid.Triangles[t * 3]], b = solid.Points[solid.Triangles[t * 3 + 1]], c = solid.Points[solid.Triangles[t * 3 + 2]];
                bool buried = Under(a) && Under(b) && Under(c) || around.Any(p => Inside(p, a) && Inside(p, b) && Inside(p, c));
                triangles.AddRange([first + solid.Triangles[t * 3], first + solid.Triangles[t * 3 + 1], first + solid.Triangles[t * 3 + 2]]);
                marks.Add(new(i, s.EdgesOf(level)[t], buried));
            }
        }
        return new(points, triangles) { Marks = [.. marks] };

        bool Under(Vector3 p) => p.Y < -Slope(new Vector2(p.X, p.Z).Length()) - 1e-3f;
        static bool Inside(Vector4[] planes, Vector3 p) { foreach (var q in planes) if (p.X * q.X + p.Y * q.Y + p.Z * q.Z > q.W) return false; return true; }
    }
}
