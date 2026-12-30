using System.Numerics;

namespace BadRocks.Core.Kinds;

/// <summary>Formations that no wind, water or frost on Earth would make. Some have hollows lined with a mineral that shines.</summary>
internal static class Alien
{
    private const string Family = "Alien";

    /// <summary>Grown or poured rather than broken: hardly any cracks and layers, whatever it is made of.</summary>
    private static RockRecipe Grown(RockRecipe r) => r with { Layers = 0, Fractures = 0, Chips = 0.12f, Pits = 0, Rounding = 0.7f, Roughness = 0.35f };
    private static readonly string[] Skin = ["chips", "rounding", "roughness", "pits"];

    /// <summary>Distance to a bent rod whose thickness changes along it.</summary>
    private static float Rod(Vector3 p, Vector3[] line, float[] wide)
    {
        float best = float.MaxValue;
        for (int i = 0; i + 1 < line.Length; i++)
        {
            Vector3 along = line[i + 1] - line[i], from = p - line[i];
            float t = Math.Clamp(Vector3.Dot(from, along) / MathF.Max(along.LengthSquared(), 1e-9f), 0, 1);
            best = MathF.Min(best, (from - along * t).Length() - Geo.Lerp(wide[i], wide[i + 1], t));
        }
        return best;
    }

    /// <summary>The foot goes straight down from where a shape meets the ground.</summary>
    private static Vector3 Up(Vector3 p) => p with { Y = MathF.Max(p.Y, 0) };

    /// <summary>What stands in the ground may be as deep there as its width asks for, but no wider. Above the ground it is free to spread.</summary>
    private static Shape Standing(RockRecipe r, float deep, Geology geology, float loose, Func<Vector3, float> field)
    {
        float w = r.Width / 2, d = r.Depth / 2, thin = MathF.Min(w, d);
        bool square = RockKind.Get(r.Kind).Square;
        return Shapes.Of(r, deep, geology, loose, p => square ? field(p) : MathF.Max(field(p), (new Vector2(p.X / w, p.Z / d).Length() - 0.99f) * thin * 0.7f - MathF.Max(p.Y, 0) * 0.7f));
    }

    /// <summary>A low swelling of the ground that holds together what stands on it: only what is in one piece is kept.</summary>
    private static float Mound(Vector3 p, float w, float d, float high)
    {
        float far = new Vector2(p.X / w, p.Z / d).Length(), thin = MathF.Min(w, d);
        return Geo.SmoothMax((p.Y - high * (1 - far * far * 1.15f)) * 0.9f, (far - 0.97f) * thin * 0.8f, thin * 0.06f);
    }

    /// <summary>The same for what should seem to stand apart: a plate just below the ground.</summary>
    private static float Under(Vector3 p, float w, float d, float h)
    {
        float thin = MathF.Min(w, d);
        return Geo.SmoothMax((p.Y + MathF.Min(h * 0.012f, 0.12f)) * 0.9f, (new Vector2(p.X / w, p.Z / d).Length() - 0.97f) * thin * 0.8f, 0.01f * thin);
    }

    // ---------------------------------------------------------------- from the sky

    public static readonly RockKind Meteorite = new("meteorite", "Meteorite", Family, "Fell from the sky: a dark crust with hollows like thumbprints, melted into it on the way down")
    {
        Smooth = true, Rock = "basalt", Budget = 620, Collision = Collision.Convex, Sunk = 0.14f, Uses = ["stones", "roughness", "taper"],
        Usual = r => r with { Width = 2.4f, Height = 1.7f, Depth = 2, Slope = 12, Stones = 0.5f, Taper = 0.35f, Lichen = 0, Colors = 0.6f },
        Fix = r => r with { Layers = 0, Fractures = 0, Chips = 0, Pits = 0, Rounding = 0.6f, Roughness = 0.35f },
        Make = (r, deep) =>
        {
            int seed = (int)(uint)Rng.Key(r.Seed, "meteorite");
            Vector3 half = new(r.Width / 2, r.Height * 0.56f, r.Depth / 2), middle = new(0, r.Height * 0.44f, 0);
            float thin = MathF.Min(half.X, MathF.Min(half.Y, half.Z)), print = thin * Geo.Lerp(0.95f, 0.5f, r.Stones);
            var geology = new Geology(r, -deep, r.Height, thin);
            return Standing(r, deep, geology, thin * 0.5f, p =>
            {
                var q = (p - middle) / half;
                // Blunt in front, narrower behind.
                q *= new Vector3(1, 1 + r.Taper * 0.5f * (q.X + 1) * 0.5f, 1 + r.Taper * 0.6f * (q.X + 1) * 0.5f);
                float body = (q.Length() / (1 + 0.18f * Noise.At(Vector3.Normalize(q + new Vector3(1e-5f)) * 1.4f, seed)) - 1) * thin;
                float near = MathF.Sqrt(Noise.Cells(p / print, seed + 1));
                return (body + Geo.Smooth(0.72f, 0.12f, near) * print * 0.42f + geology.Worn(p)) * 0.75f;
            });
        },
    };

    public static readonly RockKind Crater = new("crater", "Impact crater", Family, "A ring wall that a meteorite has thrown up, with a hill in the middle. Lay it on flat ground")
    {
        Rock = "rust", Budget = 1500, Uses = [.. RockKind.Wear, "opening", "steps", "stones"],
        Usual = r => r with { Width = 14, Height = 1.9f, Depth = 13, Slope = 4, Opening = 0.6f, Steps = 0.4f, Stones = 0.5f, Lichen = 0, Colors = 0.7f },
        Fix = r => r with { Layers = 0.2f, Fractures = 0.25f, Chips = 0.4f, Pits = 0 },
        Make = (r, deep) =>
        {
            var random = Rng.For(r.Seed, "crater");
            int seed = (int)(uint)Rng.Key(r.Seed, "crater");
            float w = r.Width / 2, d = r.Depth / 2, size = MathF.Min(w, d), h = r.Height, rim = 0.42f + r.Opening * 0.45f;
            // Blocks that were thrown out and lie on and around the wall.
            var blocks = Enumerable.Range(0, 3 + (int)(r.Stones * 11)).Select(i =>
            {
                float a = i * 2.39996f + random.Around(0.5f), far = Geo.Lerp(rim, 0.93f, random.Next()), s = MathF.Min(h * 0.42f, size * 0.09f) * random.Between(0.5f, 1.2f);
                return (At: new Vector3(MathF.Cos(a) * far * w, h * Wall(far) * 0.9f + s * 0.25f, MathF.Sin(a) * far * d), Size: s);
            }).ToArray();
            var geology = new Geology(r, -deep, h, MathF.Min(h, size * 0.4f), false, 0.4f);
            return Standing(r, deep, geology, h * 0.4f, p =>
            {
                var at = new Vector2(p.X / w, p.Z / d);
                float far = at.Length();
                var way = far > 1e-4f ? at / far : Vector2.UnitX;
                // Tongues of rubble reach out, and the wall is higher on one side.
                float wave = Noise.At(new Vector3(way * 1.6f, 0), seed), tongues = Noise.At(new Vector3(way * 5, 3), seed + 1);
                float unit = far / (0.95f + 0.05f * wave + 0.07f * tongues * Geo.Smooth(rim, 1, far)), high = h * Wall(unit) * (0.88f + 0.22f * wave + 0.14f * Noise.At(new Vector3(way * 4, unit * 3), seed + 2));
                high += h * 0.05f * Noise.At(new Vector3(p.X, 0, p.Z) / (size * 0.16f), seed + 3);
                float ground = Geo.SmoothMax((p.Y - high) * 0.7f, (unit - 1) * size, h * 0.08f);
                foreach (var (stone, s) in blocks) ground = Geo.SmoothMin(ground, (Up(p) - stone).Length() - s * (1 + 0.35f * Noise.At((p - stone) / s, seed + 4)), s * 0.12f);
                return ground + geology.Worn(p) * 0.6f;
            });

            // Height over the way from the middle to the edge, as shares.
            float Wall(float far)
            {
                if (far > rim) return Geo.Lerp(0.06f, 1, MathF.Pow(Math.Clamp((1 - far) / (1 - rim), 0, 1), 1.7f));
                float inside = far / rim, slope = Geo.Smooth(0.45f, 1, inside);
                // The inner side has slipped down in steps.
                float stairs = (MathF.Floor(slope * 3) + Geo.Smooth(0.55f, 1, slope * 3 % 1)) / 3;
                return 0.14f + 0.86f * Geo.Lerp(slope, MathF.Min(stairs, 1), r.Steps * 0.8f) + 0.75f * Geo.Bell(inside / 0.32f);
            }
        },
    };

