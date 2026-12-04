using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using BambuFilamentImporter.Models;
using BambuFilamentImporter.Services;

namespace BambuFilamentImporter.Workspace;

public sealed record FilamentEditChoice(CurrentFilamentEntry Profile, int Count)
{
    public string Label => Profile.ProductName + " · " + (Profile.StorageKind == FilamentStorageKind.SystemCatalog ? "System Library" : "Custom Library") + $" · {Count} profiles";
}
public partial class WorkspaceWindow
{
    private readonly ObservableCollection<ProfileSettingEntry> _filamentAttributes = [];
    private CurrentFilamentEntry? _filamentEditProfile;
    private string _filamentRevision = "", _filamentReviewFingerprint = "";
    private bool _selectingFilament;
    private bool HasUnsavedFilamentAttributes => _filamentAttributes.Any(s => s.IsModified);
    private void PopulateFilamentEditor()
    {
        if (HasUnsavedFilamentAttributes) return;
        var key = _chosenProduct?.Profiles.FirstOrDefault() ?? _filamentEditProfile;
        _selectingFilament = true;
        var choices = _current.Where(p => p.CanEdit && !p.Name.StartsWith("fdm_", StringComparison.OrdinalIgnoreCase))
            .GroupBy(FilamentCustomizationStore.Key).Select(g => new FilamentEditChoice(g.OrderBy(p => p.IsBaseProfile).ThenBy(p => p.Name).First(), g.Count()))
            .OrderBy(p => p.Label).ToList();
        FilamentAttributePicker.ItemsSource = choices;
        FilamentAttributePicker.SelectedItem = key is null ? null : choices.FirstOrDefault(c => FilamentCustomizationStore.Key(c.Profile) == FilamentCustomizationStore.Key(key));
        _selectingFilament = false;
        LoadFilamentAttributes((FilamentAttributePicker.SelectedItem as FilamentEditChoice)?.Profile);
    }
    private void LoadFilamentAttributes(CurrentFilamentEntry? profile)
    {
        _filamentEditProfile = profile; _filamentAttributes.Clear(); FilamentAttributeReview.Visibility = Visibility.Collapsed;
        FilamentAttributesGrid.ItemsSource = _filamentAttributes;
        if (profile is null) { FilamentAttributeStatus.Text = "Choose an installed filament to edit its attributes across printers."; UpdateControls(); return; }
        if (LibraryTree.ItemsSource is IEnumerable<FilamentTreeNode> roots)
        {
            var node = FilamentTree.Flatten(roots).FirstOrDefault(n => n.LibraryProduct?.Profiles.Any(p => FilamentCustomizationStore.Key(p) == FilamentCustomizationStore.Key(profile)) == true);
            if (node is not null)
            {
                node.IsTreeSelected = true;
                AdvancedSelectionText.Text = "Selected: " + node.Name + " · " + node.LibraryProduct!.StorageLabel;
                AdvancedProfileName.Text = _editing?.Name ?? ""; AdvancedProfileBrand.Text = _editing?.VendorGroup ?? "";
                AdvancedBrandName.Text = profile.VendorGroup;
            }
        }
        var store = new FilamentCustomizationStore(_workspace);
        var record = store.Read(profile); _filamentRevision = record.Revision;
        foreach (var setting in store.Load(profile))
        {
            setting.PropertyChanged += (_, _) => { FilamentAttributeReview.Visibility = Visibility.Collapsed; UpdateControls(); };
            _filamentAttributes.Add(setting);
        }
        var view = CollectionViewSource.GetDefaultView(_filamentAttributes);
        view.Filter = value => value is ProfileSettingEntry setting && (setting.DisplayName + " " + setting.Key + " " + setting.Category).Contains(FilamentAttributeSearch.Text, StringComparison.OrdinalIgnoreCase);
        FilamentAttributeStatus.Text = $"{profile.ProductName} · {store.Targets(profile).Count} profiles in " + (profile.StorageKind == FilamentStorageKind.SystemCatalog ? "System Library" : "Custom Library")
            + ". Only attributes you change are shared across printers. Other printer-specific settings are kept."
            + (record.Saved.Count > 0 ? $"\n{record.Saved.Count} attributes saved in BFI · " + (record.Pending ? "Awaiting installation." : "Installed edits also follow future BFI imports.") : "");
        if (record.Saved.Count > 0) ShowFilamentAttributeReview(record);
        UpdateControls();
    }
    private void FilamentAttributeSelection_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_selectingFilament) return;
        var previous = _filamentEditProfile;
        if (!CanLeaveEditor())
        {
            _selectingFilament = true;
            FilamentAttributePicker.SelectedItem = FilamentAttributePicker.Items.Cast<FilamentEditChoice>().FirstOrDefault(c => c.Profile == previous);
            _selectingFilament = false; return;
        }
        try { LoadFilamentAttributes((FilamentAttributePicker.SelectedItem as FilamentEditChoice)?.Profile); }
        catch (Exception ex) { Log(ex.Message); MessageBox.Show(this, ex.Message, "Filament attributes"); }
    }
    private bool DiscardFilamentAttributeChanges()
    {
        if (!HasUnsavedFilamentAttributes) return true;
        if (MessageBox.Show(this, "Discard the attribute changes you have not saved to BFI? Saved revisions are kept.", "Unsaved filament attributes", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return false;
        foreach (var setting in _filamentAttributes) setting.Value = setting.OriginalValue;
        return true;
    }
    private void FilamentAttributeSearch_Changed(object sender, TextChangedEventArgs e)
        => CollectionViewSource.GetDefaultView(_filamentAttributes)?.Refresh();
    private async void SaveFilamentAttributes_Click(object sender, RoutedEventArgs e)
    {
        FilamentAttributesGrid.CommitEdit(DataGridEditingUnit.Cell, true); FilamentAttributesGrid.CommitEdit(DataGridEditingUnit.Row, true);
        if (_filamentEditProfile is not { } profile) return;
        await RunAsync("Saving and backing up filament attributes in BFI…", async () => {
            var settings = _filamentAttributes.ToList(); var revision = _filamentRevision;
            await Task.Run(() => new FilamentCustomizationStore(_workspace).Save(profile, settings, revision));
            _plan = null; InvalidateAdvancedPlan(); LoadFilamentAttributes(profile);
            Dispatcher.BeginInvoke(() => FilamentAttributeReview.BringIntoView());
            Log("Saved and backed up in BFI. Review below to install into Bambu Studio, or leave it saved for later.");
        });
    }
    private void ShowFilamentAttributeReview(FilamentCustomization record)
    {
        if (_filamentEditProfile is null) return;
        var targets = new FilamentCustomizationStore(_workspace).Targets(_filamentEditProfile);
        _filamentReviewFingerprint = WorkspaceContext.Fingerprint(_workspace.Paths);
        FilamentAttributeReviewText.Text = $"Ready to install {record.Saved.Count} saved attributes into {targets.Count} profiles:\n"
            + string.Join("\n", targets.Select(t => t.Name))
            + "\n\nChanged attributes replace printer-specific values for this filament. A full Studio library backup is made before installation. Close Studio to install.";
        FilamentAttributeChanges.ItemsSource = record.Saved.Select(p => new { Attribute = _filamentAttributes.FirstOrDefault(s => s.Key == p.Key)?.DisplayName ?? p.Key, Value = JsonNode.Parse(p.Value) is JsonArray array ? string.Join(", ", array.Select(v => v?.ToString())) : JsonNode.Parse(p.Value)?.ToString() });
        FilamentAttributeReview.Visibility = Visibility.Visible;
    }
    private async void InstallFilamentAttributes_Click(object sender, RoutedEventArgs e)
    {
        if (_filamentEditProfile is not { } profile || HasUnsavedFilamentAttributes) return;
        var revision = _filamentRevision; var fingerprint = _filamentReviewFingerprint;
        await RunAsync("Backing up Studio and installing saved attributes…", async () => {
            var count = await Task.Run(() => new FilamentCustomizationStore(_workspace).Install(profile, revision, fingerprint));
            await ReloadAsync(); PopulateFilamentEditor(); LoadFilamentAttributes(profile);
            Log($"Installed saved attributes into {count} profiles. BFI revisions and Studio recovery backups are kept.");
        });
    }
    private void DiscardFilamentAttributes_Click(object sender, RoutedEventArgs e)
    { if (DiscardFilamentAttributeChanges()) LoadFilamentAttributes(_filamentEditProfile); }
    private void DeferFilamentAttributes_Click(object sender, RoutedEventArgs e) => FilamentAttributeReview.Visibility = Visibility.Collapsed;
    private void OpenFilamentEditBackups_Click(object sender, RoutedEventArgs e)
    {
        var folder = new FilamentCustomizationStore(_workspace).HistoryFolder; Directory.CreateDirectory(folder);
        Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
    }
}
