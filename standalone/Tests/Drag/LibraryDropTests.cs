// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using TypeThat.App.Editor;
using TypeThat.Core;
using static TypeThat.App.Editor.TypeThatPage;

namespace TypeThat.Drag.Tests
{
    [TestClass]
    public sealed class LibraryDropTests
    {
        private static readonly TextFolder A = new(Guid.NewGuid(), "A");
        private static readonly TextFolder B = new(Guid.NewGuid(), "B");
        private static readonly TextFolder C = new(Guid.NewGuid(), "C");
        private static readonly SavedText First = new(Guid.NewGuid(), "First", "1") { FolderId = B.Id };
        private static readonly SavedText Last = new(Guid.NewGuid(), "Last", "2") { FolderId = B.Id };
        private static readonly SavedText Root = new(Guid.NewGuid(), "Root", "3");
        private static readonly LibraryDrag DragA = new(null, A.Id, "sample");

        [TestMethod]
        public void DragScrollsOnlyInsideTheEdgeBandsAndFasterNearerTheEdge()
        {
            Assert.AreEqual(0, DragScrollStep(200, 400, 32, 14));
            Assert.AreEqual(0, DragScrollStep(32, 400, 32, 14));
            Assert.AreEqual(0, DragScrollStep(-1, 400, 32, 14));
            Assert.AreEqual(0, DragScrollStep(401, 400, 32, 14));
            Assert.AreEqual(-14, DragScrollStep(0, 400, 32, 14));
            Assert.AreEqual(14, DragScrollStep(400, 400, 32, 14));
            Assert.AreEqual(-7, DragScrollStep(16, 400, 32, 14));
            Assert.AreEqual(1, DragScrollStep(369, 400, 32, 14));

            // A short viewport keeps a middle band where the pointer can rest without scrolling.
            Assert.AreEqual(0, DragScrollStep(50, 100, 32, 14));
            Assert.IsTrue(DragScrollStep(20, 100, 32, 14) < 0);
        }

        [DataTestMethod]
        [DataRow(1128.0, 0.8, 1.0)]
        [DataRow(10.0, 0.2, 0.0)]
        public void RepeatedDragScrollStepsReachTheEdgeAndStop(double y, double start, double end)
        {
            // A 1138-pixel viewport, pointer resting 10 pixels from the edge.
            const double viewport = 1138, scrollable = 2641;
            var step = DragScrollStep(y, viewport, 32, 14);
            Assert.AreNotEqual(0, step);

            var offset = scrollable * start;
            Assert.IsNull(NextDragScrollOffset(offset, 0, scrollable));
            var steps = 0;
            while (NextDragScrollOffset(offset, step, scrollable) is double next)
            {
                offset = next;
                Assert.IsTrue(++steps < 200, "Scrolling did not stop at the edge.");
            }

            Assert.AreEqual(scrollable * end, offset);
        }

