namespace BadRocks.Core;

/// <summary>What crystals and veins are made of. Both colours are sRGB: a crystal goes from the dark one at its root to the light one at its tip.</summary>
public sealed record Mineral(string Id, string Label, int Light, int Dark)
{
    public static readonly Mineral[] All =
    [
        new("quartz", "Quartz", 0xE6E4DE, 0xA5A6AA), new("amethyst", "Amethyst", 0xB58AD6, 0x4B2A78), new("rose_quartz", "Rose quartz", 0xEBC2C4, 0xB57E88), new("citrine", "Citrine", 0xE6B95A, 0x94591F),
        new("emerald", "Emerald", 0x5CC08C, 0x145A3C), new("aquamarine", "Aquamarine", 0x9AD8DE, 0x357C94), new("malachite", "Malachite", 0x3FA57A, 0x135441), new("azurite", "Azurite", 0x4A78CC, 0x182C70),
        new("sulfur", "Sulfur", 0xE4D44C, 0x9C8A24), new("gold", "Gold", 0xD8AE5C, 0x8E6426), new("iron", "Iron ore", 0x9C5A40, 0x4E2A22), new("coal", "Coal", 0x34343A, 0x141418),
    ];

    public static Mineral Get(string id) => All.FirstOrDefault(m => m.Id == id) ?? throw new ArgumentException($"There is no mineral called '{id}'. There are: {string.Join(", ", All.Select(m => m.Id))}.");
}