    // ---------------------------------------------------------------- standing

    public static readonly RockKind Claws = new("claw_rocks", "Claw rocks", Family, "Long, curved horns that all bend the same way, like a hand coming out of the ground")
    {
        Rock = "umbral", Budget = 1100, Fix = Grown, Uses = [.. Skin, "stones", "taper", "twist"],
        Usual = r => r with { Width = 6, Height = 5, Depth = 4.6f, Slope = 15, Stones = 0.45f, Taper = 0.7f, Twist = 0.55f, Lichen = 0, Colors = 0.7f },
        Make = (r, deep) =>
        {
            var random = Rng.For(r.Seed, "claws");
            int seed = (int)(uint)Rng.Key(r.Seed, "claws"), count = 2 + (int)(r.Stones * 7.99f);
            float w = r.Width / 2, d = r.Depth / 2, h = r.Height, thick = MathF.Min(MathF.Min(w, d) * 0.25f, h * 0.135f), side = random.Next() < 0.5f ? -1 : 1;
            var horns = Enumerable.Range(0, count).Select(i =>
            {
                // On an arc, the largest in the middle of it, all bent towards its open side.
                float share = count == 1 ? 0 : (i % 2 == 0 ? 1 : -1) * ((i + 1) / 2) / (count / 2f), a = share * 2.3f + random.Around(0.12f), size = (1 - 0.5f * MathF.Abs(share)) * (i == 0 ? 1 : random.Between(0.8f, 1.02f));
                var root = new Vector3(-side * MathF.Cos(a) * w * 0.62f, 0, MathF.Sin(a) * d * 0.85f);
                var way = Vector3.Normalize(new Vector3(side * w * 0.55f - root.X * 0.4f, 0, -root.Z * 0.75f) + new Vector3(random.Around(0.12f) * w, 0, random.Around(0.12f) * d));
                float reach = h * size * r.Twist * 0.95f;
                const int parts = 8;
                var line = new Vector3[parts + 1];
                var wide = new float[parts + 1];
                for (int k = 0; k <= parts; k++)
                {
                    float t = k / (float)parts;
                    // First a little away, then over.
                    line[k] = root + way * reach * (t * t * 1.5f - 0.35f * t) + Vector3.UnitY * h * size * 0.97f * MathF.Sin(t * (1.35f + r.Twist * 0.5f)) / MathF.Sin(MathF.Min(1.35f + r.Twist * 0.5f, MathF.PI / 2));
                    wide[k] = thick * (0.55f + 0.45f * size) * MathF.Max(0.1f, 1.15f - (0.35f + r.Taper * 0.72f) * MathF.Pow(t, 0.85f)) * (1 + 0.08f * MathF.Sin(k * 2.6f + i));
                }
                return (line, wide);
            }).ToArray();
            var geology = new Geology(r, -deep, h, thick * 1.2f);
            return Standing(r, deep, geology, thick * 0.4f, p =>
            {
                var q = Up(p);
                float all = Mound(p, w * 0.92f, d * 0.95f, h * 0.06f);
                foreach (var (line, wide) in horns) all = Geo.SmoothMin(all, Rod(q, line, wide), thick * 0.5f);
                // Rings of growth.
                return all + geology.Worn(p) * 0.6f + thick * 0.05f * MathF.Sin(q.Y / thick * 5 + Noise.At(p / thick, seed) * 2);
            });
        },
    };

    public static readonly RockKind Twisted = new("twisted_spire", "Twisted spire", Family, "A ribbed tower that winds around itself on its way up")
    {
        Rock = "umbral", Budget = 1100, Fix = r => Grown(r) with { Rounding = 0.45f }, Uses = [.. Skin, "stones", "taper", "twist"],
        Usual = r => r with { Width = 3.6f, Height = 9, Depth = 3.4f, Slope = 18, Stones = 0.35f, Taper = 0.75f, Twist = 0.55f, Lichen = 0, Colors = 0.7f },
        Make = (r, deep) =>
        {
            var random = Rng.For(r.Seed, "twisted");
            int seed = (int)(uint)Rng.Key(r.Seed, "twisted"), ribs = 3 + (int)(r.Stones * 3.99f);
            float w = r.Width / 2, d = r.Depth / 2, h = r.Height, thin = MathF.Min(w, d), start = random.Between(0, MathF.Tau), turns = (0.15f + r.Twist * 1.5f) * (random.Next() < 0.5f ? -1 : 1);
            Vector2 lean = new(random.Around(0.22f), random.Around(0.22f));
            var geology = new Geology(r, -deep, h, MathF.Max(thin * 0.6f, h * 0.04f));
            // Many windings on a low, wide one are steep, so distances shrink.
            float steep = 1 + MathF.Abs(turns) * MathF.Tau * thin * 0.4f / h;
            return Standing(r, deep, geology, thin * 0.4f, p =>
            {
                float up = Math.Clamp(p.Y / h, 0, 1.1f);
                var at = new Vector2(p.X / w, p.Z / d) - lean * up * up - new Vector2(MathF.Sin(up * 5 + start), MathF.Cos(up * 4 + start)) * 0.08f * up;
                float a = MathF.Atan2(at.Y, at.X) - up * turns * MathF.Tau - start;
                // Round ribs with sharp grooves between them.
                float rib = MathF.Abs(MathF.Cos(a * ribs / 2)), wide = 0.62f + 0.36f * MathF.Pow(rib, 0.8f);
                float body = (1 - r.Taper * 0.88f * MathF.Pow(up, 0.75f)) * (1 + 0.12f * MathF.Sin(up * 9 + start) * Geo.Smooth(0, 0.3f, up)) * Geo.Lerp(0.86f, 1.04f, Geo.Smooth(0.16f, 0, up)) * (1 + 0.1f * Noise.At(new Vector3(at * 1.5f, up * 3), seed));
                float side = (at.Length() - wide * body) * thin / steep, top = p.Y - h * (0.99f - 0.05f * at.Length() / MathF.Max(1 - r.Taper * 0.8f, 0.1f));
                return Geo.SmoothMax(side * 0.75f, top, thin * 0.1f) + geology.Worn(p) * 0.6f;
            });
        },
    };

