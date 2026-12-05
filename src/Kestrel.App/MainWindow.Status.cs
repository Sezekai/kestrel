using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Kestrel.Core;
using Kestrel.Data;

namespace Kestrel.App;

/// <summary>The status bar, the title bar's pill, toasts, the log drawer and the tag keys in the bottom bar.</summary>
public partial class MainWindow
{
    private string? _lastResult;

    private void UpdateStatus()
    {
        // tiles whose real shape just became known: lay out again (a few times a second at most)
        if (_shapeDirty) { _shapeDirty = false; View.ShapesChanged(); }
        var job = _scanJob is { Finished: false } s ? s : _thumbs.Job is { Finished: false } t ? t : null;
        var thumbJob = _thumbs.Job;
        if (job is null)
        {
            if (thumbJob is { Finished: true } done && _lastResult is null && done.Total > 0)
                _lastResult = $"Finished: {done.Done - done.Failed:N0} thumbnails made" + (done.Failed > 0 ? $", {done.Failed:N0} couldn't be made (see the log)" : "") + $" · took {Human.Clock(done.Elapsed)}";
            JobName.Text = _lastResult is null ? "Ready" : "Done";
            JobDetail.Text = _lastResult ?? "Nothing running";
            JobDetail.Foreground = (Brush)FindResource("Sec");
            JobBar.Visibility = Visibility.Collapsed; JobPct.Text = ""; JobTimes.Text = "";
            JobPill.Visibility = Visibility.Collapsed;
            StopBtn.Visibility = Visibility.Collapsed;
            return;
        }
        if (job == thumbJob) _lastResult = null;
        JobName.Text = job.Name;
        JobDetail.Text = job.Current;
        JobBar.Visibility = Visibility.Visible;
        bool known = job.SizeKnown;
        JobBar.IsIndeterminate = !known;
        JobBar.Value = job.Fraction;
        JobPct.Text = known ? $"{job.Fraction * 100:0}%  ·  {job.Done:N0} of {job.Total:N0}" : "size not known yet";
        string times = $"{Human.Clock(job.Elapsed)} elapsed · " + (known ? Human.Left(job.SecondsLeft) : "working out time left…");
        if (job == thumbJob && _thumbs.Paused) times = "Paused · " + times;
        if (job.Stalled)
        {
            times = $"Nothing new for {Human.Clock(job.StalledFor)} · the log (L) shows what's running · " + times;
            JobTimes.Foreground = (Brush)FindResource("Warn");
        }
        else JobTimes.Foreground = (Brush)FindResource("Sec");
        JobTimes.Text = times;
        StopBtn.Visibility = job == thumbJob ? Visibility.Visible : Visibility.Collapsed;
        StopBtn.Content = _thumbs.Paused ? "Resume" : "Pause";

        JobPill.Visibility = Visibility.Visible;
        PillText.Text = known ? $"{job.Name} {job.Done:N0}/{job.Total:N0}" : job.Name;
        PillBar.IsIndeterminate = !known; PillBar.Value = job.Fraction;
        PillPct.Text = known ? $"{job.Fraction * 100:0}%" : "";
    }

    private void OnPauseThumbs(object s, RoutedEventArgs e) { _thumbs.Paused = !_thumbs.Paused; UpdateStatus(); }
    private void OnPillClick(object s, System.Windows.Input.MouseButtonEventArgs e) => ShowLog();

    // ---- toasts ----

