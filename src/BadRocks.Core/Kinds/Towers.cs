using System.Numerics;

namespace BadRocks.Core.Kinds;

/// <summary>Formations that are widest or narrowest at certain heights: all of them are outlines turned around an upright axis, and then worn.</summary>
internal static class Towers
{
    /// <summary>One axis. Everything is a share of the whole: place and width of half the width, height of the height.</summary>
    private readonly record struct Core(Vector2 At, float Wide, float High, Vector2 Lean = default);

    /// <param name="Outline">Width at a height, both from 0 to 1. The second number is a random one for this axis.</param>
    /// <param name="Sides">Flat sides, or 0 for a round one.</param>
    /// <param name="Steep">How fast the outline changes at most, so that distances are not overestimated.</param>
    /// <param name="Uneven">How far it is from round.</param>
    private sealed record Form(Func<float, float, float> Outline, int Sides = 0, float Steep = 1, float Uneven = 0.12f, float Wear = 0.8f, float Cracks = 0.5f, float Melt = 0.1f);

    private static Shape Make(RockRecipe r, float deep, Form form, Core[] cores, Func<Vector3, float>? extra = null)
    {
        var random = Rng.For(r.Seed, "tower");
        int seed = (int)(uint)Rng.Key(r.Seed, "tower");
        float w = r.Width / 2, d = r.Depth / 2, thin = MathF.Min(w, d) * cores[0].Wide;
        float narrow = Enumerable.Range(0, 41).Select(i => form.Outline(i / 40f * 0.9f, 0.5f)).Min();
        // Low, wide ones change little on the way up, or they would get a waist.
        float tall = MathF.Min(1, r.Height / r.Width * 1.2f);
        var geology = new Geology(r, -deep, r.Height, MathF.Max(MathF.Min(thin * 2, r.Height) * Math.Clamp(narrow * 1.3f, 0.22f, 1) * form.Wear, r.Height * 0.03f), false, form.Cracks);
        float round = Geo.Lerp(0.05f, 0.45f, r.Rounding) * thin * 0.5f;
        var sides = new (Vector2 Way, float Far)[cores.Length][];
        for (int c = 0; c < cores.Length; c++)
        {
            float start = random.Between(0, MathF.Tau);
            sides[c] = [.. Enumerable.Range(0, form.Sides).Select(i => { float a = start + (i + random.Around(0.26f)) * MathF.Tau / form.Sides; return (new Vector2(MathF.Cos(a), MathF.Sin(a)), random.Between(0.78f, 0.98f)); })];
        }
        return new Shape
        {
            Min = new(-w, -deep, -d), Max = new(w, r.Height, d), Loose = geology.Reach + thin * 0.3f, Geology = geology,
            Field = p =>
            {
                float all = float.MaxValue, y = MathF.Max(p.Y, 0), worn = geology.Worn(p);
                for (int c = 0; c < cores.Length; c++)
                {
                    var core = cores[c];
                    float high = r.Height * core.High, up = y / high;
                    var unit = (new Vector2(p.X / w, p.Z / d) - core.At - core.Lean * MathF.Min(up, 1.2f)) / core.Wide;
                    float far = unit.Length();
                    if (form.Sides > 0) { float flat = float.MinValue; foreach (var (way, at) in sides[c]) flat = Geo.SmoothMax(flat, Vector2.Dot(unit, way) / at, 0.12f + r.Rounding * 0.3f); far = Geo.Lerp(far, flat, 0.85f); }
                    var turn = far > 1e-4f ? unit / MathF.Max(unit.Length(), 1e-4f) : Vector2.UnitX;
                    far /= 1 + form.Uneven * (Noise.At(new Vector3(turn * 1.3f, up * 2.2f * tall + c * 7), seed) + 0.5f * Noise.At(new Vector3(turn * 3.1f, up * 5 * tall + c * 7), seed + 1));
                    float side = (far - form.Outline(Math.Clamp(up, 0, 1), Noise.Random(c, 1, 0, seed))) * core.Wide * MathF.Min(w, d) / form.Steep;
                    float top = p.Y - high * (1 - 0.03f * (1 + Noise.At(new Vector3(unit * 2, c), seed + 2)));
                    all = Geo.SmoothMin(all, Geo.SmoothMax(side + worn, top + worn * 0.5f, round), thin * form.Melt);
                }
                if (extra is not null) all = MathF.Min(all, extra(p) + worn);
                return MathF.Max(all, -deep - p.Y);
            },
        };
    }

    private static Core[] One(RockRecipe r, float lean = 0.06f) { var random = Rng.For(r.Seed, "lean"); return [new(default, 1, 1, new(random.Around(lean), random.Around(lean)))]; }

