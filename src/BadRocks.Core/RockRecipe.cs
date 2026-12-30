using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace BadRocks.Core;

public enum Style
{
    /// <summary>Bold shapes, bright edges, painted textures.</summary>
    Stylized,
    /// <summary>Fine shapes, grain and cracks.</summary>
    Realistic,
    /// <summary>Flat faces in one colour each. No textures at all.</summary>
    LowPoly,
}

/// <summary>Everything that decides what a rock looks like. The same recipe always gives the same rock. Lengths are in metres, most other settings go from 0 to 1.</summary>
public sealed record RockRecipe
{
    public const string Format = "badrocks/1";

    public string Name { get; init; } = "Boulder";
    public string Kind { get; init; } = "boulder";
    public string Rock { get; init; } = "granite";
    public Style Style { get; init; } = Style.Realistic;
    public ulong Seed { get; init; } = 1;

    // Size above the ground, or of the whole body of ore
    public float Width { get; init; } = 2;
    public float Height { get; init; } = 1.4f;
    public float Depth { get; init; } = 1.8f;
    /// <summary>Slope in degrees that the rock can stand on without its foot showing. It decides how deep it is buried.</summary>
    public float Slope { get; init; } = 15;

    // Shape
    /// <summary>How much narrower it is at the top.</summary>
    public float Taper { get; init; } = 0.3f;
    /// <summary>How much of an arch is open.</summary>
    public float Opening { get; init; } = 0.6f;
    /// <summary>How deep waves or wind have cut in near the ground.</summary>
    public float Undercut { get; init; } = 0.3f;
    /// <summary>Width of one basalt column.</summary>
    public float Column { get; init; } = 0.5f;
    /// <summary>How different the heights of neighbours are.</summary>
    public float Steps { get; init; } = 0.5f;
    /// <summary>Degrees that a cliff piece turns, for corners. Positive ones stand out, negative ones go in.</summary>
    public float Bend { get; init; }
    /// <summary>Cliff pieces of the same family have the same layers and fit together.</summary>
    public int Family { get; init; } = 1;
    /// <summary>1 draws the back, the ends and the underside of a cliff piece too. Usually ground and neighbours hide them.</summary>
    public float Closed { get; init; }

    /// <summary>How many stones, crystals, pools or columns there are.</summary>
    public float Stones { get; init; } = 0.5f;
    /// <summary>How much of a body of ore is above the ground. 0 means that nothing shows.</summary>
    public float Showing { get; init; } = 0.2f;
    /// <summary>Usual size of the chunks that ore comes apart in.</summary>
    public float Chunk { get; init; } = 1.5f;
    /// <summary>What crystals and veins consist of.</summary>
    public string Mineral { get; init; } = "quartz";
    /// <summary>Bands of that mineral through the rock.</summary>
    public float Vein { get; init; }

    /// <summary>How strongly that mineral shines by itself.</summary>
    public float Glow { get; init; }
    /// <summary>How far a formation winds, bends or curls.</summary>
    public float Twist { get; init; } = 0.5f;

    // How it breaks and wears
    public float Layers { get; init; } = 0.1f;
    public float LayerHeight { get; init; } = 1.5f;
    public float Tilt { get; init; } = 4;
    public float Fractures { get; init; } = 0.5f;
    public float BlockSize { get; init; } = 2;
    public float Chips { get; init; } = 0.4f;
    public float Rounding { get; init; } = 0.4f;
    public float Roughness { get; init; } = 0.4f;
    public float Pits { get; init; }

    // What is on it
    public float Moss { get; init; }
    public float Lichen { get; init; } = 0.2f;
    public float Snow { get; init; }
    public float Wet { get; init; }
    /// <summary>Height up to which the sea darkens the rock.</summary>
    public float Tide { get; init; }
    /// <summary>Stains, bands and patches.</summary>
    public float Colors { get; init; } = 0.5f;
    /// <summary>Own colour such as #8a7f70, or empty for that of the rock type.</summary>
    public string Color { get; init; } = "";

