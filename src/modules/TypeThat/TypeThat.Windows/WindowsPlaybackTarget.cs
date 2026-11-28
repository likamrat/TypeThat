// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using TypeThat.Core;

namespace TypeThat.Windows
{
    public sealed class WindowsPlaybackTarget : IPlaybackOutput
    {
        private readonly nint _window;
        private readonly int _processId;
        private readonly int _providerProcessId;
        private readonly int[] _runtimeId;
        private readonly TextDestinationKind _kind;
        private InputInterruptionMonitor? _monitor;

        private WindowsPlaybackTarget(nint window, int processId, int providerProcessId, int[] runtimeId, TextDestinationKind kind)
        {
            _window = window;
            _processId = processId;
            _providerProcessId = providerProcessId;
            _runtimeId = runtimeId;
            _kind = kind;
        }

        public static WindowsPlaybackTarget Capture()
        {
            var window = NativeMethods.GetForegroundWindow();
            if (window == 0 || NativeMethods.GetWindowThreadProcessId(window, out var processId) == 0)
            {
                throw new InvalidOperationException("No foreground destination is available.");
            }

            if (processId == Environment.ProcessId)
            {
                throw new InvalidOperationException("Click a destination field, then open TypeThat using its shortcut.");
            }

            using var process = Process.GetProcessById((int)processId);
            EnsureNotElevated(process);
            var element = AutomationElement.FromHandle(window).FindFirst(
                TreeScope.Subtree,
                new AndCondition(
                    new PropertyCondition(AutomationElement.HasKeyboardFocusProperty, true),
                    new OrCondition(
                        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit),
                        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Document))))
                ?? throw new InvalidOperationException("The destination does not expose a focused text field.");
            var providerProcessId = element.Current.ProcessId;
            ValidateElement(element, providerProcessId);
            var windowClass = GetDestinationWindowClass(element, window);
            if (providerProcessId != processId)
            {
                using var provider = Process.GetProcessById(providerProcessId);
                if (provider.SessionId != process.SessionId)
                {
                    throw new InvalidOperationException("The destination accessibility provider is in another session.");
                }

                EnsureNotElevated(provider);
            }

            if (NativeMethods.GetForegroundWindow() != window)
            {
                throw new InvalidOperationException("The destination window changed before it could be captured.");
            }

