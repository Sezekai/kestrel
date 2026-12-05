using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Kestrel.App;

/// <summary>Kestrel's own dialogs (never Windows pop-ups): a title, a sentence, and the actions on the right.</summary>
public static class Dialog
{
    public static bool Ask(Window owner, string title, string text, string action, bool danger)
    {
        var w = new Window
        {
            Owner = owner, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, AllowsTransparency = true, Background = Brushes.Transparent,
            SizeToContent = SizeToContent.WidthAndHeight, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false,
            FontFamily = (FontFamily)Application.Current.Resources["AppFont"], FontSize = 13,
        };
        bool ok = false;
        var stack = new StackPanel { Width = 440 };
        stack.Children.Add(new TextBlock { Text = title, FontSize = 15, FontWeight = FontWeights.Bold, Foreground = R("Text"), TextWrapping = TextWrapping.Wrap });
        stack.Children.Add(new TextBlock { Text = text, Foreground = R("Sec"), Margin = new Thickness(0, 8, 0, 16), TextWrapping = TextWrapping.Wrap });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = new Button { Content = "Cancel", IsCancel = true, Margin = new Thickness(0, 0, 8, 0) };
        var go = new Button { Content = action, IsDefault = true, Style = (Style)Application.Current.Resources["Primary"] };
        if (danger) { go.Style = null; go.Background = R("Danger"); go.Foreground = Brushes.White; go.BorderBrush = R("Danger"); }
        cancel.Click += (_, _) => w.Close();
        go.Click += (_, _) => { ok = true; w.Close(); };
        buttons.Children.Add(cancel); buttons.Children.Add(go);
        stack.Children.Add(buttons);
        w.Content = new Border
        {
            Child = stack, Background = R("Panel"), BorderBrush = R("Line2"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10),
            Padding = new Thickness(18, 16, 18, 16), Margin = new Thickness(16),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 24, ShadowDepth = 4, Opacity = 0.5 },
        };
        w.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) w.Close(); };
        w.ShowDialog();
        return ok;
    }

    private static Brush R(string key) => (Brush)Application.Current.Resources[key];

    /// <summary>A dialog with one line of text to fill in. <paramref name="check"/> returns a problem to show, or null when fine.</summary>
    public static string? AskText(Window owner, string title, string text, string value, string action, Func<string, string?>? check)
    {
        var w = new Window
        {
            Owner = owner, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, AllowsTransparency = true, Background = Brushes.Transparent,
            SizeToContent = SizeToContent.WidthAndHeight, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false,
            FontFamily = (FontFamily)Application.Current.Resources["AppFont"], FontSize = (double)Application.Current.Resources["BaseSize"],
        };
        string? result = null;
        var stack = new StackPanel { Width = 460 };
        stack.Children.Add(new TextBlock { Text = title, FontSize = 15, FontWeight = FontWeights.Bold, Foreground = R("Text"), TextWrapping = TextWrapping.Wrap });
        stack.Children.Add(new TextBlock { Text = text, Foreground = R("Sec"), Margin = new Thickness(0, 8, 0, 10), TextWrapping = TextWrapping.Wrap });
        var box = new TextBox { Text = value };
        stack.Children.Add(box);
        var err = new TextBlock { Foreground = R("Danger"), Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
        stack.Children.Add(err);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var cancel = new Button { Content = "Cancel", IsCancel = true, Margin = new Thickness(0, 0, 8, 0) };
        var go = new Button { Content = action, IsDefault = true, Style = (Style)Application.Current.Resources["Primary"] };
        cancel.Click += (_, _) => w.Close();
        go.Click += (_, _) =>
        {
            string v = box.Text.Trim();
            string? problem = check?.Invoke(v);
            if (problem is not null) { err.Text = problem; return; }
            result = v; w.Close();
        };
        buttons.Children.Add(cancel); buttons.Children.Add(go);
        stack.Children.Add(buttons);
        w.Content = new Border
        {
            Child = stack, Background = R("Panel"), BorderBrush = R("Line2"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10),
            Padding = new Thickness(18, 16, 18, 16), Margin = new Thickness(16),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 24, ShadowDepth = 4, Opacity = 0.5 },
        };
        w.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) w.Close(); };
        w.Loaded += (_, _) =>
        {
            box.Focus();
            // select the name without its extension, like Explorer
            int dot = box.Text.LastIndexOf('.');
            if (dot > 0) box.Select(0, dot); else box.SelectAll();
        };
        w.ShowDialog();
        return result;
    }

    /// <summary>A choice between several actions (for name clashes). Returns the index picked, or -1 when cancelled.</summary>
    public static (int choice, bool all) Choose(Window owner, string title, string text, string[] actions, bool offerAll)
    {
        var w = new Window
        {
            Owner = owner, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, AllowsTransparency = true, Background = Brushes.Transparent,
            SizeToContent = SizeToContent.WidthAndHeight, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false,
            FontFamily = (FontFamily)Application.Current.Resources["AppFont"], FontSize = (double)Application.Current.Resources["BaseSize"],
        };
        int pick = -1;
        var stack = new StackPanel { Width = 520 };
        stack.Children.Add(new TextBlock { Text = title, FontSize = 15, FontWeight = FontWeights.Bold, Foreground = R("Text"), TextWrapping = TextWrapping.Wrap });
        stack.Children.Add(new TextBlock { Text = text, Foreground = R("Sec"), Margin = new Thickness(0, 8, 0, 12), TextWrapping = TextWrapping.Wrap });
        var all = new CheckBox { Content = "Do the same for the rest", Foreground = R("Text"), Margin = new Thickness(0, 0, 0, 12), Visibility = offerAll ? Visibility.Visible : Visibility.Collapsed };
        stack.Children.Add(all);
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = new Button { Content = "Cancel", IsCancel = true, Margin = new Thickness(0, 0, 8, 0) };
        cancel.Click += (_, _) => w.Close();
        buttons.Children.Add(cancel);
        for (int i = 0; i < actions.Length; i++)
        {
            int k = i;
            var b = new Button { Content = actions[i], Margin = new Thickness(0, 0, i == actions.Length - 1 ? 0 : 8, 0), IsDefault = i == 0 };
            if (i == 0) b.Style = (Style)Application.Current.Resources["Primary"];
            b.Click += (_, _) => { pick = k; w.Close(); };
            buttons.Children.Add(b);
        }
        stack.Children.Add(buttons);
        w.Content = new Border
        {
            Child = stack, Background = R("Panel"), BorderBrush = R("Line2"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10),
            Padding = new Thickness(18, 16, 18, 16), Margin = new Thickness(16),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 24, ShadowDepth = 4, Opacity = 0.5 },
        };
        w.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) w.Close(); };
        w.ShowDialog();
        return (pick, all.IsChecked == true);
    }
}
