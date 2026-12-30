using System.Numerics;

namespace BadRocks.Core;

/// <summary>
/// Gives a bare surface its normals, texture coordinates and colours. The texture is laid on from the six sides of a box in metres,
/// so it looks the same at every level of detail. Colours are for the whole look: the texture itself is nearly grey.
/// </summary>
/// <param name="fresh">Just broken: more ore shows, and nothing has grown on it.</param>
internal sealed class Dresser(RockRecipe r, RockKind kind, Shape shape, float tile, bool fresh = false)
{
    private readonly Geology geology = shape.Geology!;
    private readonly RockType _type = RockType.Get(r.Rock);
    private readonly int _seed = (int)(uint)Rng.Key(r.Seed, "colours"), _family = (int)(uint)Rng.Key((ulong)r.Family, "colours");
    private readonly bool _joins = kind.Joins, _flat = r.Style == Style.LowPoly;
    private readonly Band[] _bands = BandsOf(r, kind, shape, fresh);
    private readonly Vector2 _shift = kind.Joins ? default : new(Rng.For(r.Seed, "u").Next(), Rng.For(r.Seed, "v").Next());

    /// <summary>How many metres one repetition of the texture covers: less on small rocks, which are looked at from nearer.</summary>
    public static float TileFor(RockRecipe r, RockKind kind)
    {
        if (kind.Joins) return 4; // the same for all pieces that may stand beside each other
        return MathF.Round(Math.Clamp(1.25f * MathF.Pow(MathF.Max(r.Height, MathF.Max(r.Width, r.Depth)), 0.6f), 0.6f, 5), 2);
    }

    /// <summary>Half the width of the strip in which a lining runs out.</summary>
    private float Fringe => _flat ? 0 : MathF.Max(r.Height, MathF.Min(r.Width, r.Depth)) * 0.012f;
    private Mark[]? _marks;
    private bool AtEnd(Vector3 p) => _joins && MathF.Abs(p.X) > r.Width / 2 - 1e-4f;

    /// <summary>Closes the ends of a piece.</summary>
    public Solid Whole(Solid open)
    {
        if (!_joins) return open;
        var closed = new Solid([.. open.Points], [.. open.Triangles]);
        foreach (var rim in new Simplifier(open, (_, _) => 1).Rims()) Close(closed, rim);
        return closed;
    }

    /// <summary>Fills a flat rim with triangles, cutting off one corner after the other.</summary>
    private static void Close(Solid solid, List<int> rim)
    {
        // The rim runs along the triangles beside it, so its filling runs the other way.
        var ring = Enumerable.Reverse(rim).ToList();
        var points = solid.Points;
        var facing = new Vector3(points[ring[0]].X > 0 ? 1 : -1, 0, 0);
        while (ring.Count > 3)
        {
            int best = -1;
            float shape = float.MinValue;
            for (int i = 0; i < ring.Count; i++)
            {
                int ia = ring[(i + ring.Count - 1) % ring.Count], ib = ring[i], ic = ring[(i + 1) % ring.Count];
                Vector3 a = points[ia], b = points[ib], c = points[ic];
                float area = Vector3.Dot(Vector3.Cross(b - a, c - a), facing);
                if (area <= 0) continue;
                bool clear = true;
                foreach (int o in ring)
                {
                    if (o == ia || o == ib || o == ic) continue;
                    var p = points[o];
                    if (Side(a, b, p) >= 0 && Side(b, c, p) >= 0 && Side(c, a, p) >= 0) { clear = false; break; }
                }
                if (!clear) continue;
                float q = area / (Vector3.DistanceSquared(a, b) + Vector3.DistanceSquared(b, c) + Vector3.DistanceSquared(c, a));
                if (q > shape) (shape, best) = (q, i);
            }
            if (best < 0) best = 0;
            solid.Triangles.AddRange([ring[(best + ring.Count - 1) % ring.Count], ring[best], ring[(best + 1) % ring.Count]]);
            ring.RemoveAt(best);
        }
        solid.Triangles.AddRange(ring);

        float Side(Vector3 a, Vector3 b, Vector3 p) => Vector3.Dot(Vector3.Cross(b - a, p - a), facing);
    }

    /// <summary>Turns a straight cliff piece into a corner. Its ends stay flat and turn as a whole, so they still fit.</summary>
    public Solid Bent(Solid s) => r.Bend == 0 ? s : new([.. s.Points.Select(p => Bend(p).At)], s.Triangles);

    private (Vector3 At, Quaternion Turn) Bend(Vector3 p)
    {
        if (!_joins || r.Bend == 0) return (p, Quaternion.Identity);
        float radius = r.Width / Turn(r), angle = p.X / radius;
        // The back is the pivot side of a corner that stands out, the front that of one that goes in.
        return (new((radius + p.Z) * MathF.Sin(angle), p.Y, (radius + p.Z) * MathF.Cos(angle) - radius), Quaternion.CreateFromAxisAngle(Vector3.UnitY, angle));
    }

    /// <summary>How far a piece turns, in radians. Not so far that its inner side would fold over.</summary>
    private static float Turn(RockRecipe r) { float most = r.Width / (r.Depth * 0.8f); return Math.Clamp(Geo.Radians(r.Bend), -most, most); }

