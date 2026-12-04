using System.Windows;
using System.Windows.Threading;
using BambuFilamentImporter.Services;

namespace BambuFilamentImporter;

public partial class App : Application
{
    public bool LaunchWorkspaceOnStartup { get; set; } = true;
    private System.Threading.Mutex? _instance;
    private System.Threading.EventWaitHandle? _activate;
    private System.Threading.RegisteredWaitHandle? _activationWait;
    private Workspace.WorkspaceWindow? _workspaceWindow;
    private MonitorTrayController? _tray;
    private bool _exiting;
    public bool ShouldHideToTray => !_exiting && _tray is not null;

    private void Application_Startup(object sender, StartupEventArgs e)
    {
        if (!LaunchWorkspaceOnStartup) return;
        var background = e.Args.Contains("--monitor", StringComparer.OrdinalIgnoreCase);
        var settings = AppSettingsStore.Load();
        if (background && !settings.BackgroundMonitorEnabled) { Shutdown(); return; }
        var suffix = System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value;
        _instance = new System.Threading.Mutex(true, @"Local\BFI-" + suffix, out var first);
        _activate = new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.AutoReset, @"Local\BFI-Open-" + suffix);
        if (!first)
        {
            if (!background) _activate.Set();
            Shutdown(); return;
        }
        if (!UpdateService.IsRestartAfterUpdate && BambuProcess.IsAnotherImporterRunning())
        {
            if (!background) MessageBox.Show("Another Bambu Filament Importer version is already running. Close it before starting this version.", "Importer already open");
            Shutdown(1); return;
        }
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        ThemeService.Apply(settings.DarkMode);
        _workspaceWindow = new Workspace.WorkspaceWindow();
        MainWindow = _workspaceWindow;
        _workspaceWindow.Closed += (_, _) => Shutdown();
        _activationWait = System.Threading.ThreadPool.RegisterWaitForSingleObject(_activate,
            (_, _) => Dispatcher.BeginInvoke(OpenWorkspace), null, System.Threading.Timeout.Infinite, false);
        ConfigureMonitor();
        if (!background) _workspaceWindow.Show();
        if (!string.IsNullOrWhiteSpace(UpdateService.PendingCleanupDirectory)) UpdateService.ScheduleCleanup(UpdateService.PendingCleanupDirectory);
    }
    public void ConfigureMonitor()
    {
        if (_workspaceWindow is null) return;
        if (AppSettingsStore.Load().BackgroundMonitorEnabled)
            _tray ??= new MonitorTrayController(_workspaceWindow, OpenWorkspace, ExitFromTray);
        else
        {
            _tray?.Dispose(); _tray = null;
            _workspaceWindow.SetMonitorStatus("Background monitoring is off.");
        }
    }
    public Task CheckMonitorNowAsync() => _tray?.CheckAsync() ?? Task.CompletedTask;
    private async void OpenWorkspace()
    {
        if (_workspaceWindow is null || _exiting) return;
        if (_tray is not null) await _tray.Pending;
        _workspaceWindow.Show();
        if (_workspaceWindow.WindowState == WindowState.Minimized) _workspaceWindow.WindowState = WindowState.Normal;
        _workspaceWindow.Activate();
    }
    private async void ExitFromTray()
    {
        if (_tray is not null) await _tray.Pending;
        if (_workspaceWindow?.CanExitMonitor != true) { OpenWorkspace(); return; }
        _exiting = true;
        Shutdown();
    }
    protected override void OnExit(ExitEventArgs e)
    {
        _exiting = true;
        _tray?.Dispose();
        _activationWait?.Unregister(null); _activate?.Dispose(); _instance?.Dispose();
        base.OnExit(e);
    }

    private void Application_DispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        AppLog.WriteException("Unhandled UI exception.", e.Exception);

        MessageBox.Show(
            e.Exception.Message + Environment.NewLine + Environment.NewLine +
            "The error was recorded. Use Report Bug to create a sanitized diagnostic package. The importer will remain open.",
            "Bambu Filament Importer error",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }
}
