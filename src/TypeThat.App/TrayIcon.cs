// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Runtime.CompilerServices;
using Microsoft.UI.Dispatching;
using Microsoft.Windows.ApplicationModel.Resources;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;
using WinUIEx;
using WinUIEx.Messaging;
using static Windows.Win32.UI.Shell.NOTIFY_ICON_DATA_FLAGS;
using static Windows.Win32.UI.Shell.NOTIFY_ICON_INFOTIP_FLAGS;
using static Windows.Win32.UI.Shell.NOTIFY_ICON_MESSAGE;
using static Windows.Win32.UI.WindowsAndMessaging.MENU_ITEM_FLAGS;
using static Windows.Win32.UI.WindowsAndMessaging.TRACK_POPUP_MENU_FLAGS;

namespace TypeThat.App;

internal readonly record struct TrayMenuState(
    bool CanNewText,
    bool ShortcutsEnabled,
    bool CanToggleShortcuts,
    bool ShortcutRegistrationFailed);

internal sealed class TrayIcon : IDisposable
{
    private const uint Callback = PInvoke.WM_APP + 27;
    private const uint KeySelect = PInvoke.NIN_SELECT | 1;
    private const int Open = 1;
    private const int Exit = 2;
    private const int NewText = 3;
    private const int ToggleShortcuts = 4;
    private static readonly TimeSpan FirstRetry = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan LongestRetry = TimeSpan.FromMinutes(1);
    private readonly uint _taskbarCreated = PInvoke.RegisterWindowMessage("TaskbarCreated");
    private readonly WindowMessageMonitor _monitor;
    private readonly DispatcherQueueTimer _retry;
    private readonly Action _open;
    private readonly Action<bool> _exit;
    private readonly Action _available;
    private readonly Action _unavailable;
    private readonly Func<TrayMenuState> _getState;
    private readonly Action _newText;
    private readonly Action<bool> _setShortcutsEnabled;
    private readonly ResourceLoader _resources = new();
    private NOTIFYICONDATAW _icon;
    private Action _selectNotification;

    internal TrayIcon(MainWindow window, Action open, Action<bool> exit, Action available, Action unavailable,
        Func<TrayMenuState> getState, Action newText, Action<bool> setShortcutsEnabled)
    {
        _open = _selectNotification = open;
        _exit = exit;
        _available = available;
        _unavailable = unavailable;
        _getState = getState;
        _newText = newText;
        _setShortcutsEnabled = setShortcutsEnabled;
        var tooltip = Tooltip;
        _monitor = new WindowMessageMonitor(window);
        _monitor.WindowMessageReceived += MessageReceived;
        _icon = new NOTIFYICONDATAW
        {
            cbSize = (uint)Unsafe.SizeOf<NOTIFYICONDATAW>(),
            hWnd = (HWND)window.GetWindowHandle(),
            uID = 1,
            uFlags = NIF_ICON | NIF_MESSAGE | NIF_TIP | NIF_SHOWTIP,
            uCallbackMessage = Callback,
            hIcon = LoadIcon(),
            szTip = tooltip,
            Anonymous = { uVersion = PInvoke.NOTIFYICON_VERSION_4 },
        };
        _retry = window.DispatcherQueue.CreateTimer();
        _retry.IsRepeating = false;
        _retry.Interval = FirstRetry;
        _retry.Tick += Retry;
        EnsureAvailable();
    }

    internal bool IsAvailable { get; private set; }

    internal bool IsRetrying => _retry.IsRunning;

    private string Tooltip => _getState() switch
    {
        { ShortcutsEnabled: false } => _resources.GetString("TrayShortcutsOffTip"),
        { ShortcutRegistrationFailed: true } => _resources.GetString("TrayShortcutWarningTip"),
        _ => "TypeThat",
    };

    internal void RefreshTooltip()
    {
        if (IsAvailable && _icon.szTip.ToString() != Tooltip && !EnsureAvailable())
        {
            _unavailable();
        }
    }

    internal bool TryShowWarning(AppMessage message) => TryNotify(message, NIIF_WARNING, _open);

    internal bool TryShowNewVersion(AppMessage message, Action select) => TryNotify(message, NIIF_INFO, select);

