# Changelog

## 0.6.4 - 2026-12-04

- Added a searchable installed-filament attribute editor inside My Library → Advanced library tools, using the current compact workspace and light/dark themes.
- Save to BFI persists filament-wide edits and automatically backs up old and new revisions without changing Studio. An inline review offers Install into Bambu Studio or Later.
- Installs edited attributes across all printer profiles and the shared base for the selected filament and library, preserving unrelated printer-specific settings. Installation creates a complete Studio safety backup and refreshes system recovery.
- Previously installed edits follow newly imported printers and survive manufacturer replacement, administrator mirror imports, and Studio update recovery. Pending drafts remain separate from installed tuning.
- Added temperature-range validation, stale-revision checks, current-value variation labels, synchronized advanced-tool selection, and an unsaved-edit guard for the background monitor.

## 0.6.3 - 2026-12-03

- Added optional background library protection under Maintenance, disabled by default, with a BFI notification-area icon.
- Added separate opt-in Windows sign-in startup, tray pause/resume, check now, reopen BFI, and exit controls. Opening BFI again activates the existing instance.
- Detects Studio version changes, modified or deleted saved system profiles, and missing catalog registrations. Waits for Studio to close and 30 seconds of stable files before automatically restoring saved imports.
- Preserves new native profiles and custom presets; deliberate BFI edits and deletions refresh the recovery point. Recovery shares the workspace operation lock and waits for unsaved edits.
- Retains recovery archives, validates backup hashes, and backs off after errors. Theme changes preserve monitor preferences.
- Added isolated recovery, opt-in settings, tray-menu, operation-lock, and light/dark layout regression checks.

## 0.6.2 - 2026-11-18

- Restored direct deletion for filaments, types, and brands in both libraries, without first selecting a printer profile. Individual-profile deletion sits beside the profile selector.
- Audited all old-interface actions and moved advanced library editing into My Library, and package editing/import tools into Add Filaments. Both open in place; the old-window launcher is removed.
- Added inline profile/brand renaming, legacy imports, duplicate selection, AMS-ID repair, catalog-repair review, and separate administrator actions for installed copies and mirroring.
- Protect user-preset dependencies during deletion and renaming, clean up recent AMS entries, reject stale deletion/import reviews, and roll back failed installed-catalog operations.
- Fixed profile-selector label rendering and retained Studio-update recovery, backups, and app/library update notices.

## 0.6.1 - 2026-11-18

- Removed the Test copy / Live Studio selector and test-copy controls from the released workspace.
- Added expandable brand → material type → filament trees to Add Filaments and My Library, including search that expands matching groups.
- Split My Library into Custom Library and Bambu System Library, retaining profile selection and editing in both.
- Kept system presets as the default import destination for brand grouping. An unchecked custom-presets alternative explains the long-list tradeoff on hover.
- Added Studio version detection and persistent recovery snapshots of imported system profiles and configuration. After an update, users can restore their saved imports or defer recovery from Maintenance. Restoration preserves new bundled profiles and unrelated settings.
- Custom presets include their inherited settings and use distinct `(Custom)` profile names, preventing missing-system-parent dependencies and system/user name collisions in Studio.
- Keep selected navigation tabs and tree entries highlighted consistently when hover or focus changes.
- Corrected inherited manufacturer/type grouping and added checks for untouched system catalogs, independent custom presets, import rollback and Studio-update recovery, and simulated system-catalog replacement.

## 0.6.0 - 2026-11-18

- Promoted the tested Compact workspace to the main application, with Add filaments, My library, and Maintenance, plus the original application icon.
- Browse and select products across downloaded manufacturers, choose printers and nozzles alongside the list, then review exact changes before installing.
- Added explicit profile scope for editing, searchable settings, inheritance reset, and automatic full backups with transactional rollback.
- Kept advanced rename, bulk removal, AMS repair, and legacy package import available through Maintenance.
- Retained separate startup notices for stable BFI updates, updates to downloaded filament libraries, and newly published manufacturers. Check for updates checks both feeds; existing downloads and notification history are reused.
- Kept the stable release tag and Windows ZIP format compatible with existing BFI updaters. Downloads still require a user action and do not overwrite tuned profiles.
- Added an optional isolated test copy and regression checks for multi-manufacturer installation, preserved tuning, stale reviews, rollback, and update notifications.

