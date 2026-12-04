using Microsoft.Win32;

namespace BambuFilamentImporter.Services;

public static class MonitorStartupRegistration
{
    private const string ValueName = "BambuFilamentImporterMonitor";
    public static void SetEnabled(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
        if (enabled)
        {
            var executable = Environment.ProcessPath ?? throw new InvalidOperationException("Application path is unavailable.");
            key.SetValue(ValueName, "\"" + executable + "\" --monitor");
        }
        else key.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}
