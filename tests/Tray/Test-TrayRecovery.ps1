# Copyright (c) 2026 Lior Kamrat
# Licensed under the MIT license. See LICENSE in the project root.

# Starts a built app at sign-in before the taskbar exists, then checks that its tray icon appears.
# Everything runs on a private desktop with a stand-in taskbar and a temporary library.
param([Parameter(Mandatory)][string] $AppDirectory)

$ErrorActionPreference = 'Stop'
$app = (Resolve-Path -LiteralPath (Join-Path $AppDirectory 'TypeThat.exe')).Path
Add-Type -TypeDefinition @'
using System;
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

public sealed class PrivateDesktop : IDisposable
{
    private delegate IntPtr WndProc(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    private delegate bool EnumProc(IntPtr window, IntPtr lParam);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WindowClass { public uint Style; public WndProc Proc; public int ClassExtra, WindowExtra; public IntPtr Instance, Icon, Cursor, Background; public string Menu, Name; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StartupInfo { public int Size; public string Reserved, Desktop, Title; public int X, Y, Width, Height, XChars, YChars, Fill, Flags; public short Show, Reserved2; public IntPtr Reserved3, Input, Output, Error; }
    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInfo { public IntPtr Process, Thread; public int ProcessId, ThreadId; }
    [StructLayout(LayoutKind.Sequential)]
    private struct CopyData { public IntPtr Kind; public int Size; public IntPtr Data; }

    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr CreateDesktopW(string name, IntPtr device, IntPtr mode, int flags, uint access, IntPtr security);
    [DllImport("user32", SetLastError = true)] private static extern bool SetThreadDesktop(IntPtr desktop);
    [DllImport("user32")] private static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("user32")] private static extern bool EnumDesktopWindows(IntPtr desktop, EnumProc callback, IntPtr lParam);
    [DllImport("user32")] private static extern uint GetWindowThreadProcessId(IntPtr window, out int processId);
    [DllImport("user32")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern int GetWindowTextW(IntPtr window, StringBuilder text, int size);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessageW(string name);
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] private static extern ushort RegisterClassW(ref WindowClass type);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern bool UnregisterClassW(string name, IntPtr instance);
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr CreateWindowExW(int extended, string type, string title, uint style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr data);
    [DllImport("user32")] private static extern bool DestroyWindow(IntPtr window);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern IntPtr DefWindowProcW(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32")] private static extern bool PostMessageW(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32")] private static extern bool PeekMessageW(byte[] message, IntPtr window, uint first, uint last, uint remove);
    [DllImport("user32")] private static extern IntPtr DispatchMessageW(byte[] message);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool CreateProcessW(string file, StringBuilder command, IntPtr process, IntPtr thread, bool inherit, int flags, IntPtr environment, string directory, ref StartupInfo startup, out ProcessInfo info);
    [DllImport("kernel32")] private static extern bool CloseHandle(IntPtr handle);

    private readonly string _name = "TypeThatTray-" + Guid.NewGuid().ToString("N");
    private readonly ConcurrentQueue<Action> _work = new ConcurrentQueue<Action>();
    private readonly Thread _thread;
    private readonly WndProc _proc;
    private IntPtr _desktop, _taskbar;
    private volatile bool _stop;

    // The icons that the current stand-in taskbar shows, and how many icon requests it received.
    public volatile int Icons, Requests;
    // How many more add requests to turn down, as a busy taskbar does.
    public volatile int Refuse;

    public PrivateDesktop()
    {
        _proc = TaskbarProc;
        _desktop = CreateDesktopW(_name, IntPtr.Zero, IntPtr.Zero, 0, 0x10000000, IntPtr.Zero);
        if (_desktop == IntPtr.Zero) throw new Win32Exception();
        _thread = new Thread(Run) { IsBackground = true };
        _thread.Start();
        Invoke(() =>
        {
            var type = new WindowClass { Proc = _proc, Name = "Shell_TrayWnd" };
            if (RegisterClassW(ref type) == 0) throw new Win32Exception();
        });
    }

    public int Start(string app, string arguments)
    {
        var startup = new StartupInfo { Desktop = "WinSta0\\" + _name };
        startup.Size = Marshal.SizeOf(startup);
        ProcessInfo info;
        if (!CreateProcessW(app, new StringBuilder("\"" + app + "\" " + arguments), IntPtr.Zero, IntPtr.Zero, false, 0, IntPtr.Zero, null, ref startup, out info)) throw new Win32Exception();
        CloseHandle(info.Process);
        CloseHandle(info.Thread);
        return info.ProcessId;
    }

