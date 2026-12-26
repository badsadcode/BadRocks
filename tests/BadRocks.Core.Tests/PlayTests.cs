using System.Numerics;
using BadRocks.Core;

namespace BadRocks.Core.Tests;

/// <summary>What matters to somebody walking around: ways through, ground to stand on, pieces that meet.</summary>
public class PlayTests
{
    private const float Wide = 0.4f, Tall = 1.8f;

    [Fact]
    public void A_person_can_walk_through_every_arch()
    {
        var recipes = from s in Samples.Styles from t in RockType.All from seed in new ulong[] { 1, 2, 3 } select RockRecipe.Of("arch", t.Id, s, seed);
        var bridges = from s in Samples.Styles from t in RockType.All select RockRecipe.Of("natural_bridge", t.Id, s, 4);
        foreach (var r in Samples.Some(recipes.Concat(bridges), 7).Append(Preset.All.First(p => p.Id == "sea_arch").Recipe))
        {
            var rock = Samples.Make(r);
            Assert.False(rock.Convex);
            var probe = new SurfaceProbe(rock.Body);
            bool through = Enumerable.Range(-20, 41).Any(i => Free(i * 0.1f));
            Assert.True(through, "No way through: " + r.Say());

            bool Free(float x)
            {
                if (float.IsInfinity(probe.Ray(new(x, 1, 0), Vector3.UnitY))) return false; // beside the arch, not under it
                for (float z = -r.Depth; z <= r.Depth; z += 0.2f)
                    for (float y = Wide + 0.05f; y <= Tall - Wide; y += 0.25f)
                        if (probe.Distance(new(x, y, z)) < Wide) return false;
                return true;
            }
        }
    }

    [Fact]
    public void A_person_can_walk_into_caves_and_dolmens()
    {
        foreach (var r in from k in new[] { "sea_cave", "dolmen" } from s in Samples.Styles from seed in new ulong[] { 1, 2, 3, 4, 5 } select RockRecipe.Of(k, null, s, seed))
        {
            var probe = new SurfaceProbe(Samples.Make(r).Body);
            Assert.True(Enumerable.Range(-20, 41).Any(i => In(i * 0.1f)), "No way in: " + r.Say());

            bool In(float x)
            {
                // To the middle and a little farther, with a roof there.
                if (float.IsInfinity(probe.Ray(new(x, 1, 0), Vector3.UnitY))) return false;
                for (float z = -r.Depth * 0.08f; z <= r.Depth; z += 0.2f)
                    for (float y = Wide + 0.1f; y <= Tall - Wide; y += 0.25f)
                        if (probe.Distance(new(x, y, z)) < Wide * 0.95f) return false;
                return true;
            }
        }
    }

    [Fact]
    public void Cliffs_have_ground_to_walk_on()
    {
        foreach (var s in Samples.Styles)
            foreach (var t in Samples.Some(RockType.All, 4))
            {
                var r = RockRecipe.Of("cliff", t.Id, s, 3);
                var rock = Samples.Make(r);
                var probe = new SurfaceProbe(rock.Body);
                int steep = 0, all = 0;
                // The back of the top, where gullies in the front do not reach.
                for (float x = -r.Width * 0.45f; x < r.Width * 0.45f; x += 0.3f)
                    for (float z = -r.Depth * 0.45f; z < -r.Depth * 0.16f; z += 0.3f)
                    {
                        float H(float dx, float dz) => r.Height * 2 - probe.Ray(new(x + dx, r.Height * 2, z + dz), -Vector3.UnitY);
                        float h = H(0, 0);
                        Assert.True(h > r.Height * 0.85f && h < r.Height * 1.05f, $"{h} m high at {x}, {z}: {r.Say()}");
                        all++;
                        if (MathF.Abs(H(0.2f, 0) - h) > 0.17f || MathF.Abs(H(0, 0.2f) - h) > 0.17f) steep++;
                    }
                Assert.True(steep < all * 0.05f, $"{steep} of {all} places are too steep: {r.Say()}");
            }
    }

    private sealed record Joint(Vector3 At, Vector3 Normal, uint Color, Vector2 Uv);

