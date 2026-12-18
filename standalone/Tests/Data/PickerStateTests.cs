// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using TypeThat.Core;

namespace TypeThat.Data.Tests
{
    [TestClass]
    public sealed class PickerStateTests
    {
        private static readonly int[] PinnedRecentRestOrder = [5, 2, 4, 7, 0, 1, 3, 6, 8];
        private static readonly int[] PinnedAndFiveRecent = [6, 3, 0, 1, 2, 4];
        private static readonly string[] OnlyStateFile = ["picker.json"];
        private static readonly int[] TreeNumbers = [1, 2, 0, 3, 4, 0, 5];
        private static readonly int[] SearchNumbers = [1, 2, 3];

        private static SavedText[] Texts(int count) =>
            Enumerable.Range(1, count).Select(index => new SavedText(Guid.NewGuid(), $"Text {index}", "Hello")).ToArray();

        [TestMethod]
        public void PinnedTextsComeFirstThenRecentThenTheRestInLibraryOrder()
        {
            var texts = Texts(9);
            var state = new PickerState()
                .Pin(texts[5].Id)
                .Pin(texts[2].Id)
                .RecordUse(texts[7].Id)
                .RecordUse(texts[2].Id)
                .RecordUse(texts[4].Id);

            var order = state.Arrange(texts).Select(text => Array.IndexOf(texts, text)).ToArray();

            // Pins keep the order they were pinned; a recent text that is pinned is listed only once.
            CollectionAssert.AreEqual(PinnedRecentRestOrder, order);
        }

        [TestMethod]
        public void RecentListShowsTheLastFiveUnpinnedTexts()
        {
            var texts = Texts(8);
            var state = new PickerState().Pin(texts[6].Id);
            foreach (var text in texts.Reverse())
            {
                state = state.RecordUse(text.Id);
            }

            state = state.RecordUse(texts[3].Id);
            var favorites = PickerLayout.Build(state, texts, [], query: null).Single(group => group.Kind == PickerGroupKind.Favorites);

            CollectionAssert.AreEqual(PinnedAndFiveRecent, favorites.Rows.Select(row => Array.IndexOf(texts, row.Text)).ToArray());
        }

        [TestMethod]
        public void UnpinAndPruneDropDeletedTextsAndCopiesDoNotInheritPins()
        {
            var texts = Texts(3);
            var state = new PickerState().Pin(texts[0].Id).Pin(texts[1].Id).RecordUse(texts[1].Id).RecordUse(texts[2].Id);
            var copy = texts[0].DuplicateAsDraft("Copy");

            state = state.Unpin(texts[0].Id).Prune([texts[0], texts[2], copy], []);

            CollectionAssert.AreEqual(Array.Empty<Guid>(), state.Pinned);
            CollectionAssert.AreEqual(new[] { texts[2].Id }, state.Recent);
            Assert.IsFalse(state.IsPinned(copy.Id));
        }

        [TestMethod]
        public void TreeListsFavoritesThenFoldersInLibraryOrderAndNumbersOnlyTexts()
        {
            var calls = new TextFolder(Guid.NewGuid(), "Calls") { TitleColor = "#0C6559" };
            var demos = new TextFolder(Guid.NewGuid(), "Demos");
            var texts = Texts(5);
            texts[0] = texts[0] with { FolderId = calls.Id };
            texts[1] = texts[1] with { FolderId = demos.Id };
            texts[2] = texts[2] with { FolderId = demos.Id, TitleColor = "#993C0C" };
            var state = new PickerState().Pin(texts[2].Id).RecordUse(texts[3].Id).SetExpanded(demos.Id, true);

            var groups = PickerLayout.Build(state, texts, [demos, calls], query: null);

            Assert.AreEqual(2, groups.Length);
            var favorites = groups[0].Rows;
            CollectionAssert.AreEqual(new[] { texts[2], texts[3] }, favorites.Select(row => row.Text).ToArray());
            Assert.IsTrue(favorites[0].ShowsFolder && favorites[0].IsPinned);
            Assert.IsFalse(favorites[1].ShowsFolder);
            Assert.IsTrue(groups[1].HasHeader);

            // An open folder lists all its texts, including pinned ones; a closed folder lists none. Texts with no
            // folder that are already on top aren't repeated.
            var tree = groups[1].Rows;
            CollectionAssert.AreEqual(
                new object?[] { demos, texts[1], texts[2], calls, texts[4] },
                tree.Select(row => (object?)row.Text ?? row.Folder).ToArray());
            Assert.IsTrue(tree[0].IsExpanded && !tree[3].IsExpanded);
            Assert.AreEqual(1, tree[3].FolderTextCount);
            Assert.IsTrue(tree[1].IsIndented && !tree[4].IsIndented);
            CollectionAssert.AreEqual(TreeNumbers, groups.SelectMany(group => group.Rows).Select(row => row.Number).ToArray());
            Assert.AreEqual("#993C0C", tree[2].TitleColor);
            Assert.AreEqual("#0C6559", tree[3].TitleColor);
        }

