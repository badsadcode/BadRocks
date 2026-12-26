using System.Numerics;
using System.Text.Json.Nodes;
using BadRocks.Core;

namespace BadRocks.Core.Tests;

/// <summary>Ore is dug free and taken apart, so everything about it is looked at from nearby and from all sides.</summary>
public class OreTests
{
    private static IEnumerable<RockRecipe> Deposits()
    {
        var presets = from p in Preset.All where RockKind.Get(p.Recipe.Kind).Mined from s in Samples.Styles select p.Recipe.With(s);
        var seeds = from seed in Enumerable.Range(20, 12) select RockRecipe.Of("ore_deposit", null, Samples.Styles[seed % 3], (ulong)seed);
        return Samples.Some(presets.Concat(seeds), 4).Append(RockRecipe.Of("ore_deposit") with { Moss = 0.8f, Width = 14, Depth = 10, Height = 7, Budget = 4000 });
    }

    private static (int, int, int) Spot(Vector3 p) => ((int)MathF.Round(p.X * 500), (int)MathF.Round(p.Y * 500), (int)MathF.Round(p.Z * 500));

    [Fact]
    public void Chunks_together_are_the_deposit_without_gaps_or_overlaps()
    {
        foreach (var r in Deposits())
        {
            var rock = Samples.Make(r);
            Assert.True(rock.Chunks.Count >= 5, r.Say());
            double all = rock.Chunks.Sum(c => c.Look.Solid.Volume()), whole = rock.Levels[0].Solid.Volume();
            Assert.True(Math.Abs(all - whole) < whole * 1e-3, $"{all} of {whole} m3: {r.Say()}");
            for (int i = 0; i < rock.Chunks.Count; i++)
            {
                var c = rock.Chunks[i];
                Assert.True(SurfaceTests.Broken(c.Look.Solid) is null, $"Chunk {i}: {SurfaceTests.Broken(c.Look.Solid)}: {r.Say()}");
                Assert.Equal(c.Look.Solid.Count, c.Look.Indices.Length / 3);
                Assert.All(c.Touches, t => Assert.Contains(i, rock.Chunks[t].Touches));
            }
            // Every face is either on the outside, exactly where the deposit has it, or lies on that of one neighbour that looks the other way.
            var open = Faces(rock.Levels[0].Solid, default).GroupBy(f => f).ToDictionary(g => g.Key, g => g.Count());
            var broken = new Dictionary<string, int>();
            foreach (var c in rock.Chunks)
                foreach (string f in Faces(c.Look.Solid, c.At))
                    if (open.TryGetValue(f, out int left) && left > 0) open[f]--; else broken[f] = broken.GetValueOrDefault(f) + 1;
            Assert.True(open.Values.All(n => n == 0), "Part of the surface belongs to no chunk: " + r.Say());
            foreach (var (f, n) in broken) Assert.True(broken.GetValueOrDefault(Turned(f)) == n, $"A broken face has no counterpart: {r.Say()}");
        }

        // Corners in a fixed order that keeps the direction a face looks in. Millimetres are lost where chunks count from their own middle.
        static IEnumerable<string> Faces(Solid s, Vector3 at)
        {
            for (int t = 0; t < s.Count; t++) yield return Key([.. Enumerable.Range(0, 3).Select(k => Number(s.Points[s.Triangles[t * 3 + k]] + at))]);
        }
        static string Key(int[] c) { int first = Array.IndexOf(c, c.Min()); return $"{c[first]} {c[(first + 1) % 3]} {c[(first + 2) % 3]}"; }
        static string Turned(string f) { int[] c = [.. f.Split(' ').Select(int.Parse)]; return Key([c[0], c[2], c[1]]); }
    }

    private static readonly List<Vector3> Corners = [];
    private static readonly Dictionary<(int, int, int), List<int>> Near = [];

