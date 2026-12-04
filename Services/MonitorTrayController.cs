using System.Windows;
using System.Windows.Threading;
using BambuFilamentImporter.Workspace;
using Forms = System.Windows.Forms;

namespace BambuFilamentImporter.Services;

public sealed class MonitorTrayController : IDisposable
{
    private readonly WorkspaceWindow _window;
    private readonly BackgroundLibraryMonitor _monitor;
    private readonly Forms.NotifyIcon _icon;
    private readonly System.Drawing.Icon _image;
    private readonly DispatcherTimer _timer;
    private readonly Forms.ToolStripMenuItem _pause;
    private Task _pending = Task.CompletedTask;
    private bool _disposed;
    private string? _lastError;
    public Task Pending => _pending;
    public MonitorTrayController(WorkspaceWindow window, Action open, Action exit)
    {
        _window = window;
        _monitor = new(window.MonitorWorkspace) { Enabled = true };
        using var resource = Application.GetResourceStream(new Uri("pack://application:,,,/BambuFilamentImporter;component/BFI Icon.ico"))!.Stream;
        using var original = new System.Drawing.Icon(resource);
        _image = (System.Drawing.Icon)original.Clone();
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open BFI", null, (_, _) => open());
        _pause = new Forms.ToolStripMenuItem("Pause monitoring");
        _pause.Click += (_, _) =>
        {
            _monitor.Paused = !_monitor.Paused;
            _pause.Text = _monitor.Paused ? "Resume monitoring" : "Pause monitoring";
            UpdateStatus(_monitor.Paused ? "Monitoring paused." : "Monitoring resumed. Waiting for a safe check.");
        };
        menu.Items.Add(_pause);
        menu.Items.Add("Check now", null, async (_, _) => await CheckAsync());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Exit BFI and stop monitoring", null, (_, _) => exit());
        _icon = new Forms.NotifyIcon { Icon = _image, Text = "BFI · Library protection", ContextMenuStrip = menu, Visible = true };
        _icon.DoubleClick += (_, _) => open();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        _timer.Tick += async (_, _) => await CheckAsync();
        _timer.Start();
        UpdateStatus("Monitoring enabled. Waiting for Studio to close and files to settle.");
    }
    public Task CheckAsync()
    {
        if (_disposed || !_pending.IsCompleted) return _pending;
        return _pending = CheckCoreAsync();
    }
    private async Task CheckCoreAsync()
    {
        try
        {
            var result = await _window.RunMonitorCheckAsync(_monitor);
            if (result is null || _disposed) return;
            UpdateStatus(result.Message);
            if (result.Restored || (result.Error && result.Message != _lastError))
                _icon.ShowBalloonTip(5000, result.Restored ? "BFI library restored" : "BFI recovery needs attention", result.Message,
                    result.Error ? Forms.ToolTipIcon.Warning : Forms.ToolTipIcon.Info);
            if (result.Error) _lastError = result.Message;
            else if (result.Restored) _lastError = null;
        }
        catch (Exception ex)
        {
            AppLog.WriteException("Background monitor failed", ex);
            if (!_disposed) UpdateStatus("Monitor needs attention: " + ex.Message);
        }
    }
    private void UpdateStatus(string message)
    {
        _window.SetMonitorStatus(message);
        _icon.Text = ("BFI · " + message)[..Math.Min(63, message.Length + 6)];
    }
    public void Dispose()
    {
        _disposed = true; _monitor.Enabled = false; _timer.Stop();
        _icon.Visible = false; _icon.ContextMenuStrip?.Dispose(); _icon.Dispose(); _image.Dispose();
    }
}
