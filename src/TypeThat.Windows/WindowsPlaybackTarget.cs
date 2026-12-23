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
        private readonly string _providerProcessName;
        private readonly TextDestinationKind _kind;
        private readonly SentLineBreak? _sentLineBreak;
        private readonly LastFocusCheck _lastFocusCheck;
        private InputInterruptionMonitor? _monitor;

        private WindowsPlaybackTarget(nint window, int processId, int providerProcessId, string providerProcessName, int[] runtimeId, TextDestinationKind kind, nint control)
        {
            _window = window;
            _processId = processId;
            _providerProcessId = providerProcessId;
            _providerProcessName = providerProcessName;
            _runtimeId = runtimeId;
            _kind = kind;
            _lastFocusCheck = new LastFocusCheck(() => NativeMethods.GetForegroundWindow(), () => NativeMethods.GetFocusedControl(window));
            _sentLineBreak = kind == TextDestinationKind.MultilineRichEditByMessage ? SentLineBreak.For(control) : null;
        }

        public static WindowsPlaybackTarget Capture()
        {
            var window = NativeMethods.GetForegroundWindow();
            if (window == 0 || NativeMethods.GetWindowThreadProcessId(window, out var processId) == 0)
            {
                throw new TypeThatProblemException(TypeThatProblemException.Kind.NoTextField);
            }

            if (processId == Environment.ProcessId)
            {
                throw new TypeThatProblemException(TypeThatProblemException.Kind.NoTextField);
            }

            using var process = Process.GetProcessById((int)processId);
            EnsureNotElevated(process);

            // Read the element that has keyboard focus rather than searching the window for one. In apps that host
            // web content (WebView2, Electron), the web content's root document can also report keyboard focus, and
            // a search finds that read-only document before the text box inside it.
            var element = AutomationElement.FocusedElement ?? throw new TypeThatProblemException(TypeThatProblemException.Kind.NoTextField);
            var windowClass = FindDestinationWindowClass(element, window) ?? throw new TypeThatProblemException(TypeThatProblemException.Kind.NoTextField);
            var providerProcessId = element.Current.ProcessId;
            string providerProcessName;
            using (var providerProcess = Process.GetProcessById(providerProcessId))
            {
                providerProcessName = providerProcess.ProcessName;
            }

            ValidateElement(element, providerProcessId, providerProcessName);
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
                throw new TypeThatProblemException(TypeThatProblemException.Kind.DestinationChanged);
            }

            var processName = process.ProcessName;
            return new WindowsPlaybackTarget(window, (int)processId, providerProcessId, providerProcessName, element.GetRuntimeId(), ClassifyDestination(processName, element, windowClass), element.Current.NativeWindowHandle);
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

        // Some apps (Windows Terminal) return keyboard focus to the field asynchronously after their window is
        // restored. This only reports whether the exact captured field has focus again; validation still decides.
        public bool HasCapturedFieldFocus()
        {
            if (NativeMethods.GetForegroundWindow() != _window)
            {
                return false;
            }

            try
            {
                var element = AutomationElement.FocusedElement;
                return element is not null && element.GetRuntimeId().AsSpan().SequenceEqual(_runtimeId);
            }
            catch (ElementNotAvailableException)
            {
                return false;
            }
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
            var isLineBreak = textElement is "\r" or "\n" or "\r\n";
            if (_sentLineBreak is not null)
            {
                if (!(isLineBreak
                    ? _sentLineBreak.TryInsert(
                        InputInterruptionMonitor.IsDown, _lastFocusCheck.IsUnchanged, CheckStillInFront, CheckFieldAndEscape, () => Thread.Sleep(5), TimeProvider.System)
                    : _sentLineBreak.TryTrackTyping(textElement.Length, CheckStillInFront, () => Thread.Sleep(5), TimeProvider.System)))
                {
                    _monitor?.Interrupt();
                    throw new OperationCanceledException("The field didn't confirm the typed text.");
                }

                if (isLineBreak)
                {
                    return;
                }
            }

            if (!CommandModifiers.WaitForRelease(
                InputInterruptionMonitor.IsDown, _lastFocusCheck.IsUnchanged, CheckStillInFront, CheckFieldAndEscape, () => Thread.Sleep(5), TimeProvider.System))
            {
                _monitor?.Interrupt();
                throw new OperationCanceledException("Ctrl, Alt or the Windows key stayed down, or focus kept moving.");
            }

            SendSequence(isLineBreak ? KeyboardInputEncoder.LineBreak(_kind) : KeyboardInputEncoder.Unicode(textElement));
        }

        private void CheckFieldAndEscape()
        {
            CheckCurrentTarget();
            if ((NativeMethods.GetAsyncKeyState(0x1B) & 0x8000) != 0)
            {
                _monitor?.RequestStop();
                throw new OperationCanceledException("Typing stopped with Escape.");
            }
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

        private static void ValidateElement(AutomationElement element, int processId, string providerProcessName)
        {
            var properties = element.Current;
            if (properties.ProcessId != processId)
            {
                throw new TypeThatProblemException(TypeThatProblemException.Kind.NoTextField);
            }

            var controlType = properties.ControlType;
            var type = controlType == ControlType.Edit ? FocusedFieldType.Edit
                : controlType == ControlType.Document ? FocusedFieldType.Document
                : controlType == ControlType.Text ? FocusedFieldType.Text
                : FocusedFieldType.Other;
            bool? valueIsReadOnly = element.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern) ? ((ValuePattern)pattern).Current.IsReadOnly : null;
            var supportsTextPattern = (bool)element.GetCurrentPropertyValue(AutomationElement.IsTextPatternAvailableProperty);
            var windowStyle = properties.NativeWindowHandle != 0 && DestinationInputPolicy.IsNativeEditClass(properties.ClassName)
                ? (long)NativeMethods.GetWindowLongPtr(properties.NativeWindowHandle, -16)
                : 0;

            // Only read when the Value pattern can't answer, since these take extra calls into the destination.
            var accessibleState = 0;
            bool? textIsReadOnly = null;
            if (valueIsReadOnly is null && type != FocusedFieldType.Text)
            {
                accessibleState = NativeAccessibility.ReadFocusedAccessibleState(element.GetRuntimeId());
                if (supportsTextPattern && element.TryGetCurrentPattern(TextPattern.Pattern, out var text))
                {
                    textIsReadOnly = ((TextPattern)text).DocumentRange.GetAttributeValue(TextPattern.IsReadOnlyAttribute) as bool?;
                }
            }

            var field = new FocusedField(
                type,
                properties.ClassName,
                properties.FrameworkId,
                providerProcessName,
                properties.IsPassword,
                properties.IsEnabled,
                properties.IsKeyboardFocusable,
                valueIsReadOnly,
                type == FocusedFieldType.Other && supportsTextPattern,
                windowStyle,
                accessibleState,
                textIsReadOnly);
            if (DestinationInputPolicy.CheckFocusedField(field) is { } problem)
            {
                throw new TypeThatProblemException(problem);
            }
        }

        private static string? FindDestinationWindowClass(AutomationElement element, nint window)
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

            return null;
        }

        private static TextDestinationKind ClassifyDestination(string processName, AutomationElement element, string windowClass)
        {
            if (DestinationInputPolicy.IsTerminalHost(processName, windowClass))
            {
                return TextDestinationKind.Terminal;
            }

            var properties = element.Current;
            if (properties.NativeWindowHandle != 0 &&
                ClassifyNativeEditor(properties.NativeWindowHandle, properties.ClassName) is { } nativeEditor)
            {
                return nativeEditor;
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

        internal static TextDestinationKind? ClassifyNativeEditor(nint control, string className)
        {
            var unicode = true;
            var parent = NativeMethods.GetAncestor(control, 1);

            // The last ancestor is the desktop.
            for (var (window, next) = (control, parent); next != 0; (window, next) = (next, NativeMethods.GetAncestor(next, 1)))
            {
                unicode &= NativeMethods.IsWindowUnicode(window);
            }

            return DestinationInputPolicy.ClassifyNativeEditor(
                className, NativeMethods.GetWindowLongPtr(control, -16), NativeMethods.GetClassName(parent), unicode);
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
                    throw new TypeThatProblemException(TypeThatProblemException.Kind.AdministratorWindow);
                }
            }
        }

        private void CheckCurrentTarget()
        {
            CheckInterrupted();
            _lastFocusCheck.Start();

            if (NativeMethods.GetForegroundWindow() != _window)
            {
                throw new TypeThatProblemException(TypeThatProblemException.Kind.DestinationChanged);
            }

            if (NativeMethods.GetWindowThreadProcessId(_window, out var processId) == 0 || processId != _processId)
            {
                throw new OperationCanceledException("The destination window's owner changed.");
            }

            var element = AutomationElement.FocusedElement ?? throw new TypeThatProblemException(TypeThatProblemException.Kind.DestinationChanged);
            ValidateElement(element, _providerProcessId, _providerProcessName);
            if (!element.GetRuntimeId().AsSpan().SequenceEqual(_runtimeId) ||
                NativeMethods.GetForegroundWindow() != _window)
            {
                throw new TypeThatProblemException(TypeThatProblemException.Kind.DestinationChanged);
            }

            // The UI Automation calls above can block, so check again for input that arrived meanwhile.
            CheckInterrupted();
        }

        private void CheckStillInFront()
        {
            CheckInterrupted();
            if (!IsCurrent())
            {
                throw new TypeThatProblemException(TypeThatProblemException.Kind.DestinationChanged);
            }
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
