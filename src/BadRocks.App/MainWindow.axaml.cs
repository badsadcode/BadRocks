using System.Numerics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using BadRocks.Core;
using BadRocks.Rendering;

namespace BadRocks.App;

public sealed partial class MainWindow : Window
{
    private static readonly FilePickerFileType RecipeType = new("BadRocks recipe") { Patterns = ["*.rock.json", "*.json"] };
    private static readonly (float Yaw, float Pitch)[] Views = [(0.6f, 0.26f), (0, 0.08f), (MathF.PI / 2, 0.08f), (MathF.PI, 0.08f), (0, 1.5f)];

    private readonly EditorSession _session = new();
    private readonly List<(Button Tile, Preset Preset)> _presets = [];
    private readonly Dictionary<string, TextBlock> _facts = [], _factLabels = [];
    private string? _folder;
    private bool _updating, _closing;
    private FrameStats _stats;

    public MainWindow() : this(null) { }

    public MainWindow(string? file)
    {
        InitializeComponent();
        BuildPresets();
        foreach (string fact in new[] { "Drawn", "Levels", "Shown up to", "Collision", "Size", "In the ground", "Chunks", "Material" }) AddFact(fact);
        Parameters.Bind(_session);
        SeedLock.Content = ParameterPanel.Lock(_session, "seed", "Seed");
        TypeList.ItemsSource = RockType.All.Select(t => t.Label).ToList();

        NameBox.TextChanged += (_, _) => { if (!_updating) _session.Edit("name", r => r with { Name = NameBox.Text ?? "" }); };
        SeedBox.ValueChanged += (_, e) => { if (!_updating && e.NewValue is { } v) _session.Edit("seed", r => r with { Seed = (ulong)v }); };
        MineralList.ItemsSource = Mineral.All.Select(m => m.Label).ToList();
        MineralList.SelectionChanged += (_, _) => { if (!_updating && MineralList.SelectedIndex >= 0) _session.Edit("mineral", r => r with { Mineral = Mineral.All[MineralList.SelectedIndex].Id }); };
        TypeList.SelectionChanged += (_, _) => { if (!_updating && TypeList.SelectedIndex >= 0) _session.Use(RockType.All[TypeList.SelectedIndex]); };
        StyleList.SelectionChanged += (_, _) => { if (!_updating && StyleList.SelectedIndex >= 0) _session.Use((Core.Style)StyleList.SelectedIndex); };
        UndoButton.Click += (_, _) => _session.Undo();
        RedoButton.Click += (_, _) => _session.Redo();
        ShuffleButton.Click += (_, _) => _session.Shuffle();
        SurpriseButton.Click += (_, _) => _session.Surprise();
        OpenButton.Click += (_, _) => Try(Open);
        SaveButton.Click += (_, _) => Try(async () => { await Save(); });
        ExportNowButton.Click += (_, _) => Try(Export);

        Button[] views = [QuarterButton, FrontButton, SideButton, BackButton, TopButton];
        for (int i = 0; i < views.Length; i++) { var (yaw, pitch) = Views[i]; views[i].Click += (_, _) => { View.Frame(yaw, pitch); View.Focus(); }; }
        RowButton.IsCheckedChanged += (_, _) => _session.Count = RowButton.IsChecked == true ? 5 : 1;
        ShowPerson.IsCheckedChanged += (_, _) => PlacePerson();
        ShowCollision.IsCheckedChanged += (_, _) => View.Change(v => v with { Collision = ShowCollision.IsChecked == true });
        ShowNight.IsCheckedChanged += (_, _) => View.Change(v => v with { Night = ShowNight.IsChecked == true });
        LevelList.SelectionChanged += (_, _) => View.Change(v => v with { Level = LevelList.SelectedIndex - 1 });
        ModeList.SelectionChanged += (_, _) => View.Change(v => v with { Mode = (ViewMode)ModeList.SelectedIndex });
        SlopeSlider.ValueChanged += (_, e) => { SlopeLabel.Text = $"Ground, {e.NewValue:0}°"; View.Change(v => v with { Slope = (float)e.NewValue }); };

        DugList.SelectionChanged += (_, _) => ShowRocks();

        View.Drawn += stats => { _stats = stats; ShowStats(); };
        View.Failed += Status;
        _session.RecipeChanged += ShowRecipe;
        _session.RocksChanged += ShowRocks;
        _session.Failed += e => Status("This rock cannot be made: " + e.Message);
        AddHandler(KeyDownEvent, Shortcut, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        _session.Start();
        if (file is not null) Try(() => { OpenFile(file); return Task.CompletedTask; });
        Opened += (_, _) => View.Focus();
    }

    private void BuildPresets()
    {
        foreach (var group in Preset.All.GroupBy(p => RockKind.Get(p.Recipe.Kind).Family))
        {
            var grid = new UniformGrid { Columns = 3 };
            PresetList.Children.Add(new TextBlock { Text = group.Key, Classes = { "muted" }, Margin = new Thickness(3, 6, 0, 1) });
            PresetList.Children.Add(grid);
            foreach (var p in group) AddTile(grid, p);
        }
    }

    private void AddTile(UniformGrid grid, Preset p)
    {
        var tile = new Button { Classes = { "tile" } };
        using var picture = AssetLoader.Open(new Uri($"avares://BadRocks/Assets/{p.Id}.png"));
        tile.Content = new StackPanel { Children = { new Avalonia.Controls.Image { Source = new Bitmap(picture), Height = 58 }, new TextBlock { Text = p.Label, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 1) } } };
        ToolTip.SetTip(tile, RockKind.Get(p.Recipe.Kind).About);
        AutomationProperties.SetName(tile, p.Label);
        // The chosen style stays.
        tile.Click += (_, _) => _session.Open(p.Recipe.With(_session.Recipe.Style));
        grid.Children.Add(tile);
        _presets.Add((tile, p));
    }

