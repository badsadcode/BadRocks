using System.Numerics;

namespace BadRocks.Core.Kinds;

/// <summary>Bodies of ore that players dig free and mine in chunks.</summary>
internal static class Ore
{
    /// <summary>What lies between the ground and the top of a deposit of which nothing shows.</summary>
    public const float Cover = 0.4f;

    public static readonly RockKind Deposit = new("ore_deposit", "Ore deposit", "Ore", "A large body of ore, mostly under the ground, that comes apart in chunks")
    {
        Mined = true, Mineral = true, Rock = "granite", Budget = 1600, Uses = ["showing", "chunk", "fractures", "rounding", "roughness"],
        Usual = r => r with { Width = 8, Height = 5, Depth = 6.5f, Showing = 0.22f, Chunk = 1.6f, Slope = 45, Vein = 0.6f, Mineral = "copper", Moss = 0.1f, Lichen = 0.1f },
        Make = (r, deep) =>
        {
            int lobes = (int)(uint)Rng.Key(r.Seed, "deposit");
            Vector3 half = new Vector3(r.Width, r.Height, r.Depth) / 2;
            // A lopsided ball: boxy below, and narrower towards the top, which is what one sees of it at first.
            float Radius(Vector3 way)
            {
                var a = Vector3.Abs(way);
                float power = Geo.Lerp(2.6f, 1.75f, Geo.Smooth(-0.2f, 0.8f, way.Y)), box = MathF.Pow(MathF.Pow(a.X, power) + MathF.Pow(a.Y, power) + MathF.Pow(a.Z, power), -1 / power);
                return 0.98f * box * (1 + 0.24f * Noise.At(way * 1.5f, lobes));
            }
            var deposit = Core.Deposit.Of(i => Rng.For(r.Seed + (ulong)i * 7919, "chunks"), half, Radius, r.Chunk, 0.03f + r.Roughness * 0.16f, 0.025f + r.Fractures * 0.07f, 0.02f + r.Rounding * 0.07f, r.Budget);
            deposit.Move(new(0, half.Y - deep, 0));
            var solid = deposit.Whole;
            return new Shape
            {
                Min = solid.Points.Aggregate(Vector3.Min), Max = solid.Points.Aggregate(Vector3.Max), Solid = solid, Deposit = deposit,
                Geology = new Geology(r, -deep, r.Height - deep, MathF.Min(r.Height, r.Depth)),
            };
        },
    };
}