    /// <summary>The same number for places less than a millimetre apart.</summary>
    private static int Number(Vector3 p)
    {
        var (x, y, z) = Spot(p);
        for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++)
            if (Near.TryGetValue((x + dx, y + dy, z + dz), out var list)) foreach (int i in list) if (Vector3.DistanceSquared(Corners[i], p) < 1e-6f) return i;
        if (!Near.TryGetValue((x, y, z), out var here)) Near[(x, y, z)] = here = [];
        here.Add(Corners.Count);
        Corners.Add(p);
        return Corners.Count - 1;
    }

    [Fact]
    public void Untouched_chunks_look_exactly_like_the_deposit()
    {
        foreach (var r in Deposits())
        {
            var rock = Samples.Make(r);
            foreach (string? skin in new[] { null, "vein", "moss" })
            {
                (Vertex[] V, int[] I) From(Level l) => skin is null ? (l.Vertices, l.Indices) : l.Skins.FirstOrDefault(s => s.Name == skin) is { } s ? (s.Vertices, s.Indices) : ([], []);
                var (vertices, indices) = From(rock.Levels[0]);
                var looks = rock.Chunks.SelectMany(c => { var (v, i) = From(c.Look); return i.Select(k => (v[k].Normal, v[k].Uv, v[k].Color)); }).ToHashSet();
                Assert.All(indices, i => Assert.Contains((vertices[i].Normal, vertices[i].Uv, vertices[i].Color), looks));
            }
        }
    }

    [Fact]
    public void Pieces_have_convex_bodies_of_their_own_and_turn_around_their_middle()
    {
        foreach (var r in Deposits())
        {
            var rock = Samples.Make(r);
            Assert.True(rock.Lumps.Count is >= 3 and <= 6, r.Say());
            foreach (var piece in rock.Chunks.Concat(rock.Lumps))
            {
                Assert.True(SurfaceTests.Broken(piece.Body) is null, r.Say());
                Assert.True(piece.Body.Count <= 64, r.Say());
                float size = piece.Look.Solid.Points.Max(p => p.Length()) * 2;
                for (int t = 0; t < piece.Body.Count; t++)
                {
                    var n = Vector3.Normalize(piece.Body.Cross(t));
                    float at = Vector3.Dot(piece.Body.Centre(t), n);
                    Assert.True(at > 0, "The middle is outside: " + r.Say());
                    Assert.True(piece.Body.Points.All(p => Vector3.Dot(p, n) < at + size * 1e-3f), "Not convex: " + r.Say());
                    Assert.True(piece.Look.Solid.Points.All(p => Vector3.Dot(p, n) < at + size * 0.06f), "Sticks out of its body: " + r.Say());
                }
                // Cracks make it a little less than convex, but a body must not cover much more than there is.
                Assert.True(piece.Body.Volume() < piece.Volume * 1.15f, $"{piece.Body.Volume()} around {piece.Volume}: {r.Say()}");
                Assert.InRange(piece.Ore, 0, 1);
            }
            Assert.True(rock.Lumps.All(l => l.Ore > 0.3f && l.Look.Solid.Points.Max(p => p.Length()) < 0.3f), r.Say());
        }
    }

    [Fact]
    public void Chunks_have_the_size_that_was_asked_for()
    {
        foreach (var p in Preset.All.Where(p => RockKind.Get(p.Recipe.Kind).Mined))
        {
            var sizes = Samples.Make(p.Recipe).Chunks.Select(c => MathF.Cbrt(c.Volume)).Order().ToList();
            Assert.True(sizes[sizes.Count / 2] > p.Recipe.Chunk * 0.7f && sizes[sizes.Count / 2] < p.Recipe.Chunk * 1.25f, $"{sizes[sizes.Count / 2]} m: {p.Recipe.Say()}");
            Assert.True(sizes[0] > p.Recipe.Chunk * 0.4f && sizes[^1] < p.Recipe.Chunk * 1.7f, $"{sizes[0]} to {sizes[^1]} m: {p.Recipe.Say()}");
        }
    }

    [Fact]
    public void As_much_shows_as_was_asked_for()
    {
        foreach (float showing in new[] { 0, 0.1f, 0.3f, 1 })
        {
            var r = RockRecipe.Of("ore_deposit") with { Showing = showing };
            var rock = Samples.Make(r);
            float top = rock.Levels[0].Solid.Points.Max(p => p.Y), low = rock.Levels[0].Solid.Points.Min(p => p.Y);
            Assert.Equal(r.Height, top - low, 0.01f);
            Assert.Equal(-rock.Buried, low, 0.01f);
            if (showing == 0) Assert.True(top < -0.2f); else Assert.Equal(showing * r.Height, top, 0.01f);
        }
    }

    [Fact]
    public void Files_tell_how_to_take_it_apart()
    {
        string folder = Path.Combine(AppContext.BaseDirectory, "files", Guid.NewGuid().ToString("N"));
        try
        {
            foreach (var style in Samples.Styles)
            {
                var r = RockRecipe.Of("ore_deposit", null, style);
                var rock = Samples.Make(r);
                Exporter.Save(rock, folder, new() { TextureSize = 512, Godot = style == Style.Stylized });
                var json = JsonNode.Parse(File.ReadAllText(Path.Combine(folder, r.FileName + ".rock.json")))!;
                Assert.Equal("copper", (string)json["deposit"]!["mineral"]!);
                Assert.Equal(rock.Buried, (float)json["deposit"]!["buried"]!, 0.001f);
                foreach (var (kind, pieces) in new[] { ("chunks", rock.Chunks), ("lumps", rock.Lumps) })
                {
                    var told = json[kind]!["pieces"]!.AsArray();
                    Assert.Equal(pieces.Count, told.Count);
                    var counts = FileTests.Check(Path.Combine(folder, (string)json[kind]!["model"]!));
                    var bodies = FileTests.Check(Path.Combine(folder, (string)json[kind]!["collision"]!));
                    var nodes = FileTests.Read(Path.Combine(folder, (string)json[kind]!["model"]!)).Json["nodes"]!.AsArray();
                    for (int i = 0; i < pieces.Count; i++)
                    {
                        // With Godot bodies, each mesh is followed by its body.
                        Assert.Equal((int)told[i]!["triangles"]!, counts[style == Style.Stylized ? i * 2 : i]);
                        Assert.Equal(pieces[i].Body.Count, bodies[i]);
                        var node = nodes.Single(n => (string)n!["name"]! == (string)told[i]!["node"]!)!;
                        for (int k = 0; k < 3; k++) Assert.Equal((float)told[i]!["at"]![k]!, node["translation"] is { } at ? (float)at[k]! : 0, 0.001f);
                    }
                }
            }
        }
        finally { Directory.Delete(folder, true); }
    }
}
