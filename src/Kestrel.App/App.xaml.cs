using System.Runtime;
using System.Threading.Tasks;
using System.Threading;
using System.Windows;
using Kestrel.Data;

namespace Kestrel.App;

public partial class App : Application
{
    /// <summary>The build's start-up check: open, take pictures of each screen, close.</summary>
    public static bool SelfTest { get; private set; }
    public static string? ShotsDir => Environment.GetEnvironmentVariable("KESTREL_SHOTS");

    private static Mutex? _instance;
    private static EventWaitHandle? _wake;
    private const string InstanceName = "Kestrel.SingleInstance.b71e";

    protected override void OnStartup(StartupEventArgs e)
    {
        // "--quit": ask a running Kestrel to close properly (the update kit, Tether). It never opens a window.
        if (e.Args.Contains("--quit")) { AskToQuit(); Shutdown(0); return; }
        SelfTest = e.Args.Contains("--selftest");
        GCSettings.LatencyMode = GCLatencyMode.SustainedLowLatency;
        AppLog.Start();
        AppLog.Info($"Kestrel {Version} starting. Data: {AppPaths.Data} · Root: {AppPaths.Root}");
        DispatcherUnhandledException += (_, a) =>
        {
            var p = AppLog.Crash(a.Exception, "working in the window");
            AppLog.Error("Something went wrong: " + a.Exception.Message + (p is null ? "" : $" (details in {p})"));
            a.Handled = true;
            if (SelfTest) Shutdown(1);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, a) => AppLog.Crash(a.ExceptionObject as Exception, "running in the background");
        base.OnStartup(e);
        // the update kit's CI test hooks: no window
        if (e.Args.Contains("--selftest-update-done")) { ShutdownMode = ShutdownMode.OnExplicitShutdown; Shutdown(AppUpdates.SelftestDone()); return; }
        if (e.Args.Contains("--selftest-update")) { ShutdownMode = ShutdownMode.OnExplicitShutdown; _ = RunUpdateSelftest(); return; }
        if (!SelfTest && !TakeInstance()) { Shutdown(); return; }
        try { Looks.Apply(Looks.Load().Current); } catch (Exception ex) { AppLog.Warn("The look couldn't be used, so the default is: " + ex.Message); }
        var w = new MainWindow();
        MainWindow = w;
        if (SelfTest) w.ContentRendered += async (_, _) => { int code = await w.RunSelfTest(); ShutdownMode = ShutdownMode.OnExplicitShutdown; Shutdown(code); };
        w.Show();
    }

    public static string Version => typeof(App).Assembly.GetName().Version is { } v ? $"v{v.Major}.{v.Minor}.{v.Build}" : "v0";

    private async Task RunUpdateSelftest()
    {
        int code = await AppUpdates.Selftest();
        Shutdown(code);
    }

    private static string User => Environment.UserName.Replace('\\', '_');

    /// <summary>--quit: tells the Kestrel that's open to close properly. With none open, does nothing.</summary>
    private static void AskToQuit()
    {
        try
        {
            using var m = new Mutex(false, $"Local\\{InstanceName}.{User}");
            bool free;
            try { free = m.WaitOne(0); } catch (AbandonedMutexException) { free = true; }
            if (free) { m.ReleaseMutex(); return; } // nothing running
            if (EventWaitHandle.TryOpenExisting($"Local\\{InstanceName}.{User}.quit", out var quit)) using (quit) quit.Set();
        }
        catch { }
    }

    /// <summary>True when this is the only Kestrel. Otherwise the open one is told to come forward and this one ends.</summary>
    private static bool TakeInstance()
    {
        try
        {
            string user = Environment.UserName.Replace('\\', '_');
            _instance = new Mutex(false, $"Local\\{InstanceName}.{user}");
            bool mine;
            try { mine = _instance.WaitOne(0); } catch (AbandonedMutexException) { mine = true; }
            _wake = new EventWaitHandle(false, EventResetMode.AutoReset, $"Local\\{InstanceName}.{user}.wake");
            if (!mine) { _wake.Set(); return false; }
            var quit = new EventWaitHandle(false, EventResetMode.AutoReset, $"Local\\{InstanceName}.{user}.quit");
            new Thread(() =>
            {
                try { quit.WaitOne(); } catch { return; }
                AppLog.Info("Asked to quit (--quit).");
                Current?.Dispatcher.BeginInvoke(() => (Current.MainWindow as MainWindow)?.QuitProperly());
            }) { IsBackground = true, Name = "Kestrel: quit" }.Start();
            new Thread(() =>
            {
                while (true)
                {
                    try { _wake.WaitOne(); } catch { return; }
                    Current?.Dispatcher.BeginInvoke(() =>
                    {
                        if (Current.MainWindow is not { } w) return;
                        if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
                        w.Show(); w.Activate(); w.Topmost = true; w.Topmost = false;
                    });
                }
            }) { IsBackground = true, Name = "Kestrel: another start" }.Start();
            return true;
        }
        catch { return true; }
    }
}