    /// <summary>The outline of one end as the next piece sees it, whatever the corner.</summary>
    private static List<Joint> End(RockRecipe r, Level level, int side)
    {
        var (at, turn) = Dresser.EndOf(r, side);
        var back = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -turn * MathF.PI / 180);
        return [.. from v in level.Vertices
                   let p = Vector3.Transform(v.Position - at, back)
                   let n = Vector3.Transform(v.Normal, back)
                   where MathF.Abs(p.X) < 1e-3f && MathF.Abs(n.X) < 0.99f && n.Z > -0.9f // the back is mostly left out
                   orderby MathF.Round(p.Y, 2), MathF.Round(p.Z, 2), MathF.Round(n.Y, 1), MathF.Round(n.Z, 1), MathF.Round(v.Uv.Y, 2)
                   select new Joint(p with { X = 0 }, n, v.Color, new(v.Uv.X - MathF.Round(v.Uv.X), v.Uv.Y))];
    }

    [Fact]
    public void Cliff_pieces_of_one_family_meet_without_a_gap_or_a_line()
    {
        foreach (var style in new[] { Style.Realistic, Style.Stylized })
            foreach (var type in Samples.Some(RockType.All, 4))
            {
                var usual = RockRecipe.Of("cliff", type.Id, style) with { Family = 4 };
                RockRecipe[] pieces = [usual, usual with { Seed = 9, Width = 5 }, usual with { Seed = 10, Bend = 45 }, usual with { Seed = 11, Bend = -60, Width = 11, Budget = 2400 },
                    RockRecipe.Of("cliff_window", type.Id, style, 12) with { Family = 4 }, RockRecipe.Of("sea_cave", type.Id, style, 13) with { Family = 4 }];
                var first = End(pieces[0], Samples.Make(pieces[0]).Levels[0], 1).Where(j => j.At.Y > -0.3f).ToList();
                Assert.True(first.Count >= 4);
                foreach (var r in pieces)
                    foreach (var level in Samples.Make(r).Levels)
                        foreach (int side in new[] { -1, 1 })
                        {
                            var end = End(r, level, side).Where(j => j.At.Y > -0.3f).ToList();
                            // The same points, each with a normal and a colour that the first piece has there too.
                            string a = string.Join(", ", first.Select(j => Spot(j.At)).Distinct().Order()), b = string.Join(", ", end.Select(j => Spot(j.At)).Distinct().Order());
                            Assert.True(a == b, $"{a} | {b} | side {side}, {level.Triangles} triangles, {r.Say()}");
                            foreach (var j in end)
                                Assert.True(first.Any(o => Vector3.Distance(o.At, j.At) < 2e-3f && Vector3.Distance(o.Normal, j.Normal) < 0.01f && Near(o.Color, j.Color)), $"Side {side} differs at {j}: {r.Say()}");
                        }
            }

        static string Spot(Vector3 p) => FormattableString.Invariant($"{p.Y + 100:000.00} {p.Z + 100:000.00}");
        static bool Near(uint a, uint b) => Enumerable.Range(0, 4).All(i => Math.Abs((int)(a >> i * 8 & 255) - (int)(b >> i * 8 & 255)) <= 6);
    }

    [Fact]
    public void Loose_rocks_have_one_small_convex_body_around_them()
    {
        foreach (var r in Samples.Usual.Where(r => RockKind.Get(r.Kind).Collision == Collision.Convex))
        {
            var rock = Samples.Make(r);
            var body = rock.Body;
            Assert.True(rock.Convex && body.Count <= 64, r.Say());
            float size = Vector3.Distance(rock.Bounds.Min, rock.Bounds.Max);
            for (int t = 0; t < body.Count; t++)
            {
                var n = Vector3.Normalize(body.Cross(t));
                var at = body.Centre(t);
                foreach (var p in body.Points) Assert.True(Vector3.Dot(p - at, n) < size * 1e-3f, "Not convex: " + r.Say());
                foreach (var p in rock.Levels[0].Solid.Points) Assert.True(Vector3.Dot(p - at, n) < size * 0.05f, "Sticks out of its body: " + r.Say());
            }
        }
    }
}
