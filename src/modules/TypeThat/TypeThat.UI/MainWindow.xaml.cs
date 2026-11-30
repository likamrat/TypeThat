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
        private readonly LibraryStore _store;
        private static readonly ResourceLoader SharedResources = new();
        private readonly ResourceLoader _resources = new();
        private readonly PlaybackEngine _engine = new();
        private readonly WindowMessageHook _messageHook;
        private readonly TextShortcutRegistry _shortcuts;
        private readonly DispatcherTimer _interruptTimer = new() { Interval = TimeSpan.FromMilliseconds(25) };
        private readonly bool _background;
        private SavedText[] _texts = [];
        private WindowsPlaybackTarget? _target;
        private CancellationTokenSource? _playback;
        private InputInterruptionMonitor? _interruption;
        private bool _ready;
        private bool _hotkeyRegistered;
        private bool _closed;
        private bool _shutdownRequested;

        public MainWindow(string dataDirectory, bool background)
        {
            InitializeComponent();
            _background = background;
            _store = new LibraryStore(Path.Combine(dataDirectory, "library.json"));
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
                else if (_shortcuts.Find((int)id) is SavedText text)
                {
                    ActivateTextShortcut(text);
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

        private void ShowError(Exception exception)
        {
            StatusBar.Severity = InfoBarSeverity.Error;
            StatusBar.Message = $"{GetString("OperationFailed")} {exception.Message}";
            StatusBar.IsOpen = true;
        }

        public async Task InitializeAsync()
        {
            await ReloadLibraryAsync();
            if (_ready && !_background)
            {
                WindowsPlaybackTarget.RegisterPickerShortcut(this.GetWindowHandle());
                _hotkeyRegistered = true;
            }
        }

        public async Task ReloadLibraryAsync()
        {
            try
            {
                var library = await _store.LoadAsync();
                _shortcuts.Apply(library);
                _texts = library.Texts;
                _ready = true;
                RefreshTexts();
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                ShowError(exception);
            }
        }

        private void RefreshTexts()
        {
            PickerList.ItemsSource = _texts.Where(text =>
                text.Name.Contains(PickerSearch.Text, StringComparison.CurrentCultureIgnoreCase) ||
                text.Text.Contains(PickerSearch.Text, StringComparison.CurrentCultureIgnoreCase)).ToArray();
            if (PickerList.Items.Count > 0)
            {
                PickerList.SelectedIndex = 0;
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

        public void OpenPicker()
        {
            if (!_ready || _playback is not null)
            {
                Report("Busy", InfoBarSeverity.Warning);
                return;
            }

            try
            {
                _target = null;
                _target = WindowsPlaybackTarget.Capture();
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
                ShowError(exception);
                this.Show();
                Activate();
            }
        }

        private void Type_Click(object sender, RoutedEventArgs e) => TypeSelectedText(0);

        // activationKey is the key that started typing (Enter in the picker, none for the button). Its release is
        // awaited before the interruption monitor starts, so that key's own key-up is not treated as user input.
        private async void TypeSelectedText(uint activationKey)
        {
            if (PickerList.SelectedItem is not SavedText text || _target is null || _playback is not null)
            {
                Report("ChooseText", InfoBarSeverity.Warning);
                return;
            }

            await TypeTextAsync(text, activationKey);
        }

        private async void ActivateTextShortcut(SavedText text)
        {
            if (_playback is not null)
            {
                Report("Busy", InfoBarSeverity.Warning);
                return;
            }

            try
            {
                _target = WindowsPlaybackTarget.Capture();
                await TypeTextAsync(text, text.Shortcut?.Key ?? 0);
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                ShowError(exception);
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
                var target = _target ?? throw new InvalidOperationException("The destination is unavailable.");
                this.Hide();
                if (!target.Restore())
                {
                    throw new InvalidOperationException("The original destination could not be restored.");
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
                        throw new InvalidOperationException("Release the activation shortcut before typing.");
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
                ShowError(exception);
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
                ShowError(exception);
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
