using System.Collections.Concurrent;
using System.Numerics;

namespace BadRocks.Core;

/// <summary>
/// The picture that all rocks of one type and style share. It repeats in both directions and is nearly grey, with the same average
/// brightness everywhere: the colours of rock, moss and snow come from the vertices, so one texture serves them all.
/// </summary>
public sealed record RockTexture(Image Color, Image Normal, Image Surface)
{
    /// <summary>Average of the colour picture, linear. Vertex colours are divided by it.</summary>
    public const float Mean = 0.62f;

    private static readonly ConcurrentDictionary<(string, Style, int), Lazy<RockTexture>> Known = new();

    /// <summary>Stylized stones that a river has rolled have no chips, so they get a picture of their own.</summary>
    public static string NameFor(RockRecipe r) => r.Rock + (r.Style == Style.Stylized && RockKind.Get(r.Kind).Smooth ? Rolled : "");
    public static RockTexture? For(RockRecipe r, int size = 1024) => For(NameFor(r), r.Style, size);
    private const string Rolled = "_rolled";

    /// <param name="rock">A rock type, or the name of a <see cref="Skin"/>, whose texture all rocks of a style share.</param>
    /// <returns>Null for low-poly rocks, which have none.</returns>
    public static RockTexture? For(string rock, Style style, int size = 1024) =>
        style == Style.LowPoly ? null : Known.GetOrAdd((rock, style, size), k => new(() => Paint(k.Item1, k.Item2, k.Item3))).Value;

    /// <summary>One spot: height in thousandths of the picture's width, brightness and hue around 1, and roughness.</summary>
    private readonly record struct Spot(float Height, Vector3 Tint, float Rough, float Alpha = 1);

    private static RockTexture Paint(string rock, Style style, int n)
    {
        Func<float, float, Spot> painter = rock == "crystal" ? Crystal : rock == "gravel" ? Gravel(style) : rock == "vein" ? Vein(style) : rock == "lining" ? Lining(style) : rock == "snow" ? Snow : rock == "moss" ? style == Style.Stylized ? Clumps : Tufts : rock.EndsWith(Rolled) ? Worn(rock[..^Rolled.Length]) : style == Style.Stylized ? Painted(rock) : rock switch
        {
            "granite" => Granite, "limestone" => Limestone, "sandstone" => Sandstone, "slate" => Slate, "basalt" => Basalt, "marble" => Marble, "obsidian" => Obsidian, "umbral" => Umbral, "rust" => Rust, "viridian" => Viridian, "bone" => Bone, _ => Chalk,
        };
        var spots = new Spot[n * n];
        Parallel.For(0, n, Geo.Threads, y => { for (int x = 0; x < n; x++) spots[y * n + x] = painter((x + 0.5f) / n, (y + 0.5f) / n); });
        Spot At(int x, int y) => spots[(y & n - 1) * n + (x & n - 1)];

        // Hollows are a little darker, as if light did not reach them.
        var tint = new Vector3[n * n];
        int wide = Math.Max(1, n / 170);
        Parallel.For(0, n, Geo.Threads, y =>
        {
            for (int x = 0; x < n; x++)
            {
                float here = At(x, y).Height, around = (At(x - wide, y).Height + At(x + wide, y).Height + At(x, y - wide).Height + At(x, y + wide).Height + At(x - 3 * wide, y).Height + At(x + 3 * wide, y).Height + At(x, y - 3 * wide).Height + At(x, y + 3 * wide).Height) / 8;
                tint[y * n + x] = At(x, y).Tint * Math.Clamp(1 + (here - around) * 0.05f, 0.45f, 1.2f);
            }
        });
        Vector3 sum = Vector3.Zero;
        foreach (var t in tint) sum += t;
        var even = new Vector3(Mean) / (sum / tint.Length);

        Image color = new(n, n), normal = new(n, n), surface = new(n, n);
        Parallel.For(0, n, Geo.Threads, y =>
        {
            for (int x = 0; x < n; x++)
            {
                var c = Vector3.Clamp(tint[y * n + x] * even, Vector3.Zero, Vector3.One);
                color.Set(x, y, new(Geo.ToSrgb(c.X), Geo.ToSrgb(c.Y), Geo.ToSrgb(c.Z)), At(x, y).Alpha);
                float slope = n / 1000f / 2;
                // Green points up the picture.
                var bump = Vector3.Normalize(new((At(x - 1, y).Height - At(x + 1, y).Height) * slope, (At(x, y + 1).Height - At(x, y - 1).Height) * slope, 1));
                normal.Set(x, y, bump * 0.5f + new Vector3(0.5f));
                // glTF: green is roughness, blue is metal.
                surface.Set(x, y, new(1, At(x, y).Rough, 0));
            }
        });
        return new(color, normal, surface);
    }

