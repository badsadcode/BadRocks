using System.Numerics;
using BadRocks.Core;

namespace BadRocks.Rendering;

/// <summary>How to show ore.</summary>
public enum Dug
{
    /// <summary>All of it, standing on the ground.</summary>
    Free,
    /// <summary>As deep in the ground as it is meant to be.</summary>
    Buried,
    /// <summary>Its chunks, pulled apart, and its lumps in front of them.</summary>
    Apart,
}

/// <summary>One rock somewhere in a picture.</summary>
public sealed record Placed(Rock Rock, Matrix4x4 Place)
{
    /// <summary>On the ground. What floats or hangs from a ceiling is lifted, so that there is room below it, and so is ore that has been dug free.</summary>
    internal static Matrix4x4 Lift(Rock rock, Dug dug) => rock.Kind.Mined && dug != Dug.Buried ? Matrix4x4.CreateTranslation(0, -rock.Bounds.Min.Y, 0) : rock.Kind.Floats ? Matrix4x4.CreateTranslation(0, rock.Recipe.Height * 0.3f, 0) : rock.Kind.Hangs ? Matrix4x4.CreateTranslation(0, -rock.Bounds.Min.Y * 1.25f, 0) : Matrix4x4.Identity;
}

public static class Scenes
{
    /// <summary>Rocks beside each other. Each cliff piece goes to the end of the one before it, as a game would do it.</summary>
    public static IReadOnlyList<Placed> Row(IReadOnlyList<Rock> rocks, Dug dug = Dug.Free)
    {
        var scene = new List<Placed>();
        var place = Matrix4x4.Identity;
        foreach (var rock in rocks)
        {
            if (rock.Kind.Joins)
            {
                var (left, before) = rock.Joint(-1);
                var (right, after) = rock.Joint(1);
                var own = Matrix4x4.CreateTranslation(-left) * Matrix4x4.CreateRotationY(Geo.Radians(-before)) * place;
                scene.Add(new(rock, own));
                place = Matrix4x4.CreateRotationY(Geo.Radians(after)) * Matrix4x4.CreateTranslation(right) * own;
                continue;
            }
            float wide = rock.Bounds.Max.X - rock.Bounds.Min.X;
            scene.Add(new(rock, Placed.Lift(rock, dug) * Matrix4x4.CreateTranslation(-rock.Bounds.Min.X, 0, 0) * place));
            place = Matrix4x4.CreateTranslation(wide * 1.25f, 0, 0) * place;
        }
        if (scene.Count == 1) return Taken([new(scene[0].Rock, Placed.Lift(scene[0].Rock, dug))], dug);
        var (min, max) = Bounds(scene);
        var middle = Matrix4x4.CreateTranslation(-(min.X + max.X) / 2, 0, -(min.Z + max.Z) / 2);
        return Taken([.. scene.Select(p => p with { Place = p.Place * middle })], dug);
    }

    /// <summary>Puts the chunks of a deposit in its place.</summary>
    private static IReadOnlyList<Placed> Taken(IReadOnlyList<Placed> scene, Dug dug)
    {
        if (dug != Dug.Apart) return scene;
        return [.. scene.SelectMany(p =>
        {
            if (!p.Rock.Kind.Mined) return [p];
            var (min, max) = p.Rock.Bounds;
            Vector3 middle = new((min.X + max.X) / 2, min.Y, (min.Z + max.Z) / 2);
            Placed One(Piece piece, Vector3 at) => new(p.Rock with { Levels = [piece.Look], Body = piece.Body, Bounds = (piece.Look.Solid.Points.Aggregate(Vector3.Min), piece.Look.Solid.Points.Aggregate(Vector3.Max)) }, Matrix4x4.CreateTranslation(at) * p.Place);
            return p.Rock.Chunks.Select(c => One(c, middle + (c.At - middle) * 1.45f))
                .Concat(p.Rock.Lumps.Select((l, i) => One(l, new(middle.X + (i - 1.5f) * 0.6f, min.Y - l.Look.Solid.Points.Min(v => v.Y), min.Z + (max.Z - min.Z) * 1.45f))));
        })];
    }

