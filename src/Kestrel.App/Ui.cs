using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Documents;

namespace Kestrel.App;

/// <summary>Small building blocks for the screens made in code: pop-outs, labels, keycaps, the colour picker.</summary>
public static class Ui
{
    public static Brush R(string key) => (Brush)Application.Current.Resources[key];
    public static Style S(string key) => (Style)Application.Current.Resources[key];
    public static FontFamily Icons => (FontFamily)Application.Current.Resources["IconFont"];
    public static FontFamily Mono => (FontFamily)Application.Current.Resources["MonoFont"];
    public static double Caption => (double)Application.Current.Resources["CaptionSize"];

    /// <summary>A pop-out under <paramref name="anchor"/>: panel colour, strong border, soft shadow; closes on a click outside or Esc.</summary>
    public static Popup Pop(FrameworkElement anchor, UIElement content, double width, PlacementMode place = PlacementMode.Bottom)
    {
        var card = new Border
        {
            Child = content, Width = width, Background = R("Panel"), BorderBrush = R("Line2"), BorderThickness = new Thickness(1),
            CornerRadius = (CornerRadius)Application.Current.Resources["Rp"], Padding = new Thickness(14, 12, 14, 14), Margin = new Thickness(10, 4, 10, 14),
            Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = 0.45 },
        };
        TextElement.SetForeground(card, R("Text"));
        TextElement.SetFontFamily(card, (FontFamily)Application.Current.Resources["AppFont"]);
        TextElement.SetFontSize(card, (double)Application.Current.Resources["BaseSize"]);
        var p = new Popup { Child = card, PlacementTarget = anchor, Placement = place, StaysOpen = false, AllowsTransparency = true, PopupAnimation = PopupAnimation.Fade, Focusable = true };
        card.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape && !e.Handled) { p.IsOpen = false; e.Handled = true; } };
        return p;
    }

    public static TextBlock Title(string t) => new() { Text = t, FontWeight = FontWeights.Bold, FontSize = (double)Application.Current.Resources["TitleSize"], Margin = new Thickness(0, 0, 0, 2) };
    public static TextBlock Head(string t) => new() { Text = t, FontWeight = FontWeights.SemiBold, Foreground = R("Sec"), FontSize = Caption, Margin = new Thickness(0, 12, 0, 6) };
    public static TextBlock Note(string t) => new() { Text = t, Foreground = R("Faint"), FontSize = Caption, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 6) };
    public static TextBlock Text(string t, string brush = "Text") => new() { Text = t, Foreground = R(brush), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };

    public static Border Keycap(string key, Color? colour = null, bool clear = false)
    {
        var b = new Border { Style = S("Keycap"), VerticalAlignment = VerticalAlignment.Center };
        if (clear) b.Background = Brushes.Transparent;
        if (colour is { } c) b.BorderBrush = new SolidColorBrush(c);
        b.Child = new TextBlock { Text = key, FontFamily = Mono, FontSize = 11, Foreground = colour is { } c2 ? new SolidColorBrush(c2) : R("Text"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        return b;
    }

    public static Button Btn(string label, Action click, string? style = null, string? tip = null)
    {
        var b = new Button { Content = label, ToolTip = tip };
        if (style is not null) b.Style = S(style);
        b.Click += (_, _) => click();
        return b;
    }

    public static Button IconBtn(string glyph, Action click, string tip, string? brush = null)
    {
        var b = new Button { Content = glyph, Style = S("Icon"), ToolTip = tip };
        if (brush is not null) b.Foreground = R(brush);
        b.Click += (_, _) => click();
        return b;
    }

    public static CheckBox Check(string label, bool on, Action<bool> set, string? tip = null)
    {
        var c = new CheckBox { Content = label, IsChecked = on, Margin = new Thickness(0, 3, 14, 3), ToolTip = tip, VerticalContentAlignment = VerticalAlignment.Center };
        c.Foreground = R("Text");
        c.Click += (_, _) => set(c.IsChecked == true);
        return c;
    }

    /// <summary>A chip: a small rounded label, optionally with ✕ to clear it.</summary>
    public static Border Chip(string text, Action? clear, string? tip = null, Color? colour = null)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, Foreground = colour is { } c ? new SolidColorBrush(c) : R("Text") });
        var b = new Border { Background = R("Raised"), BorderBrush = colour is { } c2 ? new SolidColorBrush(c2) : R("Line2"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(10, 2, clear is null ? 10 : 4, 2), Margin = new Thickness(0, 2, 6, 2), ToolTip = tip, Child = row };
        if (clear is not null)
        {
            var x = new Button { Content = "", Style = S("Icon"), Width = 20, Height = 20, FontSize = 9, Margin = new Thickness(4, 0, 0, 0), ToolTip = "Clear this" };
            x.Click += (_, _) => clear();
            row.Children.Add(x);
        }
        return b;
    }

    /// <summary>A colour swatch button that opens the picker: the category colours, and a hex field.</summary>
    public static Button Swatch(string hex, Action<string> set, string tip = "Change the colour")
    {
        var b = new Button { Width = 22, Height = 22, Padding = new Thickness(0), ToolTip = tip, Background = Brush(hex), BorderBrush = R("Line2") };
        b.Click += (_, _) => PickColour(b, hex, h => { b.Background = Brush(h); hex = h; set(h); });
        return b;
    }

    public static SolidColorBrush Brush(string hex) { var s = new SolidColorBrush(Looks.ToColor(hex)); s.Freeze(); return s; }

    public static void PickColour(FrameworkElement anchor, string current, Action<string> set)
    {
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock { Text = "Colour", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
        var wrap = new WrapPanel();
        Popup? pop = null;
        foreach (var c in Looks.Category.Concat(new[] { "#52d39a", "#f2b64c", "#f0616d", "#ececee", "#7d7d84" }))
        {
            var sw = new Button { Width = 26, Height = 26, Margin = new Thickness(0, 0, 6, 6), Background = Brush(c), BorderBrush = string.Equals(c, current, StringComparison.OrdinalIgnoreCase) ? R("Text") : R("Line2"), ToolTip = c, Padding = new Thickness(0) };
            string pick = c;
            sw.Click += (_, _) => { set(pick); if (pop is not null) pop.IsOpen = false; };
            wrap.Children.Add(sw);
        }
        stack.Children.Add(wrap);
        var row = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
        var hexBox = new TextBox { Text = current, FontFamily = Mono, Width = 110 };
        var apply = Btn("Use", () => { }, "Primary");
        apply.Margin = new Thickness(8, 0, 0, 0);
        var err = new TextBlock { Foreground = R("Danger"), FontSize = Caption, Margin = new Thickness(0, 4, 0, 0) };
        void Use()
        {
            string h = hexBox.Text.Trim(); if (!h.StartsWith('#')) h = "#" + h;
            if (!Looks.IsColour(h)) { err.Text = "Write a colour as #rrggbb, for example #9b86ff."; return; }
            set(h.ToLowerInvariant()); if (pop is not null) pop.IsOpen = false;
        }
        apply.Click += (_, _) => Use();
        hexBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Use(); e.Handled = true; } };
        DockPanel.SetDock(apply, Dock.Right); row.Children.Add(apply);
        row.Children.Add(hexBox);
        stack.Children.Add(row);
        stack.Children.Add(err);
        pop = Pop(anchor, stack, 230);
        pop.IsOpen = true;
    }

    /// <summary>Asks for a line of text in an in-app dialog. Null when cancelled.</summary>
    public static string? Ask(Window owner, string title, string text, string value, string action, Func<string, string?>? check = null) => Dialog.AskText(owner, title, text, value, action, check);
}