- Fixed compatibility with Bambu Studio 2.9.1 catalogs containing repeated JSON settings (including PC/PVA AMS drying times). All Bambu JSON readers now use the last property value consistently, restoring imports, removals, settings resolution, and AMS ID audits without modifying upstream profiles or bypassing catalog validation.
- Added regression coverage for duplicate settings, the reported SUNLU import on an isolated copy of the installed catalog, editing/removal, and preservation of upstream files.
- Changed future BFI application revisions from MIT to the BFI Limited Use License 1.1, permitting ordinary use of official builds while reserving modification, resale, and redistribution rights.
- Dedicated BFI-authored filament library data and the documented `.bflib` package format to public use under CC0 1.0 Universal, including modification, redistribution, and commercial use.
- Added an explicit license history and third-party provenance notice. Versions v0.4.15 and earlier retain their original MIT license.

## 0.4.15 - 2026-09-02

- Redesigned Report Bug as a compact, centered form with clearer hierarchy and a prominent Create Report action.
- Fixed the report window's light and dark theme surfaces so labels, fields, and supporting text always retain readable contrast.
- Placed expected and actual behavior side by side and condensed diagnostics and privacy details to eliminate unnecessary scrolling and dead space.
- Added light and dark visual regression renders for the report window.

## 0.4.14 - 2026-09-02

- Added H2C discovery and corrected shared H-series identifier handling for H2C, H2D, H2D Pro, and H2S.
- Added guarded discovery for one-to-one matches between otherwise unknown registered devices and enabled Bambu machine presets; inferred targets are labeled and left unchecked for review.
- Added persistent 14-day activity and error logs plus global UI and background exception capture.
- Added a native Report Bug dialog that creates a sanitized diagnostics ZIP, copies a ready-to-paste report, opens GitHub, and selects the ZIP for attachment.
- Redacts usernames, local user paths, IP addresses, printer serial numbers, access codes, and common secret fields without including Bambu Studio configuration files.
- Added regression coverage for the reported P1S, A1, and H2C setup, every current H-series model, diagnostic contents, privacy redaction, and the report window.

## 0.4.13 - 2026-08-30

- Replaced UI-thread-only Bambu Studio polling with a resilient background process monitor.
- Automatically unlocks BFI and refreshes printer records, current libraries, duplicate state, and settings after the last Bambu Studio process exits.
- Added regression coverage for both Bambu Studio opening and closing transitions.

## 0.4.12 - 2026-08-29

- Added Select All and Deselect All commands directly above the loaded filament package table while retaining the matching controls in Import Options.

## 0.4.11 - 2026-08-29

- Added explicit Select All Filaments and Deselect All Filaments commands to package review.
- Added independently downloadable TINMORRY, ELEGOO, Creality, Atomic Filament, colorFabb, Proto-pasta, Siraya Tech, and HATCHBOX libraries.
- Audited the existing Prusament package and corrected TPU 95A bed temperatures from its current official material page.
- Expanded the online catalog from nine manufacturers and 243 products to 17 manufacturers and 423 product families.
- Added sibling manufacturer catalog support and per-package versions so new libraries do not trigger false updates for every installed vendor.

## 0.4.10 - 2026-08-29

- Made migration from older bundled manufacturer folders a true one-time operation so a deliberately removed managed package cannot return on a later startup.

## 0.4.9 - 2026-08-29

