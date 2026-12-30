using System.Numerics;

namespace BadRocks.Core.Kinds;

/// <summary>Formations with a plan of their own.</summary>
internal static class Shapes
{
    internal static Shape Of(RockRecipe r, float deep, Geology geology, float loose, Func<Vector3, float> field) =>
        new() { Min = new(-r.Width / 2, -deep, -r.Depth / 2), Max = new(r.Width / 2, r.Height, r.Depth / 2), Loose = geology.Reach + loose, Geology = geology, Field = p => MathF.Max(field(p), -deep - p.Y) };

    /// <summary>Distance to a box with rounded edges.</summary>
    private static float Box(Vector3 p, Vector3 half, float round)
    {
        var q = Vector3.Abs(p) - half + new Vector3(round);
        return Vector3.Max(q, Vector3.Zero).Length() + MathF.Min(MathF.Max(q.X, MathF.Max(q.Y, q.Z)), 0) - round;
    }

    public static readonly RockKind Tor = new("tor", "Tor", "Standing", "Piles of rounded granite blocks on a hilltop, left when the softer rock around them went")
    {
        Square = true, Rock = "granite", Budget = 1500, Uses = [.. RockKind.Wear, "stones", "steps"],
        Usual = r => r with { Width = 6, Height = 4.5f, Depth = 3.6f, Slope = 15, Stones = 0.5f, Steps = 0.5f, Lichen = 0.4f, Moss = 0.15f },
        Make = (r, deep) =>
        {
            var random = Rng.For(r.Seed, "tor");
            int stacks = 2 + (int)(r.Stones * 2.99f);
            var blocks = new List<(Vector3 At, Vector3 Half, Quaternion Turn)>();
            float w = r.Width / 2, d = r.Depth / 2, wide = w / stacks;
            int high = (int)(random.Next() * stacks);
            for (int s = 0; s < stacks; s++)
            {
                float x = -w + wide * (2 * s + 1), top = r.Height * (s == high ? 1 : random.Between(1 - r.Steps * 0.75f, 1 - r.Steps * 0.2f)), y = 0;
                // A core closes the holes between the blocks.
                blocks.Add((new(x, (top * 0.88f - deep) / 2, 0), new(wide * 1.02f, (top * 0.88f + deep) / 2, d * 0.42f), Quaternion.Identity));
                while (y < top * 0.97f)
                {
                    float thick = MathF.Min(r.Height * random.Between(0.2f, 0.34f), top - y);
                    if (top - y - thick < r.Height * 0.12f) thick = top - y;
                    float share = Geo.Lerp(1, 0.78f, y / r.Height) * random.Between(0.86f, 1.12f);
                    // Blocks press into each other a little, so that they hold together.
                    float down = y == 0 ? deep : thick * 0.04f;
                    blocks.Add((new(x + random.Around(wide * 0.16f), y + (thick - down) / 2, random.Around(d * 0.14f)), new(wide * share * 1.12f, (thick + down) / 2, d * random.Between(0.62f, 0.94f) * Geo.Lerp(1, 0.82f, y / r.Height)), Quaternion.CreateFromYawPitchRoll(random.Around(0.12f), random.Around(0.03f), random.Around(0.03f))));
                    y += thick;
                }
            }
            float size = MathF.Min(r.Height * 0.27f, MathF.Min(wide * 2, d));
            var geology = new Geology(r with { Fractures = r.Fractures * 0.6f }, -deep, r.Height, size, false, 0.3f);
            return Of(r, deep, geology, size * 0.1f, p =>
            {
                float all = float.MaxValue;
                foreach (var (at, half, turn) in blocks)
                {
                    float round = MathF.Min(half.X, MathF.Min(half.Y, half.Z)) * Geo.Lerp(0.3f, 1.15f, r.Rounding);
                    all = Geo.SmoothMin(all, Box(Vector3.Transform(p - at, Quaternion.Conjugate(turn)), half, round), size * 0.03f);
                }
                return all + geology.Worn(p) * 0.8f;
            });
        },
    };

