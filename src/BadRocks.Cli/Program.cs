using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using BadRocks.Cli;
using BadRocks.Core;
using BadRocks.Rendering;
using CoreImage = BadRocks.Core.Image;

CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
try { return Run(args); }
catch (Exception e) when (e is ArgumentException or FormatException or IOException or UnauthorizedAccessException) { Console.Error.WriteLine(e.Message); return 1; }

static int Run(string[] args)
{
    var a = new Arguments(args);
    switch (a.Word(0))
    {
        case "list":
            foreach (var family in RockKind.All.GroupBy(k => k.Family)) { Console.WriteLine(family.Key); foreach (var k in family) Console.WriteLine($"  {k.Id,-16} {k.About}"); }
            Console.WriteLine("Rock types"); foreach (var t in RockType.All) Console.WriteLine($"  {t.Id,-16} {t.About}");
            Console.WriteLine($"Minerals, for crystals and veins\n  {string.Join(", ", Mineral.All.Select(m => m.Id))}");
            Console.WriteLine($"Styles\n  {string.Join(", ", Enum.GetNames<Style>().Select(s => s.ToLowerInvariant()))}");
            return 0;
        case "settings":
        {
            var r = Recipes(a, 1)[0];
            foreach (var p in RockParameters.Numbers.Where(p => p.Applies(r))) Console.WriteLine($"  {p.Key,-12} {p.Get(r),7:0.##}   {p.Min:0.##} to {p.Max:0.##}   {p.Help}");
            return 0;
        }
        case "make":
        {
            foreach (var r in Recipes(a, 1)) Export(r, a.Text("out") ?? "out", Options(a));
            return 0;
        }
        case "batch":
            return Batch(a);
        case "recipe":
        {
            string text = Recipes(a, 1)[0].ToJson();
            if (a.Text("out") is { } path) File.WriteAllText(path, text); else Console.WriteLine(text);
            return 0;
        }
        case "stats":
            Console.WriteLine($"{"",-28}{"triangles by level",-26}{"shown until, m",-26}{"collision",10}{"ms",7}");
            foreach (var r in a.Word(1) is null ? [.. from k in RockKind.All from s in Enum.GetValues<Style>() select RockRecipe.Of(k.Id, null, s)] : Recipes(a, 1))
            {
                var watch = Stopwatch.StartNew();
                var rock = Rock.Generate(r);
                Console.WriteLine($"{r.Name + ", " + r.Style.ToString().ToLowerInvariant(),-38}{string.Join(" / ", rock.Levels.Select(l => l.Triangles)),-24}{string.Join(" / ", rock.Levels.Select(l => l.Until.ToString("0"))),-26}{rock.Body.Count,6}{watch.ElapsedMilliseconds,7}");
            }
            return 0;
        case "picture":
        {
            var recipes = Recipes(a, 1);
            string path = a.Text("out") ?? recipes[0].FileName + ".png";
            using var camera = new Snapshot();
            var pictures = recipes.Select(r => Shot(camera, Rock.Generate(r), a)).ToList();
            Save(path, Sheet(pictures, Math.Min(pictures.Count, a.Number("columns", 4))));
            return 0;
        }
        case "sheet":
            return PictureSheet(a);
        case "cliff":
            return CliffPicture(a);
        case "textures":
        {
            var types = RockType.All.Select(t => t.Id).Concat(["moss", "snow", "vein", "crystal", "lining"]).Where(t => a.Text("rock") is not { } wanted || wanted.Split(',').Contains(t)).ToList();
            int size = a.Number("size", 512);
            var pictures = from s in new[] { Style.Realistic, Style.Stylized } from t in types let x = RockTexture.For(t, s, size)! select a.Has("normal") ? x.Normal : x.Color;
            Save(a.Text("out") ?? "textures.png", Sheet([.. pictures], types.Count));
            return 0;
        }
        case "thumbs":
        {
            // The pictures on the tiles of the app.
            string folder = a.Text("out") ?? "src/BadRocks.App/Assets";
            using var camera = new Snapshot();
            foreach (var p in Preset.All) File.WriteAllBytes(Path.Combine(folder, p.Id + ".png"), camera.Portrait(Rock.Generate(p.Recipe), 192, 128, v => v with { Background = new(0.27f, 0.30f, 0.33f) }).ToPng());
            return 0;
        }
        default:
            Console.WriteLine("""
                badrocks list                              kinds, rock types and styles
                badrocks settings <kind>                   its settings with their usual values
                badrocks make <kind | recipe.json> [...]   writes GLB files
                badrocks batch <batch.json> [--out folder] writes many; docs/format.md shows the file
                badrocks recipe <kind> [--out file]        a recipe to edit
                badrocks stats [<kind>]                    triangles, distances, collision
                badrocks picture <kind> [--out file.png]   a picture; --yaw 0.6 --pitch 0.26 --level 0 --view shaded|wireframe|clay --collision --person --size 640
                                                           ore: --dug free|buried|apart   what shines: --night
                badrocks sheet --kinds a,b --rocks c,d --styles e,f   pictures of all combinations
                badrocks cliff                             five pieces of one family joined
                badrocks textures                          all textures

                What to make:   --rock granite --style realistic|stylized|lowpoly --seed 1 --count 5 --name cave_rock --color #8a7f70 --mineral amethyst
                                --set height=3 --set moss=0.6   any setting, as often as needed
                How to export:  --out folder --godot (collision inside the model) --inside (textures inside) --texture 512|1024|2048 --no-levels --no-collision
                """);
            return a.Word(0) is null or "help" ? 0 : 1;
    }
}

