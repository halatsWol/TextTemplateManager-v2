using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using TextTemplateManager.Data;
using TextTemplateManager.Helpers;
using TextTemplateManager.Models;

namespace TextTemplateManager
{
    /// <summary>Lists the sync sources and persists changes to sync.ttmsettings.</summary>
    public sealed partial class SyncSettingsPage : Page
    {
        /// <summary>What MainPage passes on navigation: the store and the window that owns the file pickers.</summary>
        public sealed record Parameters(DataNode Store, IntPtr Hwnd);

        private DataNode _store = null!;   // set in OnNavigatedTo
        private SyncSettings _sync = new();
        private IntPtr _hwnd;
        private bool _loading;

        // The rows' prefix boxes come and go with the list's containers; the loaded ones get the new placeholder on a switch.
        private readonly HashSet<TextBox> _prefixBoxes = new();

        public SyncSettingsPage()
        {
            this.InitializeComponent();
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            var parameters = (Parameters)e.Parameter;
            _store = parameters.Store;
            _hwnd = parameters.Hwnd;

            _sync = _store.CurrentSyncSettings;   // separator already valid: the store migrates it on load

            _loading = true;
            SeparatorBox.SelectedIndex = _sync.Separator switch { "." => 1, "" => 2, _ => 0 };
            SuffixSwitch.IsOn = _sync.PrefixAsSuffix;
            _loading = false;
            ReserveSeparatorLabelWidth();
            SizePasteModeColumn();
            _activeWidth = SizeCheckColumn(ActiveColumn);
            _saveWidth = SizeCheckColumn(SaveColumn);
            ApplyPositionTexts();

            SourceList.ItemsSource = _sync.Sources;
            foreach (var s in _sync.Sources) Subscribe(s);
            _sync.Sources.CollectionChanged += Sources_CollectionChanged;
            UpdateMoveAffordances();

            base.OnNavigatedTo(e);
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            _sync.Sources.CollectionChanged -= Sources_CollectionChanged;
            foreach (var s in _sync.Sources) Unsubscribe(s);
            _ = SaveAsync();
            base.OnNavigatedFrom(e);
        }

        private void SyncHelpButton_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e) => SyncHelpTip.IsOpen = true;

        // ---- Persistence ----
        private System.Threading.Tasks.Task SaveAsync() => _store.SaveSyncSettingsAsync();

        private void Subscribe(SyncSource s) => s.PropertyChanged += Source_PropertyChanged;
        private void Unsubscribe(SyncSource s) => s.PropertyChanged -= Source_PropertyChanged;

        private async void Source_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            // Computed/transient props: reflect in the UI but never persist or reconcile.
            if (e.PropertyName is nameof(SyncSource.IsFileMissing)
                or nameof(SyncSource.CanMoveUp) or nameof(SyncSource.CanMoveDown)) return;
            await SaveAsync();