    /// <summary>A large one with smaller ones around it.</summary>
    private static Core[] Several(RockRecipe r, int count, float wide, float least, float spread, float lean = 0.05f)
    {
        var random = Rng.For(r.Seed, "several");
        float start = random.Between(0, MathF.Tau);
        return [.. Enumerable.Range(0, count).Select(i =>
        {
            float a = start + i * 2.39996f + random.Around(0.4f), size = i == 0 ? 1 : random.Between(least, 0.85f), far = i == 0 ? spread * 0.25f : random.Between(0.75f, 1) * spread;
            return new Core(new Vector2(MathF.Cos(a), MathF.Sin(a)) * far, wide * MathF.Sqrt(size), size, new(random.Around(lean), random.Around(lean)));
        })];
    }

    private static float Dome(float up, float power = 2) => MathF.Pow(MathF.Max(0, 1 - MathF.Pow(up, power)), 1 / power);

    // ---------------------------------------------------------------- standing

    public static readonly RockKind Hoodoo = new("hoodoo", "Hoodoo", "Standing", "A thin column with a hard cap that keeps the rain off it")
    {
        Rock = "sandstone", Budget = 900, Uses = [.. RockKind.Wear, "undercut", "stones"],
        Usual = r => r with { Width = 3.2f, Height = 6, Depth = 3, Slope = 18, Undercut = 0.5f, Stones = 0.35f, Tilt = 2, Lichen = 0 },
        Make = (r, deep) =>
        {
            float neck = 0.62f - r.Undercut * 0.36f;
            // Soft and hard layers make beads of the shaft.
            float Outline(float up, float own) => up > 0.8f + own * 0.04f
                ? MathF.Min(1, Geo.Lerp(neck, 1, Geo.Smooth(0.8f + own * 0.04f, 0.87f, up))) * Geo.Lerp(1, 0.72f, Geo.Smooth(0.9f, 1, up))
                : Geo.Lerp(Geo.Lerp(0.98f, neck + 0.1f, Geo.Smooth(0, 0.4f, up)), neck, Geo.Smooth(0.35f, 0.8f, up)) * (1 + 0.13f * MathF.Sin(up * 34 + own * 9) * Geo.Smooth(0.05f, 0.2f, up));
            int count = 1 + (int)(r.Stones * 3.99f);
            return Make(r, deep, new(Outline, 0, 2.2f, 0.16f, 0.85f, 0.35f), count == 1 ? One(r) : Several(r, count, 0.42f, 0.5f, 0.56f));
        },
    };

    public static readonly RockKind Mushroom = new("mushroom_rock", "Mushroom rock", "Standing", "Wide on top and narrow at the foot, worn by blown sand")
    {
        Rock = "sandstone", Budget = 800, Uses = [.. RockKind.Wear, "undercut"],
        Usual = r => r with { Width = 3.8f, Height = 3.2f, Depth = 3.4f, Slope = 15, Undercut = 0.6f, Tilt = 3, Lichen = 0 },
        Make = (r, deep) =>
        {
            float neck = 0.72f - r.Undercut * 0.42f;
            return Make(r, deep, new((up, own) => up < 0.3f ? Geo.Lerp(neck + 0.16f, neck, Geo.Smooth(0, 0.3f, up)) : up < 0.62f ? Geo.Lerp(neck, 1, Geo.Smooth(0.3f, 0.62f, up)) : Dome((up - 0.62f) / 0.4f, 2.3f), 0, 2.4f, 0.2f, 0.9f, 0.4f), One(r, 0.12f));
        },
    };

    public static readonly RockKind Butte = new("butte", "Butte, mesa", "Standing", "A flat-topped hill with cliffs around, over a skirt of rubble. A wide one is a mesa")
    {
        Rock = "sandstone", Budget = 1800, Uses = [.. RockKind.Wear, "taper"],
        // Few thick beds: many thin ones would make shelves of the walls.
        Fix = r => r with { Layers = r.Layers * 0.3f, LayerHeight = MathF.Max(r.LayerHeight, MathF.Round(MathF.Min(r.Height * 0.3f, 4), 2)), Chips = 0.35f },
        Usual = r => r with { Width = 26, Height = 20, Depth = 22, Slope = 12, Taper = 0.45f, Tilt = 1, Lichen = 0, Fractures = 0.75f },
        Make = (r, deep) =>
        {
            float foot = 0.24f + r.Taper * 0.4f, wall = 1 - r.Taper * 0.85f;
            return Make(r, deep, new((up, _) => up < foot ? Geo.Lerp(1, wall, MathF.Pow(up / foot, 0.8f)) : wall * (1 - 0.06f * (up - foot) - (up > 0.86f ? 0.05f : 0)), 8, 1.7f, 0.3f, 0.62f * MathF.Min(1, r.Height / r.Width * 1.4f), 1), One(r, 0));
        },
    };