    private void AddFact(string name)
    {
        int row = _facts.Count;
        Facts.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        var label = new TextBlock { Text = name, Classes = { "muted" }, Margin = new Thickness(0, 1, 10, 1) };
        var value = new TextBlock { HorizontalAlignment = HorizontalAlignment.Right, TextAlignment = Avalonia.Media.TextAlignment.Right, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        Grid.SetRow(label, row); Grid.SetRow(value, row); Grid.SetColumn(value, 1);
        Facts.Children.Add(label); Facts.Children.Add(value);
        _facts[name] = value;
        _factLabels[name] = label;
    }

    private void ShowRecipe()
    {
        _updating = true;
        var r = _session.Recipe;
        if (NameBox.Text != r.Name) NameBox.Text = r.Name;
        SeedBox.Value = r.Seed;
        TypeList.SelectedIndex = Array.FindIndex(RockType.All, t => t.Id == r.Rock);
        StyleList.SelectedIndex = (int)r.Style;
        MineralList.SelectedIndex = Array.FindIndex(Mineral.All, m => m.Id == r.Mineral);
        MineralLabel.IsVisible = MineralList.IsVisible = RockKind.Get(r.Kind).HasMineral(r);
        DugLabel.IsVisible = DugList.IsVisible = RockKind.Get(r.Kind).Mined;
        SlopeLabel.IsVisible = SlopeSlider.IsVisible = !RockKind.Get(r.Kind).Mined;
        UndoButton.IsEnabled = _session.CanUndo;
        RedoButton.IsEnabled = _session.CanRedo;
        Title = $"{(_session.Unsaved ? "● " : "")}{r.Name} · BadRocks";
        AboutText.Text = $"{RockKind.Get(r.Kind).About}.\n\n{RockType.Get(r.Rock).Label}: {RockType.Get(r.Rock).About}.";
        foreach (var (tile, p) in _presets) tile.Classes.Set("chosen", p.Recipe.Name == r.Name && p.Recipe.Kind == r.Kind);
        _updating = false;
    }

    private IReadOnlyList<Placed> Scene() => Scenes.Row(_session.Rocks, (Dug)DugList.SelectedIndex);

    private void ShowRocks()
    {
        if (_session.Rocks.Count == 0) return;
        View.Show(Scene());
        PlacePerson();
        var rock = _session.Rocks[0];
        var size = rock.Bounds.Max - rock.Bounds.Min;
        _facts["Levels"].Text = string.Join(" / ", rock.Levels.Select(l => l.Triangles));
        _facts["Shown up to"].Text = string.Join(" / ", rock.Levels.Select(l => l.Until < 10 ? l.Until.ToString("0.#") : l.Until.ToString("0"))) + " m";
        _facts["Collision"].Text = $"{rock.Body.Count} triangles, {(rock.Convex ? "convex" : "to walk on")}";
        _facts["Size"].Text = $"{size.X:0.##} x {(rock.Kind.Mined ? size.Y : rock.Bounds.Max.Y):0.##} x {size.Z:0.##} m";
        _facts["In the ground"].Text = $"{rock.Buried:0.##} m{(rock.Kind.Mined ? "" : $", for slopes to {rock.Recipe.Slope:0}°")}";
        _facts["Chunks"].Text = rock.Kind.Mined ? $"{rock.Chunks.Count}, together {rock.Chunks.Sum(c => c.Look.Triangles)} triangles" : "";
        _factLabels["Chunks"].IsVisible = _facts["Chunks"].IsVisible = rock.Kind.Mined;
        _facts["Material"].Text = rock.Recipe.Style == Core.Style.LowPoly ? "one, without textures" : $"shared by all {RockType.Get(rock.Recipe.Rock).Label.ToLowerInvariant()}";
        Status("");
    }

    private void PlacePerson()
    {
        if (_session.Rocks.Count == 0) return;
        var (min, max) = Scenes.Bounds(Scene());
        View.Change(v => v with { Person = ShowPerson.IsChecked == true ? new Vector3(min.X - 0.5f, 0, (min.Z + max.Z) / 2 + (max.Z - min.Z) * 0.3f) : null });
    }

    private void ShowStats() => _facts["Drawn"].Text = $"{_stats.Triangles} triangles, {(_session.Rocks.Count == 1 ? _session.Rocks[0].Kind.Mined && DugList.SelectedIndex == 2 ? "in chunks" : $"level {_stats.Level}" : $"{_session.Rocks.Count} rocks")}";

    private void Status(string text) => StatusText.Text = text;

    private void Shortcut(object? sender, KeyEventArgs e)
    {
        bool typing = FocusManager?.GetFocusedElement() is TextBox;
        if (e.KeyModifiers == KeyModifiers.None && !typing && e.Key is >= Key.D1 and <= Key.D5) { var (yaw, pitch) = Views[e.Key - Key.D1]; View.Frame(yaw, pitch); e.Handled = true; return; }
        if (!e.KeyModifiers.HasFlag(KeyModifiers.Control)) return;
        bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        e.Handled = true;
        switch (e.Key)
        {
            // In a text box these belong to the text.
            case Key.Z when !typing: if (shift) _session.Redo(); else _session.Undo(); break;
            case Key.Y when !typing: _session.Redo(); break;
            case Key.O: Try(Open); break;
            case Key.S: Try(async () => { await Save(); }); break;
            case Key.E: ExportButton.Flyout!.ShowAt(ExportButton); break;
            case Key.R: if (shift) _session.Surprise(); else _session.Shuffle(); break;
            default: e.Handled = false; break;
        }
    }

    // ---------------------------------------------------------------- files

    private async void Try(Func<Task> action)
    {
        try { await action(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or ArgumentException) { Status(e.Message); }
    }

    private async Task<IStorageFolder?> StartFolder() => _folder is null ? null : await StorageProvider.TryGetFolderFromPathAsync(_folder);

    private void OpenFile(string path)
    {
        _session.Open(RockRecipe.FromJson(File.ReadAllText(path)));
        _folder = Path.GetDirectoryName(Path.GetFullPath(path));
        Status("Opened " + Path.GetFileName(path));
    }

    private async Task Open()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Open recipe", SuggestedStartLocation = await StartFolder(), FileTypeFilter = [RecipeType] });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path) OpenFile(path);
    }

    private async Task<bool> Save()
    {
        var recipe = _session.Recipe;
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions { Title = "Save recipe", SuggestedStartLocation = await StartFolder(), SuggestedFileName = recipe.FileName + ".rock.json", FileTypeChoices = [RecipeType] });
        if (file?.TryGetLocalPath() is not { } path) return false;
        await File.WriteAllTextAsync(path, recipe.ToJson());
        _folder = Path.GetDirectoryName(path);
        _session.MarkSaved(recipe);
        Status("Saved " + Path.GetFileName(path));
        return true;
    }