    public static readonly RockKind Yardang = new("yardang", "Yardang", "Standing", "A long, streamlined ridge cut by the wind, like an upturned boat")
    {
        Rock = "sandstone", Budget = 1000, Uses = [.. RockKind.Wear, "undercut", "taper"],
        Usual = r => r with { Width = 11, Height = 3.4f, Depth = 3.8f, Slope = 10, Taper = 0.5f, Undercut = 0.4f, Lichen = 0, Tilt = 3 },
        Make = (r, deep) =>
        {
            int seed = (int)(uint)Rng.Key(r.Seed, "yardang");
            float w = r.Width / 2, d = r.Depth / 2, thin = MathF.Min(r.Height, r.Depth);
            var geology = new Geology(r, -deep, r.Height, thin * 0.6f, false, 0.5f);
            return Of(r, deep, geology, thin * 0.3f, p =>
            {
                // A blunt, high bow faces the wind, a long tail runs out behind it.
                float along = Math.Clamp(p.X / w, -1.2f, 1.2f), t = (along + 1) / 2, y = MathF.Max(p.Y, 0);
                float bow = MathF.Sqrt(Math.Clamp(t / 0.22f, 0, 1)), tail = MathF.Pow(Math.Clamp((1 - t) / 0.78f, 0, 1), 0.55f + r.Taper * 0.7f), body = bow * tail;
                float high = r.Height * body * (1 + 0.1f * Noise.At(new Vector3(p.X / (r.Height * 1.2f), 0, 0), seed)), up = Math.Clamp(y / r.Height, 0, 1);
                float wide = d * MathF.Sqrt(MathF.Max(body, 0)) * (1 - r.Taper * 0.8f * up) - r.Undercut * d * 0.35f * Geo.Bell((up - 0.14f) / 0.16f) + Noise.At(new Vector3(p.X, y, 0) / (r.Height * 0.8f), seed + 1) * d * 0.14f;
                float keel = p.Y - high + MathF.Abs(p.Z) / d * r.Height * 0.3f, ends = MathF.Max(-1 - along, along - 1) * w;
                return MathF.Max(Geo.SmoothMax(MathF.Abs(p.Z) - wide, keel, thin * (0.1f + r.Rounding * 0.3f)) * 0.6f, ends) + geology.Worn(p);
            });
        },
    };

    public static readonly RockKind Bridge = new("natural_bridge", "Natural bridge", "Openings", "Like an arch, but cut by a river, and flat enough to cross")
    {
        Square = true, Rock = "limestone", Budget = 1500, Uses = [.. RockKind.Wear, "opening"],
        Usual = r => r with { Width = 14, Height = 5, Depth = 4.5f, Slope = 15, Opening = 0.55f, Moss = 0.4f, Tilt = 2 },
        Make = (r, deep) =>
        {
            var random = Rng.For(r.Seed, "bridge");
            int seed = (int)(uint)Rng.Key(r.Seed, "bridge");
            float w = r.Width / 2, d = r.Depth / 2, wide = w * (0.28f + r.Opening * 0.5f), high = r.Height * (0.4f + r.Opening * 0.36f), deck = r.Height - high, thin = MathF.Min(deck, r.Depth), shift = random.Around(w * 0.12f), skew = random.Around(0.35f);
            var geology = new Geology(r, -deep, r.Height, MathF.Max(thin * 0.8f, r.Height * 0.05f));
            return Of(r, deep, geology, r.Depth * 0.15f, p =>
            {
                float y = MathF.Max(p.Y, 0), up = y / r.Height, along = p.X / w;
                float curve = Noise.At(new Vector3(p.X / (w * 0.7f), 0, 0), seed) * d * 0.3f;
                // Broad at the banks, narrowest over the water.
                float side = MathF.Abs(p.Z - curve) - d * (0.66f + 0.3f * along * along + 0.12f * Noise.At(new Vector3(p.X, y, p.Z > 0 ? 9 : 0) / (r.Height * 0.6f), seed + 1));
                float top = p.Y - r.Height * (0.97f + 0.03f * Noise.At(new Vector3(p.X, 0, p.Z) / (r.Height * 0.8f), seed + 2) - 0.06f * (1 - along * along));
                float body = Geo.SmoothMax(Geo.SmoothMax(side, MathF.Abs(p.X) - w * (1 - 0.1f * up), thin * 0.2f), top, thin * 0.15f);
                var at = new Vector2(p.X - shift - skew * p.Z + Noise.At(new Vector3(p.X, y, p.Z) / (r.Height * 0.5f), seed + 3) * wide * 0.14f, y) / new Vector2(wide, high);
                float hole = (MathF.Pow(MathF.Pow(MathF.Abs(at.X), 2.4f) + MathF.Pow(at.Y, 2.4f), 1 / 2.4f) - 1) * MathF.Min(wide, high);
                // Whatever has broken off, the deck still holds.
                float band = MathF.Max(MathF.Max(hole - deck * 0.55f, MathF.Abs(p.Z - curve) - d * 0.4f), p.Y - r.Height);
                float worn = geology.Worn(p);
                return Geo.SmoothMax(MathF.Min(Geo.SmoothMax(body, top, 0.01f) + worn * (top > -deck * 0.2f ? 0.3f : 1), band + worn * 0.4f), -hole, thin * 0.15f);
            });
        },
    };

