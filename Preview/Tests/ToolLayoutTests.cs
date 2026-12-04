using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BambuFilamentImporter.Models;
using BambuFilamentImporter.Services;
using BambuFilamentImporter.Workspace;

internal static class ToolLayoutTests
{
    public static void Run(WorkspaceWindow window, WorkspaceContext workspace, string repo, string folder, bool dark)
    {
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(window.Dispatcher));
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        typeof(WorkspaceWindow).GetField("_ready", flags)!.SetValue(window, true);
        var current = new BambuLibraryScanner(workspace.Paths).LoadCurrentFilaments();
        typeof(WorkspaceWindow).GetField("_current", flags)!.SetValue(window, current);
        var tabs = (TabControl)window.FindName("Navigation");
        tabs.SelectedIndex = 1;
        var tree = (TreeView)window.FindName("LibraryTree");
        var nodes = FilamentTree.Library(FilamentTree.Products(current));
        foreach (var node in FilamentTree.Flatten(nodes)) node.IsExpanded = true;
        tree.ItemsSource = nodes; window.UpdateLayout();
        foreach (var kind in new[] { FilamentStorageKind.SystemCatalog, FilamentStorageKind.UserPreset })
        {
            var leaf = FilamentTree.Flatten(nodes).First(n => n.LibraryProduct?.StorageKind == kind);
            leaf.IsTreeSelected = true; window.UpdateLayout();
            Check(((Button)window.FindName("DeleteSelectionButton")).IsEnabled && ((ComboBox)window.FindName("ProfilePicker")).SelectedIndex == -1,
                $"{kind} can be deleted directly without selecting a printer profile");
        }
        Save(window, Path.Combine(folder, dark ? "library-dark.png" : "library-light.png"));
        var before = Application.Current.Windows.Count;
        Invoke("ShowLibraryTools_Click"); window.UpdateLayout();
        Check(((FrameworkElement)window.FindName("AdvancedLibraryPanel")).IsVisible && !((FrameworkElement)window.FindName("LibraryMainPanel")).IsVisible
            && tabs.SelectedIndex == 1 && Application.Current.Windows.Count == before, "advanced library tools stay in My Library in the same window");
        ((ComboBox)window.FindName("AdvancedProfilePicker")).SelectedIndex = 0; window.UpdateLayout();
        Check(((Button)window.FindName("RenameProfileButton")).IsEnabled && ((Button)window.FindName("AdvancedRemoveProfileButton")).IsEnabled,
            "advanced library profile selection enables rename and delete in place");
        var attributePicker = (ComboBox)window.FindName("FilamentAttributePicker");
        attributePicker.SelectedItem = attributePicker.Items.Cast<FilamentEditChoice>().First(c => c.Profile.ProductName.Contains("SUNLU High Speed Matte PETG") && c.Profile.StorageKind == FilamentStorageKind.SystemCatalog);
        ((TextBox)window.FindName("FilamentAttributeSearch")).Text = "nozzle temperature"; window.UpdateLayout();
        var attributes = (DataGrid)window.FindName("FilamentAttributesGrid");
        Check(attributes.Items.Count > 0 && attributes.Columns[0].ActualWidth >= 350 && Application.Current.Windows.Count == before,
            "filament attributes are searchable and readable inside the existing advanced library page");
        var values = (System.Collections.ObjectModel.ObservableCollection<ProfileSettingEntry>)typeof(WorkspaceWindow).GetField("_filamentAttributes", flags)!.GetValue(window)!;
        var value = values.First(s => s.Key == "nozzle_temperature_range_low"); value.Value = dark ? "247" : "246";
        Check(((Button)window.FindName("SaveFilamentAttributesButton")).IsEnabled && !((Button)window.FindName("InstallFilamentAttributesButton")).IsEnabled,
            "unsaved filament attributes enable Save to BFI and prevent installation");
        var guardedAttributes = window.RunMonitorCheckAsync(new BackgroundLibraryMonitor(workspace) { Enabled = true }).GetAwaiter().GetResult();
        Check(guardedAttributes!.Message.Contains("Waiting for your BFI"), "background recovery waits for unsaved whole-filament attributes");
        var fingerprintBeforeSave = WorkspaceContext.Fingerprint(workspace.Paths);
        Invoke("SaveFilamentAttributes_Click");
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while ((bool)typeof(WorkspaceWindow).GetField("_busy", flags)!.GetValue(window)!)
        {
            if (DateTime.UtcNow > deadline) throw new Exception("Timed out saving filament attributes");
            window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
            Thread.Sleep(10);
        }
        Check(WorkspaceContext.Fingerprint(workspace.Paths) == fingerprintBeforeSave
            && ((FrameworkElement)window.FindName("FilamentAttributeReview")).Visibility == Visibility.Visible
            && ((Button)window.FindName("InstallFilamentAttributesButton")).IsEnabled,
            "Save to BFI backs up edits and presents an explicit install step without changing Studio");
        Check(((TextBlock)window.FindName("AdvancedSelectionText")).Text.Contains("SUNLU"), "attribute selection keeps other advanced tools on the same filament");
        window.UpdateLayout();
        Save(window, Path.Combine(folder, dark ? "library-tools-dark.png" : "library-tools-light.png"));
        Directory.CreateDirectory(workspace.LibraryFolder);
        Invoke("InstallFilamentAttributes_Click");
        deadline = DateTime.UtcNow.AddSeconds(15);
        while ((bool)typeof(WorkspaceWindow).GetField("_busy", flags)!.GetValue(window)!)
        {
            if (DateTime.UtcNow > deadline) throw new Exception("Timed out installing filament attributes");
            window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
            Thread.Sleep(10);
        }
        var savedProfile = current.First(p => p.ProductName.Contains("SUNLU High Speed Matte PETG") && p.StorageKind == FilamentStorageKind.SystemCatalog);
        Check(!new FilamentCustomizationStore(workspace).Read(savedProfile).Pending && Application.Current.Windows.Count == before,
            "explicit install completes and refreshes the current workspace without opening a new window");

