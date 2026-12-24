// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;
using Microsoft.Windows.ApplicationModel.Resources;
using TypeThat.App.Editor;
using TypeThat.App.Picker;
using TypeThat.Core;
using TypeThat.Data;

namespace TypeThat.App;

public partial class App : Application
{
    private readonly DispatcherQueue _dispatcher = DispatcherQueue.GetForCurrentThread();
    private readonly ResourceLoader _resources = new();
    private MainWindow? _window;
    private PickerWindow? _picker;
    private TypeThatPage? _editor;
    private AppData? _data;
    private UpdateCheck? _updates;
    private DispatcherQueueTimer? _updateTimer;
    private TrayIcon? _tray;
    private DispatcherQueueTimer? _trayWait;
    private IDisposable? _foregroundShortcuts;
    private AppMessage? _pickerWarning;
    private bool _showRequested;
    private bool _closing;
    private bool _creatingText;

    public App() => InitializeComponent();

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        var launch = LaunchOptions.Parse(Environment.GetCommandLineArgs());
        if (launch is null)
        {
            _window = new MainWindow();
            _window.ShowStartupError(_resources.GetString("InvalidArguments"));
            return;
        }

        try
        {
            var current = AppInstance.GetCurrent();
            current.Activated += (_, _) => _dispatcher.TryEnqueue(ShowEditor);
            var instance = AppInstance.FindOrRegisterForKey(launch.InstanceKey);
            if (!instance.IsCurrent)
            {
                if (!launch.Background)
                {
                    await instance.RedirectActivationToAsync(current.GetActivatedEventArgs());
                }

                Exit();
                return;
            }
        }
        catch (Exception exception) when (exception is COMException or InvalidOperationException or UnauthorizedAccessException)
        {
            _window = new MainWindow();
            _window.ShowStartupError(_resources.GetString("ActivationFailed"));
            return;
        }

        var window = new MainWindow();
        try
        {
            _data = await AppData.OpenAsync(launch.DataDirectory);
            var unhandled = new TypeThatUnhandled(_data.Log);
            UnhandledException += (_, args) => unhandled.Log(args.Exception);
            AppDomain.CurrentDomain.UnhandledException += (_, args) => unhandled.Log(args.ExceptionObject as Exception);
            TaskScheduler.UnobservedTaskException += (_, args) => unhandled.Log(args.Exception);
            AppDomain.CurrentDomain.FirstChanceException += unhandled.OnFirstChance;
            _data.Log("app.start");
            if (FirstRunLibrary.NeedsSetup(_data.DataDirectory))
            {
                _window = window;
                if (!await window.ChooseLibraryAsync(_data.DataDirectory))
                {
                    window.Close();
                    return;
                }

                _showRequested = true;
            }

            window.AppWindow.Closing += Closing;
            _picker = new PickerWindow(_data, ShowEditor);
            _picker.Warning += message => ShowPickerWarning(window, message);
            _picker.Released += AnnounceNewVersion;
            window.Activated += Activated;
            if (window.AppWindow.IsVisible)
            {
                _foregroundShortcuts = _picker.SuspendShortcuts(forEditor: true);
            }

            await _picker.ReloadLibraryAsync();
            _updates = new UpdateCheck(_data, typeof(App).Assembly.GetName().Version!);
            _updates.Changed += (_, _) => AnnounceNewVersion();
            _editor = new TypeThatPage(_data, window, _picker, _updates);
            window.SetEditor(_editor);
            _data.LibraryChanged += LibraryChanged;
            window.Closed += Closed;
        }
        catch (Exception exception) when (IsExpectedError(exception))
        {
            _data?.Log("app.start.refused");
            window.AppWindow.Closing -= Closing;
            window.Activated -= Activated;
            _picker?.Shutdown();
            ResumeShortcuts();
            _window = window;
            window.ShowStartupError(_resources.GetString(_data is null && exception is JsonException or InvalidDataException or ArgumentException
                ? "InvalidSettings"
                : "OpenFailed"));
            return;
        }

        _window = window;
        try
        {
            _tray = new TrayIcon(window, ShowEditor, RequestExit, TrayAvailable, TrayUnavailable, GetTrayState, RequestNewText, SetShortcutsEnabled);
        }
        catch (Exception exception) when (IsExpectedError(exception))
        {
            _tray = null;
        }

