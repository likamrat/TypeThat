// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System;
using System.Linq;
using Microsoft.PowerToys.Settings.UI.ViewModels;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TypeThat.Core;

namespace CommonLibTest
{
    [TestClass]
    public sealed class TypeThatLibraryEntryTests
    {
        private static readonly string[] ExpectedRootNames = ["Archive", "Demos", "Notes"];

        [TestMethod]
        public void BrowsingRootShowsFoldersFirstThenStandaloneTexts()
        {
            var demos = new TextFolder(Guid.NewGuid(), "Demos");
            var archive = new TextFolder(Guid.NewGuid(), "Archive");
            var filed = new SavedText(Guid.NewGuid(), "Opening", "Welcome") { FolderId = demos.Id };
            var standalone = new SavedText(Guid.NewGuid(), "Notes", "Remember this");
            var library = new TextLibrary { Folders = [demos, archive], Texts = [filed, standalone] };

            var (root, rootEmpty) = TypeThatLibraryEntry.Browse(library, null, string.Empty);
            CollectionAssert.AreEqual(ExpectedRootNames, root.Select(entry => entry.Name).ToArray());
            Assert.AreEqual("0", root[0].FolderCountLabel);
            Assert.AreEqual("1", root[1].FolderCountLabel);
            Assert.AreEqual(standalone, root[2].Text);
            Assert.IsNull(rootEmpty);

            var (contents, _) = TypeThatLibraryEntry.Browse(library, demos.Id, string.Empty);
            Assert.AreEqual(filed, contents.Single().Text);
            Assert.IsNull(contents.Single().ParentFolder);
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

            var (hits, _) = TypeThatLibraryEntry.Browse(library, two.Id, "DEMO");
            Assert.AreEqual(4, hits.Length);
            Assert.AreEqual(one, hits[0].Folder);
            Assert.AreEqual("2", hits[0].FolderCountLabel);
            Assert.AreEqual(first, hits[1].Text);
            Assert.AreEqual(one, hits[1].ParentFolder);
            Assert.AreEqual(second, hits[2].Text);
            Assert.AreEqual(two, hits[2].ParentFolder);
            Assert.AreEqual(standalone, hits[3].Text);
            Assert.IsNull(hits[3].ParentFolder);

            var (browse, _) = TypeThatLibraryEntry.Browse(library, two.Id, string.Empty);
            Assert.AreEqual(second.Id, browse.Single().Text.Id);
        }

        [TestMethod]
        public void EmptyMessagesDistinguishRootFolderAndGlobalSearch()
        {
            var empty = new TextFolder(Guid.NewGuid(), "Archive");
            var library = new TextLibrary { Folders = [empty] };

            Assert.AreEqual("LibraryEmpty", TypeThatLibraryEntry.Browse(new TextLibrary(), null, string.Empty).EmptyMessageKey);
            Assert.AreEqual("FolderEmpty", TypeThatLibraryEntry.Browse(library, empty.Id, string.Empty).EmptyMessageKey);
            Assert.AreEqual("LibraryNoMatches", TypeThatLibraryEntry.Browse(library, empty.Id, "none").EmptyMessageKey);
            Assert.AreEqual(empty.Id, TypeThatLibraryEntry.Browse(library, empty.Id, "archive").Entries.Single().Folder.Id);
        }

        [TestMethod]
        public void BrowsingAndSearchResolveTitleColorsAfterRecolorMoveDuplicateAndReset()
        {
            var source = new TextFolder(Guid.NewGuid(), "Source") { TitleColor = "#9A2424" };
            var destination = new TextFolder(Guid.NewGuid(), "Destination") { TitleColor = "#274A96" };
            var inherited = new SavedText(Guid.NewGuid(), "Opening", "Welcome") { FolderId = source.Id };
            var custom = new SavedText(Guid.NewGuid(), "Closing", "Goodbye", Shortcut: new TextShortcut(3, 0x31)) { FolderId = source.Id, TitleColor = "#225830" };
            var library = new TextLibrary { Folders = [source, destination], Texts = [inherited, custom] };

            var root = TypeThatLibraryEntry.Browse(library, null, null).Entries;
            Assert.AreEqual(source.TitleColor, root.Single(entry => entry.Folder?.Id == source.Id).TitleColor);
            var titles = TypeThatLibraryEntry.Browse(library, source.Id, null).Entries;
            Assert.AreEqual(source.TitleColor, titles[0].TitleColor);
            Assert.AreEqual(custom.TitleColor, titles[1].TitleColor);

            var recolored = source with { TitleColor = "#765235" };
            library = library with { Folders = [recolored, destination] };
            Assert.AreEqual(recolored.TitleColor, TypeThatLibraryEntry.Browse(library, destination.Id, "opening").Entries.Single().TitleColor);
            Assert.AreEqual(custom.TitleColor, TypeThatLibraryEntry.Browse(library, destination.Id, "closing").Entries.Single().TitleColor);

            var moved = inherited with { FolderId = destination.Id };
            var inheritedCopy = inherited.DuplicateAsDraft("Opening copy") with { FolderId = destination.Id };
            var customCopy = custom.DuplicateAsDraft("Closing copy") with { FolderId = destination.Id };
            var reset = custom with { TitleColor = null };
            library = library with { Texts = [moved, inheritedCopy, customCopy, reset] };
            titles = TypeThatLibraryEntry.Browse(library, destination.Id, null).Entries;
            Assert.AreEqual(destination.TitleColor, titles[0].TitleColor);
            Assert.AreEqual(destination.TitleColor, titles[1].TitleColor);
            Assert.IsNull(titles[1].Text.TitleColor);
            Assert.AreEqual(customCopy.Id, titles[2].Text.Id);
            Assert.AreNotEqual(custom.Id, titles[2].Text.Id);
            Assert.AreEqual("Closing copy", titles[2].Text.Name);
            Assert.AreEqual(custom.TitleColor, titles[2].TitleColor);
            Assert.IsNull(titles[2].Text.Shortcut);
            Assert.AreEqual(recolored.TitleColor, TypeThatLibraryEntry.Browse(library, source.Id, null).Entries.Single().TitleColor);
        }
    }
}
