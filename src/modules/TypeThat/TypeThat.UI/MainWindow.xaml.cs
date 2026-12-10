// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Automation;
using ManagedCommon;
using Microsoft.PowerToys.Common.UI.Controls.Window;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Microsoft.Windows.ApplicationModel.Resources;
using TypeThat.Core;
using TypeThat.Windows;
using WinUIEx;

namespace TypeThat.UI
{
    [SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The native window owns its lifetime; Window_Closed releases the message hook and cancels playback.")]
    public sealed partial class MainWindow : WindowEx
    {
        private readonly ActiveLibraryStore _store;
        private static readonly ResourceLoader SharedResources = new();
        private readonly ResourceLoader _resources = new();
        private readonly PlaybackEngine _engine = new();
        private readonly WindowMessageHook _messageHook;
        private readonly TextShortcutRegistry _shortcuts;
        private readonly DispatcherTimer _interruptTimer = new() { Interval = TimeSpan.FromMilliseconds(25) };
        private readonly DispatcherTimer _libraryTimer = new() { Interval = TimeSpan.FromSeconds(5) };
        private readonly bool _background;
        private readonly string _pickerStatePath;
        private readonly MenuFlyout _itemMenu = new();
        private readonly MenuFlyoutItem _pinItem = new() { Icon = new FontIcon() };
        private PickerState _pickerState;
        private PickerItem? _menuItem;
        private SavedText[] _texts = [];
        private TextFolder[] _folders = [];
        private PickerItem[] _items = [];
        private TextLibrary? _library;
        private Task<bool>? _reload;
        private WindowsPlaybackTarget? _target;
        private CancellationTokenSource? _playback;
        private InputInterruptionMonitor? _interruption;
        private PausedTyping? _paused;
        private PartPosition? _next;
        private bool _ready;
        private bool _hotkeyRegistered;
        private bool _closed;
        private bool _shutdownRequested;

        public MainWindow(string dataDirectory, bool background)
        {
            InitializeComponent();
            _background = background;
            _store = new ActiveLibraryStore(dataDirectory);
            _pickerStatePath = Path.Combine(dataDirectory, "picker.json");
            _pickerState = PickerState.Load(_pickerStatePath);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(_pinItem, "TypeThatPin");
            _pinItem.Click += PinItem_Click;
            _itemMenu.Items.Add(_pinItem);
            _itemMenu.Opening += ItemMenu_Opening;

            // List items consume Enter before it bubbles, so the list also needs events that are already handled.
            PickerList.AddHandler(UIElement.KeyDownEvent, new KeyEventHandler(PickerList_KeyDown), handledEventsToo: true);
            Title = GetString("InternalTitle");
            AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "TypeThat.ico"));
            ExtendsContentIntoTitleBar = true;
            SetTitleBar(WindowTitleBar);
            RootGrid.ActualThemeChanged += RootGrid_ActualThemeChanged;
            RootGrid_ActualThemeChanged(RootGrid, null);
            _shortcuts = new TextShortcutRegistry(this.GetWindowHandle());
            _messageHook = new WindowMessageHook(this, (message, id, _) =>
            {
                if (message != 0x0312)
                {
                    return false;
                }

                if (id == 1)
                {
                    OpenPicker();
                }
                else if (_shortcuts.Find((int)id) is not null)
                {
                    ActivateTextShortcut((int)id);
                }
                else if (_shortcuts.FindBack((int)id) is not null)
                {
                    ActivateBackShortcut((int)id);
                }

                return true;
            });
            _interruptTimer.Tick += (_, _) =>
            {
                if (_interruption is not null && (_interruption.Interrupted || _target?.IsCurrent() != true))
                {
                    _playback?.Cancel();
                }
            };

            // Settings signals each save; the timer also picks up a save whose signal was missed.
            _libraryTimer.Tick += async (_, _) =>
            {
                if (!_closed)
                {
                    await EnsureLibraryAsync();
                }
            };
            AppWindow.Closing += (_, args) =>
            {
                if (!_shutdownRequested)
                {
                    args.Cancel = true;
                    _playback?.Cancel();
                    this.Hide();
                    _target?.Restore();
                }
            };
            Closed += Window_Closed;
        }

        private string GetString(string key) => _resources.GetString(key);

