using System.IO;
using System.Text.Json.Nodes;
using BambuFilamentImporter.Models;
using BambuFilamentImporter.Services;
using BambuFilamentImporter.Workspace;

internal static class FilamentCustomizationTests
{
    public static void Run(WorkspaceContext workspace, ProductChoice product)
    {
        var store = new FilamentCustomizationStore(workspace);
        var profile = new BambuLibraryScanner(workspace.Paths).LoadCurrentFilaments().First(p => p.ProductName == product.Name && p.StorageKind == FilamentStorageKind.SystemCatalog && !p.IsBaseProfile);
        var settings = store.Load(profile);
        var low = settings.Single(s => s.Key == "nozzle_temperature_range_low");
        var high = settings.Single(s => s.Key == "nozzle_temperature_range_high");
        var before = WorkspaceContext.Fingerprint(workspace.Paths);
        low.Value = "241"; high.Value = "271";
        var record = store.Save(profile, settings, "");
        Check(record.Pending && record.Saved.Count == 2 && WorkspaceContext.Fingerprint(workspace.Paths) == before, "saving filament attributes changes BFI only, not Studio");
        Check(Directory.GetFiles(store.HistoryFolder, "*.json").Length > 0, "new filament revision is automatically backed up");
        var restarted = new FilamentCustomizationStore(workspace);
        Check(restarted.Load(profile).Single(s => s.Key == low.Key).Value == "241", "saved filament edits survive restarting BFI before installation");
        // A saved draft must not silently change the next imported printer.
        var x1 = new PrinterTarget { Vendor = "BBL", ModelName = "Bambu Lab X1 Carbon", ProfileSuffix = "BBL X1C", MachinePresetNames = ["Bambu Lab X1 Carbon 0.4 nozzle"] };
        ImportPlan.Create(workspace.Paths, [product], [x1], ImportDestination.Both).Apply(workspace);
        var x1Profile = store.Targets(profile).Single(p => p.Name.EndsWith("@BBL X1C"));
        Check(new FilamentSettingsService(workspace.Paths).Load(x1Profile).Single(s => s.Key == low.Key).Value != "241", "saved but uninstalled draft never follows a new printer import");
        var oldX1 = BambuJson.Parse(File.ReadAllText(x1Profile.ProfilePath))!.AsObject(); oldX1["filament_flow_ratio"] = new JsonArray("0.913");
        File.WriteAllText(x1Profile.ProfilePath, oldX1.ToJsonString());
        var customs = new BambuLibraryScanner(workspace.Paths).LoadCurrentFilaments().Where(p => p.StorageKind == FilamentStorageKind.UserPreset).ToDictionary(p => p.ProfilePath, p => File.ReadAllText(p.ProfilePath));
        var targets = store.Targets(profile);
        var count = store.Install(profile, record.Revision, WorkspaceContext.Fingerprint(workspace.Paths));
        Check(count == targets.Count && targets.All(p => new FilamentSettingsService(workspace.Paths).Load(p).Single(s => s.Key == low.Key).Value == "241"), "explicit install applies chosen attributes to every printer profile and shared base");
        Check(BambuJson.Parse(File.ReadAllText(x1Profile.ProfilePath))!["filament_flow_ratio"]![0]!.GetValue<string>() == "0.913", "install preserves unrelated printer-specific tuning");
        Check(customs.All(p => File.ReadAllText(p.Key) == p.Value), "system filament edits leave the custom library untouched");
        Check(!store.Read(profile).Pending && Directory.GetFiles(workspace.BackupFolder, "*.bflbackup").Length > 0, "successful installation marks saved edits installed and creates a Studio backup");
        var a1 = new PrinterTarget { Vendor = "BBL", ModelName = "Bambu Lab A1", ProfileSuffix = "BBL A1", MachinePresetNames = ["Bambu Lab A1 0.4 nozzle"] };
        ImportSelectionPlan.Create(workspace.Paths, [product], [a1]).Apply(workspace);
        var a1Profile = store.Targets(profile).Single(p => p.Name.EndsWith("@BBL A1"));
        Check(new FilamentSettingsService(workspace.Paths).Load(a1Profile).Single(s => s.Key == low.Key).Value == "241", "installed filament edits follow future printers through compact imports");
        settings = store.Load(profile); settings.Single(s => s.Key == low.Key).Value = "245";
        var pending = store.Save(profile, settings, record.Revision);
        Check(pending.Installed[low.Key].Contains("241") && pending.Pending, "a newer saved draft keeps the previously installed revision active");
        var snapshot = WorkspaceContext.Fingerprint(workspace.Paths);
        Throws<IOException>(() => store.Install(profile, record.Revision, snapshot), "stale saved revision cannot be installed");
        Throws<IOException>(() => store.Install(profile, pending.Revision, "stale"), "changed Studio library requires a new review");
        settings = store.Load(profile); settings.Single(s => s.Key == low.Key).Value = "999";
        Throws<InvalidDataException>(() => store.Save(profile, settings, pending.Revision), "minimum temperature above maximum is rejected before saving");
        Check(store.Read(profile).Revision == pending.Revision && WorkspaceContext.Fingerprint(workspace.Paths) == snapshot, "validation failure preserves saved revisions and Studio profiles");
        settings.Single(s => s.Key == low.Key).Value = "hot";
        Throws<InvalidDataException>(() => store.Save(profile, settings, pending.Revision), "invalid numeric temperature is rejected");
        var manifestPath = Path.Combine(workspace.Paths.RoamingProfileRoot, "BBL.json");
        var goodManifest = File.ReadAllText(manifestPath);
        var brokenManifest = BambuJson.Parse(goodManifest)!.AsObject();
        var brokenPath = Path.Combine(workspace.Paths.RoamingProfileRoot, "BBL", "filament", "BrokenRollbackFixture.json");
        File.WriteAllText(brokenPath, "{\"name\":\"Broken rollback fixture\",\"inherits\":\"Missing rollback parent\"}");
        brokenManifest["filament_list"]!.AsArray().Add(new JsonObject { ["name"] = "Broken rollback fixture", ["sub_path"] = "filament/BrokenRollbackFixture.json" });
        File.WriteAllText(manifestPath, brokenManifest.ToJsonString());
        var beforeFailure = WorkspaceContext.Fingerprint(workspace.Paths);
        Throws<IOException>(() => store.Install(profile, pending.Revision, beforeFailure), "post-install validation failure rolls back the filament transaction");
        Check(WorkspaceContext.Fingerprint(workspace.Paths) == beforeFailure && store.Read(profile).Pending
            && store.Read(profile).Installed[low.Key].Contains("241"), "failed installation rolls back Studio files and retains the previous installed BFI revision");
        File.WriteAllText(manifestPath, goodManifest); File.Delete(brokenPath);
        // Simulate manufacturer replacement through advanced import: active BFI overrides win.
        var package = PackageReader.Load(product.PackagePath);
        foreach (var p in package.Manifest.Profiles) { p.IsSelected = p.Name == product.ProfileName; p.IsDuplicate = false; }
        var advanced = AdvancedImportPlan.Create(workspace.Paths, package, [x1], ImportDestination.Both);
        var mirrored = store.WithInstalledEdits(advanced.Package, ImportDestination.Both);
        var mirrorEntry = mirrored.Manifest.Profiles.First(p => p.IsSelected && p.Name.EndsWith("@BBL X1C"));
        Check(BambuJson.Parse(mirrored.ProfileJsonByPath[mirrorEntry.OriginalRelativePath])![low.Key]![0]!.GetValue<string>() == "241",
            "administrator mirror packages include installed BFI tuning instead of pending drafts");
        advanced.Apply(workspace);
        Check(new FilamentSettingsService(workspace.Paths).Load(x1Profile).Single(s => s.Key == low.Key).Value == "241", "manufacturer replacement preserves installed BFI edits without applying pending drafts");
        // Recovery snapshots must contain the installed cross-printer values.
        string version = "test-before";
        var recovery = new StudioRecoveryService(workspace, () => version);
        recovery.Capture(explicitChange: true, acceptVersionChange: true, importedNames: store.Targets(profile).Select(p => p.Name));
        File.Delete(x1Profile.ProfilePath); version = "test-after";
        recovery.Restore(recovery.Check()!);
        Check(new FilamentSettingsService(workspace.Paths).Load(x1Profile).Single(s => s.Key == low.Key).Value == "241" && store.Read(profile).Pending,
            "Studio update recovery preserves installed tuning and keeps newer BFI drafts separate");
        ImportSelectionPlan.Create(workspace.Paths, [product], [x1], useCustom: true).Apply(workspace);
        var custom = new BambuLibraryScanner(workspace.Paths).LoadCurrentFilaments().First(p => p.StorageKind == FilamentStorageKind.UserPreset && p.ProductName == product.Name);
        var systemBeforeCustom = store.Targets(profile).ToDictionary(p => p.ProfilePath, p => File.ReadAllText(p.ProfilePath));
        var customSettings = store.Load(custom); customSettings.Single(s => s.Key == low.Key).Value = "242";
        var customRecord = store.Save(custom, customSettings, store.Read(custom).Revision);
        store.Install(custom, customRecord.Revision, WorkspaceContext.Fingerprint(workspace.Paths));
        Check(systemBeforeCustom.All(p => File.ReadAllText(p.Key) == p.Value), "custom-library filament edits do not change matching system profiles");
        ImportSelectionPlan.Create(workspace.Paths, [product], [a1], useCustom: true).Apply(workspace);
        var newCustom = store.Targets(custom).Single(p => p.Name.EndsWith("@BBL A1 (Custom)"));
        Check(new FilamentSettingsService(workspace.Paths).Load(newCustom).Single(s => s.Key == low.Key).Value == "242",
            "installed custom-library tuning follows newly added custom printer presets");
    }
    private static void Check(bool condition, string label) { if (!condition) throw new Exception("FAIL " + label); Console.WriteLine("PASS " + label); }
    private static void Throws<T>(Action action, string label) where T : Exception
    { try { action(); } catch (T) { Check(true, label); return; } throw new Exception("FAIL " + label); }
}
