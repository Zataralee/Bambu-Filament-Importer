using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BambuFilamentImporter;
using BambuFilamentImporter.Models;
using BambuFilamentImporter.Services;

var projectRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
var packagePath = Path.Combine(projectRoot, "catalogs", "source", "SUNLU-legacy-0.3.bflib");
var package = PackageReader.Load(packagePath);
Check(package.Manifest.Profiles.Count == 128, "SUNLU package profile count");
Check(package.ProfileJsonByPath.Count == 128, "SUNLU package payload count");

var overturePath = Path.Combine(projectRoot, "packages", "manufacturers", "Overture.bflib");
var overturePackage = PackageReader.Load(overturePath);
Check(overturePackage.Manifest.PrinterNeutral, "manufacturer package is printer-neutral");
Check(overturePackage.Manifest.Profiles.Count == 14, "Overture complete catalog count");
Check(overturePackage.Manifest.SourceUrls.Count >= 2, "manufacturer source attribution");
var manufacturerPackages = Directory.EnumerateFiles(Path.Combine(projectRoot, "packages", "manufacturers"), "*.bflib")
    .Select(PackageReader.Load)
    .ToList();
Check(manufacturerPackages.Count == 17, "manufacturer package count");
Check(manufacturerPackages.Sum(item => item.Manifest.Profiles.Count) == 423, "manufacturer filament total");
Check(manufacturerPackages.All(item => item.Manifest.License == "CC0-1.0"
    && item.Manifest.LicenseUrl == "https://creativecommons.org/publicdomain/zero/1.0/"),
    "manufacturer package public license metadata");
Check(Directory.EnumerateFiles(Path.Combine(projectRoot, "packages", "manufacturers"), "*.bflib")
    .All(path =>
    {
        using var archive = ZipFile.OpenRead(path);
        return archive.GetEntry("LIBRARY_LICENSE.md") is not null;
    }), "manufacturer packages include library license");
var requestedManufacturers = new[]
{
    "TINMORRY", "ELEGOO", "Creality", "Atomic Filament", "colorFabb",
    "Proto-pasta", "Siraya Tech", "HATCHBOX", "Prusament"
};
Check(requestedManufacturers.All(requested => manufacturerPackages.Count(package =>
        package.Manifest.Manufacturer.Equals(requested, StringComparison.OrdinalIgnoreCase)) == 1),
    "requested manufacturer packages");
var manufacturerIds = manufacturerPackages
    .SelectMany(item => item.Manifest.Profiles.Select(profile => (Package: item, Profile: profile)))
    .Where(item => item.Profile.Name.EndsWith("@base", StringComparison.OrdinalIgnoreCase))
    .Select(item =>
    {
        var json = JsonNode.Parse(item.Package.ProfileJsonByPath[item.Profile.RelativePath])!.AsObject();
        return AmsFilamentId.Read(json) ?? "";
    })
    .ToList();
Check(manufacturerIds.All(id => id.Length is > 0 and <= AmsFilamentId.MaximumLength), "all manufacturer IDs fit AMS limit");
Check(manufacturerIds.Distinct(StringComparer.OrdinalIgnoreCase).Count() == manufacturerIds.Count, "manufacturer AMS IDs are globally unique");
var neutralSunlu = PackageReader.Load(Path.Combine(projectRoot, "packages", "manufacturers", "SUNLU.bflib"));
var mattePetgProfile = neutralSunlu.Manifest.Profiles.First(profile => profile.Name == "SUNLU High Speed Matte PETG @base");
var mattePetgJson = JsonNode.Parse(neutralSunlu.ProfileJsonByPath[mattePetgProfile.RelativePath])!.AsObject();
Check(AmsFilamentId.Read(mattePetgJson) == "GFSNL194", "P1S AMS round-trip ID retained");
Check(manufacturerPackages.All(item => item.Manifest.PrinterNeutral), "all manufacturer packages printer-neutral");
Check(manufacturerPackages.SelectMany(item => item.ProfileJsonByPath.Values)
    .All(json => !json.Contains("compatible_printers", StringComparison.OrdinalIgnoreCase)), "no printer dependency in package payloads");
var manufacturerIndexPath = Path.Combine(projectRoot, "packages", "manufacturers", "index.json");
var manufacturerIndex = JsonSerializer.Deserialize<ManufacturerLibraryIndex>(File.ReadAllText(manufacturerIndexPath),
    new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
Check(manufacturerIndex.Format == "bfi-manufacturer-library-index"
    && manufacturerIndex.Packages.Count == 17, "manufacturer update index");
Check(manufacturerIndex.Packages.All(entry => entry.License == "CC0-1.0"
    && entry.LicenseUrl == "https://creativecommons.org/publicdomain/zero/1.0/"),
    "manufacturer index public license metadata");
Check(manufacturerIndex.Packages.All(entry =>
    Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(projectRoot, "packages", "manufacturers", entry.FileName))))
        .Equals(entry.Sha256, StringComparison.OrdinalIgnoreCase)), "manufacturer update hashes");
var blankDisplayAliases = manufacturerPackages
    .SelectMany(package => package.Manifest.Profiles.Select(profile => new { Package = package, Profile = profile }))
    .Where(item => item.Profile.Name.EndsWith("@base", StringComparison.OrdinalIgnoreCase))
    .Where(item =>
    {
        var json = JsonNode.Parse(item.Package.ProfileJsonByPath[item.Profile.RelativePath])!.AsObject();
        var vendor = json["filament_vendor"]?[0]?.GetValue<string>() ?? item.Profile.VendorGroup;
        return CurrentFilamentEntry.GetProductName(item.Profile.Name)
            .Equals(vendor, StringComparison.OrdinalIgnoreCase);
    })
    .Select(item => item.Profile.Name)
    .ToList();
Check(blankDisplayAliases.Count == 0, "all package filament aliases remain visible");

