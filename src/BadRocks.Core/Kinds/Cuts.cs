using System.Numerics;

namespace BadRocks.Core.Kinds;

/// <summary>Planes that enclose single stones, around the origin.</summary>
internal static class Cuts
{
    private static Vector4 Plane(Vector3 n, float far) => new(Vector3.Normalize(n), far / n.Length());

    /// <summary>A boulder with flat faces all around.</summary>
    public static List<Vector4> Boulder(Rng random, Vector3 half, int faces = 10, float near = 0.68f, float far = 0.95f)
    {
        var planes = new List<Vector4>();
        for (int i = 0; i < faces; i++)
        {
            float y = 1 - 2 * (i + 0.5f) / faces, a = i * 2.39996f + random.Around(0.4f), flat = MathF.Sqrt(1 - y * y);
            var n = Vector3.Normalize(new Vector3(flat * MathF.Cos(a), y, flat * MathF.Sin(a)) + new Vector3(random.Around(0.25f), random.Around(0.25f), random.Around(0.25f)));
            planes.Add(Plane(n / half, random.Between(near, far)));
        }
        // Nothing may run off to a long point.
        foreach (var n in new[] { Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ }) { planes.Add(Plane(n / half, 1.02f)); planes.Add(Plane(-n / half, 1.02f)); }
        return planes;
    }

    /// <summary>A block with six main faces, a little askew, and some corners knocked off.</summary>
    public static List<Vector4> Block(Rng random, Vector3 half, float askew = 0.12f, int broken = 2)
    {
        var planes = new List<Vector4>();
        foreach (var n in new[] { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ })
        {
            // A flat face that is long tilts little, or thin slabs would become wedges.
            var own = Vector3.Abs(n);
            float thick = Vector3.Dot(own, half);
            var tilt = new Vector3(random.Around(askew), random.Around(askew), random.Around(askew)) * Vector3.Min(Vector3.One, new Vector3(thick) / half) * (Vector3.One - own);
            planes.Add(Plane(n + tilt, thick * random.Between(0.88f, 1)));
        }
        for (int i = 0; i < broken; i++)
        {
            var corner = new Vector3(Sign(), Sign(), Sign()) * new Vector3(random.Between(0.4f, 1), random.Between(0.4f, 1), random.Between(0.4f, 1));
            planes.Add(Plane(corner / half, (MathF.Abs(corner.X) + MathF.Abs(corner.Y) + MathF.Abs(corner.Z)) * random.Between(0.62f, 0.82f)));
        }
        return planes;
        float Sign() => random.Next() < 0.5f ? -1 : 1;
    }

    /// <summary>A flat piece with a broken outline.</summary>
    public static List<Vector4> Plate(Rng random, Vector3 half, float tilt = 0.05f, int least = 6, int more = 3)
    {
        int sides = least + (int)(random.Next() * more);
        float start = random.Between(0, MathF.Tau);
        var planes = new List<Vector4> { Plane(new(random.Around(tilt), 1, random.Around(tilt)), half.Y), Plane(new(random.Around(tilt), -1, random.Around(tilt)), half.Y) };
        for (int i = 0; i < sides; i++)
        {
            float a = start + (i + random.Around(0.3f)) * MathF.Tau / sides;
            planes.Add(Plane(new Vector3(MathF.Cos(a) / half.X, random.Around(0.3f) / half.Y * 0.3f, MathF.Sin(a) / half.Z), random.Between(0.78f, 1)));
        }
        return planes;
    }

    /// <summary>Points around a stone that water or ice has rolled. It has fewer triangles than one between planes, and is shaded smooth.</summary>
    /// <param name="uneven">0 for an egg, 1 for a potato.</param>
    public static List<Vector3> Rolled(Rng random, Vector3 half, int count, float uneven)
    {
        var points = new List<Vector3>();
        float start = random.Between(0, MathF.Tau);
        for (int i = 0; i < count; i++)
        {
            float y = 1 - 2 * (i + 0.5f) / count, a = start + i * 2.39996f, flat = MathF.Sqrt(1 - y * y);
            var way = Vector3.Normalize(new Vector3(flat * MathF.Cos(a), y, flat * MathF.Sin(a)) + new Vector3(random.Around(0.12f), random.Around(0.12f), random.Around(0.12f)));
            points.Add(way * half * 1.08f * (1 - random.Next() * uneven * 0.45f));
        }
        return points;
    }

    /// <summary>A splinter that stands on end, from y = 0 to its tip at <paramref name="high"/>.</summary>
    public static List<Vector4> Shard(Rng random, float wide, float thick, float high, float pointed = 0.28f)
    {
        int sides = 4 + (int)(random.Next() * 2);
        var planes = new List<Vector4> { new(-Vector3.UnitY, 0) };
        float start = random.Between(0, MathF.Tau);
        for (int i = 0; i < sides; i++)
        {
            float a = start + (i + random.Around(0.22f)) * MathF.Tau / sides;
            planes.Add(Plane(new Vector3(MathF.Cos(a) / wide, pointed * random.Between(0.5f, 1.5f) / high, MathF.Sin(a) / thick), random.Between(0.85f, 1)));
        }
        float to = random.Between(0, MathF.Tau);
        planes.Add(Plane(new Vector3(MathF.Cos(to) * random.Between(0.3f, 0.8f) / wide, 1 / high, MathF.Sin(to) * 0.4f / thick), random.Between(0.9f, 1)));
        planes.Add(Plane(new Vector3(-MathF.Cos(to) * random.Between(0.9f, 1.8f) / wide, 1 / high, -MathF.Sin(to) * 0.8f / thick), random.Between(0.95f, 1.1f)));
        return planes;
    }

    /// <summary>A six-sided crystal along Y with a pointed end.</summary>
    public static List<Vector4> Crystal(Rng random, float wide, float high)
    {
        var planes = new List<Vector4> { new(-Vector3.UnitY, 0) };
        float start = random.Between(0, 1), tip = wide * random.Between(1.1f, 1.9f);
        for (int i = 0; i < 6; i++)
        {
            float a = start + i * MathF.Tau / 6, far = random.Between(0.72f, 1);
            planes.Add(Plane(new(MathF.Cos(a), -0.05f, MathF.Sin(a)), wide * far));
            // Three faces of the tip are larger than the others.
            if (i % 2 == 0 || random.Next() < 0.6f) planes.Add(Plane(new Vector3(MathF.Cos(a) / wide, 1 / tip, MathF.Sin(a) / wide), high / tip * (i % 2 == 0 ? 1 : 1.04f)));
        }
        return planes;
    }

    /// <summary>What is nearer to one place than to all others, as a slab with gaps around it. Its top is at y = 0.</summary>
    public static List<Vector4> Tile(Vector2[] centres, int own, float gap, float high, Vector2 lean)
    {
        var o = centres[own];
        var planes = new List<Vector4> { new(-Vector3.UnitY, high), Plane(new Vector3(lean.X, 1, lean.Y), 0) };
        foreach (var c in centres.Where((_, i) => i != own).OrderBy(c => Vector2.DistanceSquared(c, o)).Take(9))
        {
            var way = c - o;
            float far = way.Length();
            planes.Add(Plane(new Vector3(way.X / far, 0.06f, way.Y / far), far / 2 - gap / 2));
        }
        return planes;
    }
}