        private void RootGrid_ActualThemeChanged(FrameworkElement sender, object? args) =>
            TitleBarHelper.SetPreferredTheme(this, sender.ActualTheme == ElementTheme.Dark ? TitleBarTheme.Dark : TitleBarTheme.Light);

        private void Report(string key, InfoBarSeverity severity = InfoBarSeverity.Informational) => ReportMessage(GetString(key), severity);

        private void ReportMessage(string message, InfoBarSeverity severity = InfoBarSeverity.Informational)
        {
            StatusBar.Message = message;
            StatusBar.Severity = severity;
            StatusBar.IsOpen = true;
        }

        private string Format(string key, params object[] values) =>
            string.Format(System.Globalization.CultureInfo.CurrentCulture, GetString(key), values);

        private static bool IsExpectedError(Exception exception) =>
            exception is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or ArgumentException or
                InvalidOperationException or Win32Exception or ElementNotAvailableException or COMException;

        private static void ShowErrorLog(Exception exception, string operation, params (string Key, object? Value)[] fields)
        {
            if (exception is TypeThatProblemException problem)
            {
                Logger.LogWarning(TypeThatLog.Event("operation.refused", [("operation", operation), ("reason", problem.Problem), .. fields]));
            }
            else
            {
                Logger.LogError(TypeThatLog.Failure("operation.failed", exception, [("operation", operation), .. fields]));
            }
        }

        private void ShowError(Exception exception, string fallback, params (string Key, object? Value)[] fields)
        {
            ShowErrorLog(exception, fallback, fields);
            Report(exception is TypeThatProblemException problem ? problem.ResourceKey : fallback, InfoBarSeverity.Error);
        }

        public async Task InitializeAsync()
        {
            await ReloadLibraryAsync();
            _libraryTimer.Start();
            if (_ready && !_background)
            {
                try
                {
                    WindowsPlaybackTarget.RegisterPickerShortcut(this.GetWindowHandle());
                    _hotkeyRegistered = true;
                    Logger.LogInfo(TypeThatLog.Event("shortcut.register", ("kind", "picker")));
                }
                catch (Win32Exception exception)
                {
                    ShowError(exception, exception.NativeErrorCode == 1409 ? "PickerShortcutInUse" : "PickerShortcutFailed", ("kind", "picker"));
                }
            }
        }

        public async Task ReloadLibraryAsync() => await EnsureLibraryAsync();

        private async Task<bool> EnsureLibraryAsync()
        {
            var read = _reload ??= LoadActiveLibraryAsync();
            try
            {
                return await read;
            }
            finally
            {
                if (ReferenceEquals(_reload, read))
                {
                    _reload = null;
                }
            }
        }

        private async Task<bool> LoadActiveLibraryAsync()
        {
            try
            {
                var previous = _library;
                var next = await Task.Run(() => _store.ReadForPlaybackAsync());
                if (_closed)
                {
                    return false;
                }

                if (previous is null || !_ready || !_texts.SequenceEqual(next.Texts) || !_folders.SequenceEqual(next.Folders))
                {
                    var selected = PickerList.SelectedItem is PickerItem item ? item.Text?.Id ?? item.Folder?.Id : null;
                    _shortcuts.Apply(next);
                    _texts = next.Texts;
                    _folders = next.Folders;
                    var pruned = _pickerState.Prune(_texts, _folders);
                    if (pruned.Pinned.Length != _pickerState.Pinned.Length || pruned.Recent.Length != _pickerState.Recent.Length ||
                        pruned.Expanded.Length != _pickerState.Expanded.Length)
                    {
                        _pickerState = pruned;
                        SavePickerState(reportFailure: false);
                    }

                    RefreshTexts(selected);
                    RefreshPaused();
                    Logger.LogInfo(TypeThatLog.Event(
                        "library.load",
                        ("texts", next.Texts.Length),
                        ("folders", next.Folders.Length),
                        ("shortcuts", _shortcuts.Count)));
                }

                _library = next;
                _ready = true;
                return true;
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                if (!_closed)
                {
                    _ready = false;
                    _texts = [];
                    _folders = [];
                    _items = [];
                    PickerList.ItemsSource = null;
                    try
                    {
                        _shortcuts.Apply(new TextLibrary());
                    }
                    catch (Win32Exception registrationError)
                    {
                        ShowError(new AggregateException(exception, registrationError), "LoadTextsFailed");
                        return false;
                    }

                    ShowError(exception, "LoadTextsFailed");
                }

                return false;
            }
        }

