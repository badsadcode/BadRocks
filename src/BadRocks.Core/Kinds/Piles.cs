using System.Numerics;

namespace BadRocks.Core.Kinds;

/// <summary>Everything that consists of single stones: groups, stacks, piles, and rocks split along cracks.</summary>
internal static class Piles
{
    private static readonly HashSet<string> Usual = ["stones", "chips", "rounding"];

    private static RockKind Of(string id, string label, string family, string about, int budget, Func<RockRecipe, RockRecipe> usual, Action<RockRecipe, Heap, Rng> build, string rock = "granite", params string[] uses) =>
        new(id, label, family, about)
        {
            Rock = rock, Budget = budget, Heaped = true, Mineral = id is "crystals" or "geode" or "step_crystals", Uses = [.. Usual, .. uses], Usual = usual,
            Make = (r, deep) =>
            {
                var heap = new Heap(r, r.Style == Style.LowPoly ? 1 : 0);
                build(r, heap, Rng.For(r.Seed, id));
                heap.Fit();
                return new Shape { Min = new(-r.Width / 2, -deep, -r.Depth / 2), Max = new(r.Width / 2, r.Height, r.Depth / 2), Heap = heap, Geology = new(r, -deep, r.Height, MathF.Min(r.Height, MathF.Min(r.Width, r.Depth))) };
            },
        };

    // ---------------------------------------------------------------- loose

    public static readonly RockKind Group = Of("boulder_group", "Boulder group", "Loose", "Large boulders that lean on each other, with smaller ones around", 640,
        r => r with { Width = 4.6f, Height = 2.2f, Depth = 3.6f, Slope = 12, Stones = 0.5f, Moss = 0.3f }, (r, heap, random) =>
        {
            float w = r.Width / 2, d = r.Depth / 2, h = r.Height, turn = random.Between(-0.5f, 0.5f);
            int large = 2 + (int)(random.Next() * 1.99f);
            for (int i = 0; i < large; i++)
            {
                float size = i == 0 ? 1 : random.Between(0.55f, 0.8f), a = turn + (i == 1 ? 0 : i == 2 ? 2.4f : 0);
                var half = new Vector3(w * 0.5f * size, h * 0.62f * size, d * 0.55f * size);
                var at = i == 0 ? new Vector3(-w * 0.2f, h * 0.38f, -d * 0.1f) : new Vector3(-w * 0.2f + MathF.Cos(a) * w * 0.72f, half.Y * 0.62f, -d * 0.1f + MathF.Sin(a) * d * 0.72f + 0.05f * d);
                heap.Add(new Stone { Tone = Tone(random), Keep = i < 2, Foot = true }.Cut(Rough(r, random, half), Bevel(r, half)).Turned(Turn(random, 0.25f)).Moved(at));
            }
            Rubble(r, heap, random, 3 + (int)(r.Stones * 14), w * 0.42f, d * 0.5f, w, d, h * 0.26f);
        });

    public static readonly RockKind Peaks = Of("rock_cluster", "Rock cluster", "Loose", "Pointed rocks standing close together, like a small mountain range", 680,
        r => r with { Width = 5, Height = 2.8f, Depth = 3.6f, Slope = 12, Stones = 0.5f, Moss = 0.2f }, (r, heap, random) =>
        {
            float w = r.Width / 2, d = r.Depth / 2, h = r.Height;
            for (int i = 0; i < 6; i++)
            {
                float far = i == 0 ? 0 : random.Between(0.42f, 0.66f), a = i * 2.39996f + random.Around(0.4f), size = i == 0 ? 1 : random.Between(0.36f, 0.74f);
                var planes = Cuts.Shard(random, w * 0.42f * MathF.Sqrt(size), d * 0.46f * MathF.Sqrt(size), h * size * 1.25f, 0.8f);
                heap.Add(new Stone { Tone = Tone(random), Keep = i < 3, Foot = true }.Cut(planes, Bevel(r, new(w * 0.3f * size))).Turned(Turn(random, 0.14f)).Moved(new Vector3(MathF.Cos(a) * far * w, -h * 0.1f, MathF.Sin(a) * far * d)));
            }
            Rubble(r, heap, random, 2 + (int)(r.Stones * 16), w * 0.55f, d * 0.55f, w, d, h * 0.2f);
        });

    public static readonly RockKind Cracked = Of("cracked_rock", "Cracked rock", "Loose", "One rock that frost has split into blocks, still in place", 1300,
        r => r with { Width = 4, Height = 2.8f, Depth = 3.4f, Slope = 12, Stones = 0.4f, Moss = 0.3f, Opening = 0.4f }, (r, heap, random) =>
        {
            Vector3 half = new(r.Width / 2, r.Height * 1.05f, r.Depth / 2);
            var skin = Cuts.Boulder(random, half, 13, 0.76f, 0.98f);
            int count = Few(r, 9 + (int)(r.Stones * 9));
            var seeds = Enumerable.Range(0, count).Select(i =>
            {
                float y = (i + 0.5f) / count, a = i * 2.39996f, flat = MathF.Sqrt(1 - y * y) * 0.62f;
                return new Vector3(flat * MathF.Cos(a) + random.Around(0.16f), y * 0.75f + random.Around(0.12f), flat * MathF.Sin(a) + random.Around(0.16f)) * half;
            }).ToArray();
            float gap = MathF.Min(half.X, half.Z) * (0.015f + r.Opening * 0.07f);
            foreach (var (seed, i) in seeds.Select((s, i) => (s, i)))
            {
                var planes = skin.Select(p => p with { W = p.W * random.Between(0.84f, 1.03f) }).ToList();
                foreach (var o in seeds) if (o != seed) { var n = Vector3.Normalize(o - seed); planes.Add(new(n, Vector3.Dot(n, (o + seed) / 2) - gap / 2)); }
                planes.Add(new(-Vector3.UnitY, half.Y * 0.12f));
                Try(() => new Stone { Tone = Tone(random), Foot = seed.Y < half.Y * 0.35f }.Cut(planes, Bevel(r, half * 0.3f)), heap);
            }
            // Without a core one could look through the gaps.
            heap.Add(new Stone { Tone = 0.6f, Keep = true, Foot = true }.Cut(skin.Select(p => p with { W = p.W * 0.72f }).Append(new(-Vector3.UnitY, half.Y * 0.12f)).ToList(), 0));
            Rubble(r, heap, random, 2 + (int)(r.Stones * 14), half.X * 0.85f, half.Z * 0.85f, half.X * 1.15f, half.Z * 1.15f, r.Height * 0.12f);
        }, "granite", "opening");