    public static readonly RockKind Shelf = new("wave_shelf", "Wave-cut shelf", "Coast", "The flat step that waves leave at the foot of a cliff")
    {
        Square = true, Rock = "limestone", Budget = 1100, Uses = [.. RockKind.Wear, "steps", "tide"],
        Usual = r => r with { Width = 9, Height = 0.9f, Depth = 6, Slope = 6, Steps = 0.5f, Tide = 0.6f, Lichen = 0, Moss = 0 },
        Make = (r, deep) =>
        {
            int seed = (int)(uint)Rng.Key(r.Seed, "shelf");
            float w = r.Width / 2, d = r.Depth / 2, size = MathF.Min(r.Width, r.Depth);
            var geology = new Geology(r, -deep, r.Height, MathF.Min(r.Height * 1.4f, size * 0.5f), false, 0.8f);
            return Of(r, deep, geology, r.Height * 0.4f, p =>
            {
                // Two or three steps down to the sea, which is in front, with pools and channels.
                float edge = Noise.Fractal(new Vector3(p.X, 0, p.Z) / (size * 0.3f), seed, 3), sea = p.Z / d + edge * 0.55f, channel = MathF.Abs(Noise.At(new Vector3(p.X, 0, p.Z * 0.35f) / (size * 0.2f), seed + 1));
                float high = r.Height * (1 - r.Steps * (0.32f * Geo.Smooth(-0.12f, 0, sea) + 0.34f * Geo.Smooth(0.42f, 0.52f, sea)) - 0.28f * Geo.Smooth(0.09f, 0.02f, channel) * Geo.Smooth(-0.7f, 0.2f, sea) - 0.14f * Geo.Smooth(0.3f, 0.5f, Noise.At(new Vector3(p.X, 0, p.Z) / (size * 0.13f), seed + 2)));
                float front = p.Z - d * (0.9f + edge * 0.35f), sides = MathF.Abs(p.X) - w * (0.93f + 0.12f * Noise.At(new Vector3(p.X > 0 ? 5 : 0, 0, p.Z / (size * 0.2f)), seed + 3));
                float worn = geology.Worn(p);
                return MathF.Max(Geo.SmoothMax(MathF.Max(front, sides) + worn, (p.Y - high) * 0.6f + worn * 0.16f, r.Height * 0.1f), -d - p.Z);
            });
        },
    };