    /// <summary>The middle of one end on the ground, and the direction in which the cliff goes on there, in degrees around Y.</summary>
    public static (Vector3 At, float Degrees) EndOf(RockRecipe r, int side)
    {
        float turn = Turn(r), half = r.Width / 2 * side;
        if (MathF.Abs(turn) < 1e-4f) return (new(half, 0, 0), 0);
        float radius = r.Width / turn, angle = turn / 2 * side;
        return (new(radius * MathF.Sin(angle), 0, radius * MathF.Cos(angle) - radius), angle * 180 / MathF.PI);
    }

    public Level Dress(Solid open, float error, float until, bool near)
    {
        var solid = Whole(open);
        _marks = solid.Marks;
        int faces = solid.Count, n = solid.Points.Count;
        var points = solid.Points;
        var cross = new Vector3[faces];
        var normal = new Vector3[faces];
        var around = new List<int>[n];
        for (int i = 0; i < n; i++) around[i] = [];
        for (int f = 0; f < faces; f++)
        {
            cross[f] = solid.Cross(f);
            normal[f] = Geo.Normal(cross[f]);
            for (int k = 0; k < 3; k++) around[solid.Triangles[f * 3 + k]].Add(f);
        }
        bool Cap(int f) => _joins && Enumerable.Range(0, 3).All(k => AtEnd(points[solid.Triangles[f * 3 + k]])) && MathF.Abs(normal[f].X) > 0.99f;
        var marks = solid.Marks;
        var stones = shape.Heap?.Stones;
        // Where the triangles of each stone begin, and how many there are.
        var own = new Dictionary<int, (int First, int Count)>();
        if (marks is not null) for (int f = 0; f < faces; f++) own[marks[f].Stone] = own.TryGetValue(marks[f].Stone, out var run) ? (run.First, run.Count + 1) : (f, 1);
        var cap = new bool[faces];
        if (_joins) for (int f = 0; f < faces; f++) cap[f] = Cap(f);

        var body = new Vector3[n];
        for (int v = 0; v < n; v++) { var sum = Vector3.Zero; foreach (int f in around[v]) if (!cap[f]) sum += normal[f] * Angle(f, v); body[v] = Geo.Normal(sum); }
        var rim = _joins ? RimNormals(open) : [];
        var side = Sides(solid, normal, cap);
        var shade = _flat ? null : Shades(solid, body);
        var wear = Bulges(solid, body);

        // Rolled stones have no edges at all, however few triangles they get.
        float crease = MathF.Cos(Geo.Radians(_flat ? 0 : Geo.Lerp(r.Style == Style.Stylized ? 34 : 46, 80, kind.Smooth ? 1 : Geo.Smooth(0.75f, 0.95f, r.Rounding))));
        float round = MathF.Cos(Geo.Radians(80));
        float Crease(int f) => marks is not null && !_flat && stones![marks[f].Stone].Round ? round : crease;
        var vertices = new List<Vertex>();
        var indices = new List<int>(faces * 3);
        var known = new Dictionary<(int, Vector3, int), int>();
        var probe = _flat ? new SurfaceProbe(solid) : null;
        // The narrow faces along edges are lit and coloured on their own, so that a stone gets a clean light rim.
        bool rims = marks is not null && r.Rounding < 0.75f && !_flat;
        int Group(int f) => rims && marks![f].Edge ? 1 : 0;
        var bed = (Vertices: new List<Vertex>(), Indices: new List<int>());
        var crystal = (Vertices: new List<Vertex>(), Indices: new List<int>());
        var source = new List<int>();
        for (int f = 0; f < faces; f++)
        {
            if (Unseen(f) || Lined(f)) continue;
            if (!Earth(f) && !Glassy(f)) source.Add(f);
            if (Glassy(f)) { Facet(f); continue; }
            uint flat = 0;
            if (_flat)
            {
                var c = solid.Centre(f);
                float bulge = (wear[solid.Triangles[f * 3]] + wear[solid.Triangles[f * 3 + 1]] + wear[solid.Triangles[f * 3 + 2]]) / 3;
                flat = Color(c, normal[f], Geo.Lerp(1, Open(probe!, c, normal[f]), 0.5f), marks is null ? bulge : 0, f);
            }
            var (into, order) = Earth(f) ? bed : (vertices, indices);
            for (int k = 0; k < 3; k++)
            {
                int v = solid.Triangles[f * 3 + k];
                var p = points[v];
                Vector3 m = normal[f];
                if (!_flat && !cap[f])
                {
                    if (rim.TryGetValue(p, out var fixedNormals)) m = fixedNormals.MaxBy(o => Vector3.Dot(o, normal[f]));
                    else
                    {
                        // Faces that meet at a blunt angle shade as one, sharp edges stay sharp.
                        var sum = Vector3.Zero;
                        foreach (int g in around[v]) if (g == f || Vector3.Dot(normal[f], normal[g]) > Crease(f) && (r.Style != Style.Stylized || Group(f) == Group(g))) sum += normal[g] * Angle(g, v) * MathF.Sqrt(cross[g].Length());
                        m = Geo.Normal(sum);
                    }
                }
                m = new(MathF.Round(m.X, 4), MathF.Round(m.Y, 4), MathF.Round(m.Z, 4));
                var key = (v, m, _flat ? f + 8 : side[f] + Group(f) * 6);
                if (!known.TryGetValue(key, out int at))
                {
                    known[key] = at = into.Count;
                    uint color = _flat ? flat : Color(p, m, AtEnd(p) ? 0.85f : shade![v], AtEnd(p) ? 0 : !rims ? wear[v] : Group(f) == 1 ? 0.42f : 0, f);
                    var (place, turn) = Bend(p);
                    into.Add(new(place, Vector3.Normalize(Vector3.Transform(m, turn)), _flat ? default : Uv(p, side[f]), color));
                }
                order.Add(at);
            }
        }
        var skins = new List<Skin>();
        if (bed.Indices.Count > 0) skins.Add(new("gravel", [.. bed.Vertices], [.. bed.Indices]));
        if (crystal.Indices.Count > 0) skins.Add(new("crystal", [.. crystal.Vertices], [.. crystal.Indices]));
        if (r.Vein > 0 && !kind.Heaped && Veins() is { } veins) skins.Add(veins);
        if (shape.Lining is not null && Linings() is { } lining) skins.Add(lining);
        if (near && !_flat && r.Moss + r.Snow > 0 && Grown() is { } grown) skins.Add(grown);
        return new([.. vertices], [.. indices], error, until, Bent(solid)) { Skins = skins, Faces = [.. source] };

        bool Glassy(int f) => marks is not null && (stones![marks[f].Stone].Mineral || Lining(f));
        bool Lining(int f) => stones![marks![f].Stone].Lined is { } lined && lined(stones[marks[f].Stone].Levels.First(l => l.Count == own[marks[f].Stone].Count), f - own[marks[f].Stone].First);
        // From afar the bed is drawn like the stones: one material less.
        bool Earth(int f) => near && !_flat && marks is not null && stones![marks[f].Stone].Soil;

        // Crystals have flat faces, dark at the root and light at the tip.
        void Facet(int f)
        {
            var s = stones![marks![f].Stone];
            var mineral = Mineral.Get(r.Mineral);
            Vector3 dark = Geo.Linear(mineral.Dark), light = Geo.Linear(mineral.Light);
            // The longest way from the middle of the stone's lowest level is its axis; its tip is the end that is not in the rock.
            var ends = s.Levels[0].Points;
            Vector3 root = ends.MinBy(p => Vector3.DistanceSquared(p, RootOf(s))), tip = ends.MaxBy(p => Vector3.DistanceSquared(p, root)), axis = tip - root;
            bool lining = Lining(f);
            for (int k = 0; k < 3; k++)
            {
                var p = points[solid.Triangles[f * 3 + k]];
                float up = lining ? 0.25f : Math.Clamp(Vector3.Dot(p - root, axis) / MathF.Max(axis.LengthSquared(), 1e-12f), 0, 1);
                var c = (mineral.Shimmers ? Oily(f) : Vector3.Lerp(dark, light, Geo.Smooth(0.05f, 0.95f, up))) * s.Tone * (0.92f + 0.16f * Noise.Random(f, 5, 0, _seed)) * Geo.Lerp(1, _flat ? 1 : shade![solid.Triangles[f * 3 + k]], 0.3f);
                crystal.Indices.Add(crystal.Vertices.Count);
                crystal.Vertices.Add(new(p, normal[f], _flat ? default : Uv(p, side[f]), Pack(_flat ? c : c / RockTexture.Mean)));
            }
        }

        // Triangles in one plane get one colour, so every step of a crystal has its own.
        Vector3 Oily(int f)
        {
            float turn = Vector3.Dot(normal[f], solid.Centre(f)) / MathF.Max(r.Height, 0.01f) * 2.3f + Vector3.Dot(normal[f], new(0.31f, 0.17f, 0.43f)) + r.Seed % 7 * 0.13f;
            float Wave(float shift) => 0.5f + 0.5f * MathF.Cos(MathF.Tau * (turn + shift));
            // Mostly gold, pink and blue, hardly any green.
            return new(0.17f + 0.42f * Wave(0), 0.13f + 0.27f * Wave(0.26f), 0.16f + 0.36f * Wave(0.55f));
        }

        // Wholly inside a hollow the lining is all there is: the rock below it need not be drawn.
        bool Lined(int f) => shape.Lining is not null && !Unseen(f) && !cap[f] && Enumerable.Range(0, 3).All(k => InHollow(points[solid.Triangles[f * 3 + k]]) >= Fringe);
        float InHollow(Vector3 p) => shape.Lining!(geology.Before(p));

        // Hollows are lined with the mineral. Triangles are cut where it begins, and its ragged edge lies in a narrow strip along that line.
        Skin? Linings()
        {
            float size = MathF.Max(r.Height, MathF.Min(r.Width, r.Depth)), lift = Math.Clamp(size * 0.002f, 0.0004f, 0.008f), soft = Fringe;
            var found = new List<Vertex>();
            var (corners, source) = (new List<int>(), new List<int>());
            var mineral = Mineral.Get(r.Mineral);
            Vector3 dark = Geo.Linear(mineral.Dark), light = Geo.Linear(mineral.Light);
            for (int f = 0; f < faces; f++)
            {
                if (Unseen(f) || cap[f]) continue;
                var all = Enumerable.Range(0, 3).Select(k => { int v = solid.Triangles[f * 3 + k]; return (P: points[v] + body[v] * lift, N: _flat ? normal[f] : body[v], In: InHollow(points[v]), Shade: _flat ? 1 : shade![v]); }).ToList();
                if (Lined(f)) { Add([.. all.Select((c, k) => c with { P = points[solid.Triangles[f * 3 + k]] })]); continue; }
                // From afar the edge is a line.
                if (near && !_flat) Add(Part(all, -soft, soft));
                Add(Part(all, near && !_flat ? soft : 0, float.MaxValue));

                void Add(List<(Vector3 P, Vector3 N, float In, float Shade)> ring)
                {
                    if (ring.Count < 3) return;
                    int first = found.Count;
                    foreach (var (p, n, far, open) in ring)
                    {
                        // Deep inside it is brightest.
                        var c = Vector3.Lerp(dark, light, Geo.Smooth(-0.02f, 0.1f, far / size)) * Geo.Lerp(1, open, 0.45f) * (1 - 0.3f * r.Wet);
                        float much = _flat || !near ? 1 : Math.Clamp(0.75f + 0.25f * far / soft, 0.5f, 1);
                        found.Add(new(p, n, _flat ? default : Uv(p, side[f]), Pack(_flat ? c : c / RockTexture.Mean) & 0xFFFFFF | (uint)(much * 255) << 24));
                    }
                    for (int k = 2; k < ring.Count; k++) { corners.AddRange([first, first + k - 1, first + k]); source.Add(f); }
                }
            }
            return corners.Count == 0 ? null : new("lining", [.. found], [.. corners]) { Faces = [.. source] };

            static List<(Vector3 P, Vector3 N, float In, float Shade)> Part(List<(Vector3 P, Vector3 N, float In, float Shade)> from, float low, float high)
            {
                foreach (var (at, sign) in new[] { (low, 1), (high, -1) })
                {
                    var kept = new List<(Vector3 P, Vector3 N, float In, float Shade)>();
                    for (int k = 0; k < from.Count; k++)
                    {
                        var (p, q) = (from[k], from[(k + 1) % from.Count]);
                        float dp = (p.In - at) * sign, dq = (q.In - at) * sign;
                        if (dp >= 0) kept.Add(p);
                        if (dp >= 0 != dq >= 0) { float t = dp / (dp - dq); kept.Add((Vector3.Lerp(p.P, q.P, t), Geo.Normal(Vector3.Lerp(p.N, q.N, t)), Geo.Lerp(p.In, q.In, t), Geo.Lerp(p.Shade, q.Shade, t))); }
                    }
                    from = kept;
                }
                return from;
            }
        }

        // A vein is a band around a slightly wavy plane. Triangles are cut along its borders, so the picture of it is stretched exactly from one to the other.
        Skin? Veins()
        {
            float size = MathF.Max(r.Height, MathF.Min(r.Width, r.Depth)), least = Math.Clamp(size * 0.003f, 0.0004f, 0.009f), lift = least * 0.6f;
            var source = new List<int>();
            var found = new List<Vertex>();
            var corners = new List<int>();
            var mineral = Mineral.Get(r.Mineral);
            Vector3 dark = Geo.Linear(mineral.Dark), light = Geo.Linear(mineral.Light);
            foreach (var band in _bands)
            {
                var (plane, _, wide, _, _) = band;
                var one = Vector3.Normalize(Vector3.Cross(plane, MathF.Abs(plane.X) < 0.8f ? Vector3.UnitX : Vector3.UnitZ));
                var two = Vector3.Cross(plane, one);
                // Where two veins cross, one lies clearly above the other.
                lift += least * 0.4f;
                for (int f = 0; f < faces; f++)
                {
                    if (Unseen(f) || cap[f]) continue;
                    var ring = new List<(Vector3 P, Vector3 N, float D, float Shade)>();
                    for (int k = 0; k < 3; k++)
                    {
                        int v = solid.Triangles[f * 3 + k];
                        var p = points[v];
                        // Flat faces are lifted along the shared directions of their corners, or light would shine through between them.
                        ring.Add((_flat ? p + (AtEnd(p) ? body[v] with { X = 0 } : body[v]) * lift : p, _flat ? normal[f] : body[v], band.Far(p), _flat ? 1 : AtEnd(p) ? 0.85f : shade![v]));
                    }
                    ring = Clip(Clip(ring, 1), -1);
                    if (ring.Count < 3) continue;
                    // The picture runs along the direction that this face shares with the plane.
                    var along = Vector3.Cross(normal[f], plane);
                    var way = MathF.Abs(Vector3.Dot(along, one)) > MathF.Abs(Vector3.Dot(along, two)) ? one : two;
                    int first = found.Count;
                    var middle = ring.Aggregate(Vector3.Zero, (sum, c) => sum + c.P) / ring.Count;
                    foreach (var (p, n, d, open) in ring)
                    {
                        var (place, turned) = Bend(_flat ? p : p + (AtEnd(p) ? n with { X = 0 } : n) * lift);
                        var c = Vector3.Lerp(dark, light, kind.Mined ? Geo.Smooth(-0.12f, 0.16f, Patch(_flat ? middle : p, 0.09f, 9) + (fresh ? 0.12f : 0.03f)) : Math.Clamp(0.55f + Patch(p, 0.12f, 9), 0, 1)) * Geo.Lerp(1, open, 0.8f) * (1 - 0.3f * r.Wet);
                        // Runs out before the end of a cliff piece, where the next one knows nothing of it.
                        float much = _joins ? Geo.Smooth(0, 0.6f, geology.Own(p)) : 1;
                        found.Add(new(place, Vector3.Normalize(Vector3.Transform(n, turned)), _flat ? default : new(Vector3.Dot(p, way) / (wide * 12), (d / wide + 1) / 2), Pack(_flat ? c : c / RockTexture.Mean) & 0xFFFFFF | (uint)(much * 255) << 24));
                    }
                    for (int k = 2; k < ring.Count; k++) { corners.AddRange([first, first + k - 1, first + k]); source.Add(f); }
                }

                List<(Vector3 P, Vector3 N, float D, float Shade)> Clip(List<(Vector3 P, Vector3 N, float D, float Shade)> from, int sign)
                {
                    var kept = new List<(Vector3 P, Vector3 N, float D, float Shade)>();
                    for (int k = 0; k < from.Count; k++)
                    {
                        var (p, q) = (from[k], from[(k + 1) % from.Count]);
                        float dp = wide - p.D * sign, dq = wide - q.D * sign;
                        if (dp >= 0) kept.Add(p);
                        if (dp >= 0 != dq >= 0) { float t = dp / (dp - dq); kept.Add((Vector3.Lerp(p.P, q.P, t), Geo.Normal(Vector3.Lerp(p.N, q.N, t)), Geo.Lerp(p.D, q.D, t), Geo.Lerp(p.Shade, q.Shade, t))); }
                    }
                    return kept;
                }
            }
            return corners.Count == 0 ? null : new("vein", [.. found], [.. corners]) { Faces = [.. source] };
        }

        // A cliff piece leans on the ground behind it and on its neighbours, so nobody sees its back, its ends and its underside.
        bool Unseen(int f)
        {
            if (marks is not null && marks[f].Hidden) return true;
            if (kind.Hidden is { } hidden) return normal[f].Z < -0.8f && Enumerable.Range(0, 3).All(k => hidden(r, points[solid.Triangles[f * 3 + k]]));
            if (!_joins || r.Closed > 0) return false;
            if (cap[f]) return true;
            int a = solid.Triangles[f * 3], b = solid.Triangles[f * 3 + 1], c = solid.Triangles[f * 3 + 2];
            float farthest = MathF.Max(points[a].Z, MathF.Max(points[b].Z, points[c].Z)), highest = MathF.Max(points[a].Y, MathF.Max(points[b].Y, points[c].Y));
            return normal[f].Z < -0.8f && farthest < -r.Depth / 2 + r.Depth * 0.03f || normal[f].Y < -0.8f && highest < 0;
        }

        Skin? Grown()
        {
            float size = MathF.Max(r.Height, MathF.Min(r.Width, r.Depth)), lift = Math.Clamp(size * 0.004f, 0.0005f, 0.012f);
            var skin = new List<Vertex>();
            var source = new List<int>();
            var corners = new List<int>();
            var seen = new Dictionary<(int, int), int>();
            var colors = new uint?[n];
            var facing = new Vector3[n];
            for (int f = 0; f < faces; f++)
            {
                if (Unseen(f) || cap[f] || Glassy(f)) continue;
                bool any = false;
                for (int k = 0; k < 3; k++)
                {
                    int v = solid.Triangles[f * 3 + k];
                    if (colors[v] is null)
                    {
                        facing[v] = rim.TryGetValue(points[v], out var both) ? Geo.Normal(both.Aggregate((a, b) => a + b)) : body[v];
                        colors[v] = Covered(points[v], facing[v], AtEnd(points[v]) ? 0.85f : shade![v]);
                    }
                    any |= colors[v]!.Value >> 24 > 130;
                }
                if (!any) continue;
                source.Add(f);
                for (int k = 0; k < 3; k++)
                {
                    int v = solid.Triangles[f * 3 + k];
                    if (!seen.TryGetValue((v, side[f]), out int at))
                    {
                        seen[(v, side[f])] = at = skin.Count;
                        // At the ends it must not reach into the next piece.
                        var up = AtEnd(points[v]) ? facing[v] with { X = 0 } : facing[v];
                        var (place, turn) = Bend(points[v] + up * lift);
                        skin.Add(new(place, Vector3.Normalize(Vector3.Transform(facing[v], turn)), Uv(points[v], side[f]), colors[v]!.Value));
                    }
                    corners.Add(at);
                }
            }
            return corners.Count == 0 ? null : new(r.Snow > 0 ? "snow" : "moss", [.. skin], [.. corners]) { Faces = [.. source] };
        }

        float Angle(int f, int v)
        {
            int k = solid.Triangles[f * 3] == v ? 0 : solid.Triangles[f * 3 + 1] == v ? 1 : 2;
            Vector3 a = points[solid.Triangles[f * 3 + (k + 1) % 3]] - points[v], b = points[solid.Triangles[f * 3 + (k + 2) % 3]] - points[v];
            return MathF.Acos(Math.Clamp(Vector3.Dot(a, b) / MathF.Max(a.Length() * b.Length(), 1e-12f), -1, 1));
        }
    }