        private void RefreshTexts(Guid? selected = null)
        {
            var groups = PickerLayout.Build(_pickerState, _texts, _folders, PickerSearch.Text)
                .Select(group => new PickerItemGroup(group, GroupHeader(group), group.Rows.Select(row => new PickerItem(row)).ToArray()))
                .ToArray();
            _items = groups.SelectMany(group => group).ToArray();
            PickerList.ItemsSource = new CollectionViewSource { Source = groups, IsSourceGrouped = true }.View;
            if (_items.Length > 0)
            {
                // A text can be listed twice, among pinned and recent texts and in its folder; keep the first.
                PickerList.SelectedItem = _items.FirstOrDefault(item => (item.Text?.Id ?? item.Folder?.Id) == selected) ?? _items[0];
            }

            UpdateTypeButton();
        }

        private string GroupHeader(PickerGroup group) => group.Kind switch
        {
            PickerGroupKind.AllTexts => GetString("AllTextsHeader"),
            PickerGroupKind.NoFolder => GetString("NoFolderHeader"),
            _ => group.Folder?.Name ?? string.Empty,
        };

        private void UpdateTypeButton() => TypeButton.IsEnabled = PickerList.SelectedItem is not PickerItem { IsFolder: true };

        private void PickerList_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateTypeButton();

        private void ToggleFolder(PickerItem item, bool? expand = null)
        {
            var expanded = expand ?? !item.IsExpanded;
            if (!item.IsFolder || expanded == item.IsExpanded || !_ready)
            {
                return;
            }

            _pickerState = _pickerState.SetExpanded(item.Folder!.Id, expanded);
            SavePickerState(reportFailure: false);
            RefreshTexts(item.Folder.Id);
            FocusSelectedRow();
        }

        private void FocusSelectedRow()
        {
            PickerList.UpdateLayout();
            PickerList.ScrollIntoView(PickerList.SelectedItem);
            (PickerList.ContainerFromItem(PickerList.SelectedItem) as ListViewItem)?.Focus(FocusState.Keyboard);
        }

        private void PickerList_Tapped(object sender, TappedRoutedEventArgs e)
        {
            if ((e.OriginalSource as FrameworkElement)?.DataContext is PickerItem { IsFolder: true } item)
            {
                e.Handled = true;
                ToggleFolder(item);
            }
        }

        // Left on a text in an open folder moves to the folder, so a second Left closes it.
        private bool TryNavigateFolder(global::Windows.System.VirtualKey key)
        {
            if (PickerList.SelectedItem is not PickerItem item)
            {
                return false;
            }

            var left = key == global::Windows.System.VirtualKey.Left;
            if (key is not (global::Windows.System.VirtualKey.Left or global::Windows.System.VirtualKey.Right) || IsModifierDown())
            {
                return false;
            }

            if (PickerList.FlowDirection == FlowDirection.RightToLeft)
            {
                left = !left;
            }

            if (item.IsFolder)
            {
                ToggleFolder(item, expand: !left);
                return true;
            }

            if (left && item.Row.IsIndented && Array.FindLastIndex(_items, Array.IndexOf(_items, item), candidate => candidate.IsFolder) is var index and >= 0)
            {
                PickerList.SelectedItem = _items[index];
                FocusSelectedRow();
                return true;
            }

            return false;
        }

        private void SavePickerState(bool reportFailure)
        {
            try
            {
                _pickerState.Save(_pickerStatePath);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                if (reportFailure)
                {
                    ShowError(exception, "PinFailed");
                }
                else
                {
                    ShowErrorLog(exception, "SavePickerStateFailed");
                }
            }
        }

        private void RecordUse(SavedText text)
        {
            if (!_closed)
            {
                _pickerState = _pickerState.RecordUse(text.Id);
                SavePickerState(reportFailure: false);
            }
        }

        private void ItemMenu_Opening(object? sender, object e)
        {
            _menuItem = PickerList.ItemFromContainer(_itemMenu.Target) as PickerItem;
            var pinned = _menuItem?.IsPinned == true;
            _pinItem.Text = GetString(pinned ? "UnpinMenuItem" : "PinMenuItem");
            ((FontIcon)_pinItem.Icon).Glyph = pinned ? "\uE77A" : "\uE718";
        }

