// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.ComponentModel;
using System.Runtime.InteropServices;

namespace TypeThat.Windows
{
    public sealed class InputInterruptionMonitor : IDisposable
    {
        // Swallow excess key presses rather than queuing unbounded input.
        public const int MaxPendingKeyPresses = 16;

        private static readonly TimeSpan IdleTimeout = TimeSpan.FromSeconds(30);
        private readonly HookProcedure _keyboardCallback;
        private readonly HookProcedure _mouseCallback;
        private readonly SemaphoreSlim? _keyPresses;
        private readonly bool[] _swallowed = new bool[256];
        private readonly CommandModifiers _modifiers = new(IsDown);
        private nint _keyboardHook;
        private nint _mouseHook;
        private int _interrupted;
        private int _stopRequested;

        public InputInterruptionMonitor(bool driveTyping)
        {
            if (driveTyping)
            {
                _keyPresses = new SemaphoreSlim(0, MaxPendingKeyPresses);
            }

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

        internal enum KeyRole
        {
            Ignore,
            Advance,
            Interrupt,
            Stop,
        }

        // Pause on idle so the hook doesn't keep swallowing keys after the user has moved on.
        public async Task WaitForKeyPressAsync(CancellationToken cancellationToken)
        {
            var keyPresses = _keyPresses ?? throw new InvalidOperationException("This monitor doesn't drive typing.");
            if (!await keyPresses.WaitAsync(IdleTimeout, cancellationToken).ConfigureAwait(false))
            {
                Interlocked.Exchange(ref _interrupted, 1);
                throw new OperationCanceledException("No key was pressed to continue typing.");
            }
        }

        // Typing keys are those that type a character or Space, Enter, Tab or Backspace, pressed without Ctrl, Alt or the
        // Windows key. AltGr doesn't count as Ctrl or Alt. Shift, Ctrl, Alt, Windows and lock keys are ignored, so a shortcut
        // doesn't type by its modifier alone.
        public static bool IsTypingKey(uint virtualKey, bool commandModifierHeld) =>
            Classify(virtualKey, commandModifierHeld) == KeyRole.Advance;

        internal static KeyRole Classify(uint virtualKey, bool commandModifierHeld) => virtualKey switch
        {
            0x1B => KeyRole.Stop,
            0x10 or 0x11 or 0x12 or (>= 0xA0 and <= 0xA5) or 0x5B or 0x5C or 0x14 or 0x90 or 0x91 => KeyRole.Ignore,
            _ when commandModifierHeld => KeyRole.Interrupt,
            0x08 or 0x09 or 0x0D or 0x20 or (>= 0x30 and <= 0x39) or (>= 0x41 and <= 0x5A) or (>= 0x60 and <= 0x6F) or
                (>= 0xBA and <= 0xC0) or (>= 0xDB and <= 0xDF) or 0xE2 => KeyRole.Advance,
            _ => KeyRole.Interrupt,
        };

        internal void RequestStop()
        {
            Interlocked.Exchange(ref _stopRequested, 1);
            Interrupt();
        }

        internal void Interrupt() => Interlocked.Exchange(ref _interrupted, 1);

        private delegate nint HookProcedure(int code, nint message, nint data);

        public void Dispose()
        {
            ReleaseHook(ref _mouseHook);
            ReleaseHook(ref _keyboardHook);
            GC.KeepAlive(_keyboardCallback);
            GC.KeepAlive(_mouseCallback);
            _keyPresses?.Dispose();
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
                if (_keyPresses is not null)
                {
                    if (DriveTyping(message, key.VirtualKey & 0xFF, key.ScanCode))
                    {
                        return 1;
                    }
                }
                else if (key.VirtualKey == 0x1B)
                {
                    RequestStop();
                }
                else
                {
                    Interlocked.Exchange(ref _interrupted, 1);
                }
            }

            return NativeMethods.CallNextHookEx(0, code, message, data);
        }

        // Runs in the hook, so it only records the key and returns; the playback thread checks the field and types. Returns
        // whether to swallow the key. A swallowed key's release is swallowed too, so the app never sees half a key press.
        private bool DriveTyping(nint message, uint virtualKey, uint scanCode)
        {
            var down = message is 0x0100 or 0x0104;
            _modifiers.Track(virtualKey, scanCode, down);
            if (!down)
            {
                if (_swallowed[virtualKey])
                {
                    _swallowed[virtualKey] = false;
                    return true;
                }

                return false;
            }

            switch (Classify(virtualKey, _modifiers.Held))
            {
                case KeyRole.Advance when !Interrupted:
                    _swallowed[virtualKey] = true;
                    if (_keyPresses!.CurrentCount < MaxPendingKeyPresses)
                    {
                        _keyPresses.Release();
                    }

                    return true;
                case KeyRole.Stop:
                    RequestStop();
                    return false;
                case KeyRole.Ignore:
                    return false;
                default:
                    Interlocked.Exchange(ref _interrupted, 1);
                    return false;
            }
        }

        internal static bool IsDown(int virtualKey) => (NativeMethods.GetAsyncKeyState(virtualKey) & 0x8000) != 0;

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