    public static readonly RockKind Plates = new("plate_tower", "Plate tower", Family, "Wide plates on a thin stem, one above the other")
    {
        Rock = "viridian", Budget = 1300, Fix = r => Grown(r) with { Chips = 0.25f, Rounding = 0.45f }, Uses = [.. Skin, "stones", "taper", "undercut", "steps"],
        Usual = r => r with { Width = 5, Height = 6.5f, Depth = 4.6f, Slope = 15, Stones = 0.45f, Taper = 0.45f, Undercut = 0.6f, Steps = 0.5f, Lichen = 0, Colors = 0.8f },
        Make = (r, deep) =>
        {
            var random = Rng.For(r.Seed, "plates");
            int seed = (int)(uint)Rng.Key(r.Seed, "plates"), count = 2 + (int)(r.Stones * 5.99f);
            float w = r.Width / 2, d = r.Depth / 2, h = r.Height, thin = MathF.Min(w, d), stem = thin * (0.5f - r.Undercut * 0.32f), gap = h * 0.78f / count;
            var plates = Enumerable.Range(0, count).Select(i =>
            {
                float up = (i + 0.5f) / count, turn = i * 2.39996f + random.Around(0.6f), size = (1 - r.Taper * 0.75f * up) * (1 - r.Steps * 0.35f * random.Next()), off = r.Steps * 0.2f * (i == 0 ? 0.4f : 1);
                return (At: new Vector3(MathF.Cos(turn) * off * w, h * (0.2f + 0.8f * (i + 0.72f) / count) - gap * 0.3f, MathF.Sin(turn) * off * d), Size: size, Thick: gap * random.Between(0.16f, 0.24f), Tilt: new Vector2(random.Around(0.13f), random.Around(0.13f)));
            }).ToArray();
            var geology = new Geology(r, -deep, h, MathF.Min(stem * 1.6f, gap * 0.45f));
            return Standing(r, deep, geology, thin * 0.3f, p =>
            {
                var q = Up(p);
                float up = q.Y / h, sway = MathF.Sin(up * 4 + seed % 6) * 0.06f * thin;
                float all = Geo.SmoothMax((new Vector2(p.X - sway, p.Z + sway) / new Vector2(w / thin, d / thin)).Length() - stem * (1.15f - 0.5f * up * r.Taper) * (1 + 0.6f * Geo.Smooth(0.16f, 0, up)), p.Y - h * 0.97f, stem * 0.4f);
                foreach (var (at, size, thick, tilt) in plates)
                {
                    var o = q - at;
                    var flat = new Vector2(o.X / w, o.Z / d);
                    float far = flat.Length(), wave = Noise.At(new Vector3(flat / MathF.Max(far, 1e-3f) * 1.7f, at.Y), seed), edge = size * (0.86f + 0.16f * wave);
                    float y = o.Y - Vector2.Dot(new(o.X, o.Z), tilt), t = Math.Clamp(far / edge, 0, 1);
                    // Flat on top, and below it runs out thin towards the rim.
                    float over = y - thick * (1 - 0.35f * t * t), under = -y - thick * (0.45f + 1.5f * (1 - t) * (1 - t));
                    all = Geo.SmoothMin(all, Geo.SmoothMax(MathF.Max(over, under * 0.8f), (far - edge) * thin * 0.8f, thick * 0.6f), stem * 0.35f);
                }
                return all + geology.Worn(p) * 0.6f;
            });
        },
    };

    public static readonly RockKind Rings = new("stone_rings", "Stone rings", Family, "Loops of rock standing on end, some of them through each other. One can walk through the largest")
    {
        Rock = "bone", Budget = 1300, Fix = Grown, Uses = [.. Skin, "stones", "opening", "twist"],
        Usual = r => r with { Width = 8, Height = 6.6f, Depth = 4.5f, Slope = 15, Stones = 0.5f, Opening = 0.62f, Twist = 0.5f, Lichen = 0, Colors = 0.6f },
        Make = (r, deep) =>
        {
            var random = Rng.For(r.Seed, "rings");
            int seed = (int)(uint)Rng.Key(r.Seed, "rings"), count = 1 + (int)(r.Stones * 2.99f), winds = (int)MathF.Round(r.Twist * 4);
            float w = r.Width / 2, d = r.Depth / 2, h = r.Height, large = MathF.Min(w, h * 0.56f), thick = MathF.Min(large * (0.86f - r.Opening) * 0.62f, d * 0.6f), first = random.Next() < 0.5f ? -1 : 1;
            var rings = Enumerable.Range(0, count).Select(i =>
            {
                float size = i == 0 ? 1 : random.Between(0.42f, 0.62f), at = i == 0 ? (count == 1 ? 0 : -first * MathF.Max(0, w - large)) : first * (i == 1 ? 1 : -1) * (large * 0.75f) - first * MathF.Max(0, w - large) * (i == 1 ? 1 : 0.2f), own = thick * (0.45f + 0.55f * size);
                // Half as wide and half as high as it is, up to the middle of the rod. The lowest part is nearly all in the ground, so that one can step over it.
                Vector2 half = new((i == 0 ? large : large * size) - own, i == 0 ? (h + 0.15f * own) / 2 : h * size * 0.56f - own);
                (float s, float c) = MathF.SinCos(i == 0 ? random.Around(0.2f) : 1.15f + random.Around(0.3f));
                return (At: new Vector3(at, (i == 0 ? h : h * size * 1.05f) - half.Y - own, i == 0 ? 0 : random.Around(d * 0.1f)), Half: half, Thick: own, Sin: s, Cos: c, Start: random.Between(0, MathF.Tau));
            }).ToArray();
            var geology = new Geology(r, -deep, h, thick * 1.2f);
            return Standing(r, deep, geology, thick * 0.6f, p =>
            {
                var q = Up(p);
                float all = Under(p, w * 0.7f, d * 0.6f, h);
                foreach (var ring in rings)
                {
                    var o = q - ring.At;
                    float x = o.X * ring.Cos + o.Z * ring.Sin, z = o.Z * ring.Cos - o.X * ring.Sin, least = MathF.Min(ring.Half.X, ring.Half.Y), a = MathF.Atan2(o.Y / ring.Half.Y, x / ring.Half.X);
                    float out_ = (new Vector2(x, o.Y) / ring.Half).Length() * least - least;
                    // The rod is flat, and turns over on its way round.
                    (float s, float c) = MathF.SinCos(a * winds / 2f + ring.Start);
                    var cut = new Vector2(out_ * c + z * s, (z * c - out_ * s) * 1.55f);
                    float wide = ring.Thick * (1 + 0.28f * Noise.At(new Vector3(MathF.Cos(a), MathF.Sin(a), ring.Start) * 1.3f, seed) + 0.35f * Geo.Smooth(-0.35f, -1, o.Y / ring.Half.Y));
                    all = Geo.SmoothMin(all, (cut.Length() - wide) * 0.68f, thick * 0.25f);
                }
                return all + geology.Worn(p) * 0.55f;
            });
        },
    };