static List<RockRecipe> Recipes(Arguments a, int at)
{
    string what = a.Word(at) ?? throw new ArgumentException("Which kind? 'badrocks list' shows them.");
    RockRecipe r;
    if (File.Exists(what))
    {
        r = RockRecipe.FromJson(File.ReadAllText(what));
        if (a.Text("rock") is { } rock) r = r.With(RockType.Get(rock));
        if (a.Text("style") is { } style) r = r.With(StyleOf(style));
    }
    else if (Preset.All.FirstOrDefault(p => p.Id == what) is { } preset && (RockKind.All.All(k => k.Id != what) || a.Text("rock") is null && a.Text("style") is null))
    {
        r = preset.Recipe;
        if (a.Text("rock") is { } other) r = r.With(RockType.Get(other));
        if (a.Text("style") is { } look) r = r.With(StyleOf(look));
    }
    else r = RockRecipe.Of(what, a.Text("rock"), StyleOf(a.Text("style")));
    if (a.Text("seed") is { } seed) r = r with { Seed = ulong.TryParse(seed, out ulong s) ? s : throw new ArgumentException("A seed is a whole number.") };
    if (a.Text("color") is { } color) r = r with { Color = color };
    foreach (string set in a.All("set"))
    {
        int cut = set.IndexOf('=');
        if (cut < 1 || !float.TryParse(set[(cut + 1)..], NumberStyles.Float, CultureInfo.InvariantCulture, out float v)) throw new ArgumentException($"--set wants name=number, not '{set}'.");
        var p = RockParameters.Get(set[..cut]);
        if (!p.Applies(r)) throw new ArgumentException($"{RockKind.Get(r.Kind).Label} has no setting '{p.Key}'.");
        if (v < p.Min || v > p.Max) throw new ArgumentException($"{p.Key} goes from {p.Min} to {p.Max}.");
        r = p.With(r, v);
    }
    if (a.Text("mineral") is { } mineral) r = r with { Mineral = Mineral.Get(mineral).Id };
    if (a.Text("name") is { } name) r = r with { Name = name };
    return [.. r.Series(a.Number("count", 1))];
}