    /// <summary>Normals along the ends come from the outline alone. Two pieces have the same one, so no line shows where they meet.</summary>
    private static Dictionary<Vector3, Vector3[]> RimNormals(Solid open)
    {
        var normals = new Dictionary<Vector3, Vector3[]>();
        foreach (var rim in new Simplifier(open, (_, _) => 1).Rims())
            for (int i = 0; i < rim.Count; i++)
            {
                Vector3 before = open.Points[rim[(i + rim.Count - 1) % rim.Count]], at = open.Points[rim[i]], after = open.Points[rim[(i + 1) % rim.Count]];
                var outward = new Vector3(at.X > 0 ? 1 : -1, 0, 0);
                Vector3 a = Vector3.Normalize(Vector3.Cross(outward, at - before)), b = Vector3.Normalize(Vector3.Cross(outward, after - at));
                normals[at] = Vector3.Dot(a, b) > 0.68f ? [Vector3.Normalize(a + b)] : [a, b];
            }
        return normals;
    }

    /// <summary>From which side of the box each triangle takes its texture. Single triangles follow their neighbours, to keep seams short.</summary>
    private static int[] Sides(Solid solid, Vector3[] normal, bool[] cap)
    {
        int faces = solid.Count;
        var side = new int[faces];
        for (int f = 0; f < faces; f++)
        {
            var a = Vector3.Abs(normal[f]);
            // Sides win over top and bottom, because layers run along them.
            int axis = a.Y > MathF.Max(a.X, a.Z) * 1.15f ? 1 : a.X > a.Z ? 0 : 2;
            side[f] = axis * 2 + (normal[f][axis] < 0 ? 1 : 0);
        }
        var edges = new Dictionary<(int, int), int>();
        for (int f = 0; f < faces; f++) for (int k = 0; k < 3; k++) edges[(solid.Triangles[f * 3 + k], solid.Triangles[f * 3 + (k + 1) % 3])] = f;
        Span<int> votes = stackalloc int[6];
        for (int pass = 0; pass < 3; pass++)
            for (int f = 0; f < faces; f++)
            {
                if (cap[f]) continue;
                votes.Clear();
                for (int k = 0; k < 3; k++) if (edges.TryGetValue((solid.Triangles[f * 3 + (k + 1) % 3], solid.Triangles[f * 3 + k]), out int g) && !cap[g]) votes[side[g]]++;
                for (int s = 0; s < 6; s++) if (s != side[f] && votes[s] >= 2 && normal[f][s / 2] * (s % 2 == 0 ? 1 : -1) > 0.42f) { side[f] = s; break; }
            }
        return side;
    }