    // ---------------------------------------------------------------- noise that repeats

    private static int Wrap(int v, int period) => (v % period + period) % period;

    private static float At(float x, float y, int px, int py, int seed)
    {
        int x0 = (int)MathF.Floor(x), y0 = (int)MathF.Floor(y);
        float fx = x - x0, fy = y - y0;
        (fx, fy) = (fx * fx * (3 - 2 * fx), fy * fy * (3 - 2 * fy));
        float C(int i, int j) => Noise.Random(Wrap(x0 + i, px), Wrap(y0 + j, py), 0, seed);
        return Geo.Lerp(Geo.Lerp(C(0, 0), C(1, 0), fx), Geo.Lerp(C(0, 1), C(1, 1), fx), fy) * 2 - 1;
    }

    /// <summary>About -1 to 1, with <paramref name="fx"/> by <paramref name="fy"/> bumps across the picture in the coarsest octave.</summary>
    private static float Cloud(float u, float v, int fx, int fy, int seed, int octaves = 5)
    {
        float sum = 0, weight = 0.5f, total = 0;
        for (int i = 0; i < octaves; i++, fx *= 2, fy *= 2, weight *= 0.55f) { sum += At(u * fx, v * fy, fx, fy, seed + i * 13) * weight; total += weight; }
        return sum / total;
    }

    private static float Ridges(float u, float v, int fx, int fy, int seed, int octaves = 4)
    {
        float sum = 0, weight = 0.5f, total = 0;
        for (int i = 0; i < octaves; i++, fx *= 2, fy *= 2, weight *= 0.5f) { sum += (1 - 2 * MathF.Abs(At(u * fx, v * fy, fx, fy, seed + i * 13))) * weight; total += weight; }
        return sum / total;
    }

    /// <summary>Distances to the nearest and second nearest of scattered points, and a random number for the nearest.</summary>
    private static (float First, float Second, float Id) Cells(float u, float v, int fx, int fy, int seed)
    {
        float x = u * fx, y = v * fy, first = 9, second = 9, id = 0;
        int x0 = (int)MathF.Floor(x), y0 = (int)MathF.Floor(y);
        for (int j = -1; j <= 1; j++)
            for (int i = -1; i <= 1; i++)
            {
                uint h = Noise.Hash(Wrap(x0 + i, fx), Wrap(y0 + j, fy), 1, seed);
                float dx = x0 + i + (h & 1023) / 1023f - x, dy = y0 + j + (h >> 10 & 1023) / 1023f - y, d = MathF.Sqrt(dx * dx + dy * dy);
                if (d < first) (second, first, id) = (first, d, (h >> 20) / 4095f); else if (d < second) second = d;
            }
        return (first, second, id);
    }

