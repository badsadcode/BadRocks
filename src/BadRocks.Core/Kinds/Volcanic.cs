using System.Numerics;

namespace BadRocks.Core.Kinds;

/// <summary>What lava leaves behind.</summary>
internal static class Volcanic
{
    public static readonly RockKind Columns = new("basalt_columns", "Basalt columns", "Volcanic", "Lava that shrank into columns as it cooled, as on the Giant's Causeway")
    {
        Rock = "basalt", Budget = 1100, Uses = ["column", "steps", "taper", "tide"],
        Usual = r => r with { Width = 4.4f, Height = 3, Depth = 3.6f, Slope = 20, Column = 0.52f, Steps = 0.45f, Taper = 0.5f, Lichen = 0.25f },
        Make = (r, deep) => new Shape { Min = new(-r.Width / 2, -deep, -r.Depth / 2), Max = new(r.Width / 2, r.Height, r.Depth / 2), Solid = Build(r, deep), Geology = new(r with { Layers = 0 }, -deep, r.Height, 1) },
    };

    private readonly record struct Corner(Vector2 At, long Key, int Left, int Right);

    /// <summary>
    /// The columns are the cells around points on a shaken honeycomb grid. Only what can be seen is built: tops, and walls from one top
    /// up to the next higher one. All columns share their corners, so the result is one closed surface.
    /// </summary>
    private static Solid Build(RockRecipe r, float deep)
    {
        var random = Rng.For(r.Seed, "columns");
        float wide = MathF.Max(MathF.Min(r.Column * (r.Style == Style.LowPoly ? 1.4f : 1), MathF.Min(r.Width, r.Depth) / 2), MathF.Max(r.Width, r.Depth) / 26), row = wide * 0.866f;
        int nx = (int)(r.Width / wide) + 6, nz = (int)(r.Depth / row) + 6;
        int seed = (int)(uint)Rng.Key(r.Seed, "column shapes");
        var centre = new Vector2[nx * nz];
        for (int j = 0; j < nz; j++)
            for (int i = 0; i < nx; i++)
            {
                float shake = wide * 0.24f, a = Noise.Random(i, j, 0, seed) * MathF.Tau, d = MathF.Sqrt(Noise.Random(i, j, 1, seed)) * shake;
                centre[j * nx + i] = new Vector2((i - (nx - 1) / 2f + (j & 1) * 0.5f - 0.25f) * wide, (j - (nz - 1) / 2f) * row) + new Vector2(MathF.Cos(a), MathF.Sin(a)) * d;
            }

        // High at one side, lower towards the others.
        float side = random.Between(0, MathF.Tau), floor = -deep;
        Vector2 peak = new Vector2(MathF.Cos(side), MathF.Sin(side)) * 0.3f;
        var height = new float[centre.Length];
        Array.Fill(height, floor);
        for (int n = 0; n < centre.Length; n++)
        {
            int i = n % nx, j = n / nx;
            if (i < 2 || j < 2 || i >= nx - 2 || j >= nz - 2) continue;
            var unit = new Vector2(centre[n].X / (r.Width / 2 - wide * 0.5f), centre[n].Y / (r.Depth / 2 - wide * 0.5f));
            float edge = unit.Length() + Noise.At(new Vector3(unit * 1.6f, 0), seed + 1) * 0.16f;
            if (edge > 0.96f) continue;
            float slope = Math.Clamp(Vector2.Distance(unit, peak) / 1.3f, 0, 1);
            height[n] = MathF.Max(r.Height * 0.12f, r.Height * (1 - r.Taper * MathF.Pow(slope, 1.4f)) - (Noise.Random(i, j, 2, seed) * 0.8f + (Noise.Random(i, j, 3, seed) < 0.14f ? 1 : 0)) * r.Steps * MathF.Min(r.Height * 0.3f, wide * 1.5f));
        }
        float top = height.Max();
        if (top <= floor) height[nz / 2 * nx + nx / 2] = top = r.Height;
        for (int n = 0; n < height.Length; n++) if (height[n] > floor) height[n] *= r.Height / top;

        var cells = new List<Corner>?[centre.Length];
        List<Corner> Cell(int n) => cells[n] ??= Around(n);
        // Neighbours are never almost level: either a step that can be seen, or none at all.
        float least = MathF.Min(0.05f, r.Height * 0.02f) * (0.4f + r.Steps);
        for (int pass = 0; pass < 6; pass++)
            for (int n = 0; n < height.Length; n++)
                if (height[n] > floor)
                    foreach (var c in Cell(n)) if (height[c.Right] > floor && c.Right != n && MathF.Abs(height[n] - height[c.Right]) < least) height[height[n] < height[c.Right] ? n : c.Right] -= least;

        var points = new List<Vector3>();
        var triangles = new List<int>();
        var known = new Dictionary<(long, float), int>();
        for (int n = 0; n < height.Length; n++)
        {
            if (height[n] <= floor) continue;
            var corners = Cell(n);
            Fan(corners.Select(c => Point(c, height[n])).ToList(), false);
            Fan(corners.Select(c => Point(c, floor)).ToList(), true);
            for (int k = 0; k < corners.Count; k++)
            {
                Corner a = corners[k], b = corners[(k + 1) % corners.Count];
                float low = height[a.Right], high = height[n];
                if (low >= high) continue;
                // Third columns that end somewhere along the two upright edges of this wall.
                List<int> left = [Point(a, low)], right = [Point(b, low)];
                if (height[a.Left] is var h && h > low && h < high) left.Add(Point(a, h));
                if (height[b.Right] is var g && g > low && g < high) right.Add(Point(b, g));
                left.Add(Point(a, high));
                right.Add(Point(b, high));
                for (int i = 0, j = 0; i < left.Count - 1 || j < right.Count - 1;)
                {
                    bool goLeft = j == right.Count - 1 || i < left.Count - 1 && points[left[i + 1]].Y <= points[right[j + 1]].Y;
                    if (goLeft) { triangles.AddRange([left[i], left[i + 1], right[j]]); i++; } else { triangles.AddRange([left[i], right[j + 1], right[j]]); j++; }
                }
            }
        }
        return new Solid(points, triangles).Largest();

        int Point(Corner c, float y)
        {
            if (known.TryGetValue((c.Key, y), out int at)) return at;
            points.Add(new(c.At.X, y, c.At.Y));
            return known[(c.Key, y)] = points.Count - 1;
        }

        void Fan(List<int> ring, bool down) { for (int k = 2; k < ring.Count; k++) triangles.AddRange(down ? [ring[0], ring[k - 1], ring[k]] : [ring[0], ring[k], ring[k - 1]]); }

        // Cuts a large square down to what is nearer to this point than to any other. Each corner knows the neighbours on both sides.
        List<Corner> Around(int n)
        {
            float far = wide * 4;
            var o = centre[n];
            var ring = new List<(Vector2 At, int Edge)> { (o + new Vector2(-far, -far), -1), (o + new Vector2(far, -far), -2), (o + new Vector2(far, far), -3), (o + new Vector2(-far, far), -4) };
            int i0 = n % nx, j0 = n / nx;
            for (int j = Math.Max(0, j0 - 2); j <= Math.Min(nz - 1, j0 + 2); j++)
                for (int i = Math.Max(0, i0 - 2); i <= Math.Min(nx - 1, i0 + 2); i++)
                {
                    int m = j * nx + i;
                    if (m == n) continue;
                    Vector2 way = centre[m] - o, middle = (centre[m] + o) / 2;
                    var cut = new List<(Vector2, int)>();
                    for (int k = 0; k < ring.Count; k++)
                    {
                        var (a, edge) = ring[k];
                        var b = ring[(k + 1) % ring.Count].At;
                        float da = Vector2.Dot(a - middle, way), db = Vector2.Dot(b - middle, way);
                        if (da <= 0) { cut.Add((a, edge)); if (db > 0) cut.Add((Vector2.Lerp(a, b, da / (da - db)), m)); }
                        else if (db <= 0) cut.Add((Vector2.Lerp(a, b, da / (da - db)), edge));
                    }
                    ring = cut;
                }
            var corners = new List<Corner>();
            for (int k = 0; k < ring.Count; k++)
            {
                // The wall that starts at corner k belongs to the neighbour noted there; the one before it ends here.
                int right = ring[k].Edge, left = ring[(k + ring.Count - 1) % ring.Count].Edge;
                if (right < 0 || left < 0) throw new InvalidOperationException("A column has no neighbours.");
                int[] three = [n, left, right];
                Array.Sort(three);
                corners.Add(new(Middle(centre[three[0]], centre[three[1]], centre[three[2]]), ((long)three[0] << 40) | ((long)three[1] << 20) | (long)three[2], left, right));
            }
            return corners;
        }

        static Vector2 Middle(Vector2 a, Vector2 b, Vector2 c)
        {
            double bx = b.X - a.X, by = b.Y - a.Y, cx = c.X - a.X, cy = c.Y - a.Y, d = 2 * (bx * cy - by * cx), bb = bx * bx + by * by, cc = cx * cx + cy * cy;
            return new((float)(a.X + (cy * bb - by * cc) / d), (float)(a.Y + (bx * cc - cx * bb) / d));
        }
    }
}
