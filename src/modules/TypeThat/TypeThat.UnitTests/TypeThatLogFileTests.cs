// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using TypeThat.Core;

namespace TypeThat.UnitTests
{
    [TestClass]
    public sealed class TypeThatLogFileTests
    {
        private string _directory = string.Empty;

        [TestInitialize]
        public void CreateDirectory() => _directory = Path.Combine(Path.GetTempPath(), "TypeThatLogFileTests", Guid.NewGuid().ToString("N"), "0.1.2.0");

        [TestCleanup]
        public void DeleteDirectory()
        {
            var root = Path.GetDirectoryName(_directory)!;
            if (Directory.Exists(root))
            {
                Directory.Delete(root, true);
            }
        }

        [TestMethod]
        public void WritesDatedFileInTheVersionFolderInManagedCommonFormat()
        {
            var log = new TypeThatLogFile(_directory, "Settings", () => new DateTime(2026, 3, 9, 14, 5, 7, 250));

            log.Info("TypeThat settings.done result=Saved", "Save", @"C:\src\TypeThatPage.xaml.cs", 42);

            Assert.AreEqual(Path.Combine(_directory, "Settings_2026-03-09.log"), log.CurrentPath);
            Assert.AreEqual(
                "[14:05:07.2500000] [Info] TypeThatPage.xaml.cs::Save::42" + Environment.NewLine + "    TypeThat settings.done result=Saved" + Environment.NewLine,
                File.ReadAllText(log.CurrentPath));
        }

        [TestMethod]
        public void AppendsToTheSameDaysFileAndStartsANewFileEachDay()
        {
            var now = new DateTime(2026, 3, 9, 23, 59, 0);
            var log = new TypeThatLogFile(_directory, "Settings", () => now);

            log.Warning("first");
            log.Error("second");
            var firstDay = log.CurrentPath;
            now = now.AddMinutes(2);
            log.Info("third");

            var lines = File.ReadAllLines(firstDay);
            Assert.AreEqual("    first|    second", string.Join('|', lines.Where(line => line.StartsWith(' '))));
            StringAssert.Contains(lines[0], "[Warning]");
            StringAssert.Contains(lines[2], "[Error]");
            Assert.AreEqual(Path.Combine(_directory, "Settings_2026-03-10.log"), log.CurrentPath);
            StringAssert.Contains(File.ReadAllText(log.CurrentPath), "    third");
        }

        [TestMethod]
        public void ConcurrentWritesKeepEachEntryWhole()
        {
            var log = new TypeThatLogFile(_directory, "Settings");
            var message = new string('x', 4000);

            Parallel.For(0, 200, index => log.Info(index.ToString("D3", System.Globalization.CultureInfo.InvariantCulture) + message));

            var lines = File.ReadAllLines(log.CurrentPath);
            Assert.AreEqual(400, lines.Length);
            for (var index = 0; index < lines.Length; index += 2)
            {
                StringAssert.StartsWith(lines[index], "[");
                Assert.AreEqual(4 + 3 + message.Length, lines[index + 1].Length);
            }

            CollectionAssert.AllItemsAreUnique(lines.Where(line => line.StartsWith(' ')).Select(line => line[4..7]).ToArray());
        }
    }
}