    private void Toast(string text, bool error = false)
    {
        var icon = new TextBlock { Text = error ? "" : "", FontFamily = (FontFamily)FindResource("IconFont"), Foreground = (Brush)FindResource(error ? "Danger" : "Ok"), Margin = new Thickness(0, 1, 10, 0) };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(icon);
        row.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 380 });
        var card = new Border
        {
            Child = row, Background = (Brush)FindResource("Panel"), BorderBrush = (Brush)FindResource("Line2"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 9, 14, 9), Margin = new Thickness(0, 8, 0, 0),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Opacity = 0.45 },
        };
        Toasts.Children.Add(card);
        while (Toasts.Children.Count > 4) Toasts.Children.RemoveAt(0);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(error ? 7 : 4.5) };
        timer.Tick += (_, _) => { timer.Stop(); Toasts.Children.Remove(card); };
        timer.Start();
    }

    // ---- the log drawer ----

    private void ToggleLog() { if (LogDrawer.Visibility == Visibility.Visible) HideLog(); else ShowLog(); }

    private void ShowLog()
    {
        if (LogDrawer.Visibility == Visibility.Visible) return;
        LogBox.Text = string.Join(Environment.NewLine, AppLog.All.Select(l => l.ToString()));
        LogDrawer.Visibility = Visibility.Visible;
        LogBox.ScrollToEnd();
    }

    private void HideLog() { LogDrawer.Visibility = Visibility.Collapsed; View.Focus(); }

    private void AppendLog(AppLog.Line line)
    {
        LogBox.AppendText((LogBox.Text.Length > 0 ? Environment.NewLine : "") + line);
        LogBox.ScrollToEnd();
    }

    private void OnLogButton(object s, RoutedEventArgs e) => ToggleLog();
    private void OnLogClear(object s, RoutedEventArgs e) { AppLog.Clear(); LogBox.Clear(); }
    private void OnLogCopy(object s, RoutedEventArgs e) { try { Clipboard.SetText(LogBox.Text); Toast("The log is on the clipboard."); } catch { } }
    private void OnLogsFolder(object s, RoutedEventArgs e) { Directory.CreateDirectory(AppPaths.Logs); OpenPath(AppPaths.Logs); }
    private void OnOpsLog(object s, RoutedEventArgs e)
    {
        if (!File.Exists(AppPaths.OperationsLog)) { Toast("Nothing has been deleted, copied, moved or renamed yet, so the file operations log is empty."); return; }
        OpenPath(AppPaths.OperationsLog);
    }

    private static void OpenPath(string p) { try { Process.Start(new ProcessStartInfo(p) { UseShellExecute = true }); } catch { } }

    // ---- this folder's tag keys, always in the bottom bar ----

    private void UpdateTagKeys()
    {
        TagKeys.Children.Clear();
        var shown = View.Items.Where(i => i.File is not null).Select(i => i.File!).ToList();
        for (int lv = 0; lv < 3; lv++)
        {
            int count = shown.Count(f => f.Level == lv);
            TagKeys.Children.Add(TagChip(MediaGrid.LevelNames[lv][0].ToString(), MediaGrid.LevelNames[lv], MediaGrid.LevelColours[lv], count));
        }
    }

    private FrameworkElement TagChip(string key, string name, Color colour, int count)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        var cap = new Border { Style = (Style)FindResource("Keycap"), BorderBrush = new SolidColorBrush(colour) };
        cap.Child = new TextBlock { Text = key, FontFamily = (FontFamily)FindResource("MonoFont"), FontSize = 11, Foreground = new SolidColorBrush(colour), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        row.Children.Add(cap);
        row.Children.Add(new TextBlock { Text = name, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(new TextBlock { Text = count.ToString("N0"), Margin = new Thickness(5, 0, 0, 0), Foreground = (Brush)FindResource("Faint"), VerticalAlignment = VerticalAlignment.Center });
        row.ToolTip = $"Press {key} to set or clear {name} on the ticked files (or the chosen one)";
        return row;
    }

    // ---- the build's self-test ----

    /// <summary>Opens each screen, saves a picture of it, and fails if anything went wrong.</summary>
    public async Task<int> RunSelfTest()
    {
        int code = 0;
        try
        {
            await Task.Delay(4000);
            Shot("1-folders");
            if (View.FolderCount > 0) { OnActivated(0); await Task.Delay(2500); Shot("2-inside-folder"); OnBack(null, null); await Task.Delay(800); }
            SecAll.IsChecked = true; await Task.Delay(2500); Shot("3-all");
            LayRows.IsChecked = true; await Task.Delay(800); Shot("4-rows");
            LayGrid.IsChecked = true; await Task.Delay(800); Shot("5-grid");
            LayMasonry.IsChecked = true;
            ToggleKeys(); await Task.Delay(500); Shot("6-keys"); ToggleKeys();
            OpenSettings(); await Task.Delay(1500); Shot("7-settings"); CloseSettings();
            ShowLog(); await Task.Delay(400); Shot("8-log"); HideLog();
            if (AppLog.All.Any(l => l.Level == AppLog.Level.Error)) { code = 2; AppLog.Info("Self-test: the log has errors."); }
            if (_files.Count == 0) { code = 3; AppLog.Info("Self-test: no files were found under the test root."); }
            else if (_files.Values.Count(f => f.Thumb == 1) == 0) { code = 4; AppLog.Info("Self-test: no thumbnails were made."); }
            AppLog.Info($"Self-test finished with code {code}: {_files.Count} files, {_files.Values.Count(f => f.Thumb == 1)} thumbnails.");
        }
        catch (Exception e) { AppLog.Error("Self-test failed: " + e); code = 1; }
        return code;      // the app closes the window and ends with this code
    }

    private void Shot(string name)
    {
        try
        {
            if (App.ShotsDir is not { } dir) return;
            Directory.CreateDirectory(dir);
            UpdateLayout();
            var dpi = VisualTreeHelper.GetDpi(this);
            var rtb = new RenderTargetBitmap((int)(ActualWidth * dpi.DpiScaleX), (int)(ActualHeight * dpi.DpiScaleY), 96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);
            rtb.Render(this);
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(rtb));
            using var fs = File.Create(Path.Combine(dir, name + ".png"));
            enc.Save(fs);
        }
        catch (Exception e) { AppLog.Warn($"Couldn't save the picture {name}: {e.Message}"); }
    }
}
