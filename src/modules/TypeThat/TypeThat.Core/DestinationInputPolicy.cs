// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

namespace TypeThat.Core
{
    public static class DestinationInputPolicy
    {
        public const string WindowsTerminalTextControlClass = "TermControl";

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
                throw new InvalidOperationException("Tabs are not supported for destination typing because they can move focus. Replace tabs with spaces.");
            }

            if ((destination == TextDestinationKind.SingleLine || destination == TextDestinationKind.Terminal) &&
                (text.Contains('\r') || text.Contains('\n') || text.Contains('\u2028') || text.Contains('\u2029')))
            {
                throw new InvalidOperationException("This destination accepts single-line text only. Nothing has been typed.");
            }
        }
    }
}