        private void PinItem_Click(object sender, RoutedEventArgs e)
        {
            if (_menuItem is not { Text: { } text } item || !_ready)
            {
                return;
            }

            _pickerState = item.IsPinned ? _pickerState.Unpin(text.Id) : _pickerState.Pin(text.Id);
            SavePickerState(reportFailure: true);
            RefreshTexts(text.Id);
            FocusSelectedRow();
        }

        // Digits 1 to 9 type the text with that number. In the search box they do so only while it is empty, so a
        // search can still contain digits after its first character.
        private bool TryTypeNumber(global::Windows.System.VirtualKey key)
        {
            var index = key switch
            {
                >= global::Windows.System.VirtualKey.Number1 and <= global::Windows.System.VirtualKey.Number9 => key - global::Windows.System.VirtualKey.Number1,
                >= global::Windows.System.VirtualKey.NumberPad1 and <= global::Windows.System.VirtualKey.NumberPad9 => key - global::Windows.System.VirtualKey.NumberPad1,
                _ => -1,
            };
            if (index < 0 || _items.FirstOrDefault(item => item.Row.Number == index + 1) is not { } numbered || IsModifierDown())
            {
                return false;
            }

            PickerList.SelectedItem = numbered;
            TypeSelectedText((uint)key);
            return true;
        }

        private static bool IsModifierDown() =>
            new[] { global::Windows.System.VirtualKey.Shift, global::Windows.System.VirtualKey.Control, global::Windows.System.VirtualKey.Menu, global::Windows.System.VirtualKey.LeftWindows, global::Windows.System.VirtualKey.RightWindows }
                .Any(modifier => Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(modifier).HasFlag(global::Windows.UI.Core.CoreVirtualKeyStates.Down));

