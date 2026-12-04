# Bambu Filament Importer

**Version 0.6.4 | By Zataralee**

<p align="center"><img src="BFI%20Icon.png" width="240" alt="Bambu Filament Importer by Zataralee"></p>

A native Windows desktop utility for importing, organizing, editing, backing up, and removing manufacturer filament profiles in Bambu Studio.

[Download the latest release](../../releases/latest) | [Report a problem](../../issues/new/choose) | [Request a filament profile](../../issues/new/choose)

![Bambu Filament Importer light mode](docs/images/main-window-light.png)

## Why This Exists

Bambu Studio stores filament presets in several locations and associates system presets with compatible printer definitions. Bambu Filament Importer provides one manufacturer-level `.bflib` package while generating the required per-printer profiles at installation time.

The importer identifies locally registered printer models from the user's own Bambu Studio configuration, then uses enabled machine presets only as a clearly labeled fallback. A package is therefore not tied to the original developer's printers.

## Available Libraries

BFI's online catalog currently provides 17 independently downloadable manufacturer packages containing 423 product families. Libraries are selected inside BFI and are not bundled with the application download.

| Manufacturer | Products |
| --- | ---: |
| SUNLU | 40 |
| Polymaker | 48 |
| eSUN | 36 |
| ELEGOO | 32 |
| colorFabb | 29 |
| TINMORRY | 28 |
| Proto-pasta | 27 |
| Fiberlogy | 25 |
| Siraya Tech | 23 |
| Creality | 22 |
| Prusament | 22 |
| Spectrum Filaments | 22 |
| Fillamentum | 20 |
| MatterHackers | 16 |
| Overture | 14 |
| Atomic Filament | 11 |
| HATCHBOX | 8 |

Official source references and catalog policy are documented in [catalogs/README.md](catalogs/README.md). Product families are represented once; color variants are not separate presets.

## Persistent filament attributes

Open **My Library → Advanced library tools → Filament attributes · all printers**. Choose an installed filament and search its attributes, for example **Minimum nozzle temperature** and **Maximum nozzle temperature**. Values that differ between printer profiles are identified in the table; only attributes you change are shared across profiles.

1. **Save to BFI** saves a separate revision in BFI and automatically backs up both the previous and new revisions. It does not change Studio, and can be used while Studio is open.
2. Review the saved values and affected profile names in the same page. Close Studio and choose **Install into Bambu Studio**, or choose **Later** to keep the saved edits without installing them.
3. Installation creates a full Studio library backup, applies the saved attributes to all profiles for that filament in the chosen library, and refreshes system-profile recovery. Unrelated printer-specific settings are kept.

Installed BFI attributes follow future printer imports and are retained when advanced imports replace manufacturer profiles. System-profile recovery restores the installed tuning after a Studio update. A newer saved draft is kept separate until explicitly installed. System and custom library edits are scoped separately. Ordinary per-printer edits remain available in the main My Library editor.

**Open saved revisions** opens the automatic BFI revision backups. These records are stored outside Studio and outside downloaded manufacturer packages, so application and library updates do not replace them. Unsaved attribute edits pause background recovery; invalid temperature ranges and stale installation reviews are rejected.

## Optional background protection

Under **Maintenance → Background library protection**, enable **Monitor and restore in the background** to keep a BFI icon in the Windows notification area beside the clock. Monitoring is off by default. **Start the monitor when I sign in to Windows** is a separate, unchecked option; it uses the current executable location, so keep the application in a permanent folder before enabling it.

The monitor checks every 15 seconds for Studio version changes and missing or changed saved system imports. It restores only after Studio and other BFI windows close and files remain stable for at least 30 seconds. Recovery merges your saved imported profiles and filament registrations, keeping new Bambu defaults, custom presets, and current filament slot order. It retains previous recovery snapshots and makes a safety backup before restoring.

Closing the BFI window leaves monitoring running. Double-click its tray icon or launch BFI again to reopen the same window. The tray menu offers **Open BFI**, **Pause monitoring / Resume monitoring**, **Check now**, and **Exit BFI and stop monitoring**. Check now respects the same quiet period. Pause applies until resumed or BFI restarts. Exit stops monitoring for this session; disable the checkbox to turn it off persistently and remove its Windows startup entry. Windows may place the icon in the notification-area overflow.

Edits, imports, and deletions made through BFI refresh the protected backup. Pause monitoring before intentionally changing imported profiles outside BFI. Recovery waits while you have unsaved BFI edits. If Studio files or a backup are unreadable, BFI keeps the recovery point, reports the problem, and retries after five minutes. No Windows service installation or administrator permission is required for the monitor.

## Features

