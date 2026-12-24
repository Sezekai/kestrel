using System.Windows;
using System.Windows.Threading;
using Kestrel.Core;
using Kestrel.Data;
using Sezekai.Updates;

namespace Kestrel.App;

/// <summary>
/// Updating from inside Kestrel (the shared update kit, app-standards/updates): a check a few seconds after start-up and twice
/// a day, the title-bar button and Settings → About, asking first (version, size, what's new), the download as a job with the
/// full progress display and Stop, then "Restart now" or "When I quit". The release's own apply-update.ps1 swaps the App
/// folder while Kestrel is closed and opens the new version; settings, tags and thumbnails live outside App.
/// </summary>
public partial class MainWindow
{
    private readonly AppUpdater _updater = AppUpdates.Make();
    private Release? _latest;
    private bool _checking;
    private string? _checkError;
    private JobProgress? _updateJob;
    private CancellationTokenSource? _updateCts;
    private bool _installOnQuit, _quitting, _installing;
    private DispatcherTimer? _updateTimer;

    private bool UpdateReady => _latest is { } r && _updater.ReadyVersion == r.Version;

    private void StartUpdateChecks()
    {
        // "Updated to X", once
        string now = AppUpdates.Current, last = _settings.LastVersion;
        if (last.Length > 0 && last != now && AppUpdater.IsNewer(now, last)) Toast($"Updated to Kestrel {now}.");
        if (last != now) { _settings.LastVersion = now; _settings.Save(); }

        _ = Dispatcher.InvokeAsync(async () => { await Task.Delay(5000); await CheckForUpdate(quiet: true); });
        _updateTimer = new DispatcherTimer(TimeSpan.FromHours(12), DispatcherPriority.Background, async (_, _) => await CheckForUpdate(quiet: true), Dispatcher);
        _updateTimer.Start();

        // a minute after start-up: tidy what an update left behind, and say if the last one didn't finish
        _ = Dispatcher.InvokeAsync(async () =>
        {
            await Task.Delay(TimeSpan.FromMinutes(1));
            var outcome = await Task.Run(() => _updater.FinishOnStart());
            if (outcome is { Ok: false } o) { AppLog.Error("The last update didn't finish: " + o.Message); Toast("The last update didn't finish: " + o.Message, true); }
            else if (outcome is { Ok: true } ok) AppLog.Info("Update finished: " + ok.Message);
        });
    }

    /// <summary>Asks GitHub for the newest release. Quiet (at start-up, twice a day) speaks only when there's a newer one.</summary>
    private async Task CheckForUpdate(bool quiet)
    {
        if (_checking || _updater.Busy) return;
        _checking = true; _checkError = null;
        RefreshUpdateUi();
        try
        {
            var r = await _updater.CheckAsync();
            bool wasKnown = _latest?.Version == r.Version;
            _latest = r;
            if (r.Newer)
            {
                if (!wasKnown || !quiet) Toast($"Kestrel {r.Version} is out (you have {AppUpdates.Current}). Update is in the title bar and Settings → About.");
            }
            else if (!quiet) Toast($"You have the newest version ({AppUpdates.Current}).");
        }
        catch (Exception e)
        {
            _checkError = e is UpdateException ? e.Message : "GitHub couldn't be reached. Is the internet on?";
            AppLog.Info("Couldn't check for a new version: " + e.Message);
            if (!quiet) Toast(_checkError, true);
        }
        finally { _checking = false; RefreshUpdateUi(); }
    }

    private void RefreshUpdateUi()
    {
        bool busy = _updateJob is { Finished: false };
        if (UpdateReady)
        {
            UpdateBtn.Content = "Restart to update";
            UpdateBtn.ToolTip = $"Kestrel {_latest!.Version} is downloaded and checked: restart into it.";
            UpdateBtn.Visibility = Visibility.Visible;
        }
        else if (_latest is { Newer: true } r && !busy)
        {
            UpdateBtn.Content = $"Update to {r.Version}";
            UpdateBtn.ToolTip = $"You have {AppUpdates.Current}. Downloads Kestrel {r.Version} here, then restarts into it. Nothing to unzip.";
            UpdateBtn.Visibility = Visibility.Visible;
        }
        else UpdateBtn.Visibility = Visibility.Collapsed;
        if (SettingsOpen && _settingsWin?.Title == "Settings") OpenSettings();
    }

    private void OnUpdateClick(object s, RoutedEventArgs e) => _ = StartUpdate();

    private static string Mb(long b) => $"{b / 1048576.0:0.0} MB";