    private Vector2 Uv(Vector3 p, int side)
    {
        // Whole repetitions along a piece, so that the picture goes on in the next one.
        float wide = _joins ? r.Width / MathF.Max(1, MathF.Round(r.Width / tile)) : tile;
        // The top of a bed is a single layer. Lines across it would look like the grain of wood.
        float flat = r.Rock == "sandstone" ? 0.14f : 1;
        var uv = side switch
        {
            0 => new Vector2(-p.Z / tile, -p.Y / tile),
            1 => new(p.Z / tile, -p.Y / tile),
            2 => new(p.X / wide, p.Z / tile * flat),
            3 => new(p.X / wide, -p.Z / tile * flat),
            4 => new((_joins ? p.X + r.Width / 2 : p.X) / wide, -p.Y / tile),
            _ => new(-p.X / wide, -p.Y / tile),
        };
        return uv + _shift + new Vector2(side * 0.37f, side is 2 or 3 ? 0.41f : 0);
    }

    // ---------------------------------------------------------------- light and shade

    private static readonly Vector3[] Ways = [.. Enumerable.Range(0, 28).Select(i => { float y = (i + 0.5f) / 28, a = i * 2.39996f, flat = MathF.Sqrt(1 - y * y); return new Vector3(flat * MathF.Cos(a), y, flat * MathF.Sin(a)); })];

