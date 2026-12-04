using System.IO;
using System.Security.Cryptography;
using System.Text;
using BambuFilamentImporter.Services;

namespace BambuFilamentImporter.Workspace;

public sealed record MonitorResult(string Message, bool Restored = false, bool Error = false);

/// <summary>One serialized check, with a quiet period before any recovery writes.</summary>
public sealed class BackgroundLibraryMonitor
{
    private readonly WorkspaceContext _workspace;
    private readonly StudioRecoveryService _recovery;
    private readonly Func<bool> _blocked;
    private readonly Func<DateTime> _now;
    private string? _observation;
    private DateTime _stableSince, _retryAfter;
    public bool Enabled { get; set; }
    public bool Paused { get; set; }
    public BackgroundLibraryMonitor(WorkspaceContext workspace, StudioRecoveryService? recovery = null,
        Func<bool>? blocked = null, Func<DateTime>? now = null)
    {
        _workspace = workspace;
        _recovery = recovery ?? new StudioRecoveryService(workspace);
        _blocked = blocked ?? (() => BambuProcess.IsStudioRunning() || WorkspaceContext.IsAnotherWorkspaceRunning());
        _now = now ?? (() => DateTime.UtcNow);
    }
    public MonitorResult Check()
    {
        if (!Enabled || Paused || _blocked())
        {
            _observation = null;
            return new(!Enabled ? "Background monitoring is off." : Paused ? "Monitoring paused." : "Waiting for Bambu Studio and other BFI windows to close.");
        }
        if (_now() < _retryAfter) return new("Recovery will retry in a few minutes. Your backup is kept.");
        try
        {
            // Include the recovery record so BFI edits reset the quiet period instead of being undone.
            var signature = Observation();
            if (signature != _observation)
            {
                _observation = signature; _stableSince = _now();
                return new("Waiting for Studio files to settle…");
            }
            if (_now() - _stableSince < TimeSpan.FromSeconds(30)) return new("Waiting for Studio files to settle…");
            if (_recovery.CurrentVersion is null) return new("Waiting for a readable Bambu Studio version. Your previous backup is kept.");
            var state = _recovery.ReadState();
            if (state is null)
            {
                if (!_recovery.Capture()) return new("Waiting for a readable Studio installation to save your first recovery point.");
                state = _recovery.ReadState();
            }
            var offer = _recovery.Check(includeCatalogChanges: true);
            if (offer is null) return new($"Monitoring · {state?.ProfileNames.Count ?? 0} imported system profiles protected.");
            if (_blocked() || Observation() != signature) { _observation = null; return new("Studio files changed; waiting before recovery."); }
            _recovery.Restore(offer);
            _observation = null;
            return new($"Restored {offer.Saved.ProfileNames.Count} imported system profiles at {_now().ToLocalTime():t}.", Restored: true);
        }
        catch (Exception ex)
        {
            _observation = null; _retryAfter = _now().AddMinutes(5);
            AppLog.WriteException("Background library recovery deferred", ex);
            return new("Recovery needs attention: " + ex.Message, Error: true);
        }
    }
    private string Observation()
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var roots = new[] { _workspace.Paths.RoamingProfileRoot, _workspace.Paths.ProgramProfileRoot };
        foreach (var root in roots)
        {
            hash.AppendData(Encoding.UTF8.GetBytes(root));
            if (!Directory.Exists(root)) continue;
            foreach (var path in Directory.EnumerateFiles(root, "*.json", SearchOption.AllDirectories).Order(StringComparer.OrdinalIgnoreCase))
            {
                var info = new FileInfo(path);
                hash.AppendData(Encoding.UTF8.GetBytes(path + "|" + info.Length + "|" + info.LastWriteTimeUtc.Ticks));
            }
        }
        hash.AppendData(Encoding.UTF8.GetBytes(_recovery.CurrentVersion + "|" + _recovery.ReadState()?.BackupFile));
        return Convert.ToHexString(hash.GetHashAndReset());
    }
}
