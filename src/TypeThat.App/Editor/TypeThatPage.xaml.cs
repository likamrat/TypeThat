// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

#nullable disable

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
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.Windows.ApplicationModel.Resources;
using TypeThat.App.Picker;
using TypeThat.Core;
using TypeThat.Data;
using TypeThat.Windows;
using Windows.Globalization.NumberFormatting;

namespace TypeThat.App.Editor
{
    [SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "Page_Unloaded releases the window subscription; preview cancellation is owned by its async operation.")]
    public sealed partial class TypeThatPage : Page
    {
        private static readonly TimeSpan StatusDisplayTime = TimeSpan.FromSeconds(5);
        private static readonly TimeSpan ActionStatusDisplayTime = TimeSpan.FromSeconds(7);
        private static readonly TimeSpan StatusFadeTime = TimeSpan.FromMilliseconds(300);

        private static readonly ResourceLoader EditorStrings = new(ResourceLoader.GetDefaultResourceFilePath(), "Editor");
        private readonly AppData _data;
        private readonly Window _window;
        private readonly PickerWindow _picker;
        private readonly UpdateCheck _updates;
        private readonly DispatcherTimer _statusTimer = new() { Interval = StatusDisplayTime };
        private readonly PlaybackEngine _engine = new();
        private readonly TypingTimer _previewTimer = new();
        private readonly HashSet<Guid> _expandedFolders = [];
        private readonly HashSet<global::Windows.System.VirtualKey> _previewHeldKeys = [];
        private TextLibrary _library = new();
        private Guid? _activeFolderId;
        private Guid? _editorFolderId;
        private bool _isTextDraft;
        private bool _loadingEditor;
        private TextFolder _folderDraft;
        private SavedText _baseline;
        private string _loadedContent;
        private Guid? _editingId => _baseline?.Id;
        private CancellationTokenSource _preview;
        private int _previewGeneration;
        private bool _pausePreviewRequested;
        private bool _previewSpaceDown;
        private PausedTyping _pausedPreview;
        private SemaphoreSlim _previewKeyPresses;
        private double _previewDelaySeconds;
        private object _previewDescription;
        private string _lastPreviewTime;
        private bool _ready;
        private double _resizeStartHeight;
        private bool _refreshing;
        private string _shownSearch = string.Empty;
        private bool _revealPreview;
        private bool _saving;
        private bool _confirmingDiscard;
        private bool _loading;
        private bool _newTextRequested;
        private bool _statusFading;
        private bool _pointerOverStatus;

        private SavedText[] Texts => _library.Texts;

        private bool IsSearching => !string.IsNullOrWhiteSpace(LibrarySearch.Text);

        private Guid? ActiveFolderId => IsSearching ? null : _activeFolderId;

        public TypeThatPage(AppData data, Window owner, PickerWindow picker, UpdateCheck updates)
        {
            _data = data;
            _window = owner;
            _picker = picker;
            _updates = updates;
            InitializeComponent();
            ShowUpdates();
            _updates.Changed += (_, _) => ShowUpdates();
            UpdatesToggle.Toggled += UpdatesToggle_Toggled;
            ShowWindowBehavior();
            MinimizeBehavior.SelectionChanged += WindowBehavior_SelectionChanged;
            CloseBehavior.SelectionChanged += WindowBehavior_SelectionChanged;
            SetCommandHelp(MinimizeBehavior, "MinimizeTip");
            SetCommandHelp(CloseBehavior, "CloseTip");
            ShowShortcut(PickerShortcutControl, data.PickerShortcut);
            PickerShortcutControl.IsEnabled = false;
            SetCommandHelp(NewTextButton, "NewTextTip");
            SetCommandHelp(SaveTextButton, "SaveTextTip");
            SetCommandHelp(NewFolderMenuItem, "NewFolderTip");
            SetCommandHelp(AddTextFilesMenuItem, "AddFilesTip");
            SetCommandHelp(AddFolderOfTextsMenuItem, "AddFolderTip");
            SetCommandHelp(OneDriveMenuItem, "OneDriveTip");
            SetCommandHelp(ImportLibraryMenuItem, "ImportBackupTip");
            SetCommandHelp(ExportLibraryMenuItem, "ExportBackupTip");
            SpeedSlider.RegisterPropertyChangedCallback(Slider.ValueProperty, (_, _) =>
            {
                SpeedBox.Value = SpeedSlider.Value;
                EditorOptionChanged();
            });
            NaturalPausesToggle.RegisterPropertyChangedCallback(ToggleSwitch.IsOnProperty, (_, _) => EditorOptionChanged());
            DelayBox.RegisterPropertyChangedCallback(NumberBox.ValueProperty, (_, _) => EditorOptionChanged());
            KeyDrivenToggle.RegisterPropertyChangedCallback(ToggleSwitch.IsOnProperty, (_, _) =>
            {
                UpdateKeyDrivenOptions();
                EditorOptionChanged();
            });

            foreach (var toggle in new[] { StartupToggle, KeyDrivenToggle, NaturalPausesToggle, UpdatesToggle })
            {
                toggle.Loaded += (_, _) => UseThemeBrushes(toggle);
            }

            // The read-only preview handles its own pointer and key input, so listen to handled events too.
            PreviewBox.AddHandler(PointerPressedEvent, new PointerEventHandler(PreviewBox_PointerPressed), handledEventsToo: true);
            PreviewBox.AddHandler(KeyDownEvent, new KeyEventHandler(PreviewBox_KeyDown), handledEventsToo: true);
            UpdatePreviewButtons();
            _statusTimer.Tick += StatusTimer_Tick;
            StatusBar.PointerEntered += (_, _) => _pointerOverStatus = true;
            StatusBar.PointerExited += (_, _) => _pointerOverStatus = false;
            StatusBar.PointerCanceled += (_, _) => _pointerOverStatus = false;
            StatusBar.CloseButtonClick += (_, _) => ResetStatusTimer();
            if (new global::Windows.UI.ViewManagement.UISettings().AnimationsEnabled)
            {
                StatusBar.OpacityTransition = new ScalarTransition { Duration = StatusFadeTime };
            }
        }

        // WinUI animates a hovered, pressed or disabled switch to fixed colors, which stay behind when the theme changes.
        // Use brushes that follow the theme instead. Without a match, the switch keeps its own look.
        private static void UseThemeBrushes(ToggleSwitch toggle)
        {
            // The sign-in switch is still hidden here, so it has no template yet.
            toggle.ApplyTemplate();
            if (toggle.FindDescendant("OuterBorder") is not { } track)
            {
                return;
            }

            var root = (FrameworkElement)VisualTreeHelper.GetChild(toggle, 0);
            var animations = VisualStateManager.GetVisualStateGroups(root).SelectMany(group => group.States)
                .Where(state => state.Name is "PointerOver" or "Pressed" or "Disabled" && state.Storyboard is not null)
                .SelectMany(state => state.Storyboard.Children.OfType<ColorAnimationUsingKeyFrames>()
                    .Where(animation => Storyboard.GetTargetName(animation) == "OuterBorder")
                    .Select(animation => (State: state, Animation: animation)))
                .ToArray();
            if (animations.Length == 0)
            {
                return;
            }

            // An active state can't be edited.
            VisualStateManager.GoToState(toggle, "Normal", useTransitions: false);
            foreach (var (state, animation) in animations)
            {
                var property = Storyboard.GetTargetProperty(animation).Contains("Stroke", StringComparison.Ordinal) ? "Stroke" : "Fill";
                var themed = (ObjectAnimationUsingKeyFrames)XamlReader.Load($$"""
                    <ObjectAnimationUsingKeyFrames xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                        Storyboard.TargetProperty="{{property}}">
                        <DiscreteObjectKeyFrame KeyTime="0" Value="{ThemeResource {{state.Name}}Switch{{property}}}" />
                    </ObjectAnimationUsingKeyFrames>
                    """);
                Storyboard.SetTarget(themed, track);
                var children = state.Storyboard.Children;
                children[children.IndexOf(animation)] = themed;
            }

            if (!toggle.IsEnabled)
            {
                VisualStateManager.GoToState(toggle, "Disabled", useTransitions: false);
            }
        }

        private sealed partial class EditorDialog : ContentDialog
        {
            // Dialogs open outside the window, so they don't inherit its setting.
            public EditorDialog() => HighContrastAdjustment = ElementHighContrastAdjustment.None;
        }

        private async Task<ContentDialogResult> ShowEditorDialogAsync(EditorDialog dialog)
        {
            // The popup has its own visual root. Keep the dialog surface and its buttons on the editor's theme.
            dialog.XamlRoot = XamlRoot;
            dialog.RequestedTheme = ActualTheme;
            ActualThemeChanged += OnThemeChanged;
            try
            {
                return await dialog.ShowAsync();
            }
            finally
            {
                ActualThemeChanged -= OnThemeChanged;
            }

            void OnThemeChanged(FrameworkElement sender, object args) => dialog.RequestedTheme = sender.ActualTheme;
        }

        private async void TypingLimitsGuide_Click(object sender, RoutedEventArgs e)
        {
            var guide = Path.Combine(AppContext.BaseDirectory, "Docs", "guide.html");
            string problem;
            if (!File.Exists(guide))
            {
                problem = GetString("GuideMissing");
            }
            else
            {
                try
                {
                    GuideLauncher.Open(guide, (sender as FrameworkElement)?.Tag as string);
                    return;
                }
                catch (Exception exception) when (exception is Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException)
                {
                    _data.Log("operation.failed");
                    problem = GetString("GuideFailed");
                }
            }

            await ShowLinkProblemAsync("GuideTitle", problem, "GuideUnavailable");
        }

        private async Task ShowLinkProblemAsync(string titleKey, string problem, string fallbackKey)
        {
            try
            {
                await ShowEditorDialogAsync(new EditorDialog
                {
                    Title = GetString(titleKey),
                    Content = problem,
                    CloseButtonText = GetString("Close"),
                    DefaultButton = ContentDialogButton.Close,
                });
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                ShowError(exception, fallbackKey);
            }
        }

        private void Releases_Click(object sender, RoutedEventArgs e) => OpenReleases();

        internal async void OpenReleases(Action showEditor = null)
        {
            try
            {
                using var browser = Process.Start(new ProcessStartInfo(UpdateCheck.ReleasesPage) { UseShellExecute = true });
            }
            catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
            {
                _data.Log("operation.failed");
                showEditor?.Invoke();
                await ShowLinkProblemAsync("ReleasesTitle", GetString("ReleasesFailed"), "ReleasesFailed");
            }
        }

        private void ShowUpdates()
        {
            UpdatesToggle.IsOn = _updates.Enabled;
            NewVersion.Text = _updates.Available is { } version
                ? string.Format(CultureInfo.CurrentCulture, GetString("NewVersion"), version, _updates.Current)
                : string.Empty;
            NewVersion.Visibility = NewVersion.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private async void UpdatesToggle_Toggled(object sender, RoutedEventArgs e)
        {
            if (UpdatesToggle.IsOn == _updates.Enabled)
            {
                return;
            }

            try
            {
                _updates.SetEnabled(UpdatesToggle.IsOn);
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                _data.Log("operation.failed");
                ShowUpdates();
                Report("SaveSettingsFailed", InfoBarSeverity.Error);
                return;
            }

            await _updates.CheckAsync();
        }

        private void StartupToggle_Toggled(object sender, RoutedEventArgs e)
        {
            var requested = StartupToggle.IsOn;
            try
            {
                StartupRegistration.SetEnabled(requested);
            }
            catch (Exception exception) when (IsExpectedError(exception) || exception is System.Security.SecurityException)
            {
                _data.Log("operation.failed");
                RefreshStartup(writeFailed: true);
                return;
            }

            RefreshStartup(requested);
        }

        private void StartupRetry_Click(object sender, RoutedEventArgs e) => RefreshStartup();

        private void Owner_Activated(object sender, WindowActivatedEventArgs args)
        {
            if (args.WindowActivationState != WindowActivationState.Deactivated)
            {
                RefreshStartup();
            }
        }

        private void RefreshStartup(bool? requested = null, bool writeFailed = false)
        {
            StartupToggle.Toggled -= StartupToggle_Toggled;
            try
            {
                var enabled = StartupRegistration.IsEnabled;
                var turnedOff = StartupRegistration.IsTurnedOffByWindows;
                StartupToggle.IsOn = enabled && !turnedOff;
                StartupToggle.IsEnabled = !turnedOff;
                StartupToggle.Visibility = Visibility.Visible;
                StartupError.Severity = turnedOff ? InfoBarSeverity.Informational : InfoBarSeverity.Error;
                StartupError.IsClosable = !turnedOff;
                StartupError.Message = GetString(turnedOff ? "StartupTurnedOffByWindows" : "StartupWriteFailed");
                StartupError.IsOpen = turnedOff || writeFailed || (requested.HasValue && requested.Value != enabled);
            }
            catch (Exception exception) when (IsExpectedError(exception) || exception is System.Security.SecurityException)
            {
                _data.Log("operation.failed");
                StartupToggle.Visibility = Visibility.Collapsed;
                StartupError.Severity = InfoBarSeverity.Error;
                StartupError.IsClosable = false;
                StartupError.Message = GetString("StartupReadFailed");
                StartupError.IsOpen = true;
            }
            finally
            {
                StartupToggle.Toggled += StartupToggle_Toggled;
            }
        }

        private void ShowWindowBehavior()
        {
            MinimizeBehavior.SelectedIndex = _data.WindowBehavior.MinimizeToTray ? 1 : 0;
            CloseBehavior.SelectedIndex = _data.WindowBehavior.ExitOnClose ? 1 : 0;
        }

        private void WindowBehavior_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (MinimizeBehavior.SelectedIndex < 0 || CloseBehavior.SelectedIndex < 0)
            {
                return;
            }

            var behavior = new WindowBehavior(MinimizeToTray: MinimizeBehavior.SelectedIndex == 1, ExitOnClose: CloseBehavior.SelectedIndex == 1);
            if (behavior == _data.WindowBehavior)
            {
                return;
            }

            WindowBehaviorError.IsOpen = false;
            try
            {
                _data.SaveWindowBehavior(behavior);
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                _data.Log("operation.failed");
                ShowWindowBehavior();
                WindowBehaviorError.IsOpen = true;
                WindowBehaviorError.StartBringIntoView();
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

            // Two shared columns are each rounded down, which leaves the rows narrower than the search box.
            WorkspaceGrid.ColumnDefinitions[1].Width = new GridLength(stack ? 0 : 1, GridUnitType.Star);
            WorkspaceGrid.ColumnSpacing = stack ? 0 : 16;
            Grid.SetColumnSpan(LibraryPanel, stack ? 2 : 1);
            Grid.SetRow(EditorPanel, stack ? 1 : 0);
            Grid.SetColumn(EditorPanel, stack ? 0 : 1);
            Grid.SetColumnSpan(EditorPanel, stack ? 2 : 1);
            TextList.MaxHeight = stack ? 260 : double.PositiveInfinity;
            MatchLibraryHeight();
        }

        private void EditorPanel_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            MatchLibraryHeight();

            // Shorten the slider when its label would otherwise be too narrow for the longest word and break inside it.
            // Larger Windows text makes the panel taller, so that also gets here.
            const double Beside = 296; // Borders, padding, gaps, the warning icon and the number box.
            var label = 44 * new global::Windows.UI.ViewManagement.UISettings().TextScaleFactor;
            SpeedSlider.MinWidth = Math.Clamp(e.NewSize.Width - Beside - label, 96, (double)Resources["SettingActionControlMinWidth"]);
        }

        // Below 476, a settings card puts its controls under the label. Start them where the label does: the space kept for the speed
        // warning and the shortcut button's padding go to the left of it.
        private void ControlCard_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            var under = e.NewSize.Width < 476;
            if (ReferenceEquals(sender, SpeedCard))
            {
                SpeedControls.Margin = new Thickness(under ? -32 : 0, 0, 0, 0);
            }
            else
            {
                TextShortcutControl.Margin = under ? new Thickness(-12, 0, 0, 0) : new Thickness(0, 0, -12, 0);
            }
        }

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

        private string GetString(string key) => EditorStrings.GetString("TypeThatLibrary_" + key);

        private void SetCommandHelp(FrameworkElement command, string key)
        {
            var help = GetString(key);
            ToolTipService.SetToolTip(command, help);
            AutomationProperties.SetHelpText(command, help);
        }

        private void Report(string key, InfoBarSeverity severity = InfoBarSeverity.Informational) =>
            ShowStatus(GetString(key), severity, dismiss: false);

        private void Confirm(string key, ButtonBase action = null)
        {
            _data.Log("settings.done");
            ShowStatus(GetString(key), InfoBarSeverity.Success, dismiss: true, action);
        }

        // A message with an action button stays longer, so the user has time to reach the button.
        private void ShowStatus(string message, InfoBarSeverity severity, bool dismiss, ButtonBase action = null)
        {
            ResetStatusTimer();

            // Reopening makes screen readers announce the new message even when the bar is already open.
            StatusBar.IsOpen = false;
            StatusBar.Opacity = 1;
            StatusBar.Message = message;
            StatusBar.Severity = severity;
            StatusBar.ActionButton = action;
            StatusBar.IsOpen = true;
            if (dismiss)
            {
                _statusTimer.Interval = action is null ? StatusDisplayTime : ActionStatusDisplayTime;
                _statusTimer.Start();
            }
        }

        private void HideStatus()
        {
            ResetStatusTimer();
            StatusBar.IsOpen = false;
            StatusBar.Opacity = 1;
        }

        private void ResetStatusTimer()
        {
            _statusTimer.Stop();
            _statusFading = false;
            _statusTimer.Interval = StatusDisplayTime;
        }

        private void StatusTimer_Tick(object sender, object e)
        {
            if (_statusFading)
            {
                HideStatus();
                return;
            }

            // Keep the message while the user points at it or has focus on its close button.
            if (_pointerOverStatus || IsFocusInStatus())
            {
                return;
            }

            _statusFading = true;
            StatusBar.Opacity = 0;
            _statusTimer.Interval = StatusFadeTime;
        }

        private bool IsFocusInStatus() => IsFocusIn(StatusBar);

        private bool IsFocusIn(DependencyObject container)
        {
            for (var element = XamlRoot is null ? null : FocusManager.GetFocusedElement(XamlRoot) as DependencyObject;
                element is not null;
                element = VisualTreeHelper.GetParent(element))
            {
                if (element == container)
                {
                    return true;
                }
            }

            return false;
        }

        // The message row takes its space from the page. Keep what has focus from ending up behind it.
        private void PageScroller_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (!StatusBar.IsOpen || _saving || e.NewSize.Height >= e.PreviousSize.Height || !IsFocusIn(PageScroller) ||
                FocusManager.GetFocusedElement(XamlRoot) is not FrameworkElement focused)
            {
                return;
            }

            var preview = (_preview is not null || _pausedPreview is not null) && IsFocusIn(PreviewExpander);
            if (((preview ? Shrunk(PreviewArea()) : null) ?? Shrunk(PageArea(focused, focused))) is double offset)
            {
                PageScroller.ChangeView(null, offset, null, disableAnimation: true);
            }

            double? Shrunk((double Top, double Bottom) area) =>
                PageScroll.AfterShrinking(PageScroller.VerticalOffset, e.PreviousSize.Height, e.NewSize.Height, area.Top, area.Bottom);
        }

        // Focus alone scrolls only to the button, which can leave the text it types below the page.
        private void RevealPreview()
        {
            _revealPreview = false;
            PageScroller.UpdateLayout();
            var (top, bottom) = PreviewArea();
            PageScroller.ChangeView(null, PageScroll.ToShow(PageScroller.VerticalOffset, PageScroller.ViewportHeight, top, bottom), null, disableAnimation: true);
        }

        // The preview's buttons and, unless the card is collapsed, the text they type.
        private (double Top, double Bottom) PreviewArea() => PageArea(PreviewButton, PreviewExpander.IsExpanded ? PreviewBox : PreviewButton);

        private (double Top, double Bottom) PageArea(FrameworkElement first, FrameworkElement last) =>
            (first.TransformToVisual(PageScroller).TransformPoint(default).Y,
             last.TransformToVisual(PageScroller).TransformPoint(default).Y + last.ActualHeight);

        private static bool IsExpectedError(Exception exception) =>
            exception is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or
                ArgumentException or InvalidOperationException or Win32Exception or COMException;

        private void ShowError(Exception exception, string fallback = "OperationFailed")
        {
            _data.Log(exception is TypeThatProblemException ? "operation.refused" : "operation.failed");

            var message = exception switch
            {
                TypeThatProblemException problem => problem.ResourceKey,
                TextFileImport.FileReadException file => TypeThatTextFileMessages.FailureKey(file.Reason),
                _ => fallback,
            };
            Report(message, InfoBarSeverity.Error);
        }

        private async void Page_Loaded(object sender, RoutedEventArgs e)
        {
            _window.Activated += Owner_Activated;
            RefreshStartup();
            if (_loading)
            {
                return;
            }

            if (!_ready)
            {
                try
                {
                    _loading = true;
                    var library = await Task.Run(() => _data.Store.ReadAsync());
                    _data.Log("library.load");
                    ShowLoadedLibrary(library);
                    _ready = true;
                }
                catch (Exception exception) when (IsExpectedError(exception))
                {
                    ShowError(exception, "LoadSavedTextsFailed");
                }

                _loading = false;
                SetEditingBusy(false);
            }

            if (_newTextRequested)
            {
                _newTextRequested = false;
                if (_ready)
                {
                    await NewTextAsync();
                }
            }
        }

        private void Page_Unloaded(object sender, RoutedEventArgs e)
        {
            _window.Activated -= Owner_Activated;
            ResetStatusTimer();
            StopPreview();
        }

        public async Task<bool> CanCloseAsync(bool promptToDiscard)
        {
            // The installer waits for exit. Never leave a discard prompt behind it.
            if (!promptToDiscard && (_loading || _folderDraft is not null || !CanToggleShortcuts))
            {
                return false;
            }

            if (_capturingShortcut || !ExportLogsButton.IsEnabled || !await ConfirmDiscardAsync(promptToDiscard))
            {
                return false;
            }

            StopPreview();
            if (_ready && (_isTextDraft || HasUnsavedChanges()))
            {
                if (Texts.FirstOrDefault(item => item.Id == _editingId) is SavedText original)
                {
                    SelectText(original);
                }
                else
                {
                    BeginNewText(showDraft: false);
                }

                RefreshLibraryEntries();
            }

            return true;
        }

        private void RefreshLibraryEntries(Guid? selectFolderId = null)
        {
            var draft = _isTextDraft
                ? _baseline with
                {
                    Name = EditorRowName,
                    FolderId = _editorFolderId,
                }
                : null;
            var (entries, emptyMessageKey) = TypeThatLibraryEntry.Browse(_library, _expandedFolders, LibrarySearch.Text, draft, _folderDraft);
            entries.FirstOrDefault(entry => entry.Text?.Id == _editingId)?.UpdateName(EditorRowName);
            _shownSearch = LibrarySearch.Text;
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
            var folders = _library.Folders;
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
            EditorFolder.IsEnabled = folders.Length > 0;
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

        private void RevealLibraryEntry(TypeThatLibraryEntry entry, bool focusRow = false, bool scrollPage = true)
        {
            if (entry is not null)
            {
                TextList.ScrollIntoView(entry);
                TextList.UpdateLayout();
                if (focusRow && TextList.ContainerFromItem(entry) is ListViewItem row)
                {
                    row.Focus(FocusState.Programmatic);
                    if (scrollPage)
                    {
                        ShowRowOnPage(entry);
                    }
                }
            }
        }

        // ScrollIntoView only scrolls the list. The row can still be past the edge of the page.
        private void ShowRowOnPage(TypeThatLibraryEntry entry)
        {
            if (entry is not null && TextList.ContainerFromItem(entry) is ListViewItem row)
            {
                row.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false });
            }
        }

        private void SelectText(SavedText text, bool textDraft = false)
        {
            StopPreview();
            _loadingEditor = true;
            _isTextDraft = false;
            _baseline = text;
            SetEditorFolder(text.FolderId);
            NameBox.Text = text.Name;
            ContentBox.Text = text.Text;

            // WinUI normalizes line endings on assignment; keep that separate from the saved text.
            _loadedContent = ContentBox.Text;
            SpeedSlider.Value = text.WordsPerMinute;
            NaturalPausesToggle.IsOn = text.NaturalPauses;
            DelayBox.Value = text.StartDelayMilliseconds / 1000.0;
            KeyDrivenToggle.IsOn = text.KeyDriven;
            _textShortcut = text.Shortcut;
            ShowShortcut(TextShortcutControl, _textShortcut);
            PreviewBox.Text = string.Empty;
            HideStatus();
            EditorCard.Header = GetString(Texts.Any(item => item.Id == text.Id) ? "EditorEditText" : "EditorWriteText");
            EditorCard.HeaderIcon = new FontIcon { Glyph = SourceGlyph(text.SourceFileName) };
            EditorDescription.Text = text.SourceFileName is null
                ? GetString("EditorManual")
                : string.Format(CultureInfo.CurrentCulture, GetString("EditorImported"), text.SourceFileName);
            _isTextDraft = textDraft;
            _loadingEditor = false;
            UpdateTypingEstimate();
            ShowLastPreviewTime(null);
            UpdateShortcutConflict();
        }

        public static string SourceGlyph(string sourceFileName) => sourceFileName is null ? "\uE765" : "\uE8A5";

        public static string SourceLabel(string sourceFileName) =>
            EditorStrings.GetString(sourceFileName is null ? "TypeThatLibrary_SourceManual" : "TypeThatLibrary_SourceFile");

        public static string SourceDescription(string sourceFileName) => sourceFileName is null
            ? SourceLabel(sourceFileName)
            : string.Format(CultureInfo.CurrentCulture, EditorStrings.GetString("TypeThatLibrary_SourceImported"), sourceFileName);

        public static string LibraryEntryGlyph(TextFolder folder, SavedText text) => folder is not null ? "\uE8B7" : SourceGlyph(text.SourceFileName);

        public static Thickness LibraryEntryIndent(bool indented) => new(indented ? 28 : 0, 2, 0, 0);

        public static string FolderChevron(bool expanded) => expanded ? "\uE70D" : "\uE76C";

        public static Visibility FolderToggleVisibility(bool isFolderTarget) => isFolderTarget ? Visibility.Visible : Visibility.Collapsed;

        public static string FolderToggleName(string name, bool expanded)
        {
            var key = expanded ? "TypeThatLibrary_CollapseFolder" : "TypeThatLibrary_ExpandFolder";
            return string.Format(CultureInfo.CurrentCulture, EditorStrings.GetString(key), name);
        }

        public static string LibraryEntrySubtitle(TextFolder folder, SavedText text, TextFolder parent, bool draft)
        {
            var label = folder is not null
                ? EditorStrings.GetString("TypeThatLibrary_EntryFolder")
                : SourceLabel(text.SourceFileName);
            label = WithParentFolder(label, parent);
            return draft ? FormatDraftLabel(label) : label;
        }

        private static string FormatDraftLabel(string label) =>
            string.Format(CultureInfo.CurrentCulture, EditorStrings.GetString("TypeThatLibrary_EntryDraft"), label);

        private static string WithParentFolder(string label, TextFolder parent) => parent is null
            ? label
            : string.Format(CultureInfo.CurrentCulture, EditorStrings.GetString("TypeThatLibrary_EntryWithParent"), label, parent.Name);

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
            }
        }

        private void SpeedBox_Loaded(object sender, RoutedEventArgs e)
        {
            // NumberBox.Text holds the committed value, not the digits currently being edited.
            if (SpeedBox.FindDescendant("InputBox") is TextBox input)
            {
                input.TextChanged -= SpeedInput_TextChanged;
                input.TextChanged += SpeedInput_TextChanged;
            }
        }

        private void SpeedInput_TextChanged(object sender, TextChangedEventArgs e)
        {
            var input = (TextBox)sender;
            var text = input.Text.Trim();
            var invalid = text.Length > 0 && ((INumberParser)SpeedBox.NumberFormatter).ParseDouble(text)
                is > SavedText.MaxWordsPerMinute;
            var visibility = invalid ? Visibility.Visible : Visibility.Collapsed;
            if (SpeedWarning.Visibility == visibility)
            {
                return;
            }

            SpeedWarning.Visibility = visibility;
            var help = invalid ? GetString("SpeedRangeTip") : string.Empty;
            AutomationProperties.SetHelpText(input, help);
            AutomationProperties.SetHelpText(SpeedBox, help);
            ToolTipService.SetToolTip(SpeedWarningTarget, invalid ? help : null);
            ToolTipService.SetToolTip(SpeedBox, invalid ? help : null);
            if (invalid)
            {
                FrameworkElementAutomationPeer.CreatePeerForElement(input)?.RaiseNotificationEvent(
                    AutomationNotificationKind.Other, AutomationNotificationProcessing.MostRecent, help, "TypeThatSpeedRange");
            }
        }

        private void SpeedBox_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
        {
            var speed = SavedText.CoerceWordsPerMinute(args.NewValue, (int)SpeedSlider.Value);
            SpeedSlider.Value = speed;
            if (sender.Value != speed)
            {
                sender.Value = speed;
            }
        }

        // A NumberBox commits what the user typed on Enter or when it loses focus. Ctrl+S does neither, so commit it here.
        private static void CommitTypedNumber(NumberBox box)
        {
            if (box.FindDescendant("InputBox") is TextBox input && input.Text != box.Text)
            {
                box.Text = input.Text;
            }
        }

        // Ctrl+S saves like the Save text button, wherever focus is on the page. It's ignored while a dialog is open
        // and when nothing in the editor has changed.
        private async void SaveAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
        {
            args.Handled = true;
            if (!CanSave)
            {
                return;
            }

            CommitTypedNumber(SpeedBox);
            CommitTypedNumber(DelayBox);
            if (!HasUnsavedChanges())
            {
                return;
            }

            await SaveEditorAsync(FocusManager.GetFocusedElement(XamlRoot) as Control);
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
                throw new TypeThatProblemException(TypeThatProblemException.Kind.InvalidDelay);
            }

            var content = ContentBox.Text;
            var title = NameBox.Text.Trim();
            if (title.Length == 0)
            {
                throw new TypeThatProblemException(TypeThatProblemException.Kind.MissingTitle);
            }

            var text = _baseline with
            {
                Name = title,
                Text = content == _loadedContent ? _baseline.Text : content,
                WordsPerMinute = (int)SpeedSlider.Value,
                StartDelayMilliseconds = checked((int)Math.Round(delay * 1000, MidpointRounding.AwayFromZero)),
                NaturalPauses = NaturalPausesToggle.IsOn,
                Shortcut = _textShortcut,
                FolderId = _editorFolderId,
                KeyDriven = KeyDrivenToggle.IsOn,
            };
            if (text.Text.Length == 0)
            {
                throw new TypeThatProblemException(TypeThatProblemException.Kind.MissingText);
            }

            try
            {
                text.Validate();
            }
            catch (ArgumentException exception)
            {
                throw new TypeThatProblemException(TypeThatProblemException.Kind.InvalidText, exception);
            }

            return text;
        }

        private void BeginNewText(bool showDraft = true)
        {
            SetListSelection(null);
            SelectText(new SavedText(Guid.NewGuid(), string.Empty, string.Empty) { FolderId = ActiveFolderId }, textDraft: showDraft);
            if (showDraft && _editorFolderId is Guid id)
            {
                _expandedFolders.Add(id);
            }

            RefreshLibraryEntries();
            RevealLibraryEntry(FindVisibleText(_editingId));
        }

        private bool HasUnsavedChanges() => _baseline is SavedText baseline &&
            (NameBox.Text != baseline.Name || ContentBox.Text != _loadedContent ||
            SpeedSlider.Value != baseline.WordsPerMinute || NaturalPausesToggle.IsOn != baseline.NaturalPauses ||
            KeyDrivenToggle.IsOn != baseline.KeyDriven ||
            ReadEditorDelay() != baseline.StartDelayMilliseconds / 1000.0 || _textShortcut != baseline.Shortcut ||
            _editorFolderId != baseline.FolderId ||
            (!Texts.Any(text => text.Id == baseline.Id) && ContentBox.Text.Length > 0));

        private async Task<bool> ConfirmDiscardAsync(bool promptToDiscard = true)
        {
            if (_saving || _confirmingDiscard || _capturingShortcut)
            {
                return false;
            }

            CommitTypedNumber(SpeedBox);
            CommitTypedNumber(DelayBox);
            if (!HasUnsavedChanges())
            {
                return true;
            }

            if (!promptToDiscard)
            {
                return false;
            }

            _confirmingDiscard = true;
            try
            {
                var dialog = new EditorDialog
                {
                    Title = GetString("UnsavedTitle"),
                    Content = GetString("UnsavedMessage"),
                    PrimaryButtonText = GetString("Discard"),
                    CloseButtonText = GetString("KeepEditing"),
                    DefaultButton = ContentDialogButton.Close,
                };
                return await ShowEditorDialogAsync(dialog) == ContentDialogResult.Primary;
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                ShowError(exception, "ConfirmDiscardFailed");
                return false;
            }
            finally
            {
                _confirmingDiscard = false;
            }
        }

        private async void NewText_Click(object sender, RoutedEventArgs e) => await NewTextAsync();

        public bool CanToggleShortcuts => !_saving && !_loadingEditor && !_confirmingDiscard && !_capturingShortcut &&
            !_refreshing && ExportLogsButton.IsEnabled &&
            (XamlRoot is null || !VisualTreeHelper.GetOpenPopupsForXamlRoot(XamlRoot).Any(popup => popup.Child is ContentDialog));

        public bool CanNewText => CanToggleShortcuts && (_ready || !IsLoaded || _loading);

        public async Task NewTextAsync()
        {
            if (!CanNewText)
            {
                return;
            }

            // A background launch can receive the tray command before the first library read finishes.
            if (!IsLoaded || _loading)
            {
                _newTextRequested = true;
                return;
            }

            if (await ConfirmDiscardAsync())
            {
                BeginNewText();
                NameBox.Focus(FocusState.Programmatic);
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

            var focus = BeginEditingOperation(folder is null ? LibraryMenuButton : TextList);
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
                var dialog = new EditorDialog
                {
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
                var result = await ShowEditorDialogAsync(dialog);
                focus = AfterLibraryDismissal(focus);
                if (result != ContentDialogResult.Primary)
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

                await SaveActiveLibraryAsync(library);
                _folderDraft = null;
                completedFolderId = edited.Id;
                RefreshFolderOptions(_editorFolderId);
                OpenFolder(edited.Id);
                if (TryNotifyLibraryChanged())
                {
                    Confirm(duplicate ? "FolderDuplicated" : folder is null ? "FolderCreated" : "FolderRenamed");
                }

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
                ShowError(exception, "SaveFolderFailed");
            }
            finally
            {
                if (_folderDraft is not null)
                {
                    _folderDraft = null;
                    RefreshLibraryEntries();
                }

                if (EndEditingOperation(focus) is Control target)
                {
                    if ((completedFolderId ?? folder?.Id) is Guid id && FindVisibleFolder(id) is { } row)
                    {
                        RevealLibraryEntry(row, focusRow: true);
                    }
                    else
                    {
                        target.Focus(FocusState.Programmatic);
                    }
                }
            }
        }

        private void RestoreDeleteFocus(int index)
        {
            if (index >= 0 && TextList.Items.Count > 0)
            {
                RevealLibraryEntry((TypeThatLibraryEntry)TextList.Items[Math.Min(index, TextList.Items.Count - 1)], focusRow: true);
            }
            else
            {
                LibraryMenuButton.Focus(FocusState.Programmatic);
            }
        }

        private async void DeleteFolder_Click(object sender, RoutedEventArgs e)
        {
            if (GetFolderRowMenuTarget() is not TextFolder folder)
            {
                return;
            }

            var id = folder.Id;
            var index = TextList.Items.IndexOf(FindVisibleFolder(id));
            var focus = BeginEditingOperation(TextList);
            try
            {
                var dialog = new EditorDialog
                {
                    Title = GetString("DeleteFolderTitle"),
                    Content = string.Format(CultureInfo.CurrentCulture, GetString("DeleteFolderMessage"), folder.Name),
                    PrimaryButtonText = GetString("DeleteLabel"),
                    CloseButtonText = GetString("Cancel"),
                    DefaultButton = ContentDialogButton.Close,
                };
                var result = await ShowEditorDialogAsync(dialog);
                focus = AfterLibraryDismissal(focus);
                if (result != ContentDialogResult.Primary)
                {
                    return;
                }

                var editorFolderId = _editorFolderId;
                var library = _library.RemoveFolder(id);
                await SaveActiveLibraryAsync(library);
                if (_baseline?.FolderId == id)
                {
                    _baseline = _baseline with { FolderId = null };
                }

                RefreshFolderOptions(editorFolderId == id ? null : editorFolderId);
                RefreshLibraryEntries();
                if (TryNotifyLibraryChanged())
                {
                    Confirm("FolderDeleted");
                }
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                ShowError(exception, "DeleteFolderFailed");
            }
            finally
            {
                if (EndEditingOperation(focus) is not null)
                {
                    RestoreDeleteFocus(index);
                }
            }
        }

        private async void DuplicateSavedText_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (GetSavedTextRowMenuEntry() is { IsDraft: false, Text: SavedText text } &&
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

            SelectText(text.DuplicateAsDraft($"{text.Name} {GetString("CopySuffix")}"), textDraft: true);
            RefreshLibraryEntries();
            RevealLibraryEntry(FindVisibleText(_editingId));
            NameBox.Focus(FocusState.Programmatic);
            NameBox.SelectAll();
        }

        private bool CanSave => _ready && XamlRoot is not null && CanToggleShortcuts;

        private async void Save_Click(object sender, RoutedEventArgs e) => await SaveEditorAsync(SaveTextButton);

        private async Task SaveEditorAsync(Control origin)
        {
            if (!CanSave)
            {
                return;
            }

            var (state, selection) = CaptureEditorFocus(origin);
            var row = origin is ListViewItem item ? TextList.ItemFromContainer(item) as TypeThatLibraryEntry : null;
            var focus = BeginEditingOperation(origin);
            Control invalidField = null;
            try
            {
                var text = ReadEditor();
                var snapshot = _library;
                var original = snapshot.Texts.FirstOrDefault(item => item.Id == text.Id);
                var creating = original is null;
                var matches = EditorSave.TitleMatches(snapshot, text, original);
                if (matches.Length > 1)
                {
                    invalidField = NameBox;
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

                    var persisted = await Task.Run(() => _data.Store.ReadAsync());
                    if (!ReferenceEquals(snapshot, _library) || ReadEditor() != text || snapshot.Version != persisted.Version ||
                        !snapshot.Texts.SequenceEqual(persisted.Texts) || !snapshot.Folders.SequenceEqual(persisted.Folders))
                    {
                        Report("SaveReplacementChanged", InfoBarSeverity.Warning);
                        return;
                    }
                }

                var (library, saved) = EditorSave.Apply(snapshot, _baseline, text, _isTextDraft, replacement);
                if (saved.Shortcut is TextShortcut shortcut &&
                    (shortcut == _data.PickerShortcut || library.Texts.Any(item => item.Id != saved.Id && item.Shortcut == shortcut) ||
                    !snapshot.Texts.Any(item => item.Shortcut == shortcut) && !_picker.IsShortcutAvailable(shortcut)))
                {
                    throw new TypeThatProblemException(TypeThatProblemException.Kind.ShortcutInUse);
                }

                await SaveActiveLibraryAsync(library);
                SelectPersistedText(saved);
                if (creating || original.FolderId != saved.FolderId)
                {
                    _activeFolderId = saved.FolderId;
                    if (saved.FolderId is Guid folderId)
                    {
                        _expandedFolders.Add(folderId);
                    }
                }

                RefreshLibraryEntries();
                if (creating)
                {
                    if (IsSearching && FindVisibleText(saved.Id) is null)
                    {
                        ClearLibrarySearch();
                        RefreshLibraryEntries();
                    }

                    RevealLibraryEntry(FindVisibleText(saved.Id));
                }

                if (TryNotifyLibraryChanged())
                {
                    Confirm("Saved");
                }
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                invalidField = (exception as TypeThatProblemException)?.Problem switch
                {
                    TypeThatProblemException.Kind.MissingTitle => NameBox,
                    TypeThatProblemException.Kind.MissingText or TypeThatProblemException.Kind.InvalidText => ContentBox,
                    TypeThatProblemException.Kind.InvalidDelay => DelayBox,
                    TypeThatProblemException.Kind.ShortcutInUse => TextShortcutControl,
                    _ => null,
                };
                ShowError(exception, "SaveTextFailed");
            }
            finally
            {
                if (EndEditingOperation(focus, invalidField) is Control target)
                {
                    if (target == DelayBox)
                    {
                        TypingOptionsExpander.IsExpanded = true;
                    }

                    if (target == origin && row is not null)
                    {
                        var entry = row.IsFolder ? FindVisibleFolder(row.Folder.Id) : FindVisibleText(row.Text.Id);
                        RevealLibraryEntry(entry ?? FindVisibleText(_editingId), focusRow: true);
                    }
                    else
                    {
                        RestoreEditorFocus(target, state, target == origin ? selection : null);
                    }
                }
            }
        }

        private async Task<bool> ConfirmTextReplacementAsync(SavedText replacement, SavedText original)
        {
            var destination = GetDestinationName(replacement.FolderId);
            var message = original is null
                ? string.Format(CultureInfo.CurrentCulture, GetString("ReplaceTextDraftMessage"), replacement.Name, destination)
                : string.Format(CultureInfo.CurrentCulture, GetString("ReplaceTextEditMessage"), replacement.Name, destination, original.Name, GetDestinationName(original.FolderId));
            var dialog = new EditorDialog
            {
                Title = GetString("ReplaceTextTitle"),
                Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
                PrimaryButtonText = GetString("ReplaceTextLabel"),
                CloseButtonText = GetString("Cancel"),
                DefaultButton = ContentDialogButton.Close,
            };
            return await ShowEditorDialogAsync(dialog) == ContentDialogResult.Primary;
        }

        private static (FocusState State, EditorSelection? Selection) CaptureEditorFocus(Control origin) =>
            (origin?.FocusState == FocusState.Keyboard ? FocusState.Keyboard : FocusState.Programmatic,
             origin is TextBox box ? new EditorSelection(box.Text, box.SelectionStart, box.SelectionLength) : null);

        private static void RestoreEditorFocus(Control target, FocusState state, EditorSelection? selection)
        {
            if (!target.IsLoaded || !target.IsEnabled || !target.Focus(state))
            {
                return;
            }

            if (target is TextBox field && selection is { } range)
            {
                var (start, length) = range.ForText(field.Text);
                field.Select(start, length);
            }
        }

        private bool CanRestoreFocus => IsLoaded && XamlRoot is not null && XamlRoot.IsHostVisible && CanToggleShortcuts;

        private EditorFocus<Control> BeginEditingOperation(Control origin)
        {
            var focus = EditorFocus<Control>.Begin(origin, DisableEditor,
                StatusBar.IsOpen && StatusBar.IsEnabled ? enabled => StatusBar.IsEnabled = enabled : null);
            _fallbackScroll.Displaced(focus.Displaced);
            return focus;

            object DisableEditor()
            {
                SetEditingBusy(true);
                return FocusManager.GetFocusedElement(XamlRoot);
            }
        }

        private EditorFocus<Control> AfterLibraryDismissal(EditorFocus<Control> focus) =>
            XamlRoot is null ? focus : focus.AfterDismissal<TitleBar>(FocusManager.GetFocusedElement(XamlRoot));

        private Control EndEditingOperation(EditorFocus<Control> focus, Control invalidField = null)
        {
            SetEditingBusy(false);
            return CanRestoreFocus
                ? focus.Target(FocusManager.GetFocusedElement(XamlRoot), invalidField)
                : null;
        }

        private void SetEditingBusy(bool busy)
        {
            _saving = busy;
            var editable = _ready && !busy;
            PickerShortcutControl.IsEnabled = editable;
            LibraryMenuButton.IsEnabled = editable;
            EditorPanel.IsEnabled = editable;
            NewFolderMenuItem.IsEnabled = editable;
            AddTextFilesMenuItem.IsEnabled = editable;
            AddFolderOfTextsMenuItem.IsEnabled = editable;
            ImportLibraryMenuItem.IsEnabled = editable;
            TextList.IsEnabled = editable;
            LibrarySearch.IsEnabled = editable;
        }

        private async void DeleteSavedText_Click(object sender, RoutedEventArgs e)
        {
            if (GetSavedTextRowMenuEntry() is not TypeThatLibraryEntry entry)
            {
                return;
            }

            var index = TextList.Items.IndexOf(entry);
            var focus = BeginEditingOperation(TextList);
            try
            {
                var dialog = new EditorDialog
                {
                    Title = GetString("DeleteTitle"),
                    Content = entry.Name,
                    PrimaryButtonText = GetString("DeleteLabel"),
                    CloseButtonText = GetString("Cancel"),
                    DefaultButton = ContentDialogButton.Close,
                };
                var result = await ShowEditorDialogAsync(dialog);
                focus = AfterLibraryDismissal(focus);
                if (result != ContentDialogResult.Primary)
                {
                    return;
                }

                if (entry.IsDraft)
                {
                    BeginNewText(showDraft: false);
                    return;
                }

                var library = _library with { Texts = Texts.Where(text => text.Id != entry.Text.Id).ToArray() };
                await SaveActiveLibraryAsync(library);
                if (_editingId == entry.Text.Id)
                {
                    BeginNewText(showDraft: false);
                }

                RefreshLibraryEntries();
                if (TryNotifyLibraryChanged())
                {
                    Confirm("Deleted");
                }
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                ShowError(exception, "DeleteTextFailed");
            }
            finally
            {
                if (EndEditingOperation(focus) is not null)
                {
                    RestoreDeleteFocus(index);
                }
            }
        }

        private void Preview_Click(object sender, RoutedEventArgs e)
        {
            if (_preview is not null || _pausedPreview is not null)
            {
                StopPreview();
                Confirm("Stopped");
            }
            else
            {
                PlayPreview(resumeFrom: 0);
            }
        }

        private void PausePreview_Click(object sender, RoutedEventArgs e)
        {
            if (_preview is not null)
            {
                PausePreview();
            }
            else if (_pausedPreview is not null)
            {
                PlayPreview(_pausedPreview.TypedElements);
            }
        }

        private void PreviewBox_PointerPressed(object sender, PointerRoutedEventArgs e) => PausePreview();

        private void PreviewBox_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (_previewKeyPresses is null && e.Key is not (global::Windows.System.VirtualKey.Space or global::Windows.System.VirtualKey.Escape or
                global::Windows.System.VirtualKey.Tab or global::Windows.System.VirtualKey.Shift or
                global::Windows.System.VirtualKey.Control or global::Windows.System.VirtualKey.Menu or
                global::Windows.System.VirtualKey.LeftWindows or global::Windows.System.VirtualKey.RightWindows))
            {
                PausePreview();
            }
        }

        // Handle Space before the focused button can stop or restart a timed preview.
        private void PreviewCard_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (_preview is null && _pausedPreview is null)
            {
                return;
            }

            // In key-driven mode, Tab advances the preview instead of moving focus.
            if (_previewKeyPresses is SemaphoreSlim keyPresses && e.Key != global::Windows.System.VirtualKey.Escape)
            {
                static bool IsDown(global::Windows.System.VirtualKey key) =>
                    (global::Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(key) & global::Windows.UI.Core.CoreVirtualKeyStates.Down) != 0;

                // Windows reports AltGr as left Ctrl and right Alt. Keys here only reach the preview, so that pair can always type.
                var altGr = IsDown(global::Windows.System.VirtualKey.LeftControl) && IsDown(global::Windows.System.VirtualKey.RightMenu) &&
                    !IsDown(global::Windows.System.VirtualKey.RightControl) && !IsDown(global::Windows.System.VirtualKey.LeftMenu);
                var held = !altGr && (IsDown(global::Windows.System.VirtualKey.Control) || IsDown(global::Windows.System.VirtualKey.Menu));
                if (InputInterruptionMonitor.IsTypingKey((uint)e.Key, held))
                {
                    e.Handled = true;
                    _previewHeldKeys.Add(e.Key);
                    if (keyPresses.CurrentCount < InputInterruptionMonitor.MaxPendingKeyPresses)
                    {
                        keyPresses.Release();
                    }
                }

                return;
            }

            if (e.Key == global::Windows.System.VirtualKey.Space)
            {
                e.Handled = true;
                if (!e.KeyStatus.WasKeyDown)
                {
                    _previewSpaceDown = true;
                    PausePreview_Click(sender, e);
                }
            }
            else if (e.Key == global::Windows.System.VirtualKey.Escape)
            {
                e.Handled = true;
                Preview_Click(sender, e);
            }
        }

        private void PreviewCard_PreviewKeyUp(object sender, KeyRoutedEventArgs e)
        {
            if (_previewHeldKeys.Remove(e.Key))
            {
                e.Handled = true;
                return;
            }

            if (e.Key == global::Windows.System.VirtualKey.Space && _previewSpaceDown)
            {
                _previewSpaceDown = false;
                e.Handled = true;
            }
        }

        // Resume reapplies the start delay and any option edits, but requires unchanged content.
        private async void PlayPreview(int resumeFrom)
        {
            SavedText text;
            try
            {
                text = ReadEditor();
                text = text with { Text = TextParts.WithoutMarkers(text.Text) };
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                ShowError(exception);
                return;
            }

            if (resumeFrom > 0 && !string.Equals(text.Text, _pausedPreview?.Text, StringComparison.Ordinal))
            {
                resumeFrom = 0;
            }

            HidePausedPreviewStatus();

            if (resumeFrom == 0)
            {
                _previewTimer.Start();
                _previewDelaySeconds = text.KeyDriven ? 0 : text.StartDelayMilliseconds / 1000.0;
                ShowLastPreviewTime(null);
            }

            using var cancellation = new CancellationTokenSource();
            using var keyPresses = text.KeyDriven ? new SemaphoreSlim(0, InputInterruptionMonitor.MaxPendingKeyPresses) : null;
            _preview = cancellation;
            _previewKeyPresses = keyPresses;
            _previewHeldKeys.Clear();
            _pausedPreview = null;
            _pausePreviewRequested = false;
            var progress = new PlaybackProgress { TypedElements = resumeFrom };
            var generation = ++_previewGeneration;
            var previewContent = ContentBox.Text;
            var dispatcher = DispatcherQueue;
            var placeholder = PreviewBox.PlaceholderText;
            PreviewBox.Text = TypedPart(text.Text, resumeFrom);
            UpdatePreviewButtons();

            // The button that started the preview now stops it, so move focus to Pause preview, where Enter matches Space.
            if (!text.KeyDriven && PreviewButton.FocusState is not FocusState.Unfocused and var focus)
            {
                _revealPreview = focus != FocusState.Pointer;
                PausePreviewButton.Focus(focus);
            }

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
                await CountDownPreviewAsync(text.KeyDriven ? 0 : text.StartDelayMilliseconds, resuming: resumeFrom > 0, cancellation.Token);
                PreviewBox.PlaceholderText = placeholder;
                _previewTimer.Continue();
                _data.Log("typing.start");
                Func<CancellationToken, Task> nextKeyPress = keyPresses is null ? null : keyPresses.WaitAsync;
                await _engine.PlayAsync(text with { StartDelayMilliseconds = 0 }, output, progress, nextKeyPress, cancellation.Token);
                _data.Log("typing.finish");
                if (_previewGeneration == generation && _previewTimer.Finish() is { } time && IsLoaded)
                {
                    ShowPreviewFinished(time.Typing, time.Paused);
                }
            }
            catch (OperationCanceledException)
            {
                if (_pausePreviewRequested && _previewGeneration == generation && ContentBox.Text == previewContent)
                {
                    _pausedPreview = PausedTyping.After(text, progress.TypedElements);
                }

                _data.Log(_pausedPreview is null ? "typing.stop" : "typing.pause");
                if (IsLoaded && _previewGeneration == generation)
                {
                    if (_pausedPreview is null)
                    {
                        _previewTimer.Stop();
                        Confirm("Stopped");
                    }
                    else
                    {
                        Report("PreviewPaused");
                    }
                }
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                if (_previewGeneration == generation)
                {
                    ShowError(exception, "PreviewFailed");
                }
                else
                {
                    _data.Log("typing.failed");
                }
            }
            finally
            {
                _preview = null;
                if (_previewKeyPresses == keyPresses)
                {
                    _previewKeyPresses = null;
                }

                PreviewBox.PlaceholderText = placeholder;
                UpdatePreviewButtons();
            }
        }

        // The preview shows tabs as the spaces they are typed as, so a resumed preview starts from that converted text.
        private static string TypedPart(string text, int typedElements)
        {
            if (typedElements == 0)
            {
                return string.Empty;
            }

            var typed = TypingPlan.GetTypedText(text);
            return typed[..StringInfo.ParseCombiningCharacters(typed)[typedElements]];
        }

        private async Task CountDownPreviewAsync(int delayMilliseconds, bool resuming, CancellationToken cancellationToken)
        {
            // A resumed preview already shows text, which hides the placeholder, so the countdown goes to the status bar.
            // It opens once and then only updates, so screen readers announce it once.
            string shown = null;
            var elapsed = Stopwatch.StartNew();
            try
            {
                while (delayMilliseconds - elapsed.ElapsedMilliseconds is var remaining && remaining > 0)
                {
                    var message = string.Format(CultureInfo.CurrentCulture, GetString(resuming ? "ResumesIn" : "StartsIn"), Math.Ceiling(remaining / 1000.0));
                    if (!resuming)
                    {
                        PreviewBox.PlaceholderText = message;
                    }
                    else if (shown is null)
                    {
                        ShowStatus(message, InfoBarSeverity.Informational, dismiss: false);
                    }
                    else if (StatusBar.Message == shown)
                    {
                        StatusBar.Message = message;
                    }

                    shown = resuming ? message : null;
                    await Task.Delay(TimeSpan.FromMilliseconds(Math.Min(remaining, 250)), cancellationToken);
                }
            }
            finally
            {
                if (shown is not null && StatusBar.Message == shown)
                {
                    HideStatus();
                }
            }
        }

        private void HidePausedPreviewStatus()
        {
            if (StatusBar.IsOpen && StatusBar.Message == GetString("PreviewPaused"))
            {
                HideStatus();
            }
        }

        private void StopPreview()
        {
            ++_previewGeneration;
            _pausePreviewRequested = false;
            _pausedPreview = null;
            HidePausedPreviewStatus();
            _previewTimer.Stop();
            _preview?.Cancel();
            UpdatePreviewButtons();
        }

        private void PausePreview()
        {
            if (_preview is not null && _previewKeyPresses is null)
            {
                _previewTimer.Pause();
                _pausePreviewRequested = true;
                _preview.Cancel();
            }
        }

        private void UpdatePreviewButtons()
        {
            var active = _preview is not null || _pausedPreview is not null;
            var label = GetString(active ? "StopPreview" : "PreviewLabel");
            PreviewButtonText.Text = label;
            PreviewButtonGlyph.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
            AutomationProperties.SetName(PreviewButton, label);
            AutomationProperties.SetAcceleratorKey(PreviewButton, active ? GetString("EscKey") : null);
            ToolTipService.SetToolTip(PreviewButton, active ? GetString("StopPreviewTip") : null);
            var keys = active ? GetString(_previewKeyPresses is null ? "PreviewKeys" : "PreviewKeysDriven") : null;
            AutomationProperties.SetHelpText(PreviewButton, keys);
            AutomationProperties.SetHelpText(PausePreviewButton, keys);
            AutomationProperties.SetHelpText(PreviewBox, keys);
            if (active && _previewKeyPresses is null)
            {
                var playing = _preview is not null;
                var pauseLabel = GetString(playing ? "PausePreview" : "ResumePreview");
                PausePreviewText.Text = pauseLabel;
                PausePreviewGlyph.Glyph = playing ? "\uE769" : "\uE768";
                AutomationProperties.SetName(PausePreviewButton, pauseLabel);
                AutomationProperties.SetAcceleratorKey(PausePreviewButton, GetString("SpaceKey"));
                ToolTipService.SetToolTip(PausePreviewButton, GetString(playing ? "PausePreviewTip" : "ResumePreviewTip"));
                PausePreviewButton.Visibility = Visibility.Visible;
            }
            else if (PausePreviewButton.Visibility == Visibility.Visible)
            {
                // Keep keyboard focus on the card when the button that had it goes away.
                var hadFocus = PausePreviewButton.FocusState != FocusState.Unfocused;
                PausePreviewButton.Visibility = Visibility.Collapsed;
                if (hadFocus)
                {
                    PreviewButton.Focus(FocusState.Programmatic);
                }
            }

            UpdatePreviewDescription();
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
            if (_refreshing || !_ready || _saving || _confirmingDiscard || _capturingShortcut || TextList.SelectedItem is not TypeThatLibraryEntry entry)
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

            CommitTypedNumber(SpeedBox);
            CommitTypedNumber(DelayBox);
            if (HasUnsavedChanges())
            {
                SetListSelection(FindVisibleText(_editingId));
                if (!await ConfirmDiscardAsync() || FindVisibleText(entry.Text.Id) is not TypeThatLibraryEntry visible)
                {
                    RevealLibraryEntry(FindVisibleText(_editingId), focusRow: true);
                    return;
                }

                entry = visible;
                SetListSelection(entry);
            }

            _activeFolderId = entry.Text.FolderId;
            SelectText(entry.Text);
            RefreshLibraryEntries();
            RevealLibraryEntry(FindVisibleText(entry.Text.Id), focusRow: true);
        }

        private void NameBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            EnsureDraftRow();
            if (!_loadingEditor && FindVisibleText(_editingId) is TypeThatLibraryEntry draft)
            {
                draft.UpdateName(EditorRowName);
                if (TextList.ContainerFromItem(draft) is ListViewItem row)
                {
                    AutomationProperties.SetName(row, draft.Name);
                }
            }
        }

        private string EditorRowName => string.IsNullOrWhiteSpace(NameBox.Text) ? GetString("UntitledText") : NameBox.Text;

        // Like a paused text in the picker, a paused preview can't resume once its content changes.
        private void Editor_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_pausedPreview is not null)
            {
                StopPreview();
            }

            EditorOptionChanged();
        }

        private void EditorOptionChanged()
        {
            EnsureDraftRow();
            UpdateTypingEstimate();
            ShowLastPreviewTime(null);
        }

        private void EnsureDraftRow()
        {
            if (!_ready || _loadingEditor || _saving || _baseline is null ||
                _isTextDraft || Texts.Any(text => text.Id == _editingId) || !HasUnsavedChanges())
            {
                return;
            }

            _isTextDraft = true;
            if (_editorFolderId is Guid id)
            {
                _expandedFolders.Add(id);
            }

            RefreshLibraryEntries();
            RevealLibraryEntry(FindVisibleText(_editingId));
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
            EnsureDraftRow();
            if (_isTextDraft)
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
            // WinUI raises this after the text is set. Rebuilding rows that already match it would drop their focus.
            if (_ready && !_refreshing && LibrarySearch.Text != _shownSearch)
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
