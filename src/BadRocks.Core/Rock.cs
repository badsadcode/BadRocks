using System.Numerics;
using System.Runtime.InteropServices;

namespace BadRocks.Core;

/// <param name="Color">Linear RGBA8, multiplied with the texture.</param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct Vertex(Vector3 Position, Vector3 Normal, Vector2 Uv, uint Color);

/// <summary>A part of a level with a material of its own. Moss, snow and veins lie just above the rock and have ragged edges, crystals and the gravel bed of a heap are solid.</summary>
/// <param name="Name">moss, snow, vein, lining, crystal or gravel: also the name of its texture.</param>
public sealed record Skin(string Name, Vertex[] Vertices, int[] Indices)
{
    public int Triangles => Indices.Length / 3;
    /// <summary>From which triangle of the bare surface each of these comes.</summary>
    internal int[] Faces { get; init; } = [];
    /// <summary>Cut out along the alpha of its texture.</summary>
    public bool Torn => Name is not ("crystal" or "gravel");
    /// <summary>Made of the mineral, so that it shines if the recipe says so.</summary>
    public bool Glows => Name is "vein" or "crystal" or "lining";
}

/// <summary>One level of detail.</summary>
/// <param name="Error">How far its surface is from the exact one, in metres.</param>
/// <param name="Until">Distance in metres up to which it is meant to be shown. The last one's is where the rock is only a few pixels large.</param>
public sealed record Level(Vertex[] Vertices, int[] Indices, float Error, float Until, Solid Solid)
{
    /// <summary>Far levels have neither moss nor snow of their own: there the colour of the rock alone shows them.</summary>
    public IReadOnlyList<Skin> Skins { get; init; } = [];
    /// <summary>From which triangle of <see cref="Solid"/> each triangle without a skin comes.</summary>
    internal int[] Faces { get; init; } = [];
    /// <summary>All that is drawn, skins included.</summary>
    public int Triangles => Indices.Length / 3 + Skins.Sum(s => s.Triangles);
}

/// <summary>A chunk that breaks out of a deposit, or a lump of ore that lies on the ground.</summary>
/// <param name="At">Its place in the deposit. The points of <paramref name="Look"/> and <paramref name="Body"/> count from there.</param>
/// <param name="Volume">In cubic metres.</param>
/// <param name="Ore">How much of it is ore, from 0 to 1.</param>
/// <param name="Touches">Numbers of the chunks beside it.</param>
public sealed record Piece(Vector3 At, Level Look, Solid Body, float Volume, float Ore, int[] Touches);

/// <summary>A generated rock: levels of detail and the body for collision.</summary>
public sealed record Rock(RockRecipe Recipe, IReadOnlyList<Level> Levels, Solid Body, bool Convex, (Vector3 Min, Vector3 Max) Bounds, float Buried, float Tile)
{
    public const int LevelCount = 4;
    /// <summary>What a pixel covers at one metre: 1080 lines and a view of 70 degrees.</summary>
    private const float Pixel = 0.0013f;
    public RockKind Kind => RockKind.Get(Recipe.Kind);

    private Lazy<(Piece[] Chunks, Piece[] Lumps)>? _mined;
    /// <summary>What a deposit comes apart in. Together they look exactly like its closest level.</summary>
    public IReadOnlyList<Piece> Chunks => _mined?.Value.Chunks ?? [];
    /// <summary>Small pieces of ore to pick up.</summary>
    public IReadOnlyList<Piece> Lumps => _mined?.Value.Lumps ?? [];

    /// <summary>For cliff pieces: the middle of an end on the ground (-1 left, 1 right), and how far the cliff has turned there, in degrees.</summary>
    public (Vector3 At, float Degrees) Joint(int side) => Dresser.EndOf(Recipe, side);

