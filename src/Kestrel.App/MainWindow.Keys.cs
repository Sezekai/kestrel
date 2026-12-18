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
    public static readonly string[] ReservedKeys = { "F", "H", "I", "K", "L", "M", "Q", "R", "S", "X", "0", "1" };

    private static readonly (string group, (string keys, string does)[] rows)[] KeyList =
    {
        ("Anywhere", new[]
        {
            ("K", "Open or close this list"),
            ("F  ·  F11", "Full screen"),
            ("H", "Hide the bars (in the viewer: its panel), so only the pictures show"),
            ("L", "Open or close the log"),
            ("S", "Settings"),
            ("Q", "GIF and video playback"),
            ("/", "Filter by name (Enter or Esc goes back to the grid)"),
            ("Esc", "Close or leave, innermost first; then clear the ticks"),
        }),
        ("Moving around", new[]
        {
            ("Mouse back  ·  Alt+←  ·  Backspace", "Back"),
            ("Mouse forward  ·  Alt+→", "Forward"),
            ("Alt+↑", "Up one folder"),
            ("Enter  ·  double-click", "Open the chosen folder, or the file in the viewer"),
            ("Ctrl+Tab", "Switch between Folders and All"),
        }),
        ("The grid", new[]
        {
            ("← → ↑ ↓", "Choose the next tile"),
            ("Home  ·  End", "First / last"),
            ("Page Up  ·  Page Down", "A screen up / down"),
            ("+  ·  −  ·  Ctrl + wheel", "Bigger or smaller tiles"),
            ("X  ·  Ctrl+click  ·  Ctrl+Space", "Tick or untick"),
            ("Shift+click  ·  Shift+arrows", "Tick a run of tiles"),
            ("Ctrl+A", "Tick every file shown"),
            ("Ctrl + arrows", "Move while holding Ctrl (for Ctrl+Space), ticking nothing"),
            ("R", "Shuffle (sort at random)"),
        }),
        ("Tags", new[]
        {
            ("G  ·  N  ·  V", "General, NSFW, Very (again: clear it)"),
            ("Your tag's key", "Put the tag on the ticked files, or the chosen one (again: take it off)"),
            ("Ctrl+T", "This folder's tags"),
        }),
        ("Files", new[]
        {
            ("Delete", "Send to the Recycle Bin (no question; it's in the log)"),
            ("Ctrl+C  ·  Ctrl+X", "Copy / cut (paste here or in Explorer)"),
            ("Ctrl+V", "Paste into the folder you're in"),
            ("F2", "Rename"),
            ("Ctrl+Shift+C  ·  Ctrl+Shift+M", "Copy to… / Move to… a folder"),
        }),
        ("The viewer", new[]
        {
            ("← →  ·  Page Up/Down", "Previous / next"),
            ("↑ ↓  ·  + −  ·  wheel", "Zoom (keeps the middle still); ↑ ↓ is the volume for videos"),
            ("0  ·  1  ·  double-click", "Fit / actual size"),
            ("Space", "Play or pause a video"),
            ("X", "Tick or untick"),
            ("Shift+←  ·  Shift+→", "5 seconds back / on"),
            ("M", "Sound on or off"),
            ("Esc  ·  Backspace  ·  mouse back", "Close the viewer"),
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
                var row = new DockPanel { Width = 340, Margin = new Thickness(0, 2, 12, 2) };
                var wrap = new WrapPanel { Width = 170 };
                foreach (var part in keys.Split(new[] { "  ·  ", "  or  " }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var cap = new Border { Style = (Style)FindResource("Keycap"), Margin = new Thickness(0, 1, 4, 1), HorizontalAlignment = HorizontalAlignment.Left };
                    cap.Child = new TextBlock { Text = part.Trim(), FontFamily = (FontFamily)FindResource("MonoFont"), FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
                    wrap.Children.Add(cap);
                }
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
        // as many columns as fit before anything scrolls; when even those aren't enough, the columns get taller and it scrolls
        double maxH = Math.Max(200, ActualHeight - 140);
        int cols = Math.Max(1, (int)((ActualWidth - 100) / 352));
        KeysPanel.MaxWidth = cols * 352;
        KeysPanel.MaxHeight = double.PositiveInfinity;
        KeysPanel.Measure(new Size(352, double.PositiveInfinity));
        double oneColumn = KeysPanel.DesiredSize.Height;
        int needed = (int)Math.Ceiling(oneColumn / maxH);
        KeysPanel.MaxHeight = needed <= cols ? maxH : oneColumn / cols + 60;
        KeysLayer.Visibility = Visibility.Visible;
        KeysScroll.ScrollToTop();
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
        if (ViewerOpen) { CloseViewer(); return; }
        if (SettingsOpen) { CloseSettings(); return; }
        OnBack(null, null);
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var mods = Keyboard.Modifiers;

        // typing in a box: only Esc and Enter leave it (back to the grid)
        if (Keyboard.FocusedElement is TextBox { IsReadOnly: false } box)
        {
            if ((key is Key.Escape or Key.Enter) && box == SearchBox) { View.Focus(); e.Handled = true; }
            return;
        }

        if (KeysOpen)
        {
            if (key is Key.K or Key.Escape) { ToggleKeys(); e.Handled = true; }
            else if (mods == ModifierKeys.None) e.Handled = true;      // other keys do nothing while it's open
            return;
        }

        bool settingsOpen = false;      // Settings has a window of its own now
        if (key == Key.Escape && !ViewerOpen)
        {
            e.Handled = true;
            if (settingsOpen) CloseSettings();
            else if (_panelsHidden) TogglePanels();
            else if (_fullScreen) ToggleFullScreen();
            else if (LogDrawer.Visibility == Visibility.Visible) HideLog();
            else ClearTicks();
            return;
        }

        // the same everywhere (viewer included)
        if (mods == ModifierKeys.None)
        {
            switch (key)
            {
                case Key.K: ToggleKeys(); e.Handled = true; return;
                case Key.F or Key.F11: ToggleFullScreen(); e.Handled = true; return;
                case Key.L: ToggleLog(); e.Handled = true; return;
                case Key.S: OpenSettings(); e.Handled = true; return;
            }
        }
        if (settingsOpen) return;
        if (Keyboard.FocusedElement is ButtonBase && key is Key.Enter or Key.Space && !ViewerOpen) return;     // a focused button works as usual

        // files: grid and viewer alike
        if (mods == ModifierKeys.None && key == Key.Delete) { DeleteTargets(); e.Handled = true; return; }
        if (mods == ModifierKeys.None && key == Key.F2) { RenameChosen(); e.Handled = true; return; }
        if (mods == ModifierKeys.Control)
        {
            switch (key)
            {
                case Key.C: CopyTargets(false); e.Handled = true; return;
                case Key.X: CopyTargets(true); e.Handled = true; return;
                case Key.V: Paste(); e.Handled = true; return;
                case Key.T: OpenTagsAnywhere(); e.Handled = true; return;
            }
        }
        if (mods == (ModifierKeys.Control | ModifierKeys.Shift))
        {
            if (key == Key.C) { CopyOrMoveTo(false); e.Handled = true; return; }
            if (key == Key.M) { CopyOrMoveTo(true); e.Handled = true; return; }
        }

        if (ViewerOpen)
        {
            if (mods == ModifierKeys.Alt && key == Key.Left) { CloseViewer(); e.Handled = true; return; }
            if ((mods == ModifierKeys.Control && key == Key.Space || mods == ModifierKeys.None && key == Key.X) && ViewerFile is { } vf)
            {
                if (!_ticked.Remove(vf.Id)) _ticked.Add(vf.Id);
                TicksChanged(); ViewerChanged(); e.Handled = true; return;
            }
            if (mods == ModifierKeys.Control && key is Key.Left or Key.Right && ViewerOpen)
            { ViewerGo(_vIndex + (key == Key.Left ? -1 : 1)); e.Handled = true; return; }
            if (ViewerKey(key, mods)) { e.Handled = true; return; }
            if (mods == ModifierKeys.None && TagKey(key)) { e.Handled = true; return; }
            return;
        }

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
                case Key.A: TickAll(); e.Handled = true; return;
                case Key.Space: if (View.SelectedIndex >= 0) Tick(View.SelectedIndex); e.Handled = true; return;
                // Ctrl held (as for Ctrl+Space): the arrows still move, without ticking anything
                case Key.Left: { int s0 = View.SelectedIndex; Move(s0 < 0 ? 0 : View.Neighbour(s0, -1, 0)); e.Handled = true; return; }
                case Key.Right: { int s0 = View.SelectedIndex; Move(s0 < 0 ? 0 : View.Neighbour(s0, 1, 0)); e.Handled = true; return; }
                case Key.Up: { int s0 = View.SelectedIndex; Move(s0 < 0 ? 0 : View.Neighbour(s0, 0, -1)); e.Handled = true; return; }
                case Key.Down: { int s0 = View.SelectedIndex; Move(s0 < 0 ? 0 : View.Neighbour(s0, 0, 1)); e.Handled = true; return; }
                case Key.Home: Move(0); e.Handled = true; return;
                case Key.End: Move(View.Items.Count - 1); e.Handled = true; return;
                case Key.PageUp: { int s0 = View.SelectedIndex; Move(s0 < 0 ? 0 : View.PageJump(s0, -1)); e.Handled = true; return; }
                case Key.PageDown: { int s0 = View.SelectedIndex; Move(s0 < 0 ? 0 : View.PageJump(s0, 1)); e.Handled = true; return; }
                case Key.Tab: (SecAll.IsChecked == true ? SecFolders : SecAll).IsChecked = true; e.Handled = true; return;
                case Key.OemPlus or Key.Add: Resize(1.12); e.Handled = true; return;
                case Key.OemMinus or Key.Subtract: Resize(1 / 1.12); e.Handled = true; return;
            }
            return;
        }
        if (mods != ModifierKeys.None && mods != ModifierKeys.Shift) return;

        int sel = View.SelectedIndex, n = View.Items.Count;
        switch (key)
        {
            case Key.H when mods == ModifierKeys.None: TogglePanels(); e.Handled = true; return;
            case Key.Q when mods == ModifierKeys.None: OpenQuick(); e.Handled = true; return;
            case Key.R when mods == ModifierKeys.None: Reshuffle(); e.Handled = true; return;
            case Key.X when mods == ModifierKeys.None: if (sel >= 0) Tick(sel); e.Handled = true; return;
            case Key.OemQuestion or Key.Divide when mods == ModifierKeys.None: SearchBox.Focus(); SearchBox.SelectAll(); e.Handled = true; return;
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
        }
        if (mods == ModifierKeys.None && TagKey(key)) e.Handled = true;
    }

    /// <summary>G, N, V and this place's own tag keys. True when the key was one of them.</summary>
    private bool TagKey(Key key)
    {
        switch (key)
        {
            case Key.G: SetLevelOn(ActionTargets(), 0); return true;
            case Key.N: SetLevelOn(ActionTargets(), 1); return true;
            case Key.V: SetLevelOn(ActionTargets(), 2); return true;
        }
        if (KeyText(key) is { } k && TagForKey(k) is { } tag) { ToggleTag(tag, ActionTargets()); return true; }
        return false;
    }

    private void OpenTagsAnywhere()
    {
        if (ViewerOpen && _vSide is { Visibility: Visibility.Visible }) OpenTagsFrom(_vSide);
        else if (!ViewerOpen) OpenTags();
        else OpenTagsFrom(ViewerHost);
    }

    private void Move(int to)
    {
        if (to < 0 || to >= View.Items.Count) return;
        bool shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        int from = View.SelectedIndex;
        View.SelectedIndex = to;
        View.Reveal(to);
        if (shift && from >= 0) TickRange(from, to);
        ChosenChanged();
    }

    private void Resize(double f)
    {
        View.TileSize *= f;
        SizeSlider.Value = View.TileSize;
    }
}
