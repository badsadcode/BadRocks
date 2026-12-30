using System.Numerics;

namespace BadRocks.Core;

/// <summary>
/// Layers, cracks, chips and roughness, the same for all kinds. <see cref="Worn"/> says how far the surface is worn back at a place;
/// a kind adds that to the distance from its plain shape.
/// </summary>
public sealed class Geology
{
    private readonly RockRecipe _r;
    private readonly float _size, _layers, _blocks, _chips, _rough, _pits, _crack, _bandSoft, _chipCell, _roughCell, _pitCell, _spacing, _bedOrigin;
    private readonly float[] _bed;
    private readonly int _seed, _family;
    private readonly Vector3 _up, _across, _along;
    private readonly bool _joins;

    /// <summary>The most that the surface can be worn back or stand out.</summary>
    public float Reach { get; }

    /// <param name="size">Thickness of the thinnest part that must survive.</param>
    /// <param name="cracks">Less than 1 for single rocks: deep cracks would leave crumbs hanging at their sides.</param>
    /// <param name="joins">A piece whose ends must look the same for every seed of the family.</param>
    public Geology(RockRecipe r, float low, float high, float size, bool joins = false, float cracks = 1)
    {
        (_r, _size, _joins) = (r, size, joins);
        _seed = (int)(uint)Rng.Key(r.Seed, "geology");
        _family = joins ? (int)(uint)Rng.Key((ulong)r.Family, "family") : _seed;
        bool bold = r.Style != Style.Realistic;
        float coarse = bold ? 1.5f : 1;
        float thick = MathF.Max(r.LayerHeight * coarse, (high - low) / 150);
        _spacing = MathF.Max(r.BlockSize * coarse, size / 25);
        _layers = (0.4f + cracks * 0.6f) * r.Layers * MathF.Min(size * 0.13f, thick * 0.9f);
        _blocks = (0.5f + cracks * 0.5f) * r.Fractures * MathF.Min(size * 0.13f, _spacing * 0.32f);
        _crack = cracks * r.Fractures * MathF.Min(size * 0.07f, _spacing * 0.13f);
        _chipCell = MathF.Min(size * 0.55f, MathF.Max(_spacing, size * 0.3f)) * (bold ? 1.25f : 1);
        _chips = r.Chips * _chipCell * 0.26f * (1 - r.Rounding * 0.6f);
        _roughCell = size * 0.42f;
        _rough = r.Roughness * size * (bold ? 0.035f : 0.06f);
        _pitCell = MathF.Min(size * 0.16f, 0.5f) * (bold ? 1.5f : 1);
        _pits = r.Pits * _pitCell * 0.55f;
        _bandSoft = Geo.Lerp(0.05f, 0.3f, r.Rounding);
        Reach = _layers * 1.5f + _blocks + _crack * 2 + _chips + _rough + _pits;

        var random = Rng.For((ulong)(uint)_family, "axes");
        float turn = joins ? 0 : random.Between(0, MathF.Tau), tilt = Geo.Radians(r.Tilt);
        // In a cliff piece the layers may only fall away from the front, or they would not meet those of the next one.
        var down = joins ? -Vector3.UnitZ : new Vector3(MathF.Cos(turn), 0, MathF.Sin(turn));
        _up = Vector3.Normalize(Vector3.UnitY + down * MathF.Tan(tilt));
        _along = joins ? Vector3.UnitX : new(-MathF.Sin(turn), 0, MathF.Cos(turn));
        _across = Vector3.Normalize(Vector3.Cross(_up, _along));

        var beds = Rng.For((ulong)(uint)_family, "beds");
        float slack = (high - low) * 0.2f + size * 2 * MathF.Sin(tilt) + thick;
        var list = new List<float> { low - slack };
        while (list[^1] < high + slack) list.Add(list[^1] + thick * (beds.Next() < 0.25f ? beds.Between(1.4f, 2.1f) : beds.Between(0.45f, 1.2f)));
        _bed = [.. list];
        _bedOrigin = low;
    }

    private readonly record struct Place(int Cell, int Next, float Mix, float Edge);

    /// <summary>The layer at a height: its number, that of the neighbour that starts to show, and the distance to the border between them.</summary>
    private Place Bed(float h)
    {
        int i = Array.BinarySearch(_bed, h);
        i = Math.Clamp(i < 0 ? ~i - 1 : i, 0, _bed.Length - 2);
        float below = h - _bed[i], above = _bed[i + 1] - h, thick = _bed[i + 1] - _bed[i];
        bool down = below < above;
        float edge = MathF.Max(MathF.Min(below, above), 0), soft = thick * _bandSoft;
        return new(i, Math.Clamp(down ? i - 1 : i + 1, 0, _bed.Length - 2), edge < soft ? 0.5f * (1 - edge / soft) : 0, edge);
    }

