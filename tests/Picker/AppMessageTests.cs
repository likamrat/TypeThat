// Copyright (c) 2026 Lior Kamrat
// Licensed under the MIT license. See LICENSE in the project root.

using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TypeThat.App;
using TypeThat.Core;

namespace TypeThat.Picker.Tests
{
    [TestClass]
    public class AppMessageTests
    {
        private const string Private = @"C:\Users\Ann\Bank PIN 4821.txt";
        private static readonly Dictionary<string, string> Strings = new[] { "Picker.resw", "Resources.resw" }
            .SelectMany(file => XDocument.Load(Path.Combine(AppContext.BaseDirectory, "Strings", file)).Descendants("data"))
            .ToDictionary(data => data.Attribute("name")!.Value, data => data.Element("value")!.Value);

        private static string GetString(string key) => Strings.GetValueOrDefault(key, string.Empty);

        [TestMethod]
        public void ARefusalGivesItsReasonAndNeverTheExceptionText()
        {
            var refused = new TypeThatProblemException(TypeThatProblemException.Kind.SingleLineOnly, new IOException(Private));
            Assert.AreEqual(
                "TypeThat can’t safely type line breaks in this field. Choose another field or remove the line breaks. Nothing was typed.",
                AppMessage.ForError(GetString, refused, "TypingFailed").NotificationText);

            foreach (var exception in new Exception[] { new IOException(Private), new ArgumentException(Private), new TypeThatProblemException(TypeThatProblemException.Kind.MissingTitle, new IOException(Private)) })
            {
                Assert.AreEqual(
                    "TypeThat couldn’t finish typing. Check what’s already in the field before trying again.",
                    AppMessage.ForError(GetString, exception, "TypingFailed").NotificationText);
            }

            // Text that isn't the name of one of the app's strings can't become a message.
            Assert.AreEqual(string.Empty, AppMessage.Fixed(GetString, Private).NotificationText);
        }

        [TestMethod]
        public void AShortcutConflictNamesOnlyTheShortcut() =>
            Assert.AreEqual(
                "Ctrl + Alt + T is already in use. Choose another picker shortcut in TypeThat settings.",
                AppMessage.ForShortcut(GetString, "PickerShortcutInUse", new TextShortcut(3, 'T')).NotificationText);

        [TestMethod]
        [DataRow("LoadTextsFailed")]
        [DataRow("OpenPickerFailed")]
        [DataRow("TypingFailed")]
        [DataRow("OpenSettingsFailed")]
        [DataRow("PinFailed")]
        [DataRow("ShortcutUpdateFailed")]
        [DataRow("SelectionChanged")]
        [DataRow("PausedTextChanged")]
        [DataRow("Busy")]
        [DataRow("ChooseText")]
        [DataRow("ReloadFailed")]
        [DataRow("ProblemShortcutInUse")]
        [DataRow("ProblemTabs")]
        [DataRow("ProblemSingleLineOnly")]
        [DataRow("ProblemNoTextField")]
        [DataRow("ProblemReadOnly")]
        [DataRow("ProblemAdministratorWindow")]
        [DataRow("ProblemDestinationChanged")]
        [DataRow("ProblemReleaseShortcut")]
        public void AWarningIsShownWholeAndHasNoPlaceForUserContent(string key)
        {
            var message = AppMessage.Fixed(GetString, key);
            Assert.IsFalse(string.IsNullOrWhiteSpace(message.Text));
            Assert.IsFalse(message.Text.Contains('{'));
            Assert.AreEqual(message.Text, message.NotificationText);
        }

        [TestMethod]
        [DataRow(253, 255)]
        [DataRow(254, 254)]
        [DataRow(255, 255)]
        public void ALongMessageFitsWithoutHalfACharacter(int before, int expected)
        {
            var text = new string('a', before) + "\U0001F600 and more";
            Assert.AreEqual(text[..expected], AppMessage.Fixed(_ => text, "Any").NotificationText);
        }
    }
}