    public static Rock Generate(RockRecipe recipe)
    {
        var r = recipe.Clamped();
        var kind = RockKind.Get(r.Kind);
        float deep = RockKind.Buried(r);
        var shape = kind.Make(r, deep);
        IReadOnlyList<Vector3>? end = kind.Joins ? End(kind, r, deep) : null;
        var exact = shape.Heap?.At(int.MaxValue) ?? shape.Solid ?? Surface(r, shape, kind.Joins);
        if (shape.Field is not null && !kind.Joins) exact = Stretched(exact, r, shape.Geology!);

        // Errors on the underside, which nobody sees, hardly count, and little on what a slope might uncover.
        float hidden = -deep + MathF.Min(0.02f, deep * 0.2f);
        float Care(Vector3 at, Vector3 normal) => kind.Whole ? 1 : at.Y < hidden ? 0.004f : at.Y < 0 ? 0.3f : kind.Joins && at.Z < -r.Depth / 2 + r.Depth * 0.02f ? 0.08f : 1;
        bool Matters(Vector3 p) => kind.Whole || p.Y > 0 && !(kind.Joins && (p.Z < -r.Depth / 2 + r.Depth * 0.03f || MathF.Abs(p.X) > r.Width / 2 - 1e-4f));

        var simplifier = new Simplifier(exact, Care);
        int caps = 0;
        // The rim is best finished last. If that fails there is more room to do it while the surface is still fine.
        foreach (float early in end is null ? [] : new[] { 1, 2, 4, 12f })
        {
            simplifier = new Simplifier(exact, Care);
            caps = 0;
            foreach (var rim in simplifier.Rims())
            {
                float x = exactX(rim);
                var points = end!.Select(p => p with { X = x }).ToList();
                if (x > 0) points.Reverse();
                simplifier.Fit(rim, points);
                caps += end!.Count - 2;
            }
            simplifier.Reduce((int)(r.Budget * early) - caps);
            if (simplifier.Finish()) break;
            if (early > 10) throw new InvalidOperationException($"The ends of this cliff piece could not be made to fit (seed {r.Seed}).");
            float exactX(List<int> rim) => simplifier.PointOf(rim[0]).X > 0 ? r.Width / 2 : -r.Width / 2;
        }
        var probe = new SurfaceProbe(exact);
        float size = Vector3.Distance(shape.Min, shape.Max);

        // One series of ever coarser surfaces, each made from the one before, so that they share most of their points.
        // Thin shapes fall flat before they get down to a few triangles. Then the level before is the last one.
        var dresser = new Dresser(r, kind, shape, Dresser.TileFor(r, kind));
        double hollow = dresser.Bent(dresser.Whole(exact)).Volume() * 0.3;
        float flat = kind.Joins ? MathF.Min(size * 0.12f, r.Depth * 0.5f) : size * 0.12f;
        var series = new List<(Solid Solid, float Error)>();
        int least = 14 + caps;
        if (shape.Heap is { } heap)
            for (float count = r.Budget; series.Count < 14 && count > 8; count *= 0.72f)
            {
                var solid = heap.At((int)count);
                if (series.Count > 0 && solid.Count >= series[^1].Solid.Count) { if (count < Seen(solid) * 0.5f) break; continue; }
                float gap = SurfaceProbe.Gap(exact, probe, solid, Matters);
                if (series.Count > 0 && gap > flat) break;
                series.Add((solid, gap));
            }
        // The untouched deposit must look like its chunks together, so its closest level is not simplified at all.
        if (shape.Deposit is not null) series.Add((exact, 0));
        int full = shape.Deposit is null ? r.Budget : exact.Count;
        if (shape.Heap is null) for (float count = shape.Deposit is null ? full : full * 0.72f; ; count *= 0.72f)
        {
            int target = Math.Max((int)count, least);
            simplifier.Reduce(target - caps);
            var solid = simplifier.Snapshot();
            float gap = SurfaceProbe.Gap(exact, probe, solid, Matters);
            if (series.Count > 0 && (gap > flat || dresser.Bent(dresser.Whole(solid)).Volume() < hollow)) break;
            series.Add((solid, gap));
            if (target == least || simplifier.Count + caps > target * 1.3f || series.Count >= 14) break;
        }
        int[] pick = [0, Near(0.33f), Near(0.12f), Near(0.045f)];
        int Near(float share) => Enumerable.Range(0, series.Count).MinBy(i => MathF.Abs(MathF.Log((Seen(series[i].Solid) + caps) / (full * share))));

        static int Seen(Solid s) => s.Marks?.Count(m => !m.Hidden) ?? s.Count;

        float tile = Dresser.TileFor(r, kind);
        var chosen = pick.Distinct().Order().ToList();
        var levels = new Level[chosen.Count];
        for (int i = 0; i < chosen.Count; i++)
        {
            var (solid, error) = series[chosen[i]];
            // The next level takes over where nothing moves by more than about a pixel and a half.
            float until = i + 1 < chosen.Count ? Jump(solid, series[chosen[i + 1]]) / (Pixel * 1.5f) : size / (Pixel * 4);
            if (i > 0) until = MathF.Max(until, levels[i - 1].Until * 1.4f);
            levels[i] = dresser.Dress(solid, error, MathF.Max(until, size * 1.5f), i < 2);
        }
        // What the eye sees at the switch is the change from one level to the next, which can be more than either is wrong.
        float Jump(Solid now, (Solid Solid, float Error) next) => MathF.Max(next.Error, SurfaceProbe.Gap(now, new SurfaceProbe(now), next.Solid, Matters, 1) * 0.75f)
            // A small stone that goes missing among many is noticed less than an outline that moves.
            * (shape.Heap is null ? 1 : 0.5f);
        bool convex = kind.Collision == Collision.Convex;
        // The body for walking on may be off by a few centimetres, not more than a foot would notice.
        float slack = Math.Clamp(size * 0.008f, 0.02f, 0.08f);
        var body = convex ? Hull.Around(levels[0].Solid.Points) : dresser.Whole(series.LastOrDefault(s => s.Error <= slack, series[0]).Solid);
        if (kind.Joins) body = dresser.Bent(body);
        if (kind.Hangs) { levels = [.. levels.Select(Hung)]; body = Over(body); }
        var all = levels[0].Vertices.Concat(levels[0].Skins.SelectMany(s => s.Vertices)).Select(v => v.Position).ToList();
        return new(r, levels, body, convex, (all.Aggregate(Vector3.Min), all.Aggregate(Vector3.Max)), deep, tile) { _mined = shape.Deposit is { } deposit ? new(() => Mining.Pieces(r, kind, shape, deposit, levels[0])) : null };
    }

