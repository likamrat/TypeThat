// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using TypeThat.Core;

namespace TypeThat.Picker.Tests
{
    [TestClass]
    public sealed class DestinationInputPolicyTests
    {
        [TestMethod]
        public void BrowserMultilineRequiresAnExplicitTextboxDeclaration()
        {
            Assert.IsTrue(DestinationInputPolicy.DeclaresMultilineTextbox("textbox", "required=false; multiline=true;readonly=false"));
            Assert.IsFalse(DestinationInputPolicy.DeclaresMultilineTextbox("document", "multiline=true"));
            Assert.IsFalse(DestinationInputPolicy.DeclaresMultilineTextbox("textbox", "multiline=false"));
            Assert.IsFalse(DestinationInputPolicy.DeclaresMultilineTextbox("textbox", "description=multiline=true"));
            Assert.IsFalse(DestinationInputPolicy.DeclaresMultilineTextbox("textbox", null));
            Assert.IsFalse(DestinationInputPolicy.DeclaresMultilineTextbox("textbox", "multiline=true;multiline=false"));
            Assert.IsFalse(DestinationInputPolicy.DeclaresMultilineTextbox("textbox", @"description=example\;multiline=true"));
            Assert.IsTrue(DestinationInputPolicy.DeclaresMultilineTextbox("textbox", @"description=example\;value;multiline=true"));
            Assert.IsFalse(DestinationInputPolicy.DeclaresMultilineTextbox("textbox", "multiline=true;description=incomplete\\"));
        }

        [TestMethod]
        public void TerminalAndSingleLineFieldsRejectEveryLineEndingBeforeTyping()
        {
            foreach (var destination in new[] { TextDestinationKind.Terminal, TextDestinationKind.SingleLine })
            {
                foreach (var text in new[] { "prefix\ncommand", "prefix\rcommand", "prefix\r\ncommand", "command\n", "first\u2028second", "first\u2029second" })
                {
                    var error = Assert.Throws<TypeThatProblemException>(() => DestinationInputPolicy.Validate(text, destination));
                    Assert.AreEqual(TypeThatProblemException.Kind.SingleLineOnly, error.Problem);
                }
            }
        }

        [TestMethod]
        public void RecognizedMultilineFieldsAcceptLineBreaks()
        {
            foreach (var destination in Enum.GetValues<TextDestinationKind>().Except([TextDestinationKind.SingleLine, TextDestinationKind.Terminal]))
            {
                DestinationInputPolicy.Validate("First line\r\nSecond line\n", destination);
            }
        }

        [TestMethod]
        [DataRow("Edit", 0x50010044, "#32770", false, TextDestinationKind.MultilineEditBox)]
        [DataRow("WindowsForms10.EDIT.app.0.141b42a_r8_ad1", 0x50010044, "WindowsForms10.Window.8.app.0", true, TextDestinationKind.MultilineEditBox)]
        [DataRow("RichEditD2DPT", 0x50000104, "NotepadTextBox", true, TextDestinationKind.MultilineEditor, DisplayName = "Windows Notepad")]
        [DataRow("RICHEDIT50W", 0x50011044, "#32770", true, TextDestinationKind.MultilineEditor, DisplayName = "Rich edit that accepts Enter")]
        [DataRow("RichEdit20A", 0x50011044, "#32770", false, TextDestinationKind.MultilineEditor, DisplayName = "ANSI rich edit that accepts Enter")]
        [DataRow("RICHEDIT50W", 0x50010044, "#32770", true, TextDestinationKind.MultilineRichEdit)]
        [DataRow("RichEdit20W", 0x50010044, "AnyWindow", true, TextDestinationKind.MultilineRichEdit)]
        [DataRow("RICHEDIT50W", 0x50010044, "#32770", false, TextDestinationKind.MultilineRichEditByMessage, DisplayName = "Rich edit in an ANSI window")]
        [DataRow("RICHEDIT", 0x50010044, "#32770", false, TextDestinationKind.MultilineRichEditByMessage, DisplayName = "Rich edit 1.0")]
        [DataRow("RichEditD2DPT", 0x50000104, "#32770", true, TextDestinationKind.MultilineRichEditByMessage, DisplayName = "Notepad's control in a dialog")]
        [DataRow("WindowsForms10.RICHEDIT50W.app.0.141b42a_r8_ad1", 0x50010044, "WindowsForms10.Window.8.app.0", true, null)]
        [DataRow("Chrome_RenderWidgetHostHWND", 0x50010044, "Chrome_WidgetWin_1", true, null)]
        [DataRow(null, 0x50010044, null, true, null)]
        public void RichEditGetsEnterOnlyWhereItCannotPressADefaultButton(string? className, int style, string? parent, bool unicode, TextDestinationKind? expected)
        {
            Assert.AreEqual(expected, DestinationInputPolicy.ClassifyNativeEditor(className, style, parent, unicode));
            Assert.IsNull(DestinationInputPolicy.ClassifyNativeEditor(className, style & ~0x0004, parent, unicode));
        }