    private bool TryNotify(AppMessage message, NOTIFY_ICON_INFOTIP_FLAGS kind, Action select)
    {
        if (!IsAvailable)
        {
            return false;
        }

        // Keep the notification separate from the persistent icon so it isn't replayed on restore.
        var notification = _icon;
        notification.uFlags = NIF_INFO | NIF_REALTIME | NIF_SHOWTIP;
        notification.dwInfoFlags = kind | NIIF_RESPECT_QUIET_TIME;
        notification.szInfoTitle = "TypeThat";
        notification.szInfo = message.NotificationText;
        if (!PInvoke.Shell_NotifyIcon(NIM_MODIFY, notification))
        {
            return false;
        }

        _selectNotification = select;
        return true;
    }

    internal bool EnsureAvailable()
    {
        _icon.szTip = Tooltip;
        IsAvailable = (IsAvailable && PInvoke.Shell_NotifyIcon(NIM_MODIFY, _icon)) || Add();
        if (IsAvailable)
        {
            _retry.Stop();
            _retry.Interval = FirstRetry;
        }
        else
        {
            _retry.Start();
        }

        return IsAvailable;
    }

    public void Dispose()
    {
        _monitor.WindowMessageReceived -= MessageReceived;
        _monitor.Dispose();
        _retry.Tick -= Retry;
        _retry.Stop();

        // A busy taskbar can show the icon after turning it down, so remove it either way.
        PInvoke.Shell_NotifyIcon(NIM_DELETE, _icon);
        IsAvailable = false;

        if (!_icon.hIcon.IsNull)
        {
            PInvoke.DestroyIcon(_icon.hIcon);
            _icon.hIcon = default;
        }
    }

