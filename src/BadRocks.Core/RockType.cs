using System.Numerics;

namespace BadRocks.Core;

/// <summary>What a rock is made of: how it breaks and wears, and its colours.</summary>
public sealed record RockType(string Id, string Label, string About)
{
    // How it breaks and wears, as the sliders of the same names. Choosing a rock type sets them.
    public float Layers { get; init; }
    /// <summary>In metres, for a formation of about 6 m.</summary>
    public float LayerHeight { get; init; } = 0.6f;
    public float Fractures { get; init; } = 0.4f;
    public float BlockSize { get; init; } = 1.4f;
    public float Chips { get; init; } = 0.4f;
    public float Rounding { get; init; } = 0.3f;
    public float Roughness { get; init; } = 0.4f;
    public float Pits { get; init; }

    // Colours, sRGB.
    public int Light { get; init; }
    public int Dark { get; init; }
    /// <summary>A third colour in patches: iron stains, pink feldspar.</summary>
    public int Stain { get; init; }
    public float Stains { get; init; } = 0.3f;
    /// <summary>Colours that single layers take on.</summary>
    public int[] Bands { get; init; } = [];
    public int Lichen { get; init; } = 0xB4B79A;
    /// <summary>The ground such rock crumbles into.</summary>
    public int Soil { get; init; } = 0x5E4F3E;
    /// <summary>What grows on it. Moss is only green on Earth.</summary>
    public int MossDark { get; init; } = 0x31391E;
    public int MossLight { get; init; } = 0x565C35;

