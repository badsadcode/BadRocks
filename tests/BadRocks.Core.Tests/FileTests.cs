using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using BadRocks.Core;

namespace BadRocks.Core.Tests;

public class FileTests : IDisposable
{
    // Beside the test program, not in the temporary folder of Windows.
    private readonly string _folder = Path.Combine(AppContext.BaseDirectory, "files", Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); }

    internal static (JsonNode Json, byte[] Data) Read(string path)
    {
        byte[] b = File.ReadAllBytes(path);
        uint At(int i) => BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(i));
        Assert.Equal(0x46546C67u, At(0));
        Assert.Equal(2u, At(4));
        Assert.Equal((uint)b.Length, At(8));
        int length = (int)At(12);
        Assert.Equal(0x4E4F534Au, At(16));
        Assert.Equal(0, length % 4);
        int size = (int)At(20 + length);
        Assert.Equal(0x004E4942u, At(24 + length));
        Assert.Equal(b.Length, 28 + length + size);
        return (JsonNode.Parse(b.AsSpan(20, length))!, b[(28 + length)..]);
    }

    /// <summary>Checks everything a loader relies on and returns the number of triangles of each mesh.</summary>
    internal static List<int> Check(string path)
    {
        var (json, data) = Read(path);
        Assert.Equal(data.Length, (int)json["buffers"]![0]!["byteLength"]!);
        var triangles = new List<int>();
        foreach (var mesh in json["meshes"]!.AsArray())
        {
            int sum = 0;
            foreach (var part in mesh!["primitives"]!.AsArray().Select(p => p!))
            {
            var (count, _) = Accessor(part["indices"]!);
            int n = Accessor(part["attributes"]!["POSITION"]!).Count;
            foreach (var (_, a) in part["attributes"]!.AsObject()) Assert.Equal(n, Accessor(a!).Count);
            var (_, start) = Accessor(part["indices"]!);
            Assert.Equal(5123, (int)json["accessors"]![(int)part["indices"]!]!["componentType"]!);
            for (int i = 0; i < count; i++) Assert.True(BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(start + i * 2)) < n);
            sum += count / 3;
            }
            triangles.Add(sum);
        }
        return triangles;

        (int Count, int Start) Accessor(JsonNode id)
        {
            var a = json["accessors"]![(int)id]!;
            var view = json["bufferViews"]![(int)a["bufferView"]!]!;
            int parts = (string)a["type"]! switch { "SCALAR" => 1, "VEC2" => 2, "VEC3" => 3, _ => 4 }, bytes = (int)a["componentType"]! switch { 5121 => 1, 5123 => 2, _ => 4 }, count = (int)a["count"]!, start = (int?)view["byteOffset"] ?? 0;
            Assert.Equal(0, start % 4);
            Assert.True(count * parts * bytes <= (int)view["byteLength"]! && start + (int)view["byteLength"]! <= data.Length);
            return (count, start);
        }
    }

    [Fact]
    public void Files_are_complete_and_agree_with_each_other()
    {
        foreach (var r in Samples.Usual)
        {
            var rock = Samples.Make(r);
            var files = Exporter.Save(rock, _folder, new() { TextureSize = 512, Godot = true });
            string name = r.FileName;
            var json = JsonNode.Parse(File.ReadAllText(Path.Combine(_folder, name + ".rock.json")))!;
            var levels = json["levels"]!.AsArray();
            Assert.Equal(rock.Levels.Count, levels.Count);
            for (int i = 0; i < levels.Count; i++) Assert.Equal((int)levels[i]!["triangles"]!, Check(Path.Combine(_folder, (string)levels[i]!["model"]!))[0]);
            Assert.Equal(rock.Body.Count, Check(Path.Combine(_folder, name + "_collision.glb"))[0]);
            var (model, _) = Read(Path.Combine(_folder, name + ".glb"));
            Assert.Equal(rock.Convex ? "body-convcolonly" : "body-colonly", (string)model["nodes"]![1]!["name"]!);
            Assert.Equal(rock.Levels[0].Skins.Any(s => s.Torn) && r.Style != Style.LowPoly, model["materials"]!.AsArray().Any(m => (string?)m!["alphaMode"] == "MASK"));
            if (r.Style == Style.LowPoly) Assert.Null(model["images"]);
            else foreach (var image in model["images"]!.AsArray()) Assert.Contains(files, f => Path.GetFileName(f) == (string)image!["uri"]!);
            Assert.Equal(rock.Kind.Joins, json["ends"] is not null);
            // What was exported can be opened again.
            Assert.Equal(rock.Recipe, RockRecipe.FromJson(File.ReadAllText(Path.Combine(_folder, name + ".rock.json"))));
        }
    }

    [Fact]
    public void Two_exports_are_equal_byte_by_byte_even_with_decimal_commas()
    {
        var r = RockRecipe.Of("boulder") with { Moss = 0.35f };
        var a = Exporter.Save(r, Path.Combine(_folder, "a"), new() { TexturesInside = true, TextureSize = 512 });
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new("pl-PL");
            var b = Exporter.Save(r, Path.Combine(_folder, "b"), new() { TexturesInside = true, TextureSize = 512 });
            Assert.Equal(a.Select(Path.GetFileName), b.Select(Path.GetFileName));
            foreach (var (x, y) in a.Zip(b)) Assert.Equal(File.ReadAllBytes(x), File.ReadAllBytes(y));
        }
        finally { CultureInfo.CurrentCulture = before; }
        Assert.DoesNotContain(a, f => f.EndsWith(".png"));
        Assert.All(Read(a[0]).Json["images"]!.AsArray(), i => Assert.NotNull(i!["bufferView"]));
    }

    [Fact]
    public void Recipes_survive_saving_and_nonsense_is_refused()
    {
        foreach (var r in Samples.Wild(6)) Assert.Equal(r, RockRecipe.FromJson(r.ToJson()));
        Assert.Throws<FormatException>(() => RockRecipe.FromJson("not json"));
        Assert.Throws<FormatException>(() => RockRecipe.FromJson("""{ "kind": "boulder", "mos": 1 }"""));
        Assert.Throws<ArgumentException>(() => RockRecipe.FromJson("""{ "kind": "potato" }"""));
        Assert.Throws<ArgumentException>(() => RockRecipe.FromJson("""{ "kind": "geode", "mineral": "cheese" }"""));
        Assert.Equal(1, RockRecipe.FromJson("""{ "kind": "boulder", "moss": 70 }""").Moss);
        Assert.Equal(0.05f, (RockRecipe.Of("boulder") with { Width = float.NaN }).Clamped().Width);
        Assert.Equal("a_b", (RockRecipe.Of("boulder") with { Name = "../A b" }).FileName);
    }

    [Fact]
    public void Textures_repeat_without_a_seam_and_are_equally_bright()
    {
        foreach (var style in new[] { Style.Realistic, Style.Stylized })
            foreach (string t in RockType.All.Select(t => t.Id).Concat(["moss", "snow", "vein", "crystal", "gravel", "granite_rolled", "slate_rolled"]))
            {
                var x = RockTexture.For(t, style, 512)!.Color;
                int n = x.Width;
                double seam = 0, inside = 0, sum = 0;
                for (int i = 0; i < n; i++)
                {
                    seam += Step(0, i, n - 1, i) + Step(i, 0, i, n - 1);
                    for (int j = 1; j < 9; j++) inside += (Step(j * 50, i, j * 50 - 1, i) + Step(i, j * 50, i, j * 50 - 1)) / 8;
                    for (int j = 0; j < n; j++) { var c = At(i, j); sum += (Light(c.X) + Light(c.Y) + Light(c.Z)) / 3; }
                }
                Assert.True(seam < inside * 1.6 + 1, $"{t}, {style}: a seam shows ({seam:0.0} against {inside:0.0})");
                Assert.InRange(sum / n / n, RockTexture.Mean - 0.03, RockTexture.Mean + 0.03);

                double Step(int ax, int ay, int bx, int by) => Vector3.Distance(At(ax, ay), At(bx, by));
                Vector3 At(int px, int py) { int k = (py * n + px) * 4; return new Vector3(x.Pixels[k], x.Pixels[k + 1], x.Pixels[k + 2]) / 255; }
                static double Light(float v) => v <= 0.04045f ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
            }
    }

    [Fact]
    public void Every_setting_does_something()
    {
        foreach (var kind in Samples.Some(RockKind.All, 9))
        {
            var r = RockRecipe.Of(kind.Id) with { Moss = 0.3f, Fractures = 0.6f, Layers = 0.4f, Chips = 0.5f, Rounding = 0.4f, Pits = 0.4f, Tide = 0, Tilt = 10 };
            var usual = Samples.Make(r);
            foreach (var p in RockParameters.Numbers.Where(p => p.Applies(r) && p.Key != "wet"))
            {
                float v = p.Get(r), other = p.Key == "tide" ? r.Height * 0.4f : p.Key == "family" ? 2 : p.Key == "slope" ? p.Max : p.Key == "budget" ? v / 2 : p.Key == "closed" ? 1 - v : v > (p.Min + Math.Min(p.Max, v * 3 + 0.01f)) / 2 ? Geo.Lerp(p.Min, v, 0.5f) : Math.Min(p.Max, v * 1.6f + 0.2f);
                // Light is in the material, not in the points.
                Assert.False(Exporter.GlowOf(r) == Exporter.GlowOf(p.With(r, other)) && All(usual).SequenceEqual(All(Rock.Generate(p.With(r, other)))), $"{kind.Id}: {p.Key} from {v} to {other} changes nothing");
            }
        }
        Assert.True(Exporter.Gloss(1) < Exporter.Gloss(0));
        static IEnumerable<Vertex> All(Rock rock) => rock.Levels[0].Vertices.Concat(rock.Levels[0].Skins.SelectMany(s => s.Vertices));
    }
}