    /// <summary>Hairlines: 1 in the crack, 0 beside it. Small and spread evenly, because the eye finds a large one again in every repetition. Large cracks belong to the shape.</summary>
    private static float Cracks(float u, float v, int f, int seed, float width)
    {
        float wu = u + Cloud(u, v, 9, 9, seed + 50, 4) * 0.03f, wv = v + Cloud(u, v, 9, 9, seed + 60, 4) * 0.03f;
        var (a, b, _) = Cells(wu, wv, f, f, seed);
        // Only few borders are cracks. They run out at both ends, and some are hardly more than a line.
        float strong = Geo.Smooth(0.18f, 0.7f, Cloud(u, v, 11, 11, seed + 70, 2));
        return Geo.Smooth(width * (0.25f + strong), 0, b - a) * MathF.Min(1, strong * 1.4f) * 0.7f;
    }

    private static Vector3 Grey(float v) => new(v);

    // ---------------------------------------------------------------- realistic

    private static Spot Granite(float u, float v)
    {
        float lumps = Cloud(u, v, 5, 5, 1, 6), crack = Cracks(u, v, 9, 3, 0.07f);
        var (near, _, id) = Cells(u + Cloud(u, v, 60, 60, 4, 2) * 0.004f, v, 110, 110, 5);
        var (_, _, small) = Cells(u, v, 210, 210, 6);
        var grain = id < 0.16f ? new Vector3(0.42f, 0.42f, 0.44f) : id < 0.5f ? new Vector3(1.0f, 0.99f, 0.97f) : id < 0.75f ? new Vector3(1.12f, 1.06f, 1.0f) : new Vector3(0.86f, 0.86f, 0.87f);
        grain = Vector3.Lerp(grain, Grey(small < 0.12f ? 0.55f : 1.02f), 0.4f);
        return new(lumps * 9 + (id - 0.5f) * 0.7f - near * 0.35f - crack * 8, grain * (1 + lumps * 0.22f) * (1 - crack * 0.55f), 0.82f + (id - 0.5f) * 0.2f);
    }

    private static Spot Limestone(float u, float v)
    {
        float wv = v + Cloud(u, v, 3, 3, 1, 3) * 0.02f, lumps = Cloud(u, v, 6, 7, 2, 6), beds = Cloud(u, wv, 2, 22, 3, 4), crack = Cracks(u, v, 10, 9, 0.08f);
        // Little hollows of all sizes, in patches.
        float pitted = Geo.Smooth(0.05f, 0.45f, Cloud(u, v, 4, 4, 7, 3)), wu = u + Cloud(u, v, 30, 30, 8, 2) * 0.012f;
        var (near, _, id) = Cells(wu, wv, 40, 30, 5);
        float pit = id < 0.6f ? Geo.Smooth(0.12f + id * 0.55f, 0.02f, near) * pitted : 0;
        return new(lumps * 11 + beds * 4 - pit * 5 - crack * 6, Grey(1 + lumps * 0.24f + beds * 0.12f + Cloud(u, v, 60, 60, 6, 3) * 0.08f) * (1 - pit * 0.3f - crack * 0.25f), 0.9f - lumps * 0.05f);
    }

    private static Spot Sandstone(float u, float v)
    {
        float bend = Cloud(u, v, 2, 2, 1, 3) * 0.03f, fine = Cloud(u, v + bend, 2, 46, 2, 4), wide = Cloud(u, v + bend, 1, 11, 3, 3), grain = Cloud(u, v, 220, 220, 4, 2), lumps = Cloud(u, v, 5, 5, 5, 4);
        var tint = Vector3.Lerp(new(0.88f, 0.84f, 0.80f), new(1.12f, 1.12f, 1.10f), Math.Clamp(0.5f + fine * 0.5f + wide * 0.45f, 0, 1));
        // Colours of whole layers, for the far levels, which have too few points to carry them.
        tint *= Vector3.Lerp(new(0.66f, 0.52f, 0.46f), new(1.14f, 1.2f, 1.24f), Geo.Smooth(-0.3f, 0.3f, Cloud(u, v + bend * 0.7f, 1, 7, 9, 2)));
        return new(lumps * 7 + fine * 4.5f + wide * 5 + grain * 0.8f, tint * (1 + grain * 0.12f + lumps * 0.12f), 0.92f);
    }

