using System.Numerics;

namespace BadRocks.Core;

/// <summary>Small maths helpers.</summary>
public static class Geo
{
    /// <summary>Other programs run beside this one, so heavy loops use at most four threads.</summary>
    public static readonly ParallelOptions Threads = new() { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount - 1, 1, 4) };

    public static float Lerp(float a, float b, float t) => a + (b - a) * t;
    public static float Smooth(float from, float to, float v) { float t = Math.Clamp((v - from) / (to - from), 0, 1); return t * t * (3 - 2 * t); }
    public static float Radians(float degrees) => degrees * MathF.PI / 180;
    public static Vector3 Normal(Vector3 v) => v.LengthSquared() < 1e-20f ? Vector3.UnitY : Vector3.Normalize(v);

    /// <summary>The larger of two distances, with the edge between them rounded over <paramref name="k"/>. Used to cut one shape with another.</summary>
    public static float SmoothMax(float a, float b, float k)
    {
        if (k <= 1e-6f) return MathF.Max(a, b);
        float h = MathF.Max(k - MathF.Abs(a - b), 0) / k;
        return MathF.Max(a, b) + h * h * k * 0.25f;
    }

    /// <summary>The smaller of two distances, melted together over <paramref name="k"/>.</summary>
    public static float SmoothMin(float a, float b, float k) => -SmoothMax(-a, -b, k);

    /// <summary>1 at zero, falling to 0 at one.</summary>
    public static float Bell(float v) { float t = MathF.Max(1 - v * v, 0); return t * t; }

    public static Vector3 Linear(int hex)
    {
        static float Channel(int v) { float c = v / 255f; return c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f); }
        return new(Channel(hex >> 16 & 255), Channel(hex >> 8 & 255), Channel(hex & 255));
    }

    public static float ToSrgb(float v) => v <= 0.0031308f ? v * 12.92f : 1.055f * MathF.Pow(v, 1 / 2.4f) - 0.055f;
}

/// <summary>Random numbers from a seed. Every use has its own name, so a new one does not change the others.</summary>
public sealed class Rng(ulong seed)
{
    private ulong _state = Mix(seed + 0x9E3779B97F4A7C15);

    public static ulong Mix(ulong v)
    {
        v = (v ^ (v >> 30)) * 0xBF58476D1CE4E5B9;
        v = (v ^ (v >> 27)) * 0x94D049BB133111EB;
        return v ^ (v >> 31);
    }

    public static ulong Key(ulong seed, string name)
    {
        ulong hash = seed ^ 0xCBF29CE484222325;
        foreach (char c in name) hash = (hash ^ c) * 0x100000001B3;
        return Mix(hash);
    }

    public static Rng For(ulong seed, string name) => new(Key(seed, name));

    public float Next() => ((_state = Mix(_state + 0x9E3779B97F4A7C15)) >> 40) / (float)(1 << 24);
    public float Between(float min, float max) => min + (max - min) * Next();
    /// <summary>Around zero, up to <paramref name="reach"/> either way.</summary>
    public float Around(float reach) => (Next() * 2 - 1) * reach;
}

/// <summary>Noise in space, for shapes and for colours. The same everywhere for the same seed.</summary>
public static class Noise
{
    public static uint Hash(int x, int y, int z, int seed)
    {
        uint h = (uint)x * 0x27D4EB2D ^ (uint)y * 0x165667B1 ^ (uint)z * 0x9E3779B1 ^ (uint)seed * 0x85EBCA77;
        h = (h ^ (h >> 15)) * 0x85EBCA6B;
        h = (h ^ (h >> 13)) * 0xC2B2AE35;
        return h ^ (h >> 16);
    }

    /// <summary>From 0 to 1.</summary>
    public static float Random(int x, int y, int z, int seed) => (Hash(x, y, z, seed) & 0xFFFFFF) / (float)0xFFFFFF;

    private static float Slope(uint hash, float x, float y, float z)
    {
        uint h = hash & 15;
        float u = h < 8 ? x : y, v = h < 4 ? y : h is 12 or 14 ? x : z;
        return ((h & 1) == 0 ? u : -u) + ((h & 2) == 0 ? v : -v);
    }

    /// <summary>Smooth noise with a grain of one unit, about -1 to 1.</summary>
    public static float At(Vector3 p, int seed)
    {
        int x = (int)MathF.Floor(p.X), y = (int)MathF.Floor(p.Y), z = (int)MathF.Floor(p.Z);
        float fx = p.X - x, fy = p.Y - y, fz = p.Z - z;
        float u = fx * fx * fx * (fx * (fx * 6 - 15) + 10), v = fy * fy * fy * (fy * (fy * 6 - 15) + 10), w = fz * fz * fz * (fz * (fz * 6 - 15) + 10);
        float C(int i, int j, int k) => Slope(Hash(x + i, y + j, z + k, seed), fx - i, fy - j, fz - k);
        float near = Geo.Lerp(Geo.Lerp(C(0, 0, 0), C(1, 0, 0), u), Geo.Lerp(C(0, 1, 0), C(1, 1, 0), u), v);
        float far = Geo.Lerp(Geo.Lerp(C(0, 0, 1), C(1, 0, 1), u), Geo.Lerp(C(0, 1, 1), C(1, 1, 1), u), v);
        return Geo.Lerp(near, far, w);
    }

    public static float Fractal(Vector3 p, int seed, int octaves)
    {
        float sum = 0, weight = 0.5f, total = 0;
        for (int i = 0; i < octaves; i++, p = p * 2.03f + new Vector3(3.1f, 1.7f, 5.3f), weight *= 0.5f) { sum += At(p, seed + i * 31) * weight; total += weight; }
        return sum / total;
    }

    /// <summary>Squared distance to the nearest of points scattered one per unit cube.</summary>
    public static float Cells(Vector3 p, int seed)
    {
        int x = (int)MathF.Floor(p.X), y = (int)MathF.Floor(p.Y), z = (int)MathF.Floor(p.Z);
        float near = 9;
        for (int k = -1; k <= 1; k++)
            for (int j = -1; j <= 1; j++)
                for (int i = -1; i <= 1; i++)
                {
                    uint h = Hash(x + i, y + j, z + k, seed);
                    float dx = x + i + (h & 1023) / 1023f - p.X, dy = y + j + (h >> 10 & 1023) / 1023f - p.Y, dz = z + k + (h >> 20 & 1023) / 1023f - p.Z;
                    near = MathF.Min(near, dx * dx + dy * dy + dz * dz);
                }
        return near;
    }
}