    // Half a turn around X, so that nothing is mirrored.
    private static Vector3 Over(Vector3 p) => new(p.X, -p.Y, -p.Z);
    private static Solid Over(Solid s) => new([.. s.Points.Select(Over)], s.Triangles) { Marks = s.Marks };
    private static Vertex[] Over(Vertex[] all) => [.. all.Select(v => v with { Position = Over(v.Position), Normal = Over(v.Normal) })];
    private static Level Hung(Level l) => l with { Vertices = Over(l.Vertices), Solid = Over(l.Solid), Skins = [.. l.Skins.Select(s => s with { Vertices = Over(s.Vertices) })] };

    private static Solid Surface(RockRecipe r, Shape shape, bool joins)
    {
        Vector3 min = shape.Min, max = shape.Max, size = max - min;
        // About 25 times as many triangles as are wanted: enough to choose from, and quick enough for a slider.
        float area = 2 * (size.X * size.Y + size.Y * size.Z + size.Z * size.X), cell = MathF.Sqrt(area * 1.6f / Math.Clamp(r.Budget * 25, 14000, 110000));
        cell = MathF.Max(cell, MathF.Cbrt(size.X * size.Y * size.Z / 3_000_000));
        var pad = new Vector3(cell * 2.5f);
        if (joins) pad.X = 0;
        var solid = SurfaceNets.Build(shape.Field!, min - pad, max + pad, cell, shape.Loose, joins).Largest();
        if (solid.Count < 8) throw new ArgumentException($"Nothing is left of this rock with these settings: {r.Kind}, seed {r.Seed}, {r.Width} x {r.Height} x {r.Depth}, slope {r.Slope}.");
        return solid;
    }

