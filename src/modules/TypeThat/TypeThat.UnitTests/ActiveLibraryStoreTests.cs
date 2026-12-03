// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using TypeThat.Core;

namespace TypeThat.UnitTests
{
    [TestClass]
    public sealed class ActiveLibraryStoreTests
    {
        private static readonly string[] ConcurrentTexts = ["One", "Two", "Independent"];
        private static readonly string[] RecoveredTexts = ["Updated", "Two"];
        private static readonly string[] CompactedTexts = ["Replacement", "Unchanged"];
        private readonly string _root = Path.Combine(Path.GetTempPath(), $"TypeThat-active-{Guid.NewGuid():N}");

        [TestCleanup]
        public void DeleteTemporaryFiles()
        {
            Directory.Delete(_root, recursive: true);
        }

        [TestMethod]
        public async Task SwitchKeepsLocalAndSharedLibrariesAndTheirShortcutsSeparate()
        {
            var (first, shared) = Device("first");
            var text = new SavedText(Guid.NewGuid(), "Text", "Original", Shortcut: new TextShortcut(3, 0x31));
            await first.SaveAsync(await first.ReadAsync(), new TextLibrary { Texts = [text] });
            var active = await ConnectAsync(first, shared);
            Assert.AreEqual(text.Shortcut, active.Library.Texts.Single().Shortcut);

            var (second, _) = Device("second");
            var remote = await ConnectAsync(second, shared);
            Assert.IsNull(remote.Library.Texts.Single().Shortcut);
            var changed = text with { Text = "Shared edit", Shortcut = new TextShortcut(3, 0x32) };
            await first.SaveAsync(active, new TextLibrary { Texts = [changed] });
            var local = await first.ActivateAsync(await first.ReadAsync(), shared: false);
            Assert.IsFalse(local.IsShared);
            Assert.AreEqual(text, local.Library.Texts.Single());
            var localPlayback = await first.ReadForPlaybackAsync();
            Assert.AreEqual(text, localPlayback.Library.Texts.Single());
            Assert.AreEqual(changed, (await first.ActivateAsync(local, shared: true)).Library.Texts.Single());
            var sharedPlayback = await first.ReadForPlaybackAsync();
            Assert.IsFalse(localPlayback.IsSameSelection(sharedPlayback));
            Assert.AreEqual(changed, sharedPlayback.Library.Texts.Single());
            await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => first.SaveAsync(local, new TextLibrary()));
            Assert.AreEqual("Shared edit", (await second.ReadAsync()).Library.Texts.Single().Text);
            Assert.IsNull((await second.ReadAsync()).Library.Texts.Single().Shortcut);
        }

        [TestMethod]
        public async Task ConcurrentEditsConvergeWithoutOverwritingEitherText()
        {
            var (first, firstFolder) = Device("first");
            var (second, secondFolder) = Device("second");
            var original = new SavedText(Guid.NewGuid(), "Text", "Original", Shortcut: new TextShortcut(3, 0x31));
            await first.SaveAsync(await first.ReadAsync(), new TextLibrary { Texts = [original] });
            var left = await ConnectAsync(first, firstFolder);
            CopyPublications(firstFolder, secondFolder);
            var right = await ConnectAsync(second, secondFolder);

            await first.SaveAsync(left, new TextLibrary { Texts = [original with { Text = "One" }] });
            await second.SaveAsync(right, new TextLibrary
            {
                Texts = [original with { Text = "Two", Shortcut = null }, new SavedText(Guid.NewGuid(), "Extra", "Independent")],
            });
            CopyPublications(firstFolder, secondFolder);
            CopyPublications(secondFolder, firstFolder);

            var merged = await first.ReadAsync();
            CollectionAssert.AreEquivalent(ConcurrentTexts, merged.Library.Texts.Select(text => text.Text).ToArray());
            CollectionAssert.AreEqual(merged.Library.Texts, (await second.ReadAsync()).Library.Texts);
            Assert.IsTrue(merged.Library.Texts.Any(text => text.Name.EndsWith(" (conflict copy)", StringComparison.Ordinal)));
            Assert.IsTrue(merged.Library.Texts.All(text => text.Shortcut is null));
        }