    public static readonly RockKind Pillows = new("pillow_lava", "Pillow lava", "Volcanic", "Round cushions, from lava that ran into water")
    {
        Smooth = true, Rock = "basalt", Budget = 1500, Uses = ["stones", "roughness", "chips", "tide"],
        Usual = r => r with { Width = 4, Height = 1.7f, Depth = 3, Slope = 12, Stones = 0.5f, Lichen = 0.15f },
        Fix = r => r with { Layers = 0, Fractures = 0, Pits = 0, Rounding = 0.85f, Chips = 0.1f, Roughness = 0.4f },
        Make = (r, deep) =>
        {
            var random = Rng.For(r.Seed, "pillows");
            int count = 14 + (int)(r.Stones * 34);
            float w = r.Width / 2, d = r.Depth / 2, size = MathF.Sqrt((w * d + r.Height * (w + d)) * 1.5f / count) * 0.72f;
            var pillows = Enumerable.Range(0, count).Select(i =>
            {
                // Evenly over a dome.
                float up = (i + 0.3f) / count, a = i * 2.39996f + random.Around(0.3f), far = MathF.Sqrt(1 - up * up), s = size * random.Between(0.75f, 1.2f);
                return (At: new Vector3(MathF.Cos(a) * far * (w - s), up * (r.Height - s * 0.72f), MathF.Sin(a) * far * (d - s)), Half: new Vector3(s * random.Between(1, 1.45f), s * 0.72f, s), Yaw: random.Between(0, MathF.PI));
            }).ToArray();
            var geology = new Geology(r, -deep, r.Height, size * 1.2f);
            return Of(r, deep, geology, size * 0.5f, p =>
            {
                // A heap under them fills what they leave open.
                float all = (new Vector3(p.X / w, MathF.Max(p.Y, 0) / r.Height, p.Z / d).Length() - 0.78f) * MathF.Min(r.Height, MathF.Min(w, d));
                foreach (var (at, half, yaw) in pillows)
                {
                    var q = p - at;
                    if (p.Y < at.Y && at.Y < size) q.Y *= 0.3f;
                    (float s, float c) = MathF.SinCos(yaw);
                    q = new Vector3(q.X * c + q.Z * s, q.Y, q.Z * c - q.X * s) / half;
                    all = Geo.SmoothMin(all, (q.Length() - 1) * half.Y, size * 0.05f);
                }
                return all + geology.Worn(p);
            });
        },
    };

    public static readonly RockKind Flow = new("lava_flow", "Ropy lava", "Volcanic", "A tongue of lava whose skin was pushed into ropes as it ran (pahoehoe)")
    {
        Smooth = true, Rock = "basalt", Budget = 1600, Uses = ["steps", "roughness", "pits"],
        Usual = r => r with { Width = 3.4f, Height = 0.8f, Depth = 4, Slope = 10, Steps = 0.5f, Lichen = 0 },
        Fix = r => r with { Layers = 0, Fractures = 0, Chips = 0, Rounding = 0.8f, Roughness = 0.35f, Pits = 0.1f },
        Make = (r, deep) =>
        {
            int seed = (int)(uint)Rng.Key(r.Seed, "flow");
            float w = r.Width / 2, d = r.Depth / 2, rope = MathF.Min(r.Width, r.Depth) * 0.13f;
            var geology = new Geology(r, -deep, r.Height, r.Height * 0.8f);
            return Of(r, deep, geology, r.Height * 0.4f, p =>
            {
                float wander = Noise.At(new Vector3(p.X, 0, p.Z) / (w * 0.8f), seed), x = p.X / w, z = p.Z / d;
                // Toes at the front, each with a skin of its own.
                float lobes = 0.16f * MathF.Abs(MathF.Sin(x * 5 + wander * 2 + seed % 7)), edge = MathF.Sqrt(x * x * (1 + 0.3f * wander) + (z > 0 ? z * z * (1 + lobes * 1.6f) : z * z * 0.9f)) / 0.95f;
                float high = r.Height * (0.94f - 0.12f * r.Steps) * MathF.Pow(MathF.Max(0, 1 - MathF.Pow(edge, 3.2f)), 0.5f) * (0.86f + 0.14f * -z);
                // Ropes bend forward where the lava ran fastest.
                float run = p.Z + x * x * d * 0.75f + wander * rope * 2.4f, wave = MathF.Abs(MathF.Sin(run / rope * MathF.PI / 2 + Noise.At(new Vector3(p.X, 0, p.Z) / (rope * 3), seed + 1) * 1.3f));
                high += r.Height * 0.6f * r.Steps * (wave - 0.6f) * Geo.Smooth(1, 0.8f, edge) * (0.55f + 0.45f * Geo.Smooth(-0.4f, 0.3f, Noise.At(new Vector3(p.X, 0, p.Z) / (w * 0.6f), seed + 2)));
                float low = (edge - 1) * MathF.Min(w, d);
                return Geo.SmoothMax((p.Y - high) * 0.55f, low, r.Height * 0.12f) + geology.Worn(p) * 0.7f;
            });
        },
    };