var livePaths = new BambuPaths();
StudioCompatibilityTests.CheckJsonReader();
BambuCatalogIntegrity.ValidateProfileRoot(livePaths.RoamingProfileRoot);
BambuCatalogIntegrity.ValidateProfileRoot(livePaths.ProgramProfileRoot);
Check(true, "live catalog integrity");
new AmsFilamentIdRepairService(livePaths).Audit();
Check(true, "live AMS ID audit");
var monitorProbeState = 0;
var monitorStates = new System.Collections.Concurrent.ConcurrentQueue<bool>();
using (var processMonitor = new BambuProcessMonitor(
    () => Volatile.Read(ref monitorProbeState) == 1,
    TimeSpan.FromMilliseconds(20)))
{
    processMonitor.StateChanged += monitorStates.Enqueue;
    processMonitor.Start(initialState: false);
    Volatile.Write(ref monitorProbeState, 1);
    Check(SpinWait.SpinUntil(() => monitorStates.Contains(true), TimeSpan.FromSeconds(2)),
        "process monitor detects Bambu Studio opening");
    Volatile.Write(ref monitorProbeState, 0);
    Check(SpinWait.SpinUntil(() => monitorStates.Contains(false), TimeSpan.FromSeconds(2)),
        "process monitor detects Bambu Studio closing");
}
var liveLibrary = new BambuLibraryScanner(livePaths).LoadCurrentFilaments();
Check(liveLibrary.Any(profile => profile.StorageKind == FilamentStorageKind.SystemCatalog), "system catalog scan");
Check(liveLibrary.Any(profile => profile.StorageKind == FilamentStorageKind.UserPreset), "user Project Library scan");
var liveSettingsService = new FilamentSettingsService(livePaths);
List<ProfileSettingEntry>? liveSettings = null;
foreach (var profile in liveLibrary.Where(profile => profile.StorageKind == FilamentStorageKind.SystemCatalog))
{
    try
    {
        var candidate = liveSettingsService.Load(profile);
        if (candidate.Any(setting => setting.Key == "nozzle_temperature" && setting.IsDirect) &&
            candidate.Any(setting => setting.Key == "hot_plate_temp" && !setting.IsDirect))
        {
            liveSettings = candidate;
            break;
        }
    }
    catch
    {
        // A third-party preset can be incomplete without invalidating settings resolution for the catalog.
    }
}
Check(liveSettings is not null, "live settings profile discovery");
var resolvedLiveSettings = liveSettings ?? throw new InvalidOperationException("No suitable live settings profile was found.");
Check(resolvedLiveSettings.Any(setting => setting.Key == "nozzle_temperature" && setting.IsDirect), "direct nozzle setting");
Check(resolvedLiveSettings.Any(setting => setting.Key == "hot_plate_temp" && !setting.IsDirect), "inherited bed setting");
var discoveredPrinters = new PrinterDiscoveryService(livePaths).DiscoverConfiguredPrinters();
Check(discoveredPrinters.Any(printer => printer.ModelName == "Bambu Lab X1 Carbon"), "configured X1C discovery");
Check(discoveredPrinters.Any(printer => printer.ModelName == "Bambu Lab P1S"), "configured P1S discovery");
var expandedOverture = PrinterProfileExpander.Expand(overturePackage, discoveredPrinters.Take(2).ToList());
Check(expandedOverture.Manifest.Profiles.Count == 42, "printer-neutral package expansion");
Check(expandedOverture.Manifest.Profiles.Any(profile => profile.Name.Contains("@BBL P1S", StringComparison.OrdinalIgnoreCase)), "canonical P1S profile naming");
var gapPackage = PackageReader.Load(overturePath);
SelectOnly(gapPackage, "Overture ABS @base");
var x1cTarget = new PrinterTarget
{
    Vendor = "BBL",
    ModelName = "Bambu Lab X1 Carbon",
    ProfileSuffix = "BBL X1C",
    NozzleSummary = "0.4, 0.6",
    MachinePresetNames = ["Bambu Lab X1 Carbon 0.4 nozzle", "Bambu Lab X1 Carbon 0.6 nozzle"]
};
var p1sTarget = new PrinterTarget
{
    Vendor = "BBL",
    ModelName = "Bambu Lab P1S",
    ProfileSuffix = "BBL P1S",
    NozzleSummary = "0.4, 0.6",
    MachinePresetNames = ["Bambu Lab P1S 0.4 nozzle", "Bambu Lab P1S 0.6 nozzle"]
};
var partialLibrary = new List<CurrentFilamentEntry>
{
    new() { Name = "Overture ABS @base", StorageKind = FilamentStorageKind.SystemCatalog },
    new()
    {
        Name = "Overture ABS @BBL X1C",
        StorageKind = FilamentStorageKind.SystemCatalog,
        CompatiblePrinters = [.. x1cTarget.MachinePresetNames]
    },
    new()
    {
        Name = "Overture ABS @BBL P1S",
        StorageKind = FilamentStorageKind.SystemCatalog,
        CompatiblePrinters = [.. p1sTarget.MachinePresetNames]
    }
};
var gapExpansion = PrinterProfileExpander.Expand(
    gapPackage,
    [x1cTarget, p1sTarget],
    partialLibrary,
    ImportDestination.DeviceAms);
Check(gapExpansion.Manifest.Profiles.Count == 2, "only missing printer coverage generated");
Check(!gapExpansion.Manifest.Profiles.First(profile => profile.Name.EndsWith("@base")).IsSelected, "existing base profile preserved");
Check(gapExpansion.Manifest.Profiles.Any(profile => profile.Name.EndsWith("@BBL P1S") && profile.IsSelected), "incomplete P1 runtime coverage selected");
Check(gapExpansion.Manifest.Profiles.All(profile => !profile.Name.EndsWith("@BBL X1C")), "covered X1C profile not duplicated");
var installedMirrorOnly = partialLibrary.Select(entry => new CurrentFilamentEntry
{
    Name = entry.Name,
    StorageKind = entry.StorageKind,
    ProfileRoot = @"C:\Program Files\Bambu Studio\resources\profiles",
    Source = "Installed system catalog",
    CompatiblePrinters = [.. entry.CompatiblePrinters]
}).ToList();
var mirrorGapExpansion = PrinterProfileExpander.Expand(
    gapPackage,
    [x1cTarget, p1sTarget],
    installedMirrorOnly,
    ImportDestination.DeviceAms);
Check(mirrorGapExpansion.Manifest.Profiles.Count == 3
    && mirrorGapExpansion.Manifest.Profiles.All(profile => profile.IsSelected), "installed mirror does not hide active catalog gaps");

var sandbox = Path.Combine(Path.GetTempPath(), "BambuFilamentImporterSmoke-" + Guid.NewGuid().ToString("N"));
var roaming = Path.Combine(sandbox, "BambuStudio");
var program = Path.Combine(sandbox, "ProgramProfiles");
Directory.CreateDirectory(Path.Combine(roaming, "system"));
Directory.CreateDirectory(program);
Directory.CreateDirectory(Path.Combine(roaming, "system", "BBL", "filament"));
File.WriteAllText(
    Path.Combine(roaming, "system", "BBL", "filament", "fdm_filament_abs.json"),
    "{\"type\":\"filament\",\"name\":\"fdm_filament_abs\"}");
File.WriteAllText(
    Path.Combine(roaming, "system", "BBL.json"),
    "{\"filament_list\":[{\"name\":\"fdm_filament_abs\",\"sub_path\":\"filament/fdm_filament_abs.json\"}]}");
File.WriteAllText(Path.Combine(program, "BBL.json"), "{\"filament_list\":[]}");
File.WriteAllText(Path.Combine(roaming, "BambuStudio.conf"), "{\"app\":{\"preset_folder\":\"test-user\"},\"filaments\":[],\"presets\":{\"filaments\":[]}}");
var testPaths = new BambuPaths(roaming, program);