    public static readonly RockKind Leaning = Of("leaning_rock", "Leaning rock", "Loose", "A long block that has tipped over and rests on others", 540,
        r => r with { Width = 4.4f, Height = 2.6f, Depth = 2.2f, Slope = 12, Stones = 0.4f, Tilt = 34, Moss = 0.35f }, (r, heap, random) =>
        {
            float w = r.Width / 2, h = r.Height, d = r.Depth / 2, side = random.Next() < 0.5f ? -1 : 1, tilt = Geo.Radians(12 + r.Tilt * 0.8f) * side;
            var half = new Vector3(w * 1.05f, h * 0.2f, d * 0.72f);
            var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, tilt) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, random.Around(0.12f));
            var slab = new Stone { Tone = Tone(random), Keep = true, Foot = true }.Cut(Cuts.Block(random, half, 0.1f + r.Chips * 0.15f, 3), Bevel(r, half)).Turned(turn);
            slab.Moved(new Vector3(0, -slab.Levels[0].Points.Min(p => p.Y) - h * 0.16f, 0));
            heap.Add(slab);
            // The one that holds it up fills the wedge below its high end.
            float x = side * w * 0.42f, under = slab.Along(x, 0)?.Low ?? h * 0.4f;
            var prop = new Vector3(w * 0.3f, MathF.Max(under, h * 0.15f) * 0.62f, d * 0.55f);
            heap.Add(new Stone { Tone = Tone(random), Keep = true, Foot = true }.Cut(Rough(r, random, prop), Bevel(r, prop)).Moved(new Vector3(x, under * 0.5f, random.Around(d * 0.1f))));
            Rubble(r, heap, random, 2 + (int)(r.Stones * 12), w * 0.5f, d * 0.7f, w, d * 1.1f, h * 0.2f);
        }, "granite", "tilt");

    public static readonly RockKind Slabs = Of("slab_stack", "Slab stack", "Loose", "Flat pieces on top of each other, as layered rock falls apart", 900,
        r => r with { Width = 3.6f, Height = 1.5f, Depth = 2.6f, Slope = 8, Stones = 0.45f, Moss = 0.2f, Colors = 0.5f }, (r, heap, random) =>
        {
            float w = r.Width / 2, d = r.Depth / 2;
            int layers = Few(r, 3 + (int)(r.Stones * 6), 0.7f);
            float thick = r.Height / layers * 0.6f, slant = random.Around(0.3f), slantZ = random.Around(0.2f);
            for (int i = 0; i < layers; i++)
            {
                float up = i / (float)layers;
                int pieces = random.Next() < 0.55f - up * 0.35f ? 2 : 1;
                for (int k = 0; k < pieces; k++)
                {
                    float share = pieces == 2 ? random.Between(0.52f, 0.66f) : random.Between(0.8f, 1), wide = (1 - up * 0.42f) * share;
                    var half = new Vector3(w * wide, thick * random.Between(0.7f, 1.35f), d * (1 - up * 0.38f) * random.Between(0.72f, 0.95f));
                    var at = new Vector3((slant * up + random.Around(0.12f)) * w + (pieces == 2 ? (k == 0 ? -1 : 1) * w * 0.4f : 0), r.Height * 3, (slantZ * up + random.Around(0.12f)) * d);
                    heap.Drop(new Stone { Tone = Tone(random), Keep = i < 3, Foot = i == 0 }.Cut(Cuts.Plate(random, half), Bevel(r, half) * 1.2f).Turned(Quaternion.CreateFromYawPitchRoll(random.Around(0.35f), random.Around(0.02f), random.Around(0.02f))).Moved(at), thick * 0.25f);
                }
            }
            Rubble(r, heap, random, (int)(r.Stones * 9), w * 0.8f, d * 0.8f, w * 1.1f, d * 1.1f, thick * 0.9f);
        }, "limestone");

    public static readonly RockKind Jagged = Of("jagged_rocks", "Jagged rocks", "Loose", "Sharp, tilted teeth, freshly broken by frost", 300,
        r => r with { Width = 3.6f, Height = 2.4f, Depth = 2.2f, Slope = 15, Stones = 0.5f, Tilt = 20, Lichen = 0.3f }, (r, heap, random) =>
        {
            float w = r.Width / 2, h = r.Height, d = r.Depth / 2, tilt = Geo.Radians(r.Tilt);
            int count = Few(r, 4 + (int)(r.Stones * 9), 0.65f);
            float peak = random.Around(0.25f);
            for (int i = 0; i < count; i++)
            {
                float x = ((i + 0.5f) / count * 2 - 1) * 0.86f + random.Around(0.06f), size = MathF.Max(0.25f, (1 - MathF.Abs(x - peak) * 0.72f) * random.Between(0.62f, 1));
                var planes = Cuts.Shard(random, w * random.Between(1.0f, 1.5f) / count + w * 0.1f, d * random.Between(0.35f, 0.6f), h * size * 1.3f, 0.16f + r.Chips * 0.24f);
                var turn = Quaternion.CreateFromYawPitchRoll(random.Around(0.4f), random.Around(0.12f), -tilt * random.Between(0.75f, 1.2f));
                heap.Add(new Stone { Tone = Tone(random), Keep = i % 3 == 0, Foot = true }.Cut(planes, Bevel(r, new(w / count))).Turned(turn).Moved(new Vector3(x * w * 0.82f, -h * 0.12f, random.Around(d * 0.5f))));
            }
        }, "slate", "tilt");

    public static readonly RockKind Gravel = Of("gravel", "Gravel patch", "Loose", "Pebbles on a flat bed, to lay beside others on the ground", 900,
        r => r with { Width = 2, Height = 0.1f, Depth = 1.7f, Slope = 4, Stones = 0.5f, Lichen = 0, Colors = 0.8f }, (r, heap, random) =>
        {
            Mound(r, heap, random, 0.45f, 0);
            Strew(r, heap, random, 50 + (int)(r.Stones * 160), MathF.Min(r.Width, r.Depth) * 0.026f, 2.6f, 0.45f, 0.55f + r.Rounding * 0.9f, Chunk);
        });

    public static readonly RockKind Scree = Of("scree", "Scree", "Loose", "The slope of broken stones at the foot of a cliff", 1500,
        r => r with { Width = 6, Height = 2.2f, Depth = 4.5f, Slope = 15, Stones = 0.5f, Lichen = 0.15f }, (r, heap, random) =>
        {
            // Steep at the back, where the cliff is, and flat in front.
            Mound(r, heap, random, 0.86f, 0.8f);
            // Frost splits off flat pieces, which slide until they lie along the slope. The largest roll the farthest.
            Strew(r, heap, random, 35 + (int)(r.Stones * 150), MathF.Min(r.Width, r.Depth) * 0.045f, 2.3f, 0.35f, 0, (q, dice, half) => dice.Next() < 0.35f ? Chunk(q, dice, half) : Splinter(q, dice, half), sorted: true);
        }, "limestone");

    public static readonly RockKind Moraine = Of("moraine", "Moraine", "Loose", "The ridge of mixed rubble that a glacier pushed up and left", 1600,
        r => r with { Width = 12, Height = 2.4f, Depth = 6, Slope = 12, Stones = 0.5f, Moss = 0.25f }, (r, heap, random) =>
        {
            Mound(r, heap, random, 0.84f, 0);
            // The ice has ground most of the stones round, whatever their size.
            Strew(r, heap, random, 35 + (int)(r.Stones * 110), MathF.Min(r.Width, r.Depth) * 0.032f, 6, 0.4f, 0.4f + r.Rounding * 0.7f, Chunk);
        });

    // ---------------------------------------------------------------- standing

    public static readonly RockKind Outcrop = Of("outcrop", "Rocky outcrop", "Standing", "Bedrock that breaks through the ground in blocky steps", 1500,
        r => r with { Width = 7, Height = 4, Depth = 5, Slope = 18, Stones = 0.5f, Steps = 0.5f, Moss = 0.45f }, (r, heap, random) =>
            Pillars(r, heap, random, Few(r, 11 + (int)(r.Stones * 15)), 0.16f, 0.04f + r.Steps * 0.05f, unit =>
            {
                // One high corner at the back, and terraces down from it.
                float far = Vector2.Distance(unit, new(0.5f, -0.45f)) / 1.75f, step = 3 + (1 - r.Steps) * 6;
                return MathF.Max(0.12f, 1 - MathF.Round(far * step) / step * 1.02f);
            }), "granite", "steps");

    public static readonly RockKind Spire = Of("spire", "Spire", "Standing", "A pinnacle: a bundle of pillars that rises to one point", 1400,
        r => r with { Width = 3.6f, Height = 9, Depth = 3.2f, Slope = 20, Stones = 0.5f, Steps = 0.5f, Moss = 0.3f }, (r, heap, random) =>
            Pillars(r, heap, random, Few(r, 14 + (int)(r.Stones * 18)), 0.3f, 0.03f, unit => MathF.Max(0.1f, MathF.Pow(1 - MathF.Min(1, unit.Length()) * 0.88f, 0.75f + r.Steps * 0.5f)), 0.2f), "granite", "steps");

    public static readonly RockKind Balanced = Of("balanced_rock", "Balanced rock", "Standing", "A huge boulder left on one or two small ones", 210,
        r => r with { Width = 4.4f, Height = 3.2f, Depth = 3, Slope = 12, Stones = 0.5f, Moss = 0.15f, Undercut = 0.5f }, (r, heap, random) =>
        {
            float w = r.Width / 2, d = r.Depth / 2, h = r.Height, low = h * (0.24f + r.Undercut * 0.2f), narrow = 1 - r.Undercut * 0.35f;
            int feet = r.Stones < 0.3f ? 1 : r.Stones < 0.8f ? 2 : 3;
            for (int i = 0; i < feet; i++)
            {
                float a = i * MathF.Tau / feet + random.Around(0.3f), far = feet == 1 ? 0 : 0.46f;
                var half = new Vector3(w * 0.34f * narrow * (feet == 1 ? 1.35f : 1), low * 0.72f, d * 0.42f * narrow * (feet == 1 ? 1.3f : 1));
                heap.Add(new Stone { Tone = Tone(random), Keep = true, Foot = true }.Cut(Cuts.Block(random, half, 0.1f + r.Chips * 0.16f, 3), Bevel(r, half)).Moved(new Vector3(MathF.Cos(a) * far * w, low * 0.42f, MathF.Sin(a) * far * d * (feet == 2 ? 0.4f : 1))));
            }
            var big = new Vector3(w, (h - low) * 0.55f, d);
            heap.Drop(new Stone { Tone = Tone(random), Keep = true }.Cut(Cuts.Boulder(random, big, 16, 0.8f, 0.97f), Bevel(r, big)).Turned(Quaternion.CreateFromYawPitchRoll(random.Around(0.3f), random.Around(0.06f), random.Around(0.12f))).Moved(new Vector3(0, h * 4, 0)), low * 0.1f);
        }, "granite", "undercut");

    public static readonly RockKind Stacked = Of("stacked_rock", "Stacked formation", "Standing", "Large stones balanced on top of each other over a pile", 1200,
        r => r with { Width = 4, Height = 5, Depth = 3.4f, Slope = 12, Stones = 0.5f, Moss = 0.3f }, (r, heap, random) =>
        {
            float w = r.Width / 2, d = r.Depth / 2, h = r.Height;
            var foot = new Vector3(w * 0.68f, h * 0.27f, d * 0.7f);
            heap.Add(new Stone { Tone = Tone(random), Keep = true, Foot = true }.Cut(Cuts.Boulder(random, foot, 14, 0.78f, 0.97f), Bevel(r, foot)).Moved(new Vector3(0, foot.Y * 0.6f, 0)));
            int count = 2 + (int)(r.Stones * 2.99f);
            var at = Vector2.Zero;
            for (int i = 0; i < count; i++)
            {
                // Flat ones and a small one between them, never all alike.
                float size = i % 2 == 0 && count > 2 ? random.Between(0.36f, 0.5f) : random.Between(0.62f, 0.82f);
                var half = new Vector3(w * size, h * 0.66f / count * random.Between(0.5f, 0.7f), d * size * 0.95f);
                at += new Vector2(random.Around(0.1f) * w, random.Around(0.08f) * d);
                heap.Drop(new Stone { Tone = Tone(random), Keep = true }.Cut(Cuts.Boulder(random, half, 13, 0.78f, 0.97f), Bevel(r, half)).Turned(Quaternion.CreateFromYawPitchRoll(random.Around(1), random.Around(0.12f), random.Around(0.16f))).Moved(new Vector3(at.X, h * 5, at.Y)), half.Y * 0.16f);
            }
            Rubble(r, heap, random, 4 + (int)(r.Stones * 14), w * 0.6f, d * 0.6f, w, d, h * 0.12f);
        });

    // ---------------------------------------------------------------- surfaces

    public static readonly RockKind Flagstones = Of("flagstones", "Flagstones", "Surfaces", "Thin slabs lying side by side", 500,
        r => r with { Width = 3.2f, Height = 0.09f, Depth = 2.4f, Slope = 3, Stones = 0.4f, Opening = 0.4f, Lichen = 0.15f, Colors = 0.5f }, (r, heap, random) => Paving(r, heap, random, Few(r, 7 + (int)(r.Stones * 26)), 0.03f, 0.3f), "limestone", "opening");

    public static readonly RockKind Pavement = Of("limestone_pavement", "Limestone pavement", "Surfaces", "Flat blocks (clints) between deep gaps (grikes) that rain has widened", 1100,
        r => r with { Width = 7, Height = 0.7f, Depth = 5.5f, Slope = 6, Stones = 0.5f, Opening = 0.5f, Moss = 0.15f }, (r, heap, random) => Paving(r, heap, random, Few(r, 14 + (int)(r.Stones * 34)), 0.05f, 0.42f), "limestone", "opening");

    // ---------------------------------------------------------------- set by people

    public static readonly RockKind Dolmen = Of("dolmen", "Dolmen", "Set by people", "A stone table: a burial chamber without its mound", 460,
        r => r with { Width = 4.2f, Height = 2.9f, Depth = 3, Slope = 10, Stones = 0.5f, Moss = 0.3f, Lichen = 0.4f }, (r, heap, random) =>
        {
            float w = r.Width / 2, d = r.Depth / 2, h = r.Height, high = h * 0.74f;
            // Two sides and a back, so that the front stays open. More stones make the sides longer.
            var places = new List<(Vector3 At, Vector3 Half, float Yaw)>();
            int along = 1 + (int)(r.Stones * 2.99f);
            for (int side = -1; side <= 1; side += 2)
                for (int i = 0; i < along; i++) places.Add((new(side * w * 0.62f, 0, ((i + 0.5f) / along * 2 - 1) * d * 0.93f), new(w * 0.13f, high * 0.58f, d * (along == 1 ? 0.55f : 0.72f / along)), random.Around(0.12f)));
            places.Add((new(random.Around(w * 0.06f), 0, -d * 0.72f), new(w * 0.4f, high * 0.54f, d * 0.12f), random.Around(0.08f)));
            foreach (var (at, half, yaw) in places)
                heap.Add(new Stone { Tone = Tone(random), Keep = true, Foot = true }.Cut(Cuts.Block(random, half, 0.05f + r.Chips * 0.1f, 3), Bevel(r, half)).Turned(Quaternion.CreateFromYawPitchRoll(yaw, random.Around(0.05f), random.Around(0.05f))).Moved(at + new Vector3(0, high - half.Y + random.Around(high * 0.02f), 0)));
            var cap = new Vector3(w * 1.02f, (h - high) * 0.62f, d * 1.02f);
            heap.Drop(new Stone { Tone = Tone(random), Keep = true }.Cut(Cuts.Block(random, cap, 0.16f, 5), Bevel(r, cap)).Turned(Quaternion.CreateFromYawPitchRoll(random.Around(0.15f), random.Around(0.04f), random.Around(0.05f))).Moved(new Vector3(0, h * 4, 0)), high * 0.05f);
        });

    public static readonly RockKind Cairn = Of("cairn", "Cairn", "Set by people", "A heap of stones that marks a path or a grave", 1100,
        r => r with { Width = 1.6f, Height = 1.5f, Depth = 1.5f, Slope = 12, Stones = 0.5f, Lichen = 0.35f }, (r, heap, random) =>
        {
            float w = r.Width / 2, d = r.Depth / 2, h = r.Height;
            // A core keeps out the light between the stones.
            heap.Add(new Stone { Tone = 0.55f, Keep = true, Foot = true }.Around(Cone(random, w * 0.7f, d * 0.7f, h * 0.72f)));
            // Laid in rings by hand: flat stones, their long side along the ring, each ring a little smaller than the one below.
            int rings = r.Style switch { Style.Realistic => 6 + (int)(r.Stones * 6), Style.Stylized => 4 + (int)(r.Stones * 4), _ => 3 + (int)(r.Stones * 3) };
            float thick = h * 0.86f / rings, piece = MathF.Min(w, d) * (Bold(r) ? 0.66f : 0.5f) * (1.15f - r.Stones * 0.3f);
            for (int k = 0; k < rings; k++)
            {
                float up = (k + 0.5f) / rings, wide = 0.98f - up * 0.66f, size = piece * (1 - up * (Bold(r) ? 0.45f : 0.3f));
                int count = Math.Max(2, (int)MathF.Round(MathF.PI * (w + d) * wide * 0.82f / (size * 1.25f)));
                float turn = random.Between(0, MathF.Tau);
                for (int i = 0; i < count; i++)
                {
                    float a = turn + (i + random.Around(0.12f)) * MathF.Tau / count;
                    var half = new Vector3(size * random.Between(0.62f, 0.85f), thick * random.Between(0.6f, 0.8f), size * random.Between(0.45f, 0.6f));
                    var way = new Vector3(MathF.Cos(a), 0, MathF.Sin(a));
                    heap.Add(Picked(new Stone { Tone = Tone(random), Foot = k == 0, Keep = k == rings - 1 }, half).Turned(Quaternion.CreateFromYawPitchRoll(MathF.PI / 2 - a + random.Around(0.15f), random.Around(0.09f), random.Around(0.09f)))
                        .Moved(way * new Vector3(MathF.Max(w * wide - half.Z, half.Z * 0.5f), 0, MathF.Max(d * wide - half.Z, half.Z * 0.5f)) + new Vector3(0, (k + 0.45f) * thick, 0)));
                }
            }
            // One on top to finish it.
            var last = new Vector3(piece * 0.56f, piece * 0.2f, piece * 0.46f);
            heap.Drop(Picked(new Stone { Tone = 1.08f, Keep = true }, last).Turned(Quaternion.CreateFromYawPitchRoll(random.Around(3), random.Around(0.08f), random.Around(0.08f))).Moved(new Vector3(0, h * 3, 0)), last.Y * 0.2f);

            Stone Picked(Stone s, Vector3 half) => s.Cut(Cuts.Plate(random, half, 0.05f + r.Chips * 0.12f, Bold(r) ? 5 : 4, 2), Bevel(r, half));
        });

    // ---------------------------------------------------------------- minerals

    public static readonly RockKind Crystals = Of("crystals", "Crystals", "Caves and minerals", "A cluster of six-sided crystals growing out of a rock", 540,
        r => r with { Width = 1.6f, Height = 1.5f, Depth = 1.4f, Slope = 12, Stones = 0.5f, Lichen = 0, Mineral = "amethyst" }, (r, heap, random) =>
        {
            float w = r.Width / 2, d = r.Depth / 2, h = r.Height;
            var bed = new Vector3(w * 0.72f, h * 0.24f, d * 0.72f);
            heap.Add(new Stone { Tone = Tone(random), Keep = true, Foot = true }.Cut(Rough(r, random, bed), Bevel(r, bed)));
            int count = Few(r, 6 + (int)(r.Stones * 20), 0.65f);
            for (int i = 0; i < count; i++)
            {
                float share = i / (float)count, a = i * 2.39996f + random.Around(0.4f), lean = MathF.Sqrt(share) * random.Between(0.75f, 1.05f), high = h * (1.02f - share * 0.62f) * random.Between(0.8f, 1), wide = MathF.Min(w, d) * (Bold(r) ? 1.3f : 1) * (0.17f - share * 0.1f) * random.Between(0.8f, 1.2f);
                var way = new Vector3(MathF.Sin(lean) * MathF.Cos(a), MathF.Cos(lean), MathF.Sin(lean) * MathF.Sin(a));
                heap.Add(new Stone { Mineral = true, Tone = Tone(random), Keep = i < 5 }.Cut(Cuts.Crystal(random, wide, high), 0).Turned(Up(way)).Moved(new Vector3(way.X * w * 0.18f, h * 0.02f, way.Z * d * 0.18f)));
            }
        }, "granite", "mineral");

    public static readonly RockKind Geode = Of("geode", "Geode", "Caves and minerals", "A plain stone, hollow and full of crystals", 900,
        r => r with { Width = 0.9f, Height = 0.75f, Depth = 0.7f, Slope = 8, Stones = 0.5f, Lichen = 0.1f, Mineral = "amethyst" }, (r, heap, random) =>
        {
            // Built with the opening up, then tipped towards the viewer.
            Vector3 half = new(r.Width / 2, r.Height * 0.6f, r.Height * 0.62f);
            float inner = 0.74f;
            // The first triangle of the lining, for each level by its number of triangles. The broken rim before it is plain stone.
            var lining = new Dictionary<int, int>();
            int seed = (int)(uint)Rng.Key(r.Seed, "geode");
            var tip = Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.95f);
            var up = new Vector3(0, half.Z * 0.8f, 0);
            heap.Add(new Stone { Convex = false, Keep = true, Tone = 1, Lined = (s, t) => t >= lining[s.Count] }.From(Bowl(16, 5), Bowl(11, 3), Bowl(7, 2)).Turned(tip).Moved(up));
            int count = Few(r, 30 + (int)(r.Stones * 70));
            for (int i = 0; i < count; i++)
            {
                float y = -(i + 0.5f) / count, a = i * 2.39996f, flat = MathF.Sqrt(1 - y * y), size = half.X * random.Between(0.12f, 0.24f) * MathF.Sqrt(50f / count + 0.3f);
                var out_ = new Vector3(flat * MathF.Cos(a), y, flat * MathF.Sin(a));
                var at = out_ * half * inner * 0.98f;
                heap.Add(new Stone { Mineral = true, Tone = Tone(random) }.Cut(Cuts.Crystal(random, size * 0.42f, size * 1.7f), 0).Turned(Up(Vector3.Normalize(-out_ + new Vector3(random.Around(0.3f), 0.25f, random.Around(0.3f))))).Moved(at).Turned(tip).Moved(up));
            }

            Solid Bowl(int around, int rings)
            {
                var points = new List<Vector3>();
                var triangles = new List<int>();
                // Outside from the bottom up, over the rim, and inside down again.
                int rows = rings * 2;
                points.Add(new Vector3(0, -half.Y, 0));
                for (int k = 0; k < rows; k++)
                {
                    bool outside = k < rings;
                    float t = outside ? (k + 1f) / rings : (rows - k) / (float)rings, angle = t * MathF.PI / 2, scale = outside ? 1 : inner;
                    if (!outside && k > rings) angle = (rows - k) / (float)rings * MathF.PI / 2;
                    for (int i = 0; i < around; i++)
                    {
                        float a = i * MathF.Tau / around;
                        var way = new Vector3(MathF.Sin(angle) * MathF.Cos(a), -MathF.Cos(angle), MathF.Sin(angle) * MathF.Sin(a));
                        points.Add(way * half * scale * (1 + Noise.At(way * 1.7f, seed) * (outside ? 0.16f : 0.1f)));
                    }
                }
                points.Add(new Vector3(0, -half.Y * inner, 0));
                int P(int row, int i) => 1 + row * around + i % around;
                // The outside first, then the rim, then the lining.
                for (int i = 0; i < around; i++) triangles.AddRange([0, P(0, i), P(0, i + 1)]);
                for (int k = 0; k + 1 < rows; k++)
                    for (int i = 0; i < around; i++) triangles.AddRange([P(k, i), P(k + 1, i), P(k + 1, i + 1), P(k, i), P(k + 1, i + 1), P(k, i + 1)]);
                for (int i = 0; i < around; i++) triangles.AddRange([points.Count - 1, P(rows - 1, i + 1), P(rows - 1, i)]);
                lining[triangles.Count / 3] = around * (2 * rings + 1);
                return new(points, triangles);
            }
        }, "basalt") with { Uses = ["stones", "mineral"] };

    public static readonly RockKind StepCrystals = Of("step_crystals", "Step crystals", "Alien", "Cubes that grew faster along their edges than on their faces, so that stairs lead into them, as bismuth does", 1200,
        r => r with { Width = 2.8f, Height = 2.4f, Depth = 2.4f, Slope = 10, Stones = 0.45f, Lichen = 0.5f, Mineral = "bismuth" }, (r, heap, random) =>
        {
            float w = r.Width / 2, d = r.Depth / 2, h = r.Height, size = MathF.Min(w, MathF.Min(d, h * 0.6f)) * 0.52f;
            var bed = new Vector3(w * 0.8f, h * 0.16f, d * 0.8f);
            heap.Add(new Stone { Tone = Tone(random), Keep = true, Foot = true }.Cut(Rough(r, random, bed), Bevel(r, bed)));
            // All of them grew in the same directions, only a little askew.
            var turn = Quaternion.CreateFromYawPitchRoll(random.Between(0, MathF.Tau), random.Between(0.1f, 0.3f), random.Between(0.1f, 0.3f));
            var cubes = new List<(Vector3 At, float Size)> { (new(0, size * 0.75f, 0), size) };
            int count = Few(r, 4 + (int)(r.Stones * 11), 0.7f);
            for (int tries = 0; cubes.Count < count && tries < count * 8; tries++)
            {
                var from = cubes[(int)(random.Next() * MathF.Min(cubes.Count, 6) * 0.999f)];
                float s = from.Size * random.Between(0.45f, 0.8f);
                Vector3 way = default;
                int axis = (int)(random.Next() * 2.999f);
                way[axis] = axis == 1 || random.Next() < 0.5f ? 1 : -1;
                way[(axis + 1) % 3] = random.Around(0.75f);
                way[(axis + 2) % 3] = random.Around(0.75f);
                // Far enough in to reach the lowest step.
                float off = MathF.Min(from.Size + s * 0.45f, from.Size * 0.62f + s);
                way[axis] *= off;
                way[(axis + 1) % 3] *= from.Size;
                way[(axis + 2) % 3] *= from.Size;
                var at = from.At + way;
                if (at.Y < -s * 0.2f || cubes.Any(c => Vector3.Distance(c.At, at) < (c.Size + s) * 0.62f)) continue;
                cubes.Add((at, s));
            }
            foreach (var (at, s) in cubes)
                heap.Add(new Stone { Mineral = true, Convex = false, Tone = Tone(random), Keep = s > size * 0.4f }.From(s > size * 0.35f ? [Hopper(s, 3), Hopper(s, 1), Hopper(s, 0)] : [Hopper(s, 1), Hopper(s, 0)]).Turned(Quaternion.CreateFromYawPitchRoll(random.Around(0.05f), random.Around(0.05f), random.Around(0.05f))).Moved(at).Moved(p => Vector3.Transform(p, turn)).Moved(new Vector3(0, h * 0.08f, 0)));

            // A cube with stairs that lead into each of its faces.
            static Solid Hopper(float size, int steps)
            {
                var points = new List<Vector3>();
                var triangles = new List<int>();
                for (int i = 0; i < 8; i++) points.Add(new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i >> 2) * 2 - 1) * size);
                for (int side = 0; side < 6; side++)
                {
                    Vector3 n = default;
                    n[side / 2] = side % 2 == 0 ? 1 : -1;
                    Vector3 a = default;
                    a[(side / 2 + 1) % 3] = 1;
                    var b = Vector3.Cross(n, a);
                    int[] ring = [Corner(n - a - b), Corner(n + a - b), Corner(n + a + b), Corner(n - a + b)];
                    // The lower side is hidden or in the dark.
                    for (int k = 1; k <= (n.Y < 0 ? 0 : steps); k++)
                    {
                        float wide = 1 - k * (steps == 1 ? 0.3f : 0.2f), deep = (steps == 1 ? 0.26f : 0.12f) * k;
                        ring = Next(Next(ring, wide, 1 - deep + (steps == 1 ? 0.26f : 0.12f)), wide, 1 - deep);
                    }
                    triangles.AddRange([ring[0], ring[1], ring[2], ring[0], ring[2], ring[3]]);

                    int[] Next(int[] outer, float wide, float high)
                    {
                        int first = points.Count;
                        foreach (var c in new[] { -a - b, a - b, a + b, -a + b }) points.Add((n * high + c * wide) * size);
                        for (int i = 0; i < 4; i++) { int j = (i + 1) % 4; triangles.AddRange([outer[i], outer[j], first + j, outer[i], first + j, first + i]); }
                        return [first, first + 1, first + 2, first + 3];
                    }
                }
                return new(points, triangles);
                static int Corner(Vector3 c) => (c.X > 0 ? 1 : 0) | (c.Y > 0 ? 2 : 0) | (c.Z > 0 ? 4 : 0);
            }
        }, "basalt") with { Uses = ["stones", "mineral"] };

    // ---------------------------------------------------------------- what they share

    /// <summary>Stylized and low-poly heaps have fewer and larger stones, not only another surface.</summary>
    private static bool Bold(RockRecipe r) => r.Style != Style.Realistic;
    private static int Few(RockRecipe r, int count, float share = 0.6f) => Bold(r) ? (int)MathF.Ceiling(count * share) : count;

    private static float Tone(Rng random) => random.Between(0.86f, 1.12f);
    private static float Bevel(RockRecipe r, Vector3 half) => MathF.Min(half.X, MathF.Min(half.Y, half.Z)) * Geo.Lerp(0.05f, 0.2f, r.Rounding) * (Bold(r) ? 1.4f : 1);
    private static Quaternion Turn(Rng random, float lean) => Quaternion.CreateFromYawPitchRoll(random.Around(MathF.PI), random.Around(lean), random.Around(lean));

    /// <summary>Turns something that points up into another direction.</summary>
    private static Quaternion Up(Vector3 way)
    {
        var axis = Vector3.Cross(Vector3.UnitY, way);
        return axis.LengthSquared() < 1e-8f ? way.Y > 0 ? Quaternion.Identity : Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI) : Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), MathF.Acos(Math.Clamp(way.Y, -1, 1)));
    }

    /// <summary>Sharp and uneven when frost broke it, nearly an egg when it was rolled.</summary>
    private static List<Vector4> Rough(RockRecipe r, Rng random, Vector3 half) => Cuts.Boulder(random, half, (Bold(r) ? 7 : 9) + (int)(r.Rounding * 5), Geo.Lerp(0.76f - r.Chips * 0.2f, 0.94f, r.Rounding * r.Rounding), 0.97f);

    /// <summary>A stone with few faces, which still looks like one with a dozen triangles.</summary>
    private static List<Vector4> Small(RockRecipe r, Rng random, Vector3 half) => r.Rounding > 0.8f ? Cuts.Boulder(random, half, 11, 0.86f, 0.98f) : Chunk(r, random, half).Item2;

    private static void Try(Func<Stone> make, Heap heap) { try { heap.Add(make()); } catch (InvalidOperationException) { } } // a block that the others leave no room for

    /// <summary>Small stones around the foot of large ones, half in the ground.</summary>
    private static void Rubble(RockRecipe r, Heap heap, Rng random, int count, float innerX, float innerZ, float outerX, float outerZ, float size)
    {
        if (r.Stones <= 0.02f) return;
        if (Bold(r)) (count, size) = (Few(r, count, 0.55f), size * 1.3f);
        for (int i = 0; i < count; i++)
        {
            float a = i * 2.39996f + random.Around(0.5f), far = MathF.Sqrt(random.Next()), s = size * MathF.Pow(random.Between(0.35f, 1), 1.6f);
            var half = new Vector3(s, s * random.Between(0.6f, 0.9f), s * random.Between(0.7f, 1));
            heap.Add(new Stone { Tone = Tone(random), Foot = true }.Cut(Small(r, random, half), Bevel(r, half)).Turned(Turn(random, 0.3f)).Moved(new Vector3(MathF.Cos(a) * Geo.Lerp(innerX, outerX * 0.92f, far), half.Y * 0.35f, MathF.Sin(a) * Geo.Lerp(innerZ, outerZ * 0.92f, far))));
        }
    }

    /// <summary>How wide a pile is at a height, both from 0 to 1.</summary>
    private static float Narrower(float up) => MathF.Pow(1 - up, 0.75f);

    private static List<Vector3> Cone(Rng random, float w, float d, float h)
    {
        var points = new List<Vector3>();
        foreach (var (up, far, n) in new[] { (-0.05f, 1f, 9), (0.45f, Narrower(0.45f), 7), (0.85f, Narrower(0.85f), 5) }) for (int i = 0; i < n; i++) { float a = (i + random.Around(0.2f)) * MathF.Tau / n; points.Add(new(MathF.Cos(a) * far * w, up * h, MathF.Sin(a) * far * d)); }
        return points;
    }

    /// <summary>A bed of earth and small stones, always convex. <paramref name="back"/> moves its crest from the middle to the back.</summary>
    private static void Mound(RockRecipe r, Heap heap, Rng random, float high, float back)
    {
        var points = new List<Vector3>();
        float w = r.Width / 2, d = r.Depth / 2, h = r.Height * high;
        foreach (var (far, n) in new[] { (1f, 16), (0.8f, 13), (0.5f, 9), (0.2f, 5) })
            for (int i = 0; i < n; i++)
            {
                float a = (i + random.Around(0.25f)) * MathF.Tau / n, x = MathF.Cos(a) * far, z = MathF.Sin(a) * far;
                // A ridge if it is longer than deep.
                float ridge = MathF.Max(0, MathF.Abs(x) - MathF.Max(0, 1 - d / w)) / MathF.Min(1, d / w), edge = MathF.Min(1, MathF.Sqrt(ridge * ridge + z * z));
                float y = back > 0 ? Geo.Lerp(1 - edge * edge, Math.Clamp((0.9f - z) / 1.7f, 0, 1) * (1 - 0.5f * MathF.Pow(MathF.Abs(x), 3)), back) : 1 - edge * edge;
                points.Add(new(x * w, far > 0.95f && (back <= 0 || z > -0.35f) ? -h * 0.06f : h * y, MathF.Max(z, back > 0 ? -0.72f : -1) * d));
                if (back > 0 && far > 0.95f && z <= -0.35f) points.Add(new(x * w, -h * 0.06f, MathF.Max(z, -0.72f) * d));
            }
        heap.Add(new Stone { Soil = true, Keep = true, Foot = true, Tone = 0.9f }.Around(points));
    }

    /// <summary>Lets stones fall on a mound, large ones first. They pass through each other: a stone that rests on others would pile up into a tower.</summary>
    /// <param name="range">How many times larger the largest ones are than the smallest.</param>
    /// <param name="rolled">How many of them are round, from 0 to 1. The others are cut by <paramref name="shape"/>.</param>
    /// <param name="sorted">Large ones lie in front, as at the foot of a slope.</param>
    private static void Strew(RockRecipe r, Heap heap, Rng random, int count, float size, float range, float sunk, float rolled, Func<RockRecipe, Rng, Vector3, (Vector3 Half, List<Vector4> Planes)> shape, bool sorted = false)
    {
        float w = r.Width / 2, d = r.Depth / 2;
        var soil = heap.Stones.First(s => s.Soil);
        if (Bold(r)) (count, size) = ((int)(count * 0.55f), size * 1.32f);
        for (int i = 0; i < count; i++)
        {
            float share = (i + 0.5f) / count, s = size * Geo.Lerp(range, 1, MathF.Pow(share, 0.35f)) * random.Between(0.8f, 1.15f), a = i * 0.75488f % 1 * MathF.Tau, far = MathF.Sqrt((i * 0.56984f + 0.31f) % 1) * 0.95f;
            if (sorted && MathF.Sin(a) > 0 != random.Next() > share) a = -a;
            // At the crest a large flat one would stick out, in front it hides the edge of the bed.
            if (sorted) far = MathF.Sin(a) > 0 ? MathF.Sqrt(far) : far * (share < 0.25f ? 0.6f : 0.9f);
            float x = MathF.Cos(a) * far * (w - s), z = MathF.Sin(a) * far * (d - s);
            var stone = new Stone { Tone = random.Between(0.72f, 1.2f), Foot = far > 0.8f, Round = random.Next() < rolled };
            var half = new Vector3(s, s * random.Between(0.55f, 0.85f), s * random.Between(0.7f, 1));
            if (stone.Round) stone.Around(Cuts.Rolled(random, half, s > size * 1.8f ? 14 : 10, 0.15f + r.Chips * 0.5f));
            else { (half, var planes) = shape(r, random, half); stone.Cut(planes, Bevel(r, half)); }
            heap.Drop(stone.Turned(Up(Out(x, z)) * Turn(random, 0.16f)).Moved(new Vector3(x, r.Height * 6 + s * 4, z)), half.Y * 2 * sunk, onto: o => o == soil);
        }

        // Which way the ground faces there.
        Vector3 Out(float x, float z)
        {
            float e = MathF.Min(w, d) * 0.12f;
            float? High(float px, float pz) => soil.Along(px, pz)?.High;
            return High(x - e, z) is { } left && High(x + e, z) is { } right && High(x, z - e) is { } back && High(x, z + e) is { } front ? Vector3.Normalize(new Vector3(left - right, 2.8f * e, back - front)) : Vector3.UnitY;
        }
    }

    /// <summary>A lump with no two sides alike.</summary>
    private static (Vector3, List<Vector4>) Chunk(RockRecipe r, Rng random, Vector3 half) => (half, Cuts.Block(random, half, 0.3f + r.Chips * 0.25f, 2 + (int)(random.Next() * 2)));

    /// <summary>A flat, sharp piece.</summary>
    private static (Vector3, List<Vector4>) Splinter(RockRecipe r, Rng random, Vector3 half)
    {
        half = new(half.X * 1.1f, half.X * random.Between(0.3f, 0.6f), half.Z * 0.85f);
        return (half, Cuts.Plate(random, half, 0.15f + r.Chips * 0.4f, 4, 3));
    }

    /// <summary>Places on a shaken grid, so that the pieces between them are alike in size, but not in shape.</summary>
    private static Vector2[] Places(Rng random, int count, float w, float d, float shake)
    {
        int nx = Math.Max(2, (int)MathF.Round(MathF.Sqrt(count * w / d))), nz = Math.Max(2, (int)MathF.Round(count / (float)nx));
        return [.. from j in Enumerable.Range(0, nz) from i in Enumerable.Range(0, nx) select new Vector2(((i + 0.5f + (j & 1) * 0.36f - 0.18f + random.Around(shake)) / nx * 2 - 1) * w, ((j + 0.5f + random.Around(shake)) / nz * 2 - 1) * d)];
    }

    private static void Paving(RockRecipe r, Heap heap, Rng random, int count, float lean, float shake)
    {
        float w = r.Width / 2, d = r.Depth / 2, piece = MathF.Sqrt(r.Width * r.Depth / count), gap = piece * (0.04f + r.Opening * 0.22f);
        var places = Places(random, count, w, d, shake * (0.8f + r.Chips * 0.4f));
        for (int i = 0; i < places.Length; i++)
        {
            var planes = Cuts.Tile(places, i, gap, r.Height * 1.2f, new(random.Around(lean), random.Around(lean)));
            // The outside is broken, not cut off along a line.
            foreach (var n in new[] { Vector2.UnitX, -Vector2.UnitX, Vector2.UnitY, -Vector2.UnitY })
            {
                var way = Vector2.Normalize(n + new Vector2(random.Around(0.3f), random.Around(0.3f)));
                planes.Add(new(way.X, 0, way.Y, MathF.Max(piece * 0.25f, MathF.Min(piece * random.Between(0.5f, 0.75f), (n.X != 0 ? w : d) * random.Between(0.93f, 1.02f) - Vector2.Dot(places[i], n)))));
            }
            float top = r.Height * random.Between(0.72f, 1);
            Try(() => new Stone { Tone = Tone(random), Foot = true }.Cut(planes, MathF.Min(r.Height * 0.35f, piece * 0.12f) * Geo.Lerp(0.35f, 1, r.Rounding)).Moved(new Vector3(places[i].X, top, places[i].Y)), heap);
        }
    }

    /// <summary>Upright blocks side by side, each as high as <paramref name="height"/> says for its place.</summary>
    private static void Pillars(RockRecipe r, Heap heap, Rng random, int count, float slant, float gap, Func<Vector2, float> height, float lean = 0.05f)
    {
        float w = r.Width / 2, d = r.Depth / 2, piece = MathF.Sqrt(r.Width * r.Depth / count);
        var places = Places(random, count, w, d, 0.34f);
        for (int i = 0; i < places.Length; i++)
        {
            var unit = places[i] / new Vector2(w, d);
            if (unit.Length() > 1.12f) continue;
            float high = r.Height * height(unit) * random.Between(0.88f, 1.06f);
            var planes = Cuts.Tile(places, i, piece * gap * 0.4f, high + r.Height * 0.12f, new(random.Around(slant + 0.12f), random.Around(slant + 0.12f)));
            // Those at the outside lean inwards, and corners are missing.
            for (int k = 2; k < planes.Count; k++) { var n = Vector3.Normalize(new Vector3(planes[k].X, random.Between(0, 0.06f), planes[k].Z)); planes[k] = new(n, planes[k].W * random.Between(0.97f, 1.1f)); }
            for (int k = 0; k < 6; k++)
            {
                float a = k * MathF.Tau / 6 + random.Around(0.4f);
                var n = Vector3.Normalize(new Vector3(MathF.Cos(a), 0.05f, MathF.Sin(a)));
                planes.Add(new(n, piece * random.Between(0.62f, 0.85f)));
            }
            for (int k = 0; k < 2; k++)
            {
                float a = random.Between(0, MathF.Tau);
                var n = Vector3.Normalize(new Vector3(MathF.Cos(a), random.Between(0.5f, 1.4f), MathF.Sin(a)));
                planes.Add(new(n, piece * random.Between(0.24f, 0.4f)));
            }
            var tilt = Quaternion.CreateFromYawPitchRoll(0, -unit.Y * lean + random.Around(0.02f), unit.X * lean + random.Around(0.02f));
            Try(() => new Stone { Tone = Tone(random), Keep = high > r.Height * 0.5f, Foot = true }.Cut(planes, piece * Geo.Lerp(0.03f, 0.11f, r.Rounding)).Moved(new Vector3(0, high, 0)).Turned(tilt).Moved(new Vector3(places[i].X, 0, places[i].Y)), heap);
        }
        Rubble(r, heap, random, 3 + (int)(r.Stones * 14), w * 0.8f, d * 0.85f, w * 1.12f, d * 1.12f, piece * 0.42f);
    }
}