    private float[] Shades(Solid solid, Vector3[] normals)
    {
        var probe = new SurfaceProbe(solid);
        var result = new float[solid.Points.Count];
        Parallel.For(0, result.Length, Geo.Threads, v => result[v] = Open(probe, solid.Points[v], normals[v]));
        return result;
    }

    /// <summary>How much of the light from all around reaches a place: 1 in the open, less in cracks, under ledges and near the ground.</summary>
    private float Open(SurfaceProbe probe, Vector3 p, Vector3 n)
    {
        float size = Math.Clamp(r.Height * 0.3f, 0.01f, 1), sum = 0, all = 0;
        Vector3 side = Vector3.Normalize(MathF.Abs(n.Y) < 0.9f ? Vector3.Cross(n, Vector3.UnitY) : Vector3.Cross(n, Vector3.UnitX)), other = Vector3.Cross(n, side), from = p + n * (size * 0.02f);
        foreach (var w in Ways)
        {
            var way = side * w.X + n * w.Y + other * w.Z;
            float weight = w.Y + 0.15f, far = probe.Ray(from, way, size * 12);
            // Things farther away matter less.
            float clear = float.IsInfinity(far) ? 1 : Geo.Smooth(0, 1, far / (far + size * 2));
            if (way.Y < -0.05f && !kind.Whole) { float ground = -MathF.Max(from.Y, 0) / way.Y; clear = MathF.Min(clear, 0.35f + 0.65f * Geo.Smooth(0, size * 4, ground)); }
            sum += clear * weight;
            all += weight;
        }
        return sum / all;
    }

