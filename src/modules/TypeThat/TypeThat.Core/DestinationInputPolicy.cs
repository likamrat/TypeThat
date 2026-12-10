// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

namespace TypeThat.Core
{
    public static class DestinationInputPolicy
    {
        public const string WindowsTerminalTextControlClass = "TermControl";

        public const string ChromiumFrameworkId = "Chrome";

        public static bool IsTerminalHost(string? processName, string? windowClass) =>
            string.Equals(processName, "WindowsTerminal", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(processName, "OpenConsole", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(processName, "conhost", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(windowClass, "ConsoleWindowClass", StringComparison.OrdinalIgnoreCase);

        // Windows Terminal exposes its input surface as a Text element rather than Edit or Document.
        // Only that exact control in Windows Terminal is accepted; other Text elements remain unsupported.
        public static bool IsWindowsTerminalTextControl(string? processName, string? className) =>
            string.Equals(processName, "WindowsTerminal", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(className, WindowsTerminalTextControlClass, StringComparison.Ordinal);

        // Decides whether the focused UI Automation element can take typed text. Returns null when it can,
        // or the problem to report. Edit and Document elements are read-only when their Value pattern says so.
        // Chromium (browsers, Electron and WebView2 apps) exposes an editable region without a textbox role,
        // such as a contenteditable chat box, as another control type that supports the Text pattern;
        // a region that isn't editable doesn't support it.
        public static TypeThatProblemException.Kind? CheckFocusedField(FocusedField field)
        {
            ArgumentNullException.ThrowIfNull(field);
            if (field.IsPassword || !field.IsEnabled || !field.IsKeyboardFocusable)
            {
                return TypeThatProblemException.Kind.NoTextField;
            }

            switch (field.Type)
            {
                case FocusedFieldType.Edit:
                case FocusedFieldType.Document:
                    return field.ValueIsReadOnly == true ? TypeThatProblemException.Kind.ReadOnly : null;
                case FocusedFieldType.Text:
                    return IsWindowsTerminalTextControl(field.ProviderProcessName, field.ClassName) ? null : TypeThatProblemException.Kind.NoTextField;
                default:
                    if (!string.Equals(field.FrameworkId, ChromiumFrameworkId, StringComparison.Ordinal) || !field.SupportsTextPattern)
                    {
                        return TypeThatProblemException.Kind.NoTextField;
                    }

                    return field.ValueIsReadOnly == true ? TypeThatProblemException.Kind.ReadOnly : null;
            }
        }

        public static bool DeclaresMultilineTextbox(string? role, string? properties)
        {
            if (!string.Equals(role, "textbox", StringComparison.OrdinalIgnoreCase) || properties is null)
            {
                return false;
            }

            var start = 0;
            var declarations = 0;
            var enabled = false;
            for (var index = 0; index <= properties.Length; index++)
            {
                if (index < properties.Length && properties[index] == '\\')
                {
                    if (++index == properties.Length)
                    {
                        return false;
                    }

                    continue;
                }

                if (index < properties.Length && properties[index] != ';')
                {
                    continue;
                }

                var property = properties.AsSpan(start, index - start).Trim();
                if (property.StartsWith("multiline=", StringComparison.OrdinalIgnoreCase))
                {
                    declarations++;
                    enabled = property.Equals("multiline=true", StringComparison.OrdinalIgnoreCase);
                }

                start = index + 1;
            }

            return declarations == 1 && enabled;
        }

        public static void Validate(string text, TextDestinationKind destination)
        {
            ArgumentException.ThrowIfNullOrEmpty(text);
            if (!Enum.IsDefined(destination))
            {
                throw new ArgumentOutOfRangeException(nameof(destination));
            }

            if (text.Contains('\t'))
            {
                throw new TypeThatProblemException(TypeThatProblemException.Kind.Tabs);
            }

            if ((destination == TextDestinationKind.SingleLine || destination == TextDestinationKind.Terminal) &&
                (text.Contains('\r') || text.Contains('\n') || text.Contains('\u2028') || text.Contains('\u2029')))
            {
                throw new TypeThatProblemException(TypeThatProblemException.Kind.SingleLineOnly);
            }
        }
    }
}
