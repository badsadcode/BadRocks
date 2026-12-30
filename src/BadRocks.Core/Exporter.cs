using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace BadRocks.Core;

public sealed record ExportOptions
{
    /// <summary>The coarser models for the distance.</summary>
    public bool Levels { get; init; } = true;
    public bool Collision { get; init; } = true;
    /// <summary>Puts the collision into the closest model too, under a name that Godot turns into a static body.</summary>
    public bool Godot { get; init; }
    /// <summary>Copies the textures into every GLB file, instead of one set of PNG files beside them for all rocks of a type.</summary>
    public bool TexturesInside { get; init; }
    /// <summary>512, 1024 or 2048 pixels.</summary>
    public int TextureSize { get; init; } = 1024;
}

/// <summary>Writes GLB files. docs/format.md describes what is in them.</summary>
public static class Exporter
{
    public static List<string> Save(RockRecipe recipe, string folder, ExportOptions? options = null) => Save(Rock.Generate(recipe), folder, options);

    /// <summary>One rock as GLB files and a JSON file with its recipe. Returns the paths.</summary>
    public static List<string> Save(Rock rock, string folder, ExportOptions? options = null)
    {
        options ??= new();
        if (options.TextureSize is not (512 or 1024 or 2048)) throw new ArgumentException("Textures can have 512, 1024 or 2048 pixels.");
        Directory.CreateDirectory(folder);
        var files = new List<string>();
        var r = rock.Recipe;
        string name = r.FileName;
        var texture = RockTexture.For(r, options.TextureSize);
        string[] kinds = ["color", "normal", "surface"];
        string shared = $"badrocks_{RockTexture.NameFor(r)}_{r.Style.ToString().ToLowerInvariant()}";
        byte[][] pictures = Pictures(texture, shared);
        // Moss, snow, veins and crystals have pictures that all rocks of a style share.
        var skins = rock.Levels.Concat(rock.Chunks.Concat(rock.Lumps).Select(p => p.Look)).SelectMany(l => l.Skins).Select(s => s.Name).Distinct().ToDictionary(s => s, s => Pictures(RockTexture.For(s, r.Style, options.TextureSize), SkinName(s)));
        string SkinName(string skin) => $"badrocks_{skin}_{r.Style.ToString().ToLowerInvariant()}";

        var levels = new JsonArray();
        for (int level = 0; level < (options.Levels ? rock.Levels.Count : 1); level++)
        {
            var glb = new Glb();
            var from = rock.Levels[level];
            int root = glb.Node(NodeName(name), null, Looks(glb, [])(name, from), extras: level == 0 ? new JsonObject { ["rock"] = About(rock) } : null);
            if (options is { Godot: true, Collision: true } && level == 0) glb.Node("body" + (rock.Convex ? "-convcolonly" : "-colonly"), root, Body(glb, rock.Body));
            string file = level == 0 ? name + ".glb" : $"{name}_lod{level}.glb";
            Write(file, glb.Build());
            levels.Add(new JsonObject { ["model"] = file, ["triangles"] = from.Triangles, ["skins"] = Skins(from), ["error"] = Short(from.Error), ["until"] = Short(from.Until) });
        }
        if (options.Collision)
        {
            var glb = new Glb();
            glb.Node(NodeName(name), null, Body(glb, rock.Body));
            Write(name + "_collision.glb", glb.Build());
        }
        var json = new JsonObject
        {
            ["format"] = RockRecipe.Format, ["rock"] = About(rock), ["levels"] = levels,
            ["bounds"] = new JsonObject { ["min"] = Numbers(rock.Bounds.Min), ["max"] = Numbers(rock.Bounds.Max) },
            ["recipe"] = r.ToNode(),
        };
        if (options.Collision) json["collision"] = new JsonObject { ["model"] = name + "_collision.glb", ["shape"] = rock.Convex ? "convex" : "surface", ["triangles"] = rock.Body.Count };
        if (rock.Kind.Mined)
        {
            json["deposit"] = new JsonObject { ["mineral"] = r.Mineral, ["height"] = Short(r.Height), ["showing"] = Short(r.Showing), ["buried"] = Short(rock.Buried) };
            json["chunks"] = Pieces("chunk", rock.Chunks);
            json["lumps"] = Pieces("lump", rock.Lumps);
        }
        if (Light(rock) is { } light) json["glow"] = light;
        if (rock.Kind.Hangs) json["hangs"] = true;
        if (rock.Kind.Floats) json["floats"] = true;
        if (rock.Kind.Joins) json["ends"] = new JsonArray(End(-1), End(1));
        Write(name + ".rock.json", Encoding.UTF8.GetBytes(json.ToJsonString(new JsonSerializerOptions { WriteIndented = true })));
        return files;

        // Makes meshes for one file. All of them share its materials.
        Func<string, Level, int> Looks(Glb glb, Dictionary<string, int> known)
        {
            return (called, from) =>
            {
                float gloss = Gloss(r.Wet);
                string material = (texture is null ? "badrocks_lowpoly" : shared) + (gloss < 1 ? $"_wet{MathF.Round((1 - gloss) * 100)}" : "");
                return glb.Mesh(called, [(from.Vertices, from.Indices, Material(material, pictures, shared, 0.9f * gloss, gloss, false)),
                    .. from.Skins.Select(s => (s.Vertices, s.Indices, (int?)Material(SkinName(s.Name) + (s.Glows ? Lit() : ""), skins[s.Name], SkinName(s.Name), s.Torn ? 0.6f : 0.2f, 1, s.Torn, s.Glows ? GlowOf(r) : default)))]);
            };

            int Material(string called, byte[][] all, string of, float plain, float gloss, bool torn, Vector3 glow = default)
            {
                if (known.TryGetValue(called, out int id)) return id;
                int[] ids = [.. all.Select((p, i) => glb.Texture(of + "_" + kinds[i], options.TexturesInside ? p : null, options.TexturesInside ? null : $"{of}_{kinds[i]}.png"))];
                return known[called] = ids.Length == 0 ? glb.PlainMaterial(called, plain, glow) : glb.Material(called, ids[0], ids[1], ids[2], gloss, torn, glow);
            }

            // The colour of the light belongs to the material, so each mineral that shines needs one of its own.
            string Lit() => GlowOf(r) == default ? "" : $"_{r.Mineral}_glow{MathF.Round(Steps(r.Glow) * 100)}";
        }

        // Chunks or lumps: one file with a node for each, and one with their bodies under the same names.
        JsonObject Pieces(string called, IReadOnlyList<Piece> pieces)
        {
            Glb looks = new(), bodies = new();
            var look = Looks(looks, []);
            var list = new JsonArray();
            for (int i = 0; i < pieces.Count; i++)
            {
                var p = pieces[i];
                string id = $"{called}_{i:00}";
                // Lumps lie side by side in their file.
                var at = called == "lump" ? new Vector3((i - (pieces.Count - 1) / 2f) * 0.5f, 0, 0) : p.At;
                int node = looks.Node(id, null, look(id, p.Look), at);
                if (options is { Godot: true, Collision: true }) looks.Node("body-convcolonly", node, Body(looks, p.Body));
                bodies.Node(id, null, Body(bodies, p.Body), at);
                var told = new JsonObject { ["node"] = id, ["at"] = Numbers(at), ["volume"] = Short(p.Volume), ["ore"] = Short(p.Ore), ["triangles"] = p.Look.Triangles };
                if (called == "chunk") told["touches"] = new JsonArray([.. p.Touches.Select(t => (JsonNode)t)]);
                list.Add(told);
            }
            var about = new JsonObject { ["model"] = $"{name}_{called}s.glb", ["triangles"] = pieces.Sum(p => p.Look.Triangles) };
            Write($"{name}_{called}s.glb", looks.Build());
            if (options.Collision) { about["collision"] = $"{name}_{called}s_collision.glb"; Write($"{name}_{called}s_collision.glb", bodies.Build()); }
            about["pieces"] = list;
            return about;
        }

        static JsonObject Skins(Level of) => new([.. of.Skins.Select(s => KeyValuePair.Create(s.Name, (JsonNode?)s.Triangles))]);

        byte[][] Pictures(RockTexture? of, string called)
        {
            byte[][] all = of is null ? [] : [of.Color.ToPng(), of.Normal.ToPng(), of.Surface.ToPng()];
            if (!options.TexturesInside) for (int i = 0; i < all.Length; i++) Write($"{called}_{kinds[i]}.png", all[i]);
            return all;
        }

        void Write(string file, byte[] bytes) { string path = Path.Combine(folder, file); File.WriteAllBytes(path, bytes); files.Add(path); }

        // Where the next piece goes: its own end to this place, turned by this much.
        JsonObject End(int side) { var (at, turn) = Dresser.EndOf(r, side); return new() { ["at"] = Numbers(at), ["turn"] = Short(turn) }; }
    }

