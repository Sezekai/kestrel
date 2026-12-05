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
}