    /// <summary>Positive on ridges and corners, negative in hollows.</summary>
    private static float[] Bulges(Solid solid, Vector3[] normals)
    {
        var sum = new float[solid.Points.Count];
        var count = new int[sum.Length];
        for (int t = 0; t < solid.Triangles.Count; t++)
        {
            int a = solid.Triangles[t], b = solid.Triangles[t % 3 == 2 ? t - 2 : t + 1];
            sum[a] -= Vector3.Dot(Geo.Normal(solid.Points[b] - solid.Points[a]), normals[a]);
            count[a]++;
        }
        for (int i = 0; i < sum.Length; i++) sum[i] /= Math.Max(count[i], 1);
        return sum;
    }

    // ---------------------------------------------------------------- colour

    private static readonly Vector3 SnowColor = Geo.Linear(0xF1F5FA), Weed = Geo.Linear(0x2F3322);
    private Vector3 MossDark => Geo.Linear(_type.MossDark);
    private Vector3 MossLight => Geo.Linear(_type.MossLight);
    private Vector3 Soil => Geo.Linear(_type.Soil);

    /// <summary>How well moss and snow do at a place. What is above 0 is covered.</summary>
    private (float Moss, float Snow) Growth(Vector3 p, Vector3 n, float open)
    {
        // On top, in hollows and on the shady side.
        float moss = r.Moss <= 0 ? -1 : n.Y * 0.75f + (1 - open) * 0.5f - n.Z * 0.12f + Patch(p, 0.22f, 4) * 0.7f - (1.15f - r.Moss * 1.35f) - 0.4f * Geo.Smooth(r.Tide * 1.5f + 0.01f, r.Tide, p.Y);
        // Nothing grows on what lay in the ground.
        float under = kind.Mined ? Geo.Smooth(0.25f, 0, p.Y / MathF.Max(shape.Max.Y, 0.5f)) * 3 : 0;
        return (moss - under, r.Snow <= 0 ? -1 : n.Y + Patch(p, 0.25f, 7) * 0.35f - (1.12f - r.Snow) - under);
    }