    public int Budget { get; init; } = 700;

    /// <summary>A usual rock of this kind, made of this and in this style.</summary>
    public static RockRecipe Of(string kind, string? rock = null, Style style = Style.Realistic, ulong seed = 1)
    {
        var k = RockKind.Get(kind);
        var t = RockType.Get(rock ?? k.Rock);
        var r = k.Usual(new RockRecipe { Kind = k.Id, Seed = seed, Budget = k.Budget }).With(t);
        return (r with { Name = k.Id.StartsWith(r.Rock) ? k.Label : $"{t.Label} {k.Label.ToLowerInvariant()}" }).With(style);
    }

    /// <summary>The same shape from another rock: its way of breaking and wearing replaces the old one.</summary>
    public RockRecipe With(RockType t)
    {
        // Layers and blocks are described for something 6 m high. Smaller things have finer ones, but not in proportion.
        float size = MathF.Pow(Math.Clamp(MathF.Max(Height, MathF.Min(Width, Depth) * 0.7f) / 6, 0.01f, 4), 0.7f);
        return RockKind.Get(Kind).Fix(this with
        {
            Rock = t.Id, Layers = t.Layers, LayerHeight = Round(t.LayerHeight * size), Fractures = t.Fractures, BlockSize = Round(t.BlockSize * size),
            Chips = t.Chips, Rounding = t.Rounding, Roughness = t.Roughness, Pits = t.Pits,
        });
        static float Round(float v) => MathF.Max(0.02f, MathF.Round(v, 2));
    }

    /// <summary>The same rock in another style, with as many more or fewer triangles as is usual for it.</summary>
    public RockRecipe With(Style style) => this with { Style = style, Budget = style == Style ? Budget : (int)MathF.Round(Budget * Share(style) / Share(Style) / 10) * 10 };

    // A round outline needs its triangles in any style that shades smoothly.
    private float Share(Style style) => style switch { Style.Realistic => 1, Style.Stylized => RockKind.Get(Kind).Smooth ? 0.85f : 0.6f, _ => RockKind.Get(Kind).Mined ? 0.5f : 0.3f };

    /// <summary>This rock and the ones with the next seeds, numbered.</summary>
    public IEnumerable<RockRecipe> Series(int count) => count <= 1 ? [this] : Enumerable.Range(0, count).Select(i => this with { Seed = Seed + (ulong)i, Name = $"{Name} {i + 1}" });

    [JsonIgnore] public string FileName { get { string s = new([.. Name.Trim().ToLowerInvariant().Select(c => char.IsAsciiLetterOrDigit(c) ? c : '_')]); return s.Trim('_') is { Length: > 0 } name ? name : Kind; } }

    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true, Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };

    public JsonObject ToNode() => JsonSerializer.SerializeToNode(this, Options)!.AsObject();
    public string ToJson() => ToNode().ToJsonString(Options);

    /// <summary>Reads a saved recipe or the JSON file that an export wrote beside its models.</summary>
    public static RockRecipe FromJson(string text)
    {
        try
        {
            var node = JsonNode.Parse(text)!;
            if (node is JsonObject o && o["recipe"] is { } inner) node = inner;
            var recipe = node.Deserialize<RockRecipe>(Options) ?? throw new FormatException("The file is empty.");
            RockKind.Get(recipe.Kind);
            RockType.Get(recipe.Rock);
            Core.Mineral.Get(recipe.Mineral);
            return recipe.Clamped();
        }
        catch (JsonException e) { throw new FormatException("This is not a BadRocks recipe: " + e.Message); }
    }

    /// <summary>Every number within the range of its slider.</summary>
    public RockRecipe Clamped()
    {
        var r = this;
        foreach (var p in RockParameters.Numbers) { float v = p.Get(r); r = p.With(r, float.IsFinite(v) ? Math.Clamp(v, p.Min, p.Max) : p.Min); }
        return r;
    }
}
