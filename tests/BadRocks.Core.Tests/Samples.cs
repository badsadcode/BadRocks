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

    /// <summary>With BADROCKS_QUICK=1 the same checks run over fewer rocks: for everyday work, not before a commit.</summary>
    private static readonly bool Quick = Environment.GetEnvironmentVariable("BADROCKS_QUICK") == "1";

    /// <summary>All of them, or one in <paramref name="each"/> in a quick run.</summary>
    public static IEnumerable<T> Some<T>(IEnumerable<T> all, int each) => Quick ? all.Where((_, i) => i % each == 0) : all;

    /// <summary>Every kind in every style. A quick run takes one in four, so that kinds and styles take turns.</summary>
    public static IEnumerable<RockRecipe> Usual => Some(from k in RockKind.All from s in Styles select RockRecipe.Of(k.Id, null, s), 4);

    /// <summary>Every kind from two rock types, and all types in turn.</summary>
    public static IEnumerable<RockRecipe> Types => Some(from i in Enumerable.Range(0, RockKind.All.Length) from j in Enumerable.Range(0, 2) let k = RockKind.All[i] let t = RockType.All[(i + j * 5) % RockType.All.Length] select RockRecipe.Of(k.Id, t.Id, (t.Id.Length & 1) == 0 ? Style.Realistic : Style.Stylized, 11), 5);

    /// <summary>All sliders anywhere, sizes up to three times larger or smaller than usual.</summary>
    public static IEnumerable<RockRecipe> Wild(int each)
    {
        foreach (var (kind, first) in RockKind.All.Select((k, i) => (k, i)))
            for (int i = Quick ? first % each : 0; i < each; i += Quick ? each * 2 : 1)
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