        [TestMethod]
        public async Task AnOutOfOrderPublicationBlocksWritesUntilItsPredecessorArrives()
        {
            var (first, firstFolder) = Device("first");
            var (second, secondFolder) = Device("second");
            var origin = new SavedText(Guid.NewGuid(), "First", "One");
            await first.SaveAsync(await first.ReadAsync(), new TextLibrary { Texts = [origin] });
            var left = await ConnectAsync(first, firstFolder);
            CopyPublications(firstFolder, secondFolder);
            var right = await ConnectAsync(second, secondFolder);
            var initialFiles = JournalFiles(firstFolder);
            var next = await first.SaveAsync(left, left.Library with { Texts = [origin with { Text = "Updated" }] });
            var intermediateFiles = JournalFiles(firstFolder);
            await first.SaveAsync(next, next.Library with { Texts = [.. next.Library.Texts, new SavedText(Guid.NewGuid(), "Second", "Two")] });
            var latest = JournalFiles(firstFolder).Except(intermediateFiles).Single();
            File.Copy(latest, Path.Combine(JournalPath(secondFolder), Path.GetFileName(latest)));

            var paused = await second.ReadAsync();
            Assert.IsFalse(paused.CanWrite);
            Assert.AreEqual(origin, paused.Library.Texts.Single());
            await Assert.ThrowsExactlyAsync<IOException>(() => second.SaveAsync(right, new TextLibrary()));

            var fresh = new ActiveLibraryStore(Path.Combine(_root, "unconnected"));
            await Assert.ThrowsExactlyAsync<IOException>(() => fresh.InspectAsync(secondFolder));
            File.Delete(JournalFiles(secondFolder).Single(file => Path.GetFileName(file) == Path.GetFileName(initialFiles.Single())));
            Assert.IsFalse((await second.ReadAsync()).CanWrite);
            CopyPublications(firstFolder, secondFolder);
            var recovered = await second.ReadAsync();
            Assert.IsTrue(recovered.CanWrite);
            CollectionAssert.AreEquivalent(RecoveredTexts, recovered.Library.Texts.Select(text => text.Text).ToArray());
        }

        [TestMethod]
        public async Task ReorderedCompactionBlocksFreshAndConnectedReadersWithoutSeedingTheFolder()
        {
            var (first, firstFolder) = Device("first");
            var (existing, secondFolder) = Device("second");
            var (fresh, _) = Device("fresh");
            var obsolete = new SavedText(Guid.NewGuid(), "Text", "Superseded private text");
            var unchanged = new SavedText(Guid.NewGuid(), "Keep", "Unchanged");
            var original = new TextLibrary { Texts = [obsolete, unchanged] };
            await first.SaveAsync(await first.ReadAsync(), original);
            var writer = await ConnectAsync(first, firstFolder);
            CopyPublications(firstFolder, secondFolder);
            var reader = await ConnectAsync(existing, secondFolder);
            var originalFile = JournalFiles(secondFolder).Single();

            var edited = original with { Texts = [obsolete with { Text = "Replacement" }, unchanged] };
            await first.SaveAsync(writer, edited);
            var remaining = JournalFiles(firstFolder);
            Assert.IsFalse(remaining.Any(file => Path.GetFileName(file) == Path.GetFileName(originalFile)));
            foreach (var file in remaining)
            {
                Assert.IsFalse(File.ReadAllText(file).Contains("Superseded private text", StringComparison.Ordinal));
            }

            File.Delete(originalFile);
            await Assert.ThrowsExactlyAsync<IOException>(() => fresh.InspectAsync(secondFolder));
            Assert.AreEqual(0, JournalFiles(secondFolder).Length);

            var successor = remaining.Single(file => !file.EndsWith(".shape.json", StringComparison.Ordinal) &&
                !file.EndsWith(".payload.json", StringComparison.Ordinal));
            File.Copy(successor, Path.Combine(JournalPath(secondFolder), Path.GetFileName(successor)));
            await Assert.ThrowsExactlyAsync<IOException>(() => fresh.InspectAsync(secondFolder));
            var paused = await existing.ReadAsync();
            Assert.IsFalse(paused.CanWrite);
            Assert.IsTrue(paused.Library.Texts.Any(text => text == obsolete));
            await Assert.ThrowsExactlyAsync<IOException>(() => existing.SaveAsync(reader, new TextLibrary()));

            var metadata = remaining.Single(file => file.EndsWith(".shape.json", StringComparison.Ordinal));
            File.Copy(metadata, Path.Combine(JournalPath(secondFolder), Path.GetFileName(metadata)));
            await Assert.ThrowsExactlyAsync<IOException>(() => fresh.InspectAsync(secondFolder));
            Assert.IsFalse((await existing.ReadAsync()).CanWrite);
            Assert.AreEqual(2, JournalFiles(secondFolder).Length);

            CopyPublications(firstFolder, secondFolder);
            var joined = await ConnectAsync(fresh, secondFolder);
            CollectionAssert.AreEquivalent(CompactedTexts, joined.Library.Texts.Select(text => text.Text).ToArray());
            Assert.IsTrue((await existing.ReadAsync()).CanWrite);
        }