- Imports printer-neutral manufacturer libraries to selected Bambu Studio printer models.
- Reads locally registered printer models from Bambu Studio and excludes unrelated enabled presets when device records are available; future-model inferences are labeled and left unchecked for review.
- Recognizes H2C, H2D, H2D Pro, and H2S devices, including shared H-series identifiers resolved against locally enabled machine presets.
- Compares actual `compatible_printers` coverage and generates only missing profiles.
- Handles Bambu's P1S/P1P live-device identity crossover so P1-family profiles remain visible in the AMS material picker.
- Imports into the Bambu System Library by default for brand grouping; an unchecked option uses custom presets instead.
- Provides a compact workspace with **Add Filaments**, **My Library**, and **Maintenance**.
- Searches across downloaded manufacturers and reviews a combined selection before installation.
- Organizes both filament lists as expandable brand → type → filament groups. My Library separates Custom Library and Bambu System Library, with a printer-profile choice before editing.
- Displays and edits direct and inherited temperatures, cooling, drying, flow, retraction, and calibration values.
- Deletes individual profiles, whole filaments, types, or brands directly from My Library; advanced library editing stays in that tab.
- Detects duplicates and preserves existing compatible Bambu presets.
- Selects or deselects every filament in a loaded package with one command.
- Audits and repairs AMS filament IDs that are too long or collide after printer synchronization.
- Creates complete `.bflbackup` library backups and merges them during restoration.
- Creates safety backups before changing Bambu Studio files.
- Validates the complete catalog before and after installation and rolls back a failed write automatically.
- Monitors Bambu Studio continuously, pauses live writes while it is open, and refreshes local records when it closes (without discarding unsaved edits).
- Offers AMS-ID repair and catalog-drift repair through My Library → Advanced library tools.
- Checks for BFI and filament-library updates at startup without installing either automatically.
- Presents a selectable manufacturer catalog so users download only the libraries they want.
- Notifies existing users only about updates to installed libraries and separately announces newly published libraries.
- Checks and installs manufacturer library updates independently from application updates, with package hashes and rollback protection.
- Keeps one managed manufacturer library folder in Local AppData so portable BFI copies do not create competing catalogs in Downloads or other launch folders.
- Checks GitHub Releases and installs confirmed updates in place.
- Keeps 14 days of local BFI activity and error logs and creates a sanitized diagnostic ZIP from the Report Bug dialog.
- Supports persistent light and dark modes.

BFI does not connect to Bambu printers or Bambu Cloud. Local Bambu Studio device identifiers are read only to identify printer models and redact diagnostics; they are never displayed, logged, included in reports, or transmitted. At startup, BFI checks this repository for the latest application release and manufacturer-library index. Package files are downloaded only after the user selects libraries and confirms the download.

The **Report Bug** action creates a local ZIP containing the user's report, a version and printer-model summary, and optional sanitized BFI logs. Bambu Studio configuration files are never included. Known usernames, local user paths, IP addresses, printer serial numbers, and access codes are removed. BFI then opens GitHub and selects the ZIP in Explorer, but the user must review and attach it; nothing is uploaded automatically. Local BFI logs are retained for 14 days under `%LOCALAPPDATA%\BambuFilamentImporter\Logs`.

![Bambu Filament Importer dark mode](docs/images/main-window-dark.png)

## Getting Started

1. Download the current Windows release and extract it to a normal writable folder.
2. Close Bambu Studio.
3. Start `BambuFilamentImporter.exe`.
4. Select **Download libraries…**, choose the manufacturers you want, and download them.
5. In **Add Filaments**, search and select products across your downloaded libraries.
6. Choose printers and nozzles. System presets are the default. Check **Import into custom presets instead** to use the user library; hover over the option for the tradeoff.
7. Select **Review changes**, then **Install into System Library** (or Custom Library if selected). BFI creates a backup first.

Use **My Library** to expand Custom Library or Bambu System Library, then brand, type, and filament. Choose its exact printer profile before editing. Both libraries remain editable. Use **Delete selected…** below the library tree for a filament, type, or brand, or choose **Delete this profile…** beside the profile selector. Confirmation identifies the library and profiles, and BFI saves a backup first.

**My Library → Advanced library tools** opens in the same window: rename profiles, change brands, delete groups or installed copies, repair AMS IDs, and find missing catalog profiles. **Add Filaments → Advanced import** handles package name/vendor edits, duplicate selection, legacy packages, explicit destinations, and Program Files mirroring. Administrator operations have separate buttons. **Maintenance** contains backups, Studio-update recovery, and diagnostics. The full feature mapping is in [the workspace feature audit](docs/WORKSPACE_FEATURE_AUDIT.md).