    private static Spot Slate(float u, float v)
    {
        float wv = v + Cloud(u, v, 3, 3, 1, 3) * 0.012f;
        // Sheets break off in steps: rows of flat patches at slightly different depths.
        var (_, _, a) = Cells(u + Cloud(u, v, 12, 20, 7, 3) * 0.03f, wv, 5, 26, 2);
        var (_, _, b) = Cells(u + Cloud(u, v, 20, 30, 8, 3) * 0.02f, wv, 9, 60, 3);
        float fine = Cloud(u, wv, 4, 90, 4, 3), lumps = Cloud(u, v, 5, 5, 5, 4);
        return new((a - 0.5f) * 9 + (b - 0.5f) * 5 + fine * 2 + lumps * 4, new Vector3(0.98f, 1, 1.03f) * (1 + (a - 0.5f) * 0.24f + (b - 0.5f) * 0.2f + fine * 0.16f + lumps * 0.1f), 0.62f + a * 0.16f);
    }

    private static Spot Basalt(float u, float v)
    {
        float lumps = Cloud(u, v, 6, 6, 1, 6), fine = Cloud(u, v, 90, 90, 2, 3), crack = Cracks(u, v, 9, 3, 0.07f);
        var (near, _, id) = Cells(u, v, 46, 46, 4);
        float bubble = id < 0.5f ? Geo.Smooth(0.08f + id * 0.7f, 0.03f, near) * Geo.Smooth(-0.1f, 0.4f, Cloud(u, v, 4, 4, 7, 3)) : 0;
        return new(lumps * 10 + fine * 1.6f - bubble * 4.5f - crack * 8, Grey(1 + lumps * 0.26f + fine * 0.18f) * (1 - bubble * 0.4f - crack * 0.35f), 0.8f + lumps * 0.08f);
    }

    private static Spot Marble(float u, float v)
    {
        float wu = u + Cloud(u, v, 3, 3, 1, 4) * 0.12f, wv = v + Cloud(u, v, 3, 3, 2, 4) * 0.12f, lumps = Cloud(u, v, 4, 4, 5, 5);
        float vein = Geo.Smooth(0.5f, 0.95f, Ridges(wu, wv, 2, 3, 3, 2)), thin = MathF.Pow(MathF.Max(0, Ridges(wu, wv, 7, 7, 4, 2)), 14), sugar = Cloud(u, v, 200, 200, 6, 2);
        return new(lumps * 6 + sugar * 0.7f - thin * 2, Vector3.Lerp(Grey(1.05f + lumps * 0.24f + sugar * 0.06f), new(0.40f, 0.41f, 0.44f), Math.Clamp(vein * 0.8f + thin * 0.7f, 0, 0.9f)), 0.52f + lumps * 0.1f);
    }

    private static Spot Chalk(float u, float v)
    {
        float lumps = Cloud(u, v, 5, 5, 1, 6), crack = Cracks(u, v, 10, 3, 0.08f), dirt = Geo.Smooth(0.05f, 0.5f, Cloud(u, v, 9, 3, 8, 5)), powder = Cloud(u, v, 120, 120, 2, 3);
        return new(lumps * 12 + powder * 1.2f - crack * 4, Vector3.Lerp(Grey(1 + lumps * 0.3f + powder * 0.08f), new(0.72f, 0.68f, 0.58f), dirt * 0.5f) * (1 - crack * 0.35f), 0.95f);
    }

    private static Spot Obsidian(float u, float v)
    {
        // Every break is a shell: rings around the place that was hit.
        var (near, next, id) = Cells(u + Cloud(u, v, 5, 5, 1, 3) * 0.05f, v + Cloud(u, v, 5, 5, 2, 3) * 0.05f, 4, 4, 3);
        float ring = MathF.Sin(near * (34 + id * 24)) * Geo.Smooth(0.75f, 0.2f, near) * Geo.Smooth(0.45f, 0.9f, id) * 0.5f, lumps = Cloud(u, v, 4, 4, 5, 4), flow = Cloud(u, v, 3, 26, 6, 4);
        return new(ring * 1.5f + (id - 0.5f) * 5 * Geo.Smooth(0, 0.06f, next - near) + lumps * 3, Grey(1 + lumps * 0.16f + flow * 0.22f + ring * 0.05f), 0.13f + MathF.Max(0, lumps) * 0.12f);
    }