    public static readonly RockKind Monolith = new("monolith", "Jagged monolith", Family, "Tall blades of rock grown together, leaning, with splintered tops and a wide foot")
    {
        Rock = "umbral", Budget = 1300, Fix = r => r with { Layers = 0, Fractures = 0.2f, Chips = 0.5f, Pits = 0, Rounding = 0.2f, Roughness = 0.6f }, Uses = [.. RockKind.Wear, "stones", "steps", "taper", "twist"],
        Usual = r => r with { Width = 7, Height = 14, Depth = 5.5f, Slope = 18, Stones = 0.5f, Steps = 0.5f, Taper = 0.5f, Twist = 0.35f, Lichen = 0, Colors = 0.7f },
        Make = (r, deep) =>
        {
            var random = Rng.For(r.Seed, "monolith");
            int seed = (int)(uint)Rng.Key(r.Seed, "monolith"), count = 1 + (int)(r.Stones * 6.99f);
            float w = r.Width / 2, d = r.Depth / 2, h = r.Height, thin = MathF.Min(w, d), side = random.Next() < 0.5f ? -1 : 1, yaw = random.Around(0.25f);
            var blades = Enumerable.Range(0, count).Select(i =>
            {
                // The tallest in the middle, the others to both sides of it, lower and lower.
                float share = count == 1 ? 0 : (i % 2 == 0 ? 1 : -1) * ((i + 1) / 2) / (count / 2f), high = i == 0 ? 1 : 1 - MathF.Abs(share) * r.Steps * random.Between(0.6f, 1.1f) - random.Between(0.02f, 0.1f);
                (float s, float c) = MathF.SinCos(yaw + random.Around(0.35f));
                return (At: new Vector2(share * w * 0.42f, random.Around(0.2f) * d), High: h * MathF.Max(high, 0.3f), Half: new Vector2(w * random.Between(0.2f, 0.27f) * (count == 1 ? 2 : 1.15f), d * random.Between(0.38f, 0.55f)), Sin: s, Cos: c, Cut: random.Between(0.5f, 1.5f) * (random.Next() < 0.5f ? -1 : 1), Lean: share * 0.14f * w);
            }).ToArray();
            var geology = new Geology(r, -deep, h, thin * 0.6f);
            return Standing(r, deep, geology, thin * 0.4f, p =>
            {
                float y = MathF.Max(p.Y, 0), up = y / h, all = Under(p, w * 0.8f, d * 0.8f, h), over = side * r.Twist * 0.5f * h * MathF.Pow(up, 1.7f) * 0.6f;
                // Long ridges and grooves from top to bottom.
                float ridges = Noise.At(new Vector3(p.X - over, y * 0.16f, p.Z) / (thin * 0.3f), seed) * 0.13f + Noise.At(new Vector3(p.X - over, y * 0.3f, p.Z) / (thin * 0.75f), seed + 1) * 0.2f;
                foreach (var b in blades)
                {
                    float t = Math.Clamp(y / b.High, 0, 1.1f), foot = 1 - t, wide = 1 - r.Taper * 0.8f * t + 0.55f * foot * foot * foot * foot * foot;
                    float ox = p.X - over - b.At.X - b.Lean * t, oz = p.Z - b.At.Y * (1 - 0.4f * t), x = (ox * b.Cos + oz * b.Sin) / b.Half.X, z = (oz * b.Cos - ox * b.Sin) / b.Half.Y;
                    float ax = MathF.Abs(x), az = MathF.Abs(z), out_ = MathF.Max(MathF.Max(ax, az), (ax + az) * 0.74f), least = MathF.Min(b.Half.X, b.Half.Y);
                    float body = (out_ - wide) * least + ridges * thin * (0.5f + 0.5f * wide);
                    // The top is broken off at a slant.
                    float top = (y - b.High + b.Half.X * b.Cut * (x + 0.6f * MathF.Sign(b.Cut)) + ridges * thin * 2.2f) * 0.5f;
                    all = Geo.SmoothMin(all, MathF.Max(body, top) * 0.8f, thin * 0.05f);
                }
                return all + geology.Worn(p) * 0.7f;
            });
        },
    };