static Style StyleOf(string? name) => name is null ? Style.Realistic : Enum.TryParse<Style>(name, true, out var s) && Enum.IsDefined(s) ? s : throw new ArgumentException($"There is no style '{name}'. There are: realistic, stylized, lowpoly.");

static ExportOptions Options(Arguments a) => new() { Godot = a.Has("godot"), TexturesInside = a.Has("inside"), Levels = !a.Has("no-levels"), Collision = !a.Has("no-collision"), TextureSize = a.Number("texture", 1024) };

static void Export(RockRecipe r, string folder, ExportOptions options)
{
    var rock = Rock.Generate(r);
    Exporter.Save(rock, folder, options);
    Console.WriteLine($"{r.FileName}: {string.Join(" / ", rock.Levels.Select(l => l.Triangles))} triangles, collision {rock.Body.Count}");
}

// { "out": "rocks", "rocks": [ { "kind": "boulder", "rock": "granite", "style": "stylized", "count": 5, "seed": 1, "name": "...", "set": { "moss": 0.5 } } ] }
static int Batch(Arguments a)
{
    string path = a.Word(1) ?? throw new ArgumentException("Which batch file?");
    if (JsonNode.Parse(File.ReadAllText(path)) is not JsonObject o || o["rocks"] is not JsonArray list) throw new FormatException("A batch file has a list called rocks.");
    string folder = a.Text("out") ?? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, (string?)o["out"] ?? "out");
    var recipes = new List<RockRecipe>();
    foreach (var entry in list.OfType<JsonObject>())
    {
        var words = new List<string> { (string?)entry["kind"] ?? throw new FormatException("Every rock needs a kind.") };
        foreach (string key in new[] { "rock", "style", "seed", "count", "name", "color", "mineral" }) if (entry[key] is { } v) words.AddRange(["--" + key, v.ToString()]);
        if (entry["set"] is JsonObject set) foreach (var (key, v) in set) words.AddRange(["--set", $"{key}={v}"]);
        recipes.AddRange(Recipes(new Arguments([.. words]), 0));
    }
    if (recipes.GroupBy(r => r.FileName).FirstOrDefault(g => g.Count() > 1) is { } twice) throw new ArgumentException($"Two rocks would be written to {twice.Key}.glb. Give one of them a name.");
    foreach (var r in recipes) Export(r, folder, Options(a));
    Console.WriteLine($"{recipes.Count} rocks in {folder}");
    return 0;
}

static CoreImage Shot(Snapshot camera, Rock rock, Arguments a)
{
    int size = a.Number("size", 640);
    return camera.Portrait(rock, size, size * 3 / 4, v => Change(v, rock, a), a.Real("yaw", 0.6f), a.Real("pitch", 0.26f), a.Text("dug") is { } dug ? Enum.Parse<Dug>(dug, true) : Dug.Free);
}

static View Change(View v, Rock rock, Arguments a) => v with
{
    Level = a.Number("level", 0), Collision = a.Has("collision"), Slope = a.Real("slope", 0), Night = a.Has("night"),
    Mode = a.Text("view") is { } mode ? Enum.Parse<ViewMode>(mode, true) : ViewMode.Shaded,
    Person = a.Has("person") ? new Vector3(0, 0, rock.Bounds.Max.Z + 0.5f) : null,
};

static int PictureSheet(Arguments a)
{
    string[] kinds = a.Text("kinds")?.Split(',') ?? [.. RockKind.All.Select(k => k.Id)], rocks = a.Text("rocks")?.Split(',') ?? [""], styles = a.Text("styles")?.Split(',') ?? ["realistic", "stylized", "lowpoly"];
    using var camera = new Snapshot();
    var pictures = new List<CoreImage>();
    foreach (string style in styles)
        foreach (string rock in rocks)
            foreach (string kind in kinds)
            {
                var r = RockRecipe.Of(kind, rock == "" ? null : rock, StyleOf(style), (ulong)a.Number("seed", 1));
                pictures.Add(Shot(camera, Rock.Generate(r), a));
            }
    Save(a.Text("out") ?? "sheet.png", Sheet(pictures, a.Number("columns", kinds.Length)));
    return 0;
}