    /// <summary>Wet rocks shine in four steps, so that many can share a material.</summary>
    public static float Gloss(float wet) => 1 - MathF.Round(Math.Clamp(wet, 0, 1) * 4) / 4 * 0.6f;

    private static float Steps(float glow) => MathF.Ceiling(Math.Clamp(glow, 0, 1) * 5 - 1e-3f) / 5;

    /// <summary>The light that the mineral of a rock gives off, linear. It can be brighter than 1.</summary>
    public static Vector3 GlowOf(RockRecipe r) => RockKind.Get(r.Kind).HasMineral(r) ? Geo.Linear(Mineral.Get(r.Mineral).Glow) * Steps(r.Glow) * 2 : default;

    /// <summary>For a lamp that a game puts there: the middle of all that shines, and its colour.</summary>
    private static JsonObject? Light(Rock rock)
    {
        var glow = GlowOf(rock.Recipe);
        if (glow == default) return null;
        Vector3 sum = default;
        float all = 0;
        foreach (var s in rock.Levels[0].Skins.Where(s => s.Glows))
            for (int i = 0; i < s.Indices.Length; i += 3)
            {
                Vector3 a = s.Vertices[s.Indices[i]].Position, b = s.Vertices[s.Indices[i + 1]].Position, c = s.Vertices[s.Indices[i + 2]].Position;
                float area = Vector3.Cross(b - a, c - a).Length() / 2;
                (sum, all) = (sum + (a + b + c) / 3 * area, all + area);
            }
        if (all <= 0) return null;
        var color = glow / MathF.Max(glow.X, MathF.Max(glow.Y, glow.Z));
        return new() { ["mineral"] = rock.Recipe.Mineral, ["color"] = Numbers(color), ["strength"] = Short(Steps(rock.Recipe.Glow) * 2), ["at"] = Numbers(sum / all), ["area"] = Short(all) };
    }

    private static JsonObject About(Rock rock) => new() { ["kind"] = rock.Recipe.Kind, ["type"] = rock.Recipe.Rock, ["style"] = rock.Recipe.Style.ToString().ToLowerInvariant(), ["buried"] = Short(rock.Buried), ["fitsSlope"] = Short(rock.Recipe.Slope) };

    private static int Body(Glb glb, Solid body) => glb.Mesh("body", ([.. body.Points.Select(p => new Vertex(p, Vector3.UnitY, default, 0))], [.. body.Triangles], null));

    private static float Short(float v) => MathF.Round(v, 4);
    private static JsonArray Numbers(Vector3 v) => new(Short(v.X), Short(v.Y), Short(v.Z));

    /// <summary>Godot takes the end of some names as an order: a wagon_wheel would become the wheel of a vehicle.</summary>
    internal static string NodeName(string id) => Orders.Contains(id[(id.LastIndexOfAny(['_', '-', '$']) + 1)..]) && id.Contains('_') ? id + "_rock" : id;

    private static readonly HashSet<string> Orders = ["wheel", "vehicle", "col", "colonly", "convcol", "convcolonly", "rigid", "navmesh", "occ", "occonly", "noimp", "loop", "cycle"];
}