    public void ShowTaskbar()
    {
        Invoke(() =>
        {
            Icons = Requests = 0;
            _taskbar = CreateWindowExW(0x80, "Shell_TrayWnd", null, 0x80000000, 0, 0, 1, 1, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (_taskbar == IntPtr.Zero) throw new Win32Exception();
        });
    }

    public void CloseTaskbar() { Invoke(() => { DestroyWindow(_taskbar); Icons = 0; }); }

    public bool IsVisible(int processId) { return IsWindowVisible(Window(processId)); }

    public void Send(int processId, string message)
    {
        PostMessageW(Window(processId), message == "WM_CLOSE" ? 0x10 : RegisterWindowMessageW(message), IntPtr.Zero, IntPtr.Zero);
    }

    public void Dispose()
    {
        Invoke(() => { DestroyWindow(_taskbar); UnregisterClassW("Shell_TrayWnd", IntPtr.Zero); });
        _stop = true;
        _thread.Join();
        CloseDesktop(_desktop);
    }

    // The main window is created first, so it's the last TypeThat window in Z order.
    private IntPtr Window(int processId)
    {
        var found = IntPtr.Zero;
        EnumDesktopWindows(_desktop, (window, _) =>
        {
            int owner;
            GetWindowThreadProcessId(window, out owner);
            var title = new StringBuilder(64);
            GetWindowTextW(window, title, title.Capacity);
            if (owner == processId && title.ToString() == "TypeThat") found = window;
            return true;
        }, IntPtr.Zero);
        return found;
    }

    private IntPtr TaskbarProc(IntPtr window, uint message, IntPtr wParam, IntPtr lParam)
    {
        if (message != 0x4A) return DefWindowProcW(window, message, wParam, lParam);
        var copy = Marshal.PtrToStructure<CopyData>(lParam);
        if (copy.Kind != (IntPtr)1) return IntPtr.Zero;
        Requests++;
        switch (Marshal.ReadInt32(copy.Data, 4))
        {
            case 0: // NIM_ADD
                if (Refuse > 0) { Refuse--; return IntPtr.Zero; }
                // Windows turns down a second icon with the same window and ID.
                if (Icons > 0) return IntPtr.Zero;
                Icons++;
                return (IntPtr)1;
            case 2: // NIM_DELETE
                if (Icons == 0) return IntPtr.Zero;
                Icons--;
                return (IntPtr)1;
            default:
                return (IntPtr)(Icons > 0 ? 1 : 0);
        }
    }

    private void Invoke(Action action)
    {
        using (var done = new ManualResetEventSlim())
        {
            Exception failure = null;
            _work.Enqueue(() => { try { action(); } catch (Exception exception) { failure = exception; } done.Set(); });
            done.Wait();
            if (failure != null) throw failure;
        }
    }

    private void Run()
    {
        SetThreadDesktop(_desktop);
        var message = new byte[64];
        while (!_stop)
        {
            Action action;
            while (_work.TryDequeue(out action)) action();
            while (PeekMessageW(message, IntPtr.Zero, 0, 0, 1)) DispatchMessageW(message);
            Thread.Sleep(5);
        }
    }
}
'@

function Wait-Until([scriptblock] $Condition, [string] $Failure, [int] $Seconds = 20) {
    $limit = [DateTime]::UtcNow.AddSeconds($Seconds)
    while (!(& $Condition)) {
        if ([DateTime]::UtcNow -gt $limit) { throw $Failure }
        Start-Sleep -Milliseconds 50
    }
}

function Confirm-OneIcon([string] $When) {
    # Setting the icon's version is the last request. Then wait past the next retries, which must have stopped.
    Start-Sleep -Milliseconds 500
    $requests = $desktop.Requests
    Start-Sleep -Seconds 5
    if ($desktop.Icons -ne 1 -or $desktop.Requests -ne $requests) {
        throw "${When}: $($desktop.Icons) icons, $($desktop.Requests - $requests) requests after the icon appeared."
    }
    Write-Output "PASS: $When, one icon appeared and requests stopped."
}

foreach ($announced in $true, $false) {
    $data = Join-Path ([IO.Path]::GetTempPath()) "TypeThatTray-$([guid]::NewGuid().ToString('N'))"
    $null = New-Item -ItemType Directory (Join-Path $data 'Library')
    # An unlikely shortcut can't collide with an installed copy.
    Set-Content -LiteralPath (Join-Path $data 'settings.json') '{"PickerShortcut":{"Modifiers":7,"Key":135}}'
    $desktop = [PrivateDesktop]::new()
    $id = 0
    try {
        $id = $desktop.Start($app, "--background --data-directory `"$data`"")
        $process = Get-Process -Id $id
        Wait-Until { $desktop.IsVisible($id) } 'Without a tray icon, TypeThat must show its window.' 60
        if ($announced) {
            $desktop.ShowTaskbar()
            $desktop.Send($id, 'TaskbarCreated')
            Wait-Until { $desktop.Icons } 'The taskbar started after TypeThat, but the tray icon never appeared.'
            Confirm-OneIcon 'Taskbar started after TypeThat'

            $desktop.CloseTaskbar()
            $desktop.Refuse = 2
            $desktop.ShowTaskbar()
            $desktop.Send($id, 'TaskbarCreated')
            Wait-Until { $desktop.Icons } 'The taskbar restarted while busy, but the tray icon never came back.'
            Confirm-OneIcon 'Taskbar restarted while busy'
        }
        else {
            # Windows can turn down an icon while the taskbar is starting and send nothing afterward.
            $desktop.ShowTaskbar()
            Wait-Until { $desktop.Icons } 'The taskbar became ready without a message, but the tray icon never appeared.' 70
            Confirm-OneIcon 'Taskbar ready without a message'
        }

        $desktop.Send($id, 'WM_CLOSE')
        Wait-Until { !$desktop.IsVisible($id) } 'With the tray icon back, Close must hide the window.'
        if ($process.HasExited -or $desktop.Icons -ne 1) { throw 'Close must leave TypeThat running in the tray.' }
        $desktop.Send($id, 'TypeThat.CloseForUninstall')
        if (!$process.WaitForExit(20000)) { throw 'TypeThat did not exit.' }
        if ($desktop.Icons) { throw 'TypeThat left its tray icon behind.' }
        Write-Output 'PASS: Close hid the window, and exit removed the icon.'
    }
    finally {
        if ($id) { Stop-Process -Id $id -Force -ErrorAction SilentlyContinue; Wait-Process -Id $id -Timeout 10 -ErrorAction SilentlyContinue }
        $desktop.Dispose()
        Remove-Item -LiteralPath $data -Recurse -Force -ErrorAction SilentlyContinue
    }
}