- Added silent startup checks with in-app notifications for BFI releases, installed-library updates, and newly published filament libraries.
- Replaced the all-or-nothing library updater with a searchable manufacturer chooser that distinguishes Available, Installed, New Library, and Updates Available states.
- Limited update notifications to manufacturer libraries already downloaded by the user while keeping every optional library visible in the chooser.
- Removed manufacturer packages from application release bundles; selected packages now download independently into the managed Local AppData library folder.
- Added one-time migration for package files left beside older portable BFI versions.

## 0.4.8 - 2026-08-29

- Moved active manufacturer packages to one managed Local AppData folder shared by every portable BFI copy.
- Seeded the managed folder once from bundled release packages and opened package selection there by default.
- Prevented application location, including Downloads, from creating competing manufacturer library locations.

## 0.4.7 - 2026-08-29

- Added a separate Update libraries action that checks manufacturer packages independently from the BFI application version.
- Added a lightweight GitHub catalog index with per-package versions, profile counts, and SHA-256 hashes.
- Added validated, atomic library downloads with rollback and clear separation between updating package files and importing them into Bambu Studio.
- Added isolated regression coverage for detecting, installing, and rechecking manufacturer library updates.

## 0.4.6 - 2026-08-29

- Made the inactive-mirror repair action select the Device/AMS destination before calculating active catalog gaps.

## 0.4.5 - 2026-08-29

- Fixed P1S AMS visibility by generating P1-family profiles for both P1S and P1P live-device identities while retaining the selected printer target.
- Eliminated blank filament menu entries by giving products that exactly matched their vendor group an explicit `Basic` product name and migrating matching child aliases.
- Normalized SUNLU vendor groups, including removal of a leaked `SUNLU ABS TEST` value from the packaged catalog.
- Changed the inactive-mirror warning into a repair action that loads the affected manufacturer package with active catalog gaps selected.
- Added package-wide visible-alias and P1 runtime compatibility regression coverage.

## 0.4.4 - 2026-08-29

- Fixed target discovery so locally registered printer records take precedence over unrelated or stale enabled machine presets.
- Added a clearly labeled enabled-preset fallback for setups without recognizable local device records.
- Added continuous Bambu Studio process monitoring, immediate workspace locking, and automatic refresh after Studio closes.
- Fixed active-catalog gap detection so Program Files-only mirrors no longer hide missing Device/AMS profiles.
- Added a warning when bundled manufacturer profiles remain only in an inactive install mirror after a catalog refresh.
- Added regression coverage for Bambu system-preset refreshes removing active manufacturer profiles while leaving inactive mirrors behind.

## 0.4.3 - 2026-08-29

- Fixed SUNLU Marble PLA imports that could leave Bambu's unselected printer profiles pointing at a renamed base preset.
- Added complete proposed-catalog validation, dependent inheritance migration, post-write validation, and automatic rollback.
- Corrected the SUNLU Marble preset name to match Bambu Studio's existing system catalog while retaining its established file path.
- Added a Check for updates button with confirmed download, in-place installation, and automatic restart from GitHub Releases.
- Clarified that machine targets come from local Bambu Studio preset files and are not connected printers or account devices.
- Added regression coverage for fresh alias collisions and repair of catalogs affected by 0.4.2.

## 0.4.2 - 2026-08-24

- Fixed AMS-to-project synchronization for manufacturer IDs longer than the printer's eight-character limit.
- Added globally unique AMS ID generation and package normalization.
- Added a backed-up Repair AMS IDs action for roaming and Program Files catalog copies.
- Added regression coverage for P1S synchronization and PA6 ID collisions.

## 0.4.1 - 2026-08-24

- Moved package selection into the Import Package tab and renamed it to Import Filament Package.
- Added visible version and By Zataralee attribution.
- Added public repository documentation, issue templates, and release automation.

## 0.4.0 - 2026-08-24

- Added printer-neutral manufacturer packages and dynamic printer discovery.
- Added nine manufacturer libraries with 243 filament product families.
- Added compatible-printer-aware duplicate and gap detection.
- Added persistent dark mode.
- Added full-library backup and restore.
- Hardened edit and removal integrity checks across catalog subfolders.