    public static readonly RockKind Flowstone = new("flowstone", "Flowstone", "Caves and minerals", "Stone curtains where water ran down the wall of a cave. Its back belongs against that wall")
    {
        Square = true, Smooth = true, Rock = "limestone", Budget = 1300, Uses = ["rounding", "roughness", "steps", "stones"], Fix = Towers.Dripped,
        Usual = r => r with { Width = 3.2f, Height = 3.4f, Depth = 1.3f, Slope = 10, Steps = 0.5f, Stones = 0.5f, Lichen = 0, Wet = 0.5f, Colors = 0.8f },
        Hidden = (r, p) => p.Z < -r.Depth * 0.47f,
        Make = (r, deep) =>
        {
            int seed = (int)(uint)Rng.Key(r.Seed, "flowstone");
            float w = r.Width / 2, d = r.Depth, fold = r.Width / (5 + r.Stones * 9);
            var geology = new Geology(r, -deep, r.Height, MathF.Min(r.Depth, r.Width) * 0.6f);
            return Of(r, deep, geology, d * 0.3f, p =>
            {
                float y = MathF.Max(p.Y, 0), up = y / r.Height, x = p.X / w;
                // Tiers: each hangs over the one below, with a fringe of points.
                float drop = 0.16f * MathF.Abs(MathF.Sin(p.X / fold * MathF.PI + seed % 5)) + 0.1f * Noise.At(new Vector3(p.X / (w * 0.5f), 0, 0), seed);
                float tier = (up + drop * 0.5f) * (2 + r.Steps * 2.5f), inside = tier - MathF.Floor(tier);
                float bulge = r.Steps * 0.34f * MathF.Pow(1 - inside, 0.7f) * Geo.Smooth(0, 0.14f, inside);
                float curtain = MathF.Abs(MathF.Sin(p.X / fold * MathF.PI + Noise.At(new Vector3(p.X / fold * 0.5f, up * 1.5f, 0), seed + 1) * 1.6f)) * 0.15f;
                float front = -d / 2 + d * (0.98f * (1 - 0.62f * MathF.Pow(up, 0.8f)) * (1 - 0.65f * x * x) * (0.62f + bulge + curtain));
                float sides = MathF.Abs(p.X) - w * (0.98f - 0.12f * up + 0.06f * Noise.At(new Vector3(x > 0 ? 4 : 0, up * 4, 0), seed + 2)), top = p.Y - r.Height * (0.96f + 0.04f * Noise.At(new Vector3(p.X / (w * 0.4f), 0, 0), seed + 3));
                return MathF.Max(Geo.SmoothMax(Geo.SmoothMax((p.Z - front) * 0.6f, sides, d * 0.15f), top, d * 0.14f) + geology.Worn(p), -d / 2 - p.Z);
            });
        },
    };

