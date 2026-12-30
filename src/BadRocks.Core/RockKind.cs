using System.Numerics;

namespace BadRocks.Core;

/// <summary>What a kind makes: a distance field to be turned into a surface, or a surface straight away.</summary>
public sealed record Shape
{
    public Func<Vector3, float>? Field { get; init; }
    /// <summary>How wrong the distances of the field may be.</summary>
    public float Loose { get; init; }
    public Vector3 Min { get; init; }
    public Vector3 Max { get; init; }
    public Solid? Solid { get; init; }
    public Geology? Geology { get; init; }
    /// <summary>For rocks that consist of single stones, instead of a field.</summary>
    public Heap? Heap { get; init; }
    /// <summary>Hollows lined with the mineral: how far a place is inside one, in metres, or less than 0 outside.</summary>
    public Func<Vector3, float>? Lining { get; init; }
    /// <summary>For ore: its chunks. The surface of all of them together is <see cref="Solid"/>.</summary>
    public Deposit? Deposit { get; init; }
    /// <summary>For pieces that fit together: the same field without anything that belongs to this piece alone.</summary>
    public Func<Vector3, float>? End { get; init; }
}

public enum Collision
{
    /// <summary>One convex body: cheap, and it may be thrown and rolled.</summary>
    Convex,
    /// <summary>Its own simplified surface, for ground that does not move. One can walk on it and through its openings.</summary>
    Surface,
}

/// <summary>A kind of rock: its usual size, the settings that matter for it, and the function that makes its shape.</summary>
public sealed record RockKind(string Id, string Label, string Family, string About)
{
    public string Rock { get; init; } = "granite";
    /// <summary>Triangles of a realistic one.</summary>
    public int Budget { get; init; } = 700;
    public Collision Collision { get; init; } = Collision.Surface;
    /// <summary>The least that is under the ground, as a share of the height.</summary>
    public float Sunk { get; init; } = 0.06f;
    public HashSet<string> Uses { get; init; } = [];
    public Func<RockRecipe, RockRecipe> Usual { get; init; } = r => r;
    /// <summary>What the shape demands whatever the rock type says: a cobble is round even if it is slate.</summary>
    public Func<RockRecipe, RockRecipe> Fix { get; init; } = r => r;
    /// <summary>Ends in open rims that are closed after simplifying, so that pieces fit.</summary>
    public bool Joins { get; init; }
    /// <summary>Consists of single stones.</summary>
    public bool Heaped { get; init; }
    /// <summary>Reaches into the corners of its box, so that a slope needs a deeper foot.</summary>
    public bool Square { get; init; }
    /// <summary>Always shows its mineral. In other kinds only veins do.</summary>
    public bool Mineral { get; init; }
    /// <summary>Lies mostly under the ground and is dug free and mined. Its height is that of the whole body, and it is finished on every side.</summary>
    public bool Mined { get; init; }
    /// <summary>Hangs in the air. Its origin is below its lowest point.</summary>
    public bool Floats { get; init; }
    /// <summary>Finished on every side, underneath too, because one can see all of it.</summary>
    public bool Whole => Mined || Floats;
    /// <summary>Whether such a rock shows its mineral anywhere.</summary>
    public bool HasMineral(RockRecipe r) => Mineral || !Heaped && r.Vein > 0;
    /// <summary>Rolled, dripped or molten: no edges in the stylized texture and in the shading.</summary>
    public bool Smooth { get; init; }
    /// <summary>Made standing like everything else, and turned over at the end: its origin is at the ceiling and it reaches down.</summary>
    public bool Hangs { get; init; }
    /// <summary>Places that a wall behind the rock covers, so that they need not be drawn.</summary>
    public Func<RockRecipe, Vector3, bool>? Hidden { get; init; }
    /// <summary>Makes the shape above y = 0 and its foot down to minus the second argument.</summary>
    public required Func<RockRecipe, float, Shape> Make { get; init; }

    public static readonly string[] Wear = ["layers", "layerHeight", "tilt", "fractures", "blockSize", "chips", "rounding", "roughness", "pits"];

    public static readonly RockKind[] All = 
    [
        Kinds.Loose.Boulder, Kinds.Loose.Cobble, Kinds.Loose.Slab, Kinds.Piles.Group, Kinds.Piles.Peaks, Kinds.Piles.Cracked, Kinds.Piles.Leaning, Kinds.Piles.Slabs, Kinds.Piles.Jagged,
        Kinds.Piles.Gravel, Kinds.Piles.Scree, Kinds.Piles.Moraine, Kinds.Shapes.Concretion,
        Kinds.Standing.Cliff, Kinds.Piles.Outcrop, Kinds.Shapes.Tor, Kinds.Piles.Balanced, Kinds.Piles.Stacked, Kinds.Piles.Spire, Kinds.Towers.Hoodoo, Kinds.Towers.Mushroom,
        Kinds.Towers.Butte, Kinds.Towers.Inselberg, Kinds.Shapes.Yardang, Kinds.Towers.Karst,
        Kinds.Openings.Arch, Kinds.Shapes.Bridge, Kinds.Standing.Window, Kinds.Standing.Cave,
        Kinds.Coast.Stack, Kinds.Shapes.Shelf,
        Kinds.Volcanic.Columns, Kinds.Shapes.Pillows, Kinds.Shapes.Flow,
        Kinds.Towers.Stalactite, Kinds.Towers.Stalagmite, Kinds.Towers.CaveColumn, Kinds.Shapes.Flowstone, Kinds.Piles.Crystals, Kinds.Piles.Geode, Kinds.Towers.Tufa, Kinds.Shapes.Travertine,
        Kinds.Piles.Flagstones, Kinds.Piles.Pavement,
        Kinds.Towers.Menhir, Kinds.Piles.Dolmen, Kinds.Piles.Cairn,
        Kinds.Ore.Deposit,
        Kinds.Alien.Meteorite, Kinds.Alien.Crater, Kinds.Alien.Monolith, Kinds.Alien.Splinters, Kinds.Alien.Ribbed, Kinds.Alien.Canopy, Kinds.Alien.Claws, Kinds.Alien.Twisted, Kinds.Alien.Plates, Kinds.Alien.Rings, Kinds.Alien.Hive, Kinds.Alien.Coral, Kinds.Alien.Vents, Kinds.Alien.Bloom, Kinds.Alien.Floating,
        Kinds.Piles.StepCrystals,
    ];

    public static RockKind Get(string id) => All.FirstOrDefault(k => k.Id == id) ?? throw new ArgumentException($"There is no kind called '{id}'. There are: {string.Join(", ", All.Select(k => k.Id))}.");

    /// <summary>How deep it goes into the ground, so that a slope does not uncover its foot, or for ore what its share above the ground leaves.</summary>
    public static float Buried(RockRecipe r) => Get(r.Kind).Floats ? 0 : Get(r.Kind).Mined ? r.Height * (1 - r.Showing) + (r.Showing > 0 ? 0 : Kinds.Ore.Cover) : MathF.Max(r.Height * Get(r.Kind).Sunk, (Get(r.Kind).Joins || Get(r.Kind).Square ? MathF.Sqrt(r.Width * r.Width + r.Depth * r.Depth) * 1.1f : MathF.Max(r.Width, r.Depth) * 1.08f) / 2 * MathF.Tan(Geo.Radians(r.Slope))) + MathF.Min(0.05f, r.Height * 0.05f);
}