        if (_tray?.IsAvailable != true)
        {
            TrayUnavailable();
        }

        window.WindowStateChanged += WindowStateChanged;
        if (!launch.Background || _showRequested)
        {
            ShowEditor();
        }
        else if (_tray?.IsAvailable == true)
        {
            NotifyOfEarlierWarning();
        }

        // Look every hour, so that a PC that was asleep or offline doesn't wait another day.
        _updateTimer = _dispatcher.CreateTimer();
        _updateTimer.IsRepeating = false;
        _updateTimer.Interval = TimeSpan.FromMinutes(1);
        _updateTimer.Tick += async (timer, _) =>
        {
            AnnounceNewVersion();
            await _updates.CheckAsync();
            if (_window is not null)
            {
                timer.Interval = TimeSpan.FromHours(1);
                timer.Start();
            }
        };
        _updateTimer.Start();
    }

    private void AnnounceNewVersion()
    {
        if (_tray is { IsAvailable: true } tray && _picker is not null)
        {
            _updates?.Announce(_picker.InUse, version =>
                tray.TryShowNewVersion(AppMessage.ForVersion(_resources.GetString, "NewVersion", version), () => _editor?.OpenReleases(ShowEditor)));
        }
    }

    internal static bool IsExpectedError(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or ArgumentException or
            InvalidOperationException or Win32Exception or COMException or NotSupportedException;

    private void ShowEditor()
    {
        _showRequested = true;
        if (_trayWait?.IsRunning == true)
        {
            _trayWait.Stop();
            ShowTrayWarning();
        }

        _window?.ShowEditor();
    }

    private TrayMenuState GetTrayState()
    {
        if (_picker is null || _editor is null)
        {
            return default;
        }

        var available = !_closing && !_creatingText && _picker.CanToggleShortcuts;
        return new TrayMenuState(
            CanNewText: available && _editor.CanNewText,
            ShortcutsEnabled: !_picker.ShortcutsPaused,
            CanToggleShortcuts: available && _editor.CanToggleShortcuts,
            ShortcutRegistrationFailed: _picker.ShortcutRegistrationFailed);
    }

    private void RequestNewText()
    {
        _dispatcher.TryEnqueue(async () =>
        {
            if (_editor is null || !GetTrayState().CanNewText)
            {
                return;
            }

            _creatingText = true;
            try
            {
                ShowEditor();
                await _editor.NewTextAsync();
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                _data?.Log("operation.failed");
                _window?.ShowWarning(_resources.GetString("NewTextFailed"));
            }
            finally
            {
                _creatingText = false;
            }
        });
    }

    private void SetShortcutsEnabled(bool enabled)
    {
        var state = GetTrayState();
        if (state.CanToggleShortcuts && enabled != state.ShortcutsEnabled)
        {
            // The picker owns both the session preference and any registration failure warning.
            _picker?.TrySetShortcutsPaused(!enabled);
        }
    }

    // The warning says that Close exits, which is no longer true.
    private void TrayAvailable()
    {
        _window?.ClearWarning(_resources.GetString("TrayUnavailable"));
        if (_trayWait?.IsRunning == true)
        {
            _trayWait.Stop();
            if (NotifyOfEarlierWarning())
            {
                // A second notification would replace the warning. The new version can wait.
                return;
            }
        }

        AnnounceNewVersion();
    }

    private void TrayUnavailable()
    {
        _data?.Log("operation.failed");
        if (_tray?.IsRetrying == true && _window?.AppWindow.IsVisible == false)
        {
            // The icon is often just late. Don't open a window that nobody asked for unless it stays missing.
            _trayWait = _dispatcher.CreateTimer();
            _trayWait.IsRepeating = false;
            _trayWait.Interval = TimeSpan.FromMinutes(1);
            _trayWait.Tick += (_, _) => ShowTrayWarning();
            _trayWait.Start();
            return;
        }

        ShowTrayWarning();
    }

    private void ShowTrayWarning()
    {
        _window?.ShowWarning(_resources.GetString("TrayUnavailable"));
        if (_window is not null && !_window.AppWindow.IsVisible)
        {
            // An Explorer restart or tooltip refresh can fail while another app still has the typing target.
            _window.AppWindow.Show(activateWindow: false);
        }
    }

    private void ShowPickerWarning(MainWindow window, AppMessage message)
    {
        _pickerWarning = message;
        window.ShowWarning(message.Text);
        _tray?.RefreshTooltip();
        if (_tray is not null && _foregroundShortcuts is null)
        {
            NotifyInBackground(window, message);
        }
    }

    // A sign-in shortcut conflict can arrive before the notification icon exists.
    private bool NotifyOfEarlierWarning()
    {
        if (_window is not { HasWarning: true } window || _pickerWarning is not { } warning)
        {
            return false;
        }

        NotifyInBackground(window, warning);
        return true;
    }

    private void NotifyInBackground(MainWindow window, AppMessage message)
    {
        // Never activate a window over the typing target.
        if (_tray?.TryShowWarning(message) != true)
        {
            _data?.Log("operation.failed");
            window.AnnounceWarning(message);
        }
        else
        {
            _pickerWarning = null;
        }
    }

    private void Activated(object sender, WindowActivatedEventArgs args)
    {
        var window = (MainWindow)sender;
        if (args.WindowActivationState == WindowActivationState.Deactivated || !window.AppWindow.IsVisible || window.IsMinimized)
        {
            ResumeShortcuts();
        }
        else
        {
            _foregroundShortcuts ??= _picker?.SuspendShortcuts(forEditor: true);
        }
    }

    private void ResumeShortcuts()
    {
        var suspension = _foregroundShortcuts;
        _foregroundShortcuts = null;
        suspension?.Dispose();
        _tray?.RefreshTooltip();
    }

    private void LibraryChanged(object? sender, EventArgs args) => _dispatcher.TryEnqueue(async () =>
    {
        if (_picker is not null)
        {
            try
            {
                await _picker.ReloadLibraryAsync();
                _tray?.RefreshTooltip();
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                _data?.Log("picker.library.failed");
                if (_window is not null)
                {
                    ShowPickerWarning(_window, AppMessage.Fixed(_resources.GetString, "ReloadFailed"));
                }
            }
        }
    });

    private void WindowStateChanged(object? sender, WinUIEx.WindowState state)
    {
        if (state != WinUIEx.WindowState.Minimized ||
            _data?.WindowBehavior.OnMinimize(_tray?.IsAvailable == true) != WindowAction.HideInTray)
        {
            return;
        }

        // Let Windows finish minimizing before hiding. A restore or exit may win the race.
        _dispatcher.TryEnqueue(() =>
        {
            if (!_closing && !_creatingText && _window is { IsMinimized: true } window && window.AppWindow.IsVisible &&
                _tray?.IsAvailable == true)
            {
                HideInTray(window.AppWindow);
            }
        });
    }

    private void Closing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        args.Cancel = true;
        if (_closing || _creatingText || _editor is null || _data is null)
        {
            return;
        }

        if (_data.WindowBehavior.OnClose(_tray?.IsAvailable == true) == WindowAction.Exit)
        {
            RequestExit();
        }
        else
        {
            HideInTray(sender);
        }
    }

    private void HideInTray(AppWindow window)
    {
        if (_tray?.EnsureAvailable() != true)
        {
            TrayUnavailable();
            return;
        }

        window.Hide();
        ResumeShortcuts();
    }

    private void RequestExit(bool uninstall = false)
    {
        if (_closing || _creatingText || _editor is null || _window is null)
        {
            return;
        }

        _closing = true;
        _dispatcher.TryEnqueue(async () =>
        {
            try
            {
                if (!uninstall)
                {
                    ShowEditor();
                }

                if (await _editor.CanCloseAsync(promptToDiscard: !uninstall))
                {
                    _window.AppWindow.Closing -= Closing;
                    _window.Close();
                }
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                _data?.Log("operation.failed");
                _window?.ShowWarning(_resources.GetString("ExitFailed"));
            }
            finally
            {
                _closing = false;
            }
        });
    }

    private void Closed(object sender, WindowEventArgs args)
    {
        _updateTimer?.Stop();
        _trayWait?.Stop();
        _tray?.Dispose();
        _tray = null;
        if (_window is not null)
        {
            _window.Activated -= Activated;
            _window.WindowStateChanged -= WindowStateChanged;
        }

        if (_data is not null)
        {
            _data.LibraryChanged -= LibraryChanged;
            _data.Log("app.exit");
        }

        _editor = null;
        _window = null;
        _picker?.Shutdown();
        _picker = null;
        ResumeShortcuts();
    }
}