        [TestMethod]
        public void TabsCannotNavigateAwayFromAnyDestination()
        {
            foreach (var destination in Enum.GetValues<TextDestinationKind>())
            {
                var error = Assert.Throws<TypeThatProblemException>(() => DestinationInputPolicy.Validate("prefix\tanother field", destination));
                Assert.AreEqual(TypeThatProblemException.Kind.Tabs, error.Problem);
            }
        }

        [TestMethod]
        public void OnlyTheWindowsTerminalInputControlIsAcceptedAsATextDestination()
        {
            Assert.IsTrue(DestinationInputPolicy.IsWindowsTerminalTextControl("WindowsTerminal", "TermControl"));
            Assert.IsTrue(DestinationInputPolicy.IsWindowsTerminalTextControl("windowsterminal", "TermControl"));
            Assert.IsFalse(DestinationInputPolicy.IsWindowsTerminalTextControl("WindowsTerminal", "TextBlock"));
            Assert.IsFalse(DestinationInputPolicy.IsWindowsTerminalTextControl("WindowsTerminal", "termcontrol"));
            Assert.IsFalse(DestinationInputPolicy.IsWindowsTerminalTextControl("notepad", "TermControl"));
            Assert.IsFalse(DestinationInputPolicy.IsWindowsTerminalTextControl("OpenConsole", "TermControl"));
            Assert.IsFalse(DestinationInputPolicy.IsWindowsTerminalTextControl(null, "TermControl"));
            Assert.IsFalse(DestinationInputPolicy.IsWindowsTerminalTextControl("WindowsTerminal", null));
        }

        [TestMethod]
        public void ChromiumEditableRegionWithoutATextboxRoleIsAccepted()
        {
            Assert.IsNull(DestinationInputPolicy.CheckFocusedField(Field(FocusedFieldType.Other, framework: "Chrome", textPattern: true)));
        }

        [TestMethod]
        public void OtherElementsNeedChromiumAndTheTextPatternToBeAccepted()
        {
            Assert.AreEqual(TypeThatProblemException.Kind.NoTextField, DestinationInputPolicy.CheckFocusedField(Field(FocusedFieldType.Other, framework: "Chrome", textPattern: false)));
            Assert.AreEqual(TypeThatProblemException.Kind.NoTextField, DestinationInputPolicy.CheckFocusedField(Field(FocusedFieldType.Other, framework: "XAML", textPattern: true)));
            Assert.AreEqual(TypeThatProblemException.Kind.NoTextField, DestinationInputPolicy.CheckFocusedField(Field(FocusedFieldType.Other, framework: null, textPattern: true)));
            Assert.AreEqual(TypeThatProblemException.Kind.ReadOnly, DestinationInputPolicy.CheckFocusedField(Field(FocusedFieldType.Other, framework: "Chrome", textPattern: true, readOnly: true)));
        }

        [TestMethod]
        public void ReadOnlyPasswordAndDisabledFieldsAreStillRefused()
        {
            foreach (var type in new[] { FocusedFieldType.Edit, FocusedFieldType.Document })
            {
                Assert.IsNull(DestinationInputPolicy.CheckFocusedField(Field(type, readOnly: false)));
                Assert.IsNull(DestinationInputPolicy.CheckFocusedField(Field(type)));
                Assert.AreEqual(TypeThatProblemException.Kind.ReadOnly, DestinationInputPolicy.CheckFocusedField(Field(type, readOnly: true)));
                Assert.AreEqual(TypeThatProblemException.Kind.NoTextField, DestinationInputPolicy.CheckFocusedField(Field(type) with { IsPassword = true }));
                Assert.AreEqual(TypeThatProblemException.Kind.NoTextField, DestinationInputPolicy.CheckFocusedField(Field(type) with { IsEnabled = false }));
                Assert.AreEqual(TypeThatProblemException.Kind.NoTextField, DestinationInputPolicy.CheckFocusedField(Field(type) with { IsKeyboardFocusable = false }));
            }

            Assert.AreEqual(TypeThatProblemException.Kind.NoTextField, DestinationInputPolicy.CheckFocusedField(Field(FocusedFieldType.Other, framework: "Chrome", textPattern: true) with { IsPassword = true }));
        }

