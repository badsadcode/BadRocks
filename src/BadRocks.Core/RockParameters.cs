namespace BadRocks.Core;

/// <summary>A number in the recipe, described well enough for a slider and for the command line.</summary>
/// <param name="Shuffles">Whether "Surprise me" may change it.</param>
public sealed record NumberParameter(string Key, string Label, string Group, string Help, float Min, float Max, float Step, Func<RockRecipe, float> Get, Func<RockRecipe, float, RockRecipe> With, bool Shuffles = true)
{
    /// <summary>Settings that only some kinds have. The others apply to all.</summary>
    private static readonly HashSet<string> Special = ["taper", "opening", "undercut", "column", "steps", "bend", "family", "closed", "stones", "tide", "layers", "layerHeight", "tilt", "fractures", "blockSize", "chips", "rounding", "roughness", "pits", "showing", "chunk", "twist"];
    public bool Applies(RockRecipe r) => Key == "vein" ? !RockKind.Get(r.Kind).Heaped : Key == "glow" ? RockKind.Get(r.Kind).HasMineral(r) : Key == "slope" ? !RockKind.Get(r.Kind).Whole : !Special.Contains(Key) || RockKind.Get(r.Kind).Uses.Contains(Key);
}

/// <summary>All numbers in one table. The app builds its panel from it and the command line its --set, so a new setting needs only a new row.</summary>
public static class RockParameters
{
    public static readonly NumberParameter[] Numbers =
    [
        new("width", "Width", "Size", "In metres, along X", 0.05f, 40, 0.05f, r => r.Width, (r, v) => r with { Width = v }),
        new("height", "Height", "Size", "Above the ground, in metres. For ore that of the whole body", 0.03f, 40, 0.05f, r => r.Height, (r, v) => r with { Height = v }),
        new("depth", "Depth", "Size", "In metres, along Z", 0.05f, 40, 0.05f, r => r.Depth, (r, v) => r with { Depth = v }),
        new("slope", "Fits slopes to", "Size", "The steepest ground, in degrees, on which the foot stays hidden. Steeper means buried deeper", 0, 45, 1, r => r.Slope, (r, v) => r with { Slope = v }, false),

        new("showing", "Showing", "Size", "How much of the ore is above the ground, as a share of its height. At 0 it lies wholly under the ground", 0, 1, 0.01f, r => r.Showing, (r, v) => r with { Showing = v }, false),
        new("chunk", "Chunk size", "Size", "Of the pieces that the ore comes apart in, in metres. They get larger if the triangle budget is too small", 0.4f, 4, 0.05f, r => r.Chunk, (r, v) => r with { Chunk = v }, false),

        new("taper", "Taper", "Shape", "How much narrower it is at the top", 0, 0.9f, 0.01f, r => r.Taper, (r, v) => r with { Taper = v }),
        new("opening", "Opening", "Shape", "How wide an arch, a cave or the gaps between stones are", 0.25f, 0.8f, 0.01f, r => r.Opening, (r, v) => r with { Opening = v }),
        new("undercut", "Undercut", "Shape", "How deep waves or wind have cut in near the ground", 0, 1, 0.01f, r => r.Undercut, (r, v) => r with { Undercut = v }),
        new("column", "Column width", "Shape", "Of one column, in metres", 0.2f, 1.6f, 0.01f, r => r.Column, (r, v) => r with { Column = v }),
        new("steps", "Steps", "Shape", "How uneven it is: heights of neighbours, terraces, ropes of lava", 0, 1, 0.01f, r => r.Steps, (r, v) => r with { Steps = v }),
        new("stones", "Stones", "Shape", "How many stones, crystals, pools or columns it has", 0, 1, 0.01f, r => r.Stones, (r, v) => r with { Stones = v }),
        new("twist", "Twist", "Shape", "How far it winds, bends or curls", 0, 1, 0.01f, r => r.Twist, (r, v) => r with { Twist = v }),
        new("bend", "Corner", "Shape", "Degrees that this piece turns. Positive stands out like a headland, negative goes in like a bay", -90, 90, 5, r => r.Bend, (r, v) => r with { Bend = v }, false),
        new("family", "Family", "Shape", "Pieces of one family have the same layers and fit together at their ends", 1, 999, 1, r => r.Family, (r, v) => r with { Family = (int)MathF.Round(v) }, false),

        new("closed", "Back and ends", "Shape", "Draws the back, the ends and the underside as well, for a cliff that stands free. Collision always has them", 0, 1, 1, r => r.Closed, (r, v) => r with { Closed = MathF.Round(v) }, false),

        new("layers", "Layers", "Breaking and wear", "How far hard layers stand out from soft ones", 0, 1, 0.01f, r => r.Layers, (r, v) => r with { Layers = v }),
        new("layerHeight", "Layer height", "Breaking and wear", "Of a usual layer, in metres", 0.02f, 4, 0.01f, r => r.LayerHeight, (r, v) => r with { LayerHeight = v }),
        new("tilt", "Layer tilt", "Breaking and wear", "In degrees. In cliff pieces the layers tilt into the cliff, so that they still meet at the ends", 0, 45, 1, r => r.Tilt, (r, v) => r with { Tilt = v }),
        new("fractures", "Fractures", "Breaking and wear", "Cracks that split the rock into blocks", 0, 1, 0.01f, r => r.Fractures, (r, v) => r with { Fractures = v }),
        new("blockSize", "Block size", "Breaking and wear", "Distance between cracks, in metres", 0.02f, 6, 0.01f, r => r.BlockSize, (r, v) => r with { BlockSize = v }),
        new("chips", "Frost breakage", "Breaking and wear", "Flat, sharp faces where pieces have broken off", 0, 1, 0.01f, r => r.Chips, (r, v) => r with { Chips = v }),
        new("rounding", "Rounding", "Breaking and wear", "Worn round by water, wind and time", 0, 1, 0.01f, r => r.Rounding, (r, v) => r with { Rounding = v }),
        new("roughness", "Roughness", "Breaking and wear", "Bumps and hollows without a pattern", 0, 1, 0.01f, r => r.Roughness, (r, v) => r with { Roughness = v }),
        new("pits", "Honeycomb", "Breaking and wear", "Rounded hollows, as salt makes them (tafoni)", 0, 1, 0.01f, r => r.Pits, (r, v) => r with { Pits = v }),

        new("moss", "Moss", "Surface", "On top and in the shade", 0, 1, 0.01f, r => r.Moss, (r, v) => r with { Moss = v }),
        new("lichen", "Lichen", "Surface", "Pale patches", 0, 1, 0.01f, r => r.Lichen, (r, v) => r with { Lichen = v }),
        new("snow", "Snow", "Surface", "On everything that faces up", 0, 1, 0.01f, r => r.Snow, (r, v) => r with { Snow = v }, false),
        new("wet", "Wet", "Surface", "Darker and shinier. It shines in four steps, so that rocks can share materials", 0, 1, 0.01f, r => r.Wet, (r, v) => r with { Wet = v }, false),
        new("tide", "Tide line", "Surface", "Height up to which the sea keeps the rock dark, in metres", 0, 6, 0.05f, r => r.Tide, (r, v) => r with { Tide = v }, false),
        new("colors", "Colour variety", "Surface", "Stains, patches and coloured layers", 0, 1, 0.01f, r => r.Colors, (r, v) => r with { Colors = v }),

        new("vein", "Mineral veins", "Surface", "Bands of a mineral through the rock", 0, 1, 0.01f, r => r.Vein, (r, v) => r with { Vein = v }, false),

        new("glow", "Glow", "Surface", "How strongly the mineral shines by itself. It has five steps, so that rocks can share materials", 0, 1, 0.01f, r => r.Glow, (r, v) => r with { Glow = v }, false),

        new("budget", "Triangle budget", "Cost", "The most triangles for the closest level of detail", 40, 20000, 10, r => r.Budget, (r, v) => r with { Budget = (int)MathF.Round(v) }, false),
    ];

    public static NumberParameter Get(string key) => Numbers.FirstOrDefault(p => p.Key.Equals(key, StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException($"There is no setting called '{key}'.");
}
