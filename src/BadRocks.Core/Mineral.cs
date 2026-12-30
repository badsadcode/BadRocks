namespace BadRocks.Core;

/// <summary>What crystals and veins are made of. Both colours are sRGB: a crystal goes from the dark one at its root to the light one at its tip.</summary>
/// <param name="Stain">Colour of the rock around it in a deposit, or -1 if it leaves none.</param>
public sealed record Mineral(string Id, string Label, int Light, int Dark, int Stain = -1)
{
    /// <summary>The light it gives off if the recipe asks for any.</summary>
    public int Glow { get; init; } = Light;
    /// <summary>Every face has a colour of its own, as on a film of oil.</summary>
    public bool Shimmers { get; init; }

    public static readonly Mineral[] All =
    [
        new("quartz", "Quartz", 0xE6E4DE, 0xA5A6AA), new("amethyst", "Amethyst", 0xB58AD6, 0x4B2A78), new("rose_quartz", "Rose quartz", 0xEBC2C4, 0xB57E88), new("citrine", "Citrine", 0xE6B95A, 0x94591F),
        new("emerald", "Emerald", 0x5CC08C, 0x145A3C), new("aquamarine", "Aquamarine", 0x9AD8DE, 0x357C94), new("malachite", "Malachite", 0x3FA57A, 0x135441), new("azurite", "Azurite", 0x4A78CC, 0x182C70),
        new("sulfur", "Sulfur", 0xE4D44C, 0x9C8A24), new("gold", "Gold", 0xD8AE5C, 0x8E6426), new("iron", "Iron ore", 0x9C5A40, 0x4E2A22, 0x7A4A30), new("coal", "Coal", 0x34343A, 0x141418, 0x55524E),
        new("copper", "Copper ore", 0xD98B55, 0x3F8E78, 0x6E9A86), new("tin", "Tin ore", 0xB9C6D2, 0x4C5868, 0x7C8894), new("silver", "Silver ore", 0xE9ECEF, 0x7E858C, 0x4A4A50), new("salt", "Rock salt", 0xF2E6DF, 0xD8A898, 0xD9C3B6),
        // Not of this world. The first two shine in the two colours of light that BadVeggies' alien plants have.
        new("lumenite", "Lumenite", 0x8FF2E4, 0x176E72) { Glow = 0x2FE6CF }, new("emberite", "Emberite", 0xFFC878, 0x9A3C12) { Glow = 0xFFA02E },
        new("voltite", "Voltite", 0xCBA2FF, 0x3E1E8E) { Glow = 0x9A4DFF }, new("xenite", "Xenite", 0xD2F580, 0x3F6A1C) { Glow = 0x9BE82E },
        new("bismuth", "Bismuth", 0xE8C06A, 0x6A4A9A) { Glow = 0xC86AD8, Shimmers = true },
    ];

    public static Mineral Get(string id) => All.FirstOrDefault(m => m.Id == id) ?? throw new ArgumentException($"There is no mineral called '{id}'. There are: {string.Join(", ", All.Select(m => m.Id))}.");
}