    /// <summary>What can be seen of some rocks: from the ground up.</summary>
    public static (Vector3 Min, Vector3 Max) Bounds(IReadOnlyList<Placed> scene)
    {
        if (scene.Count == 0) return default;
        Vector3 min = new(float.MaxValue), max = new(float.MinValue);
        foreach (var p in scene)
        {
            var (a, b) = p.Rock.Bounds;
            if (!p.Rock.Kind.Hangs && !p.Rock.Kind.Mined) a.Y = MathF.Max(a.Y, 0);
            for (int i = 0; i < 8; i++)
            {
                var corner = Vector3.Transform(new((i & 1) == 0 ? a.X : b.X, (i & 2) == 0 ? a.Y : b.Y, (i & 4) == 0 ? a.Z : b.Z), p.Place);
                (min, max) = (Vector3.Min(min, corner), Vector3.Max(max, corner));
            }
        }
        if (scene.Any(p => p.Rock.Kind.Mined)) (min.Y, max.Y) = (MathF.Max(min.Y, 0), MathF.Max(max.Y, 1));
        return (min, max);
    }
}

public enum ViewMode { Shaded, Wireframe, Clay }

/// <param name="Level">Fixed level of detail, or -1 to choose by distance as a game does.</param>
public sealed record View(int Width, int Height, Vector3 Eye, Vector3 Target)
{
    public uint Framebuffer { get; init; }
    public float Angle { get; init; } = 0.6f;
    public ViewMode Mode { get; init; }
    public int Level { get; init; } = -1;
    public bool Collision { get; init; }
    public bool Ground { get; init; } = true;
    /// <summary>Hardly any light from outside, to see what shines by itself.</summary>
    public bool Night { get; init; }
    /// <summary>Degrees that the ground is tilted, to see whether the foot stays hidden.</summary>
    public float Slope { get; init; }
    /// <summary>Where a person stands for scale, if anywhere.</summary>
    public Vector3? Person { get; init; }
    public int TextureSize { get; init; } = 1024;
    public Vector3 Background { get; init; } = new(0.42f, 0.445f, 0.47f);

    public Matrix4x4 Camera => Matrix4x4.CreateLookAt(Eye, Target, Vector3.UnitY);
    public Matrix4x4 Projection { get { float far = Vector3.Distance(Eye, Target); return Matrix4x4.CreatePerspectiveFieldOfView(Angle, Width / (float)Math.Max(1, Height), Math.Clamp(far * 0.03f, 0.005f, 0.5f), MathF.Max(400, far * 6)); } }

    /// <summary>Far enough away to see everything in a box.</summary>
    public static View Of(Vector3 min, Vector3 max, int width, int height, float yaw = 0.6f, float pitch = 0.26f, float room = 1.06f)
    {
        const float angle = 0.6f;
        Vector3 middle = (min + max) / 2, way = new(MathF.Sin(yaw) * MathF.Cos(pitch), MathF.Sin(pitch), MathF.Cos(yaw) * MathF.Cos(pitch));
        Vector3 right = Vector3.Normalize(Vector3.Cross(-way, Vector3.UnitY)), up = Vector3.Cross(right, -way);
        float tall = MathF.Tan(angle / 2), wide = tall * width / height, far = 0;
        for (int i = 0; i < 8; i++)
        {
            var p = new Vector3((i & 1) == 0 ? min.X : max.X, (i & 2) == 0 ? min.Y : max.Y, (i & 4) == 0 ? min.Z : max.Z) - middle;
            float near = Vector3.Dot(p, way);
            far = MathF.Max(far, near + MathF.Max(MathF.Abs(Vector3.Dot(p, right)) / wide, MathF.Abs(Vector3.Dot(p, up)) / tall) * room);
        }
        return new View(width, height, middle + way * far, middle) { Angle = angle };
    }
}

public readonly record struct FrameStats(int Triangles, int DrawCalls, int Level);
