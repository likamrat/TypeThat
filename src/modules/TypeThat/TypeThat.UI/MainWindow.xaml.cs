// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Automation;
using Microsoft.PowerToys.Common.UI.Controls.Window;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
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
        private SavedText[] _texts = [];
        private ActiveLibraryStore.PlaybackLibrary? _library;
        private Task<bool>? _reload;
        private WindowsPlaybackTarget? _target;
        private CancellationTokenSource? _playback;
        private InputInterruptionMonitor? _interruption;
        private bool _ready;
        private bool _hotkeyRegistered;
        private bool _closed;
        private bool _shutdownRequested;
        private bool _refreshingSharedLibrary;

        public MainWindow(string dataDirectory, bool background)
        {
            InitializeComponent();
            _background = background;
            _store = new ActiveLibraryStore(dataDirectory);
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

                return true;
            });
            _interruptTimer.Tick += (_, _) =>
            {
                if (_interruption is not null && (_interruption.Interrupted || _target?.IsCurrent() != true))
                {
                    _playback?.Cancel();
                }
            };
            _libraryTimer.Tick += async (_, _) => await RefreshSharedLibraryAsync();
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

        private void Report(string key, InfoBarSeverity severity = InfoBarSeverity.Informational)
        {
            StatusBar.Message = GetString(key);
            StatusBar.Severity = severity;
            StatusBar.IsOpen = true;
        }

        private static bool IsExpectedError(Exception exception) =>
            exception is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or ArgumentException or
                InvalidOperationException or Win32Exception or ElementNotAvailableException or COMException;

        private void ShowError(Exception exception, string fallback)
        {
            ((App)Application.Current).LogError(exception);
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
                }
                catch (Win32Exception exception)
                {
                    ShowError(exception, exception.NativeErrorCode == 1409 ? "PickerShortcutInUse" : "PickerShortcutFailed");
                }
            }
        }

        public async Task ReloadLibraryAsync() => await EnsureLibraryAsync();

        private async Task RefreshSharedLibraryAsync()
        {
            if (_refreshingSharedLibrary || _closed)
            {
                return;
            }

            _refreshingSharedLibrary = true;
            try
            {
                if (_library?.IsShared == true)
                {
                    await Task.Run(() => _store.ReadAsync());
                }

                if (!_closed)
                {
                    await EnsureLibraryAsync();
                }
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                if (!_closed)
                {
                    ShowError(exception, "LoadTextsFailed");
                }
            }
            finally
            {
                _refreshingSharedLibrary = false;
            }
        }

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

                if (previous is not null && !previous.IsSameSelection(next))
                {
                    _playback?.Cancel();
                    _shortcuts.Apply(new TextLibrary());
                }

                if (previous is null || !_ready || !previous.IsSameSelection(next) || !_texts.SequenceEqual(next.Library.Texts))
                {
                    var selected = (PickerList.SelectedItem as SavedText)?.Id;
                    _shortcuts.Apply(next.Library);
                    _texts = next.Library.Texts;
                    RefreshTexts(selected);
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
            var visible = _texts.Where(text =>
                text.Name.Contains(PickerSearch.Text, StringComparison.CurrentCultureIgnoreCase) ||
                text.Text.Contains(PickerSearch.Text, StringComparison.CurrentCultureIgnoreCase)).ToArray();
            PickerList.ItemsSource = visible;
            if (visible.Length > 0)
            {
                PickerList.SelectedItem = visible.FirstOrDefault(text => text.Id == selected) ?? visible[0];
            }
        }

        public static string SourceGlyph(string? sourceFileName) => sourceFileName is null ? "\uE765" : "\uE8A5";

        public static string SourceDescription(string? sourceFileName) => sourceFileName is null
            ? SharedResources.GetString("SourceManual")
            : string.Format(System.Globalization.CultureInfo.CurrentCulture, SharedResources.GetString("SourceImported"), sourceFileName);

        // Templated items otherwise expose the record's ToString() to assistive technology.
        private void PickerList_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            if (!args.InRecycleQueue && args.Item is SavedText text)
            {
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(args.ItemContainer, text.Name);
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(args.ItemContainer, SourceDescription(text.SourceFileName));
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
                StatusBar.IsOpen = false;
                this.Show();
                Activate();
                PickerSearch.Focus(FocusState.Programmatic);
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                ShowError(exception, "OpenPickerFailed");
                this.Show();
                Activate();
            }
        }

        private void Type_Click(object sender, RoutedEventArgs e) => TypeSelectedText(0);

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

            if (PickerList.SelectedItem is not SavedText text)
            {
                Report("ChooseText", InfoBarSeverity.Warning);
                return;
            }

            var selection = _library;
            if (await EnsureLibraryAsync() && _playback is null && _library is not null && selection?.IsSameSelection(_library) == true && _texts.Contains(text))
            {
                await TypeTextAsync(text, activationKey);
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
                    await TypeTextAsync(text, text.Shortcut?.Key ?? 0);
                }
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                ShowError(exception, "TypingFailed");
                this.Show();
                Activate();
            }
        }

        private async Task TypeTextAsync(SavedText text, uint activationKey)
        {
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

                using var interruption = new InputInterruptionMonitor();
                _interruption = interruption;
                target.MonitorInterruption(interruption);
                _interruptTimer.Start();
                await Task.Run(() => _engine.PlayAsync(text, target, cancellation.Token), cancellation.Token);
                Report("Finished");
            }
            catch (OperationCanceledException)
            {
                Report("Stopped");
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                ShowError(exception, "TypingFailed");
                this.Show();
                Activate();
            }
            finally
            {
                if (!_closed)
                {
                    _interruptTimer.Stop();
                }

                _interruption = null;
                _playback = null;
            }
        }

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
