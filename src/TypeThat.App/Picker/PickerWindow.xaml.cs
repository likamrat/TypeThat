// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Automation;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Microsoft.Windows.ApplicationModel.Resources;
using TypeThat.Core;
using TypeThat.Data;
using TypeThat.Windows;
using Windows.Win32;
using Windows.Win32.Foundation;
using WinUIEx;
using WinUIEx.Messaging;

namespace TypeThat.App.Picker
{
    [SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The native window owns its lifetime; Window_Closed releases the message hook and cancels playback.")]
    public sealed partial class PickerWindow : WindowEx
    {
        private readonly AppData _data;
        private readonly Action _showEditor;
        private static readonly ResourceLoader SharedResources = new(ResourceLoader.GetDefaultResourceFilePath(), "Picker");
        private readonly PlaybackEngine _engine = new();
        private readonly WindowMessageMonitor _messageHook;
        private readonly PickerShortcuts _shortcuts;
        private readonly DispatcherTimer _interruptTimer = new() { Interval = TimeSpan.FromMilliseconds(25) };
        private readonly DispatcherTimer _focusTimer = new() { Interval = TimeSpan.FromMilliseconds(150) };
        private readonly string _pickerStatePath;
        private readonly MenuFlyout _itemMenu = new();
        private readonly MenuFlyoutItem _pinItem = new() { Icon = new FontIcon() };
        private PickerState _pickerState;
        private PickerItem? _menuItem;
        private SavedText[] _texts = [];
        private TextFolder[] _folders = [];
        private PickerItem[] _items = [];
        private int _revision;
        private WindowsPlaybackTarget? _target;
        private CancellationTokenSource? _playback;
        private InputInterruptionMonitor? _interruption;
        private PausedTyping? _paused;
        private PartPosition? _next;
        private bool _ready;
        private bool _closed;
        private bool _shutdownRequested;

        internal event Action<AppMessage>? Warning;

        internal event Action? Released;

        // Someone is choosing or typing a text. A paused text or one with parts left isn't finished either.
        internal bool InUse => AppWindow.IsVisible || _playback is not null || _paused is not null || _next is not null;

        public PickerWindow(AppData data, Action showEditor)
        {
            InitializeComponent();
            _data = data;
            _showEditor = showEditor;
            _pickerStatePath = Path.Combine(data.DataDirectory, "picker.json");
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

            // By default the system-drawn window buttons keep the colors of the theme the app started in.
            AppWindow.TitleBar.PreferredTheme = TitleBarTheme.UseDefaultAppMode;
            _shortcuts = PickerShortcuts.ForWindow(this.GetWindowHandle());
            _messageHook = new WindowMessageMonitor(this);
            _messageHook.WindowMessageReceived += (_, args) =>
            {
                const uint HotKey = 0x0312;
                if (args.Message.MessageId == HotKey && _shortcuts.Find((int)args.Message.WParam) is { } action)
                {
                    args.Handled = true;
                    ActivateShortcut((int)args.Message.WParam, action);
                }
            };
            _interruptTimer.Tick += (_, _) =>
            {
                if (_interruption is not null && (_interruption.Interrupted || _target?.IsCurrent() != true))
                {
                    _playback?.Cancel();
                }
            };
            _focusTimer.Tick += CheckFieldFocus;

            AppWindow.Closing += (_, args) =>
            {
                if (!_shutdownRequested)
                {
                    args.Cancel = true;
                    Dismiss();
                }
            };
            AppWindow.Changed += (_, args) =>
            {
                if (args.DidVisibilityChange)
                {
                    Released?.Invoke();
                }
            };
            Closed += Window_Closed;
        }

        private static string GetString(string key) => SharedResources.GetString(key);

        // During a start delay or while waiting for keys there may be no output to
        // revalidate focus. Don't block the thread that handles the input hooks.
        private async void CheckFieldFocus(object? sender, object args)
        {
            _focusTimer.Stop();
            var current = _playback;
            if (current is null || _target is not { } target)
            {
                return;
            }

            bool focused;
            try
            {
                focused = await Task.Run(target.HasCapturedFieldFocus);
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                _data.Log("typing.failed");
                focused = false;
            }

            if (!_closed && current == _playback && _interruption is not null)
            {
                if (focused)
                {
                    _focusTimer.Start();
                }
                else
                {
                    current.Cancel();
                }
            }
        }

        private void Report(string key, InfoBarSeverity severity = InfoBarSeverity.Informational) =>
            Report(AppMessage.Fixed(GetString, key), severity);

        private void Report(AppMessage message, InfoBarSeverity severity)
        {
            if (!_closed && !AppWindow.IsVisible && severity is InfoBarSeverity.Warning or InfoBarSeverity.Error)
            {
                Warning?.Invoke(message);
                return;
            }

            ShowStatus(message.Text, severity);
        }

        private void ShowStatus(string message, InfoBarSeverity severity = InfoBarSeverity.Informational)
        {
            if (_closed)
            {
                return;
            }

            StatusBar.Message = message;
            StatusBar.Severity = severity;
            StatusBar.IsOpen = true;
        }

        private string Format(string key, params object[] values) =>
            string.Format(System.Globalization.CultureInfo.CurrentCulture, GetString(key), values);

        private static bool IsExpectedError(Exception exception) =>
            exception is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or ArgumentException or
                InvalidOperationException or Win32Exception or ElementNotAvailableException or COMException;

        private void ShowError(Exception exception, string fallback) =>
            Report(AppMessage.ForError(GetString, exception, fallback), InfoBarSeverity.Error);

        public bool IsShortcutAvailable(TextShortcut shortcut) => _shortcuts.IsAvailable(shortcut);

        public bool ShortcutsPaused => _shortcuts.Paused;

        public bool CanToggleShortcuts => !_closed && !_shutdownRequested &&
            _shortcuts.CanToggle(_playback is not null, AppWindow.IsVisible);

        public bool ShortcutRegistrationFailed { get; private set; }

        public bool TrySetShortcutsPaused(bool paused)
        {
            if (!CanToggleShortcuts)
            {
                return false;
            }

            _shortcuts.Paused = paused;
            ApplyShortcuts();
            return !ShortcutRegistrationFailed;
        }

        public IDisposable SuspendShortcuts(bool forEditor = false)
        {
            _playback?.Cancel();
            return _shortcuts.Suspend(forEditor, ApplyShortcuts);
        }

        private bool CanActivate => !_closed && !_shortcuts.Suspended;

        private void ApplyShortcuts()
        {
            if (_closed)
            {
                return;
            }

            try
            {
                var conflicts = _shortcuts.Apply(_data.PickerShortcut, _ready ? _texts : []);
                ShortcutRegistrationFailed = conflicts.Count > 0;
                if (ShortcutRegistrationFailed)
                {
                    _data.Log("shortcut.conflict");
                    Report(conflicts.Any(action => action.Text is null)
                        ? AppMessage.ForShortcut(GetString, "PickerShortcutInUse", _data.PickerShortcut)
                        : AppMessage.Fixed(GetString, "ProblemShortcutInUse"), InfoBarSeverity.Warning);
                }
            }
            catch (Win32Exception)
            {
                ShortcutRegistrationFailed = true;
                _data.Log("shortcut.failed");
                Report("ShortcutUpdateFailed", InfoBarSeverity.Error);
            }
        }

        public async Task ReloadLibraryAsync()
        {
            if (_closed)
            {
                return;
            }

            await EnsureLibraryAsync();
        }

        private async Task<bool> EnsureLibraryAsync()
        {
            var revision = ++_revision;
            try
            {
                var next = await Task.Run(() => _data.Store.ReadForPlaybackAsync());
                if (_closed || revision != _revision)
                {
                    return false;
                }

                var changed = !_ready || !_texts.SequenceEqual(next.Texts) || !_folders.SequenceEqual(next.Folders);
                _ready = true;
                _texts = next.Texts;
                _folders = next.Folders;
                ApplyShortcuts();
                if (changed)
                {
                    var selected = PickerList.SelectedItem is PickerItem item ? item.Text?.Id ?? item.Folder?.Id : null;
                    var pruned = _pickerState.Prune(_texts, _folders);
                    if (pruned.Pinned.Length != _pickerState.Pinned.Length || pruned.Recent.Length != _pickerState.Recent.Length ||
                        pruned.Expanded.Length != _pickerState.Expanded.Length)
                    {
                        _pickerState = pruned;
                        SavePickerState(reportFailure: false);
                    }

                    RefreshTexts(selected);
                    RefreshPaused();
                }

                return CanActivate;
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                if (!_closed && revision == _revision)
                {
                    _ready = false;
                    _texts = [];
                    _folders = [];
                    _items = [];
                    PickerList.ItemsSource = null;
                    UpdateEmptyMessage();
                    UpdateTypeButton();
                    ApplyShortcuts();
                    _data.Log("picker.library.failed");
                    ShowError(exception, "LoadTextsFailed");
                }

                return false;
            }
        }

        private void RefreshTexts(Guid? selected = null)
        {
            var groups = PickerLayout.Build(_pickerState, _texts, _folders, PickerSearch.Text)
                .Select(group => new PickerItemGroup(group, GroupHeader(group)))
                .ToArray();
            _items = groups.SelectMany(group => group).ToArray();
            PickerList.ItemsSource = new CollectionViewSource { Source = groups, IsSourceGrouped = true }.View;
            if (_items.Length > 0)
            {
                // A text can be listed twice, among pinned and recent texts and in its folder; keep the first.
                PickerList.SelectedItem = _items.FirstOrDefault(item => (item.Text?.Id ?? item.Folder?.Id) == selected) ?? _items[0];
            }

            UpdateEmptyMessage();
            UpdateTypeButton();
        }

        private void UpdateEmptyMessage()
        {
            var empty = _ready && _items.Length == 0;
            PickerList.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
            var message = empty ? GetString(_texts.Length == 0 ? "PickerEmpty" : "PickerNoMatches") : string.Empty;
            if (message == PickerEmptyMessage.Text)
            {
                return;
            }

            PickerEmptyMessage.Text = message;
            PickerEmptyMessage.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
            if (AppWindow.IsVisible)
            {
                AnnounceEmptyMessage();
            }
        }

        private void AnnounceEmptyMessage()
        {
            if (PickerEmptyMessage.Visibility == Visibility.Visible)
            {
                FrameworkElementAutomationPeer.CreatePeerForElement(PickerEmptyMessage)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            }
        }

        private void Footer_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            // The search box spans the available width even when the horizontal panel overflows.
            var width = TypeButton.ActualWidth + PickerFooter.Spacing + ManageButton.ActualWidth;
            PickerFooter.Orientation = width > PickerSearch.ActualWidth ? Orientation.Vertical : Orientation.Horizontal;
        }

        private string GroupHeader(PickerGroup group) => group.Kind switch
        {
            PickerGroupKind.AllTexts => GetString("AllTextsHeader"),
            PickerGroupKind.NoFolder => GetString("NoFolderHeader"),
            _ => group.Folder?.Name ?? string.Empty,
        };

        private void UpdateTypeButton() => TypeButton.IsEnabled = PickerList.SelectedItem is PickerItem { Text: not null };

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
                _data.Log("picker.state.failed");
                if (reportFailure)
                {
                    ShowError(exception, "PinFailed");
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
            else if (e.Key == global::Windows.System.VirtualKey.Down && PickerList.Items.Count > 0 && !IsModifierDown())
            {
                // The box handles Down itself unless its caret is at the end, so KeyDown is too late.
                e.Handled = true;
                PickerList.Focus(FocusState.Keyboard);
                PickerList.SelectedIndex = 0;
            }
        }

        public static string SourceGlyph(string? sourceFileName) => sourceFileName is null ? "\uE765" : "\uE8A5";

        public static string SourceDescription(string? sourceFileName) => sourceFileName is null
            ? GetString("SourceManual")
            : string.Format(System.Globalization.CultureInfo.CurrentCulture, GetString("SourceImported"), sourceFileName);

        public static string? NumberTip(string number) => number.Length == 0
            ? null
            : string.Format(System.Globalization.CultureInfo.CurrentCulture, GetString("TypeNumberTip"), number);

        public static string? RowIconTip(SavedText? text) => text is null ? null : SourceDescription(text.SourceFileName);

        public static string ChevronTip(bool expanded) => GetString(expanded ? "CollapseFolderTip" : "ExpandFolderTip");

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
                    var parent = item.Folder?.Name ?? (item.Row.IsIndented ? GetString("NoFolderHeader") : null);
                    Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(args.ItemContainer, parent is null ? source : Format("TextInFolder", source, parent));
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

        private void Dismiss()
        {
            _playback?.Cancel();
            this.Hide();
            _target?.Restore();
            _target = null;
        }

        private void RootGrid_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == global::Windows.System.VirtualKey.Escape && !_itemMenu.IsOpen)
            {
                e.Handled = true;
                Dismiss();
            }
        }

        private async void ActivateShortcut(int id, ShortcutAction action)
        {
            if (!CanActivate || _playback is not null)
            {
                return;
            }

            using var cancellation = new CancellationTokenSource();
            _playback = cancellation;
            try
            {
                // Capture before showing any TypeThat window or awaiting disk I/O.
                var target = action.Back ? null : WindowsPlaybackTarget.Capture();
                if (!await EnsureLibraryAsync() || cancellation.IsCancellationRequested)
                {
                    return;
                }

                if (_shortcuts.Find(id) != action ||
                    (action.Text is { } bound && !_texts.Contains(bound)) ||
                    (action.Text is null && action.Shortcut != _data.PickerShortcut))
                {
                    Report("SelectionChanged", InfoBarSeverity.Warning);
                    return;
                }

                if (action.Back && action.Text is { } previous)
                {
                    GoBack(previous);
                    RefreshPaused();
                    return;
                }

                // A digit shortcut must not auto-repeat into the numbered picker rows.
                if (action.Text is null)
                {
                    await PlaybackActivation.WaitForReleaseAsync(action.Shortcut.Key, WindowsPlaybackTarget.ActivationModifiersReleased, cancellation.Token);
                    if (_shortcuts.Find(id) != action)
                    {
                        Report("SelectionChanged", InfoBarSeverity.Warning);
                        return;
                    }
                }

                if (target is null || !target.HasCapturedFieldFocus())
                {
                    throw new TypeThatProblemException(TypeThatProblemException.Kind.DestinationChanged);
                }

                _target = target;
                if (action.Text is { } text)
                {
                    if (AppWindow.IsVisible)
                    {
                        this.Hide();
                    }

                    var resumeFrom = _paused is { } paused && paused.CanResume(text) ? paused.TypedElements : 0;
                    await TypeTextAsync(text, action.Shortcut.Key, resumeFrom, CurrentPart(text), cancellation.Token, direct: true);
                    return;
                }

                PickerSearch.Text = string.Empty;
                RefreshTexts();
                RefreshPaused();
                StatusBar.IsOpen = false;
                this.Show();
                Activate();

                this.SetForegroundWindow();
                PickerSearch.Focus(FocusState.Programmatic);
                AnnounceEmptyMessage();
                _data.Log("picker.open");
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                _data.Log("typing.stop");
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                _data.Log("picker.failed");
                ShowError(exception, "OpenPickerFailed");
            }
            finally
            {
                _playback = null;
                Released?.Invoke();
            }
        }

        // Click can fire on Enter key-down, before the button's activation key is released.
        private void Type_Click(object sender, RoutedEventArgs e) => TypeSelectedText((uint)global::Windows.System.VirtualKey.Enter);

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
            Released?.Invoke();
        }

        // The part of a text that types next, counted from 0: the paused part, the next part or else the first.
        private int CurrentPart(SavedText text) =>
            _paused is { } paused && paused.CanResume(text) ? paused.Part
            : _next is { } next && next.CanContinue(text) ? next.Next
            : 0;

        // Moves back one part without typing. Going back from a paused part forgets the pause.
        private void GoBack(SavedText text)
        {
            var current = CurrentPart(text);
            if (current > 0)
            {
                _paused = null;
                _next = new PartPosition(text.Id, text.Text, current - 1);
                _data.Log("typing.part");
            }
        }

        private void Back_Click(object sender, RoutedEventArgs e)
        {
            if (_playback is null && (_paused?.TextId ?? _next?.TextId) is Guid id && _texts.FirstOrDefault(item => item.Id == id) is SavedText text)
            {
                GoBack(text);
            }

            RefreshPaused();
            if (!BackButton.IsEnabled)
            {
                ResumeButton.Focus(FocusState.Keyboard);
            }
        }

        private void Resume_Click(object sender, RoutedEventArgs e) => TypeSelectedText((uint)global::Windows.System.VirtualKey.Enter, resume: true);

        private async void TypeSelectedText(uint activationKey, bool resume = false)
        {
            if (_playback is not null || !CanActivate)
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
            var selected = (PickerList.SelectedItem as PickerItem)?.Text;
            if (!resume && selected is null)
            {
                Report("ChooseText", InfoBarSeverity.Warning);
                return;
            }

            using var cancellation = new CancellationTokenSource();
            _playback = cancellation;
            try
            {
                if (!await EnsureLibraryAsync() || cancellation.IsCancellationRequested)
                {
                    return;
                }

                if (resume)
                {
                    var current = _texts.FirstOrDefault(item => item.Id == (paused?.TextId ?? next?.TextId));
                    if (current is null || paused != _paused || next != _next)
                    {
                        Report("PausedTextChanged", InfoBarSeverity.Warning);
                        return;
                    }

                    await TypeTextAsync(current, activationKey, paused?.TypedElements ?? 0, CurrentPart(current), cancellation.Token);
                }
                else if (selected is not null && selected == (PickerList.SelectedItem as PickerItem)?.Text && _texts.Contains(selected))
                {
                    await TypeTextAsync(selected, activationKey, 0, CurrentPart(selected), cancellation.Token);
                }
                else
                {
                    Report("SelectionChanged", InfoBarSeverity.Warning);
                }
            }
            finally
            {
                _playback = null;
                Released?.Invoke();
            }
        }

        private async Task TypeTextAsync(SavedText text, uint activationKey, int resumeFrom, int part, CancellationToken token, bool direct = false)
        {
            var parts = TextParts.Split(text.Text);
            part = Math.Clamp(part, 0, parts.Length - 1);
            var typing = text with { Text = parts[part] };
            var progress = new PlaybackProgress { TypedElements = resumeFrom };
            var started = false;
            try
            {
                var target = _target ?? throw new TypeThatProblemException(TypeThatProblemException.Kind.NoTextField);
                var revision = _revision;

                // Keep the picker in front until Enter/digit is up. Otherwise key repeat
                // can reach the destination before the first character.
                await PlaybackActivation.WaitForReleaseAsync(activationKey, WindowsPlaybackTarget.ActivationModifiersReleased, token);
                if (revision != _revision || !CanActivate)
                {
                    Report("SelectionChanged", InfoBarSeverity.Warning);
                    return;
                }

                if (direct)
                {
                    if (!target.HasCapturedFieldFocus())
                    {
                        throw new TypeThatProblemException(TypeThatProblemException.Kind.DestinationChanged);
                    }
                }
                else
                {
                    if (!AppWindow.IsVisible || PInvoke.GetForegroundWindow() != (HWND)this.GetWindowHandle())
                    {
                        throw new TypeThatProblemException(TypeThatProblemException.Kind.DestinationChanged);
                    }

                    this.Hide();
                    if (!target.Restore())
                    {
                        throw new TypeThatProblemException(TypeThatProblemException.Kind.DestinationChanged);
                    }
                }

                using var interruption = new InputInterruptionMonitor(driveTyping: text.KeyDriven);
                _interruption = interruption;
                target.MonitorInterruption(interruption);
                if (!direct)
                {
                    await PlaybackActivation.ConfirmFocusAsync(target.HasCapturedFieldFocus, token);
                }

                if (revision != _revision || !CanActivate)
                {
                    Report("SelectionChanged", InfoBarSeverity.Warning);
                    return;
                }

                _interruptTimer.Start();
                _focusTimer.Start();
                started = true;
                if (!PlaybackActivation.IsResuming(_paused, text, resumeFrom))
                {
                    _paused = null;
                }

                _next = parts.Length > 1 ? new PartPosition(text.Id, text.Text, part) : null;
                _data.Log("typing.start");
                Func<CancellationToken, Task>? nextKeyPress = text.KeyDriven ? interruption.WaitForKeyPressAsync : null;
                await Task.Run(() => _engine.PlayAsync(typing, target, progress, nextKeyPress, token), token);
                _paused = null;
                _next = PartPosition.After(text, part);
                RecordUse(text);
                _data.Log("typing.finish");
                if (_next is not null)
                {
                    ShowStatus(Format("PartFinished", part + 1, parts.Length));
                }
                else
                {
                    Report("Finished");
                }
            }
            catch (Exception exception) when (PlaybackActivation.IsInterruption(exception, progress))
            {
                // Bringing the editor forward suspends global shortcuts, not the user's progress.
                _paused = started ? PlaybackActivation.PauseAfterInterruption(
                    text, progress.TypedElements, part, _closed, _interruption?.StopRequested == true) : null;
                StopPart(part);
                if (started)
                {
                    RecordUse(text);
                }

                _data.Log(_paused is null ? "typing.stop" : "typing.pause");
                Report(_paused is null ? "Stopped" : "Paused");
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                // A refused resume keeps its position; a failure after typing more can't be resumed reliably.
                if (progress.TypedElements != resumeFrom)
                {
                    _paused = null;
                }

                _data.Log(exception is TypeThatProblemException ? "typing.refused" : "typing.failed");
                ShowError(exception, "TypingFailed");
            }
            finally
            {
                if (!_closed)
                {
                    _interruptTimer.Stop();
                    _focusTimer.Stop();
                    RefreshPaused();
                }

                _interruption = null;
                if (_closed || !AppWindow.IsVisible)
                {
                    _target = null;
                }
            }
        }

        // Keep later parts available for replay even after a pause is dismissed.
        private void StopPart(int part)
        {
            if (part == 0 && _paused is null)
            {
                _next = null;
            }
        }

        private void Manage_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                this.Hide();
                _playback?.Cancel();
                _target = null;
                _showEditor();
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                _data.Log("picker.failed");
                ShowError(exception, "OpenSettingsFailed");
            }
        }

        public void Shutdown()
        {
            _shutdownRequested = true;
            Close();
        }

        private void PickerList_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (ReferenceEquals(sender, PickerList) && TryTypeNumber(e.Key))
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
            _focusTimer.Stop();
            _messageHook.Dispose();
            _shortcuts.Dispose();
        }
    }
}
