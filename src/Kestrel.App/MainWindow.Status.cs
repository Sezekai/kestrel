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
        var job = _opJob is { Finished: false } o ? o : _scanJob is { Finished: false } s ? s : _thumbs.Job is { Finished: false } t ? t : null;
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

    // ---- the build's self-test ----

    /// <summary>Opens each screen, saves a picture of it, and fails if anything went wrong.</summary>
    public async Task<int> RunSelfTest()
    {
        int code = 0;
        try
        {
            await Task.Delay(5000);
            Shot("01-folders");
            // into the folder with the most files
            int big = -1, most = -1;
            for (int i = 0; i < View.FolderCount; i++) if (View.Items[i].Folder!.Files > most) { most = View.Items[i].Folder!.Files; big = i; }
            if (big >= 0) { OnActivated(big); await Task.Delay(3000); }

            // a tag of this folder, on two files; levels on two others
            var files = View.Items.Where(x => x.File is not null).Select(x => x.File!).ToList();
            if (files.Count >= 4)
            {
                var keep = _db.AddTag(_scope, "Keep", "A", Looks.Category[0]);
                var redo = _db.AddTag(_scope, "Redo", "B", Looks.Category[2]);
                _tags.Add(keep); _tags.Add(redo);
                ToggleTag(keep, files.Take(2).ToList());
                ToggleTag(redo, files.Skip(1).Take(1).ToList());
                SetLevelOn(files.Skip(2).Take(1).ToList(), 1);
                SetLevelOn(files.Skip(3).Take(1).ToList(), 2);
                SetLevelOn(files.Take(1).ToList(), 0);
                AfterTagsChanged();
                _db.AddPreset("Keep", "A", Looks.Category[0]);
                await Task.Delay(800);
                Shot("02-tagged");
                if (_db.TagsOn(_scope).Count != 2) { code = 5; AppLog.Info("Self-test: tags weren't saved."); }
            }

            // sort and filter
            Query.Sort = "Size"; Query.Reverse = true; Query.Kinds = new() { MediaKind.Image }; Query.Levels = new() { -1, 0 };
            ApplyQuery(); await Task.Delay(800);
            Shot("03-sorted-filtered");
            Query.ClearFilters(); Query.ClearSort(); ApplyQuery();

            // the viewer: a picture, then a GIF and a video if there are any
            int first = View.Items.ToList().FindIndex(x => x.File is { Kind: MediaKind.Image });
            if (first >= 0)
            {
                OpenViewer(first); await Task.Delay(2500); Shot("04-viewer-picture");
                int gif = _vList.FindIndex(x => x.Kind == MediaKind.Gif);
                if (gif >= 0) { ViewerGo(gif); await Task.Delay(2500); Shot("05-viewer-gif"); }
                int vid = _vList.FindIndex(x => x.Kind == MediaKind.Video);
                if (vid >= 0) { ViewerGo(vid); await Task.Delay(4000); Shot("06-viewer-video"); }
                CloseViewer();
            }

            // file operations: copy one in, rename the copy (keeping its tag), then delete it
            if (_place.Section == "Folders" && files.Count > 0)
            {
                var src = files[0];
                string copy = Transfer.One(src.Path, _place.Folder, false, Clash.KeepBoth, p => RecycleBin.Send(p, out _))!;
                Rescan(new() { (_place.Folder, false) }); await Task.Delay(2500);
                var c = _files.Values.FirstOrDefault(f => string.Equals(f.Path, copy, StringComparison.OrdinalIgnoreCase));
                if (c is null) { code = 6; AppLog.Info("Self-test: the copy didn't show up."); }
                else
                {
                    ToggleTag(_tags[0], new() { c });
                    string renamed = Transfer.Rename(c.Path, "renamed copy" + Path.GetExtension(c.Path));
                    Rescan(new() { (_place.Folder, false) }); await Task.Delay(2500);
                    var r = _files.Values.FirstOrDefault(f => string.Equals(f.Path, renamed, StringComparison.OrdinalIgnoreCase));
                    if (r is null || r.Id != c.Id) { code = 7; AppLog.Info("Self-test: a renamed file wasn't recognised as the same file."); }
                    else if (!(_db.TagsOn(_scope).TryGetValue(r.Id, out var tl) && tl.Contains(_tags[0].Id))) { code = 8; AppLog.Info("Self-test: a renamed file lost its tag."); }
                    if (r is not null && RecycleBin.Has(r.Path)) { DeleteFiles(new() { r }); await Task.Delay(3000); if (File.Exists(renamed)) { code = 9; AppLog.Info("Self-test: delete didn't send the file to the Recycle Bin."); } }
                    else AppLog.Info("Self-test: this drive has no Recycle Bin, so delete wasn't tried.");
                }
                Shot("07-after-file-ops");
            }

            SecAll.IsChecked = true; await Task.Delay(2500); Shot("08-all");
            LayRows.IsChecked = true; await Task.Delay(800); Shot("09-rows");
            LayGrid.IsChecked = true; await Task.Delay(800); Shot("10-grid");
            LayMasonry.IsChecked = true;
            ToggleKeys(); await Task.Delay(500); Shot("11-keys"); ToggleKeys();
            OpenSettings(); await Task.Delay(1500); Shot("12-settings", _settingsWin); CloseSettings(); await Task.Delay(300);
            OpenLook(); await Task.Delay(1500); Shot("13-look", _settingsWin);
            _looks.Current = new Theme { Background = new(Looks.Backgrounds["indigo"].Colours) }; _looks.Current.Accent.Stops = new() { "#2fe0c0", "#9b86ff" }; _looks.Current.Font.Family = "Geist";
            LookChanged(rebuild: true); await Task.Delay(1200); Shot("14-look-indigo", _settingsWin); Shot("14b-main-indigo");
            _looks.Current = new Theme(); LookChanged(rebuild: true); CloseSettings();
            ShowLog(); await Task.Delay(400); Shot("15-log"); HideLog();
            if (AppLog.All.Any(l => l.Level == AppLog.Level.Error)) { code = 2; AppLog.Info("Self-test: the log has errors."); }
            if (_files.Count == 0) { code = 3; AppLog.Info("Self-test: no files were found under the test root."); }
            else if (_files.Values.Count(f => f.Thumb == 1) == 0) { code = 4; AppLog.Info("Self-test: no thumbnails were made."); }
            if (!File.Exists(AppPaths.OperationsLog)) { code = 10; AppLog.Info("Self-test: the file operations log wasn't written."); }
            else AppLog.Info("File operations log:\n" + File.ReadAllText(AppPaths.OperationsLog));
            AppLog.Info($"Self-test finished with code {code}: {_files.Count} files, {_files.Values.Count(f => f.Thumb == 1)} thumbnails.");
        }
        catch (Exception e) { AppLog.Error("Self-test failed: " + e); code = 1; }
        return code;      // the app closes the window and ends with this code
    }

    private void Shot(string name, Window? win = null)
    {
        try
        {
            if (App.ShotsDir is not { } dir) return;
            var w = win ?? this;
            Directory.CreateDirectory(dir);
            w.UpdateLayout();
            var dpi = VisualTreeHelper.GetDpi(w);
            var rtb = new RenderTargetBitmap((int)(w.ActualWidth * dpi.DpiScaleX), (int)(w.ActualHeight * dpi.DpiScaleY), 96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);
            rtb.Render(w);
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(rtb));
            using var fs = File.Create(Path.Combine(dir, name + ".png"));
            enc.Save(fs);
        }
        catch (Exception e) { AppLog.Warn($"Couldn't save the picture {name}: {e.Message}"); }
    }
}