            switch (e.PropertyName)
            {
                case nameof(SyncSource.IsActive):   // load/drop the folder
                case nameof(SyncSource.Path):       // re-link to a different file
                    await _store.ReapplySyncAsync();
                    break;
                case nameof(SyncSource.Name):       // just rename the folder live
                    if (sender is SyncSource s) UpdateFolderTitle(s);
                    break;
                    // AllowSave (write-through checks it live), ShortcutPrefix and DefaultPasteMode need no reconcile.
            }
        }

        private void UpdateFolderTitle(SyncSource s)
        {
            if (_store.LocalItems.FirstOrDefault(c => c.Id == s.Id) is BaseItem folder)
                folder.Title = s.Name;
        }

        private async void Sources_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.OldItems != null) foreach (SyncSource s in e.OldItems) Unsubscribe(s);
            if (e.NewItems != null) foreach (SyncSource s in e.NewItems) Subscribe(s);
            UpdateMoveAffordances();
            await SaveAsync();
            if (e.Action != NotifyCollectionChangedAction.Move)
                await _store.ReapplySyncAsync();   // add / remove -> refresh tree (Move handled by buttons)
        }

        private async void Separator_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            _sync.Separator = SeparatorBox.SelectedIndex switch { 1 => ".", 2 => "", _ => "-" };
            await SaveAsync();
        }

        private async void SuffixSwitch_Toggled(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            if (_loading) return;
            _sync.PrefixAsSuffix = SuffixSwitch.IsOn;
            ApplyPositionTexts();
            await SaveAsync();
        }

        private void PrefixBox_Loaded(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            var box = (TextBox)sender;
            _prefixBoxes.Add(box);
            box.PlaceholderText = PrefixPlaceholder;
        }

        private void PrefixBox_Unloaded(object sender, Microsoft.UI.Xaml.RoutedEventArgs e) => _prefixBoxes.Remove((TextBox)sender);

        private string PrefixPlaceholder => _sync.PrefixAsSuffix ? Loc.Get("Sync_SuffixPlaceholder") : Loc.Get("Sync_PrefixPlaceholder");

        // The label column is sized to its text, so without this the boxes on the right shift when the
        // switch swaps the prefix and suffix wording.
        private void ReserveSeparatorLabelWidth()
        {
            double width = 0;
            foreach (string text in new[] { Loc.Get("Sync_PrefixSeparator"), Loc.Get("Sync_SuffixSeparator") })
            {
                var probe = new TextBlock { Text = text, FontFamily = SeparatorLabel.FontFamily, FontSize = SeparatorLabel.FontSize };
                probe.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
                width = Math.Max(width, probe.DesiredSize.Width);
            }
            SeparatorLabel.MinWidth = Math.Ceiling(width);
        }

        private void ApplyPositionTexts()
        {
            bool suffix = _sync.PrefixAsSuffix;
            string separator = suffix ? Loc.Get("Sync_SuffixSeparator") : Loc.Get("Sync_PrefixSeparator");
            SeparatorLabel.Text = separator;
            AutomationProperties.SetName(SeparatorBox, separator);
            PrefixColumn.Text = suffix ? Loc.Get("Sync_SuffixColumn") : Loc.Get("Sync_PrefixColumn");
            foreach (var box in _prefixBoxes) box.PlaceholderText = PrefixPlaceholder;
        }

        // The longest option decides the box width (it varies by language); every row and the header use it,
        // so the Auto columns line up and the File column gets the rest.
        private const double ComboChromeWidth = 52;   // left padding, drop-down glyph area, border
        private double _pasteModeBoxWidth;

        private void SizePasteModeColumn()
        {
            double width = 0;
            foreach (string text in PasteModeOptions())
            {
                var probe = new TextBlock { Text = text };
                probe.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
                width = Math.Max(width, probe.DesiredSize.Width);
            }
            _pasteModeBoxWidth = Math.Ceiling(width + ComboChromeWidth);
            PasteModeColumn.Width = _pasteModeBoxWidth;
        }

        // Active and Save are as wide as their header ("Speichern", "Enregistrer" are wider than the box).
        private const double CheckGlyphWidth = 20;
        private const double CheckColumnGap = 6;
        private double _activeWidth, _saveWidth;

        private static double SizeCheckColumn(TextBlock header)
        {
            var probe = new TextBlock { Text = header.Text, FontFamily = header.FontFamily, FontSize = header.FontSize };
            probe.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            double width = Math.Ceiling(Math.Max(probe.DesiredSize.Width, CheckGlyphWidth) + CheckColumnGap);
            header.Width = width;
            return width;
        }

        private void ActiveBox_Loaded(object sender, Microsoft.UI.Xaml.RoutedEventArgs e) => ((CheckBox)sender).Width = _activeWidth;
        private void SaveBox_Loaded(object sender, Microsoft.UI.Xaml.RoutedEventArgs e) => ((CheckBox)sender).Width = _saveWidth;

        private static System.Collections.Generic.IEnumerable<string> PasteModeOptions()
        {
            yield return Loc.Get("Sync_PasteModeAppDefault");
            foreach (var mode in PasteModeLabel.DisplayOrder) yield return PasteModeLabel.For(mode);
        }

        // A row's paste-mode box: index 0 is "App default" (null), then the modes in display order. Filled when the
        // row gets its source (rows are recycled), without that write counting as a choice.
        private bool _fillingPasteMode;

        private void PasteModeBox_DataContextChanged(Microsoft.UI.Xaml.FrameworkElement sender, Microsoft.UI.Xaml.DataContextChangedEventArgs args)
        {
            if (sender is not ComboBox box || args.NewValue is not SyncSource source) return;
            _fillingPasteMode = true;
            box.Width = _pasteModeBoxWidth;
            if (box.Items.Count == 0)
                foreach (string option in PasteModeOptions()) box.Items.Add(option);
            box.SelectedIndex = source.DefaultPasteMode is { } chosen ? Array.IndexOf(PasteModeLabel.DisplayOrder, chosen) + 1 : 0;
            _fillingPasteMode = false;
        }

        private void PasteModeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_fillingPasteMode || sender is not ComboBox { DataContext: SyncSource source } box || box.SelectedIndex < 0) return;
            source.DefaultPasteMode = box.SelectedIndex == 0 ? null : PasteModeLabel.DisplayOrder[box.SelectedIndex - 1];
        }

        // Prefixes are always uppercase (matches how the multi-key buffer is shown). The x:Bind
        // carries the uppercased text into ShortcutPrefix.
        private void Prefix_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_loading || sender is not TextBox tb) return;
            string upper = tb.Text.ToUpperInvariant();
            if (tb.Text == upper) return;
            int caret = tb.SelectionStart;
            tb.Text = upper;                                    // re-enters, but now equal -> no loop
            tb.SelectionStart = Math.Min(caret, tb.Text.Length);
        }

        // ---- Add / create ----
        private async void AddExisting_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            if (await DataFilePicker.PickToOpenAsync(_hwnd) is not { } path) return;
            AddSource(path);
        }

        private async void CreateNew_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            if (await DataFilePicker.PickToSaveAsync(_hwnd, Loc.Get("Sync_NewFileName")) is not { } path) return;

            // Write an empty, valid sync file (a serialized root Folder).
            await _store.Storage.SaveAsync(path, new Folder { Id = Guid.Empty, Title = "Root" });
            AddSource(path);
        }

        private void AddSource(string path) => _sync.Sources.Add(new SyncSource
        {
            Name = System.IO.Path.GetFileNameWithoutExtension(path),
            Path = path,
            IsActive = true,
            AllowSave = false,
        });

        // ---- Per-row actions ----
        // Menu items in a flyout don't reliably get the row's DataContext, so they carry the source in Tag.
        private static SyncSource? Source(object sender) => sender switch
        {
            MenuFlyoutItem { Tag: SyncSource tagged } => tagged,
            Microsoft.UI.Xaml.FrameworkElement element => element.DataContext as SyncSource,
            _ => null,
        };

        private async void Relink_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            if (Source(sender) is not SyncSource s) return;

            if (await DataFilePicker.PickToOpenAsync(_hwnd) is not { } path) return;
            s.Path = path; // raises IsFileMissing + persists via Source_PropertyChanged
        }

        // Writes the folder's cached copy back out: where the file was if that folder still exists, else
        // wherever the user picks.
        private async void Recreate_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            if (Source(sender) is not SyncSource s) return;

            string? path = s.Path;
            string? folder = string.IsNullOrWhiteSpace(path) ? null : System.IO.Path.GetDirectoryName(path);
            if (folder == null || !System.IO.Directory.Exists(folder))
            {
                string name = string.IsNullOrWhiteSpace(path) ? s.Name : System.IO.Path.GetFileNameWithoutExtension(path);
                path = await DataFilePicker.PickToSaveAsync(_hwnd, name);
                if (path == null) return;
            }

            if (!await _store.RecreateSyncFileAsync(s, path))
            {
                await new ContentDialog
                {
                    XamlRoot = XamlRoot,
                    Title = Loc.Get("Sync_RecreateFailedTitle"),
                    Content = s.IsActive
                        ? Loc.Format("Sync_RecreateFailedWrite", path)
                        : Loc.Get("Sync_RecreateFailedInactive"),
                    CloseButtonText = Loc.Get("Common_OkButton"),
                }.ShowAsync();
            }
        }

        private async void MoveUp_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            if (Source(sender) is not SyncSource s) return;
            int i = _sync.Sources.IndexOf(s);
            if (i > 0) { _sync.Sources.Move(i, i - 1); await ReapplyAsync(); }
        }

        private async void MoveDown_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            if (Source(sender) is not SyncSource s) return;
            int i = _sync.Sources.IndexOf(s);
            if (i >= 0 && i < _sync.Sources.Count - 1) { _sync.Sources.Move(i, i + 1); await ReapplyAsync(); }
        }

        // Grey out ↑ on the first row and ↓ on the last so priority can't be nudged past the ends.
        private void UpdateMoveAffordances()
        {
            var sources = _sync.Sources;
            for (int i = 0; i < sources.Count; i++)
            {
                sources[i].CanMoveUp = i > 0;
                sources[i].CanMoveDown = i < sources.Count - 1;
            }
        }

        private async Task ReapplyAsync()
        {
            await SaveAsync();
            await _store.ReapplySyncAsync();
        }

        private void Remove_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            if (Source(sender) is SyncSource s) _sync.Sources.Remove(s);
        }
    }
}
