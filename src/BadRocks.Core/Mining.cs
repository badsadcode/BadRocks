using System.Numerics;

namespace BadRocks.Core;

/// <summary>Takes a finished deposit apart.</summary>
internal static class Mining
{
    private const int LumpCount = 4;

    public static (Piece[] Chunks, Piece[] Lumps) Pieces(RockRecipe r, RockKind kind, Shape shape, Deposit deposit, Level untouched)
    {
        var chunks = new Piece[deposit.Count];
        // Nothing grows inside a rock.
        var inside = r with { Moss = 0, Snow = 0, Lichen = 0 };
        float tile = Dresser.TileFor(r, kind);
        Parallel.For(0, chunks.Length, Geo.Threads, i =>
        {
            var (solid, open) = deposit.Chunk(i);
            var dresser = new Dresser(inside, kind, shape, tile, true);
            var broken = dresser.Dress(solid, 0, untouched.Until, false);
            // Its outside is cut out of the untouched deposit, so that nothing changes where nobody has mined yet.
            var look = Join(solid, Part(untouched, f => deposit.Owner[f] == i), Part(broken, f => f >= open));
            chunks[i] = Loose(look, dresser, deposit.Touches(i));
        });
        return (chunks, [.. Enumerable.Range(0, LumpCount).Select(i => Enumerable.Range(0, 6).Select(k => Lump(r, kind, i, k)).MaxBy(l => MathF.Min(l.Ore, 0.65f))!)]);
    }

    /// <summary>A piece of ore as large as a fist or a head. Several attempts are made at each, because players expect to see ore on it.</summary>
    private static Piece Lump(RockRecipe r, RockKind kind, int number, int attempt)
    {
        var random = Rng.For(r.Seed, "lump" + number + "." + attempt);
        float size = Geo.Lerp(0.16f, 0.3f, number / (LumpCount - 1f));
        const int faces = 11;
        var planes = new Vector4[faces];
        float start = random.Between(0, MathF.Tau);
        for (int i = 0; i < faces; i++)
        {
            float y = 1 - 2 * (i + 0.5f) / faces, a = start + i * 2.39996f, flat = MathF.Sqrt(1 - y * y);
            var n = Vector3.Normalize(new Vector3(flat * MathF.Cos(a), y, flat * MathF.Sin(a)) + new Vector3(random.Around(0.25f), random.Around(0.25f), random.Around(0.25f)));
            planes[i] = new(n, size / 2 * random.Between(0.72f, 1) * (1 - 0.25f * MathF.Abs(n.Y)));
        }
        var solid = new Stone().Cut(planes, 0).Levels[0];
        var own = r with { Width = size, Height = size, Depth = size, Seed = r.Seed + (ulong)(number * 31 + attempt * 977), Vein = 0.4f, Moss = 0, Snow = 0, Lichen = 0 };
        var shape = new Shape { Min = new(-size / 2), Max = new(size / 2), Solid = solid, Geology = new Geology(own, -size / 2, size / 2, size) };
        var dresser = new Dresser(own, kind, shape, Dresser.TileFor(own, kind), true);
        return Loose(dresser.Dress(solid, 0, size * 60, false), dresser, []);
    }

    /// <summary>Moves a piece to where its weight is, so that it turns around that place, and finds its body.</summary>
    private static Piece Loose(Level look, Dresser dresser, int[] touches)
    {
        var solid = look.Solid;
        var at = Vector3.Zero;
        double volume = 0;
        int ore = 0, all = 0;
        var ways = new Rng((ulong)solid.Count);
        var from = solid.Points[0];
        for (int t = 0; t < solid.Count; t++)
        {
            Vector3 a = solid.Points[solid.Triangles[t * 3]], b = solid.Points[solid.Triangles[t * 3 + 1]], c = solid.Points[solid.Triangles[t * 3 + 2]];
            float v = Vector3.Dot(a - from, Vector3.Cross(b - from, c - from)) / 6;
            volume += v;
            at += (from + a + b + c) / 4 * v;
        }
        at /= (float)volume;
        // Places all through the piece, on the way from its middle to its surface.
        for (int t = 0; t < solid.Count; t++)
            for (int i = 0; i < 6; i++, all++) if (dresser.InOre(Vector3.Lerp(at, solid.Points[solid.Triangles[t * 3 + i % 3]] * 0.5f + solid.Centre(t) * 0.5f, MathF.Cbrt(ways.Next())))) ore++;
        // A little smaller than it looks, so that neighbours do not push each other away when they come loose.
        var body = Hull.Around(solid.Points);
        body = new([.. body.Points.Select(p => (p - at) * 0.97f)], body.Triangles);
        Vertex[] Moved(Vertex[] of) => [.. of.Select(v => v with { Position = v.Position - at })];
        look = look with { Vertices = Moved(look.Vertices), Skins = [.. look.Skins.Select(s => s with { Vertices = Moved(s.Vertices) })], Solid = new([.. solid.Points.Select(p => p - at)], solid.Triangles) };
        return new(at, look, body, (float)volume, ore / (float)all, touches);
    }

    private static Level Part(Level of, Func<int, bool> wanted)
    {
        var (vertices, indices) = Part(of.Vertices, of.Indices, of.Faces, wanted);
        return of with { Vertices = vertices, Indices = indices, Skins = [.. of.Skins.Select(s => { var (v, i) = Part(s.Vertices, s.Indices, s.Faces, wanted); return new Skin(s.Name, v, i); }).Where(s => s.Triangles > 0)] };
    }

    private static (Vertex[], int[]) Part(Vertex[] vertices, int[] indices, int[] faces, Func<int, bool> wanted)
    {
        var map = new Dictionary<int, int>();
        var kept = new List<Vertex>();
        var corners = new List<int>();
        for (int i = 0; i < indices.Length; i++)
        {
            if (!wanted(faces[i / 3])) continue;
            if (!map.TryGetValue(indices[i], out int to)) { map[indices[i]] = to = kept.Count; kept.Add(vertices[indices[i]]); }
            corners.Add(to);
        }
        return ([.. kept], [.. corners]);
    }

    private static Level Join(Solid solid, Level a, Level b)
    {
        static int[] After(int[] indices, int first) => [.. indices.Select(i => i + first)];
        var skins = a.Skins.Concat(b.Skins).GroupBy(s => s.Name).Select(g => g.Aggregate((x, y) => new(x.Name, [.. x.Vertices, .. y.Vertices], [.. x.Indices, .. After(y.Indices, x.Vertices.Length)])));
        return new([.. a.Vertices, .. b.Vertices], [.. a.Indices, .. After(b.Indices, a.Vertices.Length)], 0, a.Until, solid) { Skins = [.. skins] };
    }
}