    // ---------------------------------------------------------------- not of this world

    /// <summary>Plates like the skin of a lizard, with pale seams.</summary>
    private static Spot Umbral(float u, float v)
    {
        float wu = u + Cloud(u, v, 8, 8, 1, 3) * 0.035f, wv = v + Cloud(u, v, 8, 8, 2, 3) * 0.035f, lumps = Cloud(u, v, 5, 5, 3, 5), fine = Cloud(u, v, 110, 110, 4, 3);
        var (near, next, id) = Cells(wu, wv, 15, 15, 5);
        var (_, x2, i2) = Cells(wu, wv, 46, 46, 6);
        // Seams open and close again, and in places there are no plates at all.
        float there = Geo.Smooth(-0.35f, 0.3f, Cloud(u, v, 5, 5, 7, 3)), seam = Geo.Smooth(0.14f, 0.02f, next - near) * there, dome = Geo.Smooth(0, 0.5f, next - near) * there;
        return new(lumps * 8 + dome * 6 + (i2 - 0.5f) * 1.4f + fine * 0.8f, Vector3.Lerp(Grey(0.92f + lumps * 0.2f + (id - 0.5f) * 0.24f * there + fine * 0.1f), new(1.55f, 1.42f, 1.45f), seam * 0.6f), 0.62f + seam * 0.25f + lumps * 0.08f);
    }

    /// <summary>Holes of burst bubbles, half filled with dust.</summary>
    private static Spot Rust(float u, float v)
    {
        float lumps = Cloud(u, v, 5, 6, 1, 6), dust = Geo.Smooth(-0.3f, 0.35f, Cloud(u, v, 6, 9, 2, 5)), fine = Cloud(u, v, 130, 130, 3, 3), crack = Cracks(u, v, 9, 3, 0.07f);
        var (near, _, id) = Cells(u + Cloud(u, v, 30, 30, 4, 2) * 0.01f, v, 34, 34, 5);
        float hole = id < 0.45f ? Geo.Smooth(0.1f + id * 0.75f, 0.04f, near) * Geo.Smooth(0.75f, 0.2f, dust) : 0;
        return new(lumps * 11 + dust * 1.5f - hole * 6 + fine * (1.4f - dust) - crack * 5, Vector3.Lerp(new(0.72f, 0.7f, 0.74f), new(1.16f, 1.1f, 1.02f), dust) * (1 + lumps * 0.2f + fine * 0.1f) * (1 - hole * 0.45f - crack * 0.35f), 0.78f + dust * 0.18f);
    }

    /// <summary>Bands that swirl around each other, as in agate.</summary>
    private static Spot Viridian(float u, float v)
    {
        float bend = Cloud(u, v, 3, 3, 1, 4), lumps = Cloud(u, v, 4, 4, 2, 5), fine = Cloud(u, v, 150, 150, 3, 2);
        float line = MathF.Sin(MathF.Tau * (v * 9 + bend * 2.6f)), thin = MathF.Sin(MathF.Tau * (v * 34 + bend * 9.5f)), strong = 0.5f + 0.5f * Cloud(u, v, 4, 4, 4, 2);
        return new(lumps * 7 + line * 1.6f + thin * 0.5f, Grey(1 + line * 0.2f * strong + thin * 0.12f * strong + lumps * 0.18f + fine * 0.05f), 0.44f + lumps * 0.12f - line * 0.05f);
    }