    private static unsafe HICON LoadIcon()
    {
        // The tray follows the primary display, not the monitor hosting the editor.
        int size = PInvoke.GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CXSMICON, PInvoke.GetDpiForSystem());
        fixed (char* path = Path.Combine(AppContext.BaseDirectory, "Assets", "TypeThatTray.ico"))
        {
            var image = PInvoke.LoadImage(default(HINSTANCE), path, GDI_IMAGE_TYPE.IMAGE_ICON, size, size,
                IMAGE_FLAGS.LR_LOADFROMFILE);
            return (HICON)image.Value;
        }
    }

    private bool Add()
    {
        // A busy taskbar can show the icon after turning it down, so look for that one first.
        if (_taskbarCreated == 0 || _icon.hIcon.IsNull ||
            (!PInvoke.Shell_NotifyIcon(NIM_MODIFY, _icon) && !PInvoke.Shell_NotifyIcon(NIM_ADD, _icon)))
        {
            return false;
        }

        if (PInvoke.Shell_NotifyIcon(NIM_SETVERSION, _icon))
        {
            return true;
        }

        PInvoke.Shell_NotifyIcon(NIM_DELETE, _icon);
        return false;
    }

    // At sign-in the taskbar might not exist yet, or can be too busy to add the icon and send nothing later.
    private void Retry(DispatcherQueueTimer sender, object args)
    {
        var next = sender.Interval * 2;
        sender.Interval = next < LongestRetry ? next : LongestRetry;
        Restore();
    }

    private void Restore()
    {
        var wasAvailable = IsAvailable;
        var replacement = LoadIcon();
        if (!replacement.IsNull)
        {
            PInvoke.DestroyIcon(_icon.hIcon);
            _icon.hIcon = replacement;
        }

        if (EnsureAvailable() == wasAvailable)
        {
            return;
        }

        if (wasAvailable)
        {
            _unavailable();
        }
        else
        {
            _available();
        }
    }

    private void MessageReceived(object? sender, WindowMessageEventArgs args)
    {
        var message = args.Message;
        if (MainWindow.IsUninstallRequest(message.MessageId))
        {
            args.Handled = true;
            _exit(true);
        }
        else if (_taskbarCreated != 0 && message.MessageId == _taskbarCreated)
        {
            // TaskbarCreated also fires when the primary display scale changes.
            Restore();
        }
        else if (message.MessageId == Callback && IsAvailable && (ushort)(message.LParam >> 16) == _icon.uID)
        {
            args.Handled = true;
            switch ((uint)message.LParam & 0xffff)
            {
                case PInvoke.NIN_SELECT:
                case KeySelect:
                    _open();
                    break;
                case PInvoke.NIN_BALLOONUSERCLICK:
                    _selectNotification();
                    break;
                case PInvoke.WM_CONTEXTMENU:
                    ShowMenu();
                    break;
            }
        }
    }

    private void ShowMenu()
    {
        // Version 4 doesn't define wParam for WM_CONTEXTMENU. The cursor may be on another display.
        var identifier = new NOTIFYICONIDENTIFIER
        {
            cbSize = (uint)Unsafe.SizeOf<NOTIFYICONIDENTIFIER>(),
            hWnd = _icon.hWnd,
            uID = _icon.uID,
        };
        var placement = new TPMPARAMS { cbSize = (uint)Unsafe.SizeOf<TPMPARAMS>() };
        int x, y;
        if (PInvoke.Shell_NotifyIconGetRect(identifier, out var bounds).Succeeded)
        {
            placement.rcExclude = bounds;
            x = (bounds.left + bounds.right) / 2;
            y = bounds.top;
        }
        else if (PInvoke.GetCursorPos(out var cursor))
        {
            x = cursor.X;
            y = cursor.Y;
        }
        else
        {
            MenuUnavailable();
            return;
        }

        var state = _getState();
        using var menu = PInvoke.CreatePopupMenu_SafeHandle();
        if (menu.IsInvalid || !PopulateMenu(menu, state))
        {
            MenuUnavailable();
            return;
        }

        PInvoke.SetForegroundWindow(_icon.hWnd);
        const uint flags = (uint)(TPM_RETURNCMD | TPM_RIGHTBUTTON | TPM_NONOTIFY | TPM_WORKAREA | TPM_CENTERALIGN | TPM_BOTTOMALIGN);
        int command = PInvoke.TrackPopupMenuEx(menu, flags, x, y, _icon.hWnd, placement);
        PInvoke.PostMessage(_icon.hWnd, PInvoke.WM_NULL, default, default);
        // The native menu pumps messages, so a picker or dialog could have opened since it was built.
        if (!IsAvailable)
        {
            return;
        }

        switch (command)
        {
            case Open:
                _open();
                return;
            case Exit:
                _exit(false);
                return;
            case NewText when _getState().CanNewText:
                _newText();
                return;
            case ToggleShortcuts when _getState().CanToggleShortcuts:
                _setShortcutsEnabled(!state.ShortcutsEnabled);
                break;
        }

        RefreshTooltip();
        if (IsAvailable && PInvoke.GetForegroundWindow() == _icon.hWnd)
        {
            // Escape returns focus to the tray. Don't steal it back after an outside click.
            PInvoke.Shell_NotifyIcon(NIM_SETFOCUS, _icon);
        }
    }

    private bool PopulateMenu(DestroyMenuSafeHandle menu, TrayMenuState state)
    {
        string toggle = state.ShortcutsEnabled ? "TrayTurnOffShortcuts" : "TrayTurnOnShortcuts";
        return PInvoke.AppendMenu(menu, MF_STRING, Open, _resources.GetString("TrayOpen")) &&
            PInvoke.AppendMenu(menu, state.CanNewText ? MF_ENABLED : MF_GRAYED, NewText, _resources.GetString("TrayNewText")) &&
            PInvoke.AppendMenu(menu, MF_SEPARATOR, 0) &&
            PInvoke.AppendMenu(menu, state.CanToggleShortcuts ? MF_ENABLED : MF_GRAYED, ToggleShortcuts, _resources.GetString(toggle)) &&
            PInvoke.AppendMenu(menu, MF_SEPARATOR, 0) &&
            PInvoke.AppendMenu(menu, MF_STRING, Exit, _resources.GetString("TrayExit"));
    }

    private void MenuUnavailable()
    {
        PInvoke.Shell_NotifyIcon(NIM_DELETE, _icon);
        IsAvailable = false;
        _unavailable();
    }
}
