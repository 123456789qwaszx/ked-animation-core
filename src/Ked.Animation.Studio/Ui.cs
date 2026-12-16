using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Ked.Animation.Studio;

internal static class Ui
{
    internal const string SurfaceColor = "#1C222D", Deep = "#141922", Ink = "#E7EBF5", Quiet = "#9EADC2",
        Accent = "#66E2C6", Active = "#254841", ButtonFill = "#2B3341", Orange = "#FF997D";
    private static readonly Dictionary<string, IBrush> Palette = [];
    internal static IBrush Brush(string hex)
    {
        if (!Palette.TryGetValue(hex, out var brush)) Palette[hex] = brush = SolidColorBrush.Parse(hex).ToImmutable();
        return brush;
    }

    internal static TextBlock Label(string text, string color = Ink, double size = 13, bool bold = false) =>
        new()
        {
            Text = text,
            Foreground = Brush(color),
            FontSize = size,
            TextTrimming = TextTrimming.CharacterEllipsis,
            FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal,
            VerticalAlignment = VerticalAlignment.Center
        };

    internal static StackPanel Across(params Control[] controls)
    {
        var stack = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
        stack.Children.AddRange(controls);
        return stack;
    }

    internal static Grid Line(string columns, params Control[] controls)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions(columns) };
        for (int i = 0; i < controls.Length; i++)
        {
            Grid.SetColumn(controls[i], i);
            grid.Children.Add(controls[i]);
        }
        return grid;
    }

    internal static Grid Rows(string rows, params Control[] controls)
    {
        var grid = new Grid { RowDefinitions = new RowDefinitions(rows) };
        for (int i = 0; i < controls.Length; i++)
        {
            Grid.SetRow(controls[i], i);
            grid.Children.Add(controls[i]);
        }
        return grid;
    }

    internal static Border Box(Control content, string background = SurfaceColor, double x = 12, double y = 0) =>
        new() { Child = content, Background = Brush(background), Padding = new Thickness(x, y) };

    internal static Button Btn(string title, Action action, string? tip = null, string background = ButtonFill, string foreground = Ink)
    {
        var b = new Button
        {
            Content = title,
            Background = Brush(background),
            Foreground = Brush(foreground),
            BorderThickness = new Thickness(0),
            FontSize = 12,
            Padding = new Thickness(9, 4),
            MinHeight = 0,
            Height = 29,
            CornerRadius = new CornerRadius(5),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        if (tip != null) ToolTip.SetTip(b, tip);
        b.Click += (_, _) => action();
        return b;
    }

    internal static void Highlight(Button button, bool selected)
    {
        button.Background = Brush(selected ? Active : ButtonFill);
        button.Foreground = Brush(selected ? Accent : Ink);
    }
}
