// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

#nullable disable

using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using TypeThat.Core;
using global::Windows.System;
using global::Windows.UI.Core;

namespace TypeThat.App.Editor
{
    public sealed partial class TypeThatPage
    {
        private readonly FallbackScroll _moveFallback = new();

        private void PageContent_GettingFocus(UIElement sender, GettingFocusEventArgs args) => _moveFallback.Focusing(args.NewFocusedElement);

        private void PageContent_BringIntoViewRequested(UIElement sender, BringIntoViewRequestedEventArgs args) =>
            args.Handled |= _moveFallback.Ignores(args.TargetElement);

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

            drop = GetLibraryDrop(_library, drag, entry, upperHalf, IsSearching, _isTextDraft ? _editorFolderId : null);
            return drop is not null;
        }

        private bool CanShift(TypeThatLibraryEntry entry, bool down) =>
            !IsSearching && ShiftedLibrary(entry, down) is not null;

        private TextLibrary ShiftedLibrary(TypeThatLibraryEntry entry, bool down) => entry switch
        {
            { IsFolderTarget: true } when _library.Folders.Any(folder => folder.Id == entry.Folder.Id) => _library.ShiftFolder(entry.Folder.Id, down),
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

        private async Task ShiftLibraryEntryAsync(TypeThatLibraryEntry entry, bool down, MenuFlyout menu = null)
        {
            if (entry is null || !_ready || _saving || _confirmingDiscard || _refreshing || IsSearching || ShiftedLibrary(entry, down) is not TextLibrary library)
            {
                return;
            }

            await SaveLibraryOrderAsync(library, entry.Folder?.Id ?? entry.Text.Id, focusRow: true, menu);
        }

        private async Task<bool> SaveLibraryOrderAsync(TextLibrary library, Guid movedId, bool focusRow, MenuFlyout menu = null)
        {
            var saved = false;
            var focus = BeginEditingOperation(TextList);
            _moveFallback.Displaced(focus.Displaced);
            try
            {
                if (menu is not null && !TryFinishMoveDismissal(await DismissMoveMenuAsync(menu), ref focus))
                {
                    return false;
                }

                await SaveActiveLibraryAsync(library);
                saved = true;
                RefreshFolderOptions(_editorFolderId);
                RefreshLibraryEntries();
                TryNotifyLibraryChanged();
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                ShowError(exception);
                StatusBar.UpdateLayout();
                StatusBar.StartBringIntoView();
            }
            finally
            {
                var canRestore = EndEditingOperation(focus) is not null;
                if (focusRow ? canRestore : !saved)
                {
                    var entry = FindVisibleText(movedId) ?? FindVisibleFolder(movedId);
                    RevealLibraryEntry(entry, focusRow);
                    if (saved && entry is not null && TextList.ContainerFromItem(entry) is ListViewItem row)
                    {
                        // The list only scrolls itself. The row can still have moved past the edge of the page.
                        row.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false });
                    }
                }
            }

            return saved;
        }

        private async void MoveTextUp_Click(object sender, RoutedEventArgs e) => await ShiftLibraryEntryAsync(GetSavedTextRowMenuEntry(), down: false, SavedTextRowMenu);

        private async void MoveTextDown_Click(object sender, RoutedEventArgs e) => await ShiftLibraryEntryAsync(GetSavedTextRowMenuEntry(), down: true, SavedTextRowMenu);

        private async void MoveFolderUp_Click(object sender, RoutedEventArgs e) => await ShiftLibraryEntryAsync(GetFolderRowMenuTarget() is null ? null : _folderMenuEntry, down: false, FolderRowMenu);

        private async void MoveFolderDown_Click(object sender, RoutedEventArgs e) => await ShiftLibraryEntryAsync(GetFolderRowMenuTarget() is null ? null : _folderMenuEntry, down: true, FolderRowMenu);
    }
}