    public static readonly RockKind Travertine = new("travertine", "Travertine terraces", "Caves and minerals", "Steps of shallow pools that a warm spring has built, as at Pamukkale. Put water into them")
    {
        Square = true, Smooth = true, Rock = "chalk", Budget = 2200, Uses = ["steps", "roughness", "stones"],
        Usual = r => r with { Width = 8, Height = 2.8f, Depth = 7, Slope = 8, Steps = 0.5f, Stones = 0.5f, Lichen = 0, Wet = 0.5f, Colors = 0.35f },
        Fix = r => r with { Layers = 0, Fractures = 0, Chips = 0, Pits = 0, Rounding = 0.8f, Roughness = 0.25f },
        Make = (r, deep) =>
        {
            var random = Rng.For(r.Seed, "travertine");
            int seed = (int)(uint)Rng.Key(r.Seed, "travertine"), pools = (int)((10 + r.Stones * 16) * r.Style switch { Style.Realistic => 1, Style.Stylized => 0.65f, _ => 0.42f });
            // A pool needs a deep basin and a thick rim to survive on a few hundred triangles.
            float clear = r.Style == Style.LowPoly ? 1.7f : 1;
            float w = r.Width / 2, d = r.Depth / 2, size = MathF.Sqrt(r.Width * r.Depth / pools), rim = size * 0.09f * clear, sunk = r.Height * (0.03f + r.Steps * 0.05f) * clear;
            // Each pool is a round basin with a level of its own, lower towards the front. Higher ones stand over lower ones.
            var basins = Enumerable.Range(0, pools).Select(i =>
            {
                float down = (i + 0.5f) / pools, x = (i * 0.61803f + random.Around(0.08f) + 1) % 1 * 2 - 1;
                return (At: new Vector2(x * (w - size * 0.45f), Geo.Lerp(-d + size * 0.4f, d - size * 0.62f, down)), Wide: size * random.Between(0.62f, 0.9f), Top: r.Height * MathF.Max(0.1f, 1 - down * (0.93f + random.Around(0.03f))));
            }).ToArray();
            var geology = new Geology(r, -deep, r.Height, size * 0.35f);
            return Of(r, deep, geology, r.Height * 0.12f, p =>
            {
                float all = float.MaxValue;
                var at = new Vector2(p.X, p.Z);
                foreach (var b in basins)
                {
                    var q = at - b.At;
                    if (q.Length() > b.Wide * 1.8f + size) continue;
                    float angle = MathF.Atan2(q.Y, q.X), scallop = 0.05f * MathF.Abs(MathF.Sin(angle * 5 + b.Wide * 40)) + 0.12f * Noise.At(new Vector3(MathF.Cos(angle) * 1.4f, MathF.Sin(angle) * 1.4f, b.Top * 9), seed);
                    // The wall below bulges outwards, where the water runs over it.
                    float below = MathF.Max(0, b.Top - p.Y), far = q.Length() - b.Wide * (1 + scallop) - MathF.Min(below * 0.22f, size * 0.25f) + rim * Geo.Smooth(0, rim * 2.5f, below);
                    float basin = MathF.Max(far, p.Y - b.Top), pool = MathF.Max(far + rim * 1.8f, b.Top - sunk - p.Y);
                    all = MathF.Min(all, Geo.SmoothMax(basin, -pool, rim * 0.6f));
                }
                return MathF.Min(all, size * 2) * 0.8f + geology.Worn(p) * 0.4f;
            });
        },
    };

    public static readonly RockKind Concretion = new("concretion", "Concretion", "Loose", "A nearly perfect stone ball that grew inside softer rock, such as the Moeraki Boulders")
    {
        Smooth = true, Rock = "limestone", Budget = 420, Collision = Collision.Convex, Sunk = 0.25f, Uses = ["roughness", "opening", "tide"],
        Usual = r => r with { Width = 1.8f, Height = 1.5f, Depth = 1.8f, Slope = 12, Opening = 0.5f, Lichen = 0.1f, Colors = 0.6f },
        Fix = r => r with { Layers = 0, Fractures = 0, Chips = 0, Pits = 0, Rounding = 0.9f, Roughness = 0.2f },
        Make = (r, deep) =>
        {
            int seed = (int)(uint)Rng.Key(r.Seed, "concretion");
            // The ball rests on its lower part, which is in the ground.
            float tall = r.Height * 1.22f, middle = r.Height - tall / 2, small = MathF.Min(tall, MathF.Min(r.Width, r.Depth)) / 2, cell = small * 0.95f;
            Vector3 half = new(r.Width / 2, tall / 2, r.Depth / 2);
            var geology = new Geology(r, -deep, r.Height, small);
            return Of(r, deep, geology, small * 0.1f, p =>
            {
                var q = p - new Vector3(0, middle, 0);
                if (p.Y < 0) q.Y = MathF.Max(q.Y, -middle);
                // Cracks run over it like the seams of a ball (a septarian nodule).
                var on = q / MathF.Max(q.Length(), 1e-4f) * small;
                float crack = Geo.Smooth(0.12f, 0.0f, MathF.Abs(Noise.At(on / cell + new Vector3(3), seed))) * (r.Opening - 0.2f);
                return ((q / half).Length() - 1) * small + crack * small * 0.2f + geology.Worn(p);
            });
        },
    };
}
