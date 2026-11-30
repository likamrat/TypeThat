// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System;
using Microsoft.PowerToys.Settings.UI.ViewModels;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TypeThat.Core;

namespace CommonLibTest
{
    [TestClass]
    public sealed class TypeThatLibraryScopeTests
    {
        [TestMethod]
        public void FolderCountsFollowCommittedMembershipAndIgnoreSearch()
        {
            var demos = new TextFolder(Guid.NewGuid(), "Demos");
            var scripts = new TextFolder(Guid.NewGuid(), "Scripts");
            var demoScope = new TypeThatLibraryScope(demos.Name, string.Empty, demos.Id);
            var scriptScope = new TypeThatLibraryScope(scripts.Name, string.Empty, scripts.Id);
            var scopes = new[] { demoScope, scriptScope };
            var library = new TextLibrary { Folders = [demos, scripts] };

            TypeThatLibraryScope.RefreshFolderCounts(scopes, library);
            Assert.AreEqual("0", demoScope.TextCountLabel);
            Assert.AreEqual("0", scriptScope.TextCountLabel);

            var opening = new SavedText(Guid.NewGuid(), "Opening", "Hello") { FolderId = demos.Id };
            library = library with { Texts = [opening] };
            TypeThatLibraryScope.RefreshFolderCounts(scopes, library);
            Assert.AreEqual("1", demoScope.TextCountLabel);
            Assert.IsEmpty(demoScope.Browse(library, "absent").VisibleTexts);
            Assert.AreEqual("1", demoScope.TextCountLabel);

            library = library with { Texts = [opening with { FolderId = scripts.Id }] };
            TypeThatLibraryScope.RefreshFolderCounts(scopes, library);
            Assert.AreEqual("0", demoScope.TextCountLabel);
            Assert.AreEqual("1", scriptScope.TextCountLabel);

            var incoming = new TextLibrary
            {
                Folders = [scripts],
                Texts = [new SavedText(Guid.NewGuid(), "Closing", "Goodbye") { FolderId = scripts.Id }],
            };
            library = TextLibraryMerge.Merge(library, incoming, null, _ => true, name => $"{name} (imported)").Library;
            TypeThatLibraryScope.RefreshFolderCounts(scopes, library);
            Assert.AreEqual("2", scriptScope.TextCountLabel);

            library = library with { Texts = [library.Texts[1]] };
            TypeThatLibraryScope.RefreshFolderCounts(scopes, library);
            Assert.AreEqual("1", scriptScope.TextCountLabel);

            library = library.RemoveFolder(scripts.Id);
            var unfiled = new TypeThatLibraryScope("Unfiled", string.Empty);
            CollectionAssert.AreEqual(library.Texts, unfiled.Browse(library, string.Empty).VisibleTexts);
            Assert.IsNull(library.Texts[0].FolderId);
        }

        [TestMethod]
        public void SearchDistinguishesAnEmptyFolderFromNoMatchingTexts()
        {
            var demos = new TextFolder(Guid.NewGuid(), "Demos");
            var empty = new TextFolder(Guid.NewGuid(), "Empty");
            var filed = new SavedText(Guid.NewGuid(), "Opening", "Welcome to the demo") { FolderId = demos.Id };
            var unfiled = new SavedText(Guid.NewGuid(), "Demo notes", "Wrap-up");
            var library = new TextLibrary { Folders = [demos, empty], Texts = [filed, unfiled] };
            var all = new TypeThatLibraryScope("All texts", string.Empty, showsAllTexts: true);
            var loose = new TypeThatLibraryScope("Unfiled", string.Empty);
            var folder = new TypeThatLibraryScope(demos.Name, string.Empty, demos.Id);
            var emptyFolder = new TypeThatLibraryScope(empty.Name, string.Empty, empty.Id);

            CollectionAssert.AreEqual(new[] { filed, unfiled }, all.Browse(library, "demo").VisibleTexts);
            CollectionAssert.AreEqual(new[] { unfiled }, loose.Browse(library, "demo").VisibleTexts);
            CollectionAssert.AreEqual(new[] { filed }, folder.Browse(library, "DEMO").VisibleTexts);
            Assert.AreEqual("LibraryNoMatches", folder.Browse(library, "Wrap-up").EmptyMessageKey);
            Assert.AreEqual("FolderEmpty", emptyFolder.Browse(library, "demo").EmptyMessageKey);
            Assert.AreEqual("UnfiledEmpty", loose.Browse(library with { Texts = [filed] }, string.Empty).EmptyMessageKey);
            Assert.AreEqual("LibraryEmpty", all.Browse(new TextLibrary(), string.Empty).EmptyMessageKey);
        }

        [TestMethod]
        public void SourceFilterCombinesWithFolderAndNameOrContentSearch()
        {
            var demos = new TextFolder(Guid.NewGuid(), "Demos");
            var typed = new SavedText(Guid.NewGuid(), "Demo opening", "Welcome") { FolderId = demos.Id };
            var fromFile = new SavedText(Guid.NewGuid(), "Closing", "Thanks for attending the demo", SourceFileName: "closing.md") { FolderId = demos.Id };
            var elsewhere = new SavedText(Guid.NewGuid(), "Demo agenda", "Agenda", SourceFileName: "agenda.txt");
            var library = new TextLibrary { Folders = [demos], Texts = [typed, fromFile, elsewhere] };
            var scope = new TypeThatLibraryScope(demos.Name, string.Empty, demos.Id);
            var unfiled = new TypeThatLibraryScope("Unfiled", string.Empty);

            CollectionAssert.AreEqual(new[] { typed }, scope.Browse(library, "DEMO", TypeThatLibrarySourceFilter.Entered).VisibleTexts);
            CollectionAssert.AreEqual(new[] { fromFile }, scope.Browse(library, "DEMO", TypeThatLibrarySourceFilter.File).VisibleTexts);
            CollectionAssert.AreEqual(new[] { typed, fromFile }, scope.Browse(library, string.Empty).VisibleTexts);
            Assert.AreEqual("LibraryNoMatches", unfiled.Browse(library, string.Empty, TypeThatLibrarySourceFilter.Entered).EmptyMessageKey);
            Assert.AreEqual("FolderEmpty", scope.Browse(new TextLibrary { Folders = [demos] }, "DEMO", TypeThatLibrarySourceFilter.File).EmptyMessageKey);
        }
    }
}