    public static readonly RockKind Inselberg = new("inselberg", "Inselberg", "Standing", "A smooth stone dome alone in a plain, such as the Sugarloaf")
    {
        Rock = "granite", Budget = 1100, Uses = [.. RockKind.Wear, "taper"],
        Usual = r => r with { Width = 34, Height = 20, Depth = 28, Slope = 12, Taper = 0.4f, Moss = 0.15f, Lichen = 0.35f, Colors = 0.8f },
        Fix = r => r with { Rounding = 0.85f, Fractures = 0.25f, Chips = 0.15f, Roughness = 0.15f, Layers = MathF.Min(r.Layers, 0.2f) },
        Make = (r, deep) => Make(r, deep, new((up, _) => Dome(up, 2.6f - r.Taper * 1.7f), 0, 1.8f, 0.16f, 0.8f, 0.5f), One(r, 0.14f)),
    };

    public static readonly RockKind Karst = new("karst_tower", "Karst tower", "Standing", "A steep, green limestone hill, as in Guilin or Ha Long Bay")
    {
        Rock = "limestone", Budget = 1800, Uses = [.. RockKind.Wear, "undercut", "taper", "stones", "tide"],
        Usual = r => r with { Width = 24, Height = 30, Depth = 20, Slope = 12, Undercut = 0.4f, Taper = 0.4f, Stones = 0.4f, Moss = 0.62f, Tide = 0 },
        Fix = r => r with { Layers = r.Layers * 0.3f, LayerHeight = MathF.Max(r.LayerHeight, 3.5f), Fractures = 0.6f, Chips = MathF.Min(r.Chips, 0.25f) },
        Make = (r, deep) =>
        {
            int count = 1 + (int)(r.Stones * 3.99f);
            float bite = r.Undercut * 0.2f;
            return Make(r, deep, new((up, own) => MathF.Pow(Dome(up, 3.4f - r.Taper * 1.6f), 1) * (1 - 0.18f * r.Taper * up) * (1 - bite * Geo.Bell((up - 0.05f) / 0.07f)) * (1 + 0.05f * MathF.Sin(up * 17 + own * 9)), 6, 2, 0.3f, 0.62f, 0.9f, 0.06f), count == 1 ? One(r, 0.08f) : Several(r, count, 0.62f, 0.45f, 0.42f));
        },
    };

    public static readonly RockKind Menhir = new("standing_stone", "Standing stone", "Set by people", "A rough stone put on end long ago (a menhir)")
    {
        Rock = "granite", Budget = 420, Uses = [.. RockKind.Wear, "taper"], Sunk = 0.2f,
        Usual = r => r with { Width = 1.2f, Height = 3, Depth = 0.8f, Slope = 15, Taper = 0.4f, Lichen = 0.5f, Moss = 0.15f },
        Make = (r, deep) =>
        {
            var random = Rng.For(r.Seed, "menhir");
            float slant = random.Around(0.35f), shoulder = random.Between(0.62f, 0.85f);
            var shape = Make(r, deep, new((up, _) => (0.9f + 0.1f * MathF.Sin(up * 3)) * (1 - r.Taper * 0.55f * up) * (up < shoulder ? 1 : 1 - 0.45f * r.Taper * (up - shoulder) / (1 - shoulder)), 5, 1.2f, 0.12f, 0.95f, 0.25f), One(r, 0.12f));
            // The top is broken off at a slant.
            return shape with { Field = p => Geo.SmoothMax(shape.Field!(p), p.Y - r.Height * 0.97f + (p.X * MathF.Sign(slant) + r.Width / 2) * MathF.Abs(slant) * 2, 0.05f * r.Width) };
        },
    };

    // ---------------------------------------------------------------- caves and minerals

    public static readonly RockKind Stalagmite = new("stalagmite", "Stalagmite", "Caves and minerals", "Grows up from the floor of a cave, where water drips")
    {
        Smooth = true, Rock = "limestone", Budget = 700, Uses = ["rounding", "roughness", "taper", "stones"], Fix = Dripped,
        Usual = r => r with { Width = 1.4f, Height = 1.8f, Depth = 1.2f, Slope = 10, Taper = 0.5f, Stones = 0.6f, Lichen = 0, Wet = 0.5f, Colors = 0.7f },
        Make = (r, deep) => Make(r, deep, new((up, own) => MathF.Pow(1 - up * 0.97f, 0.45f + r.Taper * 0.6f) * Rings(up, own, 0.10f), 0, 1.4f, 0.12f, 1, 0, 0.2f), Group(r, 0.4f), Crust(r)),
    };

