// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using TypeThat.App.Editor;
using TypeThat.Core;

namespace TypeThat.Drag.Tests
{
    [TestClass]
    public sealed class TypeThatLibraryEntryTests
    {
        private static readonly string[] ExpectedRootNames = ["Demos", "Archive", "Notes"];
        private static readonly HashSet<Guid> Collapsed = [];

        [TestMethod]
        public void BrowsingRootShowsFoldersFirstThenStandaloneTextsInLibraryOrder()
        {
            var demos = new TextFolder(Guid.NewGuid(), "Demos");
            var archive = new TextFolder(Guid.NewGuid(), "Archive");
            var filed = new SavedText(Guid.NewGuid(), "Opening", "Welcome") { FolderId = demos.Id };
            var standalone = new SavedText(Guid.NewGuid(), "Notes", "Remember this");
            var library = new TextLibrary { Folders = [demos, archive], Texts = [filed, standalone] };

            var (root, rootEmpty) = TypeThatLibraryEntry.Browse(library, Collapsed, string.Empty);
            CollectionAssert.AreEqual(ExpectedRootNames, root.Select(entry => entry.Name).ToArray());
            Assert.AreEqual("1", root[0].FolderCountLabel);
            Assert.AreEqual("0", root[1].FolderCountLabel);
            Assert.AreEqual(standalone, root[2].Text);
            Assert.IsNull(rootEmpty);

            var (contents, _) = TypeThatLibraryEntry.Browse(library, new HashSet<Guid> { demos.Id }, string.Empty);
            Assert.IsTrue(contents[0].IsExpanded);
            Assert.AreEqual(filed, contents[1].Text);
            Assert.IsTrue(contents[1].IsIndented);
            Assert.IsNull(contents[1].ParentFolder);
            Assert.AreEqual(archive, contents[2].Folder);
            Assert.AreEqual(standalone, contents[3].Text);
        }

        [TestMethod]
        public void SearchAllowsMovingToAFolderHeaderButNotReorderingFlatTextHits()
        {
            var folder = new TextFolder(Guid.NewGuid(), "Demo folder");
            var child = new SavedText(Guid.NewGuid(), "Demo child", "Body") { FolderId = folder.Id };
            var loose = new SavedText(Guid.NewGuid(), "Demo loose", "Body");
            var library = new TextLibrary { Folders = [folder], Texts = [child, loose] };
            var expanded = new HashSet<Guid> { folder.Id };

            var drag = new TypeThatPage.LibraryDrag(loose.Id, null, "sample");
            var search = TypeThatLibraryEntry.Browse(library, expanded, "Demo").Entries;
            var header = search.Single(row => row.Folder == folder);
            var hit = search.Single(row => row.Text == child);
            var drop = TypeThatPage.GetLibraryDrop(library, drag, header, upperHalf: false, isSearching: true);
            Assert.IsNotNull(drop);
            CollectionAssert.AreEqual(new[] { child, loose with { FolderId = folder.Id } }, drop.Library.Texts);
            Assert.IsNull(TypeThatPage.GetLibraryDrop(library, drag, hit, upperHalf: true, isSearching: true));
        }

        [TestMethod]
        public void SearchFindsFoldersNamesAndWordsAcrossLibraryAndKeepsExactTextIdentity()
        {
            var one = new TextFolder(Guid.NewGuid(), "Demo archive");
            var two = new TextFolder(Guid.NewGuid(), "Examples");
            var first = new SavedText(Guid.NewGuid(), "Demo notes", "Opening") { FolderId = one.Id };
            var second = new SavedText(Guid.NewGuid(), "Closing", "Demo summary", SourceFileName: "closing.txt") { FolderId = two.Id };
            var unrelated = new SavedText(Guid.NewGuid(), "Summary", "Unrelated") { FolderId = one.Id };
            var standalone = new SavedText(Guid.NewGuid(), first.Name, "Standalone copy");
            var library = new TextLibrary { Folders = [one, two], Texts = [first, second, unrelated, standalone] };

            var expanded = new HashSet<Guid> { two.Id };
            var (hits, _) = TypeThatLibraryEntry.Browse(library, expanded, "DEMO");
            Assert.AreEqual(4, hits.Length);
            Assert.AreEqual(one, hits[0].Folder);
            Assert.AreEqual("2", hits[0].FolderCountLabel);
            Assert.AreEqual(first, hits[1].Text);
            Assert.AreEqual(one, hits[1].ParentFolder);
            Assert.AreEqual(second, hits[2].Text);
            Assert.AreEqual(two, hits[2].ParentFolder);
            Assert.AreEqual(standalone, hits[3].Text);
            Assert.IsNull(hits[3].ParentFolder);

            var (browse, _) = TypeThatLibraryEntry.Browse(library, expanded, string.Empty);
            Assert.AreEqual(second.Id, browse.Single(entry => entry.IsIndented).Text.Id);

            var reordered = TypeThatLibraryEntry.Browse(library with { Folders = [two, one] }, expanded, "DEMO").Entries;
            CollectionAssert.AreEqual(new[] { second, first, standalone }, reordered.Skip(1).Select(entry => entry.Text).ToArray());
        }

