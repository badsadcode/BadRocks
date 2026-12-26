using System.Collections.Concurrent;
using System.Numerics;
using BadRocks.Core;

// The generator itself uses up to four threads, so the tests take turns.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace BadRocks.Core.Tests;

/// <summary>Recipes for the tests, and rocks that several tests can share.</summary>
internal static class Samples
{
    private static readonly ConcurrentDictionary<RockRecipe, Rock> Known = new();
    public static Rock Make(RockRecipe r) => Known.GetOrAdd(r, Rock.Generate);

    public static readonly Style[] Styles = Enum.GetValues<Style>();

    /// <summary>Every kind in every style.</summary>
    public static IEnumerable<RockRecipe> Usual => from k in RockKind.All from s in Styles select RockRecipe.Of(k.Id, null, s);

    /// <summary>Every kind from two rock types, and all types in turn.</summary>
    public static IEnumerable<RockRecipe> Types => from i in Enumerable.Range(0, RockKind.All.Length) from j in Enumerable.Range(0, 2) let k = RockKind.All[i] let t = RockType.All[(i + j * 5) % RockType.All.Length] select RockRecipe.Of(k.Id, t.Id, (t.Id.Length & 1) == 0 ? Style.Realistic : Style.Stylized, 11);

    /// <summary>All sliders anywhere, sizes up to three times larger or smaller than usual.</summary>
    public static IEnumerable<RockRecipe> Wild(int each)
    {
        foreach (var kind in RockKind.All)
            for (int i = 0; i < each; i++)
            {
                var random = Rng.For((ulong)i + 1, "wild " + kind.Id);
                var r = RockRecipe.Of(kind.Id, RockType.All[(int)(random.Next() * (RockType.All.Length - 0.01f))].Id, Styles[i % 3], (ulong)i + 100);
                foreach (var p in RockParameters.Numbers)
                {
                    if (!p.Applies(r) || p.Key == "budget") continue;
                    float v = p.Group == "Size" && p.Key != "slope" ? p.Get(r) * MathF.Pow(3, random.Around(1)) : random.Between(p.Min, p.Max);
                    r = p.With(r, v);
                }
                yield return (r with { Name = $"wild {kind.Id} {i}" }).Clamped();
            }
    }

    public static string Say(this RockRecipe r) => $"{r.Kind}, {r.Name}, {r.Rock}, {r.Style}, seed {r.Seed}, {r.Width}x{r.Height}x{r.Depth}, bend {r.Bend}, budget {r.Budget}";
}
