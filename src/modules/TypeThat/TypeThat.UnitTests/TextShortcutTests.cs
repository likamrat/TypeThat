// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using TypeThat.Core;

namespace TypeThat.UnitTests
{
    [TestClass]
    public sealed class TextShortcutTests
    {
        [TestMethod]
        public void UnsafeShortcutKeysAndUnmodifiedTextAreRejected()
        {
            foreach (var shortcut in new[] { new TextShortcut(0, 0x41), new TextShortcut(4, 0x41), new TextShortcut(3, 0x0D), new TextShortcut(3, 0x1B), new TextShortcut(16, 0x41) })
            {
                Assert.Throws<ArgumentException>(shortcut.Validate);
            }
        }

        [TestMethod]
        public void DuplicateTextShortcutsAreRejectedBeforeSaving()
        {
            var shortcut = new TextShortcut(3, 0x31);
            var first = new SavedText(Guid.NewGuid(), "First", "hello", Shortcut: shortcut);
            var library = new TextLibrary { Texts = [first, first with { Id = Guid.NewGuid(), Name = "Second" }] };

            Assert.Throws<InvalidDataException>(library.Validate);
        }

        [TestMethod]
        public void DefaultPickerShortcutCannotBeAssignedToAText()
        {
            var text = new SavedText(Guid.NewGuid(), "Demo", "hello", Shortcut: new TextShortcut(3, 0x54));

            Assert.Throws<ArgumentException>(text.Validate);
        }

        [TestMethod]
        public void FunctionKeyShortcutsPreserveTheirKeyAndModifierMeaning()
        {
            var shortcut = new TextShortcut(6, 0x7B);
            shortcut.Validate();

            Assert.AreEqual("Ctrl + Shift + F12", shortcut.ToString());
        }
    }
}
