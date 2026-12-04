// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.IO.Compression;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TypeThat.Core;

namespace TypeThat.UnitTests
{
    [TestClass]
    public sealed class TypeThatLogExportTests
    {
        private string _root = string.Empty;

        [TestInitialize]
        public void CreateRoot() => _root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "TypeThatLogExportTests", Guid.NewGuid().ToString("N"))).FullName;

        [TestCleanup]
        public void DeleteRoot() => Directory.Delete(_root, true);

        [TestMethod]
        public void ZipsOnlyLogFilesFromTheLogFolders()
        {
            var typeThat = Path.Combine(_root, "TypeThat");
            Write(typeThat, @"Logs\0.1.2.0\Log_2026-03-09.log", "app");
            Write(typeThat, @"Logs\0.1.2.0\Settings_2026-03-09.log", "settings");
            Write(typeThat, @"ModuleInterface\Logs\v0.1.2\log_2026-03-09.log", "module");
            Write(typeThat, "settings.json", "{}");
            Write(typeThat, @"Logs\0.1.2.0\library.json", "saved text");
            Write(typeThat, @"Backups\library.log", "saved text");
            var destination = Path.Combine(_root, TypeThatLogExport.DefaultFileName(new DateTime(2026, 3, 9)));

            // A log writer that still has its file open must not block the export.
            using (new FileStream(Path.Combine(typeThat, @"Logs\0.1.2.0\Settings_2026-03-09.log"), FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
            {
                Assert.AreEqual(3, TypeThatLogExport.Export(typeThat, destination));
            }

            Assert.AreEqual("TypeThat-logs-2026-03-09.zip", Path.GetFileName(destination));
            using var archive = ZipFile.OpenRead(destination);
            Assert.AreEqual(
                "Logs/0.1.2.0/Log_2026-03-09.log|Logs/0.1.2.0/Settings_2026-03-09.log|ModuleInterface/Logs/v0.1.2/log_2026-03-09.log",
                string.Join('|', archive.Entries.Select(entry => entry.FullName)));
            using var reader = new StreamReader(archive.GetEntry("Logs/0.1.2.0/Settings_2026-03-09.log")!.Open());
            Assert.AreEqual("settings", reader.ReadToEnd());
            Assert.IsFalse(File.Exists(destination + ".tmp"));
        }

        [TestMethod]
        public void RevealArgumentsQuoteAPathWithSpaces()
        {
            Assert.AreEqual(
                "/select,\"C:\\Users\\Ana Li\\My Logs\\TypeThat-logs-2026-03-09.zip\"",
                TypeThatLogExport.RevealArguments(@"C:\Users\Ana Li\My Logs\.\TypeThat-logs-2026-03-09.zip"));
        }

        private static void Write(string root, string relative, string content)
        {
            var path = Path.Combine(root, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content);
        }
    }
}
