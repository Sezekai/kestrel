using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Kestrel.App;

/// <summary>The keyboard: everything can be done without the mouse. The list here is also what the K popup shows.</summary>
public partial class MainWindow
{
    /// <summary>Letters and numbers Kestrel uses itself, so tags can't have them (the tag key picker greys them out).</summary>
    public static readonly string[] ReservedKeys = { "F", "H", "I", "K", "L", "M", "Q", "R", "S", "0", "1" };

    private static readonly (string group, (string keys, string does)[] rows)[] KeyList =
    {
        ("Anywhere", new[]
        {
            ("K", "Open or close this list"),
            ("F  or  F11", "Full screen"),
            ("H", "Hide the bars, so only the pictures show (again or Esc brings them back)"),
            ("L", "Open or close the log"),
            ("S", "Settings"),
            ("Esc", "Close or leave, innermost first; then clear the ticks"),
        }),
        ("Moving around", new[]
        {
            ("Mouse back  ·  Alt+←  ·  Backspace", "Back"),
            ("Mouse forward  ·  Alt+→", "Forward"),
            ("Alt+↑", "Up one folder"),
            ("Enter  or  double-click", "Open the chosen folder or file"),
            ("Click a folder", "Open it"),
            ("Ctrl+Tab", "Switch between Folders and All"),
        }),
        ("The grid", new[]
        {
            ("← → ↑ ↓", "Choose the next tile"),
            ("Home  End", "First / last"),
            ("Page Up  Page Down", "A screen up / down"),
            ("+  −  ·  Ctrl + mouse wheel", "Bigger or smaller tiles"),
            ("Ctrl+click  ·  Ctrl+Space", "Tick or untick"),
            ("Shift+click", "Tick everything from the last ticked one"),
            ("Ctrl+A", "Tick every file shown"),
        }),
        ("Tags", new[]
        {
            ("G", "General (again: clear it)"),
            ("N", "NSFW (again: clear it)"),
            ("V", "Very (again: clear it)"),
        }),
    };