        private void PickerSearch_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (PickerSearch.Text.Length == 0 && TryTypeNumber(e.Key))
            {
                e.Handled = true;
            }
        }

        public static string SourceGlyph(string? sourceFileName) => sourceFileName is null ? "\uE765" : "\uE8A5";

        public static string SourceDescription(string? sourceFileName) => sourceFileName is null
            ? SharedResources.GetString("SourceManual")
            : string.Format(System.Globalization.CultureInfo.CurrentCulture, SharedResources.GetString("SourceImported"), sourceFileName);

        // The number is the key that types the row's text; rows after the ninth have none.
        public static string? NumberTip(string number) => number.Length == 0
            ? null
            : string.Format(System.Globalization.CultureInfo.CurrentCulture, SharedResources.GetString("TypeNumberTip"), number);

        public static string? RowIconTip(SavedText? text) => text is null ? null : SourceDescription(text.SourceFileName);

        public static string ChevronTip(bool expanded) => SharedResources.GetString(expanded ? "CollapseFolderTip" : "ExpandFolderTip");

        // Templated items otherwise expose the record's ToString() to assistive technology.
        private void PickerList_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            if (!args.InRecycleQueue && args.Item is PickerItem item)
            {
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(args.ItemContainer, item.Name);
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetAcceleratorKey(args.ItemContainer, item.Number);
                if (item.Text is { } text)
                {
                    var source = SourceDescription(text.SourceFileName);
                    Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(args.ItemContainer, item.Row.ShowsFolder ? Format("TextInFolder", source, item.FolderCaption) : source);
                    Microsoft.UI.Xaml.Automation.AutomationProperties.SetItemStatus(args.ItemContainer, item.IsPinned ? GetString("PinnedStatus") : string.Empty);
                    args.ItemContainer.ContextFlyout = _itemMenu;
                }
                else
                {
                    Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(args.ItemContainer, Format("FolderDetails", item.CountOrNumber));
                    Microsoft.UI.Xaml.Automation.AutomationProperties.SetItemStatus(args.ItemContainer, GetString(item.IsExpanded ? "FolderExpandedStatus" : "FolderCollapsedStatus"));
                    args.ItemContainer.ContextFlyout = null;
                }
            }
        }

        private void ApplyTheme()
        {
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "PowerToys", "settings.json");
            if (!File.Exists(path))
            {
                RootGrid.RequestedTheme = ElementTheme.Default;
                return;
            }

            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var settings = JsonDocument.Parse(stream);
            var theme = settings.RootElement.GetProperty("theme").GetString();
            RootGrid.RequestedTheme = theme?.ToLowerInvariant() switch
            {
                "dark" => ElementTheme.Dark,
                "light" => ElementTheme.Light,
                _ => ElementTheme.Default,
            };
        }

        public async void OpenPicker()
        {
            if (_playback is not null)
            {
                Report("Busy", InfoBarSeverity.Warning);
                return;
            }

            try
            {
                _target = null;
                _target = WindowsPlaybackTarget.Capture();
                if (!await EnsureLibraryAsync() || _closed || _playback is not null)
                {
                    if (!_closed)
                    {
                        this.Show();
                        Activate();
                    }

                    return;
                }

                ApplyTheme();
                PickerSearch.Text = string.Empty;
                RefreshTexts();
                RefreshPaused();
                StatusBar.IsOpen = false;
                this.Show();
                Activate();

                // On a cold start Runner received the shortcut and this process starts after the keys were released,
                // so Windows' foreground lock can keep the picker behind the destination app.
                ManagedCommon.WindowHelpers.BringToForeground(this.GetWindowHandle());
                PickerSearch.Focus(FocusState.Programmatic);
                Logger.LogInfo(TypeThatLog.Event("picker.open", ("texts", _texts.Length), ("paused", _paused is not null)));
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                ShowError(exception, "OpenPickerFailed");
                this.Show();
                Activate();
            }
        }

        private void Type_Click(object sender, RoutedEventArgs e) => TypeSelectedText(0);

        // Shows the paused text, or the next part of a text in parts, above the list. Forgets either once the text's
        // content changed or it was deleted.
        private void RefreshPaused()
        {
            var pausedText = _paused is null ? null : _texts.FirstOrDefault(item => item.Id == _paused.TextId);
            if (_paused?.CanResume(pausedText) == false)
            {
                _paused = null;
            }

            var nextText = _next is null ? null : _texts.FirstOrDefault(item => item.Id == _next.TextId);
            if (_next?.CanContinue(nextText) == false)
            {
                _next = null;
            }

            SavedText? text = null;
            var count = 1;
            var part = 0;
            if (_paused is { } paused && pausedText is not null)
            {
                text = pausedText;
                count = TextParts.Count(paused.Text);
                part = paused.Part;
                PausedBar.Title = count > 1 ? Format("PausedPartTitle", part + 1, count) : GetString("PausedBar/Title");
                PausedBar.Message = count > 1
                    ? Format("PausedPartMessage", text.Name, paused.TypedElements, paused.TotalElements, part + 1)
                    : Format("PausedMessage", text.Name, paused.TypedElements, paused.TotalElements);
                ResumeButton.Content = GetString("ResumeButton/Content");
            }
            else if (_next is { } next && nextText is not null)
            {
                text = nextText;
                count = next.Count;
                part = next.Next;
                PausedBar.Title = Format("PartNextTitle", part + 1, count);
                PausedBar.Message = part > 0 ? Format("PartNextMessage", text.Name, part, part + 1) : Format("PartFirstMessage", text.Name);
                ResumeButton.Content = Format("TypePartButton", part + 1);
            }

            PausedBar.IsOpen = text is not null;
            BackButton.Visibility = count > 1 ? Visibility.Visible : Visibility.Collapsed;
            BackButton.IsEnabled = part > 0;
            var backTip = text is not null && _shortcuts.HasBackShortcut(text.Id) && TextParts.BackShortcut(text) is { } back
                ? Format("BackShortcutTip", back.ToString().Replace(" + ", "+", StringComparison.Ordinal))
                : GetString("BackTip");
            ToolTipService.SetToolTip(BackButton, backTip);
        }

        private void PausedBar_CloseButtonClick(InfoBar sender, object args)
        {
            _paused = null;
            _next = null;
        }

        // The part of a text that types next, counted from 0: the paused part, the next part or else the first.
        private int CurrentPart(SavedText text) =>
            _paused is { } paused && paused.CanResume(text) ? paused.Part
            : _next is { } next && next.CanContinue(text) ? next.Next
            : 0;

        // Moves back one part without typing. Going back from a paused part forgets the pause.
        private void GoBack(SavedText text, string source)
        {
            var current = CurrentPart(text);
            if (current > 0)
            {
                _paused = null;
                _next = new PartPosition(text.Id, text.Text, current - 1);
                Logger.LogInfo(TypeThatLog.Event("typing.part", ("source", source), ("textId", text.Id), ("next", current), ("parts", _next.Count)));
            }
        }

        private void Back_Click(object sender, RoutedEventArgs e)
        {
            if (_playback is null && (_paused?.TextId ?? _next?.TextId) is Guid id && _texts.FirstOrDefault(item => item.Id == id) is SavedText text)
            {
                GoBack(text, "picker");
            }

            RefreshPaused();
            if (!BackButton.IsEnabled)
            {
                ResumeButton.Focus(FocusState.Keyboard);
            }
        }

        private async void ActivateBackShortcut(int id)
        {
            if (_playback is not null)
            {
                Report("Busy", InfoBarSeverity.Warning);
                return;
            }

            if (await EnsureLibraryAsync() && _playback is null && _shortcuts.FindBack(id) is SavedText text)
            {
                GoBack(text, "shortcut");
                RefreshPaused();
            }
        }

        // Resume types the rest of the paused text or part; for a text in parts that isn't paused, it types the next part.
        private async void Resume_Click(object sender, RoutedEventArgs e)
        {
            if (_playback is not null)
            {
                Report("Busy", InfoBarSeverity.Warning);
                return;
            }

            if (_target is null)
            {
                Report("ProblemNoTextField", InfoBarSeverity.Warning);
                return;
            }

            var paused = _paused;
            var next = _next;
            var loaded = _library is not null;
            if (paused is null && next is null)
            {
                RefreshPaused();
                return;
            }

            if (await EnsureLibraryAsync() && _playback is null && loaded)
            {
                var id = paused?.TextId ?? next!.TextId;
                var text = _texts.FirstOrDefault(item => item.Id == id);

                // A keyboard-activated button clicks on Enter key-down, so wait for its release.
                if (paused is not null && ReferenceEquals(_paused, paused) && paused.CanResume(text))
                {
                    await TypeTextAsync(text!, (uint)global::Windows.System.VirtualKey.Enter, paused.TypedElements, "resume", paused.Part);
                }
                else if (paused is null && next is not null && ReferenceEquals(_next, next) && next.CanContinue(text))
                {
                    await TypeTextAsync(text!, (uint)global::Windows.System.VirtualKey.Enter, 0, "picker", next.Next);
                }
                else
                {
                    RefreshPaused();
                    Report("PausedTextChanged", InfoBarSeverity.Warning);
                }
            }
            else if (_ready)
            {
                Report("SelectionChanged", InfoBarSeverity.Warning);
            }
        }

        // activationKey is the key that started typing (Enter in the picker, none for the button). Its release is
        // awaited before the interruption monitor starts, so that key's own key-up is not treated as user input.
        private async void TypeSelectedText(uint activationKey)
        {
            if (_playback is not null)
            {
                Report("Busy", InfoBarSeverity.Warning);
                return;
            }

            if (_target is null)
            {
                Report("ProblemNoTextField", InfoBarSeverity.Warning);
                return;
            }

            if (PickerList.SelectedItem is not PickerItem { Text: { } text })
            {
                Report("ChooseText", InfoBarSeverity.Warning);
                return;
            }

            var loaded = _library is not null;
            if (await EnsureLibraryAsync() && _playback is null && loaded && _texts.Contains(text))
            {
                await TypeTextAsync(text, activationKey, 0, "picker", CurrentPart(text));
            }
            else if (_ready)
            {
                Report("SelectionChanged", InfoBarSeverity.Warning);
            }
        }

        private async void ActivateTextShortcut(int id)
        {
            if (_playback is not null)
            {
                Report("Busy", InfoBarSeverity.Warning);
                return;
            }

            try
            {
                var target = WindowsPlaybackTarget.Capture();
                if (await EnsureLibraryAsync() && _playback is null && _shortcuts.Find(id) is SavedText text)
                {
                    _target = target;

                    // The shortcut of a paused text resumes it, and that of a text in parts types its next part; any other
                    // text starts from the beginning.
                    var resumeFrom = _paused is { } paused && paused.CanResume(text) ? paused.TypedElements : 0;
                    await TypeTextAsync(text, text.Shortcut?.Key ?? 0, resumeFrom, "shortcut", CurrentPart(text));
                }
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                ShowError(exception, "TypingFailed");
                this.Show();
                Activate();
            }
        }

        // resumeFrom is the number of text elements already typed by a paused run of the same text, or 0 to start over.
        // source names what started the run in the log: picker, resume or shortcut. part is the part of a text in
        // parts to type, counted from 0; a text without parts has only part 0.
        private async Task TypeTextAsync(SavedText text, uint activationKey, int resumeFrom, string source, int part = 0)
        {
            var parts = TextParts.Split(text.Text);
            part = Math.Clamp(part, 0, parts.Length - 1);
            var typing = text with { Text = parts[part] };
            var progress = new PlaybackProgress { TypedElements = resumeFrom };
            if (resumeFrom == 0)
            {
                _paused = null;
            }

            var started = false;
            var timer = Stopwatch.StartNew();
            try
            {
                using var cancellation = new CancellationTokenSource();
                _playback = cancellation;
                var target = _target ?? throw new TypeThatProblemException(TypeThatProblemException.Kind.NoTextField);
                this.Hide();
                if (!target.Restore())
                {
                    throw new TypeThatProblemException(TypeThatProblemException.Kind.DestinationChanged);
                }

                // Give the restored window up to a second to refocus the captured field; if it doesn't, the strict
                // target validation below reports the actual problem.
                for (var attempt = 0; attempt < 50 && !await Task.Run(target.HasCapturedFieldFocus, cancellation.Token); attempt++)
                {
                    await Task.Delay(20, cancellation.Token);
                }

                for (var attempt = 0; !WindowsPlaybackTarget.ActivationModifiersReleased(activationKey); attempt++)
                {
                    if (attempt == 100)
                    {
                        throw new TypeThatProblemException(TypeThatProblemException.Kind.ReleaseShortcut);
                    }

                    await Task.Delay(20, cancellation.Token);
                }

                using var interruption = new InputInterruptionMonitor(driveTyping: text.KeyDriven);
                _interruption = interruption;
                target.MonitorInterruption(interruption);
                _interruptTimer.Start();
                started = true;

                // Typing a part of a text in parts makes it the text whose parts the picker shows.
                _next = parts.Length > 1 ? new PartPosition(text.Id, text.Text, part) : null;
                (string Key, object? Value)[] fields =
                [
                    ("source", source),
                    ("textId", text.Id),
                    ("from", resumeFrom),
                    ("total", new System.Globalization.StringInfo(TypingPlan.GetTypedText(typing.Text)).LengthInTextElements),
                    ("wpm", text.WordsPerMinute),
                    ("mode", text.KeyDriven ? "keys" : "timed"),
                ];
                Logger.LogInfo(TypeThatLog.Event("typing.start", parts.Length > 1 ? [.. fields, ("part", part + 1), ("parts", parts.Length)] : fields));
                Func<CancellationToken, Task>? nextKeyPress = text.KeyDriven ? interruption.WaitForKeyPressAsync : null;
                await Task.Run(() => _engine.PlayAsync(typing, target, progress, nextKeyPress, cancellation.Token), cancellation.Token);
                _paused = null;
                _next = PartPosition.After(text, part);
                RecordUse(text);
                Logger.LogInfo(TypeThatLog.Event("typing.finish", ("textId", text.Id), ("typed", progress.TypedElements), ("duration", timer.Elapsed)));
                if (_next is not null)
                {
                    ReportMessage(Format("PartFinished", part + 1, parts.Length));
                }
                else
                {
                    Report("Finished");
                }
            }
            catch (Exception exception) when (IsPause(exception, progress, resumeFrom))
            {
                // Input or a focus change pauses typing; keep the position so the text can resume there.
                _paused = PausedTyping.After(text, progress.TypedElements, part);
                StopPart(part);
                if (started)
                {
                    RecordUse(text);
                }

                Logger.LogInfo(TypeThatLog.Event(
                    _paused is null ? "typing.stop" : "typing.pause",
                    ("textId", text.Id),
                    ("typed", progress.TypedElements),
                    ("reason", StopReason(exception)),
                    ("duration", timer.Elapsed)));
                Report(_paused is null ? "Stopped" : "Paused");
            }
            catch (OperationCanceledException exception)
            {
                _paused = null;
                StopPart(part);
                if (started)
                {
                    RecordUse(text);
                }

                Logger.LogInfo(TypeThatLog.Event(
                    "typing.stop",
                    ("textId", text.Id),
                    ("typed", progress.TypedElements),
                    ("reason", StopReason(exception)),
                    ("duration", timer.Elapsed)));
                Report("Stopped");
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                // A refused resume keeps its position; a failure after typing more can't be resumed reliably.
                if (progress.TypedElements != resumeFrom)
                {
                    _paused = null;
                }

                if (exception is TypeThatProblemException problem)
                {
                    Logger.LogWarning(TypeThatLog.Event("typing.refuse", ("textId", text.Id), ("source", source), ("reason", problem.Problem), ("typed", progress.TypedElements)));
                    Report(problem.ResourceKey, InfoBarSeverity.Error);
                }
                else
                {
                    ShowError(exception, "TypingFailed", ("textId", text.Id), ("source", source), ("typed", progress.TypedElements), ("started", started));
                }

                this.Show();
                Activate();
            }
            finally
            {
                if (!_closed)
                {
                    _interruptTimer.Stop();
                    RefreshPaused();
                }

                _interruption = null;
                _playback = null;
            }
        }

        // A stopped part types again from its start, so the picker keeps showing it, unless it was the first part. A pause
        // keeps the position too, for after the pause is closed.
        private void StopPart(int part)
        {
            if (part == 0 && _paused is null)
            {
                _next = null;
            }
        }

        // Escape stops typing for good. Other input, or focus leaving the field once this run has typed something, only
        // pauses it.
        private bool IsPause(Exception exception, PlaybackProgress progress, int resumeFrom) =>
            _interruption?.StopRequested != true &&
            (exception is OperationCanceledException || (exception is TypeThatProblemException && progress.TypedElements > resumeFrom));

        private string StopReason(Exception exception) =>
            exception is TypeThatProblemException problem ? problem.Problem.ToString()
            : _closed ? "Closed"
            : _interruption?.StopRequested == true ? "Escape"
            : _interruption?.IdleTimedOut == true ? "Idle"
            : _interruption?.Interrupted == true ? "Input"
            : _target?.IsCurrent() == false ? "FocusChanged"
            : "Canceled";

        private void Manage_Click(object sender, RoutedEventArgs e) => ShowEditor();

        public void ShowEditor()
        {
            try
            {
                this.Hide();
                var runner = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "PowerToys.exe"));
                using var process = Process.Start(new ProcessStartInfo(runner, "--open-settings=TypeThat") { UseShellExecute = false, CreateNoWindow = true });
                if (process is null)
                {
                    throw new InvalidOperationException("PowerToys Settings could not be opened.");
                }
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                ShowError(exception, "OpenSettingsFailed");
                this.Show();
                Activate();
            }
        }

        public void Shutdown()
        {
            _shutdownRequested = true;
            Close();
        }

        private void PickerList_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == global::Windows.System.VirtualKey.Down && ReferenceEquals(sender, PickerSearch) && PickerList.Items.Count > 0)
            {
                e.Handled = true;
                PickerList.Focus(FocusState.Keyboard);
                PickerList.SelectedIndex = 0;
            }
            else if (ReferenceEquals(sender, PickerList) && TryTypeNumber(e.Key))
            {
                e.Handled = true;
            }
            else if (ReferenceEquals(sender, PickerList) && TryNavigateFolder(e.Key))
            {
                e.Handled = true;
            }
            else if (e.Key is global::Windows.System.VirtualKey.Enter or global::Windows.System.VirtualKey.Space &&
                PickerList.SelectedItem is PickerItem { IsFolder: true } folder && (ReferenceEquals(sender, PickerList) || e.Key == global::Windows.System.VirtualKey.Enter))
            {
                e.Handled = true;
                ToggleFolder(folder);
            }
            else if (e.Key == global::Windows.System.VirtualKey.Enter)
            {
                e.Handled = true;
                TypeSelectedText((uint)global::Windows.System.VirtualKey.Enter);
            }
            else if (e.Key == global::Windows.System.VirtualKey.Escape)
            {
                e.Handled = true;
                this.Hide();
                _target?.Restore();
            }
        }

        private void PickerSearch_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_ready)
            {
                RefreshTexts();
            }
        }

        private void Window_Closed(object sender, WindowEventArgs args)
        {
            _closed = true;
            _playback?.Cancel();
            _interruptTimer.Stop();
            _libraryTimer.Stop();
            _interruption?.Dispose();
            _interruption = null;
            _messageHook.Dispose();
            _shortcuts.Dispose();
            if (_hotkeyRegistered)
            {
                WindowsPlaybackTarget.UnregisterPickerShortcut(this.GetWindowHandle());
            }
        }
    }
}
