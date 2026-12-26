using BadRocks.Core;

namespace BadRocks.App;

/// <summary>The document: current recipe, undo history, locks and the generated rocks. Knows nothing about controls.</summary>
public sealed class EditorSession
{
    private readonly Stack<RockRecipe> _undo = new(), _redo = new();
    private string? _lastEdit;
    private DateTime _lastEditTime;
    private bool _busy, _dirty;
    private int _count = 1;

    /// <summary>What Surprise me varies: the last preset or file, so a cobble stays a cobble.</summary>
    private RockRecipe _base = Preset.All[0].Recipe;

    public RockRecipe Recipe { get; private set; } = Preset.All[0].Recipe;
    /// <summary>The recipe as last saved, opened or taken from a preset.</summary>
    public RockRecipe Saved { get; private set; } = Preset.All[0].Recipe;
    /// <summary>The rock, and behind it those with the next seeds if more than one is wanted.</summary>
    public IReadOnlyList<Rock> Rocks { get; private set; } = [];
    /// <summary>Settings that Surprise me must leave alone.</summary>
    public HashSet<string> Locked { get; } = [];
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public bool Unsaved => Recipe != Saved;

    /// <summary>How many seeds in a row to show.</summary>
    public int Count { get => _count; set { if (_count == value) return; _count = value; _ = Regenerate(); } }

    /// <summary>The recipe was edited or replaced.</summary>
    public event Action? RecipeChanged;
    public event Action? RocksChanged;
    public event Action<Exception>? Failed;

    /// <summary>Applies one edit. Quick repeats of the same edit (dragging a slider) become one undo step.</summary>
    public void Edit(string key, Func<RockRecipe, RockRecipe> change)
    {
        var next = change(Recipe);
        if (next == Recipe) return;
        var now = DateTime.UtcNow;
        if (key != _lastEdit || now - _lastEditTime > TimeSpan.FromSeconds(1)) _undo.Push(Recipe);
        (_lastEdit, _lastEditTime) = (key, now);
        _redo.Clear();
        Set(next);
    }

    /// <summary>An edit that is always its own undo step.</summary>
    public void Replace(RockRecipe recipe)
    {
        _lastEdit = null;
        Edit("", _ => recipe);
        _lastEdit = null;
    }

    /// <summary>A preset or a file becomes the new starting point.</summary>
    public void Open(RockRecipe recipe)
    {
        Saved = _base = recipe;
        Replace(recipe);
        RecipeChanged?.Invoke();
    }

    public void MarkSaved(RockRecipe recipe)
    {
        Saved = recipe;
        RecipeChanged?.Invoke();
    }

    /// <summary>Another rock type, with its own way of breaking and wearing.</summary>
    public void Use(RockType type)
    {
        _base = _base.With(type);
        Replace(Recipe.With(type));
    }

    public void Use(Style style)
    {
        _base = _base.With(style);
        Replace(Recipe.With(style));
    }

    public void Shuffle() => Replace(Recipe with { Seed = NewSeed() });

    /// <summary>New random values for everything that is not locked, around those of the last preset or file.</summary>
    public void Surprise()
    {
        var random = Random.Shared;
        var next = Recipe with { Seed = NewSeed() };
        foreach (var p in RockParameters.Numbers)
        {
            if (!p.Shuffles || Locked.Contains(p.Key) || !p.Applies(next)) continue;
            float usual = p.Get(_base), roll = random.NextSingle() + random.NextSingle() - 1; // small changes are likelier
            // Lengths change in proportion, shares by up to a third of the slider.
            float reach = p.Max > 1 ? usual * 0.45f : 0.35f;
            // Moss and pits appear only where there were some, or every rock would end up green and full of holes.
            if (usual == 0) continue;
            next = p.With(next, Math.Clamp(usual + roll * reach, p.Min, p.Max));
        }
        Replace(next);
    }

    private ulong NewSeed() => Locked.Contains("seed") ? Recipe.Seed : (ulong)Random.Shared.Next(1, 1_000_000);

    public void Undo() => Step(_undo, _redo);
    public void Redo() => Step(_redo, _undo);
    public void Start() => Set(Recipe);

    private void Step(Stack<RockRecipe> from, Stack<RockRecipe> to)
    {
        if (!from.TryPop(out var recipe)) return;
        to.Push(Recipe);
        _lastEdit = null;
        Set(recipe);
    }

    private void Set(RockRecipe recipe)
    {
        bool visible = Rocks.Count == 0 || recipe with { Name = "" } != Recipe with { Name = "" };
        Recipe = recipe;
        RecipeChanged?.Invoke();
        if (visible) _ = Regenerate();
    }

    /// <summary>Generates off the UI thread. While one is running, newer edits collapse into a single rerun.</summary>
    private async Task Regenerate()
    {
        _dirty = true;
        if (_busy) return;
        _busy = true;
        try
        {
            while (_dirty)
            {
                _dirty = false;
                var (recipe, count) = (Recipe, Count);
                try
                {
                    Rocks = await Task.Run(() => Enumerable.Range(0, count).Select(i => Rock.Generate(recipe with { Seed = recipe.Seed + (ulong)i })).ToList());
                    RocksChanged?.Invoke();
                }
                catch (Exception e) { Failed?.Invoke(e); }
            }
        }
        finally { _busy = false; }
    }
}