Optional custom imports have independent settings and distinct `(Custom)` profile names to avoid system-preset collisions. Studio displays them together under Custom. Existing profiles are not automatically moved or deleted.

BFI checks for application and filament-library updates at startup. **Check for updates** repeats both checks. Application releases, downloaded library updates, and newly available manufacturers have separate notices. Downloading a package refreshes the available products; it does not overwrite installed profiles or your tuning. Choose new products or missing printer coverage and review before installing.

BFI also detects the installed Bambu Studio executable version. With Studio closed, it saves a recovery point on first use, after successful workspace changes, and when refreshing after Studio closes. After a version change, it offers to restore imported system profiles and their filament registrations. Choosing **No** keeps the old recovery point; use **Maintenance → Check Studio update recovery…** later. Restoration requires Studio to be closed and creates a safety backup first.

Automatic update recovery merges imported profiles into the current catalog, preserving bundled Bambu profiles, custom presets, unrelated settings, and filament-slot order. Full configuration snapshots are retained locally for manual recovery rather than replacing the new Studio configuration wholesale. Recovery files live under `%LOCALAPPDATA%\BambuFilamentImporter\Workspace\Backups\StudioRecovery`. Protection starts once this version of BFI has saved a recovery point; it cannot reconstruct changes lost before that first backup. An unrecognized installation/version leaves existing backups intact and reports the limitation in Maintenance.

Existing users can install v0.6.2 from the update notice in their current BFI. The updater keeps the managed package library, notification history, theme preference, and Studio profiles.

Use **Report a problem** in the header to create a sanitized diagnostic package when reporting a problem. Paste the copied report into the GitHub page and drag the selected ZIP onto the issue.

Program Files mirroring requires Administrator access. Normal roaming-catalog and Project Library imports do not.

## Safety

Manufacturer temperature ranges are starting points. Flow ratio and maximum volumetric speed require calibration for the individual printer, nozzle, and spool. Abrasive composites require appropriate hardened components and nozzle size.

Back up the library before extensive changes. Maintenance can create and restore complete `.bflbackup` files. Changes in the compact workspace also create automatic backups.

## `.bflib` Format

A `.bflib` file is a ZIP archive containing:

- `manifest.json`
- `LIBRARY_LICENSE.md`
- printer-neutral manufacturer filament JSON files listed by the manifest
- official source URLs and package compatibility notes in the manifest

The package does not contain hard-coded printer names. The importer creates compatible child profiles only for printer models selected at installation time.

The `.bflib` format and BFI-authored filament library data are dedicated to public
use under [CC0 1.0 Universal](LIBRARY_LICENSE.md). Anyone may create, modify,
redistribute, or sell compatible library packages. Filament manufacturers are
especially encouraged to publish and maintain packages for their own materials.

AMS filament IDs are limited to eight characters and must be unique. The importer normalizes package IDs during installation and can repair older installed libraries through **My Library → Advanced library tools**.

## Building

Requirements:

- Windows 10 or later
- .NET 10 SDK
- PowerShell 7 for catalog generation scripts

```powershell
& .\tools\BuildManufacturerPackages.ps1
dotnet run --project .\Tests\SmokeTests.csproj -c Release
dotnet run --project .\Preview\Tests\PreviewTests.csproj -c Release -- .
dotnet publish .\BambuFilamentImporter.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```

The smoke suite uses a local Bambu Studio installation for read-only integration checks and isolated temporary catalogs for all write tests.

## Contributing

Bug reports, manufacturer requests, and tested parameter corrections are welcome.
Code modifications and pull requests require Zataralee's prior written permission.
Read [CONTRIBUTING.md](CONTRIBUTING.md) before submitting material. Include a link
to the manufacturer's official technical data whenever possible.

## Attribution

Bambu Filament Importer is created by **Zataralee**. It is not affiliated with or endorsed by Bambu Lab or any filament manufacturer. Product and company names belong to their respective owners.

## License

Current revisions are provided under the proprietary
[BFI Limited Use License 1.1](LICENSE). You may install and use unmodified official
builds, including for internal business use, but modification, resale, sublicensing,
hosting, and redistribution require Zataralee's prior written permission.

That restriction applies to the importer application, not the filament libraries.
BFI-authored library data and the `.bflib` format are available under
[CC0 1.0 Universal](LIBRARY_LICENSE.md) for unrestricted public reuse, modification,
redistribution, and commercial use.

Versions `v0.4.15` and earlier remain under the MIT License that accompanied those
releases. GitHub's terms permit viewing and on-platform forking while this repository
is public; that does not grant broader modification or distribution rights for the
current edition. See [license history](LICENSE_HISTORY.md) and
[third-party notices](THIRD_PARTY_NOTICES.md).
