// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.PowerToys.Settings.UI.ViewModels;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using TypeThat.Core;
using Windows.System;
using Windows.UI.Core;

namespace Microsoft.PowerToys.Settings.UI.Views
{
    public sealed partial class TypeThatPage
    {
        private enum LibraryDropCue
        {
            None,
            Outline,
            Before,
            After,
        }

        private bool TryGetLibraryDrop(object sender, DragEventArgs e, out LibraryDrop drop)
        {
            drop = null;
            if (_saving || _confirmingDiscard || _refreshing ||
                _libraryDrag is not { } drag ||
                (drag.TextId is Guid dragged && _editingId == dragged && HasUnsavedChanges()) ||
                !e.DataView.Properties.TryGetValue(SavedTextDragToken, out var token) ||
                token is not string value || value != drag.Token)
            {
                return false;
            }

            TypeThatLibraryEntry entry = null;
            var upperHalf = false;
            if (!ReferenceEquals(sender, UnfiledDropSpace))
            {
                if (sender is not Grid { DataContext: TypeThatLibraryEntry row } grid ||
                    TextList.ContainerFromItem(row) is not ListViewItem container ||
                    !ReferenceEquals(container.ContentTemplateRoot, sender))
                {
                    return false;
                }

                entry = row;
                upperHalf = e.GetPosition(grid).Y < grid.ActualHeight / 2;
            }

            try
            {
                drop = drag.TextId is Guid textId ? GetTextDrop(textId, entry, upperHalf) : GetFolderDrop(drag.FolderId.Value, entry, upperHalf);
            }
            catch (ArgumentException)
            {
                drop = null;
            }

            // A drop that leaves the order as it is isn't offered.
            if (drop is not null && drop.Library.Texts.SequenceEqual(Texts) && drop.Library.Folders.SequenceEqual(_library.Folders))
            {
                drop = null;
            }

            return drop is not null;
        }

        private LibraryDrop GetTextDrop(Guid textId, TypeThatLibraryEntry entry, bool upperHalf)
        {
            if (Texts.FirstOrDefault(text => text.Id == textId) is not SavedText source)
            {
                return null;
            }

            if (entry is null)
            {
                return IsSearching ? null : TextDrop(null, null, LibraryDropCue.Outline);
            }

            if (entry.IsFolderTarget)
            {
                return source.FolderId == entry.Folder.Id ? null : TextDrop(entry.Folder.Id, null, LibraryDropCue.Outline);
            }

            if (IsSearching || entry is not { IsDraft: false, Text: SavedText target } || target.Id == textId)
            {
                return null;
            }

            if (upperHalf)
            {
                return TextDrop(target.FolderId, target.Id, LibraryDropCue.Before);
            }

            var siblings = Texts.Where(text => text.FolderId == target.FolderId && text.Id != textId).ToList();
            var next = siblings.IndexOf(target) + 1;
            return TextDrop(target.FolderId, next < siblings.Count ? siblings[next].Id : null, LibraryDropCue.After);

            LibraryDrop TextDrop(Guid? folderId, Guid? beforeTextId, LibraryDropCue cue) =>
                new(_library.MoveText(textId, folderId, beforeTextId), textId, null, folderId, source.FolderId != folderId, cue);
        }

        private LibraryDrop GetFolderDrop(Guid folderId, TypeThatLibraryEntry entry, bool upperHalf)
        {
            if (IsSearching || entry is null)
            {
                return null;
            }

            Guid target;
            bool after;
            if (entry.IsFolderTarget)
            {
                target = entry.Folder.Id;
                after = !upperHalf && !entry.IsExpanded;
            }
            else if (entry is { IsIndented: true, IsDraft: false, Text: { FolderId: Guid parent } text } && !upperHalf &&
                Texts.LastOrDefault(item => item.FolderId == parent)?.Id == text.Id)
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
                var others = _library.Folders.Where(folder => folder.Id != folderId).ToList();
                var next = others.FindIndex(folder => folder.Id == target) + 1;
                before = next < others.Count ? others[next].Id : null;
            }

            return new LibraryDrop(_library.MoveFolder(folderId, before), null, folderId, null, false, after ? LibraryDropCue.After : LibraryDropCue.Before);
        }

        private bool CanShift(TypeThatLibraryEntry entry, bool down) =>
            !IsSearching && ShiftedLibrary(entry, down) is not null;

        private TextLibrary ShiftedLibrary(TypeThatLibraryEntry entry, bool down) => entry switch
        {
            { IsDraft: false, IsFolderTarget: true } when _library.Folders.Any(folder => folder.Id == entry.Folder.Id) => _library.ShiftFolder(entry.Folder.Id, down),
            { IsDraft: false, Text: SavedText text } when Texts.Any(item => item.Id == text.Id) => _library.ShiftText(text.Id, down),
            _ => null,
        };

        // Preview: the list would otherwise take the arrow keys to move focus.
        private void TextList_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key is not (VirtualKey.Up or VirtualKey.Down) ||
                !InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Menu).HasFlag(CoreVirtualKeyStates.Down) ||
                e.OriginalSource is not ListViewItem row || TextList.ItemFromContainer(row) is not TypeThatLibraryEntry entry)
            {
                return;
            }

            e.Handled = true;
            _ = ShiftLibraryEntryAsync(entry, e.Key == VirtualKey.Down);
        }

        private async Task ShiftLibraryEntryAsync(TypeThatLibraryEntry entry, bool down)
        {
            if (!_ready || _saving || _confirmingDiscard || _refreshing || IsSearching || ShiftedLibrary(entry, down) is not TextLibrary library)
            {
                return;
            }

            await SaveLibraryOrderAsync(library, entry.Folder?.Id ?? entry.Text.Id, focusRow: true);
        }

        private async Task<bool> SaveLibraryOrderAsync(TextLibrary library, Guid movedId, bool focusRow)
        {
            var saved = false;
            SetEditingBusy(true);
            try
            {
                await SaveActiveLibraryAsync(library);
                saved = true;
                RefreshFolderOptions(_editorFolderId);
                RefreshLibraryEntries();
                TryNotifyLibraryChanged();
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                ShowError(exception);
            }
            finally
            {
                SetEditingBusy(false);
                RevealLibraryEntry(FindVisibleText(movedId) ?? FindVisibleFolder(movedId), focusRow);
            }

            return saved;
        }

        private async void MoveTextUp_Click(object sender, RoutedEventArgs e) => await ShiftFromMenuAsync(GetSavedTextRowMenuEntry(), down: false);

        private async void MoveTextDown_Click(object sender, RoutedEventArgs e) => await ShiftFromMenuAsync(GetSavedTextRowMenuEntry(), down: true);

        private async void MoveFolderUp_Click(object sender, RoutedEventArgs e) => await ShiftFromMenuAsync(GetFolderRowMenuTarget() is null ? null : _folderMenuEntry, down: false);

        private async void MoveFolderDown_Click(object sender, RoutedEventArgs e) => await ShiftFromMenuAsync(GetFolderRowMenuTarget() is null ? null : _folderMenuEntry, down: true);

        private async Task ShiftFromMenuAsync(TypeThatLibraryEntry entry, bool down)
        {
            if (entry is not null)
            {
                await ShiftLibraryEntryAsync(entry, down);
            }
        }

        private sealed record LibraryDrag(Guid? TextId, Guid? FolderId, string Token);

        private sealed record LibraryDrop(TextLibrary Library, Guid? TextId, Guid? FolderId, Guid? DestinationFolderId, bool FolderChanged, LibraryDropCue Cue);
    }
}
