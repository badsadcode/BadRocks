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
        var skins = rock.Levels.SelectMany(l => l.Skins).Select(s => s.Name).Distinct().ToDictionary(s => s, s => Pictures(RockTexture.For(s, r.Style, options.TextureSize), SkinName(s)));
        string SkinName(string skin) => $"badrocks_{skin}_{r.Style.ToString().ToLowerInvariant()}";

        var levels = new JsonArray();
        for (int level = 0; level < (options.Levels ? rock.Levels.Count : 1); level++)
        {
            var glb = new Glb();
            int[] ids = Textures(pictures, shared);
            float gloss = Gloss(r.Wet);
            string material = (texture is null ? "badrocks_lowpoly" : shared) + (gloss < 1 ? $"_wet{MathF.Round((1 - gloss) * 100)}" : "");
            int surface = texture is null ? glb.PlainMaterial(material, 0.9f * gloss) : glb.Material(material, ids[0], ids[1], ids[2], gloss);
            var from = rock.Levels[level];
            (Vertex[], int[], int?)[] parts = [(from.Vertices, from.Indices, surface)];
            foreach (var skin in from.Skins)
            {
                string called = SkinName(skin.Name);
                int[] own = Textures(skins[skin.Name], called);
                parts = [.. parts, (skin.Vertices, skin.Indices, own.Length == 0 ? glb.PlainMaterial(called, skin.Torn ? 0.6f : 0.2f) : glb.Material(called, own[0], own[1], own[2], 1, skin.Torn))];
            }
            int root = glb.Node(NodeName(name), null, glb.Mesh(name, parts), extras: level == 0 ? new JsonObject { ["rock"] = About(rock) } : null);
            if (options is { Godot: true, Collision: true } && level == 0) glb.Node("body" + (rock.Convex ? "-convcolonly" : "-colonly"), root, Body(glb, rock));
            string file = level == 0 ? name + ".glb" : $"{name}_lod{level}.glb";
            Write(file, glb.Build());
            levels.Add(new JsonObject { ["model"] = file, ["triangles"] = from.Triangles, ["skins"] = new JsonObject([.. from.Skins.Select(s => KeyValuePair.Create(s.Name, (JsonNode?)s.Triangles))]), ["error"] = Short(from.Error), ["until"] = Short(from.Until) });

            int[] Textures(byte[][] all, string of) => [.. all.Select((p, i) => glb.Texture(of + "_" + kinds[i], options.TexturesInside ? p : null, options.TexturesInside ? null : $"{of}_{kinds[i]}.png"))];
        }
        if (options.Collision)
        {
            var glb = new Glb();
            glb.Node(NodeName(name), null, Body(glb, rock));
            Write(name + "_collision.glb", glb.Build());
        }
        var json = new JsonObject
        {
            ["format"] = RockRecipe.Format, ["rock"] = About(rock), ["levels"] = levels,
            ["bounds"] = new JsonObject { ["min"] = Numbers(rock.Bounds.Min), ["max"] = Numbers(rock.Bounds.Max) },
            ["recipe"] = r.ToNode(),
        };
        if (options.Collision) json["collision"] = new JsonObject { ["model"] = name + "_collision.glb", ["shape"] = rock.Convex ? "convex" : "surface", ["triangles"] = rock.Body.Count };
        if (rock.Kind.Hangs) json["hangs"] = true;
        if (rock.Kind.Joins) json["ends"] = new JsonArray(End(-1), End(1));
        Write(name + ".rock.json", Encoding.UTF8.GetBytes(json.ToJsonString(new JsonSerializerOptions { WriteIndented = true })));
        return files;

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

    private static JsonObject About(Rock rock) => new() { ["kind"] = rock.Recipe.Kind, ["type"] = rock.Recipe.Rock, ["style"] = rock.Recipe.Style.ToString().ToLowerInvariant(), ["buried"] = Short(rock.Buried), ["fitsSlope"] = Short(rock.Recipe.Slope) };

    private static int Body(Glb glb, Rock rock) => glb.Mesh("body", ([.. rock.Body.Points.Select(p => new Vertex(p, Vector3.UnitY, default, 0))], [.. rock.Body.Triangles], null));

    private static float Short(float v) => MathF.Round(v, 4);
    private static JsonArray Numbers(Vector3 v) => new(Short(v.X), Short(v.Y), Short(v.Z));

    /// <summary>Godot takes the end of some names as an order: a wagon_wheel would become the wheel of a vehicle.</summary>
    internal static string NodeName(string id) => Orders.Contains(id[(id.LastIndexOfAny(['_', '-', '$']) + 1)..]) && id.Contains('_') ? id + "_rock" : id;

    private static readonly HashSet<string> Orders = ["wheel", "vehicle", "col", "colonly", "convcol", "convcolonly", "rigid", "navmesh", "occ", "occonly", "noimp", "loop", "cycle"];
}