    /// <summary>A net of little struts with holes between them.</summary>
    private static Spot Bone(float u, float v)
    {
        float wu = u + Cloud(u, v, 12, 12, 1, 3) * 0.03f, wv = v + Cloud(u, v, 12, 12, 2, 3) * 0.03f, lumps = Cloud(u, v, 5, 5, 3, 5), open = Geo.Smooth(-0.25f, 0.4f, Cloud(u, v, 5, 5, 4, 3));
        var (near, next, id) = Cells(wu, wv, 38, 30, 5);
        float pore = Geo.Smooth(0.12f, 0.45f, next - near) * open * (0.4f + 0.6f * id), fine = Cloud(u, v, 140, 140, 6, 2);
        return new(lumps * 9 - pore * 5.5f + fine * 0.7f, Grey(1.06f + lumps * 0.2f + fine * 0.06f) * (1 - pore * 0.42f), 0.86f);
    }

    // ---------------------------------------------------------------- minerals

    /// <summary>What lines a hollow: small round cells side by side, brightest in their middle.</summary>
    private static Func<float, float, Spot> Lining(Style style)
    {
        int many = style == Style.Stylized ? 11 : 22;
        return (u, v) =>
        {
            var (near, next, id) = Cells(u + Cloud(u, v, 14, 14, 61, 2) * 0.02f, v + Cloud(u, v, 14, 14, 62, 2) * 0.02f, many, many, 63);
            float dome = Geo.Smooth(0, 0.55f, next - near), patch = Cloud(u, v, 5, 5, 64, 3);
            return new(dome * 6 + patch * 4, Grey(0.5f + dome * 0.62f + (id - 0.5f) * 0.3f + patch * 0.15f), 0.4f, Torn(patch * 0.5f + (dome - 0.55f) * 0.6f));
        };
    }

    /// <summary>Clear faces with a few fine lines and clouds inside.</summary>
    private static Spot Crystal(float u, float v)
    {
        float cloud = Cloud(u, v, 5, 5, 31, 4), lines = Cloud(u, v, 3, 60, 32, 3), flaw = Geo.Smooth(0.55f, 0.95f, Ridges(u + cloud * 0.04f, v, 5, 5, 33, 2));
        return new(lines * 0.8f + cloud * 1.5f, Grey(1 + cloud * 0.24f + flaw * 0.3f + lines * 0.05f), 0.16f + flaw * 0.14f);
    }

    /// <summary>A band along the picture that is ragged at the upper and lower border, where it is clear.</summary>
    private static Func<float, float, Spot> Vein(Style style)
    {
        bool bold = style == Style.Stylized;
        return (u, v) =>
        {
            float edge = bold ? Cloud(u, 0.5f, 7, 1, 41, 3) * 0.2f : Cloud(u, 0.5f, 6, 1, 41, 6) * 0.26f, other = bold ? Cloud(u, 0.5f, 6, 1, 42, 3) * 0.2f : Cloud(u, 0.5f, 7, 1, 42, 6) * 0.26f;
            float inside = MathF.Min(v - 0.26f - edge, 0.74f + other - v), sugar = Cloud(u, v, 60, 8, 43, 3), band = Cloud(u, v, 3, 5, 44, 3);
            return new(Math.Clamp(inside * 40, 0, 4) + sugar * (bold ? 0.5f : 1.6f), Grey(1 + band * 0.24f + (bold ? 0 : sugar * 0.2f)), 0.36f, Math.Clamp(0.5f + inside * 7, 0, 1));
        };
    }