    public static readonly RockKind Splinters = new("splinter_claws", "Splintered claws", Family, "Broad blades of fibrous rock that curl over like breaking waves and end in splinters")
    {
        Rock = "rust", Budget = 1500, Fix = r => r with { Layers = 0, Fractures = 0.1f, Chips = 0.35f, Pits = 0, Rounding = 0.2f, Roughness = 0.4f }, Uses = [.. Skin, "stones", "taper", "twist", "steps"],
        Usual = r => r with { Width = 12, Height = 6, Depth = 7, Slope = 15, Stones = 0.4f, Steps = 0.6f, Taper = 0.6f, Twist = 0.6f, Lichen = 0, Colors = 0.7f },
        Make = (r, deep) =>
        {
            var random = Rng.For(r.Seed, "splinters");
            int seed = (int)(uint)Rng.Key(r.Seed, "splinters"), count = 1 + (int)(r.Stones * 4.99f);
            float w = r.Width / 2, d = r.Depth / 2, h = r.Height, turn = Geo.Lerp(0.8f, 2.7f, r.Twist), side = random.Next() < 0.5f ? -1 : 1;
            var claws = Enumerable.Range(0, count).Select(i =>
            {
                float size = i == 0 ? 1 : random.Between(0.36f, 0.62f), a = i == 0 ? 0 : random.Around(0.45f);
                // The second one stands opposite the first, the others beside them.
                float face = i % 2 == 0 ? side : -side;
                float bend = turn * random.Between(0.9f, 1.05f), round = MathF.Min(h * size * 0.86f / MathF.Sin(MathF.Min(bend, MathF.PI / 2)), w * 1.45f * size / (1 - MathF.Cos(bend)));
                var root = new Vector2(-face * w * (i < 2 ? 0.72f : random.Between(0.2f, 0.75f)), i == 0 ? 0 : (i % 4 < 2 ? 1 : -1) * d * random.Between(0.35f, 0.6f));
                (float s, float c) = MathF.SinCos(a);
                return (Root: root, Way: new Vector2(face * c, s), Round: round, Bend: bend, Thick: MathF.Min(round * 0.24f, w * 0.22f * size), Wide: MathF.Min(d * 0.68f, round * 0.72f) * (0.5f + 0.5f * size), Seed: i * 11);
            }).ToArray();
            float thick = claws[0].Thick;
            var geology = new Geology(r, -deep, h, thick * 0.8f);
            return Standing(r, deep, geology, thick * 0.5f, p =>
            {
                float y = MathF.Max(p.Y, 0), all = Under(p, w * 0.9f, d * 0.85f, h);
                foreach (var c in claws)
                {
                    var o = new Vector2(p.X, p.Z) - c.Root;
                    // Along an arc that begins upright at the root, across it, and sideways.
                    float s = Vector2.Dot(o, c.Way) - c.Round, z = o.X * -c.Way.Y + o.Y * c.Way.X, angle = MathF.Atan2(y, -s);
                    if (angle < -1.2f || y <= 0 && s > 0) angle = MathF.PI;
                    float t = Math.Clamp(angle / c.Bend, 0, 1.3f), across = new Vector2(s, y).Length() - c.Round, slim = 1 - (0.25f + 0.6f * r.Taper) * MathF.Min(t, 1) + 0.35f * MathF.Pow(1 - MathF.Min(t, 1), 5);
                    float u = across / c.Thick, v = z / c.Wide;
                    // Fibres run from the root to the tip, and each is torn off somewhere else.
                    float fibre = Noise.At(new Vector3(u * 1.3f, v * 2.6f, c.Seed + t * 0.4f), seed), fine = Noise.At(new Vector3(u * 3.4f, v * 8, c.Seed + t * 0.9f), seed + 1);
                    float end = 1 - r.Steps * (0.12f + 0.62f * fibre + 0.3f * fine) - 0.12f * v * v;
                    float body = (MathF.Pow(u * u * u * u + v * v * v * v, 0.25f) - slim * 0.9f) * MathF.Min(c.Thick, c.Wide) + (fibre * 0.32f + fine * 0.13f) * c.Thick;
                    all = Geo.SmoothMin(all, MathF.Max(body * 0.75f, (t - end) * c.Bend * c.Round * 0.35f), thick * 0.08f);
                }
                return all + geology.Worn(p) * 0.5f;
            });
        },
    };

    public static readonly RockKind Canopy = new("canopy_rock", "Canopy rock", Family, "Trunks that spread into the ground below and into one wide roof above. One can walk under it")
    {
        Rock = "rust", Budget = 1700, Fix = r => Grown(r) with { Rounding = 0.45f, Chips = 0.25f }, Uses = [.. Skin, "stones", "opening", "taper"],
        Usual = r => r with { Width = 13, Height = 7.5f, Depth = 9, Slope = 12, Stones = 0.35f, Opening = 0.6f, Taper = 0.5f, Moss = 0.35f, Lichen = 0, Colors = 0.8f },
        Make = (r, deep) =>
        {
            var random = Rng.For(r.Seed, "canopy");
            int seed = (int)(uint)Rng.Key(r.Seed, "canopy"), count = 1 + (int)(r.Stones * 3.99f);
            float w = r.Width / 2, d = r.Depth / 2, h = r.Height, thin = MathF.Min(w, d), first = random.Next() < 0.5f ? 0 : MathF.PI;
            var trunks = Enumerable.Range(0, count).Select(i =>
            {
                float a = first + i * MathF.Tau / count + random.Around(0.25f), far = count == 1 ? 0 : 0.52f, size = i == 0 ? 1 : random.Between(0.6f, 0.95f);
                return (At: new Vector2(MathF.Cos(a) * far * w, MathF.Sin(a) * far * d * (count == 2 ? 0.4f : 1)), Stem: thin * (0.42f - 0.3f * r.Opening) * size, Sway: new Vector2(random.Around(0.1f), random.Around(0.1f)) * thin);
            }).ToArray();
            float roof = h * 0.86f, cell = thin * 0.42f;
            var geology = new Geology(r, -deep, h, thin * 0.35f);
            return Standing(r, deep, geology, thin * 0.3f, p =>
            {
                float y = MathF.Max(p.Y, 0), up = Math.Clamp(y / roof, 0, 1), all = float.MaxValue;
                var at = new Vector2(p.X / w, p.Z / d);
                float far = at.Length(), rim = 0.95f * (1 + 0.16f * Noise.At(new Vector3(at / MathF.Max(far, 1e-3f) * 1.4f, 2), seed));
                foreach (var t in trunks)
                {
                    // Spreads slowly below and quickly above.
                    float foot = MathF.Pow(1 - up, 4), head = MathF.Pow(up, 5.5f), wide = t.Stem * (1.35f - 0.2f * up - 0.5f * r.Taper * (0.4f + up)) + thin * (0.32f * foot + 0.75f * head);
                    var o = new Vector2(p.X, p.Z) - t.At - t.Sway * MathF.Sin(up * MathF.PI);
                    float a = MathF.Atan2(o.Y, o.X), roots = 1 + 0.2f * MathF.Cos(a * 5 + t.Sway.X * 9) * (foot + head * 0.6f);
                    all = Geo.SmoothMin(all, (o.Length() - wide * roots) * Geo.Lerp(0.85f, 0.4f, head), thin * 0.16f);
                }
                // The roof thins out towards its rim, which hangs down a little.
                float share = Math.Clamp(far / rim, 0, 1), under = roof - h * (0.02f + 0.06f * share * share) - y, thick = h * (0.14f - 0.12f * r.Taper * share * share);
                all = Geo.SmoothMin(all, Geo.SmoothMax(under * 0.8f, (far - rim) * thin * 0.7f, h * 0.03f), thin * 0.2f);
                all = Geo.SmoothMax(all, (y - roof - thick * (0.75f + 0.5f * Noise.At(new Vector3(at * 2, 0), seed + 1))) * 0.85f, h * 0.03f);
                all = MathF.Max(all, (far - rim * 1.03f) * thin * 0.7f);
                all = Geo.SmoothMin(all, Under(p, w * 0.75f, d * 0.7f, h), h * 0.02f);
                return all + Cells(p, cell, seed + 2) * Geo.Smooth(0.04f, 0.2f, up) * thin * 0.12f + geology.Worn(p) * 0.5f;
            });
        },
    };

