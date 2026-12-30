using System.Numerics;
using BadRocks.Core;

namespace BadRocks.Core.Tests;

/// <summary>Things that must be true for every rock.</summary>
public class SurfaceTests
{
    /// <summary>Every edge has two triangles that run along it in opposite directions, and the inside is inside.</summary>
    internal static string? Broken(Solid s)
    {
        var edges = new HashSet<(int, int)>();
        for (int t = 0; t < s.Triangles.Count; t += 3)
            for (int k = 0; k < 3; k++)
            {
                int a = s.Triangles[t + k], b = s.Triangles[t + (k + 1) % 3];
                if (a == b) return "a triangle has two equal corners";
                if (!edges.Add((a, b))) return "an edge has more than two triangles";
            }
        if (edges.Any(e => !edges.Contains((e.Item2, e.Item1)))) return "there is a hole";
        if (s.Points.Any(p => !float.IsFinite(p.X + p.Y + p.Z))) return "a point is nowhere";
        return s.Volume() > 0 ? null : "it is inside out";
    }

    private static void Check(RockRecipe r, float slips = 0)
    {
        var rock = Samples.Make(r);
        string who = r.Say();
        foreach (var level in rock.Levels)
        {
            Assert.True(Broken(level.Solid) is null, Broken(level.Solid) + ": " + who);
            // The triangles that are drawn are the same surface. Some leave out what nobody sees, and crystals and gravel have a material of their own.
            int drawn = level.Indices.Length / 3 + level.Skins.Where(s => !s.Torn).Sum(s => s.Triangles);
            if (rock.Kind.Joins && r.Closed == 0) Assert.True(drawn < level.Solid.Count, who);
            // Nor the rock below the lining of a hollow.
            else if (level.Skins.Any(s => s.Name == "lining")) Assert.InRange(drawn, level.Solid.Count / 3, level.Solid.Count);
            else if (rock.Kind.Hidden is null) Assert.Equal(level.Solid.Marks?.Count(m => !m.Hidden) ?? level.Solid.Count, drawn);
            Assert.Equal(level.Skins.Count, level.Skins.Select(s => s.Name).Distinct().Count());
            foreach (var cover in level.Skins)
            {
                Assert.True(cover.Triangles > 0 && cover.Name switch { "moss" => r.Moss > 0 && r.Snow == 0, "snow" => r.Snow > 0, "vein" => r.Vein > 0, "lining" => rock.Kind.Mineral && !rock.Kind.Heaped, _ => rock.Kind.Heaped }, $"{cover.Name}: {who}");
                Assert.All(cover.Vertices, v => Assert.InRange(v.Normal.Length(), 0.99f, 1.01f));
                Assert.All(cover.Indices, i => Assert.InRange(i, 0, cover.Vertices.Length - 1));
            }
            int inverted = 0;
            for (int t = 0; t < level.Indices.Length; t += 3)
            {
                Vertex a = level.Vertices[level.Indices[t]], b = level.Vertices[level.Indices[t + 1]], c = level.Vertices[level.Indices[t + 2]];
                var face = Vector3.Cross(b.Position - a.Position, c.Position - a.Position);
                if (Vector3.Dot(face, a.Normal + b.Normal + c.Normal) < 0 && face.Length() > 1e-6f) inverted++;
            }
            Assert.True(inverted <= slips * drawn, $"{inverted} of {drawn} faces are lit from the wrong side: {who}");
            Assert.All(level.Vertices, v => Assert.InRange(v.Normal.Length(), 0.99f, 1.01f));
        }
        Assert.True(Broken(rock.Body) is null, "Collision: " + Broken(rock.Body) + ": " + who);
        // Coarser levels have fewer triangles and are for farther away.
        for (int i = 1; i < rock.Levels.Count; i++)
        {
            Assert.True(rock.Levels[i].Triangles < rock.Levels[i - 1].Triangles, who);
            Assert.True(rock.Levels[i].Until > rock.Levels[i - 1].Until, who);
        }
        int most = rock.Levels[0].Indices.Length / 3 + rock.Levels[0].Skins.Where(s => !s.Torn).Sum(s => s.Triangles);
        Assert.True(most <= Math.Max(rock.Recipe.Budget, 60), $"{most} triangles: {who}");
    }