        [TestMethod]
        public void SearchGroupsMatchesByFolderAndMatchesFolderNames()
        {
            var calls = new TextFolder(Guid.NewGuid(), "Customer calls");
            var demos = new TextFolder(Guid.NewGuid(), "Demos");
            var texts = Texts(4);
            texts[0] = texts[0] with { FolderId = demos.Id, Text = "For the customer" };
            texts[1] = texts[1] with { FolderId = calls.Id };
            texts[2] = texts[2] with { Name = "Customer reply" };

            var groups = PickerLayout.Build(new PickerState(), texts, [calls, demos], " customer ");

            CollectionAssert.AreEqual(
                new[] { PickerGroupKind.Folder, PickerGroupKind.Folder, PickerGroupKind.NoFolder },
                groups.Select(group => group.Kind).ToArray());
            CollectionAssert.AreEqual(new[] { calls, demos, null }, groups.Select(group => group.Folder).ToArray());
            Assert.IsTrue(groups.All(group => group.HasHeader && group.Rows.All(row => row.IsIndented && !row.IsFolder)));
            CollectionAssert.AreEqual(SearchNumbers, groups.SelectMany(group => group.Rows).Select(row => row.Number).ToArray());

            var unfiledOnly = PickerLayout.Build(new PickerState(), texts, [calls, demos], "reply");
            Assert.IsFalse(unfiledOnly.Single().HasHeader);
        }

        [TestMethod]
        public void ExpandedFoldersArePrunedSavedAndMissingInOlderFiles()
        {
            var directory = Directory.CreateTempSubdirectory("TypeThatPicker-").FullName;
            var path = Path.Combine(directory, "picker.json");
            try
            {
                var kept = new TextFolder(Guid.NewGuid(), "Kept");
                var state = new PickerState().SetExpanded(kept.Id, true).SetExpanded(Guid.NewGuid(), true).Prune([], [kept]);
                state.Save(path);
                CollectionAssert.AreEqual(new[] { kept.Id }, PickerState.Load(path).Expanded);
                Assert.IsFalse(state.SetExpanded(kept.Id, false).IsExpanded(kept.Id));

                File.WriteAllText(path, "{ \"Pinned\": [], \"Recent\": [] }");
                Assert.AreEqual(0, PickerState.Load(path).Expanded.Length);
            }
            finally
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, recursive: true);
                }
            }
        }

        [TestMethod]
        public void TitleColorsKeepReadableColorsAndDarkenPaleOnesOnLightBackgrounds()
        {
            var light = new TitleColor(0xD0, 0xD0, 0xD0);
            var teal = TitleColor.Parse("#0C6559");

            Assert.AreEqual(teal, teal.Readable(light));
            var yellow = TitleColor.Parse("#FFE000").Readable(light);
            Assert.IsTrue(yellow.R < 0xFF && yellow.G < 0xE0, "A pale color is blended toward black on a light background.");
        }

        [TestMethod]
        public void SaveAndLoadRoundTripAndDamagedFilesLoadEmpty()
        {
            var directory = Directory.CreateTempSubdirectory("TypeThatPicker-").FullName;
            var path = Path.Combine(directory, "picker.json");
            try
            {
                Assert.AreEqual(0, PickerState.Load(path).Pinned.Length);
                var texts = Texts(2);
                new PickerState().Pin(texts[0].Id).RecordUse(texts[1].Id).Save(path);

                var loaded = PickerState.Load(path);
                CollectionAssert.AreEqual(new[] { texts[0].Id }, loaded.Pinned);
                CollectionAssert.AreEqual(new[] { texts[1].Id }, loaded.Recent);
                CollectionAssert.AreEqual(OnlyStateFile, Directory.GetFiles(directory).Select(Path.GetFileName).ToArray());

                File.WriteAllText(path, "{ \"Pinned\": [");
                Assert.AreEqual(0, PickerState.Load(path).Pinned.Length);
                File.WriteAllText(path, "{ \"Pinned\": null, \"Recent\": [] }");
                Assert.AreEqual(0, PickerState.Load(path).Pinned.Length);
            }
            finally
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, recursive: true);
                }
            }
        }
    }
}