        [TestMethod]
        public void EmptyFolderStaysVisibleInlineAndInGlobalSearch()
        {
            var empty = new TextFolder(Guid.NewGuid(), "Archive");
            var library = new TextLibrary { Folders = [empty] };

            var expanded = new HashSet<Guid> { empty.Id };
            Assert.AreEqual("LibraryEmpty", TypeThatLibraryEntry.Browse(new TextLibrary(), Collapsed, string.Empty).EmptyMessageKey);
            Assert.IsTrue(TypeThatLibraryEntry.Browse(library, expanded, string.Empty).Entries.Single().IsExpanded);
            Assert.AreEqual("LibraryNoMatches", TypeThatLibraryEntry.Browse(library, expanded, "none").EmptyMessageKey);
            Assert.AreEqual(empty.Id, TypeThatLibraryEntry.Browse(library, expanded, "archive").Entries.Single().Folder.Id);
        }

        [TestMethod]
        public void ProvisionalCopiesStaySeparateFromSavedResultsAndCounts()
        {
            var folder = new TextFolder(Guid.NewGuid(), "Archive") { TitleColor = "#9A2424" };
            var saved = new SavedText(Guid.NewGuid(), "Original", "A body", Shortcut: new TextShortcut(3, 0x31)) { FolderId = folder.Id };
            var library = new TextLibrary { Folders = [folder], Texts = [saved] };
            var textDraft = saved.DuplicateAsDraft("Original (copy)");
            var folderDraft = new TextFolder(Guid.NewGuid(), "Archive (copy)") { TitleColor = folder.TitleColor };
            var expanded = new HashSet<Guid> { folder.Id };

            var browse = TypeThatLibraryEntry.Browse(library, expanded, string.Empty, textDraft, folderDraft).Entries;
            Assert.AreEqual("1", browse[0].FolderCountLabel);
            Assert.AreEqual(saved, browse[1].Text);
            Assert.IsTrue(browse[2].IsDraft);
            Assert.AreEqual(textDraft.Id, browse[2].Text.Id);
            Assert.IsNull(browse[2].Text.Shortcut);
            Assert.IsFalse(browse[3].IsFolderTarget);
            Assert.AreEqual(string.Empty, browse[3].FolderCountLabel);

            var hits = TypeThatLibraryEntry.Browse(library, expanded, "no match", textDraft).Entries;
            Assert.AreEqual(textDraft.Id, hits.Single().Text.Id);
            Assert.AreEqual(folder, hits.Single().ParentFolder);
            Assert.AreEqual(saved, library.Texts.Single());
        }

        [TestMethod]
        public void BrowsingAndSearchResolveTitleColorsAfterRecolorMoveDuplicateAndReset()
        {
            var source = new TextFolder(Guid.NewGuid(), "Source") { TitleColor = "#9A2424" };
            var destination = new TextFolder(Guid.NewGuid(), "Destination") { TitleColor = "#274A96" };
            var inherited = new SavedText(Guid.NewGuid(), "Opening", "Welcome") { FolderId = source.Id };
            var custom = new SavedText(Guid.NewGuid(), "Closing", "Goodbye", Shortcut: new TextShortcut(3, 0x31)) { FolderId = source.Id, TitleColor = "#225830" };
            var library = new TextLibrary { Folders = [source, destination], Texts = [inherited, custom] };

            var root = TypeThatLibraryEntry.Browse(library, Collapsed, null).Entries;
            Assert.AreEqual(source.TitleColor, root.Single(entry => entry.Folder?.Id == source.Id).TitleColor);
            var titles = TypeThatLibraryEntry.Browse(library, new HashSet<Guid> { source.Id }, null).Entries.Where(entry => entry.IsIndented).ToArray();
            Assert.AreEqual(source.TitleColor, titles[0].TitleColor);
            Assert.AreEqual(custom.TitleColor, titles[1].TitleColor);

            var recolored = source with { TitleColor = "#765235" };
            library = library with { Folders = [recolored, destination] };
            Assert.AreEqual(recolored.TitleColor, TypeThatLibraryEntry.Browse(library, Collapsed, "opening").Entries.Single().TitleColor);
            Assert.AreEqual(custom.TitleColor, TypeThatLibraryEntry.Browse(library, Collapsed, "closing").Entries.Single().TitleColor);

            var moved = inherited with { FolderId = destination.Id };
            var inheritedCopy = inherited.DuplicateAsDraft("Opening copy") with { FolderId = destination.Id };
            var customCopy = custom.DuplicateAsDraft("Closing copy") with { FolderId = destination.Id };
            var reset = custom with { TitleColor = null };
            library = library with { Texts = [moved, inheritedCopy, customCopy, reset] };
            titles = TypeThatLibraryEntry.Browse(library, new HashSet<Guid> { destination.Id }, null).Entries.Where(entry => entry.IsIndented).ToArray();
            Assert.AreEqual(destination.TitleColor, titles[0].TitleColor);
            Assert.AreEqual(destination.TitleColor, titles[1].TitleColor);
            Assert.IsNull(titles[1].Text.TitleColor);
            Assert.AreEqual(customCopy.Id, titles[2].Text.Id);
            Assert.AreNotEqual(custom.Id, titles[2].Text.Id);
            Assert.AreEqual("Closing copy", titles[2].Text.Name);
            Assert.AreEqual(custom.TitleColor, titles[2].TitleColor);
            Assert.IsNull(titles[2].Text.Shortcut);
            Assert.AreEqual(recolored.TitleColor, TypeThatLibraryEntry.Browse(library, new HashSet<Guid> { source.Id }, null).Entries.Single(entry => entry.IsIndented).TitleColor);
        }
    }
}