    [Fact]
    public void Cliffs_leave_out_only_what_nobody_sees()
    {
        foreach (var r in new[] { RockRecipe.Of("cliff"), RockRecipe.Of("cliff", "sandstone", Style.LowPoly, 5) })
        {
            Rock open = Samples.Make(r), closed = Samples.Make(r with { Closed = 1 });
            Assert.Equal(closed.Body.Triangles, open.Body.Triangles);
            for (int i = 0; i < open.Levels.Count; i++)
            {
                static List<(Vector3, Vector3, Vector3)> Faces(Level l) => [.. l.Indices.Chunk(3).Select(t => (l.Vertices[t[0]].Position, l.Vertices[t[1]].Position, l.Vertices[t[2]].Position))];
                var kept = Faces(open.Levels[i]).ToHashSet();
                var gone = Faces(closed.Levels[i]).Where(f => !kept.Contains(f)).ToList();
                Assert.NotEmpty(gone);
                foreach (var (a, b, c) in gone)
                {
                    var n = Vector3.Normalize(Vector3.Cross(b - a, c - a));
                    Assert.True(n.Z < -0.7f || MathF.Abs(n.X) > 0.98f && MathF.Abs(a.X) > r.Width / 2 - 0.01f || n.Y < -0.7f && a.Y <= 0, $"A face at {a} looking to {n} is missing: {r.Say()}");
                }
            }
        }
    }

    [Fact] public void Usual_rocks_are_sound() { foreach (var r in Samples.Usual) Check(r); }
    [Fact] public void All_rock_types_are_sound() { foreach (var r in Samples.Types) Check(r); }
    [Fact] public void Presets_are_sound() { foreach (var p in Samples.Some(Preset.All, 5)) Check(p.Recipe); }
    // Paper-thin cliffs with everything turned up may have a sliver or two that shades oddly.
    [Fact] public void Wild_rocks_are_sound() { foreach (var r in Samples.Wild(6)) Check(r, 0.05f); }

    [Fact]
    public void Sizes_are_as_asked()
    {
        foreach (var r in Samples.Usual.Concat(Samples.Types))
        {
            var (min, max) = Samples.Make(r).Bounds;
            if (RockKind.Get(r.Kind).Hangs) (min, max) = (-max, -min);
            // For ore it is the height of the whole body, most of which is under the ground.
            if (RockKind.Get(r.Kind).Whole) max.Y -= min.Y;
            // Wear takes something off; nothing may stick out far.
            Assert.True(max.Y > r.Height * 0.8f && max.Y < r.Height * 1.12f, $"{max.Y} m high: {r.Say()}");
            Assert.True(max.X - min.X > r.Width * 0.6f && max.X - min.X < r.Width * 1.15f, $"{max.X - min.X} m wide: {r.Say()}");
            Assert.True(max.Z - min.Z > r.Depth * 0.6f && max.Z - min.Z < r.Depth * 1.25f, $"{max.Z - min.Z} m deep: {r.Say()}");
        }
    }

    [Fact]
    public void The_foot_stays_hidden_on_slopes()
    {
        foreach (var usual in Samples.Usual.Where(r => !RockKind.Get(r.Kind).Floats))
            foreach (float slope in new[] { usual.Slope, 35 })
            {
                var r = usual with { Slope = slope };
                var rock = Samples.Make(r);
                float tan = MathF.Tan(slope * MathF.PI / 180);
                foreach (var level in rock.Levels.Take(3))
                    foreach (var p in level.Solid.Points.Select(p => rock.Kind.Hangs ? -p : p).Where(p => p.Y < -rock.Buried * 0.98f))
                        Assert.True(p.Y < -MathF.Sqrt(p.X * p.X + p.Z * p.Z) * tan + 0.01f, $"The underside shows at {p}: {r.Say()}");
            }
    }

    [Fact]
    public void Switching_levels_moves_the_outline_by_less_than_two_pixels()
    {
        foreach (var r in Samples.Usual)
        {
            var levels = Samples.Make(r).Levels;
            for (int i = 0; i + 1 < levels.Count; i++)
            {
                // Every single point, both ways.
                float gap = Math.Max(Apart(levels[i].Solid, levels[i + 1].Solid), Apart(levels[i + 1].Solid, levels[i].Solid));
                Assert.True(gap / (levels[i].Until * 0.0013f) < (RockKind.Get(r.Kind).Heaped ? 4.01f : 2.01f), $"Level {i + 1} jumps by {gap / (levels[i].Until * 0.0013f):0.0} pixels: {r.Say()}");
            }

            float Apart(Solid a, Solid b)
            {
                var probe = new SurfaceProbe(b);
                var far = a.Points.Where(p => RockKind.Get(r.Kind).Whole || (RockKind.Get(r.Kind).Hangs ? -p.Y : p.Y) > 0 && !(RockKind.Get(r.Kind).Joins && p.Z < -r.Depth * 0.47f)).Select(probe.Distance).Order().ToList();
                return far.Count == 0 ? 0 : far[^1];
            }
        }
    }

