// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Text;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TypeThat.Core;

namespace TypeThat.UnitTests
{
    [TestClass]
    public sealed class TextLibraryTransferTests
    {
        private string _directory = string.Empty;

        [TestInitialize]
        public void Initialize()
        {
            _directory = Path.Combine(Path.GetTempPath(), "TypeThat.Tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_directory);
        }

        [TestCleanup]
        public void Cleanup() => Directory.Delete(_directory, recursive: true);

        [TestMethod]
        public async Task BundleTransfersSavedTextsAndEmptyFoldersBetweenLibraries()
        {
            var folder = new TextFolder(Guid.NewGuid(), "Demo") { TitleColor = "#318eed" };
            var emptyFolder = new TextFolder(Guid.NewGuid(), "Empty");
            var first = new SavedText(
                Guid.NewGuid(), "Hello", "Hi \U0001F44B\r\nWith tabs\ttoo!", 117, 2800, false, new TextShortcut(3, 0x31), "demo.txt")
            {
                FolderId = folder.Id,
            };
            var second = first with { Id = Guid.NewGuid(), Shortcut = null, FolderId = null, SourceFileName = null, TitleColor = "#8000FF" };
            var original = new TextLibrary { Folders = [folder, emptyFolder], Texts = [first, second] };
            var source = new LibraryStore(Path.Combine(_directory, "source", "library.json"));
            var destination = new LibraryStore(Path.Combine(_directory, "destination", "library.json"));
            var bundlePath = Path.Combine(_directory, "demo.typethat");

            await source.SaveAsync(original);
            await TextLibraryBundle.ExportAsync(bundlePath, await source.LoadAsync());
            await using var bundle = File.OpenRead(bundlePath);
            var result = Merge(await destination.LoadAsync(), await TextLibraryBundle.ReadAsync(bundle));
            await destination.SaveAsync(result.Library);
            var restored = await destination.LoadAsync();

            CollectionAssert.AreEqual(original.Texts, restored.Texts);
            CollectionAssert.AreEqual(original.Folders, restored.Folders);
            Assert.AreEqual(2, result.AddedTexts);
            Assert.AreEqual(2, result.AddedFolders);
            Assert.IsEmpty(result.ClearedShortcuts);
        }

        [TestMethod]
        public async Task FailedExportDoesNotReplaceAnyExistingFile()
        {
            var existing = Path.Combine(_directory, "existing.typethat");
            var other = Path.Combine(_directory, "library.json");
            await File.WriteAllTextAsync(existing, "keep bundle");
            await File.WriteAllTextAsync(other, "keep source");

            await Assert.ThrowsAsync<IOException>(() => TextLibraryBundle.ExportAsync(existing, new TextLibrary()));
            await Assert.ThrowsAsync<ArgumentException>(() => TextLibraryBundle.ExportAsync(other, new TextLibrary()));

            Assert.AreEqual("keep bundle", await File.ReadAllTextAsync(existing));
            Assert.AreEqual("keep source", await File.ReadAllTextAsync(other));
            Assert.IsEmpty(Directory.GetFiles(_directory, "*.tmp"));
        }

        [TestMethod]
        public async Task BundleRejectsIncompleteAmbiguousAndUnsupportedInput()
        {
            await Assert.ThrowsAsync<JsonException>(() => Read("""{"Version":2,"Texts":[]}"""));
            await Assert.ThrowsAsync<JsonException>(() => Read("""
                {"Format":"TypeThat.Library","Version":1,"Library":{"Version":2,"Texts":[],"Texts":[]}}
                """));
            await Assert.ThrowsAsync<InvalidDataException>(() => Read("""
                {"Format":"TypeThat.Library","Version":2,"Library":{"Version":2,"Texts":[]}}
                """));
            await Assert.ThrowsAsync<InvalidDataException>(() => Read("""
                {"Format":"TypeThat.Library","Version":1,"Library":{"Version":999,"Texts":[],"Folders":[]}}
                """));
            await Assert.ThrowsAsync<InvalidDataException>(() => Read($$$"""
                {"Format":"TypeThat.Library","Version":1,"Library":{"Version":3,"Folders":[],"Texts":[
                    {"Id":"{{{Guid.NewGuid()}}}","Name":"Title","Text":"Body","FolderId":"{{{Guid.NewGuid()}}}"}
                ]}}
                """));
            await Assert.ThrowsAsync<InvalidDataException>(() => Read($$$"""
                {"Format":"TypeThat.Library","Version":1,"Library":{"Version":3,"Texts":[],"Folders":[
                    {"Id":"{{{Guid.NewGuid()}}}","Name":"Folder","TitleColor":"#11223300"}
                ]}}
                """));
            await Assert.ThrowsAsync<InvalidDataException>(() => Read($$$"""
                {"Format":"TypeThat.Library","Version":1,"Library":{"Version":3,"Texts":[
                    {"Id":"{{{Guid.NewGuid()}}}","Name":"Title","Text":"Body","TitleColor":"#0000ＦＦ"}
                ]}}
                """));
        }

        [TestMethod]
        public async Task TransferLimitIncludesEncodedBytesAndTrailingWhitespace()
        {
            const string emptyBundle = """{"Format":"TypeThat.Library","Version":1,"Library":{"Version":2,"Texts":[]}}""";
            var buffer = new byte[TextLibraryBundle.MaxFileBytes + 1];
            Array.Fill(buffer, (byte)' ');
            Encoding.UTF8.GetBytes(emptyBundle, buffer);

            using var atLimit = new MemoryStream(buffer, 0, buffer.Length - 1, writable: false);
            Assert.IsEmpty((await TextLibraryBundle.ReadAsync(atLimit)).Texts);
            using var aboveLimit = new MemoryStream(buffer, writable: false);
            await Assert.ThrowsAsync<InvalidDataException>(() => TextLibraryBundle.ReadAsync(aboveLimit));
        }

        [TestMethod]
        public void ConflictingTextIsKeptAsEditableCopyWithoutCoalescingOtherIdentities()
        {
            var original = new SavedText(Guid.NewGuid(), "Demo", "Existing", Shortcut: new TextShortcut(3, 0x31)) { TitleColor = "#AA5522" };
            var revised = original with { TitleColor = "#0064AF" };
            var sameContentWithAnotherIdentity = revised with { Id = Guid.NewGuid(), Shortcut = null };
            var destination = new TextLibrary { Texts = [original] };
            var incoming = new TextLibrary { Texts = [revised, sameContentWithAnotherIdentity] };

            var result = Merge(destination, incoming);
            var copy = result.Library.Texts[1];
            var repeated = Merge(result.Library, incoming with { Texts = [revised with { TitleColor = "#0064af" }, sameContentWithAnotherIdentity] });

            Assert.AreEqual(original, result.Library.Texts[0]);
            Assert.AreNotEqual(original.Id, copy.Id);
            Assert.AreEqual(revised with { Id = copy.Id, Name = "Demo (imported copy)", Shortcut = null }, copy);
            Assert.AreEqual(sameContentWithAnotherIdentity, result.Library.Texts[2]);
            Assert.AreEqual(1, result.ConflictCopies);
            Assert.AreEqual(original.Shortcut, result.ClearedShortcuts.Single().Shortcut);
            Assert.AreEqual(0, repeated.AddedTexts);
            CollectionAssert.AreEqual(result.Library.Texts, repeated.Library.Texts);
        }

        [TestMethod]
        public void UnavailableShortcutDoesNotHijackPickerAndReimportDoesNotMakeAnotherCopy()
        {
            var picker = new TextShortcut(3, 0x50);
            var busy = new TextShortcut(3, 0x51);
            var first = new SavedText(Guid.NewGuid(), "Picker conflict", "First", Shortcut: picker);
            var second = new SavedText(Guid.NewGuid(), "Windows conflict", "Second", Shortcut: busy);
            var incoming = new TextLibrary { Texts = [first, second] };

            var result = TextLibraryMerge.Merge(new TextLibrary(), incoming, picker, _ => false, CopyName);
            var repeated = Merge(result.Library, incoming);

            CollectionAssert.AreEqual(new[] { picker, busy }, result.ClearedShortcuts.Select(conflict => conflict.Shortcut).ToArray());
            Assert.IsTrue(result.Library.Texts.All(text => text.Shortcut is null));
            Assert.AreNotEqual(first.Id, result.Library.Texts[0].Id);
            Assert.AreNotEqual(second.Id, result.Library.Texts[1].Id);
            Assert.AreEqual(0, repeated.AddedTexts);
            CollectionAssert.AreEqual(result.Library.Texts, repeated.Library.Texts);
        }

        [TestMethod]
        public void FolderMergeKeepsDestinationNamesAndImportedMemberships()
        {
            var existing = new TextFolder(Guid.NewGuid(), "Demo") { TitleColor = "#900555" };
            var reused = existing with { Name = "Different", TitleColor = "#443322" };
            var colliding = new TextFolder(Guid.NewGuid(), "demo") { TitleColor = "#4062AB" };
            var reserved = new TextFolder(Guid.NewGuid(), "Demo (2)");
            var first = new SavedText(Guid.NewGuid(), "First", "One") { FolderId = reused.Id };
            var second = new SavedText(Guid.NewGuid(), "Second", "Two") { FolderId = colliding.Id };
            var destination = new TextLibrary { Folders = [existing] };
            var incoming = new TextLibrary { Folders = [reused, colliding, reserved], Texts = [first, second] };

            var result = Merge(destination, incoming);

            CollectionAssert.AreEqual(new[] { existing, colliding with { Name = "demo (3)" }, reserved }, result.Library.Folders);
            CollectionAssert.AreEqual(new[] { first, second }, result.Library.Texts);
            CollectionAssert.AreEqual(
                new[] { new TextLibraryMerge.FolderChange("Different", "Demo", true, KeptExistingColor: true), new TextLibraryMerge.FolderChange("demo", "demo (3)", false) },
                result.FolderChanges.ToArray());
        }

        private static async Task<TextLibrary> Read(string json)
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
            return await TextLibraryBundle.ReadAsync(stream);
        }

        private static TextLibraryMerge.Result Merge(TextLibrary destination, TextLibrary incoming) =>
            TextLibraryMerge.Merge(destination, incoming, null, _ => true, CopyName);

        private static string CopyName(string name) => $"{name} (imported copy)";
    }
}