        Invoke("HideLibraryTools_Click");
        var package = PackageReader.Load(Path.Combine(repo,"packages","manufacturers","Overture.bflib"));
        typeof(WorkspaceWindow).GetMethod("LoadAdvancedPackage", flags)!.Invoke(window, [package]);
        window.UpdateLayout();
        Check(((FrameworkElement)window.FindName("AdvancedImportPanel")).IsVisible && tabs.SelectedIndex == 0
            && Application.Current.Windows.Count == before, "advanced package editing stays in Add Filaments in the same window");
        Save(window, Path.Combine(folder, dark ? "import-tools-dark.png" : "import-tools-light.png"));
        Invoke("HideImportTools_Click");
        Check(((FrameworkElement)window.FindName("BrowsePanel")).IsVisible && !((FrameworkElement)window.FindName("AdvancedImportPanel")).IsVisible, "back returns to the compact filament browser");
        tabs.SelectedIndex = 2; window.UpdateLayout();
        Check(((CheckBox)window.FindName("BackgroundMonitorCheck")).IsChecked != true
            && ((CheckBox)window.FindName("MonitorStartupCheck")).IsChecked != true,
            "background protection and Windows startup remain opt-in in Maintenance");
        Check(((Button)window.FindName("MonitorCheckNowButton")).IsVisible, "background protection controls are in the current Maintenance page");
        using (var tray = new MonitorTrayController(window, () => { }, () => { }))
        {
            var icon = (System.Windows.Forms.NotifyIcon)typeof(MonitorTrayController).GetField("_icon", flags)!.GetValue(tray)!;
            Check(icon.Visible && icon.Icon is not null && icon.ContextMenuStrip!.Items.Count == 5, "tray icon uses the BFI icon and exposes open, pause, check, and exit");
            ((System.Windows.Forms.ToolStripMenuItem)icon.ContextMenuStrip!.Items[1]).PerformClick();
            Check(((TextBlock)window.FindName("BackgroundMonitorStatus")).Text.Contains("paused"), "tray pause updates the Maintenance status");
            ((System.Windows.Forms.ToolStripMenuItem)icon.ContextMenuStrip!.Items[1]).PerformClick();
            Check(((TextBlock)window.FindName("BackgroundMonitorStatus")).Text.Contains("resumed"), "tray resume updates the Maintenance status");
            var app = (BambuFilamentImporter.App)Application.Current;
            typeof(BambuFilamentImporter.App).GetField("_tray", flags)!.SetValue(app, tray);
            typeof(BambuFilamentImporter.App).GetField("_workspaceWindow", flags)!.SetValue(app, window);
            try
            {
                var count = app.Windows.Count;
                window.Close();
                Check(!window.IsVisible && app.Windows.Count == count, "closing BFI with monitoring enabled hides the existing window");
                typeof(BambuFilamentImporter.App).GetMethod("OpenWorkspace", flags)!.Invoke(app, null);
                Check(window.IsVisible && app.Windows.Count == count, "reopening from the tray reuses the same workspace");
            }
            finally
            {
                typeof(BambuFilamentImporter.App).GetField("_tray", flags)!.SetValue(app, null);
                typeof(BambuFilamentImporter.App).GetField("_workspaceWindow", flags)!.SetValue(app, null);
            }

        }
        window.SetMonitorStatus("Background monitoring is off.");
        typeof(WorkspaceWindow).GetField("_busy", flags)!.SetValue(window, true);
        var guarded = window.RunMonitorCheckAsync(new BackgroundLibraryMonitor(workspace) { Enabled = true }).GetAwaiter().GetResult();
        Check(guarded!.Message.Contains("Waiting for your BFI"), "workspace operation prevents concurrent background recovery");
        typeof(WorkspaceWindow).GetField("_busy", flags)!.SetValue(window, false);
        var settings = (System.Collections.ObjectModel.ObservableCollection<ProfileSettingEntry>)typeof(WorkspaceWindow).GetField("_settings", flags)!.GetValue(window)!;
        var edit = new ProfileSettingEntry { OriginalValue = "200", Value = "210" };
        settings.Add(edit);
        guarded = window.RunMonitorCheckAsync(new BackgroundLibraryMonitor(workspace) { Enabled = true }).GetAwaiter().GetResult();
        Check(guarded!.Message.Contains("Waiting for your BFI"), "unsaved profile edits defer background recovery");
        settings.Remove(edit);

        Save(window, Path.Combine(folder, dark ? "monitor-dark.png" : "monitor-light.png"));
        tabs.SelectedIndex = 0; window.UpdateLayout();
        void Invoke(string method) => typeof(WorkspaceWindow).GetMethod(method, flags)!.Invoke(window, [window, new RoutedEventArgs()]);
    }
    private static void Save(Window window, string path)
    {
        var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(window); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path); encoder.Save(stream);
    }
    private static void Check(bool condition, string name) { if (!condition) throw new Exception("FAIL " + name); Console.WriteLine("PASS " + name); }
}
