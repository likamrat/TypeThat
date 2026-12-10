// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TypeThat.Core;

namespace TypeThat.UnitTests
{
    [TestClass]
    public sealed class LibraryStoreTests
    {
        private string _directory = string.Empty;

        [TestInitialize]
        public void Initialize()
        {
            _directory = Path.Combine(Path.GetTempPath(), "TypeThat.Tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_directory);
        }

        [TestCleanup]
        public void Cleanup()
        {
            Directory.Delete(_directory, recursive: true);
        }

        [TestMethod]
        public async Task FolderCopyKeepsSavedContentsAndLeavesOriginalsAndTheirShortcutsAlone()
        {
            var original = new TextFolder(Guid.NewGuid(), "Demo") { TitleColor = "#318EED" };
            var empty = new TextFolder(Guid.NewGuid(), "Empty");
            var first = new SavedText(Guid.NewGuid(), "Intro", "Hello", 95, 750, false, new TextShortcut(3, 49), "prompt.txt")
            {
                FolderId = original.Id,
                TitleColor = "#8000FF",
            };
            var second = new SavedText(Guid.NewGuid(), "Finish", "Goodbye") { FolderId = original.Id };
            var unfiled = new SavedText(Guid.NewGuid(), "Loose", "Keep this");
            var store = Store();
            await store.SaveAsync(new TextLibrary { Folders = [original, empty], Texts = [first, second, unfiled] });
            var library = await store.LoadAsync();

            var (candidate, copy) = library.DuplicateFolder(original.Id, "Practice");
            var (withEmptyCopy, emptyCopy) = candidate.DuplicateFolder(empty.Id, "Empty copy");
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            await Assert.ThrowsAsync<OperationCanceledException>(() => store.SaveAsync(withEmptyCopy, cancellation.Token));
            var beforeCommit = await store.LoadAsync();
            CollectionAssert.AreEqual(library.Folders, beforeCommit.Folders);
            CollectionAssert.AreEqual(library.Texts, beforeCommit.Texts);

            await store.SaveAsync(withEmptyCopy);
            var restored = await store.LoadAsync();

            Assert.AreNotEqual(original.Id, copy.Id);
            Assert.AreEqual(original.TitleColor, copy.TitleColor);
            Assert.AreNotEqual(empty.Id, emptyCopy.Id);
            CollectionAssert.AreEqual(new[] { original, empty, copy, emptyCopy }, restored.Folders);
            CollectionAssert.AreEqual(new[] { first, second, unfiled }, restored.Texts.Take(3).ToArray());
            var copies = restored.Texts.Where(text => text.FolderId == copy.Id).ToArray();
            Assert.AreEqual(2, copies.Length);
            Assert.AreNotEqual(first.Id, copies[0].Id);
            Assert.AreNotEqual(second.Id, copies[1].Id);
            Assert.AreEqual(first with { Id = copies[0].Id, FolderId = copy.Id, Shortcut = null }, copies[0]);
            Assert.AreEqual(second with { Id = copies[1].Id, FolderId = copy.Id }, copies[1]);
            Assert.IsFalse(restored.Texts.Any(text => text.FolderId == emptyCopy.Id));
        }

        [TestMethod]
        public async Task ReorderedTextsAndFoldersKeepTheirOrderThroughSaveAndLoadWithoutAFormatChange()
        {
            var first = new TextFolder(Guid.NewGuid(), "First");
            var second = new TextFolder(Guid.NewGuid(), "Second");
            var a = new SavedText(Guid.NewGuid(), "A", "a") { FolderId = first.Id };
            var b = new SavedText(Guid.NewGuid(), "B", "b") { FolderId = first.Id };
            var c = new SavedText(Guid.NewGuid(), "C", "c");
            var d = new SavedText(Guid.NewGuid(), "D", "d");
            var library = new TextLibrary { Folders = [first, second], Texts = [a, b, c, d] }
                .MoveFolder(second.Id, first.Id)
                .MoveText(d.Id, null, c.Id)
                .MoveText(c.Id, first.Id, b.Id);

            CollectionAssert.AreEqual(new[] { second, first }, library.Folders);
            CollectionAssert.AreEqual(new[] { a, c with { FolderId = first.Id }, b, d }, library.Texts);

            var store = Store();
            await store.SaveAsync(library);
            Assert.AreEqual(TextLibrary.FoldersVersion, JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Combine(_directory, "library.json"))).RootElement.GetProperty("Version").GetInt32());
            var restored = await store.LoadAsync();
            CollectionAssert.AreEqual(library.Folders, restored.Folders);
            CollectionAssert.AreEqual(library.Texts, restored.Texts);
        }