    /// <summary>Wear takes something off all sides. This gives it back, so that sizes are what the sliders say.</summary>
    private static Solid Stretched(Solid s, RockRecipe r, Geology geology)
    {
        Vector3 min = s.Points.Aggregate(Vector3.Min), max = s.Points.Aggregate(Vector3.Max);
        var by = Vector3.Clamp(new Vector3(r.Width, r.Height, r.Depth) / Vector3.Max(max - min with { Y = 0 }, new(1e-3f)), new(0.8f), new(1.6f));
        var shift = -((min + max) / 2) with { Y = 0 };
        (geology.Stretch, geology.Shift) = (by, shift);
        return new([.. s.Points.Select(p => (p + shift) * (p.Y > 0 ? by : by with { Y = 1 }))], s.Triangles);
    }

    /// <summary>The outline in which cliff pieces of one family meet. It does not depend on the seed, the width or the budget.</summary>
    private static List<Vector3> End(RockKind kind, RockRecipe r, float deep)
    {
        r = r with { Seed = 1, Width = 8, Bend = 0, Slope = 0 };
        var shape = kind.Make(r, RockKind.Buried(r));
        float cell = MathF.Max(r.Height, r.Depth) / 70;
        var pad = new Vector3(0, cell * 2.5f, cell * 2.5f);
        var slice = SurfaceNets.Build(shape.End!, shape.Min with { X = -cell } - pad, shape.Max with { X = cell } + pad, cell, shape.Loose, true).Largest();
        var s = new Simplifier(slice, (_, _) => 1);
        var loop = s.Rims().First(rim => s.PointOf(rim[0]).X < 0).Select(s.PointOf).ToList();
        // Start at the lowest corner at the back, which is always there.
        int start = Enumerable.Range(0, loop.Count).MinBy(i => loop[i].Y + loop[i].Z);
        loop = [.. loop.Skip(start), .. loop.Take(start)];
        loop.Add(loop[0]);
        for (float tolerance = r.Height * 0.012f; ; tolerance *= 1.3f)
        {
            var line = Simplified(loop, tolerance);
            line.RemoveAt(line.Count - 1);
            if (line.Count > 18 || line.Count < 4) continue;
            // Wide pieces go deeper into the ground than narrow ones. Above their roots they are alike.
            float low = line.Min(p => p.Y) + cell * 1.5f;
            var foot = line.Skip(1).Where(p => p.Y < low).MaxBy(p => p.Z);
            if (foot == default) return line;
            bool first = line.IndexOf(foot) < line.Count / 2;
            var result = new List<Vector3>();
            foreach (var p in line)
            {
                if (p == line[0]) { result.Add(p with { Y = -deep }); continue; }
                if (p.Y < low && p != foot) continue;
                bool longer = p == foot && deep > -foot.Y + cell * 2;
                if (longer && first) result.Add(p with { Y = -deep });
                result.Add(p == foot && !longer ? p with { Y = -deep } : p);
                if (longer && !first) result.Add(p with { Y = -deep });
            }
            return result;
        }
    }

    /// <summary>Leaves out the points of a line that are closer to it than <paramref name="tolerance"/>.</summary>
    private static List<Vector3> Simplified(List<Vector3> line, float tolerance)
    {
        var kept = new List<Vector3> { line[0] };
        // The line is a loop, so it is split at the point farthest from its start first.
        int far = Enumerable.Range(0, line.Count).MaxBy(i => Vector3.DistanceSquared(line[i], line[0]));
        Split(0, far);
        kept.Add(line[far]);
        Split(far, line.Count - 1);
        kept.Add(line[^1]);
        return kept;

        void Split(int a, int b)
        {
            float worst = tolerance;
            int at = -1;
            var along = line[b] - line[a];
            float length = MathF.Max(along.LengthSquared(), 1e-12f);
            for (int i = a + 1; i < b; i++)
            {
                float t = Math.Clamp(Vector3.Dot(line[i] - line[a], along) / length, 0, 1), d = Vector3.Distance(line[i], line[a] + along * t);
                if (d > worst) (worst, at) = (d, i);
            }
            if (at < 0) return;
            Split(a, at);
            kept.Add(line[at]);
            Split(at, b);
        }
    }
}