    private void BuildKeys()
    {
        KeysPanel.Children.Clear();
        foreach (var (group, rows) in KeyList)
        {
            var head = new TextBlock { Text = group, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Sec"), Margin = new Thickness(0, 8, 0, 4), Width = 340 };
            KeysPanel.Children.Add(head);
            foreach (var (keys, does) in rows)
            {
                var row = new DockPanel { Width = 340, Margin = new Thickness(0, 2, 0, 2) };
                var caps = new StackPanel { Orientation = Orientation.Horizontal, Width = 150 };
                foreach (var part in keys.Split("  ·  "))
                {
                    var cap = new Border { Style = (Style)FindResource("Keycap"), Margin = new Thickness(0, 0, 4, 0), HorizontalAlignment = HorizontalAlignment.Left };
                    cap.Child = new TextBlock { Text = part, FontFamily = (FontFamily)FindResource("MonoFont"), FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
                    caps.Children.Add(cap);
                }
                var wrap = new WrapPanel { Width = 150 };
                foreach (UIElement c in caps.Children.Cast<UIElement>().ToList()) { caps.Children.Remove(c); wrap.Children.Add(c); }
                DockPanel.SetDock(wrap, Dock.Left);
                row.Children.Add(wrap);
                row.Children.Add(new TextBlock { Text = does, TextWrapping = TextWrapping.Wrap, Foreground = (Brush)FindResource("Text"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) });
                KeysPanel.Children.Add(row);
            }
        }
    }

    private bool KeysOpen => KeysLayer.Visibility == Visibility.Visible;

    private void ToggleKeys()
    {
        if (KeysOpen) { KeysLayer.Visibility = Visibility.Collapsed; View.Focus(); return; }
        // flow into as many columns as fit before anything scrolls
        double maxH = Math.Max(200, ActualHeight - 140);
        KeysPanel.MaxHeight = maxH;
        KeysPanel.Height = double.NaN;
        int cols = Math.Max(1, (int)((ActualWidth - 100) / 352));
        KeysPanel.MaxWidth = cols * 352;
        KeysLayer.Visibility = Visibility.Visible;
    }

    private void OnKeysButton(object s, RoutedEventArgs e) => ToggleKeys();
    private void OnKeysScrim(object s, MouseButtonEventArgs e) { KeysLayer.Visibility = Visibility.Collapsed; View.Focus(); }
    private void OnKeysCardDown(object s, MouseButtonEventArgs e) => e.Handled = true;

    private void OnMouseButtons(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.XButton1) { e.Handled = true; Back(); }
        else if (e.ChangedButton == MouseButton.XButton2) { e.Handled = true; OnForward(null, null); }
    }

    /// <summary>Back: closes whatever is open over the grid first, then goes back a place.</summary>
    private void Back()
    {
        if (KeysOpen) { ToggleKeys(); return; }
        if (SettingsHost.Visibility == Visibility.Visible) { CloseSettings(); return; }
        OnBack(null, null);
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var mods = Keyboard.Modifiers;
        bool typing = Keyboard.FocusedElement is TextBox { IsReadOnly: false };
        if (typing && key != Key.Escape) return;

        if (KeysOpen)
        {
            if (key is Key.K or Key.Escape) { ToggleKeys(); e.Handled = true; }
            else if (mods == ModifierKeys.None && key is >= Key.A and <= Key.Z) e.Handled = true;      // other letters do nothing while it's open
            return;
        }

        if (key == Key.Escape)
        {
            e.Handled = true;
            if (SettingsHost.Visibility == Visibility.Visible) CloseSettings();
            else if (_panelsHidden) TogglePanels();
            else if (_fullScreen) ToggleFullScreen();
            else if (LogDrawer.Visibility == Visibility.Visible) HideLog();
            else ClearTicks();
            return;
        }

        bool settingsOpen = SettingsHost.Visibility == Visibility.Visible;
        if (mods == ModifierKeys.Alt)
        {
            if (key == Key.Left) { Back(); e.Handled = true; }
            else if (key == Key.Right) { OnForward(null, null); e.Handled = true; }
            else if (key == Key.Up) { OnUp(null, null); e.Handled = true; }
            return;
        }
        if (mods == ModifierKeys.Control)
        {
            switch (key)
            {
                case Key.A when !settingsOpen: TickAll(); e.Handled = true; return;
                case Key.Space when !settingsOpen: if (View.SelectedIndex >= 0) Tick(View.SelectedIndex); e.Handled = true; return;
                case Key.Tab: (SecAll.IsChecked == true ? SecFolders : SecAll).IsChecked = true; e.Handled = true; return;
                case Key.OemPlus or Key.Add: Resize(1.12); e.Handled = true; return;
                case Key.OemMinus or Key.Subtract: Resize(1 / 1.12); e.Handled = true; return;
            }
            return;
        }
        if (mods != ModifierKeys.None && mods != ModifierKeys.Shift) return;

        switch (key)
        {
            case Key.K: ToggleKeys(); e.Handled = true; return;
            case Key.F or Key.F11: ToggleFullScreen(); e.Handled = true; return;
            case Key.L: ToggleLog(); e.Handled = true; return;
            case Key.S: if (settingsOpen) CloseSettings(); else OpenSettings(); e.Handled = true; return;
            case Key.H: TogglePanels(); e.Handled = true; return;
        }
        if (settingsOpen) return;
        if (Keyboard.FocusedElement is ButtonBase && key is Key.Enter or Key.Space) return;     // let a focused button work

        int sel = View.SelectedIndex, n = View.Items.Count;
        switch (key)
        {
            case Key.Back: Back(); e.Handled = true; return;
            case Key.Left: Move(sel < 0 ? 0 : View.Neighbour(sel, -1, 0)); e.Handled = true; return;
            case Key.Right: Move(sel < 0 ? 0 : View.Neighbour(sel, 1, 0)); e.Handled = true; return;
            case Key.Up: Move(sel < 0 ? 0 : View.Neighbour(sel, 0, -1)); e.Handled = true; return;
            case Key.Down: Move(sel < 0 ? 0 : View.Neighbour(sel, 0, 1)); e.Handled = true; return;
            case Key.Home: Move(0); e.Handled = true; return;
            case Key.End: Move(n - 1); e.Handled = true; return;
            case Key.PageUp: Move(sel < 0 ? 0 : View.PageJump(sel, -1)); e.Handled = true; return;
            case Key.PageDown: Move(sel < 0 ? 0 : View.PageJump(sel, 1)); e.Handled = true; return;
            case Key.Enter: if (sel >= 0) OnActivated(sel); e.Handled = true; return;
            case Key.OemPlus or Key.Add: Resize(1.12); e.Handled = true; return;
            case Key.OemMinus or Key.Subtract: Resize(1 / 1.12); e.Handled = true; return;
            case Key.G: SetLevel(0); e.Handled = true; return;
            case Key.N: SetLevel(1); e.Handled = true; return;
            case Key.V: SetLevel(2); e.Handled = true; return;
        }
    }

    private void Move(int to)
    {
        if (to < 0 || to >= View.Items.Count) return;
        bool shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        int from = View.SelectedIndex;
        View.SelectedIndex = to;
        View.Reveal(to);
        if (shift && from >= 0) TickRange(from, to);
    }

    private void Resize(double f)
    {
        View.TileSize *= f;
        SizeSlider.Value = View.TileSize;
    }
}
