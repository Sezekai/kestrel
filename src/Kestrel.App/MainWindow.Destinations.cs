using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Kestrel.Core;
using Kestrel.Data;

namespace Kestrel.App;

/// <summary>
/// Move to… and Copy to…: pick any folder on the PC. Pinned folders and the last ones used come first (the phone shows the same
/// lists); typing finds any folder under Kestrel's folder by name, or takes a pasted path; Browse… opens Windows' folder picker.
/// </summary>
public partial class MainWindow
{
    private const int RecentKeep = 12;

    private void RememberDestination(string folder)
    {
        folder = folder.TrimEnd('\\');
        if (folder.Length == 2 && folder[1] == ':') folder += "\\";
        _settings.RecentFolders.RemoveAll(f => string.Equals(f.TrimEnd('\\'), folder.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));
        _settings.RecentFolders.Insert(0, folder);
        if (_settings.RecentFolders.Count > RecentKeep) _settings.RecentFolders.RemoveRange(RecentKeep, _settings.RecentFolders.Count - RecentKeep);
        _settings.Save();
        Bump();
    }

    private void PinDestination(string folder, bool pinned)
    {
        folder = folder.TrimEnd('\\');
        if (folder.Length == 2 && folder[1] == ':') folder += "\\";
        _settings.PinnedFolders.RemoveAll(f => string.Equals(f.TrimEnd('\\'), folder.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));
        if (pinned) _settings.PinnedFolders.Add(folder);
        _settings.Save();
        Bump();
    }

    private bool IsPinned(string folder) => _settings.PinnedFolders.Any(f => string.Equals(f.TrimEnd('\\'), folder.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));

    /// <summary>Every folder under the root (known from the last look at the disk).</summary>
    private IEnumerable<string> AllFolders()
    {
        var stack = new Stack<string>();
        stack.Push(_root);
        while (stack.Count > 0)
        {
            string d = stack.Pop();
            if (_children.TryGetValue(d, out var kids))
                for (int i = kids.Count - 1; i >= 0; i--) { yield return kids[i]; stack.Push(kids[i]); }
        }
    }