        [TestMethod]
        public async Task UndeliveredIndependentBranchIsJoinedWhenItArrives()
        {
            var (first, firstFolder) = Device("first");
            var (second, secondFolder) = Device("second");
            var (fresh, _) = Device("fresh");
            var one = new SavedText(Guid.NewGuid(), "First", "One");
            var two = new SavedText(Guid.NewGuid(), "Second", "Independent");
            await first.SaveAsync(await first.ReadAsync(), new TextLibrary { Texts = [one] });
            await second.SaveAsync(await second.ReadAsync(), new TextLibrary { Texts = [two] });
            await ConnectAsync(first, firstFolder);
            await ConnectAsync(second, secondFolder);

            var visible = await ConnectAsync(fresh, firstFolder);
            Assert.AreEqual(one, visible.Library.Texts.Single());
            Assert.AreEqual(1, JournalFiles(firstFolder).Length);

            CopyPublications(secondFolder, firstFolder);
            var received = await fresh.ReadAsync();
            CollectionAssert.AreEquivalent(new[] { one, two }, received.Library.Texts);
            Assert.AreEqual(2, JournalFiles(firstFolder).Length);
        }

        [TestMethod]
        public async Task DelayedOfflineEditSurvivesADeleteWithoutRestoringTheOldText()
        {
            var (first, firstFolder) = Device("first");
            var (second, secondFolder) = Device("second");
            var text = new SavedText(Guid.NewGuid(), "Text", "Old shared contents", Shortcut: new TextShortcut(3, 0x31));
            await first.SaveAsync(await first.ReadAsync(), new TextLibrary { Texts = [text] });
            var left = await ConnectAsync(first, firstFolder);
            CopyPublications(firstFolder, secondFolder);
            var right = await ConnectAsync(second, secondFolder);

            await first.SaveAsync(left, new TextLibrary());
            await second.SaveAsync(right, new TextLibrary { Texts = [text with { Text = "Offline edit", Shortcut = null }] });
            CopyPublications(firstFolder, secondFolder);
            CopyPublications(secondFolder, firstFolder);

            var revision = (await first.ReadAsync()).Library.Texts.Single();
            Assert.AreEqual("Offline edit", revision.Text);
            Assert.AreEqual("Text (conflict copy)", revision.Name);
            Assert.AreNotEqual(text.Id, revision.Id);
            Assert.IsNull(revision.Shortcut);
            foreach (var file in JournalFiles(firstFolder))
            {
                Assert.IsFalse(File.ReadAllText(file).Contains("Old shared contents", StringComparison.Ordinal));
            }
        }

