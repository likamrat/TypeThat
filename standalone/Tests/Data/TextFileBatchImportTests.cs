// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TypeThat.Core;

namespace TypeThat.Data.Tests
{
    [TestClass]
    public sealed class TextFileBatchImportTests
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), $"TypeThat-import-{Guid.NewGuid():N}");

        [TestCleanup]
        public void DeleteTemporaryFiles() => Directory.Delete(_root, recursive: true);

        [TestMethod]
        public async Task AddsMultipleFilesWithoutChangingSourcesOrReplacingAnExistingText()
        {
            Directory.CreateDirectory(_root);
            var first = Path.Combine(_root, "Prompt.txt");
            var second = Path.Combine(_root, "Notes.MD");
            var invalid = Path.Combine(_root, "Broken.txt");
            const string EntireBody = "# Heading\r\n\r\nSecond line\r\n";
            await File.WriteAllTextAsync(first, EntireBody);
            await File.WriteAllTextAsync(second, "Hello, 世界", Encoding.Unicode);
            await File.WriteAllBytesAsync(invalid, new byte[] { 0xC0, 0xAF });
            var existing = new SavedText(Guid.NewGuid(), "prompt", "Keep this");
            var library = new TextLibrary { Texts = [existing] };

            var batch = await TextFileBatchImport.ReadAsync(library, [first, second, invalid]);

            Assert.AreEqual(2, batch.Added);
            Assert.AreEqual(1, batch.Renamed);
            Assert.AreEqual(1, batch.InvalidFiles);
            Assert.AreEqual("Broken.txt", batch.Failures.Single().FileName);
            Assert.AreEqual(TextFileImport.FailureReason.InvalidEncoding, batch.Failures.Single().Reason);
            Assert.AreEqual(existing, batch.Library.Texts[0]);
            Assert.AreEqual("Prompt (2)", batch.Library.Texts[1].Name);
            Assert.AreEqual(EntireBody, batch.Library.Texts[1].Text);
            Assert.AreEqual("Notes.MD", batch.Library.Texts[2].SourceFileName);
            Assert.AreEqual("Hello, 世界", batch.Library.Texts[2].Text);
            Assert.IsTrue(batch.Library.Texts.Skip(1).All(text => text.Shortcut is null && text.FolderId is null));
            Assert.AreEqual(EntireBody, await File.ReadAllTextAsync(first));
        }

        [TestMethod]
        public async Task FolderAddsOnlyDirectTextChildrenAndPreservesAnExistingSameNamedFolder()
        {
            var source = Directory.CreateDirectory(Path.Combine(_root, "Prompts")).FullName;
            var nested = Directory.CreateDirectory(Path.Combine(source, "Nested")).FullName;
            await File.WriteAllTextAsync(Path.Combine(source, "Direct.txt"), "Add this");
            await File.WriteAllTextAsync(Path.Combine(source, "image.png"), "Not a text choice");
            await File.WriteAllTextAsync(Path.Combine(nested, "Inside.txt"), "Do not flatten");
            var existing = new TextFolder(Guid.NewGuid(), "prompts") { TitleColor = "#FFE000" };
            var library = new TextLibrary { Folders = [existing] };

            var batch = await TextFileBatchImport.ReadAsync(library, [], source);

            Assert.AreEqual(1, batch.Subfolders);
            Assert.AreEqual(1, batch.OtherFiles);
            Assert.AreEqual(existing, batch.Library.Folders[0]);
            Assert.AreEqual("Prompts (copy)", batch.Folder?.Name);
            Assert.AreEqual(batch.Folder?.Id, batch.Library.Texts.Single().FolderId);
            Assert.AreEqual("Add this", batch.Library.Texts.Single().Text);
        }

        [TestMethod]
        public async Task EmptyOrUnusableFolderDoesNotCreateAnEmptyLibraryFolder()
        {
            var folder = Directory.CreateDirectory(Path.Combine(_root, "Empty")).FullName;
            var source = new TextLibrary();
            var empty = await TextFileBatchImport.ReadAsync(source, [], folder);
            Assert.AreSame(source, empty.Library);
            Assert.IsNull(empty.Folder);
            Assert.AreEqual(0, empty.Added);

            await File.WriteAllTextAsync(Path.Combine(folder, "Blank.txt"), string.Empty);
            var unusable = await TextFileBatchImport.ReadAsync(source, [], folder);
            Assert.AreSame(source, unusable.Library);
            Assert.AreEqual(1, unusable.InvalidFiles);
            Assert.AreEqual(TextFileImport.FailureReason.Empty, unusable.Failures.Single().Reason);
        }

        [TestMethod]
        public async Task UnsupportedFileIsNotCountedAsAnUnreadableTextFile()
        {
            var folder = Directory.CreateDirectory(Path.Combine(_root, "Unsupported")).FullName;
            await File.WriteAllTextAsync(Path.Combine(folder, "Example.csv"), "a,b");
            var source = new TextLibrary();
            var result = await TextFileBatchImport.ReadAsync(source, [], folder);

            Assert.AreSame(source, result.Library);
            Assert.AreEqual(0, result.Added);
            Assert.AreEqual(1, result.OtherFiles);
            Assert.AreEqual(0, result.InvalidFiles);
            Assert.AreEqual(0, result.Failures.Count);
        }
    }
}