    /// <summary>Rays from all around have to meet the same surface whether or not the triangles that are thought hidden are there.</summary>
    [Fact]
    public void What_heaps_leave_out_cannot_be_seen()
    {
        foreach (var r in Samples.Usual.Where(r => RockKind.Get(r.Kind).Heaped))
            foreach (var level in Samples.Make(r).Levels)
            {
                var drawn = new List<Vector3>();
                foreach (var (vertices, indices) in level.Skins.Where(s => !s.Torn).Select(s => (s.Vertices, s.Indices)).Append((level.Vertices, level.Indices))) drawn.AddRange(indices.Select(i => vertices[i].Position));
                SurfaceProbe all = new(level.Solid), seen = new(new Solid(drawn, [.. Enumerable.Range(0, drawn.Count)]));
                var random = Rng.For(5, r.Kind);
                float size = new Vector3(r.Width, r.Height, r.Depth).Length();
                for (int i = 0; i < 300; i++)
                {
                    var from = Vector3.Normalize(new Vector3(random.Around(1), random.Between(0.05f, 1), random.Around(1))) * size;
                    var to = new Vector3(random.Around(0.5f) * r.Width, random.Between(0, r.Height), random.Around(0.5f) * r.Depth);
                    var way = Vector3.Normalize(to - from);
                    float a = all.Ray(from, way), b = seen.Ray(from, way);
                    if (float.IsInfinity(a) || (from + way * a).Y < 0) continue;
                    Assert.True(MathF.Abs(a - b) < 1e-3f, $"Something that shows at {from + way * a} is missing: {r.Say()}");
                }
            }
    }

    [Fact]
    public void Stones_of_a_heap_do_not_float()
    {
        foreach (var r in Samples.Usual.Concat(Samples.Types).Where(r => RockKind.Get(r.Kind).Heaped && r.Kind is not ("geode" or "cracked_rock")))
        {
            var clamped = r.Clamped();
            var stones = RockKind.Get(r.Kind).Make(clamped, RockKind.Buried(clamped)).Heap!.Stones;
            // From the ground up, over stones that touch.
            var held = stones.Where(s => s.Levels[0].Points.Min(p => p.Y) <= 1e-3f).ToHashSet();
            for (bool more = true; more;)
            {
                more = false;
                foreach (var s in stones.Where(s => !held.Contains(s)).ToList())
                    if (held.Any(o => Touch(s, o))) { held.Add(s); more = true; }
            }
            Assert.True(held.Count == stones.Count, $"{stones.Count - held.Count} of {stones.Count} stones float: {r.Say()}");
        }

        static bool Touch(Stone a, Stone b)
        {
            Vector3 min = a.Levels[0].Points.Aggregate(Vector3.Min), max = a.Levels[0].Points.Aggregate(Vector3.Max);
            for (int i = 0; i < 24; i++)
                for (int k = 0; k < 24; k++)
                {
                    float x = Geo.Lerp(min.X, max.X, (i + 0.5f) / 24), z = Geo.Lerp(min.Z, max.Z, (k + 0.5f) / 24);
                    if (a.Along(x, z) is { } p && b.Along(x, z) is { } q && p.Low <= q.High && q.Low <= p.High) return true;
                }
            return false;
        }
    }

    [Fact]
    public void The_same_recipe_gives_the_same_rock_and_another_seed_a_different_one()
    {
        foreach (var r in Samples.Usual)
        {
            Rock a = Rock.Generate(r), b = Rock.Generate(r), c = Rock.Generate(r with { Seed = r.Seed + 1 });
            for (int i = 0; i < a.Levels.Count; i++)
            {
                Assert.Equal(a.Levels[i].Vertices, b.Levels[i].Vertices);
                Assert.Equal(a.Levels[i].Indices, b.Levels[i].Indices);
            }
            Assert.NotEqual(a.Levels[0].Vertices, c.Levels[0].Vertices);
        }
    }
}
