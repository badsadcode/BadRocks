using System.Numerics;

namespace BadRocks.Core.Kinds;

/// <summary>Rocks with a way through.</summary>
internal static class Openings
{
    public static readonly RockKind Arch = new("arch", "Stone arch", "Openings", "A fin of rock with a hole worn through it")
    {
        Rock = "sandstone", Budget = 1300, Uses = [.. RockKind.Wear, "opening", "taper", "tide"],
        Usual = r => r with { Width = 9, Height = 6.5f, Depth = 2.8f, Slope = 20, Opening = 0.6f, Taper = 0.35f, Lichen = 0.15f, Tilt = 4 },
        Make = (r, deep) =>
        {
            var random = Rng.For(r.Seed, "arch");
            // Half the width and the full height of the opening, and what is left above it.
            float wide = r.Width / 2 * (0.18f + r.Opening * 0.6f), high = r.Height * (0.3f + r.Opening * 0.52f), crown = r.Height - high, leg = r.Width / 2 - wide;
            // One leg is a heavy buttress, the other one is nearly worn through.
            float heavy = random.Next() < 0.5f ? -1 : 1, shift = -heavy * random.Between(0.2f, 0.5f) * leg, thin = MathF.Min(MathF.Min(crown, r.Depth), leg);
            var geology = new Geology(r, -deep, r.Height, MathF.Max(thin * 0.95f, r.Height * 0.06f));
            int seed = (int)(uint)Rng.Key(r.Seed, "arch");
            float round = Geo.Lerp(0.06f, 0.6f, r.Rounding) * thin * 0.6f, least = thin * 0.5f, skew = random.Around(0.3f), lean = random.Around(0.16f), slim = r.Depth * 0.28f;

            // Rock has fallen out of the opening along cracks, so it has corners, and no two sides are alike.
            const int breaks = 6;
            var cuts = new (Vector2 Way, float Far)[breaks];
            float middle = high * 0.35f;
            for (int i = 0; i < breaks; i++)
            {
                float a = MathF.PI * i / (breaks - 1) + (i is 0 or breaks - 1 ? random.Around(0.1f) : random.Around(0.24f)), c = MathF.Cos(a), s = MathF.Sin(a);
                cuts[i] = (new(c, s), MathF.Sqrt(wide * c * wide * c + (high - middle) * s * (high - middle) * s) * random.Between(0.86f, 1.12f));
            }
            // A bite where a block came down last.
            float bite = random.Between(0.7f, 2.4f), large = random.Between(0.28f, 0.42f) * MathF.Min(wide, high);
            var bitten = new Vector2(MathF.Cos(bite) * wide * 0.8f, MathF.Sin(bite) * (high - middle) * 0.82f);
            // The skyline steps down from the heavy side.
            float drop = random.Between(0.1f, 0.26f), step = random.Between(-0.1f, 0.45f), foot = random.Between(0.1f, 0.2f);
            return new Shape
            {
                Min = new(-r.Width / 2, -deep, -r.Depth / 2), Max = new(r.Width / 2, r.Height, r.Depth / 2), Loose = geology.Reach + r.Depth * 0.2f, Geology = geology,
                Field = p =>
                {
                    float y = MathF.Max(p.Y, 0), up = Math.Clamp(y / r.Height, 0, 1), side = p.X / (r.Width / 2) * heavy, grain = r.Width * 0.28f;
                    float wander = Noise.At(new Vector3(p.X, y, p.Z * 0.6f) / grain, seed), other = Noise.At(new Vector3(p.X, y, p.Z * 0.6f) / grain, seed + 1);
                    var at = new Vector2(p.X - shift - skew * p.Z - lean * y + wander * wide * 0.16f, y - middle + other * high * 0.09f * MathF.Min(up * 3, 1));

                    // Wind and sand open the hole towards both sides.
                    float open = 0.1f * thin * Geo.Bell(1 - MathF.Min(MathF.Abs(p.Z) / (r.Depth * 0.6f), 1)), hole = float.MinValue;
                    foreach (var (way, far) in cuts) hole = Geo.SmoothMax(hole, Vector2.Dot(at, way) - far, MathF.Min(wide, high) * (0.1f + r.Rounding * 0.3f));
                    hole = Geo.SmoothMin(hole, Vector2.Distance(at, bitten) - large, large * 0.4f) - open;

                    // Broad at the foot, narrow above, more so on the light side.
                    float flare = r.Taper * (side > 0 ? 0.35f : 0.8f) * MathF.Pow(up, 0.7f);
                    float ends = MathF.Abs(p.X) - r.Width / 2 * (1 - flare * 0.6f) + (0.5f + 0.5f * other) * leg * 0.3f * up;
                    float top = p.Y - r.Height * (1 - drop * Geo.Smooth(0.25f, -0.15f, side - step + 0.3f) - (0.12f + r.Taper * 0.4f) * MathF.Pow(MathF.Abs(side), 3) - 0.05f * (1 + wander));
                    float curve = Noise.At(new Vector3(p.X, 0, 0) / (r.Width * 0.4f), seed + 2) * r.Depth * 0.14f;
                    float thick = r.Depth / 2 * (0.8f + 0.14f * side - r.Taper * 0.3f * up + 0.2f * Noise.At(new Vector3(p.X, y * 0.7f, 0) / (grain * 1.3f), seed + 3) + foot * Geo.Smooth(0.3f, 0, up));
                    float faces = MathF.Abs(p.Z - curve) - MathF.Max(thick, slim);
                    float fin = Geo.SmoothMax(Geo.SmoothMax(ends, faces, round), top, round);
                    // Whatever has broken off, a band of rock around the opening still stands.
                    float band = MathF.Max(MathF.Max(hole - least, faces), MathF.Max(MathF.Abs(p.X) - r.Width / 2, p.Y - r.Height));
                    return MathF.Max(Geo.SmoothMax(Geo.SmoothMin(fin, band, round * 0.5f), -hole, round) + geology.Worn(p), -deep - p.Y);
                },
            };
        },
    };
}
