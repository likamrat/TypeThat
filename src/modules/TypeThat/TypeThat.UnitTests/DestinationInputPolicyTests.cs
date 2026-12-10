// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using TypeThat.Core;

namespace TypeThat.UnitTests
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
                    Assert.Throws<InvalidOperationException>(() => DestinationInputPolicy.Validate(text, destination));
                }
            }
        }

        [TestMethod]
        public void RecognizedMultilineFieldsAcceptLineBreaks()
        {
            foreach (var destination in new[] { TextDestinationKind.MultilineEditor, TextDestinationKind.MultilinePrompt })
            {
                DestinationInputPolicy.Validate("First line\r\nSecond line\n", destination);
            }
        }

        [TestMethod]
        public void TabsCannotNavigateAwayFromAnyDestination()
        {
            foreach (var destination in Enum.GetValues<TextDestinationKind>())
            {
                Assert.Throws<InvalidOperationException>(() => DestinationInputPolicy.Validate("prefix\tanother field", destination));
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

            await Assert.ThrowsAsync<InvalidOperationException>(() => engine.PlayAsync(
                new SavedText(Guid.NewGuid(), "Demo", "echo harmless\nanother command"),
                output));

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
