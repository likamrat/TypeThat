// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.WinUI;
using CommunityToolkit.WinUI.Controls;
using Microsoft.PowerToys.Settings.UI.Helpers;
using Microsoft.PowerToys.Settings.UI.Library;
using Microsoft.PowerToys.Settings.UI.Library.ViewModels.Commands;
using Microsoft.PowerToys.Settings.UI.ViewModels;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using TypeThat.Core;
using TypeThat.Windows;
using WinUIEx;

namespace Microsoft.PowerToys.Settings.UI.Views
{
    [SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "Settings window lifetime releases event subscriptions; preview cancellation is owned by its async operation.")]
    public sealed partial class TypeThatPage : NavigablePage, IRefreshablePage
    {
        private TypeThatViewModel ViewModel { get; }

        private readonly LibraryStore _store = new(Path.Combine(AppContext.BaseDirectory, "TypeThat.LocalData", "library.json"));
        private readonly PlaybackEngine _engine = new();
        private readonly HashSet<Guid> _expandedFolders = [];
        private TextLibrary _library = new();
        private Guid? _activeFolderId;
        private Guid? _editorFolderId;
        private bool _isDuplicateDraft;
        private TextFolder _folderDraft;
        private SavedText _baseline;
        private string _loadedContent;
        private Guid? _editingId;
        private string _sourceFileName;
        private CancellationTokenSource _preview;
        private int _previewGeneration;
        private bool _ready;
        private double _resizeStartHeight;
        private bool _refreshing;
        private bool _saving;
        private bool _confirmingDiscard;
        private bool _allowClose;
        private MainWindow _window;

        private SavedText[] Texts => _library.Texts;

        private bool IsSearching => !string.IsNullOrWhiteSpace(LibrarySearch.Text);

        private Guid? ActiveFolderId => IsSearching ? null : _activeFolderId;

        public TypeThatPage()
        {
            ViewModel = new TypeThatViewModel(
                SettingsRepository<GeneralSettings>.GetInstance(SettingsUtils.Default),
                SettingsRepository<TypeThatSettings>.GetInstance(SettingsUtils.Default),
                ShellPage.SendDefaultIPCMessage);
            DataContext = ViewModel;
            InitializeComponent();
            NavigationCacheMode = NavigationCacheMode.Required;
            PageControl.PrimaryLinks[0].Command = new ButtonClickCommand(OpenGuide);
            ViewModel.PropertyChanged += ViewModel_PropertyChanged;
        }

        public void RefreshEnabledState() => ViewModel.RefreshEnabledState();

        private void TypingLimitsGuide_Click(object sender, RoutedEventArgs e) => OpenGuide();

        private async void OpenGuide()
        {
            var guide = Path.Combine(AppContext.BaseDirectory, "Assets", "TypeThat", "Guide", "guide.html");
            string problem;
            if (!File.Exists(guide))
            {
                problem = GetString("GuideMissing");
            }
            else
            {
                try
                {
                    Process.Start(new ProcessStartInfo(guide) { UseShellExecute = true })?.Dispose();
                    return;
                }
                catch (Exception exception) when (exception is Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException)
                {
                    problem = $"{GetString("GuideFailed")} {exception.Message}";
                }
            }

            try
            {
                await new ContentDialog
                {
                    XamlRoot = XamlRoot,
                    Title = GetString("GuideTitle"),
                    Content = problem,
                    CloseButtonText = GetString("Close"),
                    DefaultButton = ContentDialogButton.Close,
                }.ShowAsync();
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                ShowError(exception);
            }
        }

        private void ViewModel_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(TypeThatViewModel.IsEnabled) && !ViewModel.IsEnabled)
            {
                StopPreview();
            }
        }

        private bool IsStacked => LibraryColumn.Width.IsStar;

        private void WorkspaceGrid_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            var stack = e.NewSize.Width < 760;
            if (stack == IsStacked)
            {
                return;
            }

            LibraryColumn.Width = stack ? new GridLength(1, GridUnitType.Star) : new GridLength(280);
            WorkspaceGrid.ColumnSpacing = stack ? 0 : 16;
            Grid.SetColumnSpan(LibraryPanel, stack ? 2 : 1);
            Grid.SetRow(EditorPanel, stack ? 1 : 0);
            Grid.SetColumn(EditorPanel, stack ? 0 : 1);
            Grid.SetColumnSpan(EditorPanel, stack ? 2 : 1);
            TextList.MaxHeight = stack ? 260 : double.PositiveInfinity;
            MatchLibraryHeight();
        }

        private void EditorPanel_SizeChanged(object sender, SizeChangedEventArgs e) => MatchLibraryHeight();

        private void MatchLibraryHeight() =>
            LibraryPanel.Height = IsStacked ? double.NaN : EditorPanel.ActualHeight;

        // ContentSizer ignores a drag or key step that would cross MinHeight/MaxHeight, which can stop short of a bound.
        // Clamping here lets the field reach its exact limits; the arrow keys are handled so they never scroll the page.
        private void ResizeHandle_ManipulationStarted(object sender, ManipulationStartedRoutedEventArgs e) =>
            _resizeStartHeight = ((ContentSizer)sender).TargetControl.ActualHeight;

        private void ResizeHandle_ManipulationDelta(object sender, ManipulationDeltaRoutedEventArgs e) =>
            SetClampedHeight(((ContentSizer)sender).TargetControl, _resizeStartHeight + Math.Truncate(e.Cumulative.Translation.Y));

        private void ResizeHandle_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            var sizer = (ContentSizer)sender;
            var step = e.Key switch
            {
                global::Windows.System.VirtualKey.Up => -sizer.KeyboardIncrement,
                global::Windows.System.VirtualKey.Down => sizer.KeyboardIncrement,
                _ => 0,
            };
            if (step != 0)
            {
                SetClampedHeight(sizer.TargetControl, sizer.TargetControl.ActualHeight + step);
                e.Handled = true;
            }
        }

        private static void SetClampedHeight(FrameworkElement target, double height) =>
            target.Height = Math.Clamp(height, target.MinHeight, target.MaxHeight);

        private string GetString(string key) => ResourceLoaderInstance.ResourceLoader.GetString("TypeThatLibrary_" + key);

        private void Report(string key, InfoBarSeverity severity = InfoBarSeverity.Informational)
        {
            StatusBar.Message = GetString(key);
            StatusBar.Severity = severity;
            StatusBar.IsOpen = true;
        }

        private static bool IsExpectedError(Exception exception) =>
            exception is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or
                ArgumentException or InvalidOperationException or Win32Exception or COMException;

        private void ShowError(Exception exception)
        {
            StatusBar.Severity = InfoBarSeverity.Error;
            StatusBar.Message = $"{GetString("OperationFailed")} {exception.Message}";
            StatusBar.IsOpen = true;
        }

        private async void Page_Loaded(object sender, RoutedEventArgs e)
        {
            ViewModel.OnPageLoaded();

            if (_window is null)
            {
                _window = App.GetSettingsWindow();
                _window.AppWindow.Closing += SettingsWindow_Closing;
                _window.Closed += SettingsWindow_Closed;
            }

            if (_ready)
            {
                return;
            }

            try
            {
                _library = await _store.LoadAsync();
                _ready = true;
                RefreshFolderOptions(editorFolderId: null);
                RefreshLibraryEntries();
                if (TextList.Items.OfType<TypeThatLibraryEntry>().FirstOrDefault(entry => entry.Text is not null) is TypeThatLibraryEntry first)
                {
                    SelectText(first.Text);
                    SetListSelection(first);
                }
                else
                {
                    BeginNewText();
                }
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                ShowError(exception);
            }

            SetEditingBusy(false);
        }

        private void Page_Unloaded(object sender, RoutedEventArgs e) => StopPreview();

        private void SettingsWindow_Closed(object sender, WindowEventArgs args)
        {
            StopPreview();
            ViewModel.PropertyChanged -= ViewModel_PropertyChanged;
            ViewModel.Dispose();
            _window.AppWindow.Closing -= SettingsWindow_Closing;
            _window.Closed -= SettingsWindow_Closed;
            _window = null;
        }

        private async void SettingsWindow_Closing(AppWindow sender, AppWindowClosingEventArgs args)
        {
            if (!_allowClose && (_saving || HasUnsavedChanges()))
            {
                args.Cancel = true;
                if (await ConfirmDiscardAsync())
                {
                    _allowClose = true;
                    _window.Close();
                }
            }
        }

        private void RefreshLibraryEntries(Guid? selectFolderId = null)
        {
            var draft = _isDuplicateDraft
                ? _baseline with
                {
                    Name = string.IsNullOrWhiteSpace(NameBox.Text) ? _baseline.Name : NameBox.Text,
                    FolderId = _editorFolderId,
                }
                : null;
            var (entries, emptyMessageKey) = TypeThatLibraryEntry.Browse(_library, _expandedFolders, LibrarySearch.Text, draft, _folderDraft);
            _refreshing = true;
            try
            {
                TextList.ItemsSource = entries;
                TextList.SelectedItem = selectFolderId.HasValue ? FindVisibleFolder(selectFolderId.Value) : FindVisibleText(_editingId);
            }
            finally
            {
                _refreshing = false;
            }

            var emptyMessage = emptyMessageKey is null ? string.Empty : GetString(emptyMessageKey);
            if (LibraryEmptyMessage.Text != emptyMessage)
            {
                LibraryEmptyMessage.Text = emptyMessage;
                LibraryEmptyMessage.Visibility = emptyMessageKey is null ? Visibility.Collapsed : Visibility.Visible;
                if (emptyMessageKey is not null && FrameworkElementAutomationPeer.FromElement(LibraryEmptyMessage) is AutomationPeer peer)
                {
                    peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
                }
            }
        }

        private TypeThatLibraryEntry FindVisibleText(Guid? id) =>
            id.HasValue ? TextList.Items.OfType<TypeThatLibraryEntry>().FirstOrDefault(entry => entry.Text?.Id == id) : null;

        private TypeThatLibraryEntry FindVisibleFolder(Guid id) =>
            TextList.Items.OfType<TypeThatLibraryEntry>().FirstOrDefault(entry => entry.Folder?.Id == id);

        private void SetListSelection(TypeThatLibraryEntry entry)
        {
            _refreshing = true;
            try
            {
                TextList.SelectedItem = entry;
            }
            finally
            {
                _refreshing = false;
            }
        }

        private void RefreshFolderOptions(Guid? editorFolderId)
        {
            var folders = _library.Folders.OrderBy(folder => folder.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
            var folderIds = folders.Select(folder => folder.Id).ToHashSet();
            _expandedFolders.IntersectWith(folderIds);
            if (_activeFolderId is Guid active && !folderIds.Contains(active))
            {
                _activeFolderId = null;
            }

            EditorFolderMenu.Items.Clear();
            foreach (var folder in folders)
            {
                var item = new ToggleMenuFlyoutItem { Text = folder.Name, Tag = folder.Id };
                item.Click += EditorFolderChoice_Click;
                EditorFolderMenu.Items.Add(item);
            }

            EditorFolderMenu.Items.Add(EditorFolderRemoveSeparator);
            EditorFolderMenu.Items.Add(EditorFolderRemove);
            EditorFolder.Visibility = folders.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            EditorFolderEmpty.Visibility = folders.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            EditorFolderEmpty.Text = GetString("EditorNoFolder");
            SetEditorFolder(editorFolderId);
        }

        private void SetEditorFolder(Guid? folderId)
        {
            ToggleMenuFlyoutItem selected = null;
            foreach (var item in EditorFolderMenu.Items.OfType<ToggleMenuFlyoutItem>())
            {
                item.IsChecked = item.Tag is Guid id && id == folderId;
                if (item.IsChecked)
                {
                    selected = item;
                }
            }

            _editorFolderId = selected?.Tag is Guid selectedId ? selectedId : null;
            var label = selected?.Text ?? GetString("EditorNoFolder");
            EditorFolderLabel.Text = label;
            AutomationProperties.SetName(EditorFolder, string.Format(CultureInfo.CurrentCulture, GetString("EditorFolderWithValue"), label));
            var removeVisibility = _editorFolderId.HasValue ? Visibility.Visible : Visibility.Collapsed;
            EditorFolderRemoveSeparator.Visibility = removeVisibility;
            EditorFolderRemove.Visibility = removeVisibility;
        }

        private void ToggleFolder(Guid id)
        {
            if (IsSearching || !_expandedFolders.Remove(id))
            {
                OpenFolder(id);
            }
            else
            {
                _activeFolderId = id;
                RefreshLibraryEntries(id);
            }

            RevealLibraryEntry(FindVisibleFolder(id), focusRow: true);
        }

        private void OpenFolder(Guid id)
        {
            _activeFolderId = id;
            _expandedFolders.Add(id);
            ClearLibrarySearch();
            RefreshLibraryEntries(id);
        }

        private void ClearLibrarySearch()
        {
            _refreshing = true;
            try
            {
                LibrarySearch.Text = string.Empty;
            }
            finally
            {
                _refreshing = false;
            }
        }

        private void RevealLibraryEntry(TypeThatLibraryEntry entry, bool focusRow = false)
        {
            if (entry is not null)
            {
                TextList.ScrollIntoView(entry);
                TextList.UpdateLayout();
                if (focusRow && TextList.ContainerFromItem(entry) is ListViewItem row)
                {
                    row.Focus(FocusState.Programmatic);
                }
            }
        }

        private void SelectText(SavedText text, bool duplicateDraft = false)
        {
            StopPreview();
            _isDuplicateDraft = false;
            _editingId = text.Id;
            _sourceFileName = text.SourceFileName;
            _baseline = text;
            SetEditorFolder(text.FolderId);
            NameBox.Text = text.Name;
            ContentBox.Text = text.Text;

            // WinUI normalizes line endings on assignment; keep that separate from the saved text.
            _loadedContent = ContentBox.Text;
            SpeedSlider.Value = text.WordsPerMinute;
            NaturalPausesToggle.IsOn = text.NaturalPauses;
            DelayBox.Value = text.StartDelayMilliseconds / 1000.0;
            var shortcut = text.Shortcut;
            TextShortcutControl.HotkeySettings = shortcut is null ? new HotkeySettings() :
                new HotkeySettings(
                    (shortcut.Modifiers & 8) != 0,
                    (shortcut.Modifiers & 2) != 0,
                    (shortcut.Modifiers & 1) != 0,
                    (shortcut.Modifiers & 4) != 0,
                    (int)shortcut.Key);
            PreviewBox.Text = string.Empty;
            StatusBar.IsOpen = false;
            EditorCard.HeaderIcon = new FontIcon { Glyph = SourceGlyph(_sourceFileName) };
            EditorDescription.Text = _sourceFileName is null
                ? GetString("EditorManual")
                : string.Format(CultureInfo.CurrentCulture, GetString("EditorImported"), _sourceFileName);
            _isDuplicateDraft = duplicateDraft;
        }

        public static string SourceGlyph(string sourceFileName) => sourceFileName is null ? "\uE765" : "\uE8A5";

        public static string SourceLabel(string sourceFileName) =>
            ResourceLoaderInstance.ResourceLoader.GetString(sourceFileName is null ? "TypeThatLibrary_SourceManual" : "TypeThatLibrary_SourceFile");

        public static string SourceDescription(string sourceFileName) => sourceFileName is null
            ? SourceLabel(sourceFileName)
            : string.Format(CultureInfo.CurrentCulture, ResourceLoaderInstance.ResourceLoader.GetString("TypeThatLibrary_SourceImported"), sourceFileName);

        public static string LibraryEntryGlyph(TextFolder folder, SavedText text) => folder is not null ? "\uE8B7" : SourceGlyph(text.SourceFileName);

        public static Thickness LibraryEntryIndent(bool indented) => new(indented ? 16 : 0, 2, 0, 0);

        public static string FolderChevron(bool expanded) => expanded ? "\uE70D" : "\uE76C";

        public static Visibility FolderToggleVisibility(bool isFolderTarget) => isFolderTarget ? Visibility.Visible : Visibility.Collapsed;

        public static string FolderToggleName(string name, bool expanded)
        {
            var key = expanded ? "TypeThatLibrary_CollapseFolder" : "TypeThatLibrary_ExpandFolder";
            return string.Format(CultureInfo.CurrentCulture, ResourceLoaderInstance.ResourceLoader.GetString(key), name);
        }

        public static string LibraryEntrySubtitle(TextFolder folder, SavedText text, TextFolder parent, bool draft)
        {
            var label = folder is not null
                ? ResourceLoaderInstance.ResourceLoader.GetString("TypeThatLibrary_EntryFolder")
                : SourceLabel(text.SourceFileName);
            label = WithParentFolder(label, parent);
            return draft ? FormatDraftLabel(label) : label;
        }

        private static string FormatDraftLabel(string label) =>
            string.Format(CultureInfo.CurrentCulture, ResourceLoaderInstance.ResourceLoader.GetString("TypeThatLibrary_EntryDraft"), label);

        private static string WithParentFolder(string label, TextFolder parent) => parent is null
            ? label
            : string.Format(CultureInfo.CurrentCulture, ResourceLoaderInstance.ResourceLoader.GetString("TypeThatLibrary_EntryWithParent"), label, parent.Name);

        private MenuFlyout SavedTextRowMenu => (MenuFlyout)Resources["SavedTextRowMenu"];

        private void TextList_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            if (!args.InRecycleQueue && args.Item is TypeThatLibraryEntry entry)
            {
                var container = args.ItemContainer;
                var helpText = entry.Folder is not null && entry.IsDraft
                    ? FormatDraftLabel(GetString("EntryFolder"))
                    : entry.IsFolder
                    ? string.Format(CultureInfo.CurrentCulture, GetString("FolderEntryDetails"), entry.FolderCountLabel)
                    : WithParentFolder(SourceDescription(entry.Text.SourceFileName), entry.ParentFolder);
                if (entry.IsDraft && !entry.IsFolder)
                {
                    helpText = FormatDraftLabel(helpText);
                }

                if (entry.TitleColor is string color)
                {
                    var key = entry.Folder?.TitleColor is not null || entry.Text?.TitleColor is not null ? "OwnTitleColorDetails" : "InheritedTitleColorDetails";
                    helpText = string.Format(CultureInfo.CurrentCulture, GetString(key), helpText, color);
                }

                AutomationProperties.SetName(container, entry.Name);
                AutomationProperties.SetHelpText(container, helpText);
                container.IsTabStop = true;
                container.ContextFlyout = entry.IsDraft ? null : entry.IsFolder ? FolderRowMenu : SavedTextRowMenu;
            }
        }

        private TextShortcut ReadShortcut()
        {
            var shortcut = TextShortcutControl.HotkeySettings;
            if (shortcut is null || shortcut.Code == 0)
            {
                return null;
            }

            return new TextShortcut(
                (shortcut.Alt ? 1u : 0) | (shortcut.Ctrl ? 2u : 0) | (shortcut.Shift ? 4u : 0) | (shortcut.Win ? 8u : 0),
                checked((uint)shortcut.Code));
        }

        private void DelayBox_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
        {
            if (double.IsNaN(args.NewValue))
            {
                sender.Value = 0;
            }
        }

        private double ReadEditorDelay()
        {
            // Text retains the committed value while the NumberBox's input is being edited.
            if (DelayBox.FindDescendant("InputBox") is TextBox { Text.Length: 0 })
            {
                DelayBox.Text = string.Empty;
            }

            return DelayBox.Value;
        }

        private SavedText ReadEditor()
        {
            var delay = ReadEditorDelay();
            if (!double.IsFinite(delay) || delay < 0 || delay > 10)
            {
                throw new ArgumentOutOfRangeException(nameof(DelayBox), GetString("InvalidDelay"));
            }

            var content = ContentBox.Text;
            var text = new SavedText(
                _editingId ?? Guid.NewGuid(),
                NameBox.Text.Trim(),
                _baseline is SavedText baseline && content == _loadedContent ? baseline.Text : content,
                (int)SpeedSlider.Value,
                checked((int)Math.Round(delay * 1000, MidpointRounding.AwayFromZero)),
                NaturalPausesToggle.IsOn,
                ReadShortcut(),
                _sourceFileName)
            {
                FolderId = _editorFolderId,
                TitleColor = _baseline?.TitleColor,
            };
            text.Validate();
            return text;
        }

        private void BeginNewText()
        {
            var replacingCopy = _isDuplicateDraft;
            SetListSelection(null);
            SelectText(new SavedText(Guid.NewGuid(), GetString("NewTextName"), string.Empty) { FolderId = ActiveFolderId });
            if (replacingCopy)
            {
                RefreshLibraryEntries();
            }
        }

        private bool HasUnsavedChanges() => _baseline is SavedText baseline &&
            (NameBox.Text != baseline.Name || ContentBox.Text != _loadedContent ||
            SpeedSlider.Value != baseline.WordsPerMinute || NaturalPausesToggle.IsOn != baseline.NaturalPauses ||
            ReadEditorDelay() != baseline.StartDelayMilliseconds / 1000.0 || ReadShortcut() != baseline.Shortcut ||
            _editorFolderId != baseline.FolderId ||
            (!Texts.Any(text => text.Id == baseline.Id) && ContentBox.Text.Length > 0));

        private async Task<bool> ConfirmDiscardAsync()
        {
            if (_saving || _confirmingDiscard)
            {
                return false;
            }

            if (!HasUnsavedChanges())
            {
                return true;
            }

            _confirmingDiscard = true;
            try
            {
                var dialog = new ContentDialog
                {
                    XamlRoot = _window.Content.XamlRoot,
                    Title = GetString("UnsavedTitle"),
                    Content = GetString("UnsavedMessage"),
                    PrimaryButtonText = GetString("Discard"),
                    CloseButtonText = GetString("KeepEditing"),
                    DefaultButton = ContentDialogButton.Close,
                };
                return await dialog.ShowAsync() == ContentDialogResult.Primary;
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                ShowError(exception);
                return false;
            }
            finally
            {
                _confirmingDiscard = false;
            }
        }

        private async void NewText_Click(object sender, RoutedEventArgs e)
        {
            if (await ConfirmDiscardAsync())
            {
                BeginNewText();
            }
        }

        private async void NewFolder_Click(object sender, RoutedEventArgs e) => await EditFolderAsync(null);

        private async void RenameFolder_Click(object sender, RoutedEventArgs e)
        {
            if (GetFolderRowMenuTarget() is TextFolder folder)
            {
                await EditFolderAsync(folder);
            }
        }

        private async void DuplicateFolder_Click(object sender, RoutedEventArgs e)
        {
            if (GetFolderRowMenuTarget() is TextFolder folder)
            {
                await EditFolderAsync(folder, duplicate: true);
            }
        }

        private async Task EditFolderAsync(TextFolder folder, bool duplicate = false)
        {
            if (_saving || _confirmingDiscard)
            {
                return;
            }

            SetEditingBusy(true);
            Guid? completedFolderId = null;
            try
            {
                var nameBox = new TextBox
                {
                    Header = GetString("FolderName"),
                    Text = duplicate ? _library.SuggestFolderCopyName(folder.Name, GetString("CopySuffix")) : folder?.Name ?? string.Empty,
                };
                var message = new TextBlock { TextWrapping = TextWrapping.Wrap };
                var content = new StackPanel { Spacing = 8 };
                content.Children.Add(nameBox);
                content.Children.Add(message);
                var dialog = new ContentDialog
                {
                    XamlRoot = XamlRoot,
                    Title = GetString(duplicate ? "DuplicateFolderTitle" : folder is null ? "NewFolderTitle" : "RenameFolderTitle"),
                    Content = content,
                    PrimaryButtonText = GetString(duplicate ? "DuplicateFolderLabel" : folder is null ? "CreateFolderLabel" : "RenameFolderLabel"),
                    CloseButtonText = GetString("Cancel"),
                    DefaultButton = ContentDialogButton.Primary,
                };
                if (duplicate)
                {
                    _folderDraft = new TextFolder(Guid.NewGuid(), nameBox.Text) { TitleColor = folder.TitleColor };
                    RefreshLibraryEntries(_folderDraft.Id);
                    RevealLibraryEntry(FindVisibleFolder(_folderDraft.Id));
                    dialog.Opened += (_, _) =>
                    {
                        nameBox.Focus(FocusState.Programmatic);
                        nameBox.SelectAll();
                    };
                }

                nameBox.TextChanged += (_, _) => UpdateValidation();
                UpdateValidation();
                if (await dialog.ShowAsync() != ContentDialogResult.Primary)
                {
                    return;
                }

                var name = nameBox.Text.Trim();
                TextLibrary library;
                TextFolder edited;
                if (duplicate)
                {
                    (library, edited) = _library.DuplicateFolder(folder.Id, name);
                }
                else
                {
                    edited = folder is null ? new TextFolder(Guid.NewGuid(), name) : folder with { Name = name };
                    library = _library with
                    {
                        Folders = folder is null
                            ? [.. _library.Folders, edited]
                            : _library.Folders.Select(item => item.Id == edited.Id ? edited : item).ToArray(),
                    };
                }

                await _store.SaveAsync(library);
                _library = library;
                _folderDraft = null;
                completedFolderId = edited.Id;
                RefreshFolderOptions(_editorFolderId);
                OpenFolder(edited.Id);
                ViewModel.NotifyLibraryChanged();
                Report(duplicate ? "FolderDuplicated" : folder is null ? "FolderCreated" : "FolderRenamed");

                void UpdateValidation()
                {
                    var name = nameBox.Text.Trim();
                    if (_folderDraft is not null)
                    {
                        FindVisibleFolder(_folderDraft.Id)?.UpdateDraftName(name);
                    }

                    var error = !TextFolder.IsValidName(name)
                        ? string.Format(CultureInfo.CurrentCulture, GetString("InvalidFolderName"), TextFolder.MaxNameLength)
                        : _library.Folders.Any(item => (duplicate || item.Id != folder?.Id) && string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase))
                            ? GetString("FolderNameInUse")
                            : string.Empty;
                    message.Text = error;
                    message.Visibility = error.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
                    dialog.IsPrimaryButtonEnabled = error.Length == 0;
                }
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                ShowError(exception);
            }
            finally
            {
                if (_folderDraft is not null)
                {
                    _folderDraft = null;
                    RefreshLibraryEntries();
                }

                SetEditingBusy(false);
                if (completedFolderId is Guid id)
                {
                    RevealLibraryEntry(FindVisibleFolder(id), focusRow: true);
                }
                else if (folder is not null)
                {
                    RevealLibraryEntry(FindVisibleFolder(folder.Id), focusRow: true);
                }
            }
        }

        private async void DeleteFolder_Click(object sender, RoutedEventArgs e)
        {
            if (GetFolderRowMenuTarget() is not TextFolder folder)
            {
                return;
            }

            var id = folder.Id;
            SetEditingBusy(true);
            try
            {
                var dialog = new ContentDialog
                {
                    XamlRoot = XamlRoot,
                    Title = GetString("DeleteFolderTitle"),
                    Content = string.Format(CultureInfo.CurrentCulture, GetString("DeleteFolderMessage"), folder.Name),
                    PrimaryButtonText = GetString("DeleteLabel"),
                    CloseButtonText = GetString("Cancel"),
                    DefaultButton = ContentDialogButton.Close,
                };
                if (await dialog.ShowAsync() != ContentDialogResult.Primary)
                {
                    return;
                }

                var editorFolderId = _editorFolderId;
                var library = _library.RemoveFolder(id);
                await _store.SaveAsync(library);
                _library = library;
                if (_baseline?.FolderId == id)
                {
                    _baseline = _baseline with { FolderId = null };
                }

                RefreshFolderOptions(editorFolderId == id ? null : editorFolderId);
                RefreshLibraryEntries();
                ViewModel.NotifyLibraryChanged();
                Report("FolderDeleted");
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                ShowError(exception);
            }
            finally
            {
                SetEditingBusy(false);
                RevealLibraryEntry(FindVisibleFolder(id), focusRow: true);
            }
        }

        private async void ImportFile_Click(object sender, RoutedEventArgs e)
        {
            if (!await ConfirmDiscardAsync())
            {
                return;
            }

            string path;
            try
            {
                path = PickLocalFile(
                    $"{GetString("ImportFilterText")} (*.txt;*.md)\0*.txt;*.md\0{GetString("ImportFilterAll")}\0*.*\0\0",
                    GetString("ImportTitle"));
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                ShowError(exception);
                return;
            }

            if (path is null)
            {
                return;
            }

            SetEditingBusy(true);
            try
            {
                SavedText draft;
                await using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096, useAsync: true))
                {
                    draft = await TextFileImport.ReadAsync(stream, path);
                }

                SetListSelection(null);
                var replacingCopy = _isDuplicateDraft;
                SelectText(draft with { FolderId = ActiveFolderId });
                if (replacingCopy)
                {
                    RefreshLibraryEntries();
                }

                Report("Imported");
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                ShowError(exception);
            }
            finally
            {
                SetEditingBusy(false);
            }
        }

        private string PickLocalFile(string filter, string title, bool export = false)
        {
            const int FileMustExist = 0x1000;
            const int PathMustExist = 0x800;
            var openFileName = new OpenFileName();
            openFileName.StructSize = Marshal.SizeOf(openFileName);
            openFileName.Filter = filter;
            openFileName.File = (export ? "TypeThat-library" : string.Empty).PadRight(4096, '\0');
            openFileName.MaxFile = openFileName.File.Length;
            openFileName.FileTitle = new string('\0', 4096);
            openFileName.MaxFileTitle = openFileName.FileTitle.Length;
            openFileName.Title = title;
            openFileName.Flags = (int)OpenFileNameFlags.OFN_NOCHANGEDIR | PathMustExist;
            if (export)
            {
                openFileName.DefExt = TextLibraryBundle.FileExtension[1..];
            }
            else
            {
                openFileName.Flags |= FileMustExist;
            }

            openFileName.Hwnd = WinRT.Interop.WindowNative.GetWindowHandle(App.GetSettingsWindow());
            if (export ? GetSaveFileName(openFileName) : NativeMethods.GetOpenFileName(openFileName))
            {
                return openFileName.File;
            }

            var error = NativeMethods.CommDlgExtendedError();
            return error == 0
                ? null
                : throw new InvalidOperationException(string.Format(CultureInfo.CurrentCulture, GetString("ImportDialogFailed"), $"0x{error:X4}"));
        }

        private async void Duplicate_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var source = Texts.FirstOrDefault(item => item.Id == _editingId) ?? ReadEditor();
                if (await ConfirmDiscardAsync())
                {
                    OpenDuplicateDraft(source);
                }
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                ShowError(exception);
            }
        }

        private async void DuplicateSavedText_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (SavedTextRowMenu.Target is ListViewItem row &&
                    TextList.ItemFromContainer(row) is TypeThatLibraryEntry { Text: SavedText text } &&
                    await ConfirmDiscardAsync())
                {
                    OpenDuplicateDraft(text);
                }
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                ShowError(exception);
            }
        }

        private void OpenDuplicateDraft(SavedText text)
        {
            if (text.FolderId is Guid folderId)
            {
                _expandedFolders.Add(folderId);
            }

            SelectText(text.DuplicateAsDraft($"{text.Name} {GetString("CopySuffix")}"), duplicateDraft: true);
            RefreshLibraryEntries();
            RevealLibraryEntry(FindVisibleText(_editingId));
            NameBox.Focus(FocusState.Programmatic);
            NameBox.SelectAll();
        }

        private async void Save_Click(object sender, RoutedEventArgs e)
        {
            if (_saving || _confirmingDiscard)
            {
                return;
            }

            SetEditingBusy(true);
            try
            {
                var text = ReadEditor();
                var savingCopy = _isDuplicateDraft;
                var snapshot = _library;
                var original = snapshot.Texts.FirstOrDefault(item => item.Id == text.Id);
                var matches = FindSaveTitleMatches(snapshot, text, original);
                if (matches.Length > 1)
                {
                    Report("SaveTitleAmbiguous", InfoBarSeverity.Warning);
                    return;
                }

                var replacement = matches.FirstOrDefault();
                if (replacement is not null)
                {
                    if (!await ConfirmTextReplacementAsync(replacement, original))
                    {
                        return;
                    }

                    var persisted = await _store.LoadAsync();
                    if (!ReferenceEquals(snapshot, _library) || ReadEditor() != text || snapshot.Version != persisted.Version ||
                        !snapshot.Texts.SequenceEqual(persisted.Texts) || !snapshot.Folders.SequenceEqual(persisted.Folders))
                    {
                        Report("SaveReplacementChanged", InfoBarSeverity.Warning);
                        return;
                    }

                    if (original is null)
                    {
                        text = text with { Id = replacement.Id };
                    }
                }

                var candidate = snapshot.Texts.Where(item => item.Id != text.Id && item.Id != replacement?.Id).Append(text).ToArray();
                var library = snapshot with { Texts = candidate };
                library.Validate();
                using (var probe = new TextShortcutRegistry(_window.GetWindowHandle()))
                {
                    probe.Apply(library with
                    {
                        Texts = candidate.Where(item => item.Shortcut is not null &&
                            !snapshot.Texts.Any(old => old.Shortcut == item.Shortcut)).ToArray(),
                    });
                }

                await _store.SaveAsync(library);
                _library = library;
                SelectText(text);
                if (savingCopy && text.FolderId is Guid folderId)
                {
                    _expandedFolders.Add(folderId);
                }

                RefreshLibraryEntries();
                if (savingCopy)
                {
                    if (IsSearching && FindVisibleText(text.Id) is null)
                    {
                        ClearLibrarySearch();
                        RefreshLibraryEntries();
                    }

                    RevealLibraryEntry(FindVisibleText(text.Id));
                }

                ViewModel.NotifyLibraryChanged();
                Report("Saved");
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                ShowError(exception);
            }
            finally
            {
                SetEditingBusy(false);
            }
        }

        private static SavedText[] FindSaveTitleMatches(TextLibrary library, SavedText text, SavedText original)
        {
            static bool SameTitleAndFolder(SavedText left, SavedText right) =>
                left.FolderId == right.FolderId && string.Equals(left.Name.Trim(), right.Name.Trim(), StringComparison.OrdinalIgnoreCase);

            return original is not null && SameTitleAndFolder(original, text)
                ? []
                : library.Texts.Where(item => item.Id != text.Id && SameTitleAndFolder(item, text)).Take(2).ToArray();
        }

        private async Task<bool> ConfirmTextReplacementAsync(SavedText replacement, SavedText original)
        {
            var destination = GetDestinationName(replacement.FolderId);
            var message = original is null
                ? string.Format(CultureInfo.CurrentCulture, GetString("ReplaceTextDraftMessage"), replacement.Name, destination)
                : string.Format(CultureInfo.CurrentCulture, GetString("ReplaceTextEditMessage"), replacement.Name, destination, original.Name, GetDestinationName(original.FolderId));
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = GetString("ReplaceTextTitle"),
                Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
                PrimaryButtonText = GetString("ReplaceTextLabel"),
                CloseButtonText = GetString("Cancel"),
                DefaultButton = ContentDialogButton.Close,
            };
            return await dialog.ShowAsync() == ContentDialogResult.Primary;
        }

        private void SetEditingBusy(bool busy)
        {
            _saving = busy;
            LibraryActionsButton.IsEnabled = _ready && !busy;
            EditorPanel.IsEnabled = _ready && !busy;
            TextList.IsEnabled = _ready && !busy;
            LibrarySearch.IsEnabled = _ready && !busy;
        }

        private async void Delete_Click(object sender, RoutedEventArgs e)
        {
            if (_saving || _confirmingDiscard)
            {
                return;
            }

            SetEditingBusy(true);
            try
            {
                var dialog = new ContentDialog
                {
                    XamlRoot = XamlRoot,
                    Title = GetString("DeleteTitle"),
                    Content = NameBox.Text,
                    PrimaryButtonText = GetString("DeleteLabel"),
                    CloseButtonText = GetString("Cancel"),
                    DefaultButton = ContentDialogButton.Close,
                };
                if (await dialog.ShowAsync() != ContentDialogResult.Primary)
                {
                    return;
                }

                if (_isDuplicateDraft)
                {
                    BeginNewText();
                    return;
                }

                var library = _library with { Texts = Texts.Where(text => text.Id != _editingId).ToArray() };
                await _store.SaveAsync(library);
                _library = library;
                RefreshLibraryEntries();
                BeginNewText();
                ViewModel.NotifyLibraryChanged();
                Report("Deleted");
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                ShowError(exception);
            }
            finally
            {
                SetEditingBusy(false);
            }
        }

        private async void Preview_Click(object sender, RoutedEventArgs e)
        {
            if (_preview is not null)
            {
                StopPreview();
                return;
            }

            SavedText text;
            try
            {
                text = ReadEditor();
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                ShowError(exception);
                return;
            }

            using var cancellation = new CancellationTokenSource();
            _preview = cancellation;
            var generation = ++_previewGeneration;
            var dispatcher = DispatcherQueue;
            var placeholder = PreviewBox.PlaceholderText;
            PreviewBox.Text = string.Empty;
            PreviewButton.Content = GetString("StopPreview");
            var output = new PreviewOutput(element =>
            {
                if (!dispatcher.TryEnqueue(() =>
                {
                    if (_previewGeneration == generation && IsLoaded)
                    {
                        PreviewBox.Text += element;
                    }
                }))
                {
                    throw new OperationCanceledException("The preview is closing.");
                }
            });

            try
            {
                await CountDownPreviewAsync(text.StartDelayMilliseconds, cancellation.Token);
                PreviewBox.PlaceholderText = placeholder;
                await _engine.PlayAsync(text with { StartDelayMilliseconds = 0 }, output, cancellation.Token);
            }
            catch (OperationCanceledException)
            {
                if (IsLoaded)
                {
                    Report("Stopped");
                }
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                ShowError(exception);
            }
            finally
            {
                _preview = null;
                PreviewBox.PlaceholderText = placeholder;
                PreviewButton.Content = GetString("PreviewLabel");
            }
        }

        private async Task CountDownPreviewAsync(int delayMilliseconds, CancellationToken cancellationToken)
        {
            var elapsed = Stopwatch.StartNew();
            while (delayMilliseconds - elapsed.ElapsedMilliseconds is var remaining && remaining > 0)
            {
                PreviewBox.PlaceholderText = string.Format(CultureInfo.CurrentCulture, GetString("StartsIn"), Math.Ceiling(remaining / 1000.0));
                await Task.Delay(TimeSpan.FromMilliseconds(Math.Min(remaining, 250)), cancellationToken);
            }
        }

        private void StopPreview()
        {
            ++_previewGeneration;
            _preview?.Cancel();
        }

        private void TextList_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.OriginalSource is ListViewItem row && TextList.ItemFromContainer(row) is TypeThatLibraryEntry entry)
            {
                if (entry.IsFolderTarget)
                {
                    var expandKey = FlowDirection == FlowDirection.RightToLeft ? global::Windows.System.VirtualKey.Left : global::Windows.System.VirtualKey.Right;
                    var collapseKey = FlowDirection == FlowDirection.RightToLeft ? global::Windows.System.VirtualKey.Right : global::Windows.System.VirtualKey.Left;
                    if (e.Key is global::Windows.System.VirtualKey.Enter or global::Windows.System.VirtualKey.Space ||
                        (e.Key == expandKey && !entry.IsExpanded) || (e.Key == collapseKey && entry.IsExpanded))
                    {
                        e.Handled = true;
                        ToggleFolder(entry.Folder.Id);
                    }
                }
                else if (e.Key == global::Windows.System.VirtualKey.Enter)
                {
                    e.Handled = true;
                    TextList.SelectedItem = entry;
                }
            }
        }

        private void TextList_ItemClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is TypeThatLibraryEntry { IsFolderTarget: true } entry)
            {
                // ItemClick precedes WinUI selection. Do not replace the list until that selection finishes.
                DispatcherQueue.TryEnqueue(() =>
                {
                    if (!_saving && !_confirmingDiscard && ReferenceEquals(FindVisibleFolder(entry.Folder.Id), entry))
                    {
                        ToggleFolder(entry.Folder.Id);
                    }
                });
            }
        }

        private void FolderToggle_Click(object sender, RoutedEventArgs e)
        {
            if (!_saving && !_confirmingDiscard && sender is FrameworkElement { DataContext: TypeThatLibraryEntry { IsFolderTarget: true } entry })
            {
                ToggleFolder(entry.Folder.Id);
            }
        }

        private async void TextList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_refreshing || !_ready || _saving || TextList.SelectedItem is not TypeThatLibraryEntry entry)
            {
                return;
            }

            if (entry.Folder is TextFolder folder)
            {
                if (!entry.IsDraft)
                {
                    _activeFolderId = folder.Id;
                }

                return;
            }

            if (entry.Text.Id == _editingId)
            {
                return;
            }

            if (HasUnsavedChanges())
            {
                SetListSelection(FindVisibleText(_editingId));
                if (!await ConfirmDiscardAsync() || FindVisibleText(entry.Text.Id) is not TypeThatLibraryEntry visible)
                {
                    return;
                }

                entry = visible;
                SetListSelection(entry);
            }

            var replacingCopy = _isDuplicateDraft;
            _activeFolderId = entry.Text.FolderId;
            SelectText(entry.Text);
            if (replacingCopy)
            {
                RefreshLibraryEntries();
                RevealLibraryEntry(FindVisibleText(entry.Text.Id), focusRow: true);
            }
        }

        private void NameBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_isDuplicateDraft && FindVisibleText(_editingId) is TypeThatLibraryEntry draft)
            {
                draft.UpdateDraftName(NameBox.Text);
                if (TextList.ContainerFromItem(draft) is ListViewItem row)
                {
                    AutomationProperties.SetName(row, draft.Name);
                }
            }
        }

        private void EditorFolderChoice_Click(object sender, RoutedEventArgs e)
        {
            if (sender is ToggleMenuFlyoutItem { Tag: Guid folderId } item && EditorFolderMenu.Items.Contains(item))
            {
                ChangeEditorFolder(folderId);

                // WinUI toggles before Click; selecting the current folder must not uncheck it.
                item.IsChecked = _editorFolderId == folderId;
            }
        }

        private void EditorFolderRemove_Click(object sender, RoutedEventArgs e) => ChangeEditorFolder(null);

        private void ChangeEditorFolder(Guid? folderId)
        {
            if (!_ready || _saving || _confirmingDiscard || _editorFolderId == folderId)
            {
                return;
            }

            SetEditorFolder(folderId);
            if (_isDuplicateDraft)
            {
                if (_editorFolderId is Guid id)
                {
                    _expandedFolders.Add(id);
                }

                RefreshLibraryEntries();
                RevealLibraryEntry(FindVisibleText(_editingId));
            }
        }

        private void LibrarySearch_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_ready && !_refreshing)
            {
                RefreshLibraryEntries();
            }
        }

        private sealed class PreviewOutput(Action<string> write) : IPlaybackOutput
        {
            public void ValidateTarget(string text) => ArgumentNullException.ThrowIfNull(text);

            public void WriteTextElement(string textElement) => write(textElement);
        }
    }
}
