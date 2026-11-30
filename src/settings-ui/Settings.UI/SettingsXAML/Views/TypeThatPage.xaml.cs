// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System;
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
using CommunityToolkit.WinUI.Controls;
using Microsoft.PowerToys.Settings.UI.Helpers;
using Microsoft.PowerToys.Settings.UI.Library;
using Microsoft.PowerToys.Settings.UI.Library.ViewModels.Commands;
using Microsoft.PowerToys.Settings.UI.ViewModels;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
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
        private SavedText[] _texts = [];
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
            TextList.MaxHeight = stack ? 240 : double.PositiveInfinity;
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
                _texts = (await _store.LoadAsync()).Texts;
                _ready = true;
                RefreshTexts();
                if (_texts.Length > 0)
                {
                    TextList.SelectedIndex = 0;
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

        private void RefreshTexts()
        {
            var filter = LibrarySearch.Text;
            var visibleTexts = _texts.Where(text =>
                text.Name.Contains(filter, StringComparison.CurrentCultureIgnoreCase) ||
                text.Text.Contains(filter, StringComparison.CurrentCultureIgnoreCase)).ToArray();
            _refreshing = true;
            try
            {
                TextList.ItemsSource = visibleTexts;
                TextList.SelectedItem = visibleTexts.FirstOrDefault(text => text.Id == _editingId);
            }
            finally
            {
                _refreshing = false;
            }
        }

        private SavedText FindVisibleText(Guid? id) =>
            TextList.Items.OfType<SavedText>().FirstOrDefault(text => text.Id == id);

        private void SetListSelection(SavedText text)
        {
            _refreshing = true;
            try
            {
                TextList.SelectedItem = text;
            }
            finally
            {
                _refreshing = false;
            }
        }

        private void SelectText(SavedText text)
        {
            StopPreview();
            _editingId = text.Id;
            _sourceFileName = text.SourceFileName;
            _baseline = text;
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
        }

        public static string SourceGlyph(string sourceFileName) => sourceFileName is null ? "\uE765" : "\uE8A5";

        public static string SourceDescription(string sourceFileName) => sourceFileName is null
            ? ResourceLoaderInstance.ResourceLoader.GetString("TypeThatLibrary_SourceManual")
            : string.Format(CultureInfo.CurrentCulture, ResourceLoaderInstance.ResourceLoader.GetString("TypeThatLibrary_SourceImported"), sourceFileName);

        private MenuFlyout SavedTextRowMenu => (MenuFlyout)Resources["SavedTextRowMenu"];

        private void TextList_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            if (!args.InRecycleQueue && args.Item is SavedText text)
            {
                AutomationProperties.SetName(args.ItemContainer, text.Name);
                AutomationProperties.SetHelpText(args.ItemContainer, SourceDescription(text.SourceFileName));
                args.ItemContainer.ContextFlyout = SavedTextRowMenu;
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

        private SavedText ReadEditor()
        {
            if (!double.IsFinite(DelayBox.Value) || DelayBox.Value < 0 || DelayBox.Value > 10)
            {
                throw new ArgumentOutOfRangeException(nameof(DelayBox), GetString("InvalidDelay"));
            }

            var content = ContentBox.Text;
            var text = new SavedText(
                _editingId ?? Guid.NewGuid(),
                NameBox.Text.Trim(),
                _baseline is SavedText baseline && content == _loadedContent ? baseline.Text : content,
                (int)SpeedSlider.Value,
                checked((int)Math.Round(DelayBox.Value * 1000, MidpointRounding.AwayFromZero)),
                NaturalPausesToggle.IsOn,
                ReadShortcut(),
                _sourceFileName);
            text.Validate();
            return text;
        }

        private void BeginNewText()
        {
            _refreshing = true;
            TextList.SelectedItem = null;
            _refreshing = false;
            SelectText(new SavedText(Guid.NewGuid(), GetString("NewTextName"), string.Empty));
        }

        private bool HasUnsavedChanges() => _baseline is SavedText baseline &&
            (NameBox.Text != baseline.Name || ContentBox.Text != _loadedContent ||
            SpeedSlider.Value != baseline.WordsPerMinute || NaturalPausesToggle.IsOn != baseline.NaturalPauses ||
            DelayBox.Value != baseline.StartDelayMilliseconds / 1000.0 || ReadShortcut() != baseline.Shortcut ||
            (!_texts.Any(text => text.Id == baseline.Id) && ContentBox.Text.Length > 0));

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

        private async void ImportFile_Click(object sender, RoutedEventArgs e)
        {
            if (!await ConfirmDiscardAsync())
            {
                return;
            }

            string path;
            try
            {
                path = PickTextFile(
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

                _refreshing = true;
                TextList.SelectedItem = null;
                _refreshing = false;
                SelectText(draft);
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

        private string PickTextFile(string filter, string title)
        {
            const int FileMustExist = 0x1000;
            const int PathMustExist = 0x800;
            var openFileName = new OpenFileName();
            openFileName.StructSize = Marshal.SizeOf(openFileName);
            openFileName.Filter = filter;
            openFileName.File = new string('\0', 4096);
            openFileName.MaxFile = openFileName.File.Length;
            openFileName.FileTitle = new string('\0', 4096);
            openFileName.MaxFileTitle = openFileName.FileTitle.Length;
            openFileName.Title = title;
            openFileName.Flags = (int)OpenFileNameFlags.OFN_NOCHANGEDIR | FileMustExist | PathMustExist;
            openFileName.Hwnd = WinRT.Interop.WindowNative.GetWindowHandle(App.GetSettingsWindow());
            if (NativeMethods.GetOpenFileName(openFileName))
            {
                return openFileName.File;
            }

            var error = NativeMethods.CommDlgExtendedError();
            return error == 0
                ? null
                : throw new InvalidOperationException(string.Format(CultureInfo.CurrentCulture, GetString("ImportDialogFailed"), $"0x{error:X4}"));
        }

        private void Duplicate_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                OpenDuplicateDraft(ReadEditor());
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
                    TextList.ItemFromContainer(row) is SavedText text &&
                    await ConfirmDiscardAsync())
                {
                    OpenDuplicateDraft(text);
                    NameBox.Focus(FocusState.Programmatic);
                }
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                ShowError(exception);
            }
        }

        private void OpenDuplicateDraft(SavedText text)
        {
            _refreshing = true;
            TextList.SelectedItem = null;
            _refreshing = false;
            SelectText(text.DuplicateAsDraft($"{text.Name} {GetString("CopySuffix")}"));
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
                var candidate = _texts.Where(item => item.Id != text.Id).Append(text).ToArray();
                var library = new TextLibrary { Texts = candidate };
                library.Validate();
                using (var probe = new TextShortcutRegistry(_window.GetWindowHandle()))
                {
                    probe.Apply(new TextLibrary
                    {
                        Texts = candidate.Where(item => item.Shortcut is not null &&
                            !_texts.Any(old => old.Shortcut == item.Shortcut)).ToArray(),
                    });
                }

                await _store.SaveAsync(library);
                _texts = candidate;
                SelectText(text);
                RefreshTexts();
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

        private void SetEditingBusy(bool busy)
        {
            _saving = busy;
            EditorPanel.IsEnabled = _ready && !busy;
            NewMenuButton.IsEnabled = _ready && !busy;
            TextList.IsEnabled = _ready && !busy;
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

                var candidate = _texts.Where(text => text.Id != _editingId).ToArray();
                await _store.SaveAsync(new TextLibrary { Texts = candidate });
                _texts = candidate;
                RefreshTexts();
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

        private async void TextList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_refreshing && TextList.SelectedItem is SavedText text && text.Id != _editingId)
            {
                if (HasUnsavedChanges())
                {
                    SetListSelection(FindVisibleText(_editingId));
                    if (!await ConfirmDiscardAsync())
                    {
                        return;
                    }

                    text = FindVisibleText(text.Id);
                    if (text is null)
                    {
                        return;
                    }

                    SetListSelection(text);
                }

                SelectText(text);
            }
        }

        private void LibrarySearch_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_ready)
            {
                RefreshTexts();
            }
        }

        private sealed class PreviewOutput(Action<string> write) : IPlaybackOutput
        {
            public void ValidateTarget(string text) => ArgumentNullException.ThrowIfNull(text);

            public void WriteTextElement(string textElement) => write(textElement);
        }
    }
}