    /// <summary>Small stones side by side: the bed between the real ones of a heap.</summary>
    private static Func<float, float, Spot> Gravel(Style style)
    {
        bool bold = style == Style.Stylized;
        int many = bold ? 15 : 26;
        return (u, v) =>
        {
            float wu = u + Cloud(u, v, 30, 30, 51, 2) * 0.006f, wv = v + Cloud(u, v, 30, 30, 52, 2) * 0.006f;
            var (near, next, id) = Cells(wu, wv, many, many, 53);
            var (n2, x2, i2) = Cells(wu, wv, many * 2, many * 2, 54);
            float round = Geo.Smooth(0.02f, 0.3f, next - near), fine = Geo.Smooth(0.02f, 0.3f, x2 - n2);
            // Where a large stone is missing, small ones show.
            bool large = id < 0.7f;
            float high = large ? 5 + round * 7 : fine * 4, tone = large ? 0.62f + round * 0.4f + (id - 0.35f) * 0.5f : 0.42f + fine * 0.4f + (i2 - 0.5f) * 0.3f;
            return new(high + (bold ? 0 : Cloud(u, v, 90, 90, 55, 3) * 1.5f), Grey(tone), 0.92f);
        };
    }

    // ---------------------------------------------------------------- moss and snow

    /// <summary>A place is covered where this times the alpha of the vertices is above one half.</summary>
    private static float Torn(float v) => 0.5f + 0.5f * Math.Clamp(0.5f + v, 0.02f, 1);

    private static Spot Tufts(float u, float v)
    {
        float wu = u + Cloud(u, v, 24, 24, 3, 2) * 0.012f, wv = v + Cloud(u, v, 24, 24, 4, 2) * 0.012f;
        var (near, _, id) = Cells(wu, wv, 44, 44, 5);
        float tuft = 1 - MathF.Min(near, 1), patch = Cloud(u, v, 7, 7, 1, 6), fuzz = Cloud(u, v, 170, 170, 2, 2);
        return new(patch * 5 + tuft * 5 + fuzz * 1.2f, Grey(0.72f + tuft * 0.42f + (id - 0.5f) * 0.24f + fuzz * 0.2f + patch * 0.15f), 0.97f, Torn(patch * 0.75f + (tuft - 0.6f) * 0.5f));
    }

    /// <summary>Soft cushions with a few brush strokes, instead of single tufts.</summary>
    private static Spot Clumps(float u, float v)
    {
        float wu = u + Cloud(u, v, 9, 9, 13, 2) * 0.03f, wv = v + Cloud(u, v, 9, 9, 14, 2) * 0.03f;
        var (near, _, id) = Cells(wu, wv, 11, 11, 15);
        var (leaf, _, pick) = Cells(u + Cloud(u, v, 20, 20, 16, 2) * 0.02f, v, 34, 34, 17);
        float round = 1 - MathF.Min(near, 1), patch = Cloud(u, v, 5, 5, 11, 2), dab = pick < 0.4f ? Geo.Smooth(0.42f, 0.3f, leaf) : 0;
        return new(round * 5 + patch * 5 + dab * 1.2f, Grey(0.8f + round * 0.22f + patch * 0.14f + dab * 0.16f), 0.95f, Torn(patch * 0.7f + (round - 0.55f) * 0.7f));
    }

    private static Spot Snow(float u, float v)
    {
        float drift = Cloud(u, v, 4, 4, 21, 4), grain = Cloud(u, v, 240, 240, 22, 1), edge = Cloud(u, v, 14, 14, 23, 5);
        return new(drift * 9 + grain * 0.35f, Grey(1 + drift * 0.05f + grain * 0.02f), 0.8f, Torn(drift * 0.4f + edge * 0.6f));
    }

    // ---------------------------------------------------------------- stylized

    /// <summary>Smooth and speckled. Lines and bands would break off where the picture meets that of the next side.</summary>
    private static Func<float, float, Spot> Worn(string rock)
    {
        int seed = (int)(uint)Rng.Key(8, rock);
        float strong = rock switch { "granite" => 1, "basalt" => 0.75f, "sandstone" or "limestone" => 0.5f, _ => 0.35f }, many = rock == "granite" ? 0.6f : 0.4f;
        return (u, v) =>
        {
            float soft = Cloud(u, v, 6, 6, seed, 3), tone = 1 + soft * 0.22f;
            var (dot, _, pick) = Cells(u + Cloud(u, v, 40, 40, seed + 4, 2) * 0.012f, v + Cloud(u, v, 40, 40, seed + 5, 2) * 0.012f, 30, 30, seed + 6);
            if (pick < many) tone += Geo.Smooth(0.2f + pick * 0.45f, 0.14f + pick * 0.4f, dot) * (pick < 0.2f ? 0.24f : -0.34f) * strong;
            return new(soft * 5, Grey(tone), 0.7f);
        };
    }

