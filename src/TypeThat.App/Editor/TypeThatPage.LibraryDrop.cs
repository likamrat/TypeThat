// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using TypeThat.Core;

namespace TypeThat.App.Editor
{
    public sealed partial class TypeThatPage
    {
        internal enum LibraryDropCue
        {
            None,
            Outline,
            Before,
            After,
        }

        internal sealed record LibraryDrag(Guid? TextId, Guid? FolderId, string Token);

        internal sealed record LibraryDrop(TextLibrary Library, Guid? TextId, Guid? FolderId, Guid? DestinationFolderId, bool FolderChanged, LibraryDropCue Cue);

        internal static double UnfiledDropHeight(double lastRowBottom, double footerTop, double footerHeight, double scrollableHeight) =>
            scrollableHeight > 0 ? footerHeight : footerHeight + Math.Max(0, footerTop - lastRowBottom);

        // Scroll amount per tick while a drag rests in the top or bottom band of the list viewport, faster nearer the edge.
        internal static double DragScrollStep(double y, double viewportHeight, double band, double maxStep)
        {
            band = Math.Min(band, viewportHeight / 4);
            if (band <= 0 || y < 0 || y > viewportHeight)
            {
                return 0;
            }

            double depth;
            if (y < band)
            {
                depth = y - band;
            }
            else if (y > viewportHeight - band)
            {
                depth = y - (viewportHeight - band);
            }
            else
            {
                return 0;
            }

            var step = maxStep * depth / band;
            return Math.Abs(step) < 1 ? Math.Sign(step) : step;
        }

        // Next offset for one timer tick, or null once scrolling should stop (no step, or the list end reached).
        internal static double? NextDragScrollOffset(double offset, double step, double scrollableHeight)
        {
            if (step == 0)
            {
                return null;
            }

            var target = Math.Clamp(offset + step, 0, scrollableHeight);
            return target == offset ? null : target;
        }

        internal static TypeThatLibraryEntry? DropAnchor(IEnumerable<TypeThatLibraryEntry> rows, LibraryDrop drop, TypeThatLibraryEntry? visibleSelection)
        {
            if (visibleSelection is not null)
            {
                var selected = visibleSelection.IsFolder
                    ? rows.FirstOrDefault(row => row.Folder?.Id == visibleSelection.Folder.Id)
                    : rows.FirstOrDefault(row => row.Text?.Id == visibleSelection.Text.Id);
                if (selected is not null)
                {
                    return selected;
                }
            }

            // An offscreen selection must not pull the list away from the drop. A closed
            // destination has a header but no row for the moved text.
            if (drop.TextId is Guid textId && rows.FirstOrDefault(row => row.Text?.Id == textId) is { } moved)
            {
                return moved;
            }

            return (drop.FolderId ?? drop.DestinationFolderId) is Guid folderId
                ? rows.FirstOrDefault(row => row.Folder?.Id == folderId)
                : null;
        }

        internal static LibraryDrop? GetLibraryDrop(TextLibrary library, LibraryDrag drag, TypeThatLibraryEntry? entry, bool upperHalf, bool isSearching, Guid? draftFolderId = null)
        {
            LibraryDrop? drop;
            try
            {
                drop = drag switch
                {
                    { TextId: Guid textId } => GetTextDrop(library, textId, entry, upperHalf, isSearching),
                    { FolderId: Guid folderId } when !isSearching && entry is not null => GetFolderDrop(library, folderId, entry, upperHalf, draftFolderId),
                    _ => null,
                };
            }
            catch (ArgumentException)
            {
                return null;
            }

            // A drop that leaves the order as it is isn't offered.
            if (drop is not null && drop.Library.Texts.SequenceEqual(library.Texts) && drop.Library.Folders.SequenceEqual(library.Folders))
            {
                return null;
            }

            return drop;
        }

        private static LibraryDrop? GetTextDrop(TextLibrary library, Guid textId, TypeThatLibraryEntry? entry, bool upperHalf, bool isSearching)
        {
            if (library.Texts.FirstOrDefault(text => text.Id == textId) is not SavedText source)
            {
                return null;
            }

            if (entry is null)
            {
                return isSearching ? null : TextDrop(null, null, LibraryDropCue.Outline);
            }

            if (entry.IsFolderTarget)
            {
                return source.FolderId == entry.Folder.Id ? null : TextDrop(entry.Folder.Id, null, LibraryDropCue.Outline);
            }

            if (isSearching || entry is not { IsDraft: false, Text: SavedText target } || target.Id == textId)
            {
                return null;
            }

            if (upperHalf)
            {
                return TextDrop(target.FolderId, target.Id, LibraryDropCue.Before);
            }

            var siblings = library.Texts.Where(text => text.FolderId == target.FolderId && text.Id != textId).ToList();
            var next = siblings.IndexOf(target) + 1;
            return TextDrop(target.FolderId, next < siblings.Count ? siblings[next].Id : null, LibraryDropCue.After);

            LibraryDrop TextDrop(Guid? folderId, Guid? beforeTextId, LibraryDropCue cue) =>
                new(library.MoveText(textId, folderId, beforeTextId), textId, null, folderId, source.FolderId != folderId, cue);
        }

        private static LibraryDrop? GetFolderDrop(TextLibrary library, Guid folderId, TypeThatLibraryEntry entry, bool upperHalf, Guid? draftFolderId)
        {
            Guid target;
            bool after;
            if (entry.IsFolderTarget)
            {
                target = entry.Folder.Id;
                // An expanded empty folder ends at its header, just like a collapsed folder.
                after = !upperHalf && (!entry.IsExpanded ||
                    (draftFolderId != target && !library.Texts.Any(text => text.FolderId == target)));
            }
            else if (entry is { IsIndented: true, IsDraft: false, Text: { FolderId: Guid parent } text } && !upperHalf &&
                library.Texts.LastOrDefault(item => item.FolderId == parent)?.Id == text.Id)
            {
                // Below the last text of an open folder means after that folder.
                target = parent;
                after = true;
            }
            else
            {
                return null;
            }

            if (target == folderId)
            {
                return null;
            }

            Guid? before = target;
            if (after)
            {
                var others = library.Folders.Where(folder => folder.Id != folderId).ToList();
                var index = others.FindIndex(folder => folder.Id == target);
                if (index < 0)
                {
                    return null;
                }

                before = index + 1 < others.Count ? others[index + 1].Id : null;
            }

            return new LibraryDrop(library.MoveFolder(folderId, before), null, folderId, null, false, after ? LibraryDropCue.After : LibraryDropCue.Before);
        }
    }
}