    /// <summary>Asks where files go. Returns the folder, or null when cancelled.</summary>
    private string? PickDestination(bool move, int count)
    {
        var w = new Window
        {
            Owner = DialogOwner, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, AllowsTransparency = true, Background = Brushes.Transparent,
            Width = 680, Height = Math.Clamp(ActualHeight * 0.8, 420, 640), WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false,
            FontFamily = (FontFamily)FindResource("AppFont"), FontSize = (double)FindResource("BaseSize"),
        };
        w.SetResourceReference(TextElement_Foreground, "Text");
        string? result = null;
        string verb = move ? "Move" : "Copy";

        var root = new DockPanel();
        var title = new TextBlock { Text = $"{verb} {Human.Count(count, "file", "files")} to…", FontSize = 15, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 4) };
        DockPanel.SetDock(title, Dock.Top); root.Children.Add(title);
        var note = new TextBlock { Text = "Pick a folder, type to find one under Kestrel's folder, or paste any path. 1–9 pick the first nine. Moved files lose their folder tags.", Foreground = (Brush)FindResource("Sec"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
        DockPanel.SetDock(note, Dock.Top); root.Children.Add(note);
        var box = new TextBox { Margin = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(box, Dock.Top); root.Children.Add(box);

        var buttons = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        var browse = new Button { Content = "Browse…", ToolTip = "Windows' folder picker" };
        var newFolder = new Button { Content = "New folder…", Margin = new Thickness(8, 0, 0, 0), ToolTip = "Make a folder inside the chosen one, then use it" };
        var go = new Button { Content = verb + " here", IsDefault = true, Style = (Style)FindResource("Primary"), Margin = new Thickness(8, 0, 0, 0) };
        var cancel = new Button { Content = "Cancel", IsCancel = true };
        DockPanel.SetDock(go, Dock.Right); DockPanel.SetDock(cancel, Dock.Right);
        buttons.Children.Add(go); buttons.Children.Add(cancel);
        var left = new StackPanel { Orientation = Orientation.Horizontal };
        left.Children.Add(browse); left.Children.Add(newFolder);
        buttons.Children.Add(left);
        DockPanel.SetDock(buttons, Dock.Bottom); root.Children.Add(buttons);

        var list = new ListBox { Background = Brushes.Transparent, BorderThickness = new Thickness(0), HorizontalContentAlignment = HorizontalAlignment.Stretch, ItemContainerStyle = RowStyle() };
        ScrollViewer.SetHorizontalScrollBarVisibility(list, System.Windows.Controls.ScrollBarVisibility.Disabled);
        root.Children.Add(list);

        var rows = new List<string>();
        void Fill()
        {
            list.Items.Clear(); rows.Clear();
            string text = box.Text.Trim().Trim('"');
            void Head(string h) => list.Items.Add(new ListBoxItem { Content = new TextBlock { Text = h, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Faint"), Margin = new Thickness(0, 6, 0, 2) }, IsEnabled = false, Focusable = false });
            void Row(string path)
            {
                if (rows.Any(r => string.Equals(r, path, StringComparison.OrdinalIgnoreCase))) return;
                rows.Add(path);
                int n = rows.Count;
                var dock = new DockPanel { Margin = new Thickness(2, 3, 2, 3) };
                var pin = new Button { Content = IsPinned(path) ? "\uE77A" : "\uE718", FontFamily = (FontFamily)FindResource("IconFont"), Style = (Style)FindResource("Ghost"), ToolTip = IsPinned(path) ? "Unpin" : "Pin: always at the top here and on the phone", Padding = new Thickness(6, 2, 6, 2) };
                pin.Click += (_, _) => { PinDestination(path, !IsPinned(path)); Fill(); };
                DockPanel.SetDock(pin, Dock.Right); dock.Children.Add(pin);
                var key = new TextBlock { Text = n <= 9 ? n.ToString() : "", Width = 18, Foreground = (Brush)FindResource("Faint"), FontFamily = Ui.Mono, VerticalAlignment = VerticalAlignment.Center };
                dock.Children.Add(key);
                var texts = new StackPanel();
                string name = Path.GetFileName(path.TrimEnd('\\')) is { Length: > 0 } nm ? nm : path;
                texts.Children.Add(new TextBlock { Text = name, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = (Brush)FindResource("Text") });
                texts.Children.Add(new TextBlock { Text = path, FontSize = Ui.Caption, Foreground = (Brush)FindResource(Directory.Exists(path) ? "Faint" : "Danger"), TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = Directory.Exists(path) ? path : "This folder isn't there any more" });
                dock.Children.Add(texts);
                var item = new ListBoxItem { Content = dock, Tag = path };
                item.MouseDoubleClick += (_, _) => { if (Directory.Exists(path)) { result = path; w.Close(); } };
                list.Items.Add(item);
            }
            bool looksLikePath = text.Length >= 3 && text[1] == ':' && (text[2] == '\\' || text[2] == '/');
            if (looksLikePath)
            {
                Head(Directory.Exists(text) ? "This folder" : "That folder isn't there (New folder… makes it)");
                if (Directory.Exists(text)) Row(Path.GetFullPath(text));
            }
            var pinned = _settings.PinnedFolders.Where(p => text.Length == 0 || looksLikePath || p.Contains(text, StringComparison.OrdinalIgnoreCase)).ToList();
            var recent = _settings.RecentFolders.Where(p => !IsPinned(p) && (text.Length == 0 || looksLikePath || p.Contains(text, StringComparison.OrdinalIgnoreCase))).ToList();
            if (pinned.Count > 0) { Head("Pinned"); foreach (var p in pinned) Row(p); }
            if (recent.Count > 0) { Head("Recent"); foreach (var p in recent) Row(p); }
            if (text.Length > 0 && !looksLikePath)
            {
                var found = AllFolders().Where(d => Path.GetFileName(d).Contains(text, StringComparison.OrdinalIgnoreCase)).Take(60).ToList();
                Head(found.Count == 0 ? $"No folder under {Path.GetFileName(_root.TrimEnd('\\'))} has \"{text}\" in its name" : $"In {Path.GetFileName(_root.TrimEnd('\\'))}");
                foreach (var d in found) Row(d);
            }
            else if (text.Length == 0)
            {
                Head($"In {(Path.GetFileName(_root.TrimEnd('\\')) is { Length: > 0 } rn ? rn : _root)}");
                if (_place.Section == "Folders" && Directory.Exists(_place.Folder)) foreach (var d in SubfoldersOf(_place.Folder)) Row(d);
                foreach (var d in SubfoldersOf(_root)) Row(d);
                Row(_root);
            }
            for (int i = 0; i < list.Items.Count; i++) if (list.Items[i] is ListBoxItem { IsEnabled: true }) { list.SelectedIndex = i; break; }
            go.IsEnabled = list.SelectedItem is ListBoxItem { Tag: string };
        }
        string? Chosen() => list.SelectedItem is ListBoxItem { Tag: string p } ? p : null;
        list.SelectionChanged += (_, _) => go.IsEnabled = Chosen() is { } c && Directory.Exists(c);
        box.TextChanged += (_, _) => Fill();
        go.Click += (_, _) => { if (Chosen() is { } c && Directory.Exists(c)) { result = c; w.Close(); } };
        cancel.Click += (_, _) => w.Close();
        browse.Click += (_, _) =>
        {
            var dlg = new Microsoft.Win32.OpenFolderDialog { Title = move ? "Move to which folder?" : "Copy to which folder?" };
            if (Chosen() is { } c && Directory.Exists(c)) dlg.InitialDirectory = c;
            else if (Directory.Exists(_root)) dlg.InitialDirectory = _root;
            if (dlg.ShowDialog(w) == true) { result = dlg.FolderName; w.Close(); }
        };
        newFolder.Click += (_, _) =>
        {
            string text = box.Text.Trim().Trim('"');
            string? parent = text.Length >= 3 && text[1] == ':' && !Directory.Exists(text) ? Path.GetDirectoryName(text) : Chosen();
            if (parent is null || !Directory.Exists(parent)) { parent = _place.Section == "Folders" && Directory.Exists(_place.Folder) ? _place.Folder : _root; }
            string suggest = text.Length >= 3 && text[1] == ':' && !Directory.Exists(text) ? Path.GetFileName(text) : "New folder";
            string? name = Dialog.AskText(w, "New folder", $"A new folder inside {parent}. The files go into it.", suggest, "Make it", n =>
            {
                if (Transfer.NameProblem(n) is { } p) return p;
                return Directory.Exists(Path.Combine(parent, n)) ? $"There's already a folder called {n} there." : null;
            });
            if (name is null) return;
            try
            {
                string made = Path.Combine(parent, name);
                Directory.CreateDirectory(made);
                OpLog.Write("New folder", made);
                result = made; w.Close();
            }
            catch (Exception e) { Toast("The folder couldn't be made: " + e.Message, true); }
        };
        w.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { w.Close(); e.Handled = true; return; }
            if (e.Key is Key.Down or Key.Up && Keyboard.FocusedElement == box)
            {
                int i = list.SelectedIndex;
                do { i += e.Key == Key.Down ? 1 : -1; } while (i >= 0 && i < list.Items.Count && list.Items[i] is ListBoxItem { IsEnabled: false });
                if (i >= 0 && i < list.Items.Count) { list.SelectedIndex = i; list.ScrollIntoView(list.Items[i]); }
                e.Handled = true; return;
            }
            if (e.Key == Key.Enter && Chosen() is { } c && Directory.Exists(c)) { result = c; w.Close(); e.Handled = true; return; }
            // 1–9 pick a row (unless typing a path or name)
            if (box.Text.Length == 0 && KeyText(e.Key) is { } k && k[0] is >= '1' and <= '9' && Keyboard.Modifiers == ModifierKeys.None)
            {
                int n = k[0] - '1';
                if (n < rows.Count && Directory.Exists(rows[n])) { result = rows[n]; w.Close(); }
                e.Handled = true;
            }
        };
        w.Content = new Border
        {
            Child = root, Background = (Brush)FindResource("Panel"), BorderBrush = (Brush)FindResource("Line2"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10),
            Padding = new Thickness(18, 16, 18, 16), Margin = new Thickness(16),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 24, ShadowDepth = 4, Opacity = 0.5 },
        };
        w.Loaded += (_, _) => { Fill(); box.Focus(); };
        if (App.SelfTest) { _destPicker = w; }
        w.ShowDialog();
        _destPicker = null;
        return result;
    }

    /// <summary>A row in the picker: plain, a faint fill under the mouse, the accent's tint and an outline when chosen.</summary>
    private static Style RowStyle() => (Style)System.Windows.Markup.XamlReader.Parse("""
        <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ListBoxItem">
          <Setter Property="Foreground" Value="{DynamicResource Text}"/>
          <Setter Property="FocusVisualStyle" Value="{x:Null}"/>
          <Setter Property="Template">
            <Setter.Value>
              <ControlTemplate TargetType="ListBoxItem">
                <Border x:Name="B" Background="Transparent" BorderBrush="Transparent" BorderThickness="1" CornerRadius="{DynamicResource Rc}" Padding="4,1" Margin="0,1">
                  <ContentPresenter/>
                </Border>
                <ControlTemplate.Triggers>
                  <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="B" Property="Background" Value="{DynamicResource Raised2}"/></Trigger>
                  <Trigger Property="IsSelected" Value="True"><Setter TargetName="B" Property="Background" Value="{DynamicResource SelTint}"/><Setter TargetName="B" Property="BorderBrush" Value="{DynamicResource Accent}"/></Trigger>
                  <Trigger Property="IsEnabled" Value="False"><Setter TargetName="B" Property="Background" Value="Transparent"/></Trigger>
                </ControlTemplate.Triggers>
              </ControlTemplate>
            </Setter.Value>
          </Setter>
        </Style>
        """);

    private static readonly DependencyProperty TextElement_Foreground = System.Windows.Documents.TextElement.ForegroundProperty;
    /// <summary>The picker while it's open, so the self-test can take its picture.</summary>
    private Window? _destPicker;
}