try
{
    StudioCompatibilityTests.CheckUpdatedCatalog(livePaths, sandbox, projectRoot);
    var libraryUpdateFolder = Path.Combine(sandbox, "Manufacturer Libraries");
    var legacyLibraryFolder = Path.Combine(sandbox, "Legacy Manufacturer Libraries");
    Directory.CreateDirectory(legacyLibraryFolder);
    var indexedSunlu = manufacturerIndex.Packages.First(entry => entry.FileName == "SUNLU.bflib");
    var indexedOverture = manufacturerIndex.Packages.First(entry => entry.FileName == "Overture.bflib");
    foreach (var entry in new[] { indexedSunlu, indexedOverture })
    {
        File.Copy(Path.Combine(projectRoot, "packages", "manufacturers", entry.FileName),
            Path.Combine(legacyLibraryFolder, entry.FileName));
    }
    var migrationMarker = Path.Combine(sandbox, "legacy-library-migration.complete");
    Check(ManufacturerLibraryStore.MigrateLegacyLibrariesOnce(
            libraryUpdateFolder,
            legacyLibraryFolder,
            migrationMarker) == 2,
        "legacy libraries migrate to managed folder once");
    File.Delete(Path.Combine(libraryUpdateFolder, indexedOverture.FileName));
    Check(ManufacturerLibraryStore.MigrateLegacyLibrariesOnce(
            libraryUpdateFolder,
            legacyLibraryFolder,
            migrationMarker) == 0
        && !File.Exists(Path.Combine(libraryUpdateFolder, indexedOverture.FileName)),
        "completed legacy migration does not restore removed libraries");
    var updateIndex = new ManufacturerLibraryIndex
    {
        Format = "bfi-manufacturer-library-index",
        FormatVersion = 1,
        CatalogVersion = manufacturerIndex.CatalogVersion,
        Packages = [indexedSunlu, indexedOverture]
    };
    var fakeIndexUrl = "https://updates.test/index.json";
    var fakePackageBaseUrl = "https://updates.test/packages/";
    using (var updateClient = new HttpClient(new FakeHttpMessageHandler(new Dictionary<string, byte[]>
    {
        [fakeIndexUrl] = JsonSerializer.SerializeToUtf8Bytes(updateIndex),
        [fakePackageBaseUrl + indexedSunlu.FileName] = File.ReadAllBytes(
            Path.Combine(projectRoot, "packages", "manufacturers", indexedSunlu.FileName)),
        [fakePackageBaseUrl + indexedOverture.FileName] = File.ReadAllBytes(
            Path.Combine(projectRoot, "packages", "manufacturers", indexedOverture.FileName))
    })))
    using (var updateService = new ManufacturerLibraryUpdateService(updateClient, fakeIndexUrl, fakePackageBaseUrl))
    {
        var optionalCatalog = await updateService.GetCatalogAsync(libraryUpdateFolder);
        Check(optionalCatalog.CurrentCount == 1
            && optionalCatalog.Updates.Count == 0
            && optionalCatalog.Available.Count == 1
            && optionalCatalog.Available[0].Package.FileName == indexedOverture.FileName,
            "missing library remains optional instead of becoming an update");
        var updateResult = await updateService.InstallAsync(optionalCatalog, [indexedOverture]);
        Check(updateResult.UpdatedFiles.SequenceEqual([indexedOverture.FileName])
            && PackageReader.Load(Path.Combine(libraryUpdateFolder, indexedOverture.FileName)).Manifest.PackageId == indexedOverture.PackageId,
            "selected optional library downloads as a validated package");
        var currentCatalog = await updateService.GetCatalogAsync(libraryUpdateFolder);
        Check(currentCatalog.Updates.Count == 0 && currentCatalog.CurrentCount == 2, "library download is idempotent");

        File.WriteAllText(Path.Combine(libraryUpdateFolder, indexedOverture.FileName), "invalid package");
        var repairCatalog = await updateService.GetCatalogAsync(libraryUpdateFolder);
        Check(repairCatalog.Updates.Count == 1
            && repairCatalog.Updates[0].Package.FileName == indexedOverture.FileName
            && repairCatalog.Available.Count == 0,
            "only an installed stale or damaged library reports an update");
        _ = await updateService.InstallAsync(repairCatalog, [indexedOverture]);
        var repairedCatalog = await updateService.GetCatalogAsync(libraryUpdateFolder);
        Check(repairedCatalog.CurrentCount == 2 && repairedCatalog.Updates.Count == 0,
            "installed library update returns catalog to current");

        var selectiveLibraryFolder = Path.Combine(sandbox, "Selective Manufacturer Libraries");
        var selectiveCatalog = await updateService.GetCatalogAsync(selectiveLibraryFolder);
        _ = await updateService.InstallAsync(selectiveCatalog, [indexedSunlu]);
        Check(File.Exists(Path.Combine(selectiveLibraryFolder, indexedSunlu.FileName))
            && !File.Exists(Path.Combine(selectiveLibraryFolder, indexedOverture.FileName)),
            "new user downloads only selected manufacturer libraries");

        var updateChoice = new ManufacturerLibraryChoice(repairCatalog.Updates[0], false);
        var availableChoice = new ManufacturerLibraryChoice(selectiveCatalog.Available[0], true);
        Check(updateChoice.StatusText == "Updates Available" && updateChoice.IsSelected && updateChoice.CanDownload,
            "installed update is labeled and preselected in library chooser");
        Check(availableChoice.StatusText == "New Library" && !availableChoice.IsSelected && availableChoice.CanDownload,
            "new optional library is labeled without automatic selection");
    }

    var catalogStatePath = Path.Combine(sandbox, "library-catalog-state.json");
    var emptyCatalogState = ManufacturerLibraryCatalogStateStore.Load(catalogStatePath);
    Check(!emptyCatalogState.HasSavedState && emptyCatalogState.KnownPackageIds.Count == 0,
        "new user has no previously seen library catalog");
    ManufacturerLibraryCatalogStateStore.Save([indexedSunlu.PackageId], catalogStatePath);
    var savedCatalogState = ManufacturerLibraryCatalogStateStore.Load(catalogStatePath);
    Check(savedCatalogState.HasSavedState
        && savedCatalogState.KnownPackageIds.SetEquals([indexedSunlu.PackageId])
        && !savedCatalogState.KnownPackageIds.Contains(indexedOverture.PackageId),
        "library catalog state identifies newly published package IDs");

    var discoveryRoaming = Path.Combine(sandbox, "DiscoveryBambuStudio");
    var discoveryProgram = Path.Combine(sandbox, "DiscoveryProgramProfiles");
    var discoveryMachineFolder = Path.Combine(discoveryRoaming, "system", "BBL", "machine");
    Directory.CreateDirectory(discoveryMachineFolder);
    Directory.CreateDirectory(discoveryProgram);
    File.WriteAllText(Path.Combine(discoveryMachineFolder, "P1S.json"),
        "{\"type\":\"machine\",\"instantiation\":\"true\",\"name\":\"Bambu Lab P1S 0.4 nozzle\",\"printer_model\":\"Bambu Lab P1S\",\"printer_variant\":\"0.4\"}");
    File.WriteAllText(Path.Combine(discoveryMachineFolder, "X1C.json"),
        "{\"type\":\"machine\",\"instantiation\":\"true\",\"name\":\"Bambu Lab X1 Carbon 0.4 nozzle\",\"printer_model\":\"Bambu Lab X1 Carbon\",\"printer_variant\":\"0.4\"}");
    var discoveryConfig = new JsonObject
    {
        ["app"] = new JsonObject { ["user_last_selected_machine"] = "01P000000000001" },
        ["access_code"] = new JsonObject { ["01P000000000001"] = "local-test-code" },
        ["models"] = new JsonArray
        {
            new JsonObject { ["vendor"] = "BBL", ["model"] = "Bambu Lab P1S", ["nozzle_diameter"] = "0.4" },
            new JsonObject { ["vendor"] = "BBL", ["model"] = "Bambu Lab X1 Carbon", ["nozzle_diameter"] = "0.4" }
        }
    };
    File.WriteAllText(Path.Combine(discoveryRoaming, "BambuStudio.conf"), discoveryConfig.ToJsonString());
    var registeredDiscovery = new PrinterDiscoveryService(new BambuPaths(discoveryRoaming, discoveryProgram)).Discover();
    Check(registeredDiscovery.UsesRegisteredDevices
        && registeredDiscovery.Printers.Count == 1
        && registeredDiscovery.Printers[0].ModelName == "Bambu Lab P1S", "registered device excludes stale X1C preset");
    discoveryConfig.Remove("access_code");
    ((JsonObject)discoveryConfig["app"]!).Remove("user_last_selected_machine");
    File.WriteAllText(Path.Combine(discoveryRoaming, "BambuStudio.conf"), discoveryConfig.ToJsonString());
    var fallbackDiscovery = new PrinterDiscoveryService(new BambuPaths(discoveryRoaming, discoveryProgram)).Discover();
    Check(!fallbackDiscovery.UsesRegisteredDevices && fallbackDiscovery.Printers.Count == 2, "enabled preset fallback remains available");

    var hSeriesRoaming = Path.Combine(sandbox, "HSeriesDiscoveryBambuStudio");
    var hSeriesMachineFolder = Path.Combine(hSeriesRoaming, "system", "BBL", "machine");
    Directory.CreateDirectory(hSeriesMachineFolder);
    foreach (var model in new[] { "Bambu Lab A1", "Bambu Lab P1S", "Bambu Lab X1 Carbon", "Bambu Lab H2C", "Bambu Lab H2D", "Bambu Lab H2D Pro", "Bambu Lab H2S" })
    {
        File.WriteAllText(Path.Combine(hSeriesMachineFolder, model + ".json"),
            new JsonObject
            {
                ["type"] = "machine",
                ["instantiation"] = "true",
                ["name"] = model + " 0.4 nozzle",
                ["printer_model"] = model,
                ["printer_variant"] = "0.4"
            }.ToJsonString());
    }

    var redditH2cConfig = new JsonObject
    {
        ["access_code"] = new JsonObject
        {
            ["01P000000000001"] = "redacted-test-code",
            ["039000000000001"] = "redacted-test-code",
            ["31B000000000001"] = "redacted-test-code"
        },
        ["models"] = new JsonArray
        {
            new JsonObject { ["vendor"] = "BBL", ["model"] = "Bambu Lab P1S", ["nozzle_diameter"] = "0.4" },
            new JsonObject { ["vendor"] = "BBL", ["model"] = "Bambu Lab A1", ["nozzle_diameter"] = "0.4" },
            new JsonObject { ["vendor"] = "BBL", ["model"] = "Bambu Lab H2C", ["nozzle_diameter"] = "0.4" },
            new JsonObject { ["vendor"] = "BBL", ["model"] = "Bambu Lab X1 Carbon", ["nozzle_diameter"] = "0.4" }
        }
    };
    File.WriteAllText(Path.Combine(hSeriesRoaming, "BambuStudio.conf"), redditH2cConfig.ToJsonString());
    var redditH2cDiscovery = new PrinterDiscoveryService(new BambuPaths(hSeriesRoaming, discoveryProgram)).Discover();
    Check(redditH2cDiscovery.Printers.Select(printer => printer.ModelName).ToHashSet(StringComparer.OrdinalIgnoreCase)
        .SetEquals(["Bambu Lab P1S", "Bambu Lab A1", "Bambu Lab H2C"]),
        "Reddit P1S A1 H2C discovery excludes stale presets");

    foreach (var hSeriesCase in new[]
    {
        (Serial: "094000000000001", Model: "Bambu Lab H2C"),
        (Serial: "094000000000001", Model: "Bambu Lab H2D"),
        (Serial: "239000000000001", Model: "Bambu Lab H2D Pro"),
        (Serial: "093000000000001", Model: "Bambu Lab H2S")
    })
    {
        var config = new JsonObject
        {
            ["access_code"] = new JsonObject { [hSeriesCase.Serial] = "redacted-test-code" },
            ["models"] = new JsonArray
            {
                new JsonObject { ["vendor"] = "BBL", ["model"] = hSeriesCase.Model, ["nozzle_diameter"] = "0.4" }
            }
        };
        File.WriteAllText(Path.Combine(hSeriesRoaming, "BambuStudio.conf"), config.ToJsonString());
        var result = new PrinterDiscoveryService(new BambuPaths(hSeriesRoaming, discoveryProgram)).Discover();
        Check(result.Printers.Count == 1 && result.Printers[0].ModelName == hSeriesCase.Model,
            hSeriesCase.Model + " discovery");
    }

    var futurePrinterConfig = new JsonObject
    {
        ["access_code"] = new JsonObject { ["ZZZ000000000001"] = "redacted-test-code" },
        ["models"] = new JsonArray
        {
            new JsonObject { ["vendor"] = "BBL", ["model"] = "Bambu Lab H2C", ["nozzle_diameter"] = "0.4" }
        }
    };
    File.WriteAllText(Path.Combine(hSeriesRoaming, "BambuStudio.conf"), futurePrinterConfig.ToJsonString());
    var futurePrinterDiscovery = new PrinterDiscoveryService(new BambuPaths(hSeriesRoaming, discoveryProgram)).Discover();
    Check(futurePrinterDiscovery.Printers.Count == 1
        && futurePrinterDiscovery.Printers[0].ModelName == "Bambu Lab H2C"
        && futurePrinterDiscovery.Printers[0].IsInferred
        && !futurePrinterDiscovery.Printers[0].IsSelected
        && futurePrinterDiscovery.Status.Contains("enabled local machine presets", StringComparison.OrdinalIgnoreCase),
        "unknown device guarded preset inference");

    var diagnosticLogFolder = Path.Combine(sandbox, "DiagnosticLogs");
    Directory.CreateDirectory(diagnosticLogFolder);
    File.WriteAllText(Path.Combine(diagnosticLogFolder, "bfi-test.log"),
        "Failed at C:\\Users\\PrivateUser\\Downloads\\sample.bflib on 192.168.1.42 " +
        "for ZZZ000000000001 access_code=redacted-test-code token=private-token");
    var diagnosticDiscovery = new PrinterDiscoveryService(new BambuPaths(hSeriesRoaming, discoveryProgram)).Discover();
    var diagnosticReport = new DiagnosticReportService(
        new BambuPaths(hSeriesRoaming, discoveryProgram),
        diagnosticLogFolder).Create(
            new BugReportRequest(
                "H2C profile missing",
                "Open the importer",
                "H2C should be listed",
                "Path C:\\Users\\PrivateUser\\Downloads and 192.168.1.42 were shown",
                IncludeLogs: true,
                ApplicationContext: "Loaded package: Test"),
            diagnosticDiscovery,
            Path.Combine(sandbox, "DiagnosticReports"));
    using (var reportArchive = ZipFile.OpenRead(diagnosticReport.ZipPath))
    {
        Check(reportArchive.Entries.Any(entry => entry.FullName == "diagnostics.txt")
            && reportArchive.Entries.Any(entry => entry.FullName == "report.md")
            && reportArchive.Entries.Any(entry => entry.FullName.StartsWith("logs/", StringComparison.Ordinal)),
            "diagnostic report package contents");
        var reportContents = string.Join(Environment.NewLine, reportArchive.Entries
            .Where(entry => !string.IsNullOrEmpty(entry.Name))
            .Select(entry =>
            {
                using var reader = new StreamReader(entry.Open());
                return reader.ReadToEnd();
            }));
        Check(!reportContents.Contains("PrivateUser", StringComparison.OrdinalIgnoreCase)
            && !reportContents.Contains("192.168.1.42", StringComparison.OrdinalIgnoreCase)
            && !reportContents.Contains("ZZZ000000000001", StringComparison.OrdinalIgnoreCase)
            && !reportContents.Contains("redacted-test-code", StringComparison.OrdinalIgnoreCase)
            && !reportContents.Contains("private-token", StringComparison.OrdinalIgnoreCase),
            "diagnostic report redacts private data");
        Check(reportContents.Contains("Bambu Lab H2C", StringComparison.OrdinalIgnoreCase),
            "diagnostic report retains printer model");
    }
    Check(diagnosticReport.IssueUrl.Contains("template=bfi-diagnostic-report.md", StringComparison.Ordinal)
        && diagnosticReport.IssueBody.Contains("H2C profile missing", StringComparison.Ordinal),
        "diagnostic GitHub issue handoff");

    var processProbePath = Path.Combine(sandbox, "bambu-studio.exe");
    File.Copy(Path.Combine(Environment.SystemDirectory, "ping.exe"), processProbePath);
    using (var processProbe = Process.Start(new ProcessStartInfo
    {
        FileName = processProbePath,
        Arguments = "-t 127.0.0.1",
        CreateNoWindow = true,
        UseShellExecute = false
    })!)
    {
        Thread.Sleep(250);
        Check(BambuProcess.IsStudioRunning(), "renamed Bambu Studio process detected live");
        processProbe.Kill(entireProcessTree: true);
        processProbe.WaitForExit();
    }

    var amsRoaming = Path.Combine(sandbox, "AmsRepairBambuStudio");
    var amsProgram = Path.Combine(sandbox, "AmsRepairProgramProfiles");
    var amsRoamingSunlu = Path.Combine(amsRoaming, "system", "BBL", "filament", "SUNLU");
    var amsProgramSunlu = Path.Combine(amsProgram, "BBL", "filament", "SUNLU");
    Directory.CreateDirectory(amsRoamingSunlu);
    Directory.CreateDirectory(amsProgramSunlu);
    File.WriteAllText(Path.Combine(amsRoamingSunlu, "SUNLU High Speed Matte PETG @base.json"),
        "{\"type\":\"filament\",\"name\":\"SUNLU High Speed Matte PETG @base\",\"filament_id\":\"GFSNL194539FC\"}");
    File.WriteAllText(Path.Combine(amsProgramSunlu, "SUNLU High Speed Matte PETG @base.json"),
        "{\"type\":\"filament\",\"name\":\"SUNLU High Speed Matte PETG @base\",\"filament_id\":\"GFSNL194539FC\"}");
    File.WriteAllText(Path.Combine(amsRoamingSunlu, "SUNLU PA6-CF @base.json"),
        "{\"type\":\"filament\",\"name\":\"SUNLU PA6-CF @base\",\"filament_id\":\"GFSNLPA6CF\"}");
    File.WriteAllText(Path.Combine(amsRoamingSunlu, "SUNLU PA6-GF @base.json"),
        "{\"type\":\"filament\",\"name\":\"SUNLU PA6-GF @base\",\"filament_id\":\"GFSNLPA6GF\"}");
    var amsRepairService = new AmsFilamentIdRepairService(new BambuPaths(amsRoaming, amsProgram), () => false);
    var amsAudit = amsRepairService.Audit();
    Check(amsAudit.AffectedProducts == 3 && amsAudit.AffectedFiles == 4 && amsAudit.ProgramFilesAffected == 1, "AMS ID repair audit");
    var amsRepair = amsRepairService.Repair();
    Check(amsRepair.RepairedProducts == 3 && amsRepair.ChangedFiles == 4 && amsRepair.BackupFiles.Count == 4, "AMS ID repair backups");
    var repairedMatteRoaming = JsonNode.Parse(File.ReadAllText(Path.Combine(amsRoamingSunlu, "SUNLU High Speed Matte PETG @base.json")))!.AsObject();
    var repairedMatteProgram = JsonNode.Parse(File.ReadAllText(Path.Combine(amsProgramSunlu, "SUNLU High Speed Matte PETG @base.json")))!.AsObject();
    Check(AmsFilamentId.Read(repairedMatteRoaming) == "GFSNL194" && AmsFilamentId.Read(repairedMatteProgram) == "GFSNL194", "AMS truncated ID matches device value");
    var repairedPaCf = AmsFilamentId.Read(JsonNode.Parse(File.ReadAllText(Path.Combine(amsRoamingSunlu, "SUNLU PA6-CF @base.json")))!.AsObject());
    var repairedPaGf = AmsFilamentId.Read(JsonNode.Parse(File.ReadAllText(Path.Combine(amsRoamingSunlu, "SUNLU PA6-GF @base.json")))!.AsObject());
    Check(repairedPaCf!.Length <= 8 && repairedPaGf!.Length <= 8 && !repairedPaCf.Equals(repairedPaGf, StringComparison.OrdinalIgnoreCase), "AMS collision assigned unique IDs");
    Check(amsRepairService.Audit().AffectedFiles == 0, "AMS repair is idempotent");

    var devicePackage = PackageReader.Load(packagePath);
    SelectOnly(devicePackage, "SUNLU ABS @base", "SUNLU ABS @BBL X1C");
    var editedBase = devicePackage.Manifest.Profiles.First(profile => profile.Name == "SUNLU ABS @base");
    editedBase.VendorGroup = "SUNLU ABS TEST";
    var renamed = devicePackage.Manifest.Profiles.First(profile => profile.Name == "SUNLU ABS @BBL X1C");
    renamed.Name = "SUNLU ABS Smoke @BBL X1C";
    var deviceResult = new BambuInstaller(testPaths, () => false).Install(devicePackage, ImportDestination.DeviceAms, installProgram: false);
    Check(deviceResult.WrittenFiles.Count == 2, "renamed Device/AMS import");
    Check(File.Exists(Path.Combine(roaming, "system", "BBL", "filament", "SUNLU", "SUNLU ABS @BBL X1C.json")), "renamed profile preserves package path");
    var savedBase = JsonNode.Parse(File.ReadAllText(Path.Combine(roaming, "system", "BBL", "filament", "SUNLU", "SUNLU ABS @base.json")))!.AsObject();
    Check(savedBase["filament_vendor"]?[0]?.GetValue<string>() == "SUNLU ABS TEST", "edited manufacturer JSON");

    var testLibrary = new BambuLibraryScanner(testPaths).LoadCurrentFilaments();
    var testChild = testLibrary.First(profile => profile.Name == "SUNLU ABS Smoke @BBL X1C");
    Check(testChild.VendorGroup == "SUNLU ABS TEST", "edited manufacturer regroup");

    var neutralPackage = PackageReader.Load(overturePath);
    SelectOnly(neutralPackage, "Overture ABS @base");
    var neutralTarget = new PrinterTarget
    {
        Vendor = "BBL",
        ModelName = "Bambu Lab P1S",
        ProfileSuffix = "BBL P1S",
        NozzleSummary = "0.4, 0.6",
        MachinePresetNames = ["Bambu Lab P1S 0.4 nozzle", "Bambu Lab P1S 0.6 nozzle"]
    };
    var expandedNeutralPackage = PrinterProfileExpander.Expand(neutralPackage, [neutralTarget]);
    var neutralResult = new BambuInstaller(testPaths, () => false)
        .Install(expandedNeutralPackage, ImportDestination.DeviceAms, installProgram: false);
    Check(neutralResult.WrittenFiles.Count == 2, "dynamic per-printer profile install");
    var dynamicChildPath = Path.Combine(roaming, "system", "BBL", "filament", "Overture", "Overture ABS @BBL P1S.json");
    var dynamicChild = JsonNode.Parse(File.ReadAllText(dynamicChildPath))!.AsObject();
    var dynamicCompatiblePrinters = dynamicChild["compatible_printers"]!.AsArray()
        .Select(node => node!.GetValue<string>())
        .ToHashSet(StringComparer.OrdinalIgnoreCase);
    Check(dynamicCompatiblePrinters.Count == 4
        && dynamicCompatiblePrinters.Contains("Bambu Lab P1S 0.4 nozzle")
        && dynamicCompatiblePrinters.Contains("Bambu Lab P1S 0.6 nozzle")
        && dynamicCompatiblePrinters.Contains("Bambu Lab P1P 0.4 nozzle")
        && dynamicCompatiblePrinters.Contains("Bambu Lab P1P 0.6 nozzle"), "P1 AMS runtime aliases written");
    var settingsService = new FilamentSettingsService(testPaths);
    var testSettings = settingsService.Load(testChild);
    var bedTemperature = testSettings.First(setting => setting.Key == "hot_plate_temp");
    Check(!bedTemperature.IsDirect, "sandbox inherited bed setting");
    bedTemperature.Value = "95";
    Check(settingsService.Save(testChild, testSettings) == 1, "settings override save");
    var savedChild = JsonNode.Parse(File.ReadAllText(testChild.ProfilePath))!.AsObject();
    Check(savedChild["hot_plate_temp"]?[0]?.GetValue<string>() == "95", "settings override JSON");

    var collisionRoaming = Path.Combine(sandbox, "CollisionBambuStudio");
    var collisionProgram = Path.Combine(sandbox, "CollisionProgramProfiles");
    var collisionFilaments = Path.Combine(collisionRoaming, "system", "BBL", "filament");
    var collisionSunlu = Path.Combine(collisionFilaments, "SUNLU");
    Directory.CreateDirectory(collisionSunlu);
    Directory.CreateDirectory(collisionProgram);
    var collisionManifest = new JsonObject
    {
        ["filament_list"] = new JsonArray
        {
            new JsonObject
            {
                ["name"] = "fdm_filament_pla",
                ["sub_path"] = "filament/fdm_filament_pla.json"
            },
            new JsonObject
            {
                ["name"] = "SUNLU PLA Marble @base",
                ["sub_path"] = "filament/SUNLU/SUNLU Marble PLA @base.json"
            },
            new JsonObject
            {
                ["name"] = "SUNLU PLA Marble @BBL A1",
                ["sub_path"] = "filament/SUNLU/SUNLU Marble PLA @BBL A1.json"
            },
            new JsonObject
            {
                ["name"] = "SUNLU PLA Marble @BBL A1M",
                ["sub_path"] = "filament/SUNLU/SUNLU Marble PLA @BBL A1M.json"
            },
            new JsonObject
            {
                ["name"] = "SUNLU PLA Marble @BBL P1P",
                ["sub_path"] = "filament/SUNLU/SUNLU Marble PLA @BBL P1P.json"
            },
            new JsonObject
            {
                ["name"] = "SUNLU PLA Marble @BBL X1",
                ["sub_path"] = "filament/SUNLU/SUNLU Marble PLA @BBL X1.json"
            },
            new JsonObject
            {
                ["name"] = "SUNLU PLA Marble @BBL X1C",
                ["sub_path"] = "filament/SUNLU/SUNLU Marble PLA @BBL X1C.json"
            },
        }
    };
    File.WriteAllText(Path.Combine(collisionFilaments, "fdm_filament_pla.json"), "{\"type\":\"filament\",\"name\":\"fdm_filament_pla\"}");
    File.WriteAllText(Path.Combine(collisionSunlu, "SUNLU Marble PLA @base.json"),
        "{\"type\":\"filament\",\"name\":\"SUNLU PLA Marble @base\",\"inherits\":\"fdm_filament_pla\"}");
    foreach (var suffix in new[] { "BBL A1", "BBL A1M", "BBL P1P", "BBL X1", "BBL X1C" })
    {
        File.WriteAllText(Path.Combine(collisionSunlu, $"SUNLU Marble PLA @{suffix}.json"),
            $"{{\"type\":\"filament\",\"name\":\"SUNLU PLA Marble @{suffix}\",\"inherits\":\"SUNLU PLA Marble @base\"}}");
    }
    File.WriteAllText(Path.Combine(collisionRoaming, "system", "BBL.json"), collisionManifest.ToJsonString());
    File.WriteAllText(Path.Combine(collisionProgram, "BBL.json"), "{\"filament_list\":[]}");
    File.WriteAllText(Path.Combine(collisionRoaming, "BambuStudio.conf"), "{\"app\":{\"preset_folder\":\"collision-user\"},\"filaments\":[]}");
    var collisionPackage = PackageReader.Load(packagePath);
    SelectOnly(collisionPackage, "SUNLU Marble PLA @base", "SUNLU Marble PLA @BBL A1");
    var collisionResult = new BambuInstaller(new BambuPaths(collisionRoaming, collisionProgram), () => false)
        .Install(collisionPackage, ImportDestination.DeviceAms, installProgram: false);
    var repairedManifest = JsonNode.Parse(File.ReadAllText(Path.Combine(collisionRoaming, "system", "BBL.json")))!["filament_list"]!.AsArray();
    Check(repairedManifest.Count == 7, "complete catalog retained during alias import");
    Check(repairedManifest.Any(item => item?["name"]?.GetValue<string>() == "SUNLU Marble PLA @base"), "selected canonical manifest name retained");
    Check(collisionResult.ManifestEntriesUpdated.Count == 6, "catalog collision updates reported");
    var repairedChild = JsonNode.Parse(File.ReadAllText(Path.Combine(collisionRoaming, "system", "BBL", "filament", "SUNLU", "SUNLU Marble PLA @BBL A1.json")))!.AsObject();
    Check(repairedChild["inherits"]?.GetValue<string>() == "SUNLU Marble PLA @base", "canonical inheritance retained");
    var migratedSibling = JsonNode.Parse(File.ReadAllText(Path.Combine(collisionSunlu, "SUNLU Marble PLA @BBL A1M.json")))!.AsObject();
    Check(migratedSibling["inherits"]?.GetValue<string>() == "SUNLU Marble PLA @base", "unselected sibling inheritance migrated");
    Check(migratedSibling["name"]?.GetValue<string>() == "SUNLU Marble PLA @BBL A1M", "unselected sibling alias migrated");
    BambuCatalogIntegrity.ValidateProfileRoot(Path.Combine(collisionRoaming, "system"));
    Check(true, "full alias catalog remains loadable");

    var correctedPackage = PackageReader.Load(Path.Combine(projectRoot, "packages", "manufacturers", "SUNLU.bflib"));
    SelectOnly(correctedPackage, "SUNLU PLA Marble @base");
    var a1Target = new PrinterTarget
    {
        Vendor = "BBL",
        ModelName = "Bambu Lab A1",
        ProfileSuffix = "BBL A1",
        NozzleSummary = "0.4, 0.6, 0.8",
        MachinePresetNames = ["Bambu Lab A1 0.4 nozzle", "Bambu Lab A1 0.6 nozzle", "Bambu Lab A1 0.8 nozzle"]
    };
    var correctedExpanded = PrinterProfileExpander.Expand(correctedPackage, [a1Target]);
    new BambuInstaller(new BambuPaths(collisionRoaming, collisionProgram), () => false)
        .Install(correctedExpanded, ImportDestination.DeviceAms, installProgram: false);
    BambuCatalogIntegrity.ValidateProfileRoot(Path.Combine(collisionRoaming, "system"));
    var restoredManifest = JsonNode.Parse(File.ReadAllText(Path.Combine(collisionRoaming, "system", "BBL.json")))!["filament_list"]!.AsArray();
    Check(restoredManifest.Where(item => item?["name"]?.GetValue<string>().Contains("Marble", StringComparison.Ordinal) == true)
        .All(item => item?["name"]?.GetValue<string>().StartsWith("SUNLU PLA Marble", StringComparison.Ordinal) == true), "corrected SUNLU package repairs affected catalog");

    var dependencyRoaming = Path.Combine(sandbox, "DependencyBambuStudio");
    var dependencyProgram = Path.Combine(sandbox, "DependencyProgramProfiles");
    var dependencyFilaments = Path.Combine(dependencyRoaming, "system", "BBL", "filament");
    Directory.CreateDirectory(Path.Combine(dependencyFilaments, "P1P"));
    Directory.CreateDirectory(Path.Combine(dependencyProgram, "BBL", "filament"));
    File.WriteAllText(
        Path.Combine(dependencyFilaments, "Example PLA @base.json"),
        "{\"type\":\"filament\",\"name\":\"Example PLA @base\",\"inherits\":\"fdm_filament_pla\",\"filament_vendor\":[\"Example Vendor\"],\"filament_type\":[\"PLA\"]}");
    File.WriteAllText(
        Path.Combine(dependencyFilaments, "fdm_filament_pla.json"),
        "{\"type\":\"filament\",\"name\":\"fdm_filament_pla\"}");
    File.WriteAllText(
        Path.Combine(dependencyFilaments, "P1P", "Example PLA @BBL P1P.json"),
        "{\"type\":\"filament\",\"name\":\"Example PLA @BBL P1P\",\"inherits\":\"Example PLA @base\"}");
    var dependencyManifest = new JsonObject
    {
        ["filament_list"] = new JsonArray
        {
            new JsonObject { ["name"] = "Example PLA @base", ["sub_path"] = "filament/Example PLA @base.json" },
            new JsonObject { ["name"] = "Example PLA @BBL P1P", ["sub_path"] = "filament/P1P/Example PLA @BBL P1P.json" }
        }
    };
    File.WriteAllText(Path.Combine(dependencyRoaming, "system", "BBL.json"), dependencyManifest.ToJsonString());
    File.WriteAllText(Path.Combine(dependencyProgram, "BBL.json"), "{\"filament_list\":[]}");
    File.WriteAllText(Path.Combine(dependencyRoaming, "BambuStudio.conf"), "{\"app\":{\"preset_folder\":\"dependency-user\"},\"filaments\":[]}");
    var dependencyPaths = new BambuPaths(dependencyRoaming, dependencyProgram);
    var dependencyProfiles = new BambuLibraryScanner(dependencyPaths).LoadCurrentFilaments();
    var dependencyBase = dependencyProfiles.First(profile => profile.Name == "Example PLA @base");
    var dependencyChild = dependencyProfiles.First(profile => profile.Name == "Example PLA @BBL P1P");
    Check(dependencyChild.VendorGroup == "Example Vendor", "cross-folder manufacturer grouping");
    CheckThrows<InvalidOperationException>(
        () => new BambuLibraryEditor(dependencyPaths).RemoveMany([dependencyBase]),
        "cross-folder dependency blocks partial removal");
    Check(File.Exists(dependencyBase.ProfilePath) && File.Exists(dependencyChild.ProfilePath), "blocked removal preserves files");
    Check(new BambuLibraryEditor(dependencyPaths).RemoveMany([dependencyBase, dependencyChild]) == 2, "cross-folder filament removal");
    BambuCatalogIntegrity.ValidateProfileRoot(dependencyPaths.RoamingProfileRoot);
    Check(true, "post-removal catalog integrity");

    var projectPackage = PackageReader.Load(packagePath);
    SelectOnly(projectPackage, "SUNLU ABS @BBL X1C");
    var projectResult = new BambuInstaller(testPaths, () => false).Install(projectPackage, ImportDestination.ProjectLibrary, installProgram: false);
    var userPreset = Path.Combine(roaming, "user", "test-user", "filament", "SUNLU ABS @BBL X1C.json");
    Check(projectResult.UserPresetEntriesWritten.Count == 1 && File.Exists(userPreset), "Project Library import");
    var userJson = JsonNode.Parse(File.ReadAllText(userPreset))!.AsObject();
    Check(userJson["from"]?.GetValue<string>() == "User", "Project Library profile type");
    Check(userJson["inherits"]?.GetValue<string>() == "", "Custom Library has no system parent dependency");

    var backupPath = Path.Combine(sandbox, "complete-library.bflbackup");
    var backupResult = new LibraryBackupService(testPaths, () => false).Create(backupPath);
    Check(File.Exists(backupPath) && backupResult.CatalogProfiles == 5, "complete library backup");
    var backupSummary = new LibraryBackupService(testPaths, () => false).Inspect(backupPath);
    Check(backupSummary.UserPresetFiles == 1 && backupSummary.ProjectPresetNames == 1, "backup manifest summary");

    var restoredRoaming = Path.Combine(sandbox, "RestoredBambuStudio");
    var restoredProgram = Path.Combine(sandbox, "RestoredProgramProfiles");
    Directory.CreateDirectory(Path.Combine(restoredRoaming, "system"));
    Directory.CreateDirectory(restoredProgram);
    File.WriteAllText(Path.Combine(restoredRoaming, "system", "BBL.json"), "{\"filament_list\":[]}");
    File.WriteAllText(Path.Combine(restoredProgram, "BBL.json"), "{\"filament_list\":[]}");
    File.WriteAllText(Path.Combine(restoredRoaming, "BambuStudio.conf"), "{\"app\":{\"preset_folder\":\"restored-user\"},\"filaments\":[],\"presets\":{\"filaments\":[]}}");
    var restoredPaths = new BambuPaths(restoredRoaming, restoredProgram);
    var restoreResult = new LibraryBackupService(restoredPaths, () => false).Restore(backupPath);
    Check(restoreResult.AddedFiles >= 3, "complete library restore files");
    var restoredLibrary = new BambuLibraryScanner(restoredPaths).LoadCurrentFilaments();
    var restoredChild = restoredLibrary.First(profile => profile.Name == "SUNLU ABS Smoke @BBL X1C");
    Check(restoredChild.VendorGroup == "SUNLU ABS TEST", "restored manufacturer grouping");
    var restoredChildJson = JsonNode.Parse(File.ReadAllText(restoredChild.ProfilePath))!.AsObject();
    Check(restoredChildJson["hot_plate_temp"]?[0]?.GetValue<string>() == "95", "restored custom temperature");
    Check(restoredLibrary.Any(profile => profile.Name == "SUNLU ABS @BBL X1C" && profile.StorageKind == FilamentStorageKind.UserPreset), "restored Project Library preset");

    var deviceProfiles = new BambuLibraryScanner(testPaths).LoadCurrentFilaments()
        .Where(profile => profile.StorageKind == FilamentStorageKind.SystemCatalog
            && profile.ProductName is "SUNLU ABS" or "SUNLU ABS Smoke")
        .ToList();
    Check(new BambuLibraryEditor(testPaths).RemoveMany(deviceProfiles) == 2, "filament-level removal");

    if (!string.Equals(Environment.GetEnvironmentVariable("BFI_SKIP_UI_RENDER"), "1", StringComparison.Ordinal))
    {
        var screenshotPath = Path.Combine(projectRoot, "Tests", "artifacts", "MainWindow.png");
        var libraryScreenshotPath = Path.Combine(projectRoot, "Tests", "artifacts", "CurrentLibrary.png");
        var darkScreenshotPath = Path.Combine(projectRoot, "Tests", "artifacts", "MainWindow-Dark.png");
        var startupNoticeScreenshotPath = Path.Combine(projectRoot, "Tests", "artifacts", "MainWindow-Startup-Notice.png");
        var catalogScreenshotPath = Path.Combine(projectRoot, "Tests", "artifacts", "LibraryCatalogWindow.png");
        var bugReportScreenshotPath = Path.Combine(projectRoot, "Tests", "artifacts", "BugReportWindow.png");
        var bugReportDarkScreenshotPath = Path.Combine(projectRoot, "Tests", "artifacts", "BugReportWindow-Dark.png");
        var catalogPreview = new ManufacturerLibraryCatalog(
            manufacturerIndex.CatalogVersion,
            ManufacturerLibraryStore.ManagedDirectory,
            manufacturerIndex.Packages.Take(5).Select((entry, index) => new ManufacturerLibraryCatalogEntry(
                entry,
                index switch
                {
                    0 => ManufacturerLibraryStatus.UpdateAvailable,
                    1 => ManufacturerLibraryStatus.Current,
                    _ => ManufacturerLibraryStatus.Available
                },
                Path.Combine(ManufacturerLibraryStore.ManagedDirectory, entry.FileName),
                index < 2 ? "2026.08.24.1" : null)).ToList());
        RenderWindow(
            screenshotPath,
            libraryScreenshotPath,
            darkScreenshotPath,
            startupNoticeScreenshotPath,
            catalogScreenshotPath,
            bugReportScreenshotPath,
            bugReportDarkScreenshotPath,
            catalogPreview);
        Check(File.Exists(screenshotPath) && new FileInfo(screenshotPath).Length > 50_000, "main window render");
        Check(File.Exists(libraryScreenshotPath) && new FileInfo(libraryScreenshotPath).Length > 50_000, "settings window render");
        Check(File.Exists(darkScreenshotPath) && new FileInfo(darkScreenshotPath).Length > 50_000, "dark mode render");
        Check(File.Exists(startupNoticeScreenshotPath) && new FileInfo(startupNoticeScreenshotPath).Length > 50_000,
            "startup update notification render");
        Check(File.Exists(catalogScreenshotPath) && new FileInfo(catalogScreenshotPath).Length > 25_000,
            "selectable library catalog render");
        Check(File.Exists(bugReportScreenshotPath) && new FileInfo(bugReportScreenshotPath).Length > 25_000,
            "light bug report window render");
        Check(File.Exists(bugReportDarkScreenshotPath) && new FileInfo(bugReportDarkScreenshotPath).Length > 25_000,
            "dark bug report window render");
    }

    Console.WriteLine("All smoke tests passed.");
}
finally
{
    var resolvedSandbox = Path.GetFullPath(sandbox);
    if (resolvedSandbox.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase)
        && Path.GetFileName(resolvedSandbox).StartsWith("BambuFilamentImporterSmoke-", StringComparison.Ordinal))
    {
        Directory.Delete(resolvedSandbox, recursive: true);
    }
}

