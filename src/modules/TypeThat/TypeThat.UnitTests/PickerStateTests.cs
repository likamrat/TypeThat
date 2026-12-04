// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using TypeThat.Core;

namespace TypeThat.UnitTests
{
    [TestClass]
    public sealed class PickerStateTests
    {
        private static readonly int[] PinnedRecentRestOrder = [5, 2, 4, 7, 0, 1, 3, 6, 8];
        private static readonly int[] PinnedAndFiveRecent = [6, 3, 0, 1, 2, 4];
        private static readonly string[] OnlyStateFile = ["picker.json"];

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
            var arranged = state.Arrange(texts).Take(1 + PickerState.RecentCount).Select(text => Array.IndexOf(texts, text));

            CollectionAssert.AreEqual(PinnedAndFiveRecent, arranged.ToArray());
        }

        [TestMethod]
        public void UnpinAndPruneDropDeletedTextsAndCopiesDoNotInheritPins()
        {
            var texts = Texts(3);
            var state = new PickerState().Pin(texts[0].Id).Pin(texts[1].Id).RecordUse(texts[1].Id).RecordUse(texts[2].Id);
            var copy = texts[0].DuplicateAsDraft("Copy");

            state = state.Unpin(texts[0].Id).Prune([texts[0], texts[2], copy]);

            CollectionAssert.AreEqual(Array.Empty<Guid>(), state.Pinned);
            CollectionAssert.AreEqual(new[] { texts[2].Id }, state.Recent);
            Assert.IsFalse(state.IsPinned(copy.Id));
        }

        [TestMethod]
        public void SaveAndLoadRoundTripAndDamagedFilesLoadEmpty()
        {
            var directory = Path.Combine(Path.GetTempPath(), "TypeThat.Tests", Guid.NewGuid().ToString("N"));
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