    public static readonly RockType[] All =
    [
        new("granite", "Granite", "Hard and grainy. Splits into large blocks whose corners wear round")
        {
            Layers = 0.1f, LayerHeight = 1.5f, Fractures = 0.5f, BlockSize = 2f, Chips = 0.35f, Rounding = 0.5f, Roughness = 0.35f,
            Light = 0x9E968D, Dark = 0x625E5A, Stain = 0x9C7763, Stains = 0.45f,
        },
        new("limestone", "Limestone", "Pale beds with joints that water widens")
        {
            Layers = 0.45f, LayerHeight = 0.75f, Fractures = 0.6f, BlockSize = 1.3f, Chips = 0.35f, Rounding = 0.35f, Roughness = 0.45f, Pits = 0.25f,
            Light = 0xB5AE9C, Dark = 0x767166, Stain = 0x9F8860, Stains = 0.35f, Bands = [0xA8A18E, 0x8D877A],
        },
        new("sandstone", "Sandstone", "Warm bands, soft layers worn back between hard ones")
        {
            Layers = 0.7f, LayerHeight = 0.55f, Fractures = 0.3f, BlockSize = 2.2f, Chips = 0.2f, Rounding = 0.6f, Roughness = 0.3f, Pits = 0.2f,
            Light = 0xBC8A5E, Dark = 0x85543A, Stain = 0x6B3D2C, Stains = 0.35f, Bands = [0xC9A47A, 0x9A5E40, 0xB27C54, 0x824A36], Lichen = 0xC2B98C,
        },
        new("slate", "Slate", "Dark sheets with sharp edges")
        {
            Layers = 0.8f, LayerHeight = 0.2f, Fractures = 0.55f, BlockSize = 0.9f, Chips = 0.3f, Rounding = 0.05f, Roughness = 0.2f,
            Light = 0x6C737B, Dark = 0x3A4047, Stain = 0x5F5348, Stains = 0.3f, Bands = [0x4E555D, 0x5B6169, 0x464D51], Lichen = 0x868B80,
        },
        new("basalt", "Basalt", "Black lava, dense and hard-edged")
        {
            Layers = 0.1f, LayerHeight = 1.2f, Fractures = 0.55f, BlockSize = 0.9f, Chips = 0.55f, Rounding = 0.15f, Roughness = 0.45f, Pits = 0.15f,
            Light = 0x58575B, Dark = 0x2C2C31, Stain = 0x63534A, Stains = 0.3f, Lichen = 0x7B7D6E,
        },
        new("marble", "Marble", "White with grey veins, breaks into clean faces")
        {
            Layers = 0.05f, LayerHeight = 1.6f, Fractures = 0.35f, BlockSize = 1.8f, Chips = 0.6f, Rounding = 0.2f, Roughness = 0.2f,
            Light = 0x9D9B96, Dark = 0x66676C, Stain = 0x94826A, Stains = 0.3f,
        },
        new("chalk", "Chalk", "Soft and white; crumbles into steep, clean cliffs")
        {
            Layers = 0.3f, LayerHeight = 1.0f, Fractures = 0.3f, BlockSize = 1.2f, Chips = 0.3f, Rounding = 0.45f, Roughness = 0.5f,
            Light = 0xB4B0A3, Dark = 0x7C7A6E, Stain = 0x94845F, Stains = 0.45f, Bands = [0xAAA697, 0x918D7F],
        },
        new("obsidian", "Obsidian", "Black volcanic glass that breaks in curved shells")
        {
            Layers = 0, LayerHeight = 1.5f, Fractures = 0.2f, BlockSize = 1.6f, Chips = 0.9f, Rounding = 0, Roughness = 0.1f,
            Light = 0x2C2B31, Dark = 0x131317, Stain = 0x33241F, Stains = 0.35f, Lichen = 0x6E7062,
        },
        // Not of this world. Umbral stone has the colours of the alien plants that BadVeggies makes.
        new("umbral", "Umbral stone", "Alien: plum-coloured, with a skin of plates and pale seams between them")
        {
            Layers = 0.15f, LayerHeight = 1.1f, Fractures = 0.3f, BlockSize = 1.6f, Chips = 0.45f, Rounding = 0.45f, Roughness = 0.35f,
            Light = 0x75647A, Dark = 0x3A2E42, Stain = 0x7E4A62, Stains = 0.5f, Lichen = 0x9FB6B4, Soil = 0x4A3A4C, MossDark = 0x17403F, MossLight = 0x2F7A6E,
        },
        new("rust", "Rust stone", "Alien: red dust over dark, bubbly lava, as on a dry iron planet")
        {
            Layers = 0.35f, LayerHeight = 0.7f, Fractures = 0.45f, BlockSize = 1.2f, Chips = 0.5f, Rounding = 0.3f, Roughness = 0.5f, Pits = 0.2f,
            Light = 0x98604A, Dark = 0x553029, Stain = 0x3A2A2A, Stains = 0.55f, Bands = [0xA27356, 0x744438, 0x86503E], Lichen = 0xC79A6A, Soil = 0x7A4028, MossDark = 0x3C2A33, MossLight = 0x6B4A55,
        },
        new("viridian", "Viridian", "Alien: blue-green with wavy bands, smooth as if it had been poured")
        {
            Layers = 0.4f, LayerHeight = 0.6f, Fractures = 0.2f, BlockSize = 2, Chips = 0.35f, Rounding = 0.5f, Roughness = 0.25f,
            Light = 0x5C8583, Dark = 0x2A4850, Stain = 0x8A9A7E, Stains = 0.4f, Bands = [0x7A9C92, 0x345862, 0x4C757A], Lichen = 0xC4BC9A, Soil = 0x3E4C4A, MossDark = 0x33253C, MossLight = 0x65486A,
        },
        new("bone", "Bone stone", "Alien: pale and porous, more grown than laid down")
        {
            Layers = 0.05f, LayerHeight = 1.4f, Fractures = 0.15f, BlockSize = 1.8f, Chips = 0.2f, Rounding = 0.7f, Roughness = 0.45f, Pits = 0.35f,
            Light = 0xC2B49E, Dark = 0x857465, Stain = 0x9A6A62, Stains = 0.45f, Lichen = 0x8C9FA4, Soil = 0x6E5F58, MossDark = 0x17403F, MossLight = 0x2F7A6E,
        },
    ];

    public static RockType Get(string id) => All.FirstOrDefault(r => r.Id == id) ?? throw new ArgumentException($"There is no rock called '{id}'. There are: {string.Join(", ", All.Select(r => r.Id))}.");
}
