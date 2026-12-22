// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

namespace TypeThat.Core
{
    public static class DestinationInputPolicy
    {
        public const string WindowsTerminalTextControlClass = "TermControl";

        public const string ChromiumFrameworkId = "Chrome";

        // ES_MULTILINE, an edit control window style.
        private const long EditMultilineStyle = 0x0004;

        // ES_WANTRETURN, an edit control window style.
        private const long EditWantReturnStyle = 0x1000;

        // ES_READONLY, an edit control window style.
        private const long EditReadOnlyStyle = 0x0800;

        // STATE_SYSTEM_READONLY, an MSAA state.
        private const int AccessibleReadOnlyState = 0x40;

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
        // or the problem to report. Chromium (browsers, Electron and WebView2 apps) exposes an editable region
        // without a textbox role, such as a contenteditable chat box, as another control type that supports
        // the Text pattern; a region that isn't editable doesn't support it.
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
                    return IsReadOnly(field) ? TypeThatProblemException.Kind.ReadOnly : null;
                case FocusedFieldType.Text:
                    return IsWindowsTerminalTextControl(field.ProviderProcessName, field.ClassName) ? null : TypeThatProblemException.Kind.NoTextField;
                default:
                    if (!string.Equals(field.FrameworkId, ChromiumFrameworkId, StringComparison.Ordinal) || !field.SupportsTextPattern)
                    {
                        return TypeThatProblemException.Kind.NoTextField;
                    }

                    return IsReadOnly(field) ? TypeThatProblemException.Kind.ReadOnly : null;
            }
        }

        // Native Win32 edit controls: the classic Edit and RichEdit classes, and WinForms TextBox and RichTextBox.
        public static bool IsNativeEditClass(string? className) =>
            className is not null &&
            (className.Equals("Edit", StringComparison.OrdinalIgnoreCase) ||
            className.StartsWith("RichEdit", StringComparison.OrdinalIgnoreCase) ||
            className.StartsWith("WindowsForms10.EDIT.", StringComparison.OrdinalIgnoreCase) ||
            className.StartsWith("WindowsForms10.RichEdit", StringComparison.OrdinalIgnoreCase));

        // Edit controls, including WinForms text boxes, and rich edit controls need different line breaks.
        // Returns null for a control that isn't a recognized multiline one. unicode is false when the control or
        // a window it's in is an ANSI window, whose app can only receive characters in its own code page.
        public static TextDestinationKind? ClassifyNativeEditor(string? className, long windowStyle, string? parentClassName, bool unicode)
        {
            if (className is null || (windowStyle & EditMultilineStyle) == 0)
            {
                return null;
            }

            if (className.Equals("Edit", StringComparison.OrdinalIgnoreCase) ||
                className.StartsWith("WindowsForms10.EDIT.", StringComparison.OrdinalIgnoreCase))
            {
                return TextDestinationKind.MultilineEditBox;
            }

            if (!className.StartsWith("RichEdit", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            // Without ES_WANTRETURN, Enter can press a dialog's default button. Notepad doesn't set it, but isn't a dialog.
            if ((windowStyle & EditWantReturnStyle) != 0 || string.Equals(parentClassName, "NotepadTextBox", StringComparison.Ordinal))
            {
                return TextDestinationKind.MultilineEditor;
            }

            return unicode && !className.StartsWith("RichEditD2D", StringComparison.OrdinalIgnoreCase)
                ? TextDestinationKind.MultilineRichEdit
                : TextDestinationKind.MultilineRichEditByMessage;
        }

        // The Value pattern decides when the element has one. Some providers have none, such as a multiline
        // Win32 edit control, so the control's ES_READONLY style, the MSAA read-only state and the Text pattern's
        // read-only attribute are checked too. ES_READONLY applies to native edit controls only; in other window
        // classes that bit means something else.
        private static bool IsReadOnly(FocusedField field)
        {
            if (field.ValueIsReadOnly == true ||
                (IsNativeEditClass(field.ClassName) && (field.WindowStyle & EditReadOnlyStyle) != 0))
            {
                return true;
            }

            return field.ValueIsReadOnly is null &&
                ((field.AccessibleState & AccessibleReadOnlyState) != 0 || field.TextIsReadOnly == true);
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
