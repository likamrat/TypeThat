// Copyright (c) 2026 Lior Kamrat
// Licensed under the MIT license. See LICENSE in the project root.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using TypeThat.Windows;

namespace TypeThat.Picker.Tests
{
    [TestClass]
    public sealed class LastFocusCheckTests
    {
        [TestMethod]
        [DataRow(1, 10, true, DisplayName = "Nothing moved")]
        [DataRow(1, 11, false, DisplayName = "Focus moved to another field in the window")]
        [DataRow(2, 10, false, DisplayName = "Another window came to the front")]
        [DataRow(1, 0, false, DisplayName = "Nothing has focus")]
        [DataRow(0, 10, false, DisplayName = "No window is in front")]
        public void FocusThatMovesDuringTheFullCheckIsNoticed(int windowAfter, int controlAfter, bool unchanged)
        {
            var (window, control) = ((nint)1, (nint)10);
            var check = new LastFocusCheck(() => window, () => control);

            check.Start();
            (window, control) = (windowAfter, controlAfter);

            Assert.AreEqual(unchanged, check.IsUnchanged());
        }

        [TestMethod]
        public void EachCharacterIsComparedWithItsOwnCheck()
        {
            var control = (nint)10;
            var check = new LastFocusCheck(() => 1, () => control);
            check.Start();
            control = 11;
            check.Start();

            Assert.IsTrue(check.IsUnchanged());
        }
    }
}