    /// <summary>Colour of the cover, and as its alpha how much of it there is: from one half on it shows, first in tufts, then everywhere.</summary>
    private uint Covered(Vector3 p, Vector3 n, float open)
    {
        var (moss, snow) = Growth(p, n, open);
        bool white = r.Snow > 0;
        float much = white ? snow : moss, alpha = Math.Clamp(0.72f + much * 2.2f, 0, 1);
        var c = white ? SnowColor * Geo.Lerp(1, open, 0.5f) : Vector3.Lerp(MossDark, MossLight, Math.Clamp(0.5f + Patch(p, 0.1f, 5), 0, 1)) * (r.Style == Style.Stylized ? 1.15f : 1) * (1 - 0.45f * r.Wet) * Geo.Lerp(1, open, 0.8f);
        return Pack(c / RockTexture.Mean) & 0xFFFFFF | (uint)(alpha * 255 + 0.5f) << 24;
    }

    // Patches belong to the piece in its middle and to the family at its ends.
    private float Patch(Vector3 p, float grain, int salt)
    {
        float own = geology.Own(p), size = MathF.Max(r.Height, MathF.Min(r.Width, r.Depth));
        return own >= 1 ? Noise.Fractal(p / (size * grain), _seed + salt, 3) : Geo.Lerp(Noise.Fractal(new Vector3(0, p.Y, p.Z) / (size * grain), _family + salt, 3), Noise.Fractal(p / (size * grain), _seed + salt, 3), own);
    }

    /// <summary>Where a crystal is rooted: the end nearer to the middle of the heap, or for a geode the one farther out.</summary>
    private Vector3 RootOf(Stone s) => r.Kind == "geode" ? s.Centre + (s.Centre - shape.Heap!.Stones[0].Centre) * 4 : new(0, -r.Height, 0);

    private uint Color(Vector3 p, Vector3 n, float open, float bulge, int face)
    {
        var stone = _marks is null ? null : shape.Heap!.Stones[_marks[face].Stone];
        bool bold = r.Style != Style.Realistic;
        float size = MathF.Max(r.Height, MathF.Min(r.Width, r.Depth));
        float Patch(float grain, int salt) => this.Patch(p, grain, salt);
        // The skin on top draws the edge of moss and snow. Under it the rock has their colour only where they are thick.
        var (moss, snow) = Growth(p, n, open);
        float inside = _flat ? -0.05f : 0.02f;

        Vector3 light = Geo.Linear(_type.Light), dark = Geo.Linear(_type.Dark), stain = Geo.Linear(_type.Stain);
        Vector3 c = Vector3.Lerp(dark, light, Math.Clamp(0.55f + Patch(0.45f, 1) * (0.5f + r.Colors), 0, 1));
        if (r.Color.Length > 0 && int.TryParse(r.Color.TrimStart('#'), System.Globalization.NumberStyles.HexNumber, null, out int own_)) { var wish = Geo.Linear(own_); float tone = (c.X + c.Y + c.Z) / (light.X + light.Y + light.Z); c = wish * tone; stain = Vector3.Lerp(wish, stain, 0.35f); }
        var (layer, _) = geology.LayerAt(stone is null ? p : new(0, stone.Centre.Y + stone.Tone * 37 % 1 * r.Height, 0));
        if (_type.Bands.Length > 0) c = Vector3.Lerp(c, Geo.Linear(_type.Bands[Math.Min((int)(layer * _type.Bands.Length), _type.Bands.Length - 1)]), (0.25f + r.Colors * 0.65f) * (0.3f + 0.7f * MathF.Min(1, r.Layers * 1.5f)) * (stone is null ? 1 : 0.5f));
        else c *= 1 + (layer - 0.5f) * 0.3f * r.Layers;
        c = Vector3.Lerp(c, stain, Geo.Smooth(0.05f, 0.45f, Patch(0.3f, 2)) * _type.Stains * r.Colors * 1.5f);
        // One basalt column differs from the next.
        if (kind.Id == "basalt_columns") c *= 0.88f + 0.24f * Noise.Random((int)MathF.Round(p.Y * 40), 0, 0, _seed);

        if (stone is not null) c *= stone.Soil ? 0.8f : stone.Tone * stone.Tone;
        if (stone is { Soil: true }) c = Vector3.Lerp(c, Soil, 0.55f);

        // Corners are worn to fresh stone, dirt stays in hollows.
        c = bulge > 0 ? Vector3.Lerp(c, Vector3.Min(light * 1.25f + new Vector3(0.03f), new(0.9f)), Geo.Smooth(0.08f, bold ? 0.45f : 0.6f, bulge) * (bold ? 0.6f : 0.3f)) : c * (1 + MathF.Max(bulge, -0.6f) * 0.5f);
        if (bold) c = Vector3.Lerp(new((c.X + c.Y + c.Z) / 3), c, 1.18f) * Geo.Lerp(0.8f, 1.12f, Math.Clamp((p.Y - (kind.Mined ? shape.Min.Y : 0)) / r.Height, 0, 1));
        if (kind.Mined) c = Ore(p, c);
        else if (!kind.Floats) c = Vector3.Lerp(c, Soil, Geo.Smooth(0.10f, -0.02f, p.Y / size) * 0.4f * (1 - Geo.Smooth(0, 0.1f, r.Tide)));

        float up = n.Y;
        if (r.Lichen > 0) c = Vector3.Lerp(c, Geo.Linear(_type.Lichen), Geo.Smooth(0.34f, 0.52f, Patch(0.14f, 3) + r.Lichen * 0.42f + up * 0.05f - (kind.Mined ? Geo.Smooth(0.2f, 0, p.Y / size) : 0)) * 0.35f * MathF.Min(1, r.Lichen * 3));
        if (r.Moss > 0)
        {
            c = Vector3.Lerp(c, Vector3.Lerp(MossDark, MossLight, Math.Clamp(0.5f + Patch(0.1f, 5), 0, 1)), Geo.Smooth(inside, inside + 0.13f, moss));
        }
        if (r.Tide > 0)
        {
            float line = r.Tide * (1 + Patch(0.2f, 6) * 0.35f), below = Geo.Smooth(line * 1.12f, line * 0.85f, p.Y);
            c = Vector3.Lerp(c, c * 0.5f, below);
            c = Vector3.Lerp(c, Weed, below * Geo.Smooth(line * 0.75f, line * 0.4f, p.Y) * 0.55f);
        }
        c *= 1 - 0.45f * r.Wet;
        if (r.Snow > 0) { c = Vector3.Lerp(c, SnowColor, Geo.Smooth(inside, inside + 0.12f, snow)); open = Geo.Lerp(open, 1, 0.4f); }
        c *= Geo.Lerp(1, open, bold ? 0.75f : 0.85f);
        if (!_flat) c /= RockTexture.Mean;
        return Pack(c);
    }