// Pieces with other seeds, widths and corners, each put to the end of the one before it, as a game would do it.
static int CliffPicture(Arguments a)
{
    var pieces = new[] { ("cliff", 1, 8f, 0f), ("cliff_window", 2, 8f, 45f), ("cliff", 3, 6f, 0f), ("cliff", 4, 8f, -60f), ("sea_cave", 5, 8f, 0f) };
    var scene = Scenes.Row([.. pieces.Select(p => Rock.Generate(RockRecipe.Of(p.Item1, a.Text("rock"), StyleOf(a.Text("style")), (ulong)p.Item2) with { Width = p.Item3, Bend = p.Item4 }))]);
    var (min, max) = Scenes.Bounds(scene);
    using var camera = new Snapshot();
    int size = a.Number("size", 1600);
    Save(a.Text("out") ?? "cliff.png", camera.Take(scene, View.Of(min, max, size, size * 9 / 16, a.Real("yaw", 0.35f), a.Real("pitch", 0.3f), 1.02f) with { Level = a.Number("level", 0), Mode = a.Text("view") is { } mode ? Enum.Parse<ViewMode>(mode, true) : ViewMode.Shaded }).Picture);
    return 0;
}

static CoreImage Sheet(IReadOnlyList<CoreImage> pictures, int columns)
{
    int w = pictures[0].Width, h = pictures[0].Height, rows = (pictures.Count + columns - 1) / columns;
    var sheet = new CoreImage(w * columns, h * rows);
    for (int i = 0; i < pictures.Count; i++) sheet.Paste(pictures[i], i % columns * w, i / columns * h);
    return sheet;
}

static void Save(string path, CoreImage picture)
{
    if (Path.GetDirectoryName(path) is { Length: > 0 } folder) Directory.CreateDirectory(folder);
    File.WriteAllBytes(path, picture.ToPng());
    Console.WriteLine(path);
}

/// <summary>Words, --name value, and --switch.</summary>
internal sealed class Arguments
{
    private static readonly HashSet<string> Switches = ["godot", "inside", "no-levels", "no-collision", "collision", "person", "normal", "night"];
    private static readonly HashSet<string> Named = ["rock", "style", "seed", "count", "name", "color", "mineral", "set", "out", "texture", "size", "yaw", "pitch", "level", "view", "slope", "dug", "columns", "kinds", "rocks", "styles"];
    private readonly List<string> _words = [];
    private readonly List<(string Name, string Value)> _named = [];

    public Arguments(string[] args)
    {
        for (int i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--")) { _words.Add(args[i]); continue; }
            string name = args[i][2..];
            if (Switches.Contains(name)) _named.Add((name, ""));
            else if (!Named.Contains(name)) throw new ArgumentException($"--{name} is not an option. 'badrocks help' lists them.");
            else if (++i < args.Length) _named.Add((name, args[i]));
            else throw new ArgumentException($"--{name} needs a value.");
        }
    }

    public string? Word(int i) => i < _words.Count ? _words[i] : null;
    public bool Has(string name) => _named.Any(n => n.Name == name);
    public string? Text(string name) => _named.LastOrDefault(n => n.Name == name).Value;
    public IEnumerable<string> All(string name) => _named.Where(n => n.Name == name).Select(n => n.Value);
    public float Real(string name, float usual) => Text(name) is not { } t ? usual : float.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : throw new ArgumentException($"--{name} wants a number.");
    public int Number(string name, int usual) => Text(name) is not { } t ? usual : int.TryParse(t, out int v) ? v : throw new ArgumentException($"--{name} wants a whole number.");
}