static void RenderWindow(
    string screenshotPath,
    string libraryScreenshotPath,
    string darkScreenshotPath,
    string startupNoticeScreenshotPath,
    string catalogScreenshotPath,
    string bugReportScreenshotPath,
    string bugReportDarkScreenshotPath,
    ManufacturerLibraryCatalog catalogPreview)
{
    Exception? renderError = null;
    var thread = new Thread(() =>
    {
        try
        {
            var app = new App { LaunchWorkspaceOnStartup = false };
            app.InitializeComponent();
            ThemeService.Apply(false);
            var window = new MainWindow
            {
                StartupUpdateChecksEnabled = false,
                Width = 1320,
                Height = 840,
                Left = -20000,
                Top = -20000,
                ShowInTaskbar = false,
                WindowStartupLocation = System.Windows.WindowStartupLocation.Manual
            };
            window.Show();
            window.UpdateLayout();
            if (window.FindName("SelectAllFilamentsButton") is not System.Windows.Controls.Button
                || window.FindName("DeselectAllFilamentsButton") is not System.Windows.Controls.Button
                || window.FindName("TableSelectAllFilamentsButton") is not System.Windows.Controls.Button
                || window.FindName("TableDeselectAllFilamentsButton") is not System.Windows.Controls.Button)
            {
                throw new InvalidOperationException("Import filament selection controls did not render.");
            }
            var previewPackagePath = Path.Combine(
                Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..")),
                "packages",
                "manufacturers",
                "TINMORRY.bflib");
            var previewPackage = PackageReader.Load(previewPackagePath);
            ((System.Windows.Controls.DataGrid)window.FindName("PackageGrid")).ItemsSource = previewPackage.Manifest.Profiles;
            window.UpdateLayout();
            Directory.CreateDirectory(Path.GetDirectoryName(screenshotPath)!);
            SaveWindow(window, screenshotPath);

            var startupNotifications = (System.Windows.Controls.StackPanel)window.FindName("StartupNotificationsPanel");
            var libraryNotice = (System.Windows.Controls.Border)window.FindName("LibraryUpdateNotice");
            var libraryNoticeText = (System.Windows.Controls.TextBlock)window.FindName("LibraryUpdateNoticeText");
            libraryNoticeText.Text = "2 installed filament library updates and 1 new filament library are available.";
            libraryNotice.Visibility = System.Windows.Visibility.Visible;
            startupNotifications.Visibility = System.Windows.Visibility.Visible;
            window.UpdateLayout();
            SaveWindow(window, startupNoticeScreenshotPath);
            libraryNotice.Visibility = System.Windows.Visibility.Collapsed;
            startupNotifications.Visibility = System.Windows.Visibility.Collapsed;

            var tabs = (System.Windows.Controls.TabControl)window.FindName("MainTabs");
            tabs.SelectedIndex = 1;
            window.UpdateLayout();
            var tree = (System.Windows.Controls.TreeView)window.FindName("CurrentTree");
            var manufacturer = tree.Items.Cast<FilamentGroup>()
                .First(group => group.VendorGroup.StartsWith("SUNLU", StringComparison.OrdinalIgnoreCase));
            var manufacturerNode = (System.Windows.Controls.TreeViewItem)tree.ItemContainerGenerator.ContainerFromItem(manufacturer);
            manufacturerNode.IsExpanded = true;
            window.UpdateLayout();
            var product = manufacturer.Items.First();
            var productNode = (System.Windows.Controls.TreeViewItem)manufacturerNode.ItemContainerGenerator.ContainerFromItem(product);
            productNode.IsExpanded = true;
            window.UpdateLayout();
            var profile = product.Items.First();
            var profileNode = (System.Windows.Controls.TreeViewItem)productNode.ItemContainerGenerator.ContainerFromItem(profile);
            profileNode.IsSelected = true;
            window.UpdateLayout();
            SaveWindow(window, libraryScreenshotPath);

            var catalogWindow = new LibraryCatalogWindow(
                catalogPreview,
                new HashSet<string>([catalogPreview.Entries.Last().Package.PackageId], StringComparer.OrdinalIgnoreCase))
            {
                Owner = window,
                Left = -19000,
                Top = -19000,
                ShowInTaskbar = false,
                WindowStartupLocation = System.Windows.WindowStartupLocation.Manual
            };
            catalogWindow.Show();
            catalogWindow.UpdateLayout();
            SaveWindow(catalogWindow, catalogScreenshotPath);
            catalogWindow.Close();

            var reportWindow = new BugReportWindow(
                new BambuPaths(),
                new PrinterDiscoveryService(new BambuPaths()).Discover(),
                "Loaded package: SUNLU Complete Filament Library")
            {
                Owner = window,
                Left = -19000,
                Top = -19000,
                ShowInTaskbar = false,
                WindowStartupLocation = System.Windows.WindowStartupLocation.Manual
            };
            reportWindow.Show();
            reportWindow.UpdateLayout();
            SaveWindow(reportWindow, bugReportScreenshotPath);

            tabs.SelectedIndex = 0;
            ThemeService.Apply(true);
            window.InvalidateVisual();
            window.UpdateLayout();
            SaveWindow(window, darkScreenshotPath);
            reportWindow.InvalidateVisual();
            reportWindow.UpdateLayout();
            SaveWindow(reportWindow, bugReportDarkScreenshotPath);
            reportWindow.Close();
            window.Close();
            app.Shutdown();
        }
        catch (Exception ex)
        {
            renderError = ex;
        }
    });
    thread.SetApartmentState(ApartmentState.STA);
    thread.Start();
    thread.Join();
    if (renderError is not null)
    {
        throw renderError;
    }
}