    public static readonly RockKind Stalactite = new("stalactite", "Stalactite", "Caves and minerals", "Hangs from the ceiling of a cave. Its origin is at the ceiling")
    {
        Smooth = true, Rock = "limestone", Budget = 700, Hangs = true, Uses = ["rounding", "roughness", "taper", "stones"], Fix = Dripped,
        Usual = r => r with { Width = 1.4f, Height = 1.8f, Depth = 1.1f, Slope = 10, Taper = 0.65f, Stones = 0.75f, Lichen = 0, Wet = 0.5f, Colors = 0.7f },
        Make = (r, deep) => Make(r, deep, new((up, own) => MathF.Max(0.05f, MathF.Pow(1 - up * 0.98f, 0.55f + r.Taper * 0.75f)) * Rings(up, own, 0.06f), 0, 1.4f, 0.14f, 1, 0, 0.12f), Group(r, 0.25f), Crust(r)),
    };

    public static readonly RockKind CaveColumn = new("cave_column", "Cave column", "Caves and minerals", "A stalactite and a stalagmite that have grown together, from floor to ceiling")
    {
        Smooth = true, Rock = "limestone", Budget = 900, Uses = ["rounding", "roughness", "taper", "stones"], Fix = Dripped,
        Usual = r => r with { Width = 1.7f, Height = 3.4f, Depth = 1.5f, Slope = 10, Taper = 0.5f, Stones = 0.3f, Lichen = 0, Wet = 0.4f, Colors = 0.7f },
        Make = (r, deep) =>
        {
            int count = 1 + (int)(r.Stones * 2.99f);
            float waist = 0.95f - r.Taper * 0.85f;
            var random = Rng.For(r.Seed, "columns of a cave");
            var cores = Several(r, count, count == 1 ? 1 : 0.62f, 0.5f, count == 1 ? 0 : 0.4f, 0.03f).Select(c => c with { High = 1 }).ToArray();
            return Make(r, deep, new((up, own) => { float middle = 0.42f + own * 0.2f, t = up < middle ? 1 - up / middle : (up - middle) / (1 - middle); return Geo.Lerp(waist, 1, MathF.Pow(t, 1.8f)) * Rings(up, own, 0.07f); }, 0, 1.4f, 0.16f, 0.9f, 0, 0.3f), cores);
        },
    };

    public static readonly RockKind Tufa = new("tufa_tower", "Tufa tower", "Caves and minerals", "A lumpy chimney that grew under a salt lake")
    {
        Smooth = true, Rock = "limestone", Budget = 1500, Uses = ["rounding", "roughness", "pits", "taper", "stones"],
        Usual = r => r with { Width = 3, Height = 4.2f, Depth = 2.8f, Slope = 12, Taper = 0.5f, Stones = 0.6f, Lichen = 0, Colors = 0.6f },
        Fix = r => r with { Layers = 0, Fractures = 0, Chips = 0, Rounding = 0.8f, Roughness = 0.6f, Pits = 0.3f },
        Make = (r, deep) =>
        {
            int seed = (int)(uint)Rng.Key(r.Seed, "tufa");
            float lump = MathF.Min(r.Width, r.Depth) * 0.32f;
            var shape = Make(r, deep, new((up, own) => (1 - (0.25f + r.Taper * 0.5f) * up) * MathF.Min(1, Dome(up, 5)) * (0.86f + 0.14f * MathF.Sin(up * 11 + own * 8)), 0, 1.6f, 0.3f, 0.8f, 0, 0.1f), Several(r, 2 + (int)(r.Stones * 5), 0.48f, 0.35f, 0.5f));
            // Cauliflower: every lump grew on another one.
            return shape with { Loose = shape.Loose + lump * 0.4f, Field = p => MathF.Max((shape.Field!(p) - Geo.Smooth(0.75f, 0, MathF.Sqrt(Noise.Cells(p / lump, seed))) * lump * 0.36f) * 0.75f, -deep - p.Y) };
        },
    };

    /// <summary>The thin sheet of dripstone that joins the members of a group.</summary>
    private static Func<Vector3, float>? Crust(RockRecipe r)
    {
        if (r.Stones < 0.1f) return null;
        var half = new Vector3(r.Width * 0.46f, r.Height * 0.07f, r.Depth * 0.46f);
        return p => ((p / half with { Y = p.Y > 0 ? half.Y : r.Height }).Length() - 1) * half.Y;
    }

    /// <summary>Stone that water has left behind is smooth, whatever it is made of.</summary>
    internal static RockRecipe Dripped(RockRecipe r) => r with { Layers = 0, Fractures = 0, Chips = 0, Pits = 0, Rounding = 0.9f, Roughness = 0.3f };
    private static float Rings(float up, float own, float much) => 1 + much * MathF.Sin(up * (19 + own * 9) + own * 20) * Geo.Smooth(0, 0.1f, up) + much * 0.6f * MathF.Sin(up * 47 + own * 31);
    private static Core[] Group(RockRecipe r, float wide) { int count = 1 + (int)(r.Stones * 9.99f); return count == 1 ? One(r, 0.04f) : Several(r, count, wide, 0.18f, 0.7f, 0.03f); }
}