    public static readonly RockKind Ribbed = new("ribbed_arch", "Ribbed arch", Family, "A huge arch with one heavy and one slender foot, eaten into oval hollows with ribs between them")
    {
        Square = true, Rock = "rust", Budget = 2100, Fix = r => Grown(r) with { Rounding = 0.35f, Chips = 0.25f }, Uses = [.. Skin, "opening", "stones", "taper", "twist"],
        Usual = r => r with { Width = 16, Height = 10, Depth = 7, Slope = 15, Opening = 0.6f, Stones = 0.45f, Taper = 0.55f, Twist = 0.4f, Moss = 0.3f, Lichen = 0, Colors = 0.8f },
        Make = (r, deep) =>
        {
            var random = Rng.For(r.Seed, "ribbed");
            int seed = (int)(uint)Rng.Key(r.Seed, "ribbed"), side = random.Next() < 0.5f ? -1 : 1;
            float w = r.Width / 2, d = r.Depth / 2, h = r.Height, thick = MathF.Min(w, h) * Geo.Lerp(0.34f, 0.17f, r.Opening), cell = thick * Geo.Lerp(1.9f, 0.9f, r.Stones);
            const int parts = 18;
            var line = new Vector3[parts + 1];
            var wide = new float[parts + 1];
            for (int i = 0; i <= parts; i++)
            {
                float t = i / (float)parts, a = t * MathF.PI, low = MathF.Pow(MathF.Abs(2 * t - 1), 3);
                // Highest above the heavy foot, and curled a little out of its plane.
                wide[i] = thick * (Geo.Lerp(1.15f, 1.15f - r.Taper * 0.75f, t) + low * Geo.Lerp(0.9f, 0.4f, t));
                line[i] = new(side * (-MathF.Cos(a) * (w - thick * 1.4f) - w * 0.2f * MathF.Sin(a)), MathF.Pow(MathF.Max(MathF.Sin(a), 0), 0.85f) * (h - wide[i] * 0.95f), r.Twist * d * 0.6f * MathF.Sin(a * 2 - 0.4f));
            }
            var geology = new Geology(r, -deep, h, thick);
            float flat = Math.Clamp(d * 0.72f / thick, 0.6f, 2.2f);
            return Standing(r, deep, geology, thick * 0.5f, p =>
            {
                // Wider from front to back than it is high.
                var q = Up(p);
                Vector3 pressed = new(q.X, q.Y, q.Z / flat);
                float best = float.MaxValue;
                for (int i = 0; i < parts; i++)
                {
                    Vector3 from = line[i] with { Z = line[i].Z / flat }, along = line[i + 1] with { Z = line[i + 1].Z / flat } - from, o = pressed - from;
                    float t = Math.Clamp(Vector3.Dot(o, along) / along.LengthSquared(), 0, 1);
                    best = MathF.Min(best, (o - along * t).Length() - Geo.Lerp(wide[i], wide[i + 1], t));
                }
                best = Geo.SmoothMin(best * MathF.Min(1, 1.1f / flat + 0.2f), Under(p, w * 0.9f, d * 0.6f, h), thick * 0.1f);
                return best + Cells(p, cell, seed) * Geo.Smooth(0.02f, 0.12f, q.Y / h) * thick * 0.5f + geology.Worn(p) * 0.5f;
            });
        },
    };

    /// <summary>Oval hollows side by side: 1 in the middle of one, 0 on the ribs between them.</summary>
    private static float Cells(Vector3 p, float size, int seed) => Geo.Smooth(0.58f, 0.36f, MathF.Sqrt(Noise.Cells(p / size, seed)));

    // ---------------------------------------------------------------- with something inside

    public static readonly RockKind Hive = new("hive_rock", "Hive rock", Family, "A dome full of round holes that lead into each other, lined with a mineral that shines")
    {
        Smooth = true, Mineral = true, Rock = "bone", Budget = 1500, Fix = Grown, Uses = [.. Skin, "stones", "opening", "taper"],
        Usual = r => r with { Width = 4.6f, Height = 4.4f, Depth = 4.2f, Slope = 12, Stones = 0.4f, Opening = 0.55f, Taper = 0.4f, Lichen = 0, Colors = 0.6f, Mineral = "emberite", Glow = 0.6f },
        Make = (r, deep) =>
        {
            var random = Rng.For(r.Seed, "hive");
            int seed = (int)(uint)Rng.Key(r.Seed, "hive"), count = 9 + (int)(r.Stones * 24);
            float w = r.Width / 2, d = r.Depth / 2, h = r.Height, thin = MathF.Min(h * 0.8f, MathF.Min(w, d));
            float hole = MathF.Sqrt((w * d + h * (w + d)) / count) * (0.26f + r.Opening * 0.34f);
            var holes = Enumerable.Range(0, count).Select(i =>
            {
                float up = (i + 0.4f) / count * 0.94f, a = i * 2.39996f + random.Around(0.3f), far = Wide(up);
                var at = new Vector3(MathF.Cos(a) * far * w, up * h, MathF.Sin(a) * far * d);
                return (From: at * new Vector3(1.05f, 1, 1.05f), To: at * new Vector3(0.45f, 0.9f, 0.45f) + new Vector3(0, h * 0.04f, 0), Size: hole * random.Between(0.62f, 1.2f) * (0.65f + 0.35f * MathF.Sqrt(far)));
            }).ToArray();
            var geology = new Geology(r, -deep, h, hole * 1.2f);
            // Before anything was taken out of it.
            float Body(Vector3 p)
            {
                float up = Math.Clamp(p.Y / h, 0, 1);
                var at = new Vector2(p.X / w, p.Z / d);
                float side = (at.Length() - Wide(up) * (1 + 0.14f * Noise.At(new Vector3(at * 1.2f, up * 1.6f), seed))) * thin * 0.7f, top = p.Y - h;
                return Geo.SmoothMax(side, top, thin * 0.2f);
            }
            return Standing(r, deep, geology, hole * 0.6f, p =>
            {
                float all = Body(p) + geology.Worn(p) * 0.5f;
                foreach (var (from, to, size) in holes) all = Geo.SmoothMax(all, -Rod(p, [from, to], [size, size * 0.55f]), hole * 0.22f);
                return all;
            }) with { Lining = p => p.Y < 0 ? -1 : -Body(p) - hole * 0.42f };

            float Wide(float up) => MathF.Pow(MathF.Max(0, 1 - MathF.Pow(up, 2.4f)), 0.55f) * (1 - r.Taper * 0.35f * up);
        },
    };