            var processName = process.ProcessName;
            return new WindowsPlaybackTarget(window, (int)processId, providerProcessId, element.GetRuntimeId(), ClassifyDestination(processName, element, windowClass));
        }

        public bool Restore()
        {
            return NativeMethods.SetForegroundWindow(_window);
        }

        public void MonitorInterruption(InputInterruptionMonitor monitor)
        {
            ArgumentNullException.ThrowIfNull(monitor);
            _monitor = monitor;
        }

        public bool IsCurrent()
        {
            return NativeMethods.GetForegroundWindow() == _window;
        }

        public void ValidateTarget(string text)
        {
            ArgumentException.ThrowIfNullOrEmpty(text);
            CheckCurrentTarget();
            DestinationInputPolicy.Validate(text, _kind);
        }

        public void WriteTextElement(string textElement)
        {
            ArgumentException.ThrowIfNullOrEmpty(textElement);
            DestinationInputPolicy.Validate(textElement, _kind);
            var inputs = textElement is "\r" or "\n" or "\r\n"
                ? KeyboardInputEncoder.LineBreak(_kind == TextDestinationKind.MultilinePrompt)
                : KeyboardInputEncoder.Unicode(textElement);
            CheckCurrentTarget();
            if ((NativeMethods.GetAsyncKeyState(0x1B) & 0x8000) != 0)
            {
                throw new OperationCanceledException("Typing stopped with Escape.");
            }

            SendSequence(inputs);
        }

        public static bool ActivationModifiersReleased(uint activationKey = 0)
        {
            if (activationKey != 0 && (NativeMethods.GetAsyncKeyState((int)activationKey) & 0x8000) != 0)
            {
                return false;
            }

            foreach (var key in new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C })
            {
                if ((NativeMethods.GetAsyncKeyState(key) & 0x8000) != 0)
                {
                    return false;
                }
            }

            return true;
        }

        public static void RegisterPickerShortcut(nint window)
        {
            // MOD_NOREPEAT | MOD_CONTROL | MOD_ALT, Ctrl+Alt+T.
            if (!NativeMethods.RegisterHotKey(window, 1, 0x4003, 0x54))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError(), "The TypeThat shortcut is already in use.");
            }
        }

        public static TextShortcut CaptureShortcut(uint key)
        {
            uint modifiers = 0;

            // Read the queued key-event state, even if a quick chord has already been released.
            if ((NativeMethods.GetKeyState(0x12) & 0x8000) != 0)
            {
                modifiers |= 1;
            }

            if ((NativeMethods.GetKeyState(0x11) & 0x8000) != 0)
            {
                modifiers |= 2;
            }

            if ((NativeMethods.GetKeyState(0x10) & 0x8000) != 0)
            {
                modifiers |= 4;
            }

            if (((NativeMethods.GetKeyState(0x5B) | NativeMethods.GetKeyState(0x5C)) & 0x8000) != 0)
            {
                modifiers |= 8;
            }

            var shortcut = new TextShortcut(modifiers, key);
            shortcut.Validate();
            return shortcut;
        }

        public static void UnregisterPickerShortcut(nint window)
        {
            if (NativeMethods.IsWindow(window) && !NativeMethods.UnregisterHotKey(window, 1))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError(), "The TypeThat shortcut could not be released.");
            }
        }

        private static void ValidateElement(AutomationElement element, int processId)
        {
            var properties = element.Current;
            if (properties.ProcessId != processId || properties.IsPassword || !properties.IsEnabled || !properties.IsKeyboardFocusable)
            {
                throw new InvalidOperationException("This destination is not an available, non-password text field.");
            }

            if (properties.ControlType != ControlType.Edit && properties.ControlType != ControlType.Document)
            {
                throw new InvalidOperationException("Click an editable text field before opening TypeThat.");
            }

            if (element.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern) && ((ValuePattern)pattern).Current.IsReadOnly)
            {
                throw new InvalidOperationException("The destination text field is read-only.");
            }
        }

        private static string GetDestinationWindowClass(AutomationElement element, nint window)
        {
            var current = element;
            for (var depth = 0; current is not null && depth < 64; depth++)
            {
                var properties = current.Current;
                if (properties.NativeWindowHandle == window)
                {
                    return properties.ClassName;
                }

                current = TreeWalker.ControlViewWalker.GetParent(current);
            }

            throw new InvalidOperationException("The focused field does not belong to the destination window.");
        }

        private static TextDestinationKind ClassifyDestination(string processName, AutomationElement element, string windowClass)
        {
            if (processName.Equals("WindowsTerminal", StringComparison.OrdinalIgnoreCase) ||
                processName.Equals("OpenConsole", StringComparison.OrdinalIgnoreCase) ||
                processName.Equals("conhost", StringComparison.OrdinalIgnoreCase) ||
                windowClass.Equals("ConsoleWindowClass", StringComparison.OrdinalIgnoreCase))
            {
                return TextDestinationKind.Terminal;
            }

            var properties = element.Current;
            var nativeEdit = properties.ClassName.Equals("Edit", StringComparison.OrdinalIgnoreCase) ||
                properties.ClassName.StartsWith("RichEdit", StringComparison.OrdinalIgnoreCase) ||
                properties.ClassName.StartsWith("WindowsForms10.EDIT.", StringComparison.OrdinalIgnoreCase);
            if (nativeEdit && properties.NativeWindowHandle != 0 &&
                (NativeMethods.GetWindowLongPtr(properties.NativeWindowHandle, -16) & 0x0004) != 0)
            {
                return TextDestinationKind.MultilineEditor;
            }

            // VS Code hosts its integrated terminal in the same process, so none of its fields get line breaks.
            if (processName.Equals("Code", StringComparison.OrdinalIgnoreCase) ||
                processName.Equals("Code - Insiders", StringComparison.OrdinalIgnoreCase))
            {
                return TextDestinationKind.SingleLine;
            }

            var aria = NativeAccessibility.ReadFocusedAria(element.GetRuntimeId());
            if (DestinationInputPolicy.DeclaresMultilineTextbox(aria.Role, aria.Properties))
            {
                return TextDestinationKind.MultilinePrompt;
            }

            return TextDestinationKind.SingleLine;
        }

        private static void EnsureNotElevated(Process process)
        {
            using var handle = NativeMethods.OpenProcess(0x1000, false, (uint)process.Id);
            if (handle.IsInvalid || !NativeMethods.OpenProcessToken(handle, 0x0008, out var token))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError(), "The destination's access level could not be checked.");
            }

            using (token)
            {
                if (!NativeMethods.GetTokenInformation(token, 20, out var elevated, sizeof(int), out _))
                {
                    throw new Win32Exception(Marshal.GetLastPInvokeError(), "The destination's access level could not be checked.");
                }

                if (elevated != 0)
                {
                    throw new InvalidOperationException("TypeThat does not type into administrator windows.");
                }
            }
        }

        private void CheckCurrentTarget()
        {
            CheckInterrupted();

            if (NativeMethods.GetForegroundWindow() != _window)
            {
                throw new InvalidOperationException("The destination window changed. Typing stopped.");
            }

            if (NativeMethods.GetWindowThreadProcessId(_window, out var processId) == 0 || processId != _processId)
            {
                throw new OperationCanceledException("The destination window's owner changed.");
            }

            var element = AutomationElement.FocusedElement ?? throw new InvalidOperationException("The destination field lost focus.");
            ValidateElement(element, _providerProcessId);
            if (!element.GetRuntimeId().AsSpan().SequenceEqual(_runtimeId) ||
                NativeMethods.GetForegroundWindow() != _window)
            {
                throw new InvalidOperationException("The destination field changed. Typing stopped.");
            }

            // The UI Automation calls above can block, so check again for input that arrived meanwhile.
            CheckInterrupted();
        }

        private void CheckInterrupted()
        {
            if (_monitor?.Interrupted == true)
            {
                throw new OperationCanceledException("User input interrupted typing.");
            }
        }

        private static unsafe void SendSequence(NativeMethods.Input[] inputs)
        {
            uint inserted;
            fixed (NativeMethods.Input* buffer = inputs)
            {
                inserted = NativeMethods.SendInput((uint)inputs.Length, buffer, sizeof(NativeMethods.Input));
            }

            if (inserted == inputs.Length)
            {
                return;
            }

            var error = Marshal.GetLastPInvokeError();
            var releases = KeyboardInputEncoder.PendingKeyReleases(inputs.AsSpan(0, (int)inserted));
            uint released = 0;
            if (releases.Length > 0)
            {
                fixed (NativeMethods.Input* releaseBuffer = releases)
                {
                    released = NativeMethods.SendInput((uint)releases.Length, releaseBuffer, sizeof(NativeMethods.Input));
                }
            }

            var message = released == releases.Length
                ? "Windows did not accept all typing events. Typing stopped; text may be partial."
                : "Windows did not accept all typing events or key releases. Release any held keys manually; text may be partial.";
            throw new Win32Exception(error, message);
        }
    }
}