    /// <summary>Rock near the ore has taken on some of its colour. Low-poly rocks have whole faces of it, and no finer veins.</summary>
    private Vector3 Ore(Vector3 p, Vector3 c)
    {
        var mineral = Mineral.Get(r.Mineral);
        if (mineral.Stain < 0 || _bands.Length == 0) return c;
        float near = _bands.Min(b => MathF.Abs(b.Far(p)) / b.Wide);
        return Vector3.Lerp(c, Geo.Linear(mineral.Stain), Geo.Smooth(3.2f, 0.8f, near) * (fresh ? 0.65f : 0.5f));
    }

    // ---------------------------------------------------------------- veins

    /// <summary>A vein: a slightly wavy layer through the whole rock.</summary>
    private readonly record struct Band(Vector3 Plane, float At, float Wide, float Size, int Seed)
    {
        /// <summary>How far a place is from the middle of the vein.</summary>
        public float Far(Vector3 p) => Vector3.Dot(p, Plane) - At + Noise.Fractal(p / (Size * 0.4f), Seed, 2) * Size * 0.09f;
    }

    private static Band[] BandsOf(RockRecipe r, RockKind kind, Shape shape, bool fresh)
    {
        if (r.Vein <= 0 || kind.Heaped) return [];
        var random = Rng.For(r.Seed, "veins");
        int seed = (int)(uint)Rng.Key(r.Seed, "colours"), count = kind.Mined ? 2 + (int)(r.Vein * 3.99f) : 1 + (int)(r.Vein * 4);
        float size = MathF.Max(r.Height, MathF.Min(r.Width, r.Depth)), turn = random.Between(0, MathF.Tau), middle = kind.Mined ? (shape.Min.Y + shape.Max.Y) / 2 : r.Height * 0.5f;
        float share = kind.Mined ? (0.036f + 0.055f * r.Vein) * (fresh ? 1.35f : 1) : 0.018f + 0.04f * r.Vein;
        var bands = new Band[count];
        for (int i = 0; i < count; i++)
        {
            float a = turn + random.Around(0.35f) + (i == 2 ? 1.4f : 0), dip = random.Between(0.35f, 0.9f), wide = size * share * random.Between(0.6f, 1.3f);
            var plane = Vector3.Normalize(new Vector3(MathF.Cos(a) * dip, 1 - dip * 0.6f, MathF.Sin(a) * dip));
            bands[i] = new(plane, Vector3.Dot(plane, new(0, middle, 0)) + ((i + 0.5f) / count - 0.5f) * size * (kind.Mined ? 1.1f : 0.85f) + random.Around(size * 0.08f), wide, size, seed + 40 + i);
        }
        return bands;
    }

    /// <summary>Whether a place is inside a vein.</summary>
    public bool InOre(Vector3 p) => _bands.Any(b => MathF.Abs(b.Far(p)) < b.Wide);

    private static uint Pack(Vector3 linear)
    {
        static uint Byte(float v) => (uint)Math.Clamp(v * 255 + 0.5f, 0, 255);
        return Byte(linear.X) | Byte(linear.Y) << 8 | Byte(linear.Z) << 16 | 0xFF000000;
    }
}