        [TestMethod]
        public void NativeEditControlWithTheReadOnlyStyleIsRefusedWithoutAValuePattern()
        {
            const long multiline = 0x0004, readOnly = 0x0800;
            foreach (var className in new[] { "Edit", "RichEdit20W", "WindowsForms10.EDIT.app.0.141b42a_r8_ad1", "WindowsForms10.RichEdit20W.app.0.141b42a_r8_ad1" })
            {
                Assert.AreEqual(TypeThatProblemException.Kind.ReadOnly, DestinationInputPolicy.CheckFocusedField(Field(FocusedFieldType.Edit) with { ClassName = className, WindowStyle = multiline | readOnly }), className);
                Assert.IsNull(DestinationInputPolicy.CheckFocusedField(Field(FocusedFieldType.Edit) with { ClassName = className, WindowStyle = multiline }), className);
            }

            // The same bit means something else in other window classes.
            Assert.IsNull(DestinationInputPolicy.CheckFocusedField(Field(FocusedFieldType.Document) with { ClassName = "Notepad", WindowStyle = readOnly }));
        }

        [TestMethod]
        public void AccessibleStateAndTextAttributeDecideOnlyWithoutAValuePattern()
        {
            const int accessibleReadOnly = 0x40;
            Assert.AreEqual(TypeThatProblemException.Kind.ReadOnly, DestinationInputPolicy.CheckFocusedField(Field(FocusedFieldType.Edit) with { AccessibleState = accessibleReadOnly }));
            Assert.AreEqual(TypeThatProblemException.Kind.ReadOnly, DestinationInputPolicy.CheckFocusedField(Field(FocusedFieldType.Document) with { TextIsReadOnly = true }));
            Assert.AreEqual(TypeThatProblemException.Kind.ReadOnly, DestinationInputPolicy.CheckFocusedField(Field(FocusedFieldType.Other, framework: "Chrome", textPattern: true) with { TextIsReadOnly = true }));
            Assert.IsNull(DestinationInputPolicy.CheckFocusedField(Field(FocusedFieldType.Edit) with { TextIsReadOnly = false }));
            Assert.IsNull(DestinationInputPolicy.CheckFocusedField(Field(FocusedFieldType.Edit, readOnly: false) with { AccessibleState = accessibleReadOnly, TextIsReadOnly = true }));
        }

        [TestMethod]
        public void TerminalHostsAreRecognizedByProcessOrConsoleWindowClass()
        {
            foreach (var process in new[] { "WindowsTerminal", "OpenConsole", "conhost", "WINDOWSTERMINAL" })
            {
                Assert.IsTrue(DestinationInputPolicy.IsTerminalHost(process, "CASCADIA_HOSTING_WINDOW_CLASS"));
            }

            Assert.IsTrue(DestinationInputPolicy.IsTerminalHost("cmd", "ConsoleWindowClass"));
            Assert.IsFalse(DestinationInputPolicy.IsTerminalHost("notepad", "Notepad"));
            Assert.IsFalse(DestinationInputPolicy.IsTerminalHost(null, null));
        }

        [TestMethod]
        public void UnknownDestinationCannotOptIntoMultilineTyping()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => DestinationInputPolicy.Validate("first\nsecond", (TextDestinationKind)99));
        }

        [TestMethod]
        public async Task RejectedTerminalContentNeverWritesItsSafeLookingPrefix()
        {
            var output = new TerminalOutput();
            var engine = new PlaybackEngine((_, _) => Task.CompletedTask, () => 0.5);

            var error = await Assert.ThrowsAsync<TypeThatProblemException>(() => engine.PlayAsync(
                new SavedText(Guid.NewGuid(), "Demo", "echo harmless\nanother command"),
                output, new PlaybackProgress()));

            Assert.AreEqual(TypeThatProblemException.Kind.SingleLineOnly, error.Problem);
            Assert.AreEqual(0, output.Writes);
        }

        private static FocusedField Field(FocusedFieldType type, string? framework = null, bool textPattern = false, bool? readOnly = null) =>
            new(type, ClassName: null, framework, ProviderProcessName: "app", IsPassword: false, IsEnabled: true, IsKeyboardFocusable: true, readOnly, textPattern);

        private sealed class TerminalOutput : IPlaybackOutput
        {
            public int Writes { get; private set; }

            public void ValidateTarget(string text) => DestinationInputPolicy.Validate(text, TextDestinationKind.Terminal);

            public void WriteTextElement(string textElement) => Writes++;
        }
    }
}
