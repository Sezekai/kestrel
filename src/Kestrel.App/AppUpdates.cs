using System.IO;
using Kestrel.Data;
using Sezekai.Updates;

namespace Kestrel.App;

/// <summary>
/// Kestrel's use of the shared update kit (app-standards/updates, Kestrel.Data/Updates/AppUpdater.cs, unchanged): which
/// repo, which version this is, and the CI test hooks. The window (MainWindow.Updates.cs) has the buttons and progress.
/// </summary>
public static class AppUpdates
{
    public const string Repo = "Sezekai/kestrel";

    /// <summary>This build's version, "0.4.0".</summary>
    public static string Real => typeof(App).Assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}" : "dev";

    /// <summary>The version the updater compares with: this build's, unless the CI test pretends to be older (KESTREL_PRETEND_VERSION).</summary>
    public static string Current => Environment.GetEnvironmentVariable("KESTREL_PRETEND_VERSION") is { Length: > 0 } p ? p : Real;

    public static AppUpdater Make() => new(new UpdateConfig("Kestrel", Repo, Current, s => AppLog.Info(s),
        Api: Environment.GetEnvironmentVariable("KESTREL_UPDATE_API") is { Length: > 0 } a ? a : null));

    /// <summary>--selftest-update: as an old copy, find this release on the test's stand-in for GitHub, download it, check
    /// it and start the install. 0 when it worked; 2 nothing newer, 3 download, 4 install.</summary>
    public static async Task<int> Selftest()
    {
        var u = Make();
        Release r;
        try { r = await u.CheckAsync(); }
        catch (Exception e) { AppLog.Error("Update self-test: the check failed: " + e.Message); return 2; }
        if (!r.Newer) { AppLog.Error($"Update self-test: {r.Version} isn't newer than {Current}."); return 2; }
        try { await u.DownloadAsync(r, null, CancellationToken.None); }
        catch (Exception e) { AppLog.Error("Update self-test: " + e.Message); return 3; }
        try { u.Install(restart: true, restartArgs: "--selftest-update-done"); }
        catch (Exception e) { AppLog.Error("Update self-test: the install couldn't start: " + e.Message); return 4; }
        return 0;
    }

    /// <summary>--selftest-update-done: the new version started after the swap.</summary>
    public static int SelftestDone()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.Logs);
            File.WriteAllText(Path.Combine(AppPaths.Logs, "update-selftest.txt"), $"UPDATED {Real}");
            return 0;
        }
        catch (Exception e) { AppLog.Error("Update self-test: " + e.Message); return 1; }
    }
}
