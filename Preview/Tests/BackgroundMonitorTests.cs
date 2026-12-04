using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using BambuFilamentImporter.Services;
using BambuFilamentImporter.Workspace;

internal static class BackgroundMonitorTests
{
    public static void Run(WorkspaceContext workspace)
    {
        var defaults = JsonSerializer.Deserialize<ImporterSettings>("{\"DarkMode\":true}")!;
        Check(defaults.DarkMode && !defaults.BackgroundMonitorEnabled && !defaults.MonitorStartWithWindows,
            "existing users keep monitoring and Windows startup off by default");
        string? version = "2.10.0.1";
        var recovery = new StudioRecoveryService(workspace, () => version);
        recovery.Capture(explicitChange: true);
        var original = recovery.ReadState()!;
        var profile = new BambuLibraryScanner(workspace.Paths).LoadCurrentFilaments().First(p => original.ProfileNames.Contains(p.Name) && !p.IsBaseProfile);
        var bytes = File.ReadAllBytes(profile.ProfilePath);
        var now = DateTime.UtcNow;
        var blocked = false;
        var monitor = new BackgroundLibraryMonitor(workspace, recovery, () => blocked, () => now);
        File.WriteAllText(profile.ProfilePath, File.ReadAllText(profile.ProfilePath) + " ");
        Check(!monitor.Check().Restored && !File.ReadAllBytes(profile.ProfilePath).SequenceEqual(bytes), "disabled monitor never repairs changed files");
        monitor.Enabled = true;
        Check(!monitor.Check().Restored, "monitor waits for a quiet period before restoring");
        now = now.AddSeconds(31); blocked = true;
        Check(!monitor.Check().Restored, "Studio or another importer running blocks automatic restoration");
        blocked = false;
        Check(!monitor.Check().Restored, "Studio closing starts a new quiet period");
        now = now.AddSeconds(31);
        Check(monitor.Check().Restored && File.ReadAllBytes(profile.ProfilePath).SequenceEqual(bytes), "same-version profile drift restores last saved settings");
        File.Delete(profile.ProfilePath);
        monitor.Check(); now = now.AddSeconds(31);
        Check(monitor.Check().Restored && File.ReadAllBytes(profile.ProfilePath).SequenceEqual(bytes), "externally deleted profile is restored without changing Studio version");
        monitor.Check(); now = now.AddSeconds(31);
        Check(!monitor.Check().Restored, "healthy library does not create a recovery loop");
        var manifestPath = Path.Combine(workspace.Paths.RoamingProfileRoot, "BBL.json");
        var manifest = BambuJson.Parse(File.ReadAllText(manifestPath))!.AsObject();
        var entries = manifest["filament_list"]!.AsArray();
        var removed = entries.First(n => n!["name"]!.GetValue<string>() == profile.Name)!;
        entries.Remove(removed);
        File.WriteAllText(manifestPath, manifest.ToJsonString());
        monitor.Check(); now = now.AddSeconds(31);
        Check(monitor.Check().Restored && recovery.Check(true) is null, "missing catalog registration is automatically restored");
        File.WriteAllText(profile.ProfilePath, File.ReadAllText(profile.ProfilePath) + " ");
        monitor.Paused = true; now = now.AddSeconds(31);
        Check(!monitor.Check().Restored, "tray pause suspends recovery");
        monitor.Paused = false; monitor.Check(); now = now.AddSeconds(31);
        Check(monitor.Check().Restored, "resuming restarts safe restoration");
        // BFI deliberately deletes a profile and captures the resulting library.
        manifest = BambuJson.Parse(File.ReadAllText(manifestPath))!.AsObject(); entries = manifest["filament_list"]!.AsArray();
        entries.Remove(entries.First(n => n!["name"]!.GetValue<string>() == profile.Name));
        File.WriteAllText(manifestPath, manifest.ToJsonString());
        File.Delete(profile.ProfilePath);
        recovery.Capture(explicitChange: true);
        monitor.Check(); now = now.AddSeconds(31);
        Check(!monitor.Check().Restored && !File.Exists(profile.ProfilePath), "intentional BFI deletion updates protection instead of being undone");
        // Restore fixture before testing version-only updates.
        recovery.Restore(new(recovery.ReadState()!, version));
        File.WriteAllBytes(profile.ProfilePath, bytes); entries.Add(removed.DeepClone());
        File.WriteAllText(manifestPath, manifest.ToJsonString()); recovery.Capture(explicitChange: true);
        var backup = recovery.ReadState()!.BackupFile;
        version = "2.11.0.1"; monitor.Check(); now = now.AddSeconds(31);
        Check(monitor.Check().Restored && recovery.ReadState()!.StudioVersion == version, "version-only Studio updates refresh protected configuration");
        Check(File.Exists(Path.Combine(workspace.BackupFolder, "StudioRecovery", backup)), "automatic recovery retains previous backups");
        version = null; monitor.Check(); now = now.AddSeconds(31);
        Check(!monitor.Check().Restored && recovery.ReadState()!.StudioVersion == "2.11.0.1", "unknown Studio version never replaces the known-good backup");
        version = "2.11.0.1";
        backup = Path.Combine(workspace.BackupFolder, "StudioRecovery", recovery.ReadState()!.BackupFile);
        var archive = File.ReadAllBytes(backup);
        File.WriteAllText(backup, "bad archive"); monitor.Check(); now = now.AddSeconds(31);
        var before = WorkspaceContext.Fingerprint(workspace.Paths);
        Check(monitor.Check().Error && WorkspaceContext.Fingerprint(workspace.Paths) == before, "corrupt backup fails without changing library files");
        File.WriteAllBytes(backup, archive);
        Check(monitor.Check().Message.Contains("retry"), "recovery errors back off before retrying");
        now = now.AddMinutes(6); monitor.Check(); now = now.AddSeconds(31);
        Check(!monitor.Check().Error, "monitor recovers after a temporary backup error");
        manifest = BambuJson.Parse(File.ReadAllText(manifestPath))!.AsObject();
        var entry = manifest["filament_list"]!.AsArray().First(n => n!["name"]!.GetValue<string>() == profile.Name)!;
        var pathText = entry["sub_path"]!.GetValue<string>();
        entry["sub_path"] = pathText.ToUpperInvariant();
        File.WriteAllText(manifestPath, manifest.ToJsonString());
        monitor.Check(); now = now.AddSeconds(31);
        Check(!monitor.Check().Restored, "case-only Windows path differences do not cause repeated recovery");
        entry["sub_path"] = pathText; File.WriteAllText(manifestPath, manifest.ToJsonString());
        // A new native entry must remain intact and must not trigger a restore.
        manifest = BambuJson.Parse(File.ReadAllText(manifestPath))!.AsObject();
        manifest["new_bambu_metadata"] = "preserve";
        File.WriteAllText(manifestPath, manifest.ToJsonString());
        monitor.Check(); now = now.AddSeconds(31);
        Check(!monitor.Check().Restored && File.ReadAllText(manifestPath).Contains("preserve"), "unrelated system catalog updates are preserved");
    }
    private static void Check(bool condition, string name)
    { if (!condition) throw new Exception("FAIL " + name); Console.WriteLine("PASS " + name); }
}
