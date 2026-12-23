// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace TypeThat.Windows
{
    internal static partial class NativeMethods
    {
        internal static readonly nuint InputTag = (nuint)Random.Shared.Next(1, int.MaxValue);

        [LibraryImport("user32.dll", EntryPoint = "SetWindowsHookExW", SetLastError = true)]
        internal static partial nint SetWindowsHookEx(int type, nint callback, nint module, uint thread);

        [LibraryImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool UnhookWindowsHookEx(nint hook);

        [LibraryImport("user32.dll")]
        internal static partial nint CallNextHookEx(nint hook, int code, nint message, nint data);

        [LibraryImport("user32.dll")]
        internal static partial nint GetForegroundWindow();

        [LibraryImport("user32.dll", SetLastError = true)]
        internal static partial uint GetWindowThreadProcessId(nint window, out uint processId);

        [LibraryImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool SetForegroundWindow(nint window);

        [LibraryImport("user32.dll")]
        internal static partial short GetAsyncKeyState(int key);

        [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
        internal static partial nint GetWindowLongPtr(nint window, int index);

        internal static unsafe string GetClassName(nint window)
        {
            const int Capacity = 257;
            var name = stackalloc char[Capacity];
            return new string(name, 0, GetClassName(window, name, Capacity));
        }

        [LibraryImport("user32.dll", EntryPoint = "GetClassNameW", SetLastError = true)]
        private static unsafe partial int GetClassName(nint window, char* name, int capacity);

        internal static nint GetFocusedControl(nint window)
        {
            var info = new GuiThreadInfo { Size = Marshal.SizeOf<GuiThreadInfo>() };
            return GetGUIThreadInfo(GetWindowThreadProcessId(window, out _), ref info) ? info.Focus : 0;
        }

        [LibraryImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);

        [LibraryImport("user32.dll")]
        internal static partial nint GetAncestor(nint window, uint relation);

        [LibraryImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool IsWindowUnicode(nint window);

        [LibraryImport("user32.dll", EntryPoint = "SendMessageTimeoutW", SetLastError = true)]
        internal static partial nint SendMessageTimeout(nint window, uint message, out int start, out int end, uint flags, uint timeout, out nuint result);

        [LibraryImport("user32.dll", EntryPoint = "SendMessageTimeoutW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
        internal static partial nint SendMessageTimeout(nint window, uint message, nint parameter, string text, uint flags, uint timeout, out nuint result);

        [LibraryImport("user32.dll", SetLastError = true)]
        internal static unsafe partial uint SendInput(uint count, Input* inputs, int size);

        [LibraryImport("kernel32.dll", SetLastError = true)]
        internal static partial SafeProcessHandle OpenProcess(
            uint access,
            [MarshalAs(UnmanagedType.Bool)] bool inheritHandle,
            uint processId);

        [LibraryImport("advapi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool OpenProcessToken(SafeProcessHandle process, uint access, out SafeAccessTokenHandle token);

        [LibraryImport("advapi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool GetTokenInformation(SafeAccessTokenHandle token, int informationClass, out int information, uint length, out uint returnedLength);

        [StructLayout(LayoutKind.Sequential)]
        private struct GuiThreadInfo
        {
            internal int Size;
            internal uint Flags;
            internal nint Active;
            internal nint Focus;
            internal nint Capture;
            internal nint MenuOwner;
            internal nint MoveSize;
            internal nint Caret;
            internal int CaretLeft;
            internal int CaretTop;
            internal int CaretRight;
            internal int CaretBottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct KeyboardInput
        {
            internal ushort VirtualKey;
            internal ushort ScanCode;
            internal uint Flags;
            internal uint Time;
            internal nuint ExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct KeyboardHookData
        {
            internal uint VirtualKey;
            internal uint ScanCode;
            internal uint Flags;
            internal uint Time;
            internal nuint ExtraInfo;
        }

        [StructLayout(LayoutKind.Explicit, Size = 40)]
        internal struct Input
        {
            [FieldOffset(0)]
            internal uint Type;

            [FieldOffset(8)]
            internal KeyboardInput Keyboard;
        }
    }
}
