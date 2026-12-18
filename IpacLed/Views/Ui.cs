using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using IpacLed.Core;
using Forms = System.Windows.Forms;

namespace IpacLed.Views;

internal static class Ui
{
    /// <summary>onClick may be null when the caller attaches its own handler afterwards (WPF throws on a null handler).</summary>
    public static Button Btn(string text, RoutedEventHandler? onClick, double width = 0)
    {
        var b = new Button { Content = text, Margin = new Thickness(4), Padding = new Thickness(10, 4, 10, 4) };
        if (width > 0) b.Width = width;
        if (onClick != null) b.Click += onClick;
        return b;
    }

    public static TextBlock Lbl(string text, double width = 0)
    {
        var t = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4) };
        if (width > 0) t.Width = width;
        return t;
    }

    public static TextBox Tb(string text, double width)
    {
        return new TextBox
        {
            Text = text, Width = width, Margin = new Thickness(4),
            VerticalContentAlignment = VerticalAlignment.Center
        };
    }

    public static StackPanel Row(params UIElement[] children)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
        foreach (var c in children) p.Children.Add(c);
        return p;
    }

    public static StackPanel Col(params UIElement[] children)
    {
        var p = new StackPanel { Orientation = Orientation.Vertical };
        foreach (var c in children) p.Children.Add(c);
        return p;
    }

    public static GroupBox Group(string header, UIElement content) =>
        new() { Header = header, Content = content, Margin = new Thickness(0, 6, 0, 6), Padding = new Thickness(8) };

    public static ScrollViewer Scroll(UIElement content) =>
        new() { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
}

/// <summary>Hex colour text box with a swatch and a colour picker. "off" or empty means dark.</summary>
internal sealed class ColorBox : StackPanel
{
    public readonly TextBox Box = new() { Width = 80, Margin = new Thickness(4), VerticalContentAlignment = VerticalAlignment.Center };
    readonly Border _swatch = new()
    {
        Width = 22, Height = 22, Margin = new Thickness(2),
        BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1)
    };

    public event Action? Changed;
    bool _loading;

    public ColorBox()
    {
        Orientation = Orientation.Horizontal;
        Children.Add(Box);
        Children.Add(_swatch);
        Children.Add(Ui.Btn("...", (_, _) => Pick(), 28));
        Box.TextChanged += (_, _) =>
        {
            UpdateSwatch();
            if (!_loading) Changed?.Invoke();
        };
    }

    public string Value
    {
        get => Box.Text.Trim();
        set
        {
            _loading = true;
            Box.Text = value;
            _loading = false;
            UpdateSwatch();
        }
    }

    void UpdateSwatch()
    {
        _swatch.Background = ColorUtil.TryParse(Box.Text, out var r, out var g, out var b)
            ? new SolidColorBrush(Color.FromRgb(r, g, b))
            : Brushes.Transparent;
    }

    void Pick()
    {
        using var dialog = new Forms.ColorDialog { FullOpen = true };
        if (dialog.ShowDialog() == Forms.DialogResult.OK)
            Box.Text = $"#{dialog.Color.R:X2}{dialog.Color.G:X2}{dialog.Color.B:X2}";
    }
}
