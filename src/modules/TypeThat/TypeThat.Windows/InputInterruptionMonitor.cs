// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.ComponentModel;
using System.Runtime.InteropServices;

namespace TypeThat.Windows
{
    public sealed class InputInterruptionMonitor : IDisposable
    {
        private readonly HookProcedure _keyboardCallback;
        private readonly HookProcedure _mouseCallback;
        private nint _keyboardHook;
        private nint _mouseHook;
        private int _interrupted;
        private int _stopRequested;

        public InputInterruptionMonitor()
        {
            _keyboardCallback = KeyboardCallback;
            _mouseCallback = MouseCallback;
            _keyboardHook = NativeMethods.SetWindowsHookEx(13, Marshal.GetFunctionPointerForDelegate(_keyboardCallback), 0, 0);
            if (_keyboardHook == 0)
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError(), "The typing cancellation hook could not be created.");
            }

            _mouseHook = NativeMethods.SetWindowsHookEx(14, Marshal.GetFunctionPointerForDelegate(_mouseCallback), 0, 0);
            if (_mouseHook == 0)
            {
                var error = Marshal.GetLastPInvokeError();
                Dispose();
                throw new Win32Exception(error, "The pointer cancellation hook could not be created.");
            }
        }

        public bool Interrupted => Volatile.Read(ref _interrupted) != 0;

        // Escape stops typing for good; any other input only pauses it.
        public bool StopRequested => Volatile.Read(ref _stopRequested) != 0;

        internal void RequestStop()
        {
            Interlocked.Exchange(ref _stopRequested, 1);
            Interlocked.Exchange(ref _interrupted, 1);
        }

        private delegate nint HookProcedure(int code, nint message, nint data);

        public void Dispose()
        {
            ReleaseHook(ref _mouseHook);
            ReleaseHook(ref _keyboardHook);
            GC.KeepAlive(_keyboardCallback);
            GC.KeepAlive(_mouseCallback);
        }

        private static void ReleaseHook(ref nint hook)
        {
            if (hook != 0)
            {
                if (!NativeMethods.UnhookWindowsHookEx(hook))
                {
                    throw new Win32Exception(Marshal.GetLastPInvokeError(), "A TypeThat cancellation hook could not be released.");
                }

                hook = 0;
            }
        }

        private nint KeyboardCallback(int code, nint message, nint data)
        {
            if (code >= 0 && Marshal.PtrToStructure<NativeMethods.KeyboardHookData>(data) is var key && key.ExtraInfo != NativeMethods.InputTag)
            {
                if (key.VirtualKey == 0x1B)
                {
                    RequestStop();
                }

                Interlocked.Exchange(ref _interrupted, 1);
            }

            return NativeMethods.CallNextHookEx(0, code, message, data);
        }

        private nint MouseCallback(int code, nint message, nint data)
        {
            if (code >= 0 && message is 0x0201 or 0x0204 or 0x0207 or 0x020A or 0x020B or 0x020E)
            {
                Interlocked.Exchange(ref _interrupted, 1);
            }

            return NativeMethods.CallNextHookEx(0, code, message, data);
        }
    }
}
