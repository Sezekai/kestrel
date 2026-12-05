using System.Runtime;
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
        if (!SelfTest && !TakeInstance()) { Shutdown(); return; }
        try { Looks.Apply(Looks.Load().Current); } catch (Exception ex) { AppLog.Warn("The look couldn't be used, so the default is: " + ex.Message); }
        var w = new MainWindow();
        MainWindow = w;
        if (SelfTest) w.ContentRendered += async (_, _) => { int code = await w.RunSelfTest(); ShutdownMode = ShutdownMode.OnExplicitShutdown; Shutdown(code); };
        w.Show();
    }

    public static string Version => typeof(App).Assembly.GetName().Version is { } v ? $"v{v.Major}.{v.Minor}.{v.Build}" : "v0";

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