    /// <summary>Broad strokes and flat chips with soft edges, drawn wider for layered rocks.</summary>
    private static Func<float, float, Spot> Painted(string rock)
    {
        var (fx, fy, chip, stroke, rough) = rock switch
        {
            "slate" => (3, 13, 0.24f, 0.10f, 0.66f), "sandstone" => (2, 9, 0.16f, 0.16f, 0.9f), "limestone" => (4, 6, 0.18f, 0.10f, 0.9f),
            "basalt" => (5, 5, 0.20f, 0.10f, 0.8f), "marble" => (3, 3, 0.15f, 0.12f, 0.55f), "obsidian" => (3, 3, 0.2f, 0.12f, 0.16f), "chalk" => (3, 5, 0.17f, 0.12f, 0.95f),
            "umbral" => (5, 5, 0.24f, 0.10f, 0.7f), "rust" => (4, 5, 0.19f, 0.15f, 0.92f), "viridian" => (2, 7, 0.17f, 0.18f, 0.55f), "bone" => (6, 6, 0.15f, 0.1f, 0.9f), _ => (4, 4, 0.17f, 0.10f, 0.85f),
        };
        int seed = (int)(uint)Rng.Key(7, rock);
        return (u, v) =>
        {
            float wu = u + Cloud(u, v, 4, 4, seed, 3) * 0.05f, wv = v + Cloud(u, v, 4, 4, seed + 9, 3) * 0.05f * fx / fy;
            var (near, next, id) = Cells(wu, wv, fx, fy, seed + 1);
            var (_, _, small) = Cells(wu, wv, fx * 3, fy * 2, seed + 2);
            // Chips fade into each other here and stand out there.
            float clear = Geo.Smooth(-0.25f, 0.45f, Cloud(u, v, 3, 3, seed + 3, 3)), edge = Geo.Smooth(0.16f, 0, next - near) * clear, line = Geo.Smooth(0.05f, 0.01f, next - near) * Geo.Smooth(0.55f, 1, clear);
            id = Geo.Lerp(0.5f, id, 0.35f + 0.65f * clear);
            float brush = Cloud(u + 0.05f * MathF.Sin(MathF.Tau * v), v, 5, 5 * fy / fx, seed + 4, 3);
            float tone = 1 + (id - 0.5f) * chip * 2 + (small - 0.5f) * chip * 0.7f + brush * stroke;
            // A light rim on the upper side of each chip, as painters do it.
            tone += edge * 0.07f - line * 0.16f;
            if (rock == "granite") { var (dot, _, pick) = Cells(u, v, 26, 26, seed + 5); if (pick < 0.42f) tone -= Geo.Smooth(0.18f + pick * 0.4f, 0.12f + pick * 0.3f, dot) * (pick < 0.12f ? -0.2f : 0.26f); }
            if (rock == "marble") tone -= MathF.Pow(MathF.Max(0, Ridges(wu, wv, 3, 3, seed + 6, 2)), 5) * 0.55f;
            var hue = Vector3.One;
            if (rock == "sandstone") hue = Vector3.Lerp(new(0.7f, 0.56f, 0.5f), new(1.12f, 1.17f, 1.2f), Geo.Smooth(-0.22f, 0.22f, Cloud(u, v + 0.02f * MathF.Sin(MathF.Tau * u), 1, 6, seed + 7, 2)));
            // Chips meet in a groove, not in a step, which would look jagged from near.
            return new((id - 0.5f) * 9 * Geo.Smooth(0, 0.09f, next - near) - edge * 2.5f - line * 3.5f + brush * 5, hue * tone, rough);
        };
    }
}
