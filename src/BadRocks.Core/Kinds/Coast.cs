using System.Numerics;

namespace BadRocks.Core.Kinds;

/// <summary>Rocks that the sea has shaped.</summary>
internal static class Coast
{
    public static readonly RockKind Stack = new("sea_stack", "Sea stack", "Coast", "A tower that the sea has cut off from its cliff")
    {
        Rock = "sandstone", Budget = 1300, Uses = [.. RockKind.Wear, "taper", "undercut", "tide"],
        Usual = r => r with { Width = 6.5f, Height = 9.5f, Depth = 5.5f, Slope = 25, Taper = 0.45f, Undercut = 0.45f, Tide = 1, Moss = 0.35f, Lichen = 0.25f, Tilt = 6 },
        Make = (r, deep) =>
        {
            var random = Rng.For(r.Seed, "stack");
            float thin = MathF.Min(r.Width, r.Depth);
            var geology = new Geology(r with { Layers = r.Layers * 0.7f, Fractures = MathF.Min(1, r.Fractures * 1.3f + 0.1f), Chips = MathF.Min(1, r.Chips + 0.15f) }, -deep, r.Height, thin * 0.9f, false, 0.45f);
            const int sides = 7;
            var cuts = new (Vector2 Way, float Far, float Lean)[sides];
            float start = random.Between(0, MathF.Tau);
            for (int i = 0; i < sides; i++)
            {
                float a = start + (i + random.Around(0.3f)) * MathF.Tau / sides;
                var n = new Vector2(MathF.Cos(a) / (r.Width / 2), MathF.Sin(a) / (r.Depth / 2));
                float length = n.Length(), far = random.Between(0.8f, 1.0f) / length;
                cuts[i] = (n / length, far, r.Taper * far * random.Between(0.6f, 1.25f) / r.Height);
            }
            Vector2 slant = new(random.Around(0.3f), random.Around(0.3f)), ridge = new(random.Around(0.5f), random.Around(0.5f)), lean = new(random.Around(0.13f), random.Around(0.13f));
            // Pieces of the top have fallen into the sea and left shoulders at different heights.
            var falls = new (Vector2 Way, float Far, float From, float Slope)[3];
            float first = random.Between(0, MathF.Tau);
            for (int i = 0; i < falls.Length; i++)
            {
                float a = first + i * 2.4f + random.Around(0.5f);
                falls[i] = (new(MathF.Cos(a), MathF.Sin(a)), thin / 2 * random.Between(0.15f, 0.62f), r.Height * random.Between(0.42f, 0.86f), random.Between(0.1f, 0.6f));
            }
            float round = Geo.Lerp(0.04f, 0.4f, r.Rounding) * thin * 0.5f, notch = MathF.Max(r.Tide, r.Height * 0.09f);
            return new Shape
            {
                Min = new(-r.Width / 2, -deep, -r.Depth / 2), Max = new(r.Width / 2, r.Height, r.Depth / 2), Loose = geology.Reach + thin * 0.1f, Geology = geology,
                Field = p =>
                {
                    float y = MathF.Max(p.Y, 0);
                    var at = new Vector2(p.X, p.Z) - lean * y;
                    float side = float.MinValue;
                    foreach (var (way, far, narrow) in cuts) side = Geo.SmoothMax(side, Vector2.Dot(at, way) - far + narrow * y, round);
                    side += r.Undercut * thin * 0.16f * Geo.Bell((y - notch) / (notch * 1.5f));
                    foreach (var (way, far, from, slope) in falls)
                    {
                        float beyond = Vector2.Dot(at, way) - far;
                        side = Geo.SmoothMax(side, Geo.SmoothMin(beyond, (y - from + beyond * slope) * 0.8f, round * 0.5f), round * 0.6f);
                    }
                    // The foot that the waves have left standing.
                    side = Geo.SmoothMin(side, MathF.Max(side - r.Undercut * thin * 0.05f, y - notch * 0.35f), notch * 0.3f);
                    float worn = geology.Worn(p), top = p.Y - r.Height * 0.97f - MathF.Min(Vector2.Dot(at, slant), Vector2.Dot(at, ridge) + thin * 0.06f) + thin * 0.08f;
                    return MathF.Max(Geo.SmoothMax(side + worn, top + worn * 0.6f, round * 0.8f), -deep - p.Y);
                },
            };
        },
    };
}