    private Place Joint(float v, int row, int axis)
    {
        v /= _spacing;
        // Neighbouring layers of blocks are shifted against each other.
        v += Noise.Random(row, axis, 7, _family) * 0.6f;
        int i = (int)MathF.Floor(v);
        float Border(int k) => k + (Noise.Random(k, row, axis, _seed + 5) - 0.5f) * 0.55f;
        if (v < Border(i)) i--; else if (v >= Border(i + 1)) i++;
        float below = v - Border(i), above = Border(i + 1) - v;
        bool down = below < above;
        float edge = MathF.Max(MathF.Min(below, above), 0);
        const float soft = 0.09f;
        return new(i, down ? i - 1 : i + 1, edge < soft ? 0.5f * (1 - edge / soft) : 0, edge * _spacing);
    }

    /// <summary>How much the rock was stretched after it was worn, to reach the size that was asked for.</summary>
    public Vector3 Stretch { get; set; } = Vector3.One;
    /// <summary>And how far it was moved before that.</summary>
    public Vector3 Shift { get; set; }

    /// <summary>Where a place of the finished rock was before it was stretched.</summary>
    public Vector3 Before(Vector3 p) => p / (p.Y > 0 ? Stretch : Stretch with { Y = 1 }) - Shift;

    /// <summary>Which layer a place is in, from 0 to 1 as a random number, for its colour.</summary>
    public (float Value, float Edge) LayerAt(Vector3 p)
    {
        var bed = Bed(Vector3.Dot(Before(p), _up));
        return (Noise.Random(bed.Cell, 3, 0, _family), bed.Edge);
    }

    /// <summary>0 at the ends of a piece that has to fit others, 1 in its middle.</summary>
    public float Own(Vector3 p) => _joins ? Geo.Smooth(_r.Width * 0.03f, _r.Width * 0.2f, _r.Width / 2 - MathF.Abs(p.X)) : 1;

    public float Worn(Vector3 p)
    {
        float own = Own(p), sum = 0;
        if (_r.Style != Style.LowPoly) p += new Vector3(Noise.At(p / (_size * 0.9f), _seed + 1), 0, Noise.At(p / (_size * 0.9f), _seed + 2)) * (_size * 0.07f * own);
        float h = Vector3.Dot(p, _up);
        var bed = Bed(h);
        if (_layers > 0)
        {
            sum += Geo.Lerp(Soft(bed.Cell), Soft(bed.Next), bed.Mix) * _layers;
            sum += Geo.Bell(bed.Edge / (_layers * 0.8f + 1e-5f)) * _layers * (0.15f + 0.45f * Noise.Random(Math.Max(bed.Cell, bed.Next), 2, 0, _family));
        }
        if (_blocks > 0 && own > 0)
        {
            float push = Block(p, bed.Cell);
            if (bed.Mix > 0) push = Geo.Lerp(push, Block(p, bed.Next), bed.Mix);
            sum += push * own;
        }
        if (_chips > 0 && own > 0) sum += MathF.Max(0, 1 - Noise.Cells(p / _chipCell, _seed + 3) * 1.5f) * _chips * own;
        if (_rough > 0)
        {
            int octaves = _r.Style == Style.Realistic ? 4 : 2;
            float rough = own > 0 ? Noise.Fractal(p / _roughCell, _seed + 4, octaves) * own : 0;
            if (own < 1) rough += Noise.Fractal(new Vector3(0, p.Y, p.Z) / _roughCell, _family + 4, octaves) * (1 - own);
            sum += rough * _rough * 1.6f;
        }
        if (_pits > 0 && own > 0)
        {
            // Honeycomb comes in patches.
            float patch = Geo.Smooth(-0.1f, 0.35f, Noise.At(p / (_size * 0.5f), _seed + 6) + _r.Pits * 0.4f - 0.1f);
            if (patch > 0) sum += Geo.Smooth(0.35f, 0.05f, Noise.Cells(p / _pitCell, _seed + 7)) * _pits * patch * own;
        }
        return sum;
    }

    /// <summary>Most layers are much alike, a few are soft and worn back far.</summary>
    private float Soft(int bed) { float v = Noise.Random(bed, 1, 0, _family); return v * v * 1.15f; }

    private float Block(Vector3 p, int bed)
    {
        // Where there are hardly any layers, cracks run through all of them.
        int row = _r.Layers > 0.2f ? bed : 0;
        Place a = Joint(Vector3.Dot(p, _along), row, 0), b = Joint(Vector3.Dot(p, _across), row, 1);
        float push = Geo.Lerp(Geo.Lerp(Push(a.Cell, b.Cell), Push(a.Next, b.Cell), a.Mix), Geo.Lerp(Push(a.Cell, b.Next), Push(a.Next, b.Next), a.Mix), b.Mix) * _blocks;
        float wide = _crack * (0.8f + _r.Rounding * 2.2f) + 1e-5f;
        return push + (Geo.Bell(a.Edge / wide) + Geo.Bell(b.Edge / wide)) * _crack;

        float Push(int x, int z) => Noise.Random(x, bed, z, _seed + 8);
    }
}