    /// <summary>The Update button: asks, downloads with progress, then offers to restart.</summary>
    private async Task StartUpdate()
    {
        if (UpdateReady) { FinishUpdate(); return; }
        if (_latest is not { Newer: true } r || _updater.Busy) return;
        if (_updater.CantUpdate() is { } why)
        {
            if (Dialog.Ask(DialogOwner, "Update Kestrel by hand", why, "Open the download page", false)) OpenPath(string.IsNullOrEmpty(r.Page) ? $"https://github.com/{AppUpdates.Repo}/releases/latest" : r.Page);
            return;
        }
        var notes = string.Join("\n", r.Notes.Replace("\r", "").Split('\n').Where(l => l.Trim().Length > 0).Take(10));
        string text = $"It downloads from GitHub ({(r.Size > 0 ? Mb(r.Size) : "size not known")}) and is checked. Then Kestrel closes, the new version goes in place of this one, and Kestrel opens again. "
            + "Your settings, tags, levels and thumbnails aren't touched, and if anything goes wrong the old version is put back."
            + (notes.Length > 0 ? "\n\nWhat's new:\n" + notes : "");
        if (!Dialog.Ask(DialogOwner, $"Update to Kestrel {r.Version}?", text, "Download" + (r.Size > 0 ? " " + Mb(r.Size) : ""), false)) return;

        var job = _updateJob = new JobProgress($"Downloading Kestrel {r.Version}", (int)Math.Max(0, r.Size / 1024));
        _updateCts = new CancellationTokenSource();
        RefreshUpdateUi(); UpdateStatus();
        try
        {
            await Task.Run(() => _updater.DownloadAsync(r, (done, total) =>
            {
                if (total > 0) job.Total = (int)(total / 1024);
                job.SetDone((int)(done / 1024));
                job.Current = r.Asset;
            }, _updateCts.Token));
            job.Finish();
            AppLog.Info($"Kestrel {r.Version} downloaded and checked.");
            RefreshUpdateUi(); UpdateStatus();
            FinishUpdate();
        }
        catch (OperationCanceledException)
        {
            job.Finish();
            Toast("The update download was stopped. Nothing was changed.");
        }
        catch (Exception e)
        {
            job.Finish();
            AppLog.Error(e.Message);
            Toast(e.Message, true);
        }
        finally { _updateJob = null; RefreshUpdateUi(); UpdateStatus(); }
    }

    private void StopUpdate() => _updateCts?.Cancel();

    private string UpdateAmounts()
    {
        double bps = _updater.BytesPerSecond;
        long total = _updater.Total;
        return (total > 0 ? $"{_updater.Received * 100.0 / total:0}%  ·  " : "") + $"{Mb(_updater.Received)} of {(total > 0 ? Mb(total) : "?")}" + (bps > 0 ? $"  ·  {bps / 1048576:0.0} MB/s" : "");
    }

    private string UpdateLeft() => _updater.TimeLeft is { } t ? Human.Left(t.TotalSeconds) : "working out time left…";

    /// <summary>Downloaded: restart now, or when Kestrel is closed.</summary>
    private void FinishUpdate()
    {
        if (!UpdateReady) return;
        string v = _latest!.Version;
        var (pick, _) = Dialog.Choose(DialogOwner, "Restart to finish?", $"Kestrel {v} is downloaded and checked. Kestrel closes for a few seconds while it's put in place, then opens again.",
            new[] { "Restart now", "When I close Kestrel" }, false);
        if (pick == 0) InstallNow();
        else if (pick == 1) { _installOnQuit = true; Toast($"Kestrel {v} goes in when you close Kestrel."); }
    }

    private void InstallNow()
    {
        try
        {
            _updater.Install(restart: true);
            _installing = true;
            QuitProperly();
        }
        catch (Exception e)
        {
            // the install didn't start: stay open, with the update still ready to try again
            AppLog.Error("The update couldn't be started: " + e.Message);
            Toast("The update couldn't be started: " + e.Message, true);
        }
    }

    /// <summary>On the way out, when "When I close Kestrel" was chosen.</summary>
    private void InstallOnQuitIfWanted()
    {
        if (!_installOnQuit || !UpdateReady || _installing) return;
        try { _updater.Install(restart: false); }
        catch (Exception e) { AppLog.Error("The update couldn't be installed on the way out: " + e.Message); }
    }

    /// <summary>Closes Kestrel properly (the update, and --quit): lets a file operation finish, closes its other windows, saves
    /// and quits. Never just hides.</summary>
    internal async void QuitProperly()
    {
        if (_quitting) return;
        _quitting = true;
        _updateCts?.Cancel();
        for (int i = 0; i < 600 && _opJob is { Finished: false }; i++)
        {
            if (i == 0) AppLog.Info("Closing once the file operation that's running finishes.");
            await Task.Delay(100);
        }
        foreach (Window w in Application.Current.Windows.Cast<Window>().ToList())
            if (w != this) try { w.Close(); } catch { }
        await Task.Delay(50);
        Close();
        Application.Current.Shutdown();
    }
}