        [TestMethod]
        public void ShiftMovesOnePlaceWithinTheSameFolderAndStopsAtEitherEnd()
        {
            var folder = new TextFolder(Guid.NewGuid(), "Folder");
            var other = new TextFolder(Guid.NewGuid(), "Other");
            var a = new SavedText(Guid.NewGuid(), "A", "a") { FolderId = folder.Id };
            var loose = new SavedText(Guid.NewGuid(), "Loose", "l");
            var b = new SavedText(Guid.NewGuid(), "B", "b") { FolderId = folder.Id };
            var library = new TextLibrary { Folders = [folder, other], Texts = [a, loose, b] };

            CollectionAssert.AreEqual(new[] { loose, b, a }, library.ShiftText(a.Id, down: true)!.Texts);
            CollectionAssert.AreEqual(new[] { b, a, loose }, library.ShiftText(b.Id, down: false)!.Texts);
            Assert.IsNull(library.ShiftText(a.Id, down: false));
            Assert.IsNull(library.ShiftText(b.Id, down: true));
            Assert.IsNull(library.ShiftText(loose.Id, down: true));
            CollectionAssert.AreEqual(new[] { other, folder }, library.ShiftFolder(folder.Id, down: true)!.Folders);
            Assert.IsNull(library.ShiftFolder(other.Id, down: true));
            Assert.ThrowsExactly<ArgumentException>(() => library.MoveText(a.Id, other.Id, b.Id));
        }

        [TestMethod]
        public void FolderCopySuggestsAnAvailableTitleAndRejectsAnInvalidOrTakenTitle()
        {
            var original = new TextFolder(Guid.NewGuid(), "Demo");
            var copy = new TextFolder(Guid.NewGuid(), "DEMO (COPY)");
            var longName = $"{new string('a', 72)}\U0001F44Babcdef";
            var library = new TextLibrary { Folders = [original, copy, new TextFolder(Guid.NewGuid(), longName)] };

            Assert.AreEqual("Demo (copy) 2", library.SuggestFolderCopyName(original.Name, "(copy)"));
            Assert.AreEqual($"{new string('a', 72)} (copy)", library.SuggestFolderCopyName(longName, "(copy)"));
            Assert.ThrowsExactly<ArgumentException>(() => library.DuplicateFolder(original.Id, " "));
            Assert.ThrowsExactly<ArgumentException>(() => library.DuplicateFolder(original.Id, "demo"));
            Assert.ThrowsExactly<ArgumentException>(() => library.DuplicateFolder(Guid.NewGuid(), "Practice"));
        }

        [TestMethod]
        public async Task FirstRunHasAnEmptyLibrary()
        {
            var library = await Store().LoadAsync();

            Assert.IsEmpty(library.Texts);
        }

        [TestMethod]
        [DataRow(80)]
        [DataRow(1000)]
        public async Task SavedTextRoundTripsWithItsStableIdentifierAndPacing(int wordsPerMinute)
        {
            var text = new SavedText(Guid.NewGuid(), "Demo prompt", "Hello \U0001F44B", wordsPerMinute, 3000, false, new TextShortcut(3, 0x31));
            var store = Store();

            await store.SaveAsync(new TextLibrary { Texts = [text] });
            var restored = await store.LoadAsync();

            Assert.AreEqual(text, restored.Texts.Single());
            Assert.IsEmpty(Directory.GetFiles(_directory, "*.tmp"));
        }

