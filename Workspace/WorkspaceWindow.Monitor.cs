using System.Windows;
using BambuFilamentImporter.Services;

namespace BambuFilamentImporter.Workspace;

public partial class WorkspaceWindow
{
    public WorkspaceContext MonitorWorkspace => _workspace;
    public bool MonitorEnabled => !_workspace.IsPreview && AppSettingsStore.Load().BackgroundMonitorEnabled;
    public bool CanExitMonitor => !_busy && CanLeaveEditor();
    public void SetMonitorStatus(string message) => BackgroundMonitorStatus.Text = message;
    private void LoadMonitorSettings()
    {
        var settings = AppSettingsStore.Load();
        BackgroundMonitorCheck.IsChecked = !_workspace.IsPreview && settings.BackgroundMonitorEnabled;
        MonitorStartupCheck.IsChecked = !_workspace.IsPreview && settings.MonitorStartWithWindows;
        BackgroundMonitorCheck.IsEnabled = !_workspace.IsPreview;
        MonitorStartupCheck.IsEnabled = !_workspace.IsPreview && settings.BackgroundMonitorEnabled;
        MonitorCheckNowButton.IsEnabled = !_workspace.IsPreview && settings.BackgroundMonitorEnabled;
    }
    private void MonitorSetting_Click(object sender, RoutedEventArgs e)
    {
        if (_workspace.IsPreview) return;
        var previous = AppSettingsStore.Load();
        var enabled = BackgroundMonitorCheck.IsChecked == true;
        var startup = enabled && MonitorStartupCheck.IsChecked == true;
        try
        {
            MonitorStartupRegistration.SetEnabled(startup);
            AppSettingsStore.Update(s => { s.BackgroundMonitorEnabled = enabled; s.MonitorStartWithWindows = startup; });
            (Application.Current as App)?.ConfigureMonitor();
        }
        catch (Exception ex)
        {
            MonitorStartupRegistration.SetEnabled(previous.MonitorStartWithWindows && previous.BackgroundMonitorEnabled);
            AppSettingsStore.Save(previous);
            MessageBox.Show(this, ex.Message, "Background monitor");
        }
        LoadMonitorSettings();
    }
    private async void MonitorCheckNow_Click(object sender, RoutedEventArgs e)
    { if (Application.Current is App app) await app.CheckMonitorNowAsync(); }
    public async Task<MonitorResult?> RunMonitorCheckAsync(BackgroundLibraryMonitor monitor)
    {
        if (_busy || _checkingUpdates || _settings.Any(s => s.IsModified) || HasUnsavedFilamentAttributes)
            return new("Waiting for your BFI operation or unsaved edits to finish.");
        _busy = true;
        Navigation.IsEnabled = false;
        UpdateControls();
        try
        {
            var result = await Task.Run(monitor.Check);
            if (result.Restored)
            {
                InvalidateAdvancedPlan(); _plan = null;
                if (_ready) await ReloadAsync();
                Log(result.Message);
            }
            return result;
        }
        finally { _busy = false; Navigation.IsEnabled = true; UpdateControls(); }
    }
}