        [TestMethod]
        public async Task InterruptedFirstWriteCleansOnlyThisDevicesStagingWithoutSeedingTheIncompleteFolder()
        {
            var (store, folder) = Device("first");
            var local = Directory.CreateDirectory(Path.Combine(_root, "first", "local")).FullName;
            var journal = Directory.CreateDirectory(JournalPath(folder)).FullName;
            var writer = Guid.NewGuid();
            File.WriteAllText(Path.Combine(local, "journal-writer.id"), writer.ToString("N"));
            File.WriteAllText(Path.Combine(local, "shared-library-staging.path"), folder);
            var ours = Path.Combine(journal, $".{writer:N}-{Guid.NewGuid():N}.tmp");
            var theirs = Path.Combine(journal, $".{Guid.NewGuid():N}-{Guid.NewGuid():N}.tmp");
            File.WriteAllText(ours, "Interrupted local file");
            File.WriteAllText(theirs, "Uncommitted file from a different PC");

            var localSnapshot = await store.ReadAsync();
            Assert.IsFalse(localSnapshot.IsShared);
            Assert.IsNull(localSnapshot.CleanupReason);
            Assert.IsFalse(File.Exists(ours));
            Assert.IsTrue(File.Exists(theirs));
            await Assert.ThrowsExactlyAsync<IOException>(() => store.InspectAsync(folder));
            Assert.AreEqual(0, JournalFiles(folder).Length);
        }

        [TestMethod]
        public async Task MissingFolderUsesVerifiedCacheAndDoesNotRecreateTheFolder()
        {
            var (store, folder) = Device("first");
            var text = new SavedText(Guid.NewGuid(), "Text", "Original");
            await store.SaveAsync(await store.ReadAsync(), new TextLibrary { Texts = [text] });
            var active = await ConnectAsync(store, folder);
            var unavailable = folder + "-offline";
            Directory.Move(folder, unavailable);
            var paused = await store.ReadAsync();
            Assert.IsFalse(paused.CanWrite);
            Assert.IsTrue(paused.IsShared);
            Assert.AreEqual(text, paused.Library.Texts.Single());
            Assert.AreEqual(text, (await store.ReadForPlaybackAsync()).Library.Texts.Single());
            await Assert.ThrowsExactlyAsync<IOException>(() => store.SaveAsync(active, new TextLibrary()));
            Assert.IsFalse(Directory.Exists(folder));

            Directory.Move(unavailable, folder);
            Assert.IsTrue((await store.ReadAsync()).CanWrite);
        }

        [TestMethod]
        public async Task ReplacementRequiresReviewAndDoesNotDeleteThePreviousFolder()
        {
            var (first, firstFolder) = Device("first");
            var (second, secondFolder) = Device("second");
            var active = await ConnectAsync(first, firstFolder);
            var candidate = await first.InspectAsync(secondFolder);
            await ConnectAsync(second, secondFolder);
            await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => first.ConnectAsync(active, candidate));
            Assert.AreEqual(firstFolder, (await first.ReadAsync()).Folder);

            var replaced = await first.ConnectAsync(active, await first.InspectAsync(secondFolder));
            Assert.AreEqual(secondFolder, replaced.Folder);
            Assert.AreEqual(1, JournalFiles(firstFolder).Length);
        }

        private (ActiveLibraryStore Store, string Folder) Device(string name)
        {
            var folder = Directory.CreateDirectory(Path.Combine(_root, name, "shared")).FullName;
            return (new ActiveLibraryStore(Path.Combine(_root, name, "local")), folder);
        }

        private static async Task<ActiveLibraryStore.Snapshot> ConnectAsync(ActiveLibraryStore store, string folder) =>
            await store.ConnectAsync(await store.ReadAsync(), await store.InspectAsync(folder));

        private static string JournalPath(string folder) => Path.Combine(folder, ".typethat-library-v1");

        private static string[] JournalFiles(string folder) => Directory.GetFiles(JournalPath(folder), "*.json");

        private static void CopyPublications(string from, string to)
        {
            Directory.CreateDirectory(JournalPath(to));
            foreach (var file in JournalFiles(from))
            {
                var target = Path.Combine(JournalPath(to), Path.GetFileName(file));
                if (!File.Exists(target))
                {
                    File.Copy(file, target);
                }
            }
        }
    }
}