        [TestMethod]
        public void SavedTextRejectsSpeedAboveTheSupportedMaximum()
        {
            var text = new SavedText(Guid.NewGuid(), "Demo prompt", "Hello", WordsPerMinute: 1001);

            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => text.Validate());
        }

        [TestMethod]
        [DataRow(250.0, 250)]
        [DataRow(72.5, 73)]
        [DataRow(5.0, 20)]
        [DataRow(5000.0, 1000)]
        [DataRow(double.NaN, 90)]
        public void TypedSpeedIsRoundedAndKeptInRange(double typed, int expected)
        {
            Assert.AreEqual(expected, SavedText.CoerceWordsPerMinute(typed, current: 90));
        }

        [TestMethod]
        public async Task CorruptLibraryIsReportedAndNotSilentlyReplaced()
        {
            var path = Path.Combine(_directory, "library.json");
            const string corrupt = "{\"Version\":1,\"Texts\":[";
            await File.WriteAllTextAsync(path, corrupt);

            await Assert.ThrowsAsync<JsonException>(() => Store().LoadAsync());

            Assert.AreEqual(corrupt, await File.ReadAllTextAsync(path));
        }

        [TestMethod]
        public async Task DuplicateIdentifiersCannotOverwriteTheExistingLibrary()
        {
            var store = Store();
            var original = new SavedText(Guid.NewGuid(), "Original", "Keep this");
            await store.SaveAsync(new TextLibrary { Texts = [original] });

            await Assert.ThrowsAsync<InvalidDataException>(() => store.SaveAsync(new TextLibrary { Texts = [original, original with { Name = "Duplicate" }] }));

            Assert.AreEqual(original, (await store.LoadAsync()).Texts.Single());
        }

        [TestMethod]
        public async Task DuplicateDraftKeepsTypingOptionsWithoutTakingTheOriginalShortcut()
        {
            var store = Store();
            var folder = new TextFolder(Guid.NewGuid(), "Demo");
            var original = new SavedText(Guid.NewGuid(), "Original", "Hello \U0001F44B\r\nAgain", 180, 1250, false, new TextShortcut(3, 0x31), "notes.txt") { FolderId = folder.Id };
            await store.SaveAsync(new TextLibrary { Texts = [original], Folders = [folder] });
            var library = await store.LoadAsync();

            var draft = library.Texts.Single().DuplicateAsDraft("Original (copy)");

            Assert.AreNotEqual(original.Id, draft.Id);
            Assert.AreEqual(original with { Id = draft.Id, Name = "Original (copy)", Shortcut = null }, draft);
            Assert.AreEqual(original, (await store.LoadAsync()).Texts.Single());

            var editedDraft = draft with { Name = "New name", Text = "New content" };
            await store.SaveAsync(library with { Texts = [.. library.Texts, editedDraft] });

            var saved = await store.LoadAsync();
            CollectionAssert.AreEqual(new[] { original, editedDraft }, saved.Texts);
            Assert.AreEqual(folder, saved.Folders.Single());
        }

        [TestMethod]
        public async Task CancellationCannotOverwriteTheExistingLibrary()
        {
            var store = Store();
            var original = new SavedText(Guid.NewGuid(), "Original", "Keep this");
            await store.SaveAsync(new TextLibrary { Texts = [original] });
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();

            await Assert.ThrowsAsync<OperationCanceledException>(() => store.SaveAsync(new TextLibrary { Texts = [] }, cancellation.Token));

            Assert.AreEqual(original, (await store.LoadAsync()).Texts.Single());
            Assert.IsEmpty(Directory.GetFiles(_directory, "*.tmp"));
        }

        [TestMethod]
        public async Task UnsupportedVersionIsReported()
        {
            await File.WriteAllTextAsync(Path.Combine(_directory, "library.json"), "{\"Version\":5,\"Texts\":[]}");

            await Assert.ThrowsAsync<InvalidDataException>(() => Store().LoadAsync());
        }

        [TestMethod]
        public async Task MissingLibraryFieldsAreNotTreatedAsAnEmptyFirstRun()
        {
            foreach (var json in new[] { "{}", "{\"Version\":1}", "{\"Texts\":[]}" })
            {
                await File.WriteAllTextAsync(Path.Combine(_directory, "library.json"), json);
                await Assert.ThrowsAsync<JsonException>(() => Store().LoadAsync());
            }
        }

        [TestMethod]
        [DataRow(1, null)]
        [DataRow(2, "notes.txt")]
        public async Task LegacyLibraryLoadsUnfiledWithoutWritingUntilSave(int version, string? sourceFileName)
        {
            var id = Guid.NewGuid();
            var path = Path.Combine(_directory, "library.json");
            var source = sourceFileName is null ? string.Empty : $",\"SourceFileName\":\"{sourceFileName}\"";
            var original = $$$"""{"Version":{{{version}}},"Texts":[{"Id":"{{{id}}}","Name":"Kept","Text":"Hello","WordsPerMinute":90,"StartDelayMilliseconds":500,"NaturalPauses":false,"Shortcut":{"Modifiers":3,"Key":49}{{{source}}}}]}""";
            await File.WriteAllTextAsync(path, original);
            var store = Store();

            var library = await store.LoadAsync();
            Assert.AreEqual(original, await File.ReadAllTextAsync(path));
            await store.SaveAsync(library);
            var saved = await File.ReadAllTextAsync(path);

            Assert.AreEqual(new SavedText(id, "Kept", "Hello", 90, 500, false, new TextShortcut(3, 49), sourceFileName), library.Texts.Single());
            var persisted = JsonElement.Parse(saved);
            Assert.AreEqual(3, persisted.GetProperty("Version").GetInt32());
            Assert.AreEqual(0, persisted.GetProperty("Folders").GetArrayLength());
            Assert.IsFalse(persisted.GetProperty("Texts")[0].TryGetProperty("FolderId", out _));
            Assert.AreEqual(sourceFileName is not null, saved.Contains("SourceFileName", StringComparison.Ordinal));
        }

        [TestMethod]
        public async Task VersionOneLibraryCannotCarryImportedFileNames()
        {
            await File.WriteAllTextAsync(Path.Combine(_directory, "library.json"), $$$"""{"Version":1,"Texts":[{"Id":"{{{Guid.NewGuid()}}}","Name":"A","Text":"B","SourceFileName":"a.txt"}]}""");

            await Assert.ThrowsAsync<InvalidDataException>(() => Store().LoadAsync());
        }

        [TestMethod]
        public async Task OnlyLibrariesWithKeyDrivenTextsSaveAsVersionFour()
        {
            var path = Path.Combine(_directory, "library.json");
            var text = new SavedText(Guid.NewGuid(), "A", "B");
            var store = Store();

            await store.SaveAsync(new TextLibrary { Texts = [text] });
            var timed = JsonElement.Parse(await File.ReadAllTextAsync(path));
            await store.SaveAsync(new TextLibrary { Texts = [text with { KeyDriven = true }] });
            var keyDriven = JsonElement.Parse(await File.ReadAllTextAsync(path));

            Assert.AreEqual(3, timed.GetProperty("Version").GetInt32());
            Assert.IsFalse(timed.GetProperty("Texts")[0].TryGetProperty("KeyDriven", out _));
            Assert.AreEqual(4, keyDriven.GetProperty("Version").GetInt32());
            Assert.IsTrue(keyDriven.GetProperty("Texts")[0].GetProperty("KeyDriven").GetBoolean());
            Assert.IsTrue((await store.LoadAsync()).Texts.Single().KeyDriven);
        }

        [TestMethod]
        public async Task VersionThreeLibraryCannotCarryKeyDrivenTexts()
        {
            await File.WriteAllTextAsync(Path.Combine(_directory, "library.json"), $$$"""{"Version":3,"Texts":[{"Id":"{{{Guid.NewGuid()}}}","Name":"A","Text":"B","KeyDriven":true}],"Folders":[]}""");

            await Assert.ThrowsAsync<InvalidDataException>(() => Store().LoadAsync());
        }

        [TestMethod]
        public async Task DeletingFolderMovesItsTextsToUnfiledWithoutChangingOtherData()
        {
            var demo = new TextFolder(Guid.NewGuid(), "Demo");
            var tutorials = new TextFolder(Guid.NewGuid(), "Tutorials");
            var empty = new TextFolder(Guid.NewGuid(), "Empty");
            var prompt = new SavedText(Guid.NewGuid(), "Opening", "Hello", 95, 750, false, new TextShortcut(3, 49), "prompt.txt") { FolderId = demo.Id };
            var other = new SavedText(Guid.NewGuid(), "Opening", "Other") { FolderId = tutorials.Id };
            var unfiled = new SavedText(Guid.NewGuid(), "Loose", "Keep this");
            var store = Store();

            await store.SaveAsync(new TextLibrary { Folders = [demo, tutorials, empty], Texts = [prompt, other, unfiled] });
            var restored = await store.LoadAsync();
            CollectionAssert.AreEqual(new[] { demo, tutorials, empty }, restored.Folders);
            CollectionAssert.AreEqual(new[] { prompt, other, unfiled }, restored.Texts);

            await store.SaveAsync(restored.RemoveFolder(demo.Id));
            restored = await store.LoadAsync();

            CollectionAssert.AreEqual(new[] { tutorials, empty }, restored.Folders);
            CollectionAssert.AreEqual(new[] { prompt with { FolderId = null }, other, unfiled }, restored.Texts);
        }

        [TestMethod]
        public async Task InvalidFolderChangesCannotOverwriteTheExistingLibrary()
        {
            var folder = new TextFolder(Guid.NewGuid(), "Demo");
            var text = new SavedText(Guid.NewGuid(), "Opening", "Hello") { FolderId = folder.Id };
            var library = new TextLibrary { Folders = [folder], Texts = [text] };
            var store = Store();
            await store.SaveAsync(library);

            var invalid = new[]
            {
                library with { Folders = [] },
                library with { Folders = [folder, folder with { Id = Guid.NewGuid(), Name = "DEMO" }] },
                library with { Folders = [folder, folder with { Name = "Other" }] },
                library with { Folders = [folder with { Name = " " }] },
            };
            foreach (var candidate in invalid)
            {
                await Assert.ThrowsAsync<InvalidDataException>(() => store.SaveAsync(candidate));
            }

            var restored = await store.LoadAsync();
            Assert.AreEqual(folder, restored.Folders.Single());
            Assert.AreEqual(text, restored.Texts.Single());
        }

        [TestMethod]
        public async Task ManualAndImportedTextsKeepTheirOriginThroughEditsAndSaves()
        {
            var manual = new SavedText(Guid.NewGuid(), "Typed", "Typed here");
            var imported = new SavedText(Guid.NewGuid(), "notes", "From a file", SourceFileName: "notes.txt");
            var edited = imported with { Name = "Renamed", Text = "Edited", WordsPerMinute = 100 };
            var duplicate = edited with { Id = Guid.NewGuid(), Name = "Renamed (copy)" };
            var store = Store();

            await store.SaveAsync(new TextLibrary { Texts = [manual, edited, duplicate] });
            var restored = await store.LoadAsync();

            CollectionAssert.AreEqual(new[] { manual, edited, duplicate }, restored.Texts);
            Assert.IsNull(restored.Texts[0].SourceFileName);
            Assert.AreEqual("notes.txt", restored.Texts[2].SourceFileName);
        }

        [TestMethod]
        public void ImportedFileNamesMustBeLeafNames()
        {
            foreach (var name in new[] { string.Empty, " ", "..", @"C:\Users\me\notes.txt", @"folder\notes.txt", "a/b.txt", new string('n', SavedText.MaxSourceFileNameLength + 1) })
            {
                Assert.ThrowsExactly<ArgumentException>(() => new SavedText(Guid.NewGuid(), "A", "B", SourceFileName: name).Validate(), name);
            }
        }

        private LibraryStore Store() => new(Path.Combine(_directory, "library.json"));
    }
}
