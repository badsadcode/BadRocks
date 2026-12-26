using System.Numerics;

namespace BadRocks.Core.Kinds;

/// <summary>Formations that stand on land.</summary>
internal static class Standing
{
    public static readonly RockKind Cliff = new("cliff", "Cliff piece", "Standing", "Part of a rock face. Pieces of one family fit together at both ends")
    {
        Rock = "limestone", Budget = 1000, Joins = true, Uses = [.. RockKind.Wear, "taper", "undercut", "bend", "family", "closed"],
        Usual = r => r with { Width = 8, Height = 6, Depth = 3.6f, Slope = 25, Taper = 0.35f, Undercut = 0.15f, Moss = 0.3f, Lichen = 0.2f, Tilt = 5 },
        Make = (r, deep) => Face(r, deep),
    };

    public static readonly RockKind Window = new("cliff_window", "Window", "Openings", "A cliff piece with a hole worn through, high up. It fits other cliff pieces")
    {
        Rock = "limestone", Budget = 1300, Joins = true, Uses = [.. Cliff.Uses, "opening"],
        Usual = r => Cliff.Usual(r) with { Opening = 0.5f, Closed = 1 },
        Make = (r, deep) =>
        {
            var random = Rng.For(r.Seed, "window");
            float wide = MathF.Min(r.Width * 0.26f, r.Height * 0.42f) * (0.4f + r.Opening * 0.6f), high = r.Height * (0.12f + r.Opening * 0.17f), lean = random.Around(0.4f), skew = random.Around(0.25f);
            var at = new Vector2(random.Around(r.Width * 0.04f), r.Height * 0.56f);
            int seed = (int)(uint)Rng.Key(r.Seed, "window");
            return Face(r, deep, p =>
            {
                var q = new Vector2(p.X, p.Y) - at;
                q.X += -q.Y * lean - p.Z * skew + Noise.At(p / (high * 1.1f), seed) * wide * 0.3f;
                q.Y += Noise.At(p / (high * 1.1f), seed + 1) * high * 0.25f;
                q = Vector2.Abs(q / new Vector2(wide, high));
                // Between a circle and a diamond, wider towards both sides.
                return (MathF.Pow(MathF.Pow(q.X, 1.7f) + MathF.Pow(q.Y, 1.7f), 1 / 1.7f) - 1) * MathF.Min(wide, high) - 0.1f * MathF.Abs(p.Z);
            });
        },
    };

    public static readonly RockKind Cave = new("sea_cave", "Cave mouth", "Openings", "A cliff piece with a cave at its foot. It fits other cliff pieces")
    {
        Rock = "limestone", Budget = 1300, Joins = true, Uses = [.. Cliff.Uses, "opening", "tide"],
        Usual = r => Cliff.Usual(r) with { Opening = 0.5f },
        Make = (r, deep) =>
        {
            var random = Rng.For(r.Seed, "cave");
            float wide = MathF.Min(r.Width * 0.3f, r.Height * 0.55f) * (0.45f + r.Opening * 0.6f), high = r.Height * (0.28f + r.Opening * 0.34f), end = -r.Depth * 0.36f, lean = random.Around(0.2f), turn = random.Around(0.2f);
            int seed = (int)(uint)Rng.Key(r.Seed, "cave");
            return Face(r, deep, p =>
            {
                // Smaller towards its end.
                float inside = Math.Clamp((r.Depth / 2 - p.Z) / (r.Depth / 2 - end), 0, 1.5f), size = 1 - 0.42f * inside * inside;
                var q = new Vector2(p.X - p.Y * lean - (r.Depth / 2 - p.Z) * turn + Noise.At(p / (high * 0.6f), seed) * wide * 0.3f, MathF.Max(p.Y, 0) + Noise.At(p / (high * 0.6f), seed + 1) * high * 0.18f) / new Vector2(wide, high) / size;
                float hole = (MathF.Pow(MathF.Pow(MathF.Abs(q.X), 2.2f) + MathF.Pow(MathF.Abs(q.Y), 1.8f), 0.5f) - 1) * MathF.Min(wide, high) * size;
                // Its floor is just below the ground.
                return MathF.Max(Geo.SmoothMax(hole, end - p.Z, r.Depth * 0.2f), -0.12f - p.Y);
            });
        },
    };

    /// <param name="carve">Distance to what is cut out of the middle.</param>
    private static Shape Face(RockRecipe r, float deep, Func<Vector3, float>? carve = null)
    {
        // Down to here a piece looks the same whatever its width, below it is only a plain root.
        float root = RockKind.Buried(r with { Slope = 0 });
        var geology = new Geology(r, -root, r.Height, MathF.Min(r.Height * 0.8f, r.Depth * 1.5f), true);
        int seed = (int)(uint)Rng.Key(r.Seed, "cliff"), family = (int)(uint)Rng.Key((ulong)r.Family, "cliff");
        float back = -r.Depth / 2, round = Geo.Lerp(0.05f, 0.5f, r.Rounding) * MathF.Min(r.Depth, r.Height) * 0.3f;
        float Field(Vector3 p, bool own)
        {
            float mine = own ? geology.Own(p) : 0;
            var q = new Vector3(own ? p.X : r.Width / 2, MathF.Max(p.Y, -root), p.Z);
            float up = Math.Clamp(p.Y / r.Height, 0, 1), y = MathF.Max(p.Y, 0);
            // Buttresses and gullies belong to the piece, the lean to the family.
            float bulge = mine > 0 ? Noise.At(new Vector3(p.X / (r.Height * 0.55f), y / (r.Height * 1.6f), 0), seed) * r.Depth * 0.55f * mine : 0;
            float plain = r.Depth / 2 - r.Depth * (0.12f + r.Taper * 0.6f * up), front = plain + bulge - r.Undercut * r.Depth * 0.22f * Geo.Bell((y - r.Height * 0.08f) / (r.Height * 0.16f));
            float worn = geology.Worn(q);
            // Gullies leave room to walk along the top.
            float face = Geo.SmoothMin(p.Z - front + worn, p.Z - plain + r.Depth * 0.2f, r.Depth * 0.08f);
            // The top is ground to walk on: it only undulates.
            float top = p.Y - r.Height + (Noise.At(new Vector3(0, 0, p.Z / r.Height * 2), family) + 0.8f + Noise.At(new Vector3(p.X, 0, p.Z) / (r.Height * 0.4f), seed) * mine) * r.Height * 0.022f + worn * 0.12f;
            float rock = MathF.Max(MathF.Max(Geo.SmoothMax(face, top, round), back - p.Z), -(own ? deep : root) - p.Y);
            return own && carve is not null && mine > 0 ? Geo.SmoothMax(rock, -carve(p) - (1 - mine) * r.Width, round * 0.5f) : rock;
        }
        return new Shape
        {
            Min = new(-r.Width / 2, -deep, back), Max = new(r.Width / 2, r.Height, r.Depth / 2 + r.Depth * 0.3f), Loose = geology.Reach, Geology = geology,
            Field = p => Field(p, true), End = p => Field(p, false),
        };
    }
}