static void SaveWindow(System.Windows.Window window, string path)
{
    var bitmap = new RenderTargetBitmap(
        Math.Max(1, (int)Math.Ceiling(window.ActualWidth)),
        Math.Max(1, (int)Math.Ceiling(window.ActualHeight)),
        96,
        96,
        PixelFormats.Pbgra32);
    bitmap.Render(window);
    var encoder = new PngBitmapEncoder();
    encoder.Frames.Add(BitmapFrame.Create(bitmap));
    using var stream = File.Create(path);
    encoder.Save(stream);
}

static void SelectOnly(LoadedFilamentPackage package, params string[] names)
{
    var selected = names.ToHashSet(StringComparer.OrdinalIgnoreCase);
    foreach (var profile in package.Manifest.Profiles)
    {
        profile.IsSelected = selected.Contains(profile.Name);
    }
}

static void Check(bool condition, string name)
{
    if (!condition)
    {
        throw new InvalidOperationException("Smoke test failed: " + name);
    }

    Console.WriteLine("PASS " + name);
}

static void CheckThrows<TException>(Action action, string name) where TException : Exception
{
    try
    {
        action();
    }
    catch (TException)
    {
        Console.WriteLine("PASS " + name);
        return;
    }

    throw new InvalidOperationException("Smoke test failed: " + name);
}

sealed class FakeHttpMessageHandler(IReadOnlyDictionary<string, byte[]> responses) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var url = request.RequestUri?.AbsoluteUri ?? "";
        if (!responses.TryGetValue(url, out var contents))
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }

        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(contents)
        });
    }
}