    public static readonly RockKind Vents = new("vent_rocks", "Glowing vents", Family, "Chimneys with flared mouths, and something shining down inside them")
    {
        Square = true, Smooth = true, Mineral = true, Rock = "umbral", Budget = 1700, Fix = Grown, Uses = [.. Skin, "stones", "opening", "taper"],
        Usual = r => r with { Width = 4.4f, Height = 3.4f, Depth = 3.8f, Slope = 12, Stones = 0.5f, Opening = 0.55f, Taper = 0.5f, Lichen = 0, Colors = 0.7f, Mineral = "lumenite", Glow = 0.7f },
        Make = (r, deep) =>
        {
            var random = Rng.For(r.Seed, "vents");
            int seed = (int)(uint)Rng.Key(r.Seed, "vents"), count = 1 + (int)(r.Stones * 7.99f);
            float w = r.Width / 2, d = r.Depth / 2, h = r.Height, thin = MathF.Min(w, d), wide = MathF.Min(thin * (count == 1 ? 0.85f : 0.42f), h * 0.4f);
            var vents = Enumerable.Range(0, count).Select(i =>
            {
                float a = i * 2.39996f + random.Around(0.4f), size = i == 0 ? 1 : random.Between(0.34f, 0.76f), far = i == 0 ? (count == 1 ? 0 : 0.2f) : random.Between(0.62f, 0.74f);
                Vector2 at = new(MathF.Cos(a) * far * w, MathF.Sin(a) * far * d);
                return (At: at, High: h * size, Wide: wide * (0.35f + 0.65f * size), Lean: at / h * 0.22f + new Vector2(random.Around(0.06f), random.Around(0.06f)), Seed: i * 7);
            }).ToArray();
            var geology = new Geology(r, -deep, h, wide * 0.7f);
            // Where a place is in a vent: from its axis, up, and how wide the vent and its bore are there.
            (float Far, float Up, float Outer, float Inner) In(Vector3 p, (Vector2 At, float High, float Wide, Vector2 Lean, int Seed) v)
            {
                float y = MathF.Max(p.Y, 0), up = y / v.High;
                var o = new Vector2(p.X, p.Z) - v.At - v.Lean * y;
                float far = o.Length(), uneven = 1 + 0.16f * Noise.At(new Vector3(o / MathF.Max(far, 1e-3f) * 1.3f, up * 1.5f + v.Seed), seed);
                float outer = v.Wide * uneven * (Geo.Lerp(1.05f, 0.92f - r.Taper * 0.5f, Geo.Smooth(0, 0.62f, up)) + (0.1f + r.Taper * 0.22f) * Geo.Smooth(0.68f, 1, up) + 0.05f * MathF.Sin(up * 15 + v.Seed));
                return (far, up, outer, outer * (0.35f + r.Opening * 0.5f));
            }
            return Standing(r, deep, geology, wide * 0.4f, p =>
            {
                float all = Mound(p, w, d, h * 0.1f), bore = float.MinValue;
                foreach (var v in vents)
                {
                    var (far, up, outer, inner) = In(p, v);
                    all = Geo.SmoothMin(all, Geo.SmoothMax((far - outer) * 0.85f, p.Y - v.High, v.Wide * 0.14f), wide * 0.3f);
                    bore = MathF.Max(bore, -MathF.Max((far - inner) * 0.85f, v.High * 0.62f - p.Y));
                }
                return Geo.SmoothMax(all + geology.Worn(p) * 0.55f, bore, wide * 0.08f);
            }) with
            {
                Lining = p =>
                {
                    float best = float.MinValue;
                    foreach (var v in vents) { var (far, up, outer, inner) = In(p, v); best = MathF.Max(best, MathF.Min(Geo.Lerp(inner, outer, 0.22f) - far, MathF.Min(p.Y - v.High * 0.55f, v.High * 1.05f - p.Y))); }
                    return best;
                },
            };
        },
    };

    public static readonly RockKind Bloom = new("stone_bloom", "Stone bloom", Family, "Petals of rock around a core that shines, as if a bud had opened and turned to stone")
    {
        Mineral = true, Rock = "umbral", Budget = 1700, Fix = r => Grown(r) with { Rounding = 0.5f }, Uses = [.. Skin, "stones", "opening", "twist"],
        Usual = r => r with { Width = 5, Height = 3.8f, Depth = 5, Slope = 10, Stones = 0.45f, Opening = 0.55f, Twist = 0.45f, Lichen = 0, Colors = 0.7f, Mineral = "lumenite", Glow = 0.7f },
        Make = (r, deep) =>
        {
            var random = Rng.For(r.Seed, "bloom");
            int seed = (int)(uint)Rng.Key(r.Seed, "bloom"), count = 3 + (int)(r.Stones * 4.99f);
            float w = r.Width / 2, d = r.Depth / 2, h = r.Height, thin = MathF.Min(w, d), start = random.Between(0, MathF.Tau), thick = MathF.Min(thin, h) * 0.075f, core = MathF.Min(thin * 0.34f, h * 0.36f);
            // Two whorls: the inner one stands up, the outer one has opened farther and is lower.
            var petals = Enumerable.Range(0, count * 2).Select(i =>
            {
                bool outer = i >= count;
                return (Turn: start + (i % count + (outer ? 0.5f : 0)) * MathF.Tau / count + random.Around(0.12f), High: h * (outer ? 0.5f : 1) * (i == 0 ? 1 : random.Between(0.82f, 1)), Foot: thin * (outer ? 0.46f : 0.38f), Open: thin * (outer ? 0.6f : 0.12f + r.Opening * 0.95f), Wide: 3.3f / count * (outer ? 0.8f : 0.6f));
            }).ToArray();
            var geology = new Geology(r, -deep, h, thick * 2);
            Vector3 middle = new(0, core * 1.15f, 0);
            float Core(Vector3 p) => (Up(p) - middle).Length() - core * (1 + 0.12f * Noise.At(p / core * 1.5f, seed));
            return Standing(r, deep, geology, thick * 2.5f, p =>
            {
                float y = MathF.Max(p.Y, 0), all = Geo.SmoothMin(Core(p), new Vector2(p.X / w * thin, p.Z / d * thin).Length() + p.Y * 1.3f - thin * 0.62f, thick);
                Vector2 at = new Vector2(p.X / w, p.Z / d) * thin;
                float far = at.Length(), angle = MathF.Atan2(at.Y, at.X);
                foreach (var petal in petals)
                {
                    float up = MathF.Min(y / petal.High, 1.2f), off = angle - petal.Turn - r.Twist * 0.9f * up;
                    off -= MathF.Round(off / MathF.Tau) * MathF.Tau;
                    // A cupped sheet that leans out more and more, widest below its middle, with a point.
                    float cup = 1 + 0.16f * off * off * 4, sheet = petal.Foot + petal.Open * (0.35f * up + 0.65f * up * up), half = petal.Wide * MathF.Sqrt(MathF.Max(0, 1 - MathF.Pow(up, 2.2f))) * (0.72f + 0.5f * up * (1 - up) * 2);
                    float steep = 1 + petal.Open * 1.5f / petal.High;
                    float flat = MathF.Abs(far * cup - sheet) / steep * 0.9f - thick * (1.15f - 0.6f * up), edge = (MathF.Abs(off) - half) * MathF.Max(far, thick) * 0.7f;
                    all = Geo.SmoothMin(all, Geo.SmoothMax(MathF.Max(flat, edge), y - petal.High, thick * 0.6f), thick * 0.5f);
                }
                return all + geology.Worn(p) * 0.5f;
            }) with { Lining = p => p.Y < 0 ? -1 : core * 0.3f - Core(p) };
        },
    };

    // ---------------------------------------------------------------- grown

