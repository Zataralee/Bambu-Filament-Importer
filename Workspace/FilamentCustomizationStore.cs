using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using BambuFilamentImporter.Models;
using BambuFilamentImporter.Services;

namespace BambuFilamentImporter.Workspace;

public sealed class FilamentCustomization
{
    public string Key { get; set; } = "";
    public string Product { get; set; } = "";
    public string Revision { get; set; } = "";
    public DateTime SavedUtc { get; set; }
    public Dictionary<string, string> Saved { get; set; } = [];
    public Dictionary<string, string> Installed { get; set; } = [];
    public bool Pending => !Saved.OrderBy(p => p.Key).SequenceEqual(Installed.OrderBy(p => p.Key));
}

/// <summary>User tuning lives outside Studio and manufacturer downloads. Drafts require explicit installation.</summary>
public sealed class FilamentCustomizationStore(WorkspaceContext workspace)
{
    private readonly FilamentSettingsService _settings = new(workspace.Paths);
    public string Folder => Path.Combine(workspace.Root, "FilamentEdits");
    public string HistoryFolder => Path.Combine(workspace.BackupFolder, "FilamentEdits");
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    public static string Key(CurrentFilamentEntry profile) => string.Join("|", profile.StorageKind,
        FilamentTree.NormalizeBrand(profile.VendorGroup, profile.MaterialFamily), profile.MaterialFamily, profile.ProductName).ToUpperInvariant();
    private string RecordPath(string key) => Path.Combine(Folder, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key))) + ".json");
    public FilamentCustomization Read(CurrentFilamentEntry profile)
    {
        var path = RecordPath(Key(profile));
        if (!File.Exists(path)) return new() { Key = Key(profile), Product = profile.ProductName };
        var record = JsonSerializer.Deserialize<FilamentCustomization>(File.ReadAllText(path))
            ?? throw new InvalidDataException("The saved filament edits are unreadable. Their backups have been kept.");
        if (record.Key != Key(profile)) throw new InvalidDataException("The saved filament identity does not match.");
        return record;
    }
    public List<CurrentFilamentEntry> Targets(CurrentFilamentEntry profile) => new BambuLibraryScanner(workspace.Paths)
        .LoadCurrentFilaments().Where(p => p.CanEdit && Key(p) == Key(profile)).ToList();
    public List<ProfileSettingEntry> Load(CurrentFilamentEntry profile)
    {
        var saved = Read(profile);
        var allValues = Targets(profile).Select(p => _settings.Load(p).ToDictionary(s => s.Key, s => s.Value)).ToList();
        return _settings.Load(profile).Where(s => s.IsEditable && FilamentSettingsService.CanCustomize(s.Key))
            .Select(s => {
                var value = saved.Saved.TryGetValue(s.Key, out var json) ? TextValue(JsonNode.Parse(json), s.ValueFormat) : s.Value;
                return new ProfileSettingEntry { Key = s.Key, DisplayName = s.Key switch { "nozzle_temperature_range_low" => "Minimum nozzle temperature (°C)", "nozzle_temperature_range_high" => "Maximum nozzle temperature (°C)", _ => s.DisplayName }, Category = s.Category,
                    ValueFormat = s.ValueFormat, OriginalJson = s.OriginalJson, IsEditable = true,
                    SourceProfile = saved.Saved.ContainsKey(s.Key) ? "Saved in BFI" : allValues.Select(v => v.GetValueOrDefault(s.Key, "Not set")).Distinct().Count() > 1 ? "Varies by printer · edit to share" : "Same across printer profiles",
                    OriginalValue = value, Value = value };
            }).ToList();
    }
    private static string TextValue(JsonNode? value, string format) => value is JsonArray array
        ? string.Join(format == "array-multi" ? ", " : "", array.Select(v => v?.ToString() ?? "nil")) : value?.ToString() ?? "";
    public FilamentCustomization Save(CurrentFilamentEntry profile, IEnumerable<ProfileSettingEntry> settings, string expectedRevision)
    {
        var record = Read(profile);
        if (record.Revision != expectedRevision) throw new IOException("These BFI edits changed since you opened them. Open the filament again.");
        foreach (var setting in settings.Where(s => s.IsModified))
        {
            if (!setting.IsEditable || !FilamentSettingsService.CanCustomize(setting.Key)) throw new InvalidDataException("This attribute cannot be changed for a whole filament: " + setting.Key);
            // Numeric string settings still need numeric input; Studio stores most values as strings.
            var oldValues = setting.OriginalValue.Split(',', StringSplitOptions.TrimEntries);
            if (oldValues.All(v => double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
                && setting.Value.Split(',', StringSplitOptions.TrimEntries).Any(v => !double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) || !double.IsFinite(n)))
                throw new InvalidDataException(setting.DisplayName + " requires a numeric value.");
            record.Saved[setting.Key] = FilamentSettingsService.ParseValue(setting)?.ToJsonString() ?? "null";
        }
        foreach (var target in Targets(profile)) Validate(target, record.Saved);
        record.Revision = Guid.NewGuid().ToString("N"); record.SavedUtc = DateTime.UtcNow;
        Write(record); return record;
    }
    private void Write(FilamentCustomization record)
    {
        Directory.CreateDirectory(Folder); Directory.CreateDirectory(HistoryFolder);
        var path = RecordPath(record.Key);
        var label = string.Concat(record.Product.Take(70).Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        if (File.Exists(path)) File.Copy(path, Path.Combine(HistoryFolder, $"{label}-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}-previous.json"));
        var text = JsonSerializer.Serialize(record, Options);
        // The new revision is backed up before the editable working record is replaced.
        File.WriteAllText(Path.Combine(HistoryFolder, $"{label}-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}-saved.json"), text);
        File.WriteAllText(path + ".tmp", text); File.Move(path + ".tmp", path, true);
    }
    private void Validate(CurrentFilamentEntry target, Dictionary<string, string> values)
    {
        var effective = _settings.Load(target).ToDictionary(s => s.Key, s => s.OriginalJson);
        foreach (var (key, json) in values)
        {
            if (!FilamentSettingsService.CanCustomize(key)) throw new InvalidDataException("Protected filament attribute: " + key);
            _ = JsonNode.Parse(json); effective[key] = json;
        }
        if (effective.TryGetValue("nozzle_temperature_range_low", out var low) && effective.TryGetValue("nozzle_temperature_range_high", out var high))
        {
            static double[] Numbers(string json) => (JsonNode.Parse(json) is JsonArray a ? a.Select(n => n?.ToString() ?? "") : [JsonNode.Parse(json)!.ToString()])
                .Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray();
            var lows = Numbers(low); var highs = Numbers(high);
            if (lows.Any(v => !double.IsFinite(v) || v < 0) || highs.Any(v => !double.IsFinite(v) || v < 0)
                || lows.Length != highs.Length || lows.Zip(highs).Any(p => p.First > p.Second))
                throw new InvalidDataException("Minimum nozzle temperature must not exceed maximum temperature on " + target.Name + ".");
        }
    }
    private void Apply(CurrentFilamentEntry target, Dictionary<string, string> values)
    {
        Validate(target, values);
        var json = BambuJson.Parse(File.ReadAllText(target.ProfilePath))!.AsObject();
        foreach (var (key, value) in values) json[key] = JsonNode.Parse(value);
        File.WriteAllText(target.ProfilePath, json.ToJsonString(Options) + Environment.NewLine);
    }
    public int Install(CurrentFilamentEntry profile, string revision, string fingerprint)
    {
        workspace.EnsureWritable();
        if (fingerprint != WorkspaceContext.Fingerprint(workspace.Paths)) throw new IOException("Studio's library changed after review. Review the saved edits again.");
        var record = Read(profile);
        if (record.Revision != revision) throw new IOException("The saved edits changed. Review them again before installing.");
        var targets = Targets(profile);
        if (targets.Count == 0 || record.Saved.Count == 0) throw new InvalidOperationException("No installed profiles or saved attributes were found.");
        if (workspace.IsLive && new StudioRecoveryService(workspace).Check() is not null)
            throw new InvalidOperationException("Restore or resolve the Studio update in Maintenance before installing new filament edits.");
        foreach (var target in targets) Validate(target, record.Saved);
        var old = File.ReadAllBytes(RecordPath(record.Key));
        try
        {
            return LibraryTransaction.Run(workspace, "filament-attributes", () => {
                foreach (var target in targets) Apply(target, record.Saved);
                record.Installed = new(record.Saved); Write(record);
                if (workspace.IsLive) new StudioRecoveryService(workspace).Capture(explicitChange: true, importedNames: targets.Select(t => t.Name));
                return targets.Count;
            });
        }
        catch { File.WriteAllBytes(RecordPath(record.Key), old); throw; }
    }
    public LoadedFilamentPackage WithInstalledEdits(LoadedFilamentPackage package, ImportDestination destination)
    {
        var payload = package.ProfileJsonByPath.ToDictionary(p => p.Key, p => p.Value, StringComparer.OrdinalIgnoreCase);
        foreach (var entry in package.Manifest.Profiles.Where(p => p.IsSelected))
        {
            var record = Read(new CurrentFilamentEntry { Name = entry.Name, VendorGroup = entry.VendorGroup, MaterialFamily = entry.MaterialFamily,
                StorageKind = destination == ImportDestination.ProjectLibrary ? FilamentStorageKind.UserPreset : FilamentStorageKind.SystemCatalog });
            if (record.Installed.Count == 0) continue;
            var json = BambuJson.Parse(payload[entry.OriginalRelativePath])!.AsObject();
            foreach (var (key, value) in record.Installed)
            {
                if (!FilamentSettingsService.CanCustomize(key)) throw new InvalidDataException("Protected filament attribute: " + key);
                json[key] = JsonNode.Parse(value);
            }
            payload[entry.OriginalRelativePath] = json.ToJsonString(Options);
        }
        return new LoadedFilamentPackage { FilePath = package.FilePath, Manifest = package.Manifest, ProfileJsonByPath = payload };
    }
    // Called inside the import transaction: only previously installed edits follow new printer profiles.
    public void ApplyInstalled(IEnumerable<string> importedNames, ImportDestination destination)
    {
        var names = importedNames.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var profile in new BambuLibraryScanner(workspace.Paths).LoadCurrentFilaments().Where(p => p.CanEdit && names.Contains(p.Name) && p.StorageKind == (destination == ImportDestination.ProjectLibrary ? FilamentStorageKind.UserPreset : FilamentStorageKind.SystemCatalog)))
        {
            var record = Read(profile);
            if (record.Installed.Count > 0) Apply(profile, record.Installed);
        }
    }
}