        [DataTestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void DropFindsTheSameSelectedTextInTheRefreshedRows(bool toUnfiled)
        {
            var library = new TextLibrary { Folders = [B], Texts = [First, Last, Root] };
            var rows = Browse(library, expanded: true);
            var selected = rows.Single(row => row.Text == Last);
            var target = toUnfiled ? null : rows.Single(row => row.Text == First);
            var drop = GetLibraryDrop(library, new(Last.Id, null, "sample"), target, upperHalf: true, isSearching: false);
            Assert.IsNotNull(drop);
            CollectionAssert.AreEqual(toUnfiled ? new[] { First, Root, Last with { FolderId = null } } : new[] { Last, First, Root }, drop.Library.Texts);

            var refreshed = Browse(drop.Library, expanded: true);
            Assert.AreSame(refreshed.Single(row => row.Text?.Id == Last.Id), DropAnchor(refreshed, drop, selected));
            var other = rows.Single(row => row.Text == Root);
            Assert.AreSame(refreshed.Single(row => row.Text == Root), DropAnchor(refreshed, drop, other));
        }

        [TestMethod]
        public void ClosedDestinationAnchorsHiddenTextWithoutReplacingAnotherVisibleSelection()
        {
            var library = new TextLibrary { Folders = [A, B], Texts = [First, Root] };
            var rows = Browse(library, expanded: true);
            var drop = GetLibraryDrop(library, new(Root.Id, null, "sample"), rows.Single(row => row.Folder == A), false, false);
            Assert.IsNotNull(drop);
            var refreshed = Browse(drop.Library, expanded: true);
            Assert.AreSame(refreshed.Single(row => row.Folder == A), DropAnchor(refreshed, drop, rows.Single(row => row.Text == Root)));
            Assert.AreSame(refreshed.Single(row => row.Text == First), DropAnchor(refreshed, drop, rows.Single(row => row.Text == First)));
            Assert.IsNull(GetLibraryDrop(drop.Library, new(Root.Id, null, "sample"), refreshed.Single(row => row.Folder == A), false, false));
        }

        [TestMethod]
        public void FolderDropKeepsVisibleFolderSelectionOrFollowsTheMoveWhenSelectionWasOffscreen()
        {
            var library = new TextLibrary { Folders = [A, B, C] };
            var rows = Browse(library, expanded: false);
            var drop = GetLibraryDrop(library, DragA, rows.Single(row => row.Folder == C), false, false);
            Assert.IsNotNull(drop);
            var refreshed = Browse(drop.Library, expanded: false);
            Assert.AreSame(refreshed.Single(row => row.Folder == B), DropAnchor(refreshed, drop, rows.Single(row => row.Folder == B)));
            Assert.AreSame(refreshed.Single(row => row.Folder == A), DropAnchor(refreshed, drop, null));
        }

        [DataTestMethod]
        [DataRow(360d, 1659d, 48d)]
        [DataRow(160d, 228d, 32d)]
        [DataRow(216.5, 412.5, 32d)]
        public void UnfiledTargetReachesLastRowWithoutChangingListExtent(double lastRowBottom, double footerTop, double footerHeight)
        {
            var bottom = footerTop + footerHeight;
            var height = UnfiledDropHeight(lastRowBottom, footerTop, footerHeight, scrollableHeight: 0);
            Assert.AreEqual(lastRowBottom, bottom - height);
        }

        [DataTestMethod]
        [DataRow(228d, 228d, 0d)]
        [DataRow(210d, 228d, 1450d)]
        [DataRow(230d, 228d, 0d)]
        public void FullOrScrollingListKeepsTheExistingFooter(double lastRowBottom, double footerTop, double scrollableHeight)
        {
            Assert.AreEqual(32d, UnfiledDropHeight(lastRowBottom, footerTop, 32, scrollableHeight));
        }

        [DataTestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void UnfiledDropAppendsEvenWithoutARootRowAndPreservesNeighbors(bool hasRoot)
        {
            var library = new TextLibrary { Folders = [B], Texts = hasRoot ? [First, Last, Root] : [First, Last] };
            var drag = new LibraryDrag(First.Id, null, "sample");
            Assert.IsNull(GetLibraryDrop(library, drag, null, upperHalf: false, isSearching: true));
            var drop = GetLibraryDrop(library, drag, null, upperHalf: false, isSearching: false);
            Assert.IsNotNull(drop);
            Assert.IsTrue(drop.FolderChanged);
            Assert.AreEqual(LibraryDropCue.Outline, drop.Cue);
            var unfiled = First with { FolderId = null };
            CollectionAssert.AreEqual(hasRoot ? new[] { Last, Root, unfiled } : new[] { Last, unfiled }, drop.Library.Texts);
            Assert.IsNull(GetLibraryDrop(drop.Library, drag, null, upperHalf: false, isSearching: false));
        }

        [DataTestMethod]
        [DataRow(true, false)]
        [DataRow(false, false)]
        [DataRow(false, true)]
        public void HeaderWithoutVisibleChildrenAllowsBothEdges(bool expanded, bool populated)
        {
            var library = new TextLibrary { Folders = [A, B, C], Texts = populated ? [First, Last] : [] };
            var header = Browse(library, expanded).Single(row => row.Folder == B);

            var below = GetLibraryDrop(library, DragA, header, upperHalf: false, isSearching: false);
            Assert.IsNotNull(below);
            Assert.AreEqual(LibraryDropCue.After, below.Cue);
            CollectionAssert.AreEqual(new[] { B, A, C }, below.Library.Folders);
            CollectionAssert.AreEqual(library.ShiftFolder(A.Id, down: true)!.Folders, below.Library.Folders);
            Assert.IsNull(GetLibraryDrop(library, DragA, header, upperHalf: true, isSearching: false));

            var dragC = new LibraryDrag(null, C.Id, "sample");
            Assert.IsNull(GetLibraryDrop(library, dragC, header, upperHalf: false, isSearching: false));
            var above = GetLibraryDrop(library, dragC, header, upperHalf: true, isSearching: false);
            Assert.IsNotNull(above);
            Assert.AreEqual(LibraryDropCue.Before, above.Cue);
            CollectionAssert.AreEqual(new[] { A, C, B }, above.Library.Folders);
        }

        [TestMethod]
        public void RemovedHeaderDoesNotRedirectAFolderToTheStart()
        {
            var library = new TextLibrary { Folders = [A, B, C] };
            var header = Browse(library, expanded: true).Single(row => row.Folder == B);
            var withoutB = library.RemoveFolder(B.Id);
            Assert.IsNull(GetLibraryDrop(withoutB, new(null, C.Id, "sample"), header, upperHalf: false, isSearching: false));
        }

        [TestMethod]
        public void VisibleDraftIsNotAnEmptyFolderOrADropTarget()
        {
            var library = new TextLibrary { Folders = [A, B] };
            var rows = TypeThatLibraryEntry.Browse(library, new HashSet<Guid> { B.Id }, string.Empty, textDraft: First).Entries;
            var header = rows.Single(row => row.Folder == B);
            var draft = rows.Single(row => row.IsDraft);
            Assert.IsNull(GetLibraryDrop(library, DragA, header, upperHalf: false, isSearching: false, draftFolderId: B.Id));
            Assert.IsNull(GetLibraryDrop(library, DragA, draft, upperHalf: false, isSearching: false, draftFolderId: B.Id));
        }

        [TestMethod]
        public void EmptyLastFolderAcceptsInsertionAtEndButNotSelfOrSearch()
        {
            var library = new TextLibrary { Folders = [A, B] };
            var header = Browse(library, expanded: true).Single(row => row.Folder == B);
            var below = GetLibraryDrop(library, DragA, header, upperHalf: false, isSearching: false);
            Assert.IsNotNull(below);
            Assert.AreEqual(LibraryDropCue.After, below.Cue);
            CollectionAssert.AreEqual(new[] { B, A }, below.Library.Folders);
            Assert.IsNull(GetLibraryDrop(library, new(null, B.Id, "sample"), header, upperHalf: false, isSearching: false));
            Assert.IsNull(GetLibraryDrop(library, DragA, header, upperHalf: false, isSearching: true));
            Assert.IsNull(GetLibraryDrop(library, DragA, null, upperHalf: false, isSearching: false));
        }

        [TestMethod]
        public void OpenFolderEndsOnlyBelowItsLastChild()
        {
            var library = new TextLibrary { Folders = [A, B], Texts = [First, Last, Root] };
            var rows = Browse(library, expanded: true);
            var header = rows.Single(row => row.Folder == B);
            Assert.IsNull(GetLibraryDrop(library, DragA, header, upperHalf: false, isSearching: false));
            Assert.IsNull(GetLibraryDrop(library, DragA, rows.Single(row => row.Text == First), upperHalf: false, isSearching: false));
            var last = rows.Single(row => row.Text == Last);
            Assert.IsNull(GetLibraryDrop(library, DragA, last, upperHalf: true, isSearching: false));
            var below = GetLibraryDrop(library, DragA, last, upperHalf: false, isSearching: false);
            Assert.IsNotNull(below);
            Assert.AreEqual(LibraryDropCue.After, below.Cue);
            CollectionAssert.AreEqual(new[] { B, A }, below.Library.Folders);
            CollectionAssert.AreEqual(library.Texts, below.Library.Texts);
        }

        [DataTestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void TextOnEmptyFolderMovesInsideAndFooterReturnsItToRoot(bool expanded)
        {
            var library = new TextLibrary { Folders = [A, B], Texts = [Root] };
            var header = Browse(library, expanded).Single(row => row.Folder == B);
            var drag = new LibraryDrag(Root.Id, null, "sample");
            var inside = GetLibraryDrop(library, drag, header, upperHalf: false, isSearching: false);
            Assert.IsNotNull(inside);
            Assert.AreEqual(LibraryDropCue.Outline, inside.Cue);
            Assert.AreEqual(B.Id, inside.Library.Texts.Single().FolderId);
            Assert.IsTrue(inside.FolderChanged);
            Assert.IsNull(GetLibraryDrop(inside.Library, drag, header, upperHalf: true, isSearching: false));
            var outside = GetLibraryDrop(inside.Library, drag, null, upperHalf: false, isSearching: false);
            Assert.IsNotNull(outside);
            Assert.AreEqual(LibraryDropCue.Outline, outside.Cue);
            CollectionAssert.AreEqual(library.Texts, outside.Library.Texts);
        }

        private static TypeThatLibraryEntry[] Browse(TextLibrary library, bool expanded) =>
            TypeThatLibraryEntry.Browse(library, expanded ? new HashSet<Guid> { B.Id } : [], string.Empty).Entries;
    }
}