    public static readonly RockKind Coral = new("branching_rock", "Branching rock", Family, "Rock that has grown like a coral or a leafless tree")
    {
        Rock = "bone", Budget = 1700, Fix = Grown, Uses = [.. Skin, "stones", "taper", "twist"],
        Usual = r => r with { Width = 5.4f, Height = 5.6f, Depth = 4.6f, Slope = 15, Stones = 0.5f, Taper = 0.5f, Twist = 0.4f, Lichen = 0, Colors = 0.7f },
        Make = (r, deep) =>
        {
            var random = Rng.For(r.Seed, "coral");
            int seed = (int)(uint)Rng.Key(r.Seed, "coral");
            float h = r.Height, size = MathF.Min(h, (r.Width + r.Depth) / 2), thick = size * 0.115f;
            var rods = new List<(Vector3[] Line, float[] Wide)>();
            int arms = 3 + (int)(r.Stones * 2.99f);
            Grow(new(0, -thick, 0), Vector3.UnitY, h * 0.42f, thick * 1.35f, 0, random.Between(0, MathF.Tau));
            // It fills its box, whatever way the arms went.
            Vector3 low = rods.SelectMany(b => b.Line).Aggregate(Vector3.Min), high = rods.SelectMany(b => b.Line).Aggregate(Vector3.Max);
            Vector3 shift = new((low.X + high.X) / 2, 0, (low.Z + high.Z) / 2), by = new((r.Width - thick) / MathF.Max(high.X - low.X, thick), (h - thick * 0.6f) / high.Y, (r.Depth - thick) / MathF.Max(high.Z - low.Z, thick));
            var all = rods.Select(b => (Line: b.Line.Select(p => (p - shift) * by).ToArray(), b.Wide)).ToArray();
            var geology = new Geology(r, -deep, h, thick);
            return Standing(r, deep, geology, thick * 0.5f, p =>
            {
                var q = Up(p);
                float near = float.MaxValue;
                foreach (var (line, wide) in all) near = Geo.SmoothMin(near, Rod(q, line, wide), thick * 0.45f);
                return near + geology.Worn(p) * 0.5f + thick * 0.1f * Noise.At(p / thick * 1.1f, seed);
            });

            void Grow(Vector3 from, Vector3 way, float length, float wide, int order, float turn)
            {
                const int parts = 4;
                var line = new Vector3[parts + 1];
                var thickness = new float[parts + 1];
                var side = Geo.Normal(Vector3.Cross(way, new(0.3f, 0.2f, 1)));
                float thinner = 1 - r.Taper * 0.45f;
                for (int k = 0; k <= parts; k++)
                {
                    float t = k / (float)parts;
                    line[k] = from + way * length * t + side * MathF.Sin(t * MathF.PI * 1.3f) * length * r.Twist * 0.32f + Vector3.UnitY * (order == 0 ? 0 : t * t * length * 0.3f);
                    // Ends are swollen.
                    thickness[k] = wide * Geo.Lerp(1, thinner, t) * (order == 0 ? 1 + 0.45f * MathF.Pow(1 - t, 3) : order == 2 && k == parts ? 1.35f : 1);
                }
                rods.Add((line, thickness));
                if (order == 2) return;
                int count = order == 0 ? arms : 2;
                for (int i = 0; i < count; i++)
                {
                    float a = turn + i * MathF.Tau / count + random.Around(0.35f), lean = (order == 0 ? 0.75f : 0.62f) * random.Between(0.7f, 1.2f);
                    var out_ = new Vector3(MathF.Cos(a), 0, MathF.Sin(a));
                    int joint = order == 0 && i % 2 == 1 ? parts - 1 : parts;
                    Grow(line[joint], Vector3.Normalize(way * MathF.Cos(lean) + out_ * MathF.Sin(lean)), length * random.Between(0.62f, 0.86f), thickness[joint] * 0.74f, order + 1, a + 1.3f);
                }
            }
        },
    };

    public static readonly RockKind Floating = new("floating_rock", "Floating rock", Family, "Flat on top, with roots of stone hanging below it. Finished on every side; put it into the air at any height")
    {
        Floats = true, Rock = "viridian", Budget = 1300, Uses = [.. RockKind.Wear, "steps", "taper", "stones"],
        Usual = r => r with { Width = 7, Height = 4.6f, Depth = 6, Steps = 0.4f, Taper = 0.5f, Stones = 0.5f, Moss = 0.55f, Lichen = 0, Colors = 0.7f },
        Fix = r => r with { Layers = MathF.Min(r.Layers, 0.3f), Fractures = MathF.Max(r.Fractures, 0.35f), Chips = MathF.Max(r.Chips, 0.4f) },
        Make = (r, deep) =>
        {
            var random = Rng.For(r.Seed, "floating");
            int seed = (int)(uint)Rng.Key(r.Seed, "floating"), count = 2 + (int)(r.Stones * 6.99f);
            float w = r.Width / 2, d = r.Depth / 2, h = r.Height, thin = MathF.Min(w, d), deck = h * 0.72f;
            // The points that hang down. The first one is the longest.
            var roots = Enumerable.Range(0, count).Select(i =>
            {
                float a = i * 2.39996f + random.Around(0.4f), far = i == 0 ? 0.12f : random.Between(0.42f, 0.66f);
                return (At: new Vector2(MathF.Cos(a) * far, MathF.Sin(a) * far), Low: i == 0 ? 0 : deck * random.Between(0.12f, 0.5f), Wide: i == 0 ? 0.52f : random.Between(0.3f, 0.44f));
            }).ToArray();
            var geology = new Geology(r, 0, h, MathF.Min(thin, h) * 0.7f, false, 0.6f);
            return Shapes.Of(r, 0, geology, thin * 0.3f, p =>
            {
                var at = new Vector2(p.X / w, p.Z / d);
                float hills = Noise.Fractal(new Vector3(at * 1.6f, 0), seed, 3), top = (p.Y - deck - (h - deck) * (0.45f + r.Steps * 1.1f * hills - 0.3f * at.LengthSquared())) * 0.75f;
                // The deck that holds them together, thinner towards its rim.
                float out_ = at.Length(), rim = 0.96f * (1 + 0.16f * Noise.At(new Vector3(at / MathF.Max(out_, 1e-3f) * 1.6f, 5), seed + 2)), share = Math.Clamp(out_ / rim, 0, 1);
                float all = Geo.SmoothMax((out_ - rim) * thin * 0.7f, (deck - h * 0.26f * (1 - share * share) - h * 0.05f - p.Y) * 0.8f, thin * 0.08f);
                foreach (var (centre, low, wide) in roots)
                {
                    var o = at - centre * (1 - 0.2f * r.Taper);
                    float far = o.Length(), t = Math.Clamp((p.Y - low) / (deck - low), 0, 1), uneven = 1 + 0.2f * Noise.At(new Vector3(o / MathF.Max(far, 1e-3f) * 1.4f, p.Y / h * 2 + low), seed + 1);
                    float side = (far / uneven - wide * MathF.Pow(t, 0.45f + r.Taper * 0.7f)) * thin * 0.62f;
                    all = Geo.SmoothMin(all, MathF.Max(side, (low - p.Y) * 0.7f), thin * 0.14f);
                }
                return Geo.SmoothMax(all, top, thin * 0.06f) + geology.Worn(p) * 0.8f;
            });
        },
    };
}