    private async Task Export()
    {
        var options = new ExportOptions
        {
            Levels = LevelsBox.IsChecked == true, Collision = CollisionBox.IsChecked == true || GodotBox.IsChecked == true, Godot = GodotBox.IsChecked == true,
            TexturesInside = InsideBox.IsChecked == true, TextureSize = 512 << TextureList.SelectedIndex,
        };
        int count = (int)(CountBox.Value ?? 1);
        ExportButton.Flyout!.Hide();
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Choose a folder for the GLB files", SuggestedStartLocation = await StartFolder() });
        if (folders.Count == 0 || folders[0].TryGetLocalPath() is not { } folder) return;
        _folder = folder;
        var recipe = _session.Recipe;
        Status("Exporting…");
        var written = await Task.Run(() => recipe.Series(count).SelectMany(r => Exporter.Save(r, folder, options)).Distinct().ToList());
        Status($"Exported {written.Count} files, {written.Sum(p => new FileInfo(p).Length) / 1024} KB, to {folder}");
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (_closing || !_session.Unsaved || e.CloseReason == WindowCloseReason.OSShutdown) return;
        e.Cancel = true;
        var save = new Button { Content = "Save recipe", Classes = { "primary" } };
        var drop = new Button { Content = "Close without saving" };
        var stay = new Button { Content = "Keep editing" };
        var dialog = new Window
        {
            Title = "BadRocks", SizeToContent = SizeToContent.WidthAndHeight, CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Background,
            Content = new StackPanel { Margin = new Thickness(22), Spacing = 18, Children = { new TextBlock { Text = $"Save the changes to {_session.Recipe.Name}?" }, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { save, drop, stay } } } },
        };
        save.Click += (_, _) => { dialog.Close(); Try(async () => { if (await Save()) { _closing = true; Close(); } }); };
        drop.Click += (_, _) => { _closing = true; dialog.Close(); Close(); };
        stay.Click += (_, _) => dialog.Close();
        _ = dialog.ShowDialog(this);
    }
}
