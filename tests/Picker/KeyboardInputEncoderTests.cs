// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Runtime.InteropServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TypeThat.Core;
using TypeThat.Windows;

namespace TypeThat.Picker.Tests
{
    [TestClass]
    public sealed class KeyboardInputEncoderTests
    {
        [TestMethod]
        public void UnicodeEncoderPairsEveryCodeUnitWithoutVirtualEnterOrLayoutKeys()
        {
            const string text = "é\U0001F469\u200D\U0001F4BB";
            var inputs = KeyboardInputEncoder.Unicode(text);

            Assert.AreEqual(text.Length * 2, inputs.Length);
            Assert.AreEqual(40, Marshal.SizeOf<NativeMethods.Input>());
            for (var index = 0; index < text.Length; index++)
            {
                var down = inputs[index * 2];
                var up = inputs[(index * 2) + 1];
                Assert.AreEqual(1u, down.Type);
                Assert.AreEqual((ushort)0, down.Keyboard.VirtualKey);
                Assert.AreEqual((ushort)text[index], down.Keyboard.ScanCode);
                Assert.AreEqual(0x0004u, down.Keyboard.Flags);
                Assert.AreEqual(0x0006u, up.Keyboard.Flags);
                Assert.AreEqual(down.Keyboard.ScanCode, up.Keyboard.ScanCode);
                Assert.AreEqual(NativeMethods.InputTag, down.Keyboard.ExtraInfo);
                Assert.AreEqual(NativeMethods.InputTag, up.Keyboard.ExtraInfo);
            }
        }

        [TestMethod]
        public void BrowserLineBreakUsesShiftEnterAndReleasesBothKeys()
        {
            var inputs = KeyboardInputEncoder.LineBreak(TextDestinationKind.MultilinePrompt);

            CollectionAssert.AreEqual(new ushort[] { 0x10, 0x0D, 0x0D, 0x10 }, inputs.Select(input => input.Keyboard.VirtualKey).ToArray());
            CollectionAssert.AreEqual(new uint[] { 0, 0, 0x0002, 0x0002 }, inputs.Select(input => input.Keyboard.Flags).ToArray());
            Assert.IsTrue(inputs.All(input => input.Keyboard.ExtraInfo == NativeMethods.InputTag));
        }

        [TestMethod]
        public void LineBreakInARichEditThatAcceptsEnterIsOneEnter()
        {
            var inputs = KeyboardInputEncoder.LineBreak(TextDestinationKind.MultilineEditor);

            CollectionAssert.AreEqual(new ushort[] { 0x0D, 0x0D }, inputs.Select(input => input.Keyboard.VirtualKey).ToArray());
            CollectionAssert.AreEqual(new uint[] { 0, 0x0002 }, inputs.Select(input => input.Keyboard.Flags).ToArray());
        }

        [TestMethod]
        [DataRow(TextDestinationKind.MultilineEditBox, '\n')]
        [DataRow(TextDestinationKind.MultilineRichEdit, '\u2029')]
        public void EditAndRichEditLineBreaksAreTypedCharactersThatCannotPressADefaultButton(TextDestinationKind destination, char expected)
        {
            var inputs = KeyboardInputEncoder.LineBreak(destination);

            CollectionAssert.AreEqual(new ushort[] { 0, 0 }, inputs.Select(input => input.Keyboard.VirtualKey).ToArray());
            CollectionAssert.AreEqual(new ushort[] { expected, expected }, inputs.Select(input => input.Keyboard.ScanCode).ToArray());
            CollectionAssert.AreEqual(new uint[] { 0x0004, 0x0006 }, inputs.Select(input => input.Keyboard.Flags).ToArray());
            Assert.IsTrue(inputs.All(input => input.Keyboard.ExtraInfo == NativeMethods.InputTag));
        }

        [TestMethod]
        [DataRow(TextDestinationKind.Terminal)]
        [DataRow(TextDestinationKind.SingleLine)]
        [DataRow(TextDestinationKind.MultilineRichEditByMessage)]
        public void NoKeyExistsForFieldsWithoutASafeOne(TextDestinationKind destination)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => KeyboardInputEncoder.LineBreak(destination));
        }

        [TestMethod]
        [DataRow(0, false, false)]
        [DataRow(1, true, false)]
        [DataRow(2, true, true)]
        [DataRow(3, true, false)]
        public void PartialShiftEnterOnlyReleasesKeysStillDown(int acceptedCount, bool shiftHeld, bool enterHeld)
        {
            var inputs = KeyboardInputEncoder.LineBreak(TextDestinationKind.MultilinePrompt);
            var releases = KeyboardInputEncoder.PendingKeyReleases(inputs.AsSpan(0, acceptedCount));
            ushort[] expected = enterHeld ? [0x0D, 0x10] : shiftHeld ? [0x10] : [];

            CollectionAssert.AreEqual(expected, releases.Select(input => input.Keyboard.VirtualKey).ToArray());
            Assert.IsTrue(releases.All(input => input.Keyboard.Flags == 0x0002 && input.Keyboard.ExtraInfo == NativeMethods.InputTag));
        }

        [TestMethod]
        public void PartialUnicodeOnlyReleasesTheLastUnpairedCodeUnit()
        {
            var inputs = KeyboardInputEncoder.Unicode("\U0001F469");
            Assert.AreEqual(0, KeyboardInputEncoder.PendingKeyReleases(inputs.AsSpan(0, 2)).Length);

            var releases = KeyboardInputEncoder.PendingKeyReleases(inputs.AsSpan(0, 3));

            Assert.AreEqual(1, releases.Length);
            Assert.AreEqual(inputs[2].Keyboard.ScanCode, releases[0].Keyboard.ScanCode);
            Assert.AreEqual(0x0006u, releases[0].Keyboard.Flags);
            Assert.AreEqual(NativeMethods.InputTag, releases[0].Keyboard.ExtraInfo);
        }

        [TestMethod]
        public void KeyDrivenTypingAdvancesOnlyOnTypingKeysWithoutCommandModifiers()
        {
            foreach (var key in new uint[] { 0x41, 0x5A, 0x30, 0x20, 0x0D, 0x09, 0x08, 0x60, 0xBA, 0xDE, 0xE2 })
            {
                Assert.AreEqual(InputInterruptionMonitor.KeyRole.Advance, InputInterruptionMonitor.Classify(key, commandModifierHeld: false), $"Key {key:X2}");
                Assert.AreEqual(InputInterruptionMonitor.KeyRole.Interrupt, InputInterruptionMonitor.Classify(key, commandModifierHeld: true), $"Key {key:X2} with Ctrl");
            }

            foreach (var key in new uint[] { 0x10, 0xA1, 0x11, 0xA2, 0x12, 0xA5, 0x5B, 0x14 })
            {
                Assert.AreEqual(InputInterruptionMonitor.KeyRole.Ignore, InputInterruptionMonitor.Classify(key, commandModifierHeld: true), $"Key {key:X2}");
            }

            foreach (var key in new uint[] { 0x25, 0x28, 0x2E, 0x70, 0x24, 0x5D, 0xAD })
            {
                Assert.AreEqual(InputInterruptionMonitor.KeyRole.Interrupt, InputInterruptionMonitor.Classify(key, commandModifierHeld: false), $"Key {key:X2}");
            }

            Assert.AreEqual(InputInterruptionMonitor.KeyRole.Stop, InputInterruptionMonitor.Classify(0x1B, commandModifierHeld: true));
        }
    }
}
