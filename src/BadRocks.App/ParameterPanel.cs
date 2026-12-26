using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using BadRocks.Core;

namespace BadRocks.App;

/// <summary>A row per entry in <see cref="RockParameters"/>, so new settings show up without touching the UI.</summary>
public sealed class ParameterPanel : StackPanel
{
    private const string LockIcon = "M4 6V4a4 4 0 0 1 8 0v2h1v9H3V6h1zm2 0h4V4a2 2 0 0 0-4 0v2z";
    private static readonly string[] Open = ["Size", "Shape", "Surface"];
    private readonly List<Action<RockRecipe>> _refresh = [];
    private bool _updating;

    public void Bind(EditorSession session)
    {
        foreach (var group in RockParameters.Numbers.GroupBy(p => p.Group))
        {
            var rows = new StackPanel { Spacing = 2 };
            foreach (var p in group) rows.Children.Add(Row(session, p));
            if (group.Key == "Surface") rows.Children.Add(ColorRow(session));
            var expander = new Expander { Header = group.Key, Content = rows, IsExpanded = Open.Contains(group.Key) };
            _refresh.Add(r => expander.IsVisible = group.Any(p => p.Applies(r)));
            Children.Add(expander);
        }
        session.RecipeChanged += () =>
        {
            _updating = true;
            foreach (var refresh in _refresh) refresh(session.Recipe);
            _updating = false;
        };
    }

    private Grid Row(EditorSession session, NumberParameter p)
    {
        if (p is { Min: 0, Max: 1, Step: 1 })
        {
            var tick = new CheckBox { MinHeight = 0 };
            AutomationProperties.SetName(tick, p.Label);
            tick.IsCheckedChanged += (_, _) => { if (!_updating) session.Edit(p.Key, r => p.With(r, tick.IsChecked == true ? 1 : 0)); };
            var line = Cells(p.Label, p.Help, tick, new Panel());
            _refresh.Add(r => { tick.IsChecked = p.Get(r) > 0; line.IsVisible = p.Applies(r); });
            return line;
        }
        int decimals = p.Step >= 1 ? 0 : 2;
        // From a cobble to a cliff on one slider: every centimetre along it multiplies the value.
        bool even = p.Min <= 0 || p.Max / p.Min < 60;
        double To(float v) => even ? v : Math.Log(v);
        float From(double v) => even ? (float)v : (float)Math.Exp(v);
        float Tidy(float v) => p.Step >= 1 ? MathF.Round(v / p.Step) * p.Step : MathF.Round(v / (v < 1 || even ? 0.01f : 0.05f)) * (v < 1 || even ? 0.01f : 0.05f);

        double range = To(p.Max) - To(p.Min);
        var slider = new Slider { Minimum = To(p.Min), Maximum = To(p.Max), SmallChange = even ? p.Step : range / 100, LargeChange = even ? p.Step * 5 : range / 20 };
        AutomationProperties.SetName(slider, p.Label);
        var box = new NumericUpDown
        {
            Minimum = (decimal)p.Min, Maximum = (decimal)p.Max, Increment = (decimal)p.Step, FormatString = "F" + decimals, ShowButtonSpinner = false, NumberFormat = NumberFormatInfo.InvariantInfo,
            MinWidth = 0, MinHeight = 24, Height = 24, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(6, 2), Margin = new Thickness(6, 0, 0, 0),
        };
        AutomationProperties.SetName(box, p.Label + " value");
        void Changed(float v) { if (!_updating) session.Edit(p.Key, r => p.With(r, Math.Clamp(Tidy(v), p.Min, p.Max))); }
        slider.ValueChanged += (_, e) => Changed(From(e.NewValue));
        box.ValueChanged += (_, e) => { if (e.NewValue is { } v) Changed((float)v); };
        var row = Cells(p.Label, p.Help, slider, box);
        if (p.Shuffles) Place(row, Lock(session, p.Key, p.Label), 3);
        _refresh.Add(r =>
        {
            float v = p.Get(r);
            slider.Value = To(v);
            box.Value = Math.Clamp(Math.Round((decimal)v, decimals), (decimal)p.Min, (decimal)p.Max);
            row.IsVisible = p.Applies(r);
        });
        return row;
    }

    private Grid ColorRow(EditorSession session)
    {
        var picker = new ColorPicker { IsAlphaEnabled = false, HorizontalAlignment = HorizontalAlignment.Stretch, Height = 26 };
        AutomationProperties.SetName(picker, "Own colour");
        var clear = new Button { Content = "Clear", Padding = new Thickness(6, 2), Margin = new Thickness(6, 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Stretch };
        ToolTip.SetTip(clear, "Back to the colour of the rock type");
        picker.ColorChanged += (_, e) => { if (!_updating) session.Edit("color", r => r with { Color = $"#{e.NewColor.R:x2}{e.NewColor.G:x2}{e.NewColor.B:x2}" }); };
        clear.Click += (_, _) => session.Edit("color", r => r with { Color = "" });
        _refresh.Add(r =>
        {
            clear.IsVisible = r.Color != "";
            picker.Opacity = r.Color == "" ? 0.55 : 1;
            picker.Color = Color.TryParse(r.Color, out var own) ? own : Color.FromUInt32(0xFF000000 | (uint)RockType.Get(r.Rock).Light);
        });
        return Cells("Own colour", "Your own colour in place of the one of the rock type", picker, clear);
    }

    private static Grid Cells(string label, string help, Control input, Control extra)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("104,*,62,26"), Margin = new Thickness(0, 1), Background = Brushes.Transparent };
        ToolTip.SetTip(grid, help);
        Place(grid, new TextBlock { Text = label, TextTrimming = TextTrimming.CharacterEllipsis }, 0);
        Place(grid, input, 1);
        Place(grid, extra, 2);
        return grid;
    }

    private static void Place(Grid grid, Control c, int column)
    {
        c.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(c, column);
        grid.Children.Add(c);
    }

    public static ToggleButton Lock(EditorSession session, string key, string label)
    {
        var button = new ToggleButton { Classes = { "lock" }, Content = new PathIcon { Data = Geometry.Parse(LockIcon) }, HorizontalAlignment = HorizontalAlignment.Right };
        ToolTip.SetTip(button, $"Keep {label.ToLowerInvariant()} when shuffling");
        AutomationProperties.SetName(button, "Lock " + label);
        button.IsCheckedChanged += (_, _) => { if (button.IsChecked == true) session.Locked.Add(key); else session.Locked.Remove(key); };
        return button;
    }
}
