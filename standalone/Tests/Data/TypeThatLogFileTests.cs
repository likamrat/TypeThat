// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using TypeThat.Core;

namespace TypeThat.Data.Tests
{
    [TestClass]
    public sealed class TypeThatLogFileTests
    {
        private string _directory = string.Empty;

        [TestInitialize]
        public void CreateDirectory() => _directory = Directory.CreateTempSubdirectory("TypeThatLogs-").FullName;

        [TestCleanup]
        public void DeleteDirectory() => Directory.Delete(_directory, recursive: true);

        [TestMethod]
        public void DatedLogDoesNotIncludeTheCallersDirectory()
        {
            var log = new TypeThatLogFile(_directory, "TypeThat", () => new DateTime(2026, 3, 9, 14, 5, 7));

            log.Info("TypeThat settings.done", "Save", @"C:\Private Folder\TypeThatPage.xaml.cs", 42);

            var entry = File.ReadAllText(Path.Combine(_directory, "TypeThat_2026-03-09.log"));
            StringAssert.Contains(entry, "TypeThat settings.done");
            Assert.IsFalse(entry.Contains("Private Folder", StringComparison.OrdinalIgnoreCase));
        }

        [TestMethod]
        public void AppendsToTheSameDaysFileAndStartsANewFileEachDay()
        {
            var now = new DateTime(2026, 3, 9, 23, 59, 0);
            var log = new TypeThatLogFile(_directory, "TypeThat", () => now);

            log.Info("TypeThat app.start");
            log.Info("TypeThat picker.open");
            var firstDay = log.CurrentPath;
            now = now.AddMinutes(2);
            log.Info("TypeThat app.exit");

            var lines = File.ReadAllLines(firstDay);
            Assert.AreEqual("    TypeThat app.start|    TypeThat picker.open", string.Join('|', lines.Where(line => line.StartsWith(' '))));
            StringAssert.Contains(File.ReadAllText(Path.Combine(_directory, "TypeThat_2026-03-10.log")), "TypeThat app.exit");
        }

        [TestMethod]
        public void ConcurrentWritesKeepEachEntryWhole()
        {
            var log = new TypeThatLogFile(_directory, "TypeThat", () => new DateTime(2026, 3, 9));
            var events = Enumerable.Range(1, 32).Select(index => $"TypeThat event.{index}").ToArray();

            Parallel.ForEach(events, message => log.Info(message));

            var lines = File.ReadAllLines(log.CurrentPath);
            Assert.AreEqual(events.Length * 2, lines.Length);
            CollectionAssert.AreEquivalent(events, lines.Where((_, index) => index % 2 == 1).Select(line => line.Trim()).ToArray());
        }
    }
}
