using System.Numerics;

namespace BadRocks.Core.Kinds;

/// <summary>Rocks that lie on the ground.</summary>
internal static class Loose
{
    public static readonly RockKind Boulder = new("boulder", "Boulder", "Loose", "A single large rock, partly in the ground")
    {
        Rock = "granite", Budget = 600, Collision = Collision.Convex, Uses = [.. RockKind.Wear, "tide"],
        Usual = r => r with { Width = 2.4f, Height = 1.4f, Depth = 2f, Slope = 15, Lichen = 0.3f },
        Sunk = 0.3f, Make = (r, deep) => Lump(r, deep, 12, 0.56f, 0.86f),
    };

    public static readonly RockKind Cobble = new("cobble", "River cobble", "Loose", "Rolled smooth by a river")
    {
        Smooth = true, Rock = "granite", Budget = 130, Collision = Collision.Convex, Uses = ["rounding", "roughness", "chips"],
        Usual = r => r with { Width = 0.28f, Height = 0.13f, Depth = 0.2f, Slope = 5, Lichen = 0, Colors = 0.6f },
        Fix = r => r with { Rounding = 0.95f, Chips = 0, Fractures = 0, Layers = 0, Pits = 0, Roughness = 0.25f },
        Sunk = 0.12f, Make = (r, deep) => Lump(r, deep, 7, 0.75f, 1f),
    };

    public static readonly RockKind Slab = new("slab", "Slab", "Loose", "A flat piece split along a layer")
    {
        Rock = "slate", Budget = 320, Collision = Collision.Convex, Uses = [.. RockKind.Wear],
        Usual = r => r with { Width = 1.9f, Height = 0.28f, Depth = 1.4f, Slope = 8, Tilt = 2 },
        Fix = r => r with { LayerHeight = MathF.Max(0.02f, MathF.Round(r.Height * 0.3f, 2)), Pits = 0 },
        Make = (r, deep) =>
        {
            var random = Rng.For(r.Seed, "slab");
            float size = r.Height + deep, wear = MathF.Min(r.Width, r.Depth) * 0.35f;
            var geology = new Geology(r, -deep, r.Height, wear);
            int sides = 5 + (int)(random.Next() * 3);
            var cuts = new Vector4[sides];
            float start = random.Between(0, MathF.Tau);
            for (int i = 0; i < sides; i++)
            {
                float a = start + (i + random.Around(0.28f)) * MathF.Tau / sides;
                var n = new Vector3(MathF.Cos(a) / (r.Width / 2), random.Around(0.12f) / size, MathF.Sin(a) / (r.Depth / 2));
                float length = n.Length();
                cuts[i] = new(n / length, random.Between(0.78f, 0.97f) / length);
            }
            float lean = random.Around(0.03f), leanZ = random.Around(0.03f), round = Geo.Lerp(0.02f, 0.9f, r.Rounding) * MathF.Min(size, wear);
            return new Shape
            {
                Min = new(-r.Width / 2, -deep, -r.Depth / 2), Max = new(r.Width / 2, r.Height, r.Depth / 2), Loose = geology.Reach, Geology = geology,
                Field = p =>
                {
                    float side = float.MinValue, worn = geology.Worn(p);
                    foreach (var c in cuts) side = Geo.SmoothMax(side, Vector3.Dot(p, new(c.X, c.Y, c.Z)) - c.W, round);
                    // The flat sides follow a layer, so they wear much less than the edges.
                    float top = p.Y - r.Height - p.X * lean - p.Z * leanZ + MathF.Min(worn, size) * 0.12f;
                    return MathF.Max(Geo.SmoothMax(side + worn, top, round * 0.5f), -deep - p.Y);
                },
            };
        },
    };

    /// <summary>A round body with flat faces cut from it.</summary>
    private static Shape Lump(RockRecipe r, float deep, int faces, float near, float far)
    {
        var random = Rng.For(r.Seed, "lump");
        float tall = r.Height + deep;
        Vector3 half = new(r.Width / 2, tall / 2, r.Depth / 2), middle = new(0, r.Height - tall / 2, 0);
        float size = MathF.Min(half.X, MathF.Min(half.Y * 1.2f, half.Z)) * 2;
        var geology = new Geology(r, -deep, r.Height, size * 0.72f, false, Geo.Smooth(0.5f, 1, r.Fractures) * 0.8f + 0.2f);
        var cuts = new Vector4[faces];
        for (int i = 0; i < faces; i++)
        {
            // Spread evenly over the sphere, then shaken.
            float y = 1 - 2 * (i + 0.5f) / faces, a = i * 2.39996f + random.Around(0.5f), flat = MathF.Sqrt(1 - y * y);
            var n = Vector3.Normalize(new Vector3(flat * MathF.Cos(a), y, flat * MathF.Sin(a)) + new Vector3(random.Around(0.3f), random.Around(0.3f), random.Around(0.3f)));
            float offset = Geo.Lerp(random.Between(near, far), 1, r.Rounding * r.Rounding);
            var metric = n / half;
            cuts[i] = new(Vector3.Normalize(metric), offset / metric.Length());
        }
        float square = Geo.Lerp(2.6f, 2.05f, Geo.Smooth(0.7f, 0.95f, r.Rounding));
        float round = Geo.Lerp(0.03f, 0.6f, r.Rounding * r.Rounding) * size * 0.5f, least = MathF.Min(half.X, MathF.Min(half.Y, half.Z));
        return new Shape
        {
            Min = middle - half, Max = middle + half, Loose = geology.Reach + size * 0.1f, Geology = geology,
            Field = p =>
            {
                var q = p - middle;
                var unit = Vector3.Abs(q / half);
                // Between a ball and a box.
                float d = (MathF.Pow(MathF.Pow(unit.X, square) + MathF.Pow(unit.Y, square) + MathF.Pow(unit.Z, square), 1 / square) - 1) * least;
                foreach (var c in cuts) d = Geo.SmoothMax(d, Vector3.Dot(q, new(c.X, c.Y, c.Z)) - c.W, round);
                return MathF.Max(d + geology.Worn(p), -deep - p.Y);
            },
        };
    }
}
